using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal static class MechlinkCommandAmplifierLabelPatch
    {
        internal static void TryInstall(Harmony harmony)
        {
            var labelGetter = AccessTools.PropertyGetter(
                typeof(Hediff_Level),
                nameof(Hediff_Level.Label));
            if (labelGetter == null)
            {
                return;
            }

            harmony.Patch(
                labelGetter,
                postfix: new HarmonyMethod(
                    typeof(MechlinkCommandAmplifierLabelPatch),
                    nameof(LabelPostfix)));
        }

        private static void LabelPostfix(
            Hediff_Level __instance,
            ref string __result)
        {
            if (__instance?.def != MaidnoidAdventuresDefOf
                    .MaidnoidAdventures_ReauthorizedCommandImplant)
            {
                return;
            }

            __result = __instance.def.label + " ("
                + "MaidnoidAdventures_EnemyCommand_AmplifierTier"
                    .Translate(__instance.level)
                + ")";
        }
    }

    public sealed class FloatMenuOptionProvider_ExtractBioAuthCommandImplant
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(
            Thing clickedThing,
            FloatMenuContext context)
        {
            Corpse corpse = clickedThing as Corpse;
            Pawn worker = context.FirstSelectedPawn;
            HediffDef implantDef =
                MaidnoidEnemyCommandUtility.CommandImplantDef;
            if (corpse?.InnerPawn?.health?.hediffSet == null
                || worker == null
                || implantDef == null
                || !corpse.InnerPawn.health.hediffSet.HasHediff(
                    implantDef))
            {
                return null;
            }

            string label =
                "MaidnoidAdventures_EnemyCommand_ExtractImplant"
                    .Translate();
            return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption(label, delegate
                {
                    Job job = JobMaker.MakeJob(
                        MaidnoidAdventuresDefOf
                            .MaidnoidAdventures_ExtractBioAuthCommandImplant,
                        corpse);
                    worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                }),
                worker,
                new LocalTargetInfo(corpse));
        }
    }

    public sealed class JobDriver_ExtractBioAuthCommandImplant : JobDriver
    {
        private const TargetIndex CorpseIndex = TargetIndex.A;
        private const int ExtractTicks = 300;

        private Corpse Corpse =>
            job.GetTarget(CorpseIndex).Thing as Corpse;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(
                Corpse,
                job,
                1,
                -1,
                null,
                errorOnFailed);
        }

        public override string GetReport()
        {
            return "MaidnoidAdventures_EnemyCommand_ExtractingImplant"
                .Translate();
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(CorpseIndex);
            this.FailOn(() => !HasExtractableImplant(Corpse));

            yield return Toils_Goto.GotoThing(
                CorpseIndex,
                PathEndMode.Touch);

            Toil extract = Toils_General
                .Wait(ExtractTicks, CorpseIndex)
                .WithProgressBarToilDelay(CorpseIndex)
                .WithEffect(() => EffecterDefOf.Surgery, CorpseIndex)
                .PlaySustainerOrSound(SoundDefOf.Recipe_Surgery)
                .PlaySoundAtEnd(SoundDefOf.Mechlink_Removed);
            extract.handlingFacing = true;
            yield return extract;

            Toil finish = ToilMaker.MakeToil(
                "ExtractBioAuthCommandImplant");
            finish.initAction = delegate
            {
                Pawn sourcePawn = Corpse?.InnerPawn;
                HediffDef implantDef =
                    MaidnoidEnemyCommandUtility.CommandImplantDef;
                if (implantDef == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Hediff implant = sourcePawn?.health?.hediffSet
                    ?.GetFirstHediffOfDef(
                        implantDef);
                if (implant == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                sourcePawn.health.RemoveHediff(implant);
                Thing recovered = ThingMaker.MakeThing(
                    MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_RecoveredBioAuthCommandImplant);
                GenPlace.TryPlaceThing(
                    recovered,
                    Corpse.Position,
                    Map,
                    ThingPlaceMode.Near);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }

        private static bool HasExtractableImplant(Corpse corpse)
        {
            HediffDef implantDef =
                MaidnoidEnemyCommandUtility.CommandImplantDef;
            return implantDef != null
                && corpse?.InnerPawn?.health?.hediffSet?.HasHediff(
                    implantDef) == true;
        }
    }
}
