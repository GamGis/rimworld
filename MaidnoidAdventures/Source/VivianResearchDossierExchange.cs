using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    // A separate post-cap transaction: never credits research progress or story submissions.
    internal static class VivianResearchDossierExchange
    {
        public const int DossiersPerSubcore = 20;
        public const string JobDefName =
            "MaidnoidAdventures_ExchangeVivianResearchDossiers";

        private static ThingDef subcoreDef;
        private static JobDef exchangeJob;

        private static ThingDef SubcoreDef => subcoreDef
            ?? (subcoreDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                "Subcorevivian"));

        private static JobDef ExchangeJob => exchangeJob
            ?? (exchangeJob = DefDatabase<JobDef>.GetNamedSilentFail(JobDefName));

        public static string InspectLabel => SubcoreDef == null
            ? null
            : "MaidnoidAdventures_VivianResearch_ExchangeInspect"
                .Translate(DossiersPerSubcore, SubcoreDef.LabelCap);

        public static AcceptanceReport CanExchange(Pawn vivian)
        {
            if (VivianResearchUtility.GetProgress(vivian)
                    ?.FullyCollaborating != true)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_VivianResearch_ExchangeNeedFull"
                        .Translate(Comp_VivianResearchProgress.MaxSubmittedDossiers));
            }

            if (!vivian.Spawned || vivian.Dead
                || vivian.Faction != Faction.OfPlayer
                || SubcoreDef == null || ExchangeJob == null)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_VivianResearch_ExchangeUnavailable"
                        .Translate());
            }

            return true;
        }

        public static FloatMenuOption CreateOption(Pawn worker, Pawn vivian)
        {
            string label = "MaidnoidAdventures_VivianResearch_Exchange"
                .Translate(vivian.LabelShort, DossiersPerSubcore);
            AcceptanceReport report = CanExchange(vivian);
            if (!report.Accepted)
            {
                return new FloatMenuOption(label + " (" + report.Reason + ")", null);
            }

            if (VivianResearchUtility.FindReachableDossier(
                    worker, DossiersPerSubcore) == null)
            {
                return new FloatMenuOption(
                    label + " ("
                        + "MaidnoidAdventures_VivianResearch_ExchangeNoDossiers"
                            .Translate(DossiersPerSubcore)
                        + ")",
                    null);
            }

            return new FloatMenuOption(label, delegate
            {
                if (!CanExchange(vivian).Accepted)
                {
                    return;
                }

                Thing dossier = VivianResearchUtility.FindReachableDossier(
                    worker, DossiersPerSubcore);
                JobDef jobDef = ExchangeJob;
                if (dossier == null || jobDef == null)
                {
                    return;
                }

                Job job = JobMaker.MakeJob(jobDef, dossier, vivian);
                job.count = DossiersPerSubcore;
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.High, null, vivian);
        }

        public static bool TryExchangeCarriedDossiers(
            Pawn worker, Pawn vivian, Thing carried, int requestedCount)
        {
            if (worker == null || worker.Map != vivian?.Map
                || worker.Faction != Faction.OfPlayer
                || !CanExchange(vivian).Accepted
                || requestedCount != DossiersPerSubcore
                || carried == null || carried.Destroyed
                || carried != worker.carryTracker?.CarriedThing
                || carried.def != VivianResearchUtility.DossierDef
                || carried.stackCount < DossiersPerSubcore)
            {
                return false;
            }

            // Place first so a failed reward placement never eats the payment.
            // Placement and payment run in the same instant toil, with no saved
            // intermediate claim/counter or background reward loop.
            Thing subcore = ThingMaker.MakeThing(SubcoreDef);
            if (!GenPlace.TryPlaceThing(
                    subcore, vivian.Position, vivian.Map, ThingPlaceMode.Near))
            {
                if (!subcore.Destroyed)
                {
                    subcore.Destroy(DestroyMode.Vanish);
                }

                Messages.Message(
                    "MaidnoidAdventures_VivianResearch_ExchangePlacementFailed"
                        .Translate(),
                    vivian,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            carried.SplitOff(DossiersPerSubcore).Destroy(DestroyMode.Vanish);
            Messages.Message(
                "MaidnoidAdventures_VivianResearch_Exchanged"
                    .Translate(worker.LabelShort, vivian.LabelShort,
                        DossiersPerSubcore, SubcoreDef.LabelCap),
                new LookTargets(worker, vivian),
                MessageTypeDefOf.PositiveEvent,
                false);
            return true;
        }
    }
}
