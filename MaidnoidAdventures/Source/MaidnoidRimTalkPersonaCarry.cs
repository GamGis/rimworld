using System;
using System.Collections;
using System.Reflection;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Carries a pawn's RimTalk persona across our pawn replacements.
    /// </summary>
    ///
    /// [왜 필요한가]
    ///   폼 전환과 외전 개조는 `MaidnoidPawnReplacementService.Replace` 로 새 폰을 만들고
    ///   이전 폰을 파괴한다. RimTalk 은 페르소나를 `RimTalk_PersonaData` 헤디프로
    ///   폰에 붙여 두므로, 새 폰에는 그것이 없다.
    ///
    ///   그리고 RimTalk 의 `Hediff_Persona.GetOrAddNew` 는 없으면 기본값을 새로 만든다.
    ///   기체는 `Constant.PersonaMech` 를 받는다. 그래서 사용자가 직접 적어 둔 말투가
    ///   조용히 "로봇: 차갑고 논리적이며 데이터 중심" 기본값으로 되돌아간다.
    ///   지워진 것이 아니라 새 폰에 기본값이 다시 깔린 것이며, 증상은 같다.
    ///
    /// [왜 CarriedHediffDefNames 에 넣지 않는가]
    ///   `MaidnoidFormIdentity.TransferHediffs` 는 def 로 새 헤디프를 만들고 `Severity` 만 옮긴다.
    ///   페르소나는 문자열과 float 이라 그 경로로는 아무것도 따라오지 않는다.
    ///
    /// [왜 헤디프 인스턴스를 옮기지 않는가]
    ///   남의 헤디프 클래스의 `PostRemoved`/`PostAdd` 가 무엇을 하는지 우리가 보장할 수 없다.
    ///   RimTalk 이 스스로 공개해 둔 `PersonaService` 를 써 말투와 말수를 옮긴다.
    ///   별도로 thingID 기반의 세션 대화 문맥은 확인된 저장 형식일 때만 복제한다.
    ///
    /// [RimTalk 이 없거나 이름이 바뀌면]
    ///   조용히 아무 일도 하지 않는다. 리플렉션 결과를 한 번만 확인하고 캐시한다.
    internal static class MaidnoidRimTalkPersonaCarry
    {
        private const string ServiceTypeName = "RimTalk.Data.PersonaService";

        private static bool resolved;
        private static MethodInfo getPersonality;
        private static MethodInfo setPersonality;
        private static MethodInfo getChattiness;
        private static MethodInfo setChattiness;
        private static FieldInfo messageHistory;
        private static MethodInfo historyTryGetValue;
        private static MethodInfo historyTryAdd;
        private static MethodInfo cacheGet;
        private static MethodInfo notifyLogUpdated;

        public static void Transfer(Pawn from, Pawn to)
        {
            if (from == null || to == null || from == to)
            {
                return;
            }

            Resolve();
            if (getPersonality == null || setPersonality == null)
            {
                return;
            }

            try
            {
                var args = new object[] { from };
                if (getPersonality.Invoke(null, args) is string personality
                    && !personality.NullOrEmpty())
                {
                    setPersonality.Invoke(null, new object[] { to, personality });
                }

                if (getChattiness == null || setChattiness == null)
                {
                    return;
                }

                if (getChattiness.Invoke(null, args) is float chattiness)
                {
                    setChattiness.Invoke(null, new object[] { to, chattiness });
                }

                TransferConversationHistory(from, to);
            }
            catch (Exception exception)
            {
                // 페르소나는 편의 기능이다. 실패해도 개조 자체는 성공해야 한다.
                Log.Warning(
                    "[MaidnoidAdventures] RimTalk 페르소나를 옮기지 못했다: "
                    + exception.Message);
            }
        }

        // 새 폰이 실제 맵에 올라온 뒤 호출한다. RimTalk의 이름 캐시가 이전 폰을
        // 계속 가리키면 오버레이에서 같은 이름이 사망/소실 화자 색으로 보인다.
        // 공개 Cache.Get 경로로 새 폰을 등록하고 오버레이만 다시 그리게 한다.
        public static void NotifyReplacementSpawned(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            Resolve();
            try
            {
                cacheGet?.Invoke(null, new object[] { pawn });
                notifyLogUpdated?.Invoke(null, null);
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] RimTalk 화자 캐시를 갱신하지 못했다: "
                    + exception.Message);
            }
        }

        // RimTalk의 문맥 기록은 폰의 thingID를 키로 쓰고 공개 이전 API는 없다.
        // 선택 모드의 private 저장 형식이 그대로 확인되는 버전에서만 목록을 복제한다.
        // 실패하면 말투·말수와 음성 연결은 그대로 유지되고, 과거 문맥만 새로 시작한다.
        private static void TransferConversationHistory(Pawn from, Pawn to)
        {
            if (messageHistory == null
                || historyTryGetValue == null
                || historyTryAdd == null)
            {
                return;
            }

            object dictionary = messageHistory.GetValue(null);
            if (dictionary == null)
            {
                return;
            }

            var getArguments = new object[] { from.thingIDNumber, null };
            if (!(historyTryGetValue.Invoke(dictionary, getArguments) is bool found)
                || !found
                || !(getArguments[1] is IList source))
            {
                return;
            }

            if (!(Activator.CreateInstance(source.GetType()) is IList copy))
            {
                return;
            }

            lock (source.SyncRoot)
            {
                for (int index = 0; index < source.Count; index++)
                {
                    copy.Add(source[index]);
                }
            }

            historyTryAdd.Invoke(
                dictionary,
                new object[] { to.thingIDNumber, copy });
        }

        private static void Resolve()
        {
            if (resolved)
            {
                return;
            }

            resolved = true;

            Type service = GenTypes.GetTypeInAnyAssembly(ServiceTypeName);
            if (service == null)
            {
                return;
            }

            getPersonality = AccessTools.MethodOrNull(
                service, "GetPersonality", new[] { typeof(Pawn) });
            setPersonality = AccessTools.MethodOrNull(
                service, "SetPersonality", new[] { typeof(Pawn), typeof(string) });
            getChattiness = AccessTools.MethodOrNull(
                service, "GetTalkInitiationWeight", new[] { typeof(Pawn) });
            setChattiness = AccessTools.MethodOrNull(
                service,
                "SetTalkInitiationWeight",
                new[] { typeof(Pawn), typeof(float) });

            Type history = GenTypes.GetTypeInAnyAssembly(
                "RimTalk.Data.TalkHistory");
            messageHistory = history?.GetField(
                "MessageHistory",
                BindingFlags.NonPublic | BindingFlags.Static);
            Type historyDictionary = messageHistory?.FieldType;
            historyTryGetValue = historyDictionary?.GetMethod(
                "TryGetValue",
                BindingFlags.Public | BindingFlags.Instance);
            historyTryAdd = historyDictionary?.GetMethod(
                "TryAdd",
                BindingFlags.Public | BindingFlags.Instance);

            Type cache = GenTypes.GetTypeInAnyAssembly("RimTalk.Data.Cache");
            cacheGet = AccessTools.MethodOrNull(
                cache, "Get", new[] { typeof(Pawn) });
            Type overlay = GenTypes.GetTypeInAnyAssembly("RimTalk.UI.Overlay");
            notifyLogUpdated = AccessTools.MethodOrNull(
                overlay, "NotifyLogUpdated", Type.EmptyTypes);

            if (getPersonality == null || setPersonality == null)
            {
                Log.Message(
                    "[MaidnoidAdventures] RimTalk 은 있으나 PersonaService 경로가 달라 "
                    + "개조 시 페르소나를 옮기지 않는다.");
            }
        }

        private static class AccessTools
        {
            public static MethodInfo MethodOrNull(
                Type type,
                string name,
                Type[] parameters)
            {
                try
                {
                    return type?.GetMethod(
                        name,
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        parameters,
                        null);
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }
    }
}
