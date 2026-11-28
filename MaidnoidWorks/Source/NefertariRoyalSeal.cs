using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    // Nefertari's royal seal: shut one allied mechanoid inside a lapis sarcophagus for a few seconds.
    // The hediff owns the whole effect. Its stage zeroes incoming damage, its comp stuns the pawn for
    // the same span and repairs part of the injuries when the seal lifts. The sarcophagus over the
    // pawn is a plain attached mote, so nothing here scans the map or patches the game.
    public sealed class CompProperties_AbilityRoyalSeal : CompProperties_AbilityEffect
    {
        public HediffDef sealHediff;
        public ThingDef sarcophagusMote;

        public CompProperties_AbilityRoyalSeal() { compClass = typeof(CompAbilityEffect_RoyalSeal); }

        public override IEnumerable<string> ConfigErrors(AbilityDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (sealHediff == null) yield return "Royal seal needs its seal hediff.";
        }
    }

    public sealed class CompAbilityEffect_RoyalSeal : CompAbilityEffect
    {
        private new CompProperties_AbilityRoyalSeal Props => (CompProperties_AbilityRoyalSeal)props;

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest) => Valid(target);

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn pawn = target.Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.RaceProps?.IsMechanoid != true
                || pawn.Faction == null || pawn.Faction != parent.pawn.Faction)
            {
                if (throwMessages)
                    Messages.Message("MW_RoyalSeal_NeedAllyMech".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }
            if (pawn.health.hediffSet.HasHediff(Props.sealHediff))
            {
                if (throwMessages)
                    Messages.Message("MW_RoyalSeal_AlreadySealed".Translate(pawn.LabelShort, pawn), pawn,
                        MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn pawn = target.Pawn;
            if (!Valid(target)) return;
            pawn.health.AddHediff(Props.sealHediff);
            if (Props.sarcophagusMote != null)
                MoteMaker.MakeAttachedOverlay(pawn, Props.sarcophagusMote, Vector3.zero);
        }
    }

    public sealed class HediffCompProperties_RoyalSealed : HediffCompProperties
    {
        // Share of each remaining injury repaired when the seal lifts.
        public float healFraction = 0.5f;

        public HediffCompProperties_RoyalSealed() { compClass = typeof(HediffComp_RoyalSealed); }
    }

    public sealed class HediffComp_RoyalSealed : HediffComp
    {
        private HediffCompProperties_RoyalSealed Props => (HediffCompProperties_RoyalSealed)props;

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            Pawn pawn = Pawn;
            if (pawn == null || pawn.Dead) return;
            int ticks = parent.TryGetComp<HediffComp_Disappears>()?.ticksToDisappear ?? 360;
            pawn.stances?.stunner?.StunFor(ticks, null, false, false);
            if (pawn.IsBurning()) pawn.GetAttachment(ThingDefOf.Fire)?.Destroy();
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            Pawn pawn = Pawn;
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null) return;
            pawn.stances?.stunner?.StopStun();
            var injuries = new List<Hediff_Injury>();
            pawn.health.hediffSet.GetHediffs(ref injuries, h => !h.IsPermanent());
            for (int i = 0; i < injuries.Count; i++)
                injuries[i].Heal(injuries[i].Severity * Props.healFraction);
        }
    }
}
