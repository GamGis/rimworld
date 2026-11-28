using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidWorks
{
    // Aurea's cube resonance: a golden cube rises over the chosen cell, and every hostile humanlike
    // within the radius drops what it is doing and walks toward it for a few seconds. When the
    // pull ends the job simply expires and the pawn's own AI picks up the fight from where it
    // stands. Nothing is damaged, so the ability only buys position and time.
    public sealed class CompProperties_CubeResonance : CompProperties_AbilityEffect
    {
        public float radius = 4f;
        public int durationTicks = 240;
        public JobDef pullJob;
        public HediffDef pulledHediff;
        public ThingDef cubeMote;
        public ThingDef ringMote;
        public float ringRotationRate = 120f;

        public CompProperties_CubeResonance()
        {
            compClass = typeof(CompAbilityEffect_CubeResonance);
        }

        public override IEnumerable<string> ConfigErrors(AbilityDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (pullJob == null) yield return "Cube resonance needs a pull job.";
        }
    }

    public sealed class CompAbilityEffect_CubeResonance : CompAbilityEffect
    {
        private CompProperties_CubeResonance Props => (CompProperties_CubeResonance)props;

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Map map = parent.pawn.Map;
            // The range is the whole map, so a cell still under fog must not reveal or pull anything.
            if (map == null || !target.Cell.IsValid || !target.Cell.InBounds(map) || target.Cell.Fogged(map)
                || !target.Cell.Standable(map))
            {
                if (throwMessages)
                    Messages.Message("MW_CubeResonanceCell".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            GenDraw.DrawRadiusRing(target.Cell, Props.radius);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent.pawn;
            Map map = caster.Map;
            IntVec3 cube = target.Cell;
            if (map == null || !cube.InBounds(map)) return;

            caster.rotationTracker?.FaceCell(cube);
            SpawnVisuals(cube, map);

            var pulled = new List<Pawn>();
            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(cube, map, Props.radius, true))
            {
                if (thing is Pawn pawn && Affects(caster, pawn)) pulled.Add(pawn);
            }
            for (int i = 0; i < pulled.Count; i++) Pull(pulled[i], cube);
        }

        private static bool Affects(Pawn caster, Pawn pawn) =>
            pawn != caster && pawn.Spawned && !pawn.Dead && !pawn.Downed
            && pawn.RaceProps.Humanlike && pawn.jobs != null && pawn.HostileTo(caster);

        private void Pull(Pawn pawn, IntVec3 cube)
        {
            Job job = JobMaker.MakeJob(Props.pullJob, cube);
            // The tracker ends a job outright once expiryInterval passes when no override check is
            // requested, which hands control straight back to the pawn's think tree and lord duty.
            job.expiryInterval = Props.durationTicks;
            job.checkOverrideOnExpire = false;
            job.locomotionUrgency = LocomotionUrgency.Walk;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced, null, resumeCurJobAfterwards: false,
                cancelBusyStances: true);

            if (Props.pulledHediff != null)
            {
                Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(Props.pulledHediff);
                if (existing != null) pawn.health.RemoveHediff(existing);
                Hediff hediff = HediffMaker.MakeHediff(Props.pulledHediff, pawn);
                HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
                if (disappears != null) disappears.ticksToDisappear = Props.durationTicks;
                pawn.health.AddHediff(hediff);
            }
        }

        private void SpawnVisuals(IntVec3 cell, Map map)
        {
            if (Props.ringMote != null && MoteMaker.MakeStaticMote(cell, map, Props.ringMote) is MoteThrown rings)
                rings.rotationRate = Props.ringRotationRate;
            if (Props.cubeMote != null)
                MoteMaker.MakeStaticMote(cell, map, Props.cubeMote);
        }
    }

    // The pulled pawn walks toward the cube and then stands gazing at it until the job expires.
    public sealed class JobDriver_CubeResonancePull : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);

            Toil gaze = ToilMaker.MakeToil("CubeResonanceGaze");
            gaze.defaultCompleteMode = ToilCompleteMode.Never;
            gaze.handlingFacing = true;
            gaze.tickAction = () => pawn.rotationTracker.FaceCell(TargetA.Cell);
            yield return gaze;
        }
    }
}
