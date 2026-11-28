using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    public enum MaidnoidAzurRouteKind
    {
        Emi,
        Toxic
    }

    internal static class MaidnoidAzurChapterTwoUtility
    {
        public const string LinkQuestDefName =
            "MaidnoidAdventures_AzurLink";
        public const string ReportQuestDefName =
            "MaidnoidAdventures_AzurAirspaceReport";
        public const string AzurDefName = "Mech_Azurtrail";

        public static bool HasBasicMechtech()
        {
            ResearchProjectDef research =
                DefDatabase<ResearchProjectDef>.GetNamedSilentFail(
                    "BasicMechtech");
            return research?.IsFinished == true;
        }

        public static Map FindSurfaceHomeMap()
        {
            Map fallback = null;
            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map == null || !map.IsPlayerHome || map.IsPocketMap)
                {
                    continue;
                }

                fallback ??= map;
                bool isSpace = map.Tile.Valid
                    && map.Tile.LayerDef?.isSpace == true;
                if (!isSpace)
                {
                    return map;
                }
            }

            return fallback;
        }

        public static bool IsAzur(Pawn pawn)
        {
            return pawn?.Faction == Faction.OfPlayer
                && MaidnoidFormSwitchUtility.MatchesFamily(
                    pawn, AzurDefName);
        }
    }

    public sealed class QuestPart_MaidnoidAzurLink
        : QuestPartActivable
    {
        public int calibrationTicks = 15000;

        private int accumulatedTicks;
        private int lastCheckedTick = -1;
        private bool completed;
        private bool arrivalFailureReported;

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_AzurLink_Complete"
                        .Translate();
                }

                if (!MaidnoidChapterZeroUtility.HasPlayerCommandEndpoint())
                {
                    return "MaidnoidAdventures_AzurLink_NeedMechlink"
                        .Translate();
                }

                if (!MaidnoidAzurChapterTwoUtility.HasBasicMechtech())
                {
                    return "MaidnoidAdventures_AzurLink_NeedResearch"
                        .Translate();
                }

                if (!MaidnoidChapterZeroUtility.HasPoweredCommsConsole())
                {
                    return "MaidnoidAdventures_AzurLink_NeedConsole"
                        .Translate();
                }

                float progress = calibrationTicks <= 0
                    ? 1f
                    : (float)accumulatedTicks / calibrationTicks;
                return "MaidnoidAdventures_AzurLink_Progress"
                    .Translate(progress.ToStringPercent());
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (lastCheckedTick < 0)
            {
                lastCheckedTick = now;
                return;
            }

            int elapsed = now - lastCheckedTick;
            lastCheckedTick = now;
            if (!MaidnoidChapterZeroUtility.HasPlayerCommandEndpoint()
                || !MaidnoidAzurChapterTwoUtility.HasBasicMechtech()
                || !MaidnoidChapterZeroUtility.HasPoweredCommsConsole())
            {
                return;
            }

            accumulatedTicks += elapsed;
            if (accumulatedTicks < calibrationTicks)
            {
                return;
            }

            Map map = MaidnoidAzurChapterTwoUtility.FindSurfaceHomeMap();
            if (map == null || !AzurtrailArrivalAdapter.TryGrantScenarioAzur(map))
            {
                if (!arrivalFailureReported)
                {
                    arrivalFailureReported = true;
                    Messages.Message(
                        "MaidnoidAdventures_AzurLink_ArrivalRetry"
                            .Translate(),
                        MessageTypeDefOf.RejectInput,
                        false);
                }
                return;
            }

            completed = true;
            Find.LetterStack?.ReceiveLetter(
                "MaidnoidAdventures_AzurLink_ArrivalLabel".Translate(),
                "MaidnoidAdventures_AzurLink_ArrivalText".Translate(),
                LetterDefOf.PositiveEvent,
                new TargetInfo(map.Center, map));
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref calibrationTicks,
                "calibrationTicks",
                15000);
            Scribe_Values.Look(
                ref accumulatedTicks,
                "accumulatedTicks",
                0);
            Scribe_Values.Look(
                ref lastCheckedTick,
                "lastCheckedTick",
                -1);
            Scribe_Values.Look(ref completed, "completed", false);
            Scribe_Values.Look(
                ref arrivalFailureReported,
                "arrivalFailureReported",
                false);
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            calibrationTicks = 60;
        }
    }

    public sealed class QuestNode_MaidnoidAzurLink : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int calibrationTicks = 15000;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.AzurContactUnlocked)
                && progress.HasMilestone(
                    MaidnoidMilestone.ReturnRosterOpened)
                && !progress.HasMilestone(
                    MaidnoidMilestone.AzurLinkEstablished)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidAzurLink
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                calibrationTicks = calibrationTicks
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestNode_MaidnoidPrepareAzurRoute : QuestNode
    {
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";

        public MaidnoidAzurRouteKind routeKind;
        public string factionStoreAs = "siteFaction";
        public string sitePartsStoreAs = "sitePartDefs";
        public string targetDefStoreAs = "routeTargetDefName";

        protected override bool TestRunInt(Slate slate)
        {
            return TryResolve(
                out _,
                out SitePartDef causerPart,
                out SitePartDef escortPart,
                out ThingDef target)
                && causerPart != null
                && escortPart != null
                && target != null;
        }

        protected override void RunInt()
        {
            if (!TryResolve(
                    out Faction faction,
                    out SitePartDef causerPart,
                    out SitePartDef escortPart,
                    out ThingDef target))
            {
                return;
            }

            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            slate.Set(factionStoreAs, faction);
            var siteParts = new List<SitePartDef> { causerPart, escortPart };
            // 독성 회랑의 현장 회수품은 MA 전용 표식 파트에 묶여 있다. 바닐라 ToxicSpewer
            // 파트를 쓰는 Royalty 환경에서도 회수품이 생성되도록 표식을 함께 붙인다.
            if (routeKind == MaidnoidAzurRouteKind.Toxic)
            {
                SitePartDef salvage = DefDatabase<SitePartDef>.GetNamedSilentFail(
                    "MaidnoidAdventures_AzurToxicRouteSalvage");
                if (salvage != null)
                {
                    siteParts.Add(salvage);
                }
            }

            slate.Set(sitePartsStoreAs, siteParts);
            slate.Set(targetDefStoreAs, target.defName);
            slate.Set("problemCauserLabel", target.LabelCap.ToString());
        }

        private bool TryResolve(
            out Faction faction,
            out SitePartDef causerPart,
            out SitePartDef escortPart,
            out ThingDef target)
        {
            string factionDefName = routeKind == MaidnoidAzurRouteKind.Emi
                ? ShenlongFactionDefName
                : UnicaFactionDefName;
            string royaltyDefName =
                routeKind == MaidnoidAzurRouteKind.Emi
                    ? "EMIDynamo"
                    : "ToxicSpewer";
            string fallbackDefName =
                routeKind == MaidnoidAzurRouteKind.Emi
                    ? "MaidnoidAdventures_FallbackEMIJammer"
                    : "MaidnoidAdventures_FallbackToxicJammer";

            faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    factionDefName);
            escortPart =
                DefDatabase<SitePartDef>.GetNamedSilentFail("Outpost");
            string selectedDefName = fallbackDefName;
            if (ModsConfig.RoyaltyActive
                && DefDatabase<SitePartDef>.GetNamedSilentFail(
                    royaltyDefName) != null
                && DefDatabase<ThingDef>.GetNamedSilentFail(
                    royaltyDefName) != null)
            {
                selectedDefName = royaltyDefName;
            }

            causerPart =
                DefDatabase<SitePartDef>.GetNamedSilentFail(
                    selectedDefName);
            target =
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    selectedDefName);
            return faction != null
                && causerPart != null
                && escortPart != null
                && target != null;
        }
    }

    public sealed class GenStep_MaidnoidRouteJammer : GenStep
    {
        public ThingDef causerDef;

        public override int SeedPart => 17294163;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (map == null || causerDef == null)
            {
                return;
            }

            IntVec3 cell = CellFinder.FindNoWipeSpawnLocNear(
                map.Center,
                map,
                causerDef,
                Rot4.North,
                30);
            Thing thing = ThingMaker.MakeThing(causerDef);
            thing.SetFaction(map.ParentFaction);
            GenSpawn.Spawn(
                thing,
                cell.IsValid ? cell : map.Center,
                map,
                Rot4.North,
                WipeMode.Vanish);
        }
    }

    public sealed class SitePartWorker_MaidnoidRouteJammer
        : SitePartWorker
    {
    }

    public sealed class QuestPart_MaidnoidAzurRoute
        : QuestPartActivable
    {
        public Site site;
        public string targetThingDefName;
        public MaidnoidAzurRouteKind routeKind;

        private Thing target;
        private bool targetSeen;
        private bool missionRegistered;
        private bool completed;

        private int FacilityIndex =>
            routeKind == MaidnoidAzurRouteKind.Emi ? 3 : 1;

        private bool UsesFallback =>
            targetThingDefName?.StartsWith(
                "MaidnoidAdventures_Fallback") == true;

        private string ConditionDefName =>
            routeKind == MaidnoidAzurRouteKind.Emi
                ? "MaidnoidAdventures_FallbackEMIField"
                : "MaidnoidAdventures_FallbackToxicFallout";

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_AzurRoute_Complete"
                        .Translate();
                }

                return (routeKind == MaidnoidAzurRouteKind.Emi
                    ? "MaidnoidAdventures_AzurRoute_EmiActive"
                    : "MaidnoidAdventures_AzurRoute_ToxicActive")
                    .Translate();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            if (!missionRegistered)
            {
                MaidCorpsProtocolWorldComponent progress =
                    MaidCorpsProtocolUtility.Progress;
                if (progress == null
                    || (progress.HasActiveAzurMission
                    && progress.ActiveAzurMissionFacility
                        != FacilityIndex))
                {
                    return;
                }

                progress.BeginAzurMission(FacilityIndex, quest);
                missionRegistered = true;
            }

            if (UsesFallback)
            {
                MaintainFallbackConditions();
            }

            Map map = site?.Map;
            if (map != null && target == null && !targetSeen)
            {
                ThingDef def =
                    DefDatabase<ThingDef>.GetNamedSilentFail(
                        targetThingDefName);
                List<Thing> things =
                    def == null
                        ? null
                        : map.listerThings.ThingsOfDef(def);
                if (things != null && things.Count > 0)
                {
                    target = things[0];
                    targetSeen = true;
                }
            }

            if (targetSeen
                && (target == null || target.Destroyed))
            {
                completed = true;
                EndFallbackConditions();
                Complete();
            }
        }

        private void MaintainFallbackConditions()
        {
            GameConditionDef conditionDef =
                DefDatabase<GameConditionDef>.GetNamedSilentFail(
                    ConditionDefName);
            if (conditionDef == null)
            {
                return;
            }

            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map == null
                    || (!map.IsPlayerHome && map != site?.Map)
                    || map.gameConditionManager.GetActiveCondition(
                        conditionDef) != null)
                {
                    continue;
                }

                map.gameConditionManager.RegisterCondition(
                    GameConditionMaker.MakeConditionPermanent(
                        conditionDef));
            }
        }

        private void EndFallbackConditions()
        {
            if (!UsesFallback)
            {
                return;
            }

            GameConditionDef conditionDef =
                DefDatabase<GameConditionDef>.GetNamedSilentFail(
                    ConditionDefName);
            if (conditionDef == null)
            {
                return;
            }

            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                maps[index]?.gameConditionManager
                    .GetActiveCondition(conditionDef)?.End();
            }
        }

        public override void Cleanup()
        {
            EndFallbackConditions();
            base.Cleanup();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref site, "site");
            Scribe_Values.Look(
                ref targetThingDefName,
                "targetThingDefName");
            Scribe_Values.Look(
                ref routeKind,
                "routeKind",
                MaidnoidAzurRouteKind.Emi);
            Scribe_References.Look(ref target, "target");
            Scribe_Values.Look(ref targetSeen, "targetSeen", false);
            Scribe_Values.Look(
                ref missionRegistered,
                "missionRegistered",
                false);
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public sealed class QuestNode_MaidnoidAzurRoute : QuestNode
    {
        public SlateRef<Site> site;
        public SlateRef<string> targetThingDefName;
        public MaidnoidAzurRouteKind routeKind;
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidCorpsProtocolWorldComponent progress =
                MaidCorpsProtocolUtility.Progress;
            int facility =
                routeKind == MaidnoidAzurRouteKind.Emi ? 3 : 1;
            return site.GetValue(slate) != null
                && !targetThingDefName.GetValue(slate).NullOrEmpty()
                && progress != null
                && (!progress.HasActiveAzurMission
                    || progress.ActiveAzurMissionFacility == facility)
                && !progress.IsAzurFacilityCleared(facility);
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidAzurRoute
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                site = site.GetValue(slate),
                targetThingDefName =
                    targetThingDefName.GetValue(slate),
                routeKind = routeKind
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestPart_MaidnoidAzurAirspaceReport
        : QuestPartActivable
    {
        private bool completed;

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_AzurReport_Complete".Translate()
                : "MaidnoidAdventures_AzurReport_Awaiting".Translate();

        public bool TryMarkReady(Map map)
        {
            if (completed || State != QuestPartState.Enabled
                || map?.IsPlayerHome != true
                || Find.WindowStack == null)
            {
                return false;
            }

            if (!Find.WindowStack.IsOpen<Dialog_MaidnoidSignalKeypad>())
            {
                Find.WindowStack.Add(new Dialog_MaidnoidSignalKeypad(
                    CompleteReport));
            }

            return true;
        }

        private void CompleteReport()
        {
            if (completed || State != QuestPartState.Enabled
                || quest?.State != QuestState.Ongoing)
            {
                return;
            }

            completed = true;
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.AzurAirspaceReportReady);
            Messages.Message(
                "MaidnoidAdventures_AzurReport_Ready".Translate(),
                MessageTypeDefOf.PositiveEvent,
                false);
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public sealed class QuestNode_MaidnoidAzurAirspaceReport
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.ReturnRosterFalseSignals)
                && !progress.HasMilestone(
                    MaidnoidMilestone.AzurAirspaceReportReady)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidAzurAirspaceReport
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class FloatMenuOptionProvider_MaidnoidAzurAirspaceReport
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid
                || clickedPawn?.Faction != Faction.OfPlayer
                || clickedPawn.Map?.IsPlayerHome != true
                || !MaidnoidAzurChapterTwoUtility.IsAzur(clickedPawn))
            {
                yield break;
            }

            QuestPart_MaidnoidAzurAirspaceReport part =
                MaidnoidSortieChapterQuestUtility.FindActivePart<
                    QuestPart_MaidnoidAzurAirspaceReport>(
                    MaidnoidAzurChapterTwoUtility.ReportQuestDefName);
            if (part == null)
            {
                yield break;
            }

            FloatMenuOption option =
                MaidnoidOperationApprovalUtility.CreateOption(
                    worker,
                    clickedPawn);
            if (option != null)
            {
                yield return option;
            }
        }
    }

    internal enum MaidnoidAzurRetaliationStage
    {
        Warning,
        Active,
        Completed
    }

    public sealed class QuestPart_MaidnoidAzurRetaliation
        : QuestPartActivable
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const int WarningTicks = 120000;
        private const int RetryTicks = 2500;

        private MaidnoidAzurRetaliationStage stage;
        private Map targetMap;
        private int raidTick = -1;
        private List<Pawn> trackedRaiders = new List<Pawn>();
        private bool warningSent;

        public override string DescriptionPart
        {
            get
            {
                switch (stage)
                {
                    case MaidnoidAzurRetaliationStage.Active:
                        return "MaidnoidAdventures_AzurRetaliation_Active"
                            .Translate();
                    case MaidnoidAzurRetaliationStage.Completed:
                        return "MaidnoidAdventures_AzurRetaliation_Complete"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_AzurRetaliation_Warning"
                            .Translate();
                }
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            if (stage == MaidnoidAzurRetaliationStage.Warning)
            {
                PrepareRaid();
            }
            else if (stage == MaidnoidAzurRetaliationStage.Active
                && WaveDefeated())
            {
                stage = MaidnoidAzurRetaliationStage.Completed;
                trackedRaiders.Clear();
                MaidnoidCampaignThreatUtility.Release(
                    targetMap,
                    quest.id);
                Complete();
            }
        }

        private void PrepareRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (!MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                targetMap =
                    MaidnoidAzurChapterTwoUtility.FindSurfaceHomeMap();
            }

            if (targetMap == null)
            {
                raidTick = now + RetryTicks;
                return;
            }

            MaidnoidCampaignThreatUtility.Reserve(targetMap, quest.id);
            if (!warningSent)
            {
                warningSent = true;
                raidTick = now + WarningTicks;
                Find.LetterStack?.ReceiveLetter(
                    "MaidnoidAdventures_AzurRetaliation_BriefingLabel"
                        .Translate(),
                    "MaidnoidAdventures_AzurRetaliation_BriefingText"
                        .Translate(),
                    LetterDefOf.ThreatSmall,
                    new TargetInfo(targetMap.Center, targetMap));
            }

            if (now < raidTick
                || !MaidnoidCampaignThreatUtility.CanLaunch(
                    targetMap,
                    quest.id))
            {
                return;
            }

            if (!TryStartRaid())
            {
                raidTick = now + RetryTicks;
            }
        }

        private bool TryStartRaid()
        {
            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    UnicaFactionDefName);
            if (faction == null || targetMap == null)
            {
                return false;
            }

            var before = new HashSet<int>();
            IReadOnlyList<Pawn> mapPawns =
                targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < mapPawns.Count; index++)
            {
                before.Add(mapPawns[index].thingIDNumber);
            }

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    targetMap);
            parms.faction = faction;
            parms.forced = true;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.points =
                MaidnoidCampaignThreatUtility.ApplyHomeRaidBudget(
                    parms.points,
                    1.495f,
                    845f);

            if (!IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
            {
                return false;
            }

            trackedRaiders.Clear();
            mapPawns = targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < mapPawns.Count; index++)
            {
                Pawn pawn = mapPawns[index];
                if (!before.Contains(pawn.thingIDNumber)
                    && pawn.Faction == faction)
                {
                    trackedRaiders.Add(pawn);
                }
            }

            if (trackedRaiders.Count == 0)
            {
                return false;
            }

            stage = MaidnoidAzurRetaliationStage.Active;
            raidTick = -1;
            return true;
        }

        private bool WaveDefeated()
        {
            if (trackedRaiders == null || trackedRaiders.Count == 0)
            {
                return true;
            }

            for (int index = trackedRaiders.Count - 1;
                 index >= 0;
                 index--)
            {
                Pawn pawn = trackedRaiders[index];
                if (pawn == null
                    || pawn.Destroyed
                    || pawn.Dead
                    || pawn.Downed
                    || !pawn.Spawned
                    || pawn.Map != targetMap
                    || pawn.Faction == Faction.OfPlayer)
                {
                    trackedRaiders.RemoveAt(index);
                }
            }

            return trackedRaiders.Count == 0;
        }

        public override void Cleanup()
        {
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            base.Cleanup();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidAzurRetaliationStage.Warning);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref raidTick, "raidTick", -1);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            Scribe_Values.Look(ref warningSent, "warningSent", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trackedRaiders ??= new List<Pawn>();
            }
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            raidTick = (Find.TickManager?.TicksGame ?? 0) + 60;
            warningSent = true;
        }
    }

    public sealed class QuestNode_MaidnoidAzurRetaliation
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.AzurAirspaceReportReady)
                && !progress.HasMilestone(
                    MaidnoidMilestone.AzurChapterTwoCompleted)
                && MaidnoidChapterOneUtility.FindLivingFaction(
                    "MaidnoidAdventures_UnicaReclamation") != null
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidAzurRetaliation
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }
}
