using System.Linq;
using RimWorld;
using Verse;

namespace MechBaby
{
    public static class MechBabyValidator
    {
        // 호환 메카노이드인지?
        public static bool IsValidMech(Pawn pawn)
        {
            if (pawn == null) return false;
            if (!pawn.RaceProps.IsMechanoid) return false;
            if (pawn.Faction != Faction.OfPlayer) return false;
            return pawn.def.HasModExtension<CompProperties_CanGestate>();
        }

        // 메카가 휴면 상태?
        public static bool IsDormant(Pawn mech)
        {
            if (mech == null) return false;

            CompCanBeDormant dormantComp = mech.GetComp<CompCanBeDormant>();
            if (dormantComp != null && !dormantComp.Awake) return true;

            try { if (mech.IsCharging()) return true; }
            catch { }

            string[] hediffCandidates = new[]
            {
                "SelfShutdown", "MechSelfShutdown",
                "MechanoidShutdown", "MechRecharging"
            };
            foreach (string name in hediffCandidates)
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(name);
                if (def != null && mech.health.hediffSet.HasHediff(def)) return true;
            }

            return mech.Downed;
        }

        // 자궁 hediff 3종 중 어느 것이든 (T1/T2/T3)
        public static Hediff GetAnyWombHediff(Pawn mech)
        {
            if (mech?.health?.hediffSet == null) return null;
            HediffDef t1 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled");
            HediffDef t2 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Bionic");
            HediffDef t3 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Archotech");
            foreach (Hediff h in mech.health.hediffSet.hediffs)
            {
                if (h.def == t1 || h.def == t2 || h.def == t3) return h;
            }
            return null;
        }

        public static bool HasWomb(Pawn mech)
            => GetAnyWombHediff(mech) != null;

        public static bool IsOvulating(Pawn mech)
            => mech?.health?.hediffSet?.HasHediff(MechBabyDefOf.MechBaby_Ovulation) == true;

        public static bool IsPregnant(Pawn mech)
        {
            if (mech?.health?.hediffSet == null) return false;
            if (mech.health.hediffSet.HasHediff(MechBabyDefOf.MechBaby_Gestation)) return true;
            HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
            if (readyDef != null && mech.health.hediffSet.HasHediff(readyDef)) return true;
            return false;
        }

        // 자궁 아이템이 유효한지? (모든 티어)
        public static bool IsValidWombItem(Thing thing)
        {
            if (thing == null || thing.Destroyed) return false;
            return thing.def.HasModExtension<WombTierExtension>();
        }

        // 정자 아이템이 유효한지?
        public static bool IsValidSpermItem(Thing thing)
            => thing != null && !thing.Destroyed
                && thing.def == MechBabyDefOf.MechBaby_HumanSperm;
    }
}
