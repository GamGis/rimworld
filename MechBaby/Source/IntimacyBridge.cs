using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace MechBaby
{
    // ============================================================
    //  메카 사랑 완료 시 IFnL / RomanceOnTheRim 의 욕구를 채워준다.
    //   - soft 연동: 해당 모드가 깔려 있을 때만 작동, 없으면 무동작.
    //   - 모드 내부 메서드 시그니처에 의존하지 않고 Need 레벨을 직접 만족시켜
    //     버전 변화·파트너 유효성 검증에 휘둘리지 않음.
    //   - 욕구의 주체는 인간(메카나이터). 메카는 해당 욕구가 없음.
    // ============================================================
    public static class IntimacyBridge
    {
        // --- IFnL (Intimacy: Friends 'n' Lovers) ---
        private static bool _ifnlChecked;
        private static Type _needIntimacyType;   // LoveyDoveySexWithEuterpe.Need_Intimacy (def: SEX_Intimacy)

        // --- RomanceOnTheRim ---
        private static bool _rotrChecked;
        private static NeedDef _romanceNeedDef;  // RomanceOnTheRim_Need_Romance

        /// <summary>메카 사랑 완료 시 호출. 인간의 친밀도/연애 욕구를 만족시킨다.</summary>
        public static void SatisfyFromMechLovin(Pawn human)
        {
            if (human?.needs == null) return;
            TrySatisfyIntimacy(human);
            TrySatisfyRomance(human);
        }

        private static void TrySatisfyIntimacy(Pawn human)
        {
            if (!_ifnlChecked)
            {
                _ifnlChecked = true;
                try
                {
                    Assembly asm = FindAssembly("LoveyDoveySexWithEuterpe");
                    if (asm != null)
                        _needIntimacyType = asm.GetType("LoveyDoveySexWithEuterpe.Need_Intimacy");
                    if (_needIntimacyType != null)
                        Log.Message("[MechBaby] IFnL detected — mech lovin' will satisfy intimacy need.");
                }
                catch (Exception e) { Log.Warning("[MechBaby] IFnL bridge init failed: " + e.Message); }
            }
            if (_needIntimacyType == null) return;

            try
            {
                List<Need> needs = human.needs.AllNeeds;
                for (int i = 0; i < needs.Count; i++)
                {
                    if (_needIntimacyType.IsInstanceOfType(needs[i]))
                    {
                        needs[i].CurLevelPercentage = 1f;
                        break;
                    }
                }
            }
            catch { }
        }

        private static void TrySatisfyRomance(Pawn human)
        {
            if (!_rotrChecked)
            {
                _rotrChecked = true;
                try
                {
                    if (FindAssembly("RomanceOnTheRim") != null)
                    {
                        _romanceNeedDef = DefDatabase<NeedDef>.GetNamedSilentFail("RomanceOnTheRim_Need_Romance");
                        if (_romanceNeedDef != null)
                            Log.Message("[MechBaby] RomanceOnTheRim detected — mech lovin' will satisfy romance need.");
                    }
                }
                catch (Exception e) { Log.Warning("[MechBaby] RotR bridge init failed: " + e.Message); }
            }
            if (_romanceNeedDef == null) return;

            try
            {
                Need need = human.needs.TryGetNeed(_romanceNeedDef);
                if (need != null) need.CurLevelPercentage = 1f;
            }
            catch { }
        }

        private static Assembly FindAssembly(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name) return a;
            return null;
        }
    }
}
