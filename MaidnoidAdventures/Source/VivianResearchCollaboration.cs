using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    [StaticConstructorOnStartup]
    public static class VivianResearchCompInjector
    {
        private const string VivianDefName = "Mech_Steelvivian";

        static VivianResearchCompInjector()
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(VivianDefName);
            if (def?.race == null || !def.race.IsMechanoid)
            {
                return;
            }

            InjectSkillBonusStages();

            if (def.comps == null)
            {
                def.comps = new List<CompProperties>();
            }

            for (int i = 0; i < def.comps.Count; i++)
            {
                if (def.comps[i] is CompProperties_VivianResearchProgress)
                {
                    return;
                }
            }

            def.comps.Add(new CompProperties_VivianResearchProgress());
        }

        // 열 권마다 메카노이드 스킬 +1 (최대 +4, 40권).
        // 스탯은 MechSkillLevelUtility가 결정한다: Gege 모드가 있으면 그쪽 스탯,
        // 없으면 자체 스탯(MaidnoidAdventures_MechSkillLevelOffset) + 자체 패치.
        private static void InjectSkillBonusStages()
        {
            StatDef skillStat = MechSkillLevelUtility.ActiveStat;
            HediffDef hediff = VivianResearchUtility.CollaborationHediff;
            if (skillStat == null || hediff?.stages == null)
            {
                return;
            }

            bool injected = false;
            for (int i = 0; i < hediff.stages.Count; i++)
            {
                HediffStage stage = hediff.stages[i];
                int bonus = System.Math.Min(4, (int)(stage.minSeverity / 10f));
                if (bonus <= 0)
                {
                    continue;
                }

                if (stage.statOffsets == null)
                {
                    stage.statOffsets = new List<StatModifier>();
                }

                stage.statOffsets.Add(new StatModifier { stat = skillStat, value = bonus });
                injected = true;
            }

            if (injected)
            {
                hediff.description += "\n\n" + "MaidnoidAdventures_VivianResearch_SkillBonusDesc".Translate();
            }
        }
    }

    public class CompProperties_VivianResearchProgress : CompProperties
    {
        public CompProperties_VivianResearchProgress()
        {
            compClass = typeof(Comp_VivianResearchProgress);
        }
    }

    public class Comp_VivianResearchProgress : ThingComp, IMaidnoidPersonalMissionStatus
    {
        public const int MaxSubmittedDossiers = 50;
        public const int SubmissionBatchSize = 10;
        public const int DirectSubmissionCount = 1;

        // 누적 10권에도 메이드단 프로토콜을 연다. 스토리에서는 0-3·0-4가 1권·3권이라
        // 이 기준에 닿기 전에 0-4 완료 마일스톤이 먼저 연다(MaidnoidCampaignMilestones).
        public const int ProtocolUnlockDossiers = 10;

        // 이 간격마다 연산 체계 확장(스킬 보너스 단계) 마일스톤 메시지를 보낸다.
        public const int MilestoneInterval = 10;

        private int submittedDossiers;

        public int SubmittedDossiers => submittedDossiers;
        public bool FullyCollaborating => submittedDossiers >= MaxSubmittedDossiers;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            EnsureCollaborationHediff();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref submittedDossiers, "submittedResearchDossiers", 0);
            if (submittedDossiers < 0)
            {
                submittedDossiers = 0;
            }
            else if (submittedDossiers > MaxSubmittedDossiers)
            {
                submittedDossiers = MaxSubmittedDossiers;
            }
        }

        public bool TrySubmitDossiers(int requestedCount, out int acceptedCount)
        {
            acceptedCount = System.Math.Min(
                System.Math.Max(0, requestedCount),
                MaxSubmittedDossiers - submittedDossiers);
            if (acceptedCount <= 0)
            {
                return false;
            }

            submittedDossiers += acceptedCount;
            EnsureCollaborationHediff();
            MaidnoidResearchSubmissionRouter.NotifyDossiersSubmitted(
                acceptedCount);
            if (submittedDossiers >= ProtocolUnlockDossiers)
            {
                MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
                progress?.UnlockVivianProtocol();
                // 10권마다 하위 기체 패키지가 한 단계 정밀해진다 (+2%p, 최대 5단계).
                progress?.SetVivianProtocolTier(submittedDossiers / MilestoneInterval);
            }
            return true;
        }

        public override string CompInspectStringExtra()
        {
            return GetPersonalMissionStatus();
        }

        public string GetPersonalMissionStatus()
        {
            string status = submittedDossiers > 0
                ? "MaidnoidAdventures_VivianResearch_Inspect".Translate(submittedDossiers, MaxSubmittedDossiers)
                : null;
            string exchange = FullyCollaborating
                ? VivianResearchDossierExchange.InspectLabel
                : null;
            return exchange.NullOrEmpty() ? status : status + "\n" + exchange;
        }

        public string GetCompactPersonalMissionStatus()
        {
            return "MaidnoidAdventures_RimHUD_VivianResearch".Translate(
                submittedDossiers,
                MaxSubmittedDossiers);
        }

        private void EnsureCollaborationHediff()
        {
            Pawn pawn = parent as Pawn;
            HediffDef hediffDef = VivianResearchUtility.CollaborationHediff;
            if (pawn?.health?.hediffSet == null || hediffDef == null)
            {
                return;
            }

            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
            if (submittedDossiers <= 0)
            {
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
                return;
            }

            if (hediff == null)
            {
                hediff = HediffMaker.MakeHediff(hediffDef, pawn);
                pawn.health.AddHediff(hediff);
            }

            hediff.Severity = submittedDossiers;
        }
    }

    public static class VivianResearchUtility
    {
        private const string VivianDefName = "Mech_Steelvivian";
        private const string DossierDefName = "MaidnoidAdventures_ResearchDossier";
        private const string JobDefName = "MaidnoidAdventures_GiveVivianResearchDossier";
        private const string CollaborationHediffDefName = "MaidnoidAdventures_VivianResearchCollaboration";

        private static ThingDef dossierDef;
        private static JobDef giveDossierJob;
        private static HediffDef collaborationHediff;

        public static HediffDef CollaborationHediff => collaborationHediff ?? (collaborationHediff = DefDatabase<HediffDef>.GetNamedSilentFail(CollaborationHediffDefName));

        public static ThingDef DossierDef => dossierDef
            ?? (dossierDef = DefDatabase<ThingDef>.GetNamedSilentFail(DossierDefName));

        public static bool IsSupportedVivian(Pawn pawn)
        {
            return MaidnoidFormSwitchUtility.MatchesFamily(
                pawn,
                VivianDefName);
        }

        public static Comp_VivianResearchProgress GetProgress(Pawn pawn)
        {
            return IsSupportedVivian(pawn) ? pawn.TryGetComp<Comp_VivianResearchProgress>() : null;
        }

        public static AcceptanceReport CanReceiveDossier(Pawn pawn)
        {
            Comp_VivianResearchProgress progress = GetProgress(pawn);
            if (progress == null)
            {
                return new AcceptanceReport("MaidnoidAdventures_VivianResearch_Unavailable".Translate());
            }

            if (progress.FullyCollaborating)
            {
                return new AcceptanceReport("MaidnoidAdventures_VivianResearch_Complete".Translate());
            }

            return true;
        }

        public static Thing FindReachableDossier(Pawn worker, int requiredCount)
        {
            if (worker?.Map == null)
            {
                return null;
            }

            ThingDef def = DossierDef;
            if (def == null)
            {
                return null;
            }

            List<Thing> dossiers = worker.Map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < dossiers.Count; i++)
            {
                Thing dossier = dossiers[i];
                if (dossier == null
                    || dossier.Destroyed
                    || dossier.stackCount < requiredCount
                    || dossier.IsForbidden(worker))
                {
                    continue;
                }

                if (worker.CanReserveAndReach(dossier, PathEndMode.ClosestTouch, Danger.Deadly))
                {
                    return dossier;
                }
            }

            return null;
        }

        public static JobDef GiveDossierJob => giveDossierJob ?? (giveDossierJob = DefDatabase<JobDef>.GetNamedSilentFail(JobDefName));

        public static int RequiredSubmissionCount(
            Comp_VivianResearchProgress progress)
        {
            return progress == null
                ? Comp_VivianResearchProgress.SubmissionBatchSize
                : System.Math.Min(
                    Comp_VivianResearchProgress.SubmissionBatchSize,
                    Comp_VivianResearchProgress.MaxSubmittedDossiers
                        - progress.SubmittedDossiers);
        }

        public static int PreferredDirectSubmissionCount(
            Pawn worker,
            Comp_VivianResearchProgress progress)
        {
            int remaining = progress == null
                ? Comp_VivianResearchProgress.MaxSubmittedDossiers
                : Comp_VivianResearchProgress.MaxSubmittedDossiers
                    - progress.SubmittedDossiers;

            // 스토리 임무가 10권보다 적게 요구하면(0-4의 3권 등) 그만큼을 먼저 전달한다.
            // 더미가 커도 임무에 필요한 양만 쓰고 나머지는 남긴다.
            int story = MaidnoidResearchSubmissionRouter.RemainingStoryDossiers;
            if (story > Comp_VivianResearchProgress.DirectSubmissionCount
                && story < Comp_VivianResearchProgress.SubmissionBatchSize
                && remaining >= story
                && FindReachableDossier(worker, story) != null)
            {
                return story;
            }

            if (remaining >= Comp_VivianResearchProgress.SubmissionBatchSize
                && FindReachableDossier(
                    worker,
                    Comp_VivianResearchProgress.SubmissionBatchSize) != null)
            {
                return Comp_VivianResearchProgress.SubmissionBatchSize;
            }

            return Comp_VivianResearchProgress.DirectSubmissionCount;
        }

        public static int RequiredOrbitalSubmissionCount(Map preferredMap)
        {
            int count = RequiredSubmissionCount(
                GetProgress(FindOrbitalSubmissionRecipient(preferredMap)));

            // 궤도 전송은 스토리 제출 임무 중에만 열린다. 임무가 요구하는 수가
            // 일반 10권 묶음보다 적으면(0-3의 1권, 0-4의 3권) 그 수만 보낸다.
            int story = MaidnoidResearchSubmissionRouter.RemainingStoryDossiers;
            return story > 0 ? System.Math.Min(count, story) : count;
        }

        public static bool TrySubmitOrbitalDossiers(
            Map preferredMap,
            int requestedCount,
            out int acceptedCount,
            out Pawn creditedVivian,
            out Comp_VivianResearchProgress creditedProgress)
        {
            creditedVivian = FindOrbitalSubmissionRecipient(preferredMap);
            creditedProgress = GetProgress(creditedVivian);
            if (creditedProgress?.TrySubmitDossiers(
                    requestedCount,
                    out acceptedCount) == true)
            {
                return true;
            }

            creditedVivian = null;
            creditedProgress = null;
            acceptedCount = System.Math.Max(0, requestedCount);
            MaidnoidResearchSubmissionRouter.NotifyDossiersSubmitted(
                acceptedCount);
            return false;
        }

        public static void NotifySubmissionMilestone(
            Pawn vivian,
            Comp_VivianResearchProgress progress)
        {
            if (vivian == null || progress == null)
            {
                return;
            }

            if (progress.FullyCollaborating)
            {
                Messages.Message(
                    "MaidnoidAdventures_VivianResearch_FullyCollaborating"
                        .Translate(vivian.LabelShort,
                            VivianResearchDossierExchange.DossiersPerSubcore),
                    vivian,
                    MessageTypeDefOf.PositiveEvent,
                    false);
            }
            else if (progress.SubmittedDossiers
                % Comp_VivianResearchProgress.MilestoneInterval == 0)
            {
                Messages.Message(
                    "MaidnoidAdventures_VivianResearch_Milestone".Translate(
                        vivian.LabelShort,
                        progress.SubmittedDossiers),
                    vivian,
                    MessageTypeDefOf.PositiveEvent,
                    false);
            }
        }

        private static Pawn FindOrbitalSubmissionRecipient(Map preferredMap)
        {
            IReadOnlyList<Pawn> localPawns =
                preferredMap?.mapPawns?.AllPawnsSpawned;
            if (localPawns != null)
            {
                for (int index = 0; index < localPawns.Count; index++)
                {
                    Pawn candidate = localPawns[index];
                    if (CanReceiveOrbitalSubmission(candidate))
                    {
                        return candidate;
                    }
                }
            }

            foreach (Pawn candidate in PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (candidate?.Map == preferredMap)
                {
                    continue;
                }

                if (CanReceiveOrbitalSubmission(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static bool CanReceiveOrbitalSubmission(Pawn candidate)
        {
            return candidate?.Faction == Faction.OfPlayer
                && !candidate.Dead
                && GetProgress(candidate)?.FullyCollaborating == false;
        }
    }

    public class FloatMenuOptionProvider_GiveVivianResearchDossier : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker == null || clickedPawn == null || !VivianResearchUtility.IsSupportedVivian(clickedPawn))
            {
                yield break;
            }

            if (worker.Faction != Faction.OfPlayer || worker.RaceProps?.Humanlike != true || worker.RaceProps.IsMechanoid || clickedPawn.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Comp_VivianResearchProgress progress =
                VivianResearchUtility.GetProgress(clickedPawn);
            if (progress?.FullyCollaborating == true)
            {
                yield return VivianResearchDossierExchange.CreateOption(
                    worker, clickedPawn);
                yield break;
            }

            int requiredCount =
                VivianResearchUtility.PreferredDirectSubmissionCount(
                    worker,
                    progress);
            string label = "MaidnoidAdventures_VivianResearch_Give"
                .Translate(clickedPawn.LabelShort, requiredCount);
            AcceptanceReport report = VivianResearchUtility.CanReceiveDossier(clickedPawn);
            if (!report.Accepted)
            {
                yield return new FloatMenuOption(label + " (" + report.Reason + ")", null);
                yield break;
            }

            if (VivianResearchUtility.FindReachableDossier(
                    worker,
                    requiredCount) == null)
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_VivianResearch_NoDossier"
                            .Translate(requiredCount)
                        + ")",
                    null);
                yield break;
            }

            yield return new FloatMenuOption(label, delegate
            {
                Comp_VivianResearchProgress currentProgress =
                    VivianResearchUtility.GetProgress(clickedPawn);
                int currentRequiredCount =
                    VivianResearchUtility.PreferredDirectSubmissionCount(
                        worker,
                        currentProgress);
                Thing dossier = VivianResearchUtility.FindReachableDossier(
                    worker,
                    currentRequiredCount);
                JobDef jobDef = VivianResearchUtility.GiveDossierJob;
                if (dossier == null || jobDef == null)
                {
                    return;
                }

                Job job = JobMaker.MakeJob(jobDef, dossier, clickedPawn);
                job.count = currentRequiredCount;
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.High, null, clickedPawn);
        }
    }

    public class JobDriver_GiveVivianResearchDossier : JobDriver
    {
        private const int ReviewTicks = 360;

        private Thing Dossier => job.GetTarget(TargetIndex.A).Thing;
        private Pawn Vivian => job.GetTarget(TargetIndex.B).Thing as Pawn;
        private bool IsSubcoreExchange => job.def.defName
            == VivianResearchDossierExchange.JobDefName;

        private bool CanCompleteDelivery => Vivian != null
            && (IsSubcoreExchange
                ? VivianResearchDossierExchange.CanExchange(Vivian).Accepted
                : VivianResearchUtility.CanReceiveDossier(Vivian).Accepted);

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(
                Dossier,
                job,
                1,
                job.count,
                null,
                errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(() => !CanCompleteDelivery);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, false, false, false);

            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch)
                .FailOn(() => pawn.carryTracker.CarriedThing == null || pawn.carryTracker.CarriedThing.Destroyed);

            yield return MaidnoidDeliveryUtility.HoldRecipientToil(pawn, () => Vivian);

            Toil review = Toils_General.Wait(ReviewTicks, TargetIndex.B);
            review.WithProgressBarToilDelay(TargetIndex.B);
            review.handlingFacing = true;
            review.tickAction = delegate
            {
                if (Vivian != null)
                {
                    pawn.rotationTracker.FaceTarget(Vivian);
                    Vivian.rotationTracker.FaceTarget(pawn);
                }
            };
            MaidnoidDeliveryUtility.AttachRelease(review, pawn, () => Vivian);
            yield return review;

            Toil finish = new Toil();
            finish.initAction = delegate
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (IsSubcoreExchange)
                {
                    if (!VivianResearchDossierExchange.TryExchangeCarriedDossiers(
                            pawn, Vivian, carried, job.count))
                    {
                        EndJobWith(JobCondition.Incompletable);
                    }
                    return;
                }

                Comp_VivianResearchProgress progress = VivianResearchUtility.GetProgress(Vivian);
                if (carried == null
                    || carried.Destroyed
                    || progress == null
                    || !progress.TrySubmitDossiers(
                        System.Math.Min(job.count, carried.stackCount),
                        out int acceptedCount))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Thing consumed = carried.SplitOff(acceptedCount);
                consumed.Destroy(DestroyMode.Vanish);
                FleckMaker.ThrowMetaIcon(Vivian.Position, Vivian.Map, FleckDefOf.Heart);

                Messages.Message(
                    (acceptedCount == 1
                        ? "MaidnoidAdventures_VivianResearch_Delivered"
                        : "MaidnoidAdventures_VivianResearch_DeliveredBatch")
                    .Translate(
                        pawn.LabelShort,
                        Vivian.LabelShort,
                        progress.SubmittedDossiers,
                        Comp_VivianResearchProgress.MaxSubmittedDossiers,
                        acceptedCount),
                    new LookTargets(pawn, Vivian),
                    MessageTypeDefOf.PositiveEvent,
                    false);

                VivianResearchUtility.NotifySubmissionMilestone(
                    Vivian,
                    progress);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
