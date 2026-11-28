using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    [DefOf]
    public static class MaidnoidAdventuresDefOf
    {
        public static HediffDef MaidnoidAdventures_SortieCoreResonance;
        public static JobDef MaidnoidAdventures_GiveSortieCore;
        public static JobDef MaidnoidAdventures_DeliverSupportSubcore;
        public static JobDef MaidnoidAdventures_SpendTimeWithMaidnoid;
        public static JobDef MaidnoidAdventures_JoinMaidnoidLeisure;
        public static JobDef MaidnoidAdventures_TalkToMaidnoid;
        public static JobDef MaidnoidAdventures_CalmNilokesis;
        public static JobDef MaidnoidAdventures_ExtractBioAuthCommandImplant;
        public static JobDef MaidnoidAdventures_RefitMaidnoidLineage;
        public static JobDef MaidnoidAdventures_IntegrateMaidnoidLineage;
        public static JobDef MaidnoidAdventures_RefitMaidnoidDecisive;
        public static HediffDef MaidnoidAdventures_ReauthorizedCommandImplant;
        public static ThingDef MaidnoidAdventures_RecoveredBioAuthCommandImplant;
        public static ThoughtDef MaidnoidAdventures_NamedMaidnoidLeisure;

        static MaidnoidAdventuresDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MaidnoidAdventuresDefOf));
        }
    }

    [StaticConstructorOnStartup]
    public static class SortieCoreCompInjector
    {
        private static readonly string[] SupportedDefNames =
        {
            "Mech_Sortie",
            "Mech_SortieBuster"
        };

        static SortieCoreCompInjector()
        {
            for (int i = 0; i < SupportedDefNames.Length; i++)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(SupportedDefNames[i]);
                if (def?.race == null || !def.race.IsMechanoid)
                {
                    continue;
                }

                if (def.comps == null)
                {
                    def.comps = new List<CompProperties>();
                }

                bool alreadyAdded = false;
                for (int j = 0; j < def.comps.Count; j++)
                {
                    if (def.comps[j] is CompProperties_SortieCoreProgress)
                    {
                        alreadyAdded = true;
                        break;
                    }
                }

                if (!alreadyAdded)
                {
                    def.comps.Add(new CompProperties_SortieCoreProgress());
                }
            }
        }
    }

    public class CompProperties_SortieCoreProgress : CompProperties
    {
        public CompProperties_SortieCoreProgress()
        {
            compClass = typeof(Comp_SortieCoreProgress);
        }
    }

    public class Comp_SortieCoreProgress : ThingComp, IMaidnoidPersonalMissionStatus
    {
        public const int MaxRecoveredCores = 10;

        private int recoveredCores;

        public int RecoveredCores => recoveredCores;
        public bool FullyRestored => recoveredCores >= MaxRecoveredCores;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            EnsureResonanceHediff();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref recoveredCores, "recoveredCores", 0);
            if (recoveredCores < 0)
            {
                recoveredCores = 0;
            }
            else if (recoveredCores > MaxRecoveredCores)
            {
                recoveredCores = MaxRecoveredCores;
            }
        }

        public bool TryRestoreOneCore()
        {
            if (FullyRestored)
            {
                return false;
            }

            recoveredCores++;
            EnsureResonanceHediff();
            // 코어 1개당 프로토콜 1단계 (피해 -0.01씩, 최대 10단계).
            MaidCorpsProtocolUtility.Progress?.SetSortieProtocolTier(recoveredCores);
            return true;
        }

        public override string CompInspectStringExtra()
        {
            return GetPersonalMissionStatus();
        }

        public string GetPersonalMissionStatus()
        {
            return recoveredCores > 0
                ? "MaidnoidAdventures_SortieCore_Inspect".Translate(recoveredCores, MaxRecoveredCores)
                : null;
        }

        public string GetCompactPersonalMissionStatus()
        {
            return "MaidnoidAdventures_RimHUD_SortieCore".Translate(
                recoveredCores,
                MaxRecoveredCores);
        }

        private void EnsureResonanceHediff()
        {
            Pawn pawn = parent as Pawn;
            if (pawn?.health?.hediffSet == null || MaidnoidAdventuresDefOf.MaidnoidAdventures_SortieCoreResonance == null)
            {
                return;
            }

            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(MaidnoidAdventuresDefOf.MaidnoidAdventures_SortieCoreResonance);
            if (recoveredCores <= 0)
            {
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
                return;
            }

            if (hediff == null)
            {
                hediff = HediffMaker.MakeHediff(MaidnoidAdventuresDefOf.MaidnoidAdventures_SortieCoreResonance, pawn);
                pawn.health.AddHediff(hediff);
            }

            hediff.Severity = recoveredCores;
        }
    }

    public static class SortieCoreUtility
    {
        private const string CoreDefName = "Subcorelion";

        public static bool IsSupportedSortie(Pawn pawn)
        {
            if (pawn?.def?.defName == null)
            {
                return false;
            }

            return pawn.def.defName == "Mech_Sortie" || pawn.def.defName == "Mech_SortieBuster";
        }

        public static Comp_SortieCoreProgress GetProgress(Pawn pawn)
        {
            return IsSupportedSortie(pawn) ? pawn.TryGetComp<Comp_SortieCoreProgress>() : null;
        }

        public static AcceptanceReport CanReceiveCore(Pawn pawn)
        {
            Comp_SortieCoreProgress progress = GetProgress(pawn);
            if (progress == null)
            {
                return new AcceptanceReport("MaidnoidAdventures_SortieCore_Unavailable".Translate());
            }

            if (progress.FullyRestored)
            {
                return new AcceptanceReport("MaidnoidAdventures_SortieCore_Complete".Translate());
            }

            return true;
        }

        public static Thing FindReachableCore(Pawn worker)
        {
            if (worker?.Map == null)
            {
                return null;
            }

            ThingDef coreDef = DefDatabase<ThingDef>.GetNamedSilentFail(CoreDefName);
            if (coreDef == null)
            {
                return null;
            }

            List<Thing> cores = worker.Map.listerThings.ThingsOfDef(coreDef);
            for (int i = 0; i < cores.Count; i++)
            {
                Thing core = cores[i];
                if (core == null || core.Destroyed || core.IsForbidden(worker))
                {
                    continue;
                }

                if (worker.CanReserveAndReach(core, PathEndMode.ClosestTouch, Danger.Deadly))
                {
                    return core;
                }
            }

            return null;
        }
    }

    public class FloatMenuOptionProvider_GiveSortieCore : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker == null || clickedPawn == null || !SortieCoreUtility.IsSupportedSortie(clickedPawn))
            {
                yield break;
            }

            if (worker.Faction != Faction.OfPlayer || worker.RaceProps?.Humanlike != true || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            if (clickedPawn.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            string label = "MaidnoidAdventures_SortieCore_Give".Translate(clickedPawn.LabelShort);
            AcceptanceReport report = SortieCoreUtility.CanReceiveCore(clickedPawn);
            if (!report.Accepted)
            {
                yield return new FloatMenuOption(label + " (" + report.Reason + ")", null);
                yield break;
            }

            if (SortieCoreUtility.FindReachableCore(worker) == null)
            {
                yield return new FloatMenuOption(label + " (" + "MaidnoidAdventures_SortieCore_NoCore".Translate() + ")", null);
                yield break;
            }

            yield return new FloatMenuOption(label, delegate
            {
                Thing core = SortieCoreUtility.FindReachableCore(worker);
                if (core == null)
                {
                    return;
                }

                Job job = JobMaker.MakeJob(MaidnoidAdventuresDefOf.MaidnoidAdventures_GiveSortieCore, core, clickedPawn);
                job.count = 1;
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.High, null, clickedPawn);
        }
    }

    public class JobDriver_GiveSortieCore : JobDriver
    {
        private const int TransferTicks = 240;

        private Thing Core => job.GetTarget(TargetIndex.A).Thing;
        private Pawn Sortie => job.GetTarget(TargetIndex.B).Thing as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Core, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(() => Sortie == null || !SortieCoreUtility.CanReceiveCore(Sortie).Accepted);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, false, false, false);

            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch)
                .FailOn(() => pawn.carryTracker.CarriedThing == null || pawn.carryTracker.CarriedThing.Destroyed);

            yield return MaidnoidDeliveryUtility.HoldRecipientToil(pawn, () => Sortie);

            Toil transfer = Toils_General.Wait(TransferTicks, TargetIndex.B);
            transfer.WithProgressBarToilDelay(TargetIndex.B);
            transfer.handlingFacing = true;
            transfer.tickAction = delegate
            {
                if (Sortie != null)
                {
                    pawn.rotationTracker.FaceTarget(Sortie);
                    Sortie.rotationTracker.FaceTarget(pawn);
                }
            };
            MaidnoidDeliveryUtility.AttachRelease(transfer, pawn, () => Sortie);
            yield return transfer;

            Toil finish = new Toil();
            finish.initAction = delegate
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                Comp_SortieCoreProgress progress = SortieCoreUtility.GetProgress(Sortie);
                if (carried == null || carried.Destroyed || progress == null || !progress.TryRestoreOneCore())
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Thing consumed = carried.SplitOff(1);
                consumed.Destroy(DestroyMode.Vanish);
                FleckMaker.ThrowMetaIcon(Sortie.Position, Sortie.Map, FleckDefOf.Heart);

                Messages.Message(
                    "MaidnoidAdventures_SortieCore_Delivered".Translate(pawn.LabelShort, Sortie.LabelShort, progress.RecoveredCores, Comp_SortieCoreProgress.MaxRecoveredCores),
                    new LookTargets(pawn, Sortie),
                    MessageTypeDefOf.PositiveEvent,
                    false);

                if (progress.FullyRestored)
                {
                    Messages.Message(
                        "MaidnoidAdventures_SortieCore_FullyRestored".Translate(Sortie.LabelShort),
                        Sortie,
                        MessageTypeDefOf.PositiveEvent,
                        false);

                    Messages.Message(
                        "MaidnoidAdventures_SortieCore_TraumaReady"
                            .Translate(Sortie.LabelShort),
                        Sortie,
                        MessageTypeDefOf.NeutralEvent,
                        false);
                }
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
