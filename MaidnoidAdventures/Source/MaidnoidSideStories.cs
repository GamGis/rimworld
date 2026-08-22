using System;
using System.Collections.Generic;
using System.Linq;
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
        public ThingDef commandPawnDef;
        public Type workerClass;
        public ThingDef iconThing;
        public MaidnoidOriginalLineageDef rewardLineage;
        public HediffDef rewardHediff;
        public ThingDef secondaryRewardPawnDef;
        public MaidnoidOriginalLineageDef secondaryRewardLineage;
        public HediffDef secondaryRewardHediff;
        public ThingDef upgradeFrom;
        public ThingDef upgradeTo;
        public RecipeDef upgradeFromRecipe;
        public RecipeDef upgradeToRecipe;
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

            if (rewardHediff != null && rewardLineage == null)
            {
                yield return defName
                    + " defines rewardHediff without rewardLineage.";
            }

            if (secondaryRewardPawnDef != null
                && secondaryRewardLineage != null)
            {
                yield return defName
                    + " defines both secondary reward pawn and lineage.";
            }

            if (secondaryRewardHediff != null
                && secondaryRewardPawnDef == null
                && secondaryRewardLineage == null)
            {
                yield return defName
                    + " defines secondaryRewardHediff without a target.";
            }

            bool hasAnyUpgradeField = upgradeFrom != null
                || upgradeTo != null
                || upgradeFromRecipe != null
                || upgradeToRecipe != null;
            if (hasAnyUpgradeField
                && (upgradeFrom == null
                    || upgradeTo == null
                    || upgradeFromRecipe == null
                    || upgradeToRecipe == null))
            {
                yield return defName
                    + " must define all four upgrade fields.";
            }

            if (upgradeFrom != null
                && primaryLineage?.forms?.Contains(upgradeFrom) != true)
            {
                yield return defName
                    + " upgradeFrom is not in primaryLineage forms.";
            }

            if (upgradeTo != null
                && primaryLineage?.forms?.Contains(upgradeTo) != true)
            {
                yield return defName
                    + " upgradeTo is not in primaryLineage forms.";
            }
        }
    }

    public abstract class MaidnoidSideStoryWorker
    {
        public abstract void Start(
            MaidnoidSideStoryDef story,
            Pawn primary,
            IReadOnlyList<Pawn> participants);

        // 완료한 외전을 도감에서 다시 본다. 완료 처리와 보상은 다시 주지 않는다.
        // 참가 기체가 개조되어 사라졌어도 볼 수 있어야 하므로 폰 없이 동작한다.
        public virtual bool SupportsReplay => false;

        public virtual void Replay(MaidnoidSideStoryDef story)
        {
        }

        // 다시 보기에서 이름 칸을 채울 값. 살아 있는 기체가 있으면 그 이름,
        // 없으면(개조로 사라진 경우) 기체 종류의 이름을 쓴다.
        protected static string ResolveLabel(string defName)
        {
            List<Map> maps = Find.Maps;
            if (maps != null)
            {
                for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
                {
                    List<Pawn> pawns = maps[mapIndex].mapPawns
                        ?.SpawnedPawnsInFaction(Faction.OfPlayer);
                    if (pawns == null)
                    {
                        continue;
                    }

                    for (int index = 0; index < pawns.Count; index++)
                    {
                        Pawn pawn = pawns[index];
                        if (pawn?.def?.defName == defName)
                        {
                            return pawn.LabelShortCap;
                        }
                    }
                }
            }

            return DefDatabase<ThingDef>.GetNamedSilentFail(defName)
                ?.LabelCap.ToString() ?? defName;
        }
    }

    public sealed class MaidnoidSideStoryProgress : IExposable
    {
        public string storyDefName;
        public int nextScene = 1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref storyDefName, "storyDefName");
            Scribe_Values.Look(ref nextScene, "nextScene", 1);
        }
    }

    // 외전 장면 간격은 월드 전체가 아니라 오리지널 기체 계보별로 둔다.
    // 개조로 폰 Def가 바뀌어도 같은 인격의 하루 간격이 이어지도록 ThingDef가
    // 아니라 MaidnoidOriginalLineageDef의 defName을 저장한다.
    public sealed class MaidnoidSideStoryCooldown : IExposable
    {
        public string lineageDefName;
        public int lastSceneTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref lineageDefName, "lineageDefName");
            Scribe_Values.Look(ref lastSceneTick, "lastSceneTick", -1);
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private List<string> completedSideStoryDefNames =
            new List<string>();

        private List<MaidnoidSideStoryProgress> sideStoryProgress =
            new List<MaidnoidSideStoryProgress>();

        private List<MaidnoidSideStoryCooldown> sideStoryCooldowns =
            new List<MaidnoidSideStoryCooldown>();

        // 2026-08-20 이전 저장은 외전 전체가 이 시각 하나를 공유했다.
        // 읽기 키를 남겨 구세이브를 계보별 기록으로 한 번만 이관한다.
        private int legacyLastSideStorySceneTick = -1;

        internal const int SideStoryCooldownTicks = 60000; // 1일

        internal int SideStoryCooldownLeft(MaidnoidSideStoryDef story)
        {
            string lineageDefName = story?.primaryLineage?.defName;
            if (lineageDefName.NullOrEmpty())
            {
                return 0;
            }

            MaidnoidSideStoryCooldown entry = sideStoryCooldowns
                .FirstOrDefault(item => item?.lineageDefName
                    == lineageDefName);
            if (entry == null || entry.lastSceneTick < 0)
            {
                return 0;
            }

            int passed = Find.TickManager.TicksGame - entry.lastSceneTick;
            return Mathf.Max(0, SideStoryCooldownTicks - passed);
        }

        private void MarkSideStoryScene(MaidnoidSideStoryDef story)
        {
            string lineageDefName = story?.primaryLineage?.defName;
            if (lineageDefName.NullOrEmpty())
            {
                return;
            }

            MaidnoidSideStoryCooldown entry = sideStoryCooldowns
                .FirstOrDefault(item => item?.lineageDefName
                    == lineageDefName);
            if (entry == null)
            {
                entry = new MaidnoidSideStoryCooldown
                {
                    lineageDefName = lineageDefName
                };
                sideStoryCooldowns.Add(entry);
            }

            entry.lastSceneTick = Find.TickManager.TicksGame;
        }

        internal int NextSideStoryScene(MaidnoidSideStoryDef story)
        {
            if (story == null || HasCompletedSideStory(story))
            {
                return 1;
            }

            MaidnoidSideStoryProgress entry = sideStoryProgress.FirstOrDefault(
                item => item?.storyDefName == story.defName);
            return Mathf.Clamp(entry?.nextScene ?? 1, 1, 3);
        }

        internal bool TryAdvanceSideStoryScene(
            MaidnoidSideStoryDef story,
            int completedScene)
        {
            if (!IsScenario
                || story == null
                || completedScene < 1
                || completedScene >= 3
                || HasCompletedSideStory(story)
                || NextSideStoryScene(story) != completedScene)
            {
                return false;
            }

            MaidnoidSideStoryProgress entry = sideStoryProgress.FirstOrDefault(
                item => item?.storyDefName == story.defName);
            if (entry == null)
            {
                entry = new MaidnoidSideStoryProgress
                {
                    storyDefName = story.defName
                };
                sideStoryProgress.Add(entry);
            }

            entry.nextScene = completedScene + 1;
            MarkSideStoryScene(story);
            return true;
        }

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
            sideStoryProgress.RemoveAll(
                item => item?.storyDefName == story.defName);
            MarkSideStoryScene(story);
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
            Scribe_Collections.Look(
                ref sideStoryProgress,
                "maidnoidSideStoryProgress",
                LookMode.Deep);
            Scribe_Collections.Look(
                ref sideStoryCooldowns,
                "maidnoidSideStoryCooldowns",
                LookMode.Deep);
            Scribe_Values.Look(
                ref legacyLastSideStorySceneTick,
                "maidnoidLastSideStoryTick",
                -1);

            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            completedSideStoryDefNames ??= new List<string>();
            sideStoryProgress ??= new List<MaidnoidSideStoryProgress>();
            sideStoryCooldowns ??= new List<MaidnoidSideStoryCooldown>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            completedSideStoryDefNames.RemoveAll(
                defName => defName.NullOrEmpty() || !seen.Add(defName));

            seen.Clear();
            sideStoryProgress.RemoveAll(
                entry => entry == null
                    || entry.storyDefName.NullOrEmpty()
                    || completedSideStoryDefNames.Contains(entry.storyDefName)
                    || !seen.Add(entry.storyDefName));
            for (int index = 0; index < sideStoryProgress.Count; index++)
            {
                sideStoryProgress[index].nextScene = Mathf.Clamp(
                    sideStoryProgress[index].nextScene,
                    1,
                    3);
            }

            // 같은 계보의 중복 기록은 가장 최근 시각 하나로 합친다.
            var cooldownByLineage = new Dictionary<string, int>(
                StringComparer.Ordinal);
            for (int index = 0; index < sideStoryCooldowns.Count; index++)
            {
                MaidnoidSideStoryCooldown entry = sideStoryCooldowns[index];
                if (entry == null
                    || entry.lineageDefName.NullOrEmpty()
                    || entry.lastSceneTick < 0)
                {
                    continue;
                }

                if (!cooldownByLineage.TryGetValue(
                        entry.lineageDefName,
                        out int previous)
                    || entry.lastSceneTick > previous)
                {
                    cooldownByLineage[entry.lineageDefName] =
                        entry.lastSceneTick;
                }
            }

            sideStoryCooldowns = cooldownByLineage
                .Select(pair => new MaidnoidSideStoryCooldown
                {
                    lineageDefName = pair.Key,
                    lastSceneTick = pair.Value
                })
                .ToList();

            MigrateLegacySideStoryCooldown();
        }

        private void MigrateLegacySideStoryCooldown()
        {
            if (legacyLastSideStorySceneTick < 0
                || sideStoryCooldowns.Count > 0)
            {
                legacyLastSideStorySceneTick = -1;
                return;
            }

            MaidnoidSideStoryDef candidate = null;
            List<MaidnoidSideStoryProgress> active = sideStoryProgress
                .Where(entry => entry != null && entry.nextScene > 1)
                .ToList();

            // 진행 중인 외전이 하나뿐이면 전역 시각은 그 기체의 마지막 장면이다.
            // 여러 편을 번갈아 본 저장은 어느 것이 마지막인지 알 수 없으므로 잘못된
            // 기체를 잠그기보다 기존 대기시간을 한 번 면제한다.
            if (active.Count == 1)
            {
                candidate = DefDatabase<MaidnoidSideStoryDef>
                    .GetNamedSilentFail(active[0].storyDefName);
            }
            else if (active.Count == 0
                && completedSideStoryDefNames.Count > 0)
            {
                candidate = DefDatabase<MaidnoidSideStoryDef>
                    .GetNamedSilentFail(completedSideStoryDefNames.Last());
            }

            string lineageDefName = candidate?.primaryLineage?.defName;
            if (!lineageDefName.NullOrEmpty())
            {
                sideStoryCooldowns.Add(new MaidnoidSideStoryCooldown
                {
                    lineageDefName = lineageDefName,
                    lastSceneTick = legacyLastSideStorySceneTick
                });
            }

            legacyLastSideStorySceneTick = -1;
        }
    }

    internal static class MaidnoidSideStoryUtility
    {
        private static Dictionary<
            MaidnoidOriginalLineageDef,
            List<MaidnoidSideStoryDef>> storiesByPrimary;
        private static Dictionary<ThingDef, List<MaidnoidSideStoryDef>>
            storiesByCommandPawn;

        internal static IEnumerable<MaidnoidSideStoryDef> StoriesFor(
            Pawn pawn)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            MaidnoidOriginalRecord record = progress?.FindOriginal(pawn);
            if (progress?.IsScenario != true || pawn == null)
            {
                yield break;
            }

            EnsureIndex();
            List<MaidnoidSideStoryDef> stories = null;
            bool requestedByCommandPawn = false;
            if (storiesByCommandPawn.TryGetValue(pawn.def, out var commanded))
            {
                stories = commanded;
                requestedByCommandPawn = true;
            }
            else if (record?.Pawn == pawn
                && record.State == MaidnoidOriginalState.Active
                && record.Lineage != null)
            {
                storiesByPrimary.TryGetValue(record.Lineage, out stories);
            }

            if (stories == null)
            {
                yield break;
            }

            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (!progress.HasCompletedSideStory(story)
                    && (requestedByCommandPawn
                        || story.commandPawnDef == null))
                {
                    yield return story;
                }
            }
        }

        // 이 기체 종류와 관련해 완료한 외전. 도감 다시 보기 목록이 쓴다.
        // 계보의 어느 형태(개조 전/후)로 보든 같은 이야기가 나와야 하므로
        // primaryLineage.forms 전체와 requiredPawns 를 함께 검사한다.
        internal static List<MaidnoidSideStoryDef> CompletedStoriesForDef(
            string defName)
        {
            var result = new List<MaidnoidSideStoryDef>();
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true || defName.NullOrEmpty())
            {
                return result;
            }

            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (!progress.HasCompletedSideStory(story)
                    || story.Worker?.SupportsReplay != true)
                {
                    continue;
                }

                if (StoryInvolves(story, defName))
                {
                    result.Add(story);
                }
            }

            return result;
        }

        private static bool StoryInvolves(
            MaidnoidSideStoryDef story,
            string defName)
        {
            List<ThingDef> forms = story.primaryLineage?.forms;
            if (forms != null)
            {
                for (int index = 0; index < forms.Count; index++)
                {
                    if (forms[index]?.defName == defName)
                    {
                        return true;
                    }
                }
            }

            if (story.requiredOriginals != null)
            {
                for (int index = 0;
                    index < story.requiredOriginals.Count;
                    index++)
                {
                    List<ThingDef> requiredForms =
                        story.requiredOriginals[index]?.forms;
                    if (requiredForms != null
                        && requiredForms.Any(
                            form => form?.defName == defName))
                    {
                        return true;
                    }
                }
            }

            if (story.requiredPawns != null)
            {
                for (int index = 0; index < story.requiredPawns.Count; index++)
                {
                    if (story.requiredPawns[index]?.pawnDef?.defName == defName)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal static IEnumerable<MaidnoidSideStoryDef>
            CompletedUpgradesFor(Pawn pawn)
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
                if (story?.upgradeFrom == pawn.def
                    && story.upgradeTo != null
                    && progress.HasCompletedSideStory(story))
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

            if (story.commandPawnDef != null)
            {
                if (primary.def != story.commandPawnDef)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_NeedPawnCount"
                            .Translate(story.commandPawnDef.LabelCap, 1);
                    return false;
                }

                participants.Add(primary);
            }
            else
            {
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

                if (!participants.Contains(participant))
                {
                    participants.Add(participant);
                }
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
                    ?.IsOpen<Dialog_MaidnoidChoiceDialogue>() == true
                || Find.WindowStack
                    ?.IsOpen<Dialog_MaidnoidSideStoryDialogue>() == true)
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

                int found = participants.Count(
                    pawn => pawn?.def == requirement.pawnDef);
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

            Pawn rewardPawn = story.rewardLineage == null
                ? null
                : FindParticipant(story.rewardLineage, participants);
            Pawn secondaryRewardPawn = story.secondaryRewardLineage != null
                ? FindParticipant(
                    story.secondaryRewardLineage,
                    participants)
                : story.secondaryRewardPawnDef == null
                    ? null
                    : participants.FirstOrDefault(
                        pawn => pawn?.def == story.secondaryRewardPawnDef);
            if (story.rewardHediff != null
                && rewardPawn?.health?.hediffSet == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] Side story "
                    + story.defName
                    + " could not find its reward pawn.");
                return false;
            }

            if (story.secondaryRewardHediff != null
                && secondaryRewardPawn?.health?.hediffSet == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] Side story "
                    + story.defName
                    + " could not find its secondary reward pawn.");
                return false;
            }

            if (story.rewardHediff != null)
            {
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

            if (story.secondaryRewardHediff != null)
            {
                if (!secondaryRewardPawn.health.hediffSet.HasHediff(
                        story.secondaryRewardHediff))
                {
                    Hediff added = secondaryRewardPawn.health.AddHediff(
                        story.secondaryRewardHediff);
                    if (added == null)
                    {
                        Log.Error(
                            "[MaidnoidAdventures] Side story "
                            + story.defName
                            + " could not apply "
                            + story.secondaryRewardHediff.defName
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
            storiesByCommandPawn = new Dictionary<
                ThingDef,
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

                if (story.commandPawnDef != null)
                {
                    if (!storiesByCommandPawn.TryGetValue(
                            story.commandPawnDef,
                            out List<MaidnoidSideStoryDef> commandList))
                    {
                        commandList = new List<MaidnoidSideStoryDef>();
                        storiesByCommandPawn.Add(
                            story.commandPawnDef,
                            commandList);
                    }

                    commandList.Add(story);
                }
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

        protected virtual bool SecondPortraitOnLeft => false;

        protected virtual bool SecondLeads(int scene)
        {
            return scene == 2;
        }

        protected virtual bool IsFirst(Pawn pawn)
        {
            return pawn?.def?.defName == FirstDefName;
        }

        protected virtual bool IsSecond(Pawn pawn)
        {
            return pawn?.def?.defName == SecondDefName;
        }

        public override void Start(
            MaidnoidSideStoryDef story,
            Pawn primary,
            IReadOnlyList<Pawn> participants)
        {
            Pawn first = FindParticipant(participants, IsFirst);
            Pawn second = FindParticipant(participants, IsSecond);
            if (story == null
                || first == null
                || second == null
                || Find.WindowStack == null)
            {
                return;
            }

            int scene = MaidnoidCampaignUtility.Progress
                ?.NextSideStoryScene(story) ?? 1;
            ShowScene(
                story,
                first.LabelShortCap,
                second.LabelShortCap,
                participants,
                scene,
                replay: false);
        }

        public override bool SupportsReplay => true;

        public override void Replay(MaidnoidSideStoryDef story)
        {
            if (story == null || Find.WindowStack == null)
            {
                return;
            }

            string firstLabel = ResolveLabel(FirstDefName);
            string secondLabel = ResolveLabel(SecondDefName);
            var options = new List<FloatMenuOption>();
            for (int scene = 1; scene <= 3; scene++)
            {
                int capturedScene = scene;
                string prefix = DialogueKeyPrefix + capturedScene;
                options.Add(
                    new FloatMenuOption(
                        (prefix + "_Title").Translate(
                            firstLabel,
                            secondLabel),
                        delegate
                        {
                            ShowScene(
                                story,
                                firstLabel,
                                secondLabel,
                                null,
                                capturedScene,
                                replay: true);
                        }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void ShowScene(
            MaidnoidSideStoryDef story,
            string firstLabel,
            string secondLabel,
            IReadOnlyList<Pawn> participants,
            int scene,
            bool replay)
        {
            string prefix = DialogueKeyPrefix + scene;
            bool secondLeads = SecondLeads(scene);
            Find.WindowStack.Add(
                new Dialog_MaidnoidSideStoryDialogue(
                    DialogueIdPrefix + scene,
                    secondLeads ? SecondDefName : FirstDefName,
                    (prefix + "_Title").Translate(firstLabel, secondLabel),
                    (prefix + "_Intro").Translate(firstLabel, secondLabel),
                    SecondPortraitOnLeft ? secondLabel : firstLabel,
                    SecondPortraitOnLeft ? SecondPortrait : FirstPortrait,
                    BuildChoices(prefix, firstLabel, secondLabel),
                    delegate(int _)
                    {
                        if (replay)
                        {
                            return;
                        }

                        if (scene < 3)
                        {
                            MaidnoidCampaignUtility.Progress
                                ?.TryAdvanceSideStoryScene(story, scene);
                        }
                        else
                        {
                            MaidnoidSideStoryUtility.TryComplete(
                                story,
                                participants);
                        }
                    },
                    SecondPortraitOnLeft ? firstLabel : secondLabel,
                    SecondPortraitOnLeft ? FirstPortrait : SecondPortrait));
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices(
            string prefix,
            string firstLabel,
            string secondLabel)
        {
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < Tones.Length; index++)
            {
                int number = index + 1;
                choices.Add(
                    new MaidnoidDialogueChoice(
                        (prefix + "_Choice" + number).Translate(
                            firstLabel,
                            secondLabel),
                        (prefix + "_Reply" + number).Translate(
                            firstLabel,
                            secondLabel),
                        Tones[index]));
            }

            return choices;
        }

        private static Pawn FindParticipant(
            IReadOnlyList<Pawn> participants,
            Func<Pawn, bool> predicate)
        {
            for (int index = 0; index < participants.Count; index++)
            {
                Pawn pawn = participants[index];
                if (predicate(pawn))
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

        protected override bool SecondPortraitOnLeft => true;

        protected override bool SecondLeads(int scene)
        {
            return scene == 1;
        }
    }

    public sealed class PhantomMarinaSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Phantomsail";
        protected override string SecondDefName => "Mech_Marina";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Marina/Marina_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_PhantomMarina_S";
        protected override string DialogueIdPrefix =>
            "side.phantom_marina.";

        protected override bool IsFirst(Pawn pawn)
        {
            return MaidnoidFormSwitchUtility.MatchesFamily(
                pawn,
                "Mech_Phantomsail");
        }

        protected override bool IsSecond(Pawn pawn)
        {
            return MaidnoidFormSwitchUtility.MatchesFamily(
                pawn,
                "Mech_Marina");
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

            foreach (MaidnoidSideStoryDef story
                in MaidnoidSideStoryUtility.CompletedUpgradesFor(__instance))
            {
                yield return MaidnoidLineageUpgradeUtility.BuildCommand(
                    story,
                    __instance);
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

            int cooldown = MaidnoidCampaignUtility.Progress
                ?.SideStoryCooldownLeft(story) ?? 0;
            if (cooldown > 0)
            {
                command.Disable(
                    "MaidnoidAdventures_SideStory_Cooldown".Translate(
                        cooldown.ToStringTicksToPeriod()));
            }
            else if (!ready)
            {
                command.Disable(disabledReason);
            }

            return command;
        }
    }
}
