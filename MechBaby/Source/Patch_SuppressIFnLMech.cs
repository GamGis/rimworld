using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace MechBaby
{
    // ============================================================
    //  IFnL가 함께 설치된 경우, IFnL의 메카 사랑 경로를 억제해
    //  MechBaby가 메카 상호작용의 단일 창구가 되게 한다.
    //
    //   - IntimacyGiver_MechSex.CanBeGivenTo  → false  (자율 AI 메카 섹스 차단)
    //   - FloatMenuOptionProvider_UseMech.AppliesInt → false (우클릭 "메카 사용" 숨김)
    //
    //  IFnL 메카는 기본 비활성 + 개발자가 deprioritize한 기능이라 덮어써도 무해.
    //  IFnL 미설치 시 어떤 패치도 등록되지 않음 (하드 의존성 0).
    //  인간↔인간 친밀도 등 IFnL의 나머지 기능은 전혀 건드리지 않음.
    //
    //  억제 여부는 설정으로 끌 수 있다. 패치 자체는 항상 걸어 두고 Postfix 안에서 설정을 읽으므로
    //  게임을 다시 시작하지 않아도 토글이 바로 반영된다. 끄면 IFnL의 메카 경로가 그대로 살아나며,
    //  그쪽은 담당 메카나이터·2인용 침대 조건이 없고 메카끼리도 성립한다.
    // ============================================================
    [StaticConstructorOnStartup]
    public static class Patch_SuppressIFnLMech
    {
        static Patch_SuppressIFnLMech()
        {
            try
            {
                Type giver = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.IntimacyGiver_MechSex");
                Type menu  = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.FloatMenuOptionProvider_UseMech");
                if (giver == null && menu == null) return; // IFnL 미설치 → 무동작

                var harmony = new Harmony("GamGi.MechBaby.IFnLSuppress");
                var postfix = new HarmonyMethod(typeof(Patch_SuppressIFnLMech), nameof(ForceFalse));

                if (giver != null)
                {
                    MethodInfo m = AccessTools.Method(giver, "CanBeGivenTo");
                    if (m != null && m.ReturnType == typeof(bool))
                        harmony.Patch(m, postfix: postfix);
                }

                if (menu != null)
                {
                    MethodInfo m = AccessTools.Method(menu, "AppliesInt");
                    if (m != null && m.ReturnType == typeof(bool))
                        harmony.Patch(m, postfix: postfix);
                }

                Log.Message("[MechBaby] IFnL detected. IFnL mech lovin' paths are suppressed while the setting is on.");
            }
            catch (Exception e)
            {
                Log.Warning("[MechBaby] IFnL mech suppression failed: " + e.Message);
            }
        }

        // 공용 Postfix: 설정이 켜져 있을 때만 bool 반환값을 false로 강제한다.
        // 설정을 끄면 아무것도 하지 않으므로 IFnL 원래 판정이 그대로 통과한다.
        public static void ForceFalse(ref bool __result)
        {
            if (!MechBabyMod.SuppressIFnLMechPathsOn) return;
            __result = false;
        }
    }
}
