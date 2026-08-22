using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Keeps MA faction cultures from being handed to unrelated factions.
    /// </summary>
    ///
    /// [증상]
    ///   바닐라 세력이나 다른 모드 세력의 인물이 유니카·셴롱 전용 이름으로 나온다.
    ///   사용자 제보 예: 후사르 병사 "클라크 '감정사' 사샤", 네안데르탈인 "마이어 '청산' 진".
    ///   셋 다 `MaidnoidAdventures_NamerPersonUnica` 의 성·별칭·이름이다.
    ///
    /// [원인]
    ///   바닐라 `IdeoFoundation.RandomizeCulture` 가 이렇게 되어 있다.
    ///
    ///     if (parms.forFaction != null && parms.forFaction.allowedCultures != null)
    ///         ideo.culture = parms.forFaction.allowedCultures.RandomElement();
    ///     else
    ///         ideo.culture = DefDatabase&lt;CultureDef&gt;.AllDefsListForReading.RandomElement();
    ///
    ///   `allowedCultures` 를 선언하지 않은 세력은 **전체 문화 목록**에서 뽑는다.
    ///   우리 CultureDef 가 그 목록에 들어 있으므로 아무 세력이나 걸린다.
    ///   우리 세력 쪽은 문제가 없다. 둘 다 `allowedCultures` 를 선언해 두었다.
    ///
    /// [왜 CultureDef 를 없애지 못하는가]
    ///   인물 이름 생성기는 FactionDef 가 아니라 문화가 들고 있다. 우리 세력이
    ///   기업 직함과 상단 별칭으로 불리려면 전용 문화가 있어야 한다.
    ///   `CultureDef` 에는 세력 제한 필드가 없다(필드 목록 확인).
    ///   그래서 정의를 지우는 대신 잘못 배정된 경우만 되돌린다.
    ///
    /// [왜 되돌리는 것이 안전한가]
    ///   세력이 `allowedCultures` 로 우리 문화를 명시했다면 손대지 않는다.
    ///   그 경우는 의도된 배정이다. 그 외에는 우리 것을 뺀 나머지에서 다시 뽑으므로
    ///   바닐라가 원래 하던 것과 같은 결과가 된다.
    ///
    /// [플레이어 이념 편집기]
    ///   여기서는 무작위 생성만 가로챈다. 사용자가 편집기에서 직접 고르는 것은 막지 않는다.
    internal static class Patch_CultureLeakGuard
    {
        private static readonly string[] OwnCultureDefNames =
        {
            "MaidnoidAdventures_CultureUnica",
            "MaidnoidAdventures_CultureShenlong",
        };

        public static void TryInstall(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            System.Reflection.MethodInfo target = AccessTools.Method(
                typeof(IdeoFoundation),
                nameof(IdeoFoundation.RandomizeCulture));
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] IdeoFoundation.RandomizeCulture 를 찾지 못해 "
                    + "문화 누출 방지를 건너뛴다. 다른 세력 인물이 유니카·셴롱 이름을 "
                    + "쓸 수 있다.");
                return;
            }

            harmony.Patch(
                target,
                postfix: new HarmonyMethod(
                    AccessTools.Method(
                        typeof(Patch_CultureLeakGuard),
                        nameof(RandomizeCulturePostfix))));
        }

        private static void RandomizeCulturePostfix(
            IdeoFoundation __instance,
            IdeoGenerationParms parms)
        {
            CultureDef chosen = __instance?.ideo?.culture;
            if (chosen == null || !IsOwn(chosen))
            {
                return;
            }

            // 세력이 명시적으로 허용했다면 의도된 배정이다.
            List<CultureDef> allowed = parms.forFaction?.allowedCultures;
            if (allowed != null && allowed.Contains(chosen))
            {
                return;
            }

            List<CultureDef> pool = DefDatabase<CultureDef>
                .AllDefsListForReading
                .Where(culture => culture != null && !IsOwn(culture))
                .ToList();
            if (pool.Count == 0)
            {
                // 우리 것밖에 없는 구성이다. 되돌릴 곳이 없으므로 그대로 둔다.
                return;
            }

            __instance.ideo.culture = pool.RandomElement();
        }

        private static bool IsOwn(CultureDef culture)
        {
            string defName = culture?.defName;
            if (defName.NullOrEmpty())
            {
                return false;
            }

            for (int index = 0; index < OwnCultureDefNames.Length; index++)
            {
                if (defName == OwnCultureDefNames[index])
                {
                    return true;
                }
            }

            return false;
        }
    }
}
