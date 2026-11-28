using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Grammar;

namespace SpeciesDiversity
{
    /// <summary>
    /// 폰 자료가 비어 있는 이야기 기록이 저장에 남으면, 월드 폰 청소가 그 기록을
    /// 확인하는 순간 예외가 나고 그대로 멈춘다.
    ///
    /// 바닐라 Tale 하위 클래스들의 Concerns 는 자기 자료를 널 검사 없이 만진다.
    ///   Tale_SinglePawn        pawnData.pawn
    ///   Tale_DoublePawn        firstPawnData.pawn
    ///   Tale_SinglePawnAndThing thingData.thingID
    ///   Tale_*AndTrader        traderData.pawnID
    /// 생성자에서는 null 이 될 수 없고, 저장 자료를 불러올 때 Scribe_Deep 이 항목을
    /// 복원하지 못하면 null 인 채로 남는다.
    ///
    /// 그 상태에서 WorldPawnGC 가 폰을 버리려 하면
    ///   Pawn.Discard -> TaleManager.Notify_PawnDiscarded -> Tale.Concerns
    /// 순서로 내려가다 예외가 난다. 문제는 Notify_PawnDiscarded 가 Concerns 로 대상을
    /// 가려낸 뒤에야 RemoveTale 을 부른다는 점이다. 깨진 기록을 지우는 코드에 닿기 전에
    /// 그 기록 때문에 멈추므로, 저장에서 스스로 사라지지 않고 청소가 돌 때마다 같은
    /// 자리에서 반복해 터진다. 게임을 다시 켜도 낫지 않는다.
    ///
    /// [왜 클래스마다 널 검사를 넣지 않는가]
    /// 클래스가 여덟 가지이고 각자 다른 필드를 만진다. 한 종류를 막으면 다음 종류에서
    /// 같은 일이 반복된다(실제로 겪음). 게다가 다른 모드가 정의한 Tale 하위 클래스는
    /// 미리 알 수도 없다. 그래서 필드를 쫓지 않고, Concerns 를 재정의한 모든 클래스에
    /// 마무리자를 걸어 널 참조만 삼킨다.
    ///
    /// 삼키는 범위는 좁다. Concerns 는 "이 기록이 이 대상과 관련 있는가"만 판정하는
    /// 짧은 비교문이라, 여기서 나는 널 참조는 사실상 자료 손상 하나뿐이다. 다른 예외는
    /// 그대로 통과시킨다. 관련 없음(false)으로 답하면 Notify_PawnDiscarded 가 끝까지
    /// 돌아 폰 정리가 완료되고, 바닐라의 만료 정리가 그 기록을 걷어낸다.
    ///
    /// 이 결함을 만드는 것은 이 모드가 아니다. 첫 폰 없이 기록을 남기는 타 모드에서
    /// 관찰됐다. 다만 종족 모드를 여럿 쓰는 환경에서 흔히 밟는 자리라 여기서 막는다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class BrokenTaleCompatibility
    {
        private const string HarmonyId = "GG.SpeciesDiversity.BrokenTaleCompatibility";

        private static readonly HashSet<string> WarnedTypes = new HashSet<string>();
        private static readonly HashSet<string> WarnedTextTales =
            new HashSet<string>();

        static BrokenTaleCompatibility()
        {
            try
            {
                Harmony harmony = new Harmony(HarmonyId);
                HarmonyMethod finalizer = new HarmonyMethod(
                    typeof(BrokenTaleCompatibility), nameof(ConcernsFinalizer));

                int patched = 0;
                foreach (Type type in typeof(Tale).AllSubclassesNonAbstract())
                {
                    // Concerns 를 실제로 재정의한 클래스만 잡는다. 재정의하지 않았다면
                    // 부모 쪽에 이미 마무리자가 걸려 있다.
                    MethodInfo concerns = AccessTools.DeclaredMethod(
                        type, nameof(Tale.Concerns), new[] { typeof(Thing) });
                    if (concerns == null) continue;

                    try
                    {
                        harmony.Patch(concerns, finalizer: finalizer);
                        patched++;
                    }
                    catch (Exception inner)
                    {
                        Log.Warning(
                            "[SpeciesDiversity] " + type.Name
                            + ".Concerns 보호에 실패했다: " + inner.Message);
                    }
                }

                if (patched == 0)
                {
                    Log.Warning(
                        "[SpeciesDiversity] 이야기 기록 보호를 걸 대상을 찾지 못했다.");
                }

                MethodInfo generateText = AccessTools.Method(
                    typeof(TaleTextGenerator),
                    nameof(TaleTextGenerator.GenerateTextFromTale),
                    new[]
                    {
                        typeof(TextGenerationPurpose),
                        typeof(Tale),
                        typeof(int),
                        typeof(List<RulePackDef>),
                        typeof(List<Rule>),
                        typeof(Dictionary<string, string>)
                    });
                if (generateText == null)
                {
                    Log.Warning(
                        "[SpeciesDiversity] 이야기 문장 생성 보호 대상을 찾지 못했다.");
                }
                else
                {
                    harmony.Patch(
                        generateText,
                        prefix: new HarmonyMethod(
                            typeof(BrokenTaleCompatibility),
                            nameof(TextGenerationPrefix)));
                }
            }
            catch (Exception e)
            {
                Log.Warning(
                    "[SpeciesDiversity] 깨진 이야기 기록 보호 패치를 걸지 못했다: " + e.Message);
            }
        }

        /// <summary>
        /// 널 참조만 삼키고 "관련 없음"으로 답한다. 그 밖의 예외는 그대로 올린다.
        /// </summary>
        public static Exception ConcernsFinalizer(
            Exception __exception, ref bool __result, object __instance)
        {
            if (!(__exception is NullReferenceException)) return __exception;

            string typeName = __instance?.GetType()?.Name ?? "Tale";
            if (WarnedTypes.Add(typeName))
            {
                string defName = (__instance as Tale)?.def?.defName ?? "null";
                Log.Warning(
                    "[SpeciesDiversity] 자료가 비어 있는 이야기 기록을 발견했다"
                    + " (" + typeName + ", def=" + defName + ")."
                    + " 월드 폰 정리가 멈추지 않도록 관련 없음으로 처리한다."
                    + " 이 경고는 종류마다 실행당 한 번만 남긴다.");
            }

            __result = false;
            return null;
        }

        /// <summary>
        /// TaleTextGenerator는 Rand.PushState 뒤에 이야기 규칙을 펼치며, 그 사이를
        /// try/finally로 감싸지 않는다. 자료가 비어 있는 Tale이 여기서 널 참조를 내면
        /// 제작품 인계가 중단되고 난수 상태도 열린 채 남는다.
        ///
        /// 원본이 난수 상태를 열기 전에 같은 규칙 열거를 별도 사전 검사한다. 깨진
        /// 기록만 같은 인수의 taleless 생성으로 바꾸므로 정상 기록과 품질 계산은
        /// 그대로이고, 고장 난 작품의 이름·설명만 바닐라 무기록 문구가 된다.
        /// </summary>
        public static bool TextGenerationPrefix(
            TextGenerationPurpose purpose,
            Tale tale,
            int seed,
            List<RulePackDef> extraInclude,
            List<Rule> extraRules,
            Dictionary<string, string> extraConstants,
            ref TaggedString __result)
        {
            if (tale == null)
            {
                return true;
            }

            try
            {
                Dictionary<string, string> constants = extraConstants == null
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string>(extraConstants);
                foreach (Rule ignored in tale.GetTextGenerationRules(constants))
                {
                }

                return true;
            }
            catch (NullReferenceException)
            {
                string typeName = tale.GetType().Name;
                string defName = tale.def?.defName ?? "null";
                string warningKey = typeName + ":" + defName;
                if (WarnedTextTales.Add(warningKey))
                {
                    Log.Warning(
                        "[SpeciesDiversity] 자료가 비어 있는 이야기 기록의 문장 생성을 "
                        + "건너뛴다 (" + typeName + ", def=" + defName + "). "
                        + "제작·건설 결과를 잃지 않도록 바닐라 무기록 문구를 사용한다. "
                        + "이 경고는 기록 종류마다 실행당 한 번만 남긴다.");
                }

                try
                {
                    __result = TaleTextGenerator.GenerateTextFromTale(
                        purpose,
                        null,
                        seed,
                        extraInclude,
                        extraRules,
                        extraConstants);
                }
                catch (Exception fallbackException)
                {
                    Log.Warning(
                        "[SpeciesDiversity] 무기록 작품 문구 생성도 실패해 기본 이름을 "
                        + "사용한다: " + fallbackException.Message);
                    __result = "Untitled".Translate();
                }

                return false;
            }
        }
    }
}
