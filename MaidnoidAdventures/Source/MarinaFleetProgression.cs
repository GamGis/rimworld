using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    public class MarinaFleetProgressionDef : Def
    {
        public int requiredGravshipLaunches = 3;
        public int requiredHostileHumanlikeKills = 30;
        public int privateerPodCooldownTicks = 180000;
        public int stormTuneBonusTicks = 40;
        public int competitionCheckIntervalTicks = 600;
        public List<string> gravshipQuestDefNames = new List<string>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (requiredGravshipLaunches <= 0)
            {
                yield return "requiredGravshipLaunches must be greater than zero.";
            }

            if (requiredHostileHumanlikeKills <= 0)
            {
                yield return "requiredHostileHumanlikeKills must be greater than zero.";
            }

            if (privateerPodCooldownTicks <= 0)
            {
                yield return "privateerPodCooldownTicks must be greater than zero.";
            }

            if (stormTuneBonusTicks < 0)
            {
                yield return "stormTuneBonusTicks cannot be negative.";
            }

            if (competitionCheckIntervalTicks <= 0)
            {
                yield return "competitionCheckIntervalTicks must be greater than zero.";
            }
        }
    }

    internal static class MarinaFleetProgressUtility
    {
        public const string StormDefName = "Mech_Marina";
        public const string PhantomsailDefName = "Mech_Phantomsail";
        public const string StormTuneJobDefName = "Stormmarina_ReduceGravCooldownAtEngine";
        public const string TransportPodAbilityDefName = "CallMarinaPod";

        private const string ProgressionDefName = "MaidnoidAdventures_MarinaFleetProgression";
        private const string StormRewardHediffDefName = "MaidnoidAdventures_StormRouteCertification";
        private const string PhantomsailRewardHediffDefName = "MaidnoidAdventures_PhantomsailPrivateerCommission";
        private const string CompetitionHediffDefName = "MaidnoidAdventures_StormSisterCompetition";
        private const string PhantomsailAuxiliaryConnectionHediffDefName =
            "MaidnoidAdventures_PhantomsailAuxiliaryConnection";
        private const string PrimaryConnectionHediffDefName = "ST05connect";

        private static MarinaFleetProgressionDef progressionDef;
        private static HediffDef stormRewardHediff;
        private static HediffDef phantomsailRewardHediff;
        private static HediffDef competitionHediff;
        private static HediffDef phantomsailAuxiliaryConnectionHediff;
        private static HediffDef primaryConnectionHediff;
        private static ThingDef phantomsailDef;

        public static MarinaFleetProgressionDef ProgressionDef => progressionDef
            ?? (progressionDef = DefDatabase<MarinaFleetProgressionDef>.GetNamedSilentFail(ProgressionDefName));

        public static HediffDef StormRewardHediff => stormRewardHediff
            ?? (stormRewardHediff = DefDatabase<HediffDef>.GetNamedSilentFail(StormRewardHediffDefName));

        public static HediffDef PhantomsailRewardHediff => phantomsailRewardHediff
            ?? (phantomsailRewardHediff = DefDatabase<HediffDef>.GetNamedSilentFail(PhantomsailRewardHediffDefName));

        public static HediffDef CompetitionHediff => competitionHediff
            ?? (competitionHediff = DefDatabase<HediffDef>.GetNamedSilentFail(CompetitionHediffDefName));

        public static HediffDef PhantomsailAuxiliaryConnectionHediff =>
            phantomsailAuxiliaryConnectionHediff
            ?? (phantomsailAuxiliaryConnectionHediff = DefDatabase<HediffDef>.GetNamedSilentFail(
                PhantomsailAuxiliaryConnectionHediffDefName));

        private static HediffDef PrimaryConnectionHediff => primaryConnectionHediff
            ?? (primaryConnectionHediff = DefDatabase<HediffDef>.GetNamedSilentFail(
                PrimaryConnectionHediffDefName));

        public static MarinaFleetProgressWorldComponent Progress =>
            Find.World?.GetComponent<MarinaFleetProgressWorldComponent>();

        public static void ScheduleFleetConnectionReconcile(int delayTicks = 1)
        {
            Progress?.ScheduleFleetConnectionReconcile(delayTicks);
        }

        public static bool ModuleAvailable => ProgressionDef != null
            && DefDatabase<ThingDef>.GetNamedSilentFail(StormDefName) != null
            && DefDatabase<ThingDef>.GetNamedSilentFail(PhantomsailDefName) != null;

        public static bool IsPlayerFleetPawn(Pawn pawn, string defName)
        {
            return pawn != null
                && !pawn.Dead
                && pawn.Faction == Faction.OfPlayer
                && pawn.def?.defName == defName;
        }

        public static Pawn FindRepresentative(string defName)
        {
            Pawn representative = null;
            IEnumerable<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (!IsPlayerFleetPawn(pawn, defName))
                {
                    continue;
                }

                if (representative == null || pawn.thingIDNumber < representative.thingIDNumber)
                {
                    representative = pawn;
                }
            }

            return representative;
        }

        public static bool HasPlayerFleetPawn(string defName)
        {
            return FindRepresentative(defName) != null;
        }

        public static bool IsRepresentative(Pawn pawn, string defName)
        {
            return pawn != null && FindRepresentative(defName) == pawn;
        }

        public static bool HasHediff(Pawn pawn, HediffDef hediffDef)
        {
            return pawn?.health?.hediffSet != null
                && hediffDef != null
                && pawn.health.hediffSet.HasHediff(hediffDef);
        }

        public static void EnsureHediff(
            Pawn pawn,
            HediffDef hediffDef,
            bool shouldHave,
            float? minimumSeverity = null)
        {
            if (pawn?.health?.hediffSet == null || hediffDef == null)
            {
                return;
            }

            Hediff current = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
            if (shouldHave)
            {
                if (current == null)
                {
                    current = HediffMaker.MakeHediff(hediffDef, pawn);
                    if (minimumSeverity.HasValue)
                    {
                        current.Severity = minimumSeverity.Value;
                    }
                    pawn.health.AddHediff(current);
                }
                else if (minimumSeverity.HasValue && current.Severity < minimumSeverity.Value)
                {
                    current.Severity = minimumSeverity.Value;
                }
                return;
            }

            if (current != null)
            {
                pawn.health.RemoveHediff(current);
            }
        }

        public static void ReconcileRepresentativeHediff(
            string pawnDefName,
            HediffDef hediffDef,
            bool unlocked,
            float? minimumSeverity = null)
        {
            Pawn representative = unlocked ? FindRepresentative(pawnDefName) : null;
            IEnumerable<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (IsPlayerFleetPawn(pawn, pawnDefName))
                {
                    EnsureHediff(pawn, hediffDef, pawn == representative, minimumSeverity);
                }
            }
        }

        public static bool HasActivePhantomsailOnMap(Map map)
        {
            if (map == null)
            {
                return false;
            }

            ThingDef def = phantomsailDef
                ?? (phantomsailDef = DefDatabase<ThingDef>.GetNamedSilentFail(PhantomsailDefName));
            if (def == null)
            {
                return false;
            }

            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < things.Count; i++)
            {
                Pawn pawn = things[i] as Pawn;
                if (pawn != null && pawn.Faction == Faction.OfPlayer && !pawn.Dead && !pawn.Downed)
                {
                    return true;
                }
            }

            return false;
        }

        public static void UpdateCompetitionHediff(Pawn storm)
        {
            if (storm?.def?.defName != StormDefName)
            {
                return;
            }

            bool active = storm.Spawned
                && storm.Faction == Faction.OfPlayer
                && !storm.Dead
                && !storm.Downed
                && HasActivePhantomsailOnMap(storm.Map);
            EnsureHediff(storm, CompetitionHediff, active);
        }

        public static void ReconcileCompetitionHediffs()
        {
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (pawn?.def?.defName == StormDefName)
                {
                    UpdateCompetitionHediff(pawn);
                }
            }
        }

        public static void ReconcileFleetConnections()
        {
            Pawn storm = FindRepresentative(StormDefName);
            Pawn phantomsail = FindRepresentative(PhantomsailDefName);
            bool linked = storm != null && phantomsail != null;
            Pawn primaryRecipient = storm ?? phantomsail;

            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (IsPlayerFleetPawn(pawn, StormDefName)
                    || IsPlayerFleetPawn(pawn, PhantomsailDefName))
                {
                    EnsureHediff(
                        pawn,
                        PrimaryConnectionHediff,
                        pawn == primaryRecipient,
                        0.9f);
                }
            }

            ReconcileRepresentativeHediff(
                PhantomsailDefName,
                PhantomsailAuxiliaryConnectionHediff,
                linked,
                1f);
        }
    }

    [StaticConstructorOnStartup]
    internal static class MarinaFleetProgressCompInjector
    {
        static MarinaFleetProgressCompInjector()
        {
            Inject(MarinaFleetProgressUtility.StormDefName);
            Inject(MarinaFleetProgressUtility.PhantomsailDefName);
        }

        private static void Inject(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def?.race == null || !def.race.IsMechanoid)
            {
                return;
            }

            if (def.comps == null)
            {
                def.comps = new List<CompProperties>();
            }

            for (int i = 0; i < def.comps.Count; i++)
            {
                if (def.comps[i] is CompProperties_MarinaFleetProgress)
                {
                    return;
                }
            }

            def.comps.Add(new CompProperties_MarinaFleetProgress());
        }
    }

    public class CompProperties_MarinaFleetProgress : CompProperties
    {
        public CompProperties_MarinaFleetProgress()
        {
            compClass = typeof(Comp_MarinaFleetProgress);
        }
    }

    public class Comp_MarinaFleetProgress : ThingComp
    {
        private Pawn Pawn => parent as Pawn;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            MarinaFleetProgressUtility.UpdateCompetitionHediff(Pawn);
            MarinaFleetProgressUtility.Progress?.ReconcileRewards();
            MarinaFleetProgressUtility.ReconcileFleetConnections();
            MarinaFleetProgressUtility.ScheduleFleetConnectionReconcile();
        }

        public override void CompTick()
        {
            base.CompTick();
            Pawn pawn = Pawn;
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (pawn?.def?.defName != MarinaFleetProgressUtility.StormDefName
                || config == null
                || !pawn.IsHashIntervalTick(config.competitionCheckIntervalTicks))
            {
                return;
            }

            MarinaFleetProgressUtility.UpdateCompetitionHediff(pawn);
        }

        public override string CompInspectStringExtra()
        {
            Pawn pawn = Pawn;
            MarinaFleetProgressWorldComponent progress = MarinaFleetProgressUtility.Progress;
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (pawn == null || progress == null || config == null)
            {
                return null;
            }

            if (pawn.def.defName == MarinaFleetProgressUtility.StormDefName)
            {
                if (progress.StormRewardUnlocked)
                {
                    return MarinaFleetProgressUtility.IsRepresentative(pawn, MarinaFleetProgressUtility.StormDefName)
                        ? "MaidnoidAdventures_StormProgress_RewardActive".Translate()
                        : "MaidnoidAdventures_StormProgress_RewardLinkedElsewhere".Translate();
                }

                string questStatus = progress.GravshipQuestCompleted
                    ? "MaidnoidAdventures_FleetProgress_Complete".Translate()
                    : "MaidnoidAdventures_FleetProgress_Incomplete".Translate();
                return "MaidnoidAdventures_StormProgress_Inspect".Translate(
                    progress.GravshipLaunches,
                    config.requiredGravshipLaunches,
                    questStatus);
            }

            if (pawn.def.defName == MarinaFleetProgressUtility.PhantomsailDefName)
            {
                if (progress.PhantomsailRewardUnlocked)
                {
                    return MarinaFleetProgressUtility.IsRepresentative(pawn, MarinaFleetProgressUtility.PhantomsailDefName)
                        ? "MaidnoidAdventures_PhantomsailProgress_RewardActive".Translate()
                        : "MaidnoidAdventures_PhantomsailProgress_RewardLinkedElsewhere".Translate();
                }

                return "MaidnoidAdventures_PhantomsailProgress_Inspect".Translate(
                    progress.PhantomsailHostileHumanlikeKills,
                    config.requiredHostileHumanlikeKills);
            }

            return null;
        }

    }

    public class MarinaFleetProgressWorldComponent : WorldComponent
    {
        private const int RewardReconcileIntervalTicks = 600;
        private const int TuneCheckIntervalTicks = 60;

        private int gravshipLaunches;
        private int phantomsailHostileHumanlikeKills;
        private bool gravshipQuestCompleted;
        private bool stormRewardUnlocked;
        private bool phantomsailRewardUnlocked;
        private bool combinedCompletionLetterSent;
        private bool needsInitialReconcile = true;
        private int scheduledFleetConnectionReconcileTick = -1;

        public int GravshipLaunches => gravshipLaunches;
        public int PhantomsailHostileHumanlikeKills => phantomsailHostileHumanlikeKills;
        public bool GravshipQuestCompleted => gravshipQuestCompleted;
        public bool StormRewardUnlocked => stormRewardUnlocked;
        public bool PhantomsailRewardUnlocked => phantomsailRewardUnlocked;

        public MarinaFleetProgressWorldComponent(World world) : base(world)
        {
        }

        public void ScheduleFleetConnectionReconcile(int delayTicks = 1)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            int requestedTick = now + Math.Max(1, delayTicks);
            if (scheduledFleetConnectionReconcileTick < 0
                || requestedTick < scheduledFleetConnectionReconcileTick)
            {
                scheduledFleetConnectionReconcileTick = requestedTick;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref gravshipLaunches, "maidnoidFleetGravshipLaunches", 0);
            Scribe_Values.Look(ref phantomsailHostileHumanlikeKills, "maidnoidFleetPhantomsailHostileHumanlikeKills", 0);
            Scribe_Values.Look(ref gravshipQuestCompleted, "maidnoidFleetGravshipQuestCompleted", false);
            Scribe_Values.Look(ref stormRewardUnlocked, "maidnoidFleetStormRewardUnlocked", false);
            Scribe_Values.Look(ref phantomsailRewardUnlocked, "maidnoidFleetPhantomsailRewardUnlocked", false);
            Scribe_Values.Look(ref combinedCompletionLetterSent, "maidnoidFleetCombinedCompletionLetterSent", false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ClampProgress();
                needsInitialReconcile = true;
            }
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            if (!MarinaFleetProgressUtility.ModuleAvailable || Find.TickManager == null)
            {
                return;
            }

            if (needsInitialReconcile)
            {
                needsInitialReconcile = false;
                ClampProgress();
                EvaluateRewards(false);
                ReconcileRewards();
                MarinaFleetProgressUtility.ReconcileCompetitionHediffs();
                MarinaFleetProgressUtility.ReconcileFleetConnections();
            }

            int tick = Find.TickManager.TicksGame;
            if (scheduledFleetConnectionReconcileTick >= 0
                && tick >= scheduledFleetConnectionReconcileTick)
            {
                scheduledFleetConnectionReconcileTick = -1;
                MarinaFleetProgressUtility.ReconcileFleetConnections();
            }

            if (tick % TuneCheckIntervalTicks == 0)
            {
                ApplyStormTuneBonus();
            }

            if (tick % RewardReconcileIntervalTicks == 0)
            {
                ReconcileRewards();
                MarinaFleetProgressUtility.ReconcileCompetitionHediffs();
                MarinaFleetProgressUtility.ReconcileFleetConnections();
            }
        }

        public void NotifyGravshipLaunch(Pawn pilot, Pawn copilot)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null || stormRewardUnlocked)
            {
                return;
            }

            if (!MarinaFleetProgressUtility.IsPlayerFleetPawn(pilot, MarinaFleetProgressUtility.StormDefName)
                && !MarinaFleetProgressUtility.IsPlayerFleetPawn(copilot, MarinaFleetProgressUtility.StormDefName))
            {
                return;
            }

            if (gravshipLaunches < config.requiredGravshipLaunches)
            {
                gravshipLaunches++;
                Messages.Message(
                    "MaidnoidAdventures_StormProgress_LaunchRecorded".Translate(
                        gravshipLaunches,
                        config.requiredGravshipLaunches),
                    pilot ?? copilot,
                    MessageTypeDefOf.PositiveEvent,
                    false);
            }

            EvaluateRewards(true);
        }

        public void NotifyGravshipQuestCompleted(string questDefName)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null
                || gravshipQuestCompleted
                || string.IsNullOrEmpty(questDefName)
                || !config.gravshipQuestDefNames.Contains(questDefName)
                || !MarinaFleetProgressUtility.HasPlayerFleetPawn(MarinaFleetProgressUtility.StormDefName))
            {
                return;
            }

            gravshipQuestCompleted = true;
            Pawn storm = MarinaFleetProgressUtility.FindRepresentative(MarinaFleetProgressUtility.StormDefName);
            Messages.Message(
                "MaidnoidAdventures_StormProgress_QuestRecorded".Translate(),
                storm,
                MessageTypeDefOf.PositiveEvent,
                false);
            EvaluateRewards(true);
        }

        public void NotifyPhantomsailHostileHumanlikeKill(Pawn killer)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null
                || phantomsailRewardUnlocked
                || !MarinaFleetProgressUtility.IsPlayerFleetPawn(killer, MarinaFleetProgressUtility.PhantomsailDefName))
            {
                return;
            }

            if (phantomsailHostileHumanlikeKills < config.requiredHostileHumanlikeKills)
            {
                phantomsailHostileHumanlikeKills++;
                if (phantomsailHostileHumanlikeKills % 10 == 0
                    || phantomsailHostileHumanlikeKills == config.requiredHostileHumanlikeKills)
                {
                    Messages.Message(
                        "MaidnoidAdventures_PhantomsailProgress_KillMilestone".Translate(
                            phantomsailHostileHumanlikeKills,
                            config.requiredHostileHumanlikeKills),
                        killer,
                        MessageTypeDefOf.PositiveEvent,
                        false);
                }
            }

            EvaluateRewards(true);
        }

        public void ReconcileRewards()
        {
            MarinaFleetProgressUtility.ReconcileRepresentativeHediff(
                MarinaFleetProgressUtility.StormDefName,
                MarinaFleetProgressUtility.StormRewardHediff,
                stormRewardUnlocked);
            MarinaFleetProgressUtility.ReconcileRepresentativeHediff(
                MarinaFleetProgressUtility.PhantomsailDefName,
                MarinaFleetProgressUtility.PhantomsailRewardHediff,
                phantomsailRewardUnlocked);
        }

        private void ClampProgress()
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null)
            {
                gravshipLaunches = Math.Max(0, gravshipLaunches);
                phantomsailHostileHumanlikeKills = Math.Max(0, phantomsailHostileHumanlikeKills);
                return;
            }

            gravshipLaunches = Math.Max(0, Math.Min(gravshipLaunches, config.requiredGravshipLaunches));
            phantomsailHostileHumanlikeKills = Math.Max(
                0,
                Math.Min(phantomsailHostileHumanlikeKills, config.requiredHostileHumanlikeKills));
        }

        private void EvaluateRewards(bool notify)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null)
            {
                return;
            }

            if (!stormRewardUnlocked
                && gravshipLaunches >= config.requiredGravshipLaunches
                && gravshipQuestCompleted)
            {
                stormRewardUnlocked = true;
                ReconcileRewards();
                if (notify)
                {
                    Pawn storm = MarinaFleetProgressUtility.FindRepresentative(MarinaFleetProgressUtility.StormDefName);
                    Find.LetterStack.ReceiveLetter(
                        "MaidnoidAdventures_StormReward_LetterLabel".Translate(),
                        "MaidnoidAdventures_StormReward_LetterText".Translate(storm?.LabelShortCap ?? "Stormmarina"),
                        LetterDefOf.PositiveEvent,
                        storm);
                }
            }

            if (!phantomsailRewardUnlocked
                && phantomsailHostileHumanlikeKills >= config.requiredHostileHumanlikeKills)
            {
                phantomsailRewardUnlocked = true;
                ReconcileRewards();
                if (notify)
                {
                    Pawn phantomsail = MarinaFleetProgressUtility.FindRepresentative(MarinaFleetProgressUtility.PhantomsailDefName);
                    Find.LetterStack.ReceiveLetter(
                        "MaidnoidAdventures_PhantomsailReward_LetterLabel".Translate(),
                        "MaidnoidAdventures_PhantomsailReward_LetterText".Translate(phantomsail?.LabelShortCap ?? "Phantomsail"),
                        LetterDefOf.PositiveEvent,
                        phantomsail);
                }
            }

            if (stormRewardUnlocked && phantomsailRewardUnlocked && !combinedCompletionLetterSent)
            {
                combinedCompletionLetterSent = true;
                MaidCorpsProtocolUtility.Progress?.UnlockStormProtocol();
                if (notify)
                {
                    Find.LetterStack.ReceiveLetter(
                        "MaidnoidAdventures_FleetComplete_LetterLabel".Translate(),
                        "MaidnoidAdventures_FleetComplete_LetterText".Translate(),
                        LetterDefOf.PositiveEvent);
                }
            }

            if (stormRewardUnlocked && phantomsailRewardUnlocked)
            {
                MaidCorpsProtocolUtility.Progress?.UnlockStormProtocol();
            }
        }

        private void ApplyStormTuneBonus()
        {
            if (!stormRewardUnlocked)
            {
                return;
            }

            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            Pawn storm = MarinaFleetProgressUtility.FindRepresentative(MarinaFleetProgressUtility.StormDefName);
            if (config == null
                || config.stormTuneBonusTicks <= 0
                || storm?.CurJobDef?.defName != MarinaFleetProgressUtility.StormTuneJobDefName)
            {
                return;
            }

            Building_GravEngine engine = storm.CurJob.GetTarget(TargetIndex.B).Thing as Building_GravEngine;
            int currentTick = Find.TickManager.TicksGame;
            if (engine == null || engine.Destroyed || engine.cooldownCompleteTick <= currentTick)
            {
                return;
            }

            engine.cooldownCompleteTick = Math.Max(
                currentTick,
                engine.cooldownCompleteTick - config.stormTuneBonusTicks);
        }
    }
}
