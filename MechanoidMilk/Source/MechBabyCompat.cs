using Verse;

namespace MechanoidMilk
{
    // ============================================================
    //  Mechanoid Baby 모드 호환 헬퍼
    //  - 모드 활성화 여부 캐시
    //  - 메카의 임신/출산 hediff 확인
    // ============================================================
    [StaticConstructorOnStartup]
    public static class MechBabyCompat
    {
        public static readonly bool IsMechBabyLoaded;
        public static readonly HediffDef GestationHediff;       // 임신 중
        public static readonly HediffDef ReadyToBirthHediff;    // 출산 준비 완료
        public static readonly HediffDef ParentHediff;          // 출산 경험 있음

        static MechBabyCompat()
        {
            // 메카아기 모드 활성화 여부 (packageId 기준)
            IsMechBabyLoaded = false;
            foreach (ModContentPack mod in LoadedModManager.RunningMods)
            {
                if (mod.PackageIdPlayerFacing == "GG.mechBaby"
                    || mod.PackageId == "gg.mechbaby")
                {
                    IsMechBabyLoaded = true;
                    break;
                }
            }

            // 모성 hediff 캐시 (활성 시에만)
            if (IsMechBabyLoaded)
            {
                GestationHediff = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_Gestation");
                ReadyToBirthHediff = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
                ParentHediff = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_Parent");
                Log.Message($"[MechanoidMilk] MechBaby compat loaded (Gestation={GestationHediff != null}, ReadyToBirth={ReadyToBirthHediff != null}, Parent={ParentHediff != null})");
            }
        }

        // 임신했거나 출산 경험이 있는 메카인지?
        // (임신 시작 시점부터 = MechBaby_Gestation 또는 MechBaby_ReadyToBirth 또는 MechBaby_Parent 중 하나라도)
        public static bool HasMotherhood(Pawn mech)
        {
            if (!IsMechBabyLoaded) return true; // 모드 없으면 제한 없음
            if (mech?.health?.hediffSet == null) return false;

            HediffSet hs = mech.health.hediffSet;
            if (GestationHediff != null && hs.HasHediff(GestationHediff)) return true;
            if (ReadyToBirthHediff != null && hs.HasHediff(ReadyToBirthHediff)) return true;
            if (ParentHediff != null && hs.HasHediff(ParentHediff)) return true;

            return false;
        }
    }
}
