using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidWorks
{
    // Corvina's plague mask. The comp owns the choice of sprite: drafted, or standing in rot
    // stink, tox gas or deadlife dust at or above the threshold, she wears the mask. Only the
    // pawn kind is swapped, so the race, links and bandwidth never change.
    public sealed class CompProperties_MaidMask : CompProperties
    {
        public PawnKindDef maskedKind;
        // Density (0 to 1) of any harmful gas that makes her put the mask on. Blind smoke is
        // left out: it is cover, not something a plague doctor guards against.
        public float gasThreshold = 0.4f;
        public int checkIntervalTicks = 30;

        public CompProperties_MaidMask() { compClass = typeof(CompMaidMask); }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (maskedKind == null) yield return "Maid mask needs a masked pawn kind.";
            else if (maskedKind.race != parentDef) yield return "Masked kind must use the same race.";
        }
    }

    public sealed class CompMaidMask : ThingComp
    {
        private CompProperties_MaidMask Props => (CompProperties_MaidMask)props;
        private Pawn Pawn => parent as Pawn;

        public bool Masked => Pawn?.kindDef == Props.maskedKind;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (Pawn != null) Apply(Pawn, WantsMask(Pawn));
        }

        public override void CompTickInterval(int delta)
        {
            base.CompTickInterval(delta);
            Pawn pawn = Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead) return;
            if (parent.IsHashIntervalTick(Props.checkIntervalTicks, delta)) Apply(pawn, WantsMask(pawn));
        }

        public override void Notify_Killed(Map prevMap, DamageInfo? dinfo = null)
        {
            base.Notify_Killed(prevMap, dinfo);
            // A resurrected corpse should come back with her face showing.
            if (Pawn != null) Apply(Pawn, false);
        }

        private bool WantsMask(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Dead) return false;
            if (pawn.Drafted) return true;
            Map map = pawn.Map;
            if (map?.gasGrid == null) return false;
            float threshold = Props.gasThreshold * 255f;
            IntVec3 cell = pawn.Position;
            return map.gasGrid.DensityAt(cell, GasType.RotStink) >= threshold
                || map.gasGrid.DensityAt(cell, GasType.ToxGas) >= threshold
                || map.gasGrid.DensityAt(cell, GasType.DeadlifeDust) >= threshold;
        }

        private void Apply(Pawn pawn, bool masked)
        {
            PawnKindDef wanted = masked ? Props.maskedKind : NormalKind();
            if (wanted == null || pawn.kindDef == wanted) return;
            pawn.kindDef = wanted;
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
        }

        private PawnKindDef NormalKind()
            => DefDatabase<PawnKindDef>.AllDefsListForReading.Find(
                   k => k.race == parent.def && k != Props.maskedKind && k.defName == parent.def.defName)
               ?? DefDatabase<PawnKindDef>.AllDefsListForReading.Find(k => k.race == parent.def && k != Props.maskedKind);
    }

    // Corvina's plague prescription: only a patient fighting an illness they can build immunity to.
    public sealed class CompProperties_AbilityPlaguePrescription : CompProperties_AbilityGiveHediff
    {
        public CompProperties_AbilityPlaguePrescription() { compClass = typeof(CompAbilityEffect_PlaguePrescription); }
    }

    public sealed class CompAbilityEffect_PlaguePrescription : CompAbilityEffect_GiveHediff
    {
        private bool IsPatient(LocalTargetInfo target)
        {
            Pawn p = target.Pawn;
            if (p == null || !p.Spawned || !p.RaceProps.IsFlesh || p.HostileTo(parent.pawn) || p.health?.hediffSet == null) return false;
            List<Hediff> hediffs = p.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i].TryGetComp<HediffComp_Immunizable>() != null && p.health.immunity.GetImmunity(hediffs[i].def) < 1f)
                    return true;
            }
            return false;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!IsPatient(target))
            {
                if (throwMessages)
                    Messages.Message("MW_PlaguePrescriptionInvalid".Translate(), target.Pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
            => IsPatient(target) && base.CanApplyOn(target, dest);
    }
}
