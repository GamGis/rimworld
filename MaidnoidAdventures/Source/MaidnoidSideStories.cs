using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    public sealed class MaidnoidSideStoryPawnRequirement
    {
        public ThingDef pawnDef;
        public int count = 1;
    }

    public sealed class MaidnoidSideStoryDef : Def
    {
        public MaidnoidOriginalLineageDef primaryLineage;
        public List<MaidnoidOriginalLineageDef> requiredOriginals;
        public List<MaidnoidSideStoryPawnRequirement> requiredPawns;
        public Type workerClass;
        public ThingDef iconThing;
        public MaidnoidOriginalLineageDef rewardLineage;
        public HediffDef rewardHediff;
        public bool requiredForEnding = true;

        private MaidnoidSideStoryWorker workerInt;

        public MaidnoidSideStoryWorker Worker
        {
            get
            {
                if (workerInt == null
                    && workerClass != null
                    && typeof(MaidnoidSideStoryWorker)
                        .IsAssignableFrom(workerClass))
                {
                    workerInt = (MaidnoidSideStoryWorker)
                        Activator.CreateInstance(workerClass);
                }

                return workerInt;
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (primaryLineage == null)
            {
                yield return defName + " has no primaryLineage.";
            }

            if (requiredOriginals == null || requiredOriginals.Count == 0)
            {
                yield return defName + " has no requiredOriginals.";
            }
            else
            {
                var seen = new HashSet<MaidnoidOriginalLineageDef>();
                for (int index = 0; index < requiredOriginals.Count; index++)
                {
                    MaidnoidOriginalLineageDef lineage =
                        requiredOriginals[index];
                    if (lineage == null)
                    {
                        yield return defName
                            + " contains a null requiredOriginal.";
                    }
                    else if (!seen.Add(lineage))
                    {
                        yield return defName
                            + " contains duplicate lineage "
                            + lineage.defName
                            + ".";
                    }
                }

                if (primaryLineage != null
                    && !requiredOriginals.Contains(primaryLineage))
                {
                    yield return defName
                        + " primaryLineage is not in requiredOriginals.";
                }
            }

            if (!requiredPawns.NullOrEmpty())
            {
                var seenPawnDefs = new HashSet<ThingDef>();
                for (int index = 0; index < requiredPawns.Count; index++)
                {
                    MaidnoidSideStoryPawnRequirement requirement =
                        requiredPawns[index];
                    if (requirement?.pawnDef == null)
                    {
                        yield return defName
                            + " contains a required pawn without pawnDef.";
                    }
                    else if (requirement.count <= 0)
                    {
                        yield return defName
                            + " requires a non-positive count of "
                            + requirement.pawnDef.defName
                            + ".";
                    }
                    else if (!seenPawnDefs.Add(requirement.pawnDef))
                    {
                        yield return defName
                            + " contains duplicate required pawn "
                            + requirement.pawnDef.defName
                            + ".";
                    }
                }
            }

            if (workerClass == null
                || !typeof(MaidnoidSideStoryWorker)
                    .IsAssignableFrom(workerClass)
                || workerClass.IsAbstract)
            {
                yield return defName
                    + " has no concrete MaidnoidSideStoryWorker.";
            }

            if ((rewardLineage == null) != (rewardHediff == null))
            {
                yield return defName
                    + " must define rewardLineage and rewardHediff together.";
            }
        }
    }

    public abstract class MaidnoidSideStoryWorker
    {
        public abstract void Start(
            MaidnoidSideStoryDef story,
            Pawn primary,
            IReadOnlyList<Pawn> participants);
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private List<string> completedSideStoryDefNames =
            new List<string>();

        internal bool HasCompletedSideStory(MaidnoidSideStoryDef story)
        {
            return story != null
                && completedSideStoryDefNames.Contains(story.defName);
        }

        internal bool TryCompleteSideStory(MaidnoidSideStoryDef story)
        {
            if (!IsScenario
                || story == null
                || HasCompletedSideStory(story))
            {
                return false;
            }

            completedSideStoryDefNames.Add(story.defName);
            return true;
        }

        internal bool HasCompletedAllRequiredSideStories()
        {
            if (!IsScenario)
            {
                return false;
            }

            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (story.requiredForEnding
                    && !HasCompletedSideStory(story))
                {
                    return false;
                }
            }

            return true;
        }

        private void ExposeSideStories()
        {
            Scribe_Collections.Look(
                ref completedSideStoryDefNames,
                "maidnoidCompletedSideStories",
                LookMode.Value);

            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            completedSideStoryDefNames ??= new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            completedSideStoryDefNames.RemoveAll(
                defName => defName.NullOrEmpty() || !seen.Add(defName));
        }
    }

    internal static class MaidnoidSideStoryUtility
    {
        private static Dictionary<
            MaidnoidOriginalLineageDef,
            List<MaidnoidSideStoryDef>> storiesByPrimary;

        internal static IEnumerable<MaidnoidSideStoryDef> StoriesFor(
            Pawn pawn)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            MaidnoidOriginalRecord record = progress?.FindOriginal(pawn);
            if (progress?.IsScenario != true
                || record?.Pawn != pawn
                || record.State != MaidnoidOriginalState.Active
                || record.Lineage == null)
            {
                yield break;
            }

            EnsureIndex();
            if (!storiesByPrimary.TryGetValue(
                    record.Lineage,
                    out List<MaidnoidSideStoryDef> stories))
            {
                yield break;
            }

            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (!progress.HasCompletedSideStory(story))
                {
                    yield return story;
                }
            }
        }

        internal static bool TryResolveParticipants(
            MaidnoidSideStoryDef story,
            Pawn primary,
            out List<Pawn> participants,
            out string disabledReason)
        {
            participants = new List<Pawn>();
            disabledReason = null;
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (story == null
                || progress?.IsScenario != true
                || primary == null
                || !primary.Spawned
                || primary.Faction != Faction.OfPlayer
                || primary.Map?.IsPlayerHome != true
                || !MaidnoidMapValidity.Exists(primary.Map))
            {
                disabledReason =
                    "MaidnoidAdventures_SideStory_NeedSettlement"
                        .Translate();
                return false;
            }

            if (primary.Downed || primary.Drafted)
            {
                disabledReason =
                    "MaidnoidAdventures_SideStory_PrimaryUnavailable"
                        .Translate(primary.LabelShortCap);
                return false;
            }

            MaidnoidOriginalRecord primaryRecord =
                progress.FindOriginal(primary);
            if (primaryRecord?.Lineage != story.primaryLineage
                || primaryRecord.State != MaidnoidOriginalState.Active)
            {
                disabledReason =
                    "MaidnoidAdventures_SideStory_NeedOriginal"
                        .Translate(story.primaryLineage?.LabelCap ?? "?");
                return false;
            }

            List<MaidnoidOriginalLineageDef> required =
                story.requiredOriginals;
            for (int lineageIndex = 0;
                lineageIndex < required.Count;
                lineageIndex++)
            {
                MaidnoidOriginalLineageDef lineage = required[lineageIndex];
                MaidnoidOriginalRecord record = FindRecord(progress, lineage);
                if (record == null)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_NeedOriginal"
                            .Translate(lineage.LabelCap);
                    return false;
                }

                Pawn participant = record.Pawn;
                if (record.State != MaidnoidOriginalState.Active
                    || participant == null
                    || participant.Dead
                    || participant.Faction != Faction.OfPlayer
                    || !participant.Spawned)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_OriginalUnavailable"
                            .Translate(record.LastKnownLabel
                                ?? lineage.LabelCap);
                    return false;
                }

                if (participant.Map != primary.Map)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_NeedSameMap"
                            .Translate(participant.LabelShortCap);
                    return false;
                }

                if (participant.Downed || participant.Drafted)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_ParticipantUnavailable"
                            .Translate(participant.LabelShortCap);
                    return false;
                }

                participants.Add(participant);
            }

            if (!TryAddRequiredPawns(
                    story,
                    primary.Map,
                    participants,
                    out disabledReason))
            {
                return false;
            }

            if (Find.WindowStack
                ?.IsOpen<Dialog_MaidnoidChoiceDialogue>() == true)
            {
                disabledReason =
                    "MaidnoidAdventures_SideStory_DialogueOpen".Translate();
                return false;
            }

            return true;
        }

        private static bool TryAddRequiredPawns(
            MaidnoidSideStoryDef story,
            Map map,
            List<Pawn> participants,
            out string disabledReason)
        {
            disabledReason = null;
            if (story.requiredPawns.NullOrEmpty())
            {
                return true;
            }

            List<Pawn> playerPawns =
                map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
            for (int requirementIndex = 0;
                requirementIndex < story.requiredPawns.Count;
                requirementIndex++)
            {
                MaidnoidSideStoryPawnRequirement requirement =
                    story.requiredPawns[requirementIndex];
                if (requirement?.pawnDef == null
                    || requirement.count <= 0)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_InvalidPawnRequirement"
                            .Translate();
                    return false;
                }

                int found = 0;
                for (int pawnIndex = 0;
                    pawnIndex < playerPawns.Count
                    && found < requirement.count;
                    pawnIndex++)
                {
                    Pawn pawn = playerPawns[pawnIndex];
                    if (pawn?.def != requirement.pawnDef
                        || pawn.Dead
                        || pawn.Downed
                        || pawn.Drafted
                        || participants.Contains(pawn))
                    {
                        continue;
                    }

                    participants.Add(pawn);
                    found++;
                }

                if (found >= requirement.count)
                {
                    continue;
                }

                disabledReason =
                    "MaidnoidAdventures_SideStory_NeedPawnCount".Translate(
                        requirement.pawnDef.LabelCap,
                        requirement.count);
                return false;
            }

            return true;
        }

        internal static bool TryComplete(
            MaidnoidSideStoryDef story,
            IReadOnlyList<Pawn> participants)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (story == null
                || progress?.IsScenario != true
                || progress.HasCompletedSideStory(story))
            {
                return false;
            }

            Pawn rewardPawn = null;
            if (story.rewardHediff != null)
            {
                rewardPawn = FindParticipant(
                    story.rewardLineage,
                    participants);
                if (rewardPawn?.health?.hediffSet == null)
                {
                    Log.Error(
                        "[MaidnoidAdventures] Side story "
                        + story.defName
                        + " could not find its reward pawn.");
                    return false;
                }

                if (!rewardPawn.health.hediffSet.HasHediff(
                        story.rewardHediff))
                {
                    Hediff added = rewardPawn.health.AddHediff(
                        story.rewardHediff);
                    if (added == null)
                    {
                        Log.Error(
                            "[MaidnoidAdventures] Side story "
                            + story.defName
                            + " could not apply "
                            + story.rewardHediff.defName
                            + ".");
                        return false;
                    }
                }
            }

            if (!progress.TryCompleteSideStory(story))
            {
                return false;
            }

            Thing lookTarget = rewardPawn;
            Messages.Message(
                "MaidnoidAdventures_SideStory_Completed".Translate(
                    story.LabelCap,
                    rewardPawn?.LabelShortCap ?? string.Empty),
                lookTarget,
                MessageTypeDefOf.PositiveEvent,
                false);
            return true;
        }

        private static Pawn FindParticipant(
            MaidnoidOriginalLineageDef lineage,
            IReadOnlyList<Pawn> participants)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            for (int index = 0; index < participants.Count; index++)
            {
                Pawn pawn = participants[index];
                if (progress?.FindOriginal(pawn)?.Lineage == lineage)
                {
                    return pawn;
                }
            }

            return null;
        }

        private static MaidnoidOriginalRecord FindRecord(
            MaidnoidCampaignWorldComponent progress,
            MaidnoidOriginalLineageDef lineage)
        {
            IReadOnlyList<MaidnoidOriginalRecord> records =
                progress.OriginalRecords;
            for (int index = 0; index < records.Count; index++)
            {
                MaidnoidOriginalRecord record = records[index];
                if (record?.Lineage == lineage)
                {
                    return record;
                }
            }

            return null;
        }

        private static void EnsureIndex()
        {
            if (storiesByPrimary != null)
            {
                return;
            }

            storiesByPrimary = new Dictionary<
                MaidnoidOriginalLineageDef,
                List<MaidnoidSideStoryDef>>();
            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (story?.primaryLineage == null)
                {
                    continue;
                }

                if (!storiesByPrimary.TryGetValue(
                        story.primaryLineage,
                        out List<MaidnoidSideStoryDef> list))
                {
                    list = new List<MaidnoidSideStoryDef>();
                    storiesByPrimary.Add(story.primaryLineage, list);
                }

                list.Add(story);
            }
        }
    }

    public abstract class ThreeSceneMaidnoidSideStoryWorker
        : MaidnoidSideStoryWorker
    {
        private static readonly MaidnoidDialogueTone[] Tones =
        {
            MaidnoidDialogueTone.Warm,
            MaidnoidDialogueTone.Direct,
            MaidnoidDialogueTone.Playful
        };

        protected abstract string FirstDefName { get; }
        protected abstract string SecondDefName { get; }
        protected abstract string FirstPortrait { get; }
        protected abstract string SecondPortrait { get; }
        protected abstract string DialogueKeyPrefix { get; }
        protected abstract string DialogueIdPrefix { get; }

        protected virtual bool SecondLeads(int scene)
        {
            return scene == 2;
        }

        public override void Start(
            MaidnoidSideStoryDef story,
            Pawn primary,
            IReadOnlyList<Pawn> participants)
        {
            Pawn first = FindByDef(participants, FirstDefName);
            Pawn second = FindByDef(participants, SecondDefName);
            if (story == null
                || first == null
                || second == null
                || Find.WindowStack == null)
            {
                return;
            }

            ShowScene(story, first, second, participants, 1);
        }

        private void ShowScene(
            MaidnoidSideStoryDef story,
            Pawn first,
            Pawn second,
            IReadOnlyList<Pawn> participants,
            int scene)
        {
            string prefix = DialogueKeyPrefix + scene;
            bool secondLeads = SecondLeads(scene);
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    DialogueIdPrefix + scene,
                    secondLeads ? SecondDefName : FirstDefName,
                    (prefix + "_Title").Translate(
                        first.LabelShortCap,
                        second.LabelShortCap),
                    (prefix + "_Intro").Translate(
                        first.LabelShortCap,
                        second.LabelShortCap),
                    secondLeads ? SecondPortrait : FirstPortrait,
                    BuildChoices(prefix, first, second),
                    delegate
                    {
                        if (scene < 3)
                        {
                            ShowScene(
                                story,
                                first,
                                second,
                                participants,
                                scene + 1);
                        }
                        else
                        {
                            MaidnoidSideStoryUtility.TryComplete(
                                story,
                                participants);
                        }
                    },
                    secondaryPortraitPath:
                        secondLeads ? FirstPortrait : SecondPortrait));
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices(
            string prefix,
            Pawn first,
            Pawn second)
        {
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < Tones.Length; index++)
            {
                int number = index + 1;
                choices.Add(
                    new MaidnoidDialogueChoice(
                        (prefix + "_Choice" + number).Translate(
                            first.LabelShortCap,
                            second.LabelShortCap),
                        (prefix + "_Reply" + number).Translate(
                            first.LabelShortCap,
                            second.LabelShortCap),
                        Tones[index]));
            }

            return choices;
        }

        private static Pawn FindByDef(
            IReadOnlyList<Pawn> participants,
            string defName)
        {
            for (int index = 0; index < participants.Count; index++)
            {
                Pawn pawn = participants[index];
                if (pawn?.def?.defName == defName)
                {
                    return pawn;
                }
            }

            return null;
        }
    }

    public sealed class TechReginaTikiSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_TechRegina";
        protected override string SecondDefName => "Mech_Tiki";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/TechRegina/TechRegina_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Tiki/Tiki_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_TechReginaTiki_S";
        protected override string DialogueIdPrefix =>
            "side.techregina_tiki.";
    }

    public sealed class MagellanHoneywingSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Magellan";
        protected override string SecondDefName => "Mech_Honeywing";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Magellan/Magellan_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Honeywing/Honeywing_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_MagellanHoneywing_S";
        protected override string DialogueIdPrefix =>
            "side.magellan_honeywing.";

        protected override bool SecondLeads(int scene)
        {
            return scene == 1;
        }
    }

    internal static class MaidnoidSideStoryPatches
    {
        public static void TryInstall(Harmony harmony)
        {
            MethodInfo getGizmos = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.GetGizmos));
            if (getGizmos == null)
            {
                throw new MissingMethodException(
                    "Pawn.GetGizmos was not found for side stories.");
            }

            harmony.Patch(
                getGizmos,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidSideStoryPatches),
                    nameof(GetGizmosPostfix)));
        }

        public static IEnumerable<Gizmo> GetGizmosPostfix(
            IEnumerable<Gizmo> values,
            Pawn __instance)
        {
            foreach (Gizmo gizmo in values)
            {
                yield return gizmo;
            }

            foreach (MaidnoidSideStoryDef story
                in MaidnoidSideStoryUtility.StoriesFor(__instance))
            {
                yield return BuildCommand(story, __instance);
            }
        }

        private static Gizmo BuildCommand(
            MaidnoidSideStoryDef story,
            Pawn primary)
        {
            bool ready = MaidnoidSideStoryUtility.TryResolveParticipants(
                story,
                primary,
                out List<Pawn> participants,
                out string disabledReason);
            ThingDef iconThing = story.iconThing;
            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_SideStory_Command".Translate(
                        story.LabelCap),
                defaultDesc = story.description,
                icon = iconThing?.uiIcon ?? BaseContent.BadTex,
                iconAngle = iconThing?.uiIconAngle ?? 0f,
                iconOffset = iconThing?.uiIconOffset ?? Vector2.zero,
                action = delegate
                {
                    story.Worker?.Start(story, primary, participants);
                }
            };

            if (!ready)
            {
                command.Disable(disabledReason);
            }

            return command;
        }
    }
}
