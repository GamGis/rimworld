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

    public sealed class MaidnoidSideStoryOriginalFormRequirement
    {
        public MaidnoidOriginalLineageDef lineage;
        public ThingDef pawnDef;
    }

    public sealed class MaidnoidSideStoryDef : Def
    {
        public MaidnoidOriginalLineageDef primaryLineage;
        public List<MaidnoidOriginalLineageDef> requiredOriginals;
        public List<MaidnoidSideStoryOriginalFormRequirement>
            requiredOriginalForms;
        public List<MaidnoidSideStoryDef> requiredCompletedStories;
        public List<MaidnoidSideStoryPawnRequirement> requiredPawns;
        public ThingDef commandPawnDef;
        public List<MaidnoidOriginalLineageDef> commandOriginals;
        public Type workerClass;
        public ThingDef iconThing;
        public MaidnoidOriginalLineageDef rewardLineage;
        public HediffDef rewardHediff;
        public ThingDef secondaryRewardPawnDef;
        public MaidnoidOriginalLineageDef secondaryRewardLineage;
        public HediffDef secondaryRewardHediff;
        public HediffDef sharedOriginalRewardHediff;
        public ThingDef upgradeFrom;
        public ThingDef upgradeTo;
        public RecipeDef upgradeFromRecipe;
        public RecipeDef upgradeToRecipe;
        public ThingDef integrationFrom;
        // 일부 통합은 구매 기체를 재료로 쓰고, 일부는 구매한 규격 권한만 쓴다.
        // 목적지 ThingDef를 별도로 두어 두 계약을 같은 필드로 흉내 내지 않는다.
        public ThingDef integrationTo;
        public MaidnoidOriginalLineageDef integrationTargetLineage;
        public string requiredMorganGrantField;
        public MaidnoidMilestone requiredMilestone;
        public bool hideUntilUnlocked;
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

            if (!requiredOriginalForms.NullOrEmpty())
            {
                var seenFormLineages =
                    new HashSet<MaidnoidOriginalLineageDef>();
                for (int index = 0;
                    index < requiredOriginalForms.Count;
                    index++)
                {
                    MaidnoidSideStoryOriginalFormRequirement requirement =
                        requiredOriginalForms[index];
                    if (requirement?.lineage == null
                        || requirement.pawnDef == null)
                    {
                        yield return defName
                            + " contains an incomplete original form requirement.";
                    }
                    else if (!seenFormLineages.Add(requirement.lineage))
                    {
                        yield return defName
                            + " contains duplicate original form lineage "
                            + requirement.lineage.defName
                            + ".";
                    }
                    else if (requiredOriginals?.Contains(
                            requirement.lineage) != true)
                    {
                        yield return defName
                            + " requires a form for a non-required lineage "
                            + requirement.lineage.defName
                            + ".";
                    }
                    else if (!requirement.lineage.AcceptsForm(
                            requirement.pawnDef))
                    {
                        yield return defName
                            + " requires form "
                            + requirement.pawnDef.defName
                            + " outside lineage "
                            + requirement.lineage.defName
                            + ".";
                    }
                }
            }

            if (!requiredCompletedStories.NullOrEmpty())
            {
                var seenStories = new HashSet<MaidnoidSideStoryDef>();
                for (int index = 0;
                    index < requiredCompletedStories.Count;
                    index++)
                {
                    MaidnoidSideStoryDef prerequisite =
                        requiredCompletedStories[index];
                    if (prerequisite == null)
                    {
                        yield return defName
                            + " contains a null prerequisite story.";
                    }
                    else if (prerequisite == this)
                    {
                        yield return defName
                            + " requires itself as a prerequisite.";
                    }
                    else if (!seenStories.Add(prerequisite))
                    {
                        yield return defName
                            + " contains duplicate prerequisite story "
                            + prerequisite.defName
                            + ".";
                    }
                }
            }

            if (!commandOriginals.NullOrEmpty())
            {
                var seenCommandOriginals =
                    new HashSet<MaidnoidOriginalLineageDef>();
                for (int index = 0; index < commandOriginals.Count; index++)
                {
                    MaidnoidOriginalLineageDef lineage =
                        commandOriginals[index];
                    if (lineage == null)
                    {
                        yield return defName
                            + " contains a null commandOriginal.";
                    }
                    else if (!seenCommandOriginals.Add(lineage))
                    {
                        yield return defName
                            + " contains duplicate command original "
                            + lineage.defName
                            + ".";
                    }
                    else if (requiredOriginals?.Contains(lineage) != true)
                    {
                        yield return defName
                            + " command original "
                            + lineage.defName
                            + " is not required by the story.";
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

            if (sharedOriginalRewardHediff != null
                && (requiredOriginals == null
                    || requiredOriginals.Count < 2))
            {
                yield return defName
                    + " defines a shared original reward for fewer than two originals.";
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

            bool hasAnyIntegrationField = integrationFrom != null
                || integrationTo != null
                || integrationTargetLineage != null
                || !requiredMorganGrantField.NullOrEmpty();
            if (hasAnyIntegrationField
                && (integrationFrom == null
                    || (integrationTo == null
                        && integrationTargetLineage == null)
                    || requiredMorganGrantField.NullOrEmpty()))
            {
                yield return defName
                    + " must define an integration source, destination, and authorization.";
            }

            if (integrationTo != null && integrationTargetLineage != null)
            {
                yield return defName
                    + " cannot define both integrationTo and integrationTargetLineage.";
            }

            if (hasAnyIntegrationField && hasAnyUpgradeField)
            {
                yield return defName
                    + " cannot define both upgrade and integration fields.";
            }

            if (integrationFrom != null
                && primaryLineage?.forms?.Contains(integrationFrom) != true)
            {
                yield return defName
                    + " integrationFrom is not in primaryLineage forms.";
            }

            if (integrationTo != null
                && primaryLineage?.AcceptsForm(integrationTo) != true)
            {
                yield return defName
                    + " integrationTo is not in primaryLineage forms.";
            }

            if (integrationTargetLineage != null
                && requiredOriginals?.Contains(integrationTargetLineage) != true)
            {
                yield return defName
                    + " integrationTargetLineage is not required.";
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

    // 외전 장면 간격은 이야기별로 둔다. 같은 기체가 여러 외전에 등장해도
    // 서로의 다음 장면을 막지 않으며, 한 외전 안의 1일 간격만 유지한다.
    public sealed class MaidnoidSideStoryCooldown : IExposable
    {
        public string storyDefName;

        // 2026-09-03 이전 저장은 주역 계보 이름으로 대기시간을 저장했다.
        // 읽기 키를 유지해 진행 중인 한 외전으로 안전하게 이관한다.
        public string lineageDefName;
        public int lastSceneTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref storyDefName, "storyDefName");
            Scribe_Values.Look(ref lineageDefName, "lineageDefName");
            Scribe_Values.Look(ref lastSceneTick, "lastSceneTick", -1);
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private List<string> completedSideStoryDefNames =
            new List<string>();

        // Lineage refits the player actually carried out. Gestation of the upgraded
        // form opens only after this, not merely after the side story is finished.
        private List<string> performedLineageUpgradeDefNames =
            new List<string>();

        // Saves made before the refit record existed: once per load, a story whose
        // upgraded form the colony already owns counts as performed. Not saved.
        private bool lineageUpgradeBackfillDone;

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
            string storyDefName = story?.defName;
            if (storyDefName.NullOrEmpty())
            {
                return 0;
            }

            MaidnoidSideStoryCooldown entry = sideStoryCooldowns
                .FirstOrDefault(item => item?.storyDefName
                    == storyDefName);
            if (entry == null || entry.lastSceneTick < 0)
            {
                return 0;
            }

            int passed = Find.TickManager.TicksGame - entry.lastSceneTick;
            return Mathf.Max(0, SideStoryCooldownTicks - passed);
        }

        private void MarkSideStoryScene(MaidnoidSideStoryDef story)
        {
            string storyDefName = story?.defName;
            if (storyDefName.NullOrEmpty())
            {
                return;
            }

            MaidnoidSideStoryCooldown entry = sideStoryCooldowns
                .FirstOrDefault(item => item?.storyDefName
                    == storyDefName);
            if (entry == null)
            {
                entry = new MaidnoidSideStoryCooldown
                {
                    storyDefName = storyDefName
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
            int completedScene,
            IReadOnlyList<Pawn> participants)
        {
            if (!IsScenario
                || story == null
                || completedScene < 1
                || completedScene >= 3
                || HasCompletedSideStory(story)
                || NextSideStoryScene(story) != completedScene
                || !MaidnoidSideStoryUtility.RequirePoweredParticipants(
                    participants))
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

        internal bool HasPerformedLineageUpgrade(MaidnoidSideStoryDef story)
        {
            if (story == null)
            {
                return false;
            }

            BackfillLineageUpgradesOnce();
            return performedLineageUpgradeDefNames.Contains(story.defName);
        }

        internal void RecordLineageUpgrade(MaidnoidSideStoryDef story)
        {
            if (story != null
                && !performedLineageUpgradeDefNames.Contains(story.defName))
            {
                performedLineageUpgradeDefNames.Add(story.defName);
            }
        }

        private void BackfillLineageUpgradesOnce()
        {
            if (lineageUpgradeBackfillDone)
            {
                return;
            }

            lineageUpgradeBackfillDone = true;
            List<Pawn> owned = PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction;
            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (story?.upgradeTo == null
                    || !HasCompletedSideStory(story)
                    || performedLineageUpgradeDefNames.Contains(story.defName))
                {
                    continue;
                }

                for (int pawnIndex = 0; pawnIndex < owned.Count; pawnIndex++)
                {
                    if (owned[pawnIndex]?.def == story.upgradeTo)
                    {
                        performedLineageUpgradeDefNames.Add(story.defName);
                        break;
                    }
                }
            }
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
            Scribe_Collections.Look(
                ref performedLineageUpgradeDefNames,
                "maidnoidPerformedLineageUpgrades",
                LookMode.Value);

            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            performedLineageUpgradeDefNames ??= new List<string>();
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

            MigrateLineageSideStoryCooldowns();

            // 같은 외전의 중복 기록은 가장 최근 시각 하나로 합친다.
            var cooldownByStory = new Dictionary<string, int>(
                StringComparer.Ordinal);
            for (int index = 0; index < sideStoryCooldowns.Count; index++)
            {
                MaidnoidSideStoryCooldown entry = sideStoryCooldowns[index];
                if (entry == null
                    || entry.storyDefName.NullOrEmpty()
                    || entry.lastSceneTick < 0)
                {
                    continue;
                }

                if (!cooldownByStory.TryGetValue(
                        entry.storyDefName,
                        out int previous)
                    || entry.lastSceneTick > previous)
                {
                    cooldownByStory[entry.storyDefName] =
                        entry.lastSceneTick;
                }
            }

            sideStoryCooldowns = cooldownByStory
                .Select(pair => new MaidnoidSideStoryCooldown
                {
                    storyDefName = pair.Key,
                    lastSceneTick = pair.Value
                })
                .ToList();

            MigrateLegacySideStoryCooldown();
        }

        private void MigrateLineageSideStoryCooldowns()
        {
            for (int index = 0; index < sideStoryCooldowns.Count; index++)
            {
                MaidnoidSideStoryCooldown entry = sideStoryCooldowns[index];
                if (entry == null
                    || !entry.storyDefName.NullOrEmpty()
                    || entry.lineageDefName.NullOrEmpty()
                    || entry.lastSceneTick < 0)
                {
                    continue;
                }

                List<MaidnoidSideStoryDef> candidates = sideStoryProgress
                    .Where(progress => progress != null
                        && progress.nextScene > 1
                        && !progress.storyDefName.NullOrEmpty())
                    .Select(progress => DefDatabase<MaidnoidSideStoryDef>
                        .GetNamedSilentFail(progress.storyDefName))
                    .Where(story => story?.primaryLineage?.defName
                        == entry.lineageDefName)
                    .Distinct()
                    .ToList();

                // 어느 외전의 직전 장면인지 하나로 특정될 때만 이관한다.
                // 여러 편이 진행 중이면 잘못된 외전을 잠그지 않고 면제한다.
                if (candidates.Count == 1)
                {
                    entry.storyDefName = candidates[0].defName;
                }

                entry.lineageDefName = null;
            }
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

            string storyDefName = candidate?.defName;
            if (!storyDefName.NullOrEmpty())
            {
                sideStoryCooldowns.Add(new MaidnoidSideStoryCooldown
                {
                    storyDefName = storyDefName,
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
        private static Dictionary<
            MaidnoidOriginalLineageDef,
            List<MaidnoidSideStoryDef>> storiesByCommandOriginal;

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
            var stories = new List<MaidnoidSideStoryDef>();
            var requestedByCommandTarget =
                new HashSet<MaidnoidSideStoryDef>();
            if (storiesByCommandPawn.TryGetValue(pawn.def, out var commanded))
            {
                AddUniqueStories(
                    stories,
                    requestedByCommandTarget,
                    commanded,
                    explicitCommand: true);
            }

            if (record?.Pawn == pawn
                && record.State == MaidnoidOriginalState.Active
                && record.Lineage != null)
            {
                if (storiesByCommandOriginal.TryGetValue(
                        record.Lineage,
                        out var originalCommands))
                {
                    AddUniqueStories(
                        stories,
                        requestedByCommandTarget,
                        originalCommands,
                        explicitCommand: true);
                }

                if (storiesByPrimary.TryGetValue(
                        record.Lineage,
                        out var primaryStories))
                {
                    AddUniqueStories(
                        stories,
                        requestedByCommandTarget,
                        primaryStories,
                        explicitCommand: false);
                }
            }

            if (stories.Count == 0)
            {
                yield break;
            }

            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (!progress.HasCompletedSideStory(story)
                    && (requestedByCommandTarget.Contains(story)
                        || story.commandPawnDef == null)
                    && RequiredRosterExists(story, progress)
                    && (!story.hideUntilUnlocked
                        || UnlockPrerequisitesMet(story, progress)))
                {
                    yield return story;
                }
            }
        }

        /// <summary>
        /// 아직 한 번도 확보하지 않은 필수 참가자 때문에 외전 버튼이 먼저
        /// 쌓이지 않게 한다. 이미 등록된 오리지널의 백업·지도 이탈이나
        /// 징집·다운처럼 되돌릴 수 있는 상태는 여기서 숨기지 않고,
        /// TryResolveParticipants가 종전처럼 비활성 사유를 표시한다.
        /// </summary>
        private static bool RequiredRosterExists(
            MaidnoidSideStoryDef story,
            MaidnoidCampaignWorldComponent progress)
        {
            if (story == null || progress == null)
            {
                return false;
            }

            if (!story.requiredOriginals.NullOrEmpty())
            {
                for (int index = 0;
                    index < story.requiredOriginals.Count;
                    index++)
                {
                    MaidnoidOriginalLineageDef lineage =
                        story.requiredOriginals[index];
                    if (lineage == null || FindRecord(progress, lineage) == null)
                    {
                        return false;
                    }
                }
            }

            if (story.requiredPawns.NullOrEmpty())
            {
                return true;
            }

            List<Pawn> playerPawns = PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction;
            for (int index = 0; index < story.requiredPawns.Count; index++)
            {
                MaidnoidSideStoryPawnRequirement requirement =
                    story.requiredPawns[index];
                if (requirement?.pawnDef == null
                    || requirement.count <= 0
                    || playerPawns.Count(
                        pawn => pawn?.def == requirement.pawnDef)
                        < requirement.count)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 숨김 외전의 영구적인 해금 조건만 확인한다. 징집·부상·지도 이탈처럼
        /// 잠깐 바뀌는 상태는 기존 비활성 사유로 보여 주고, 아직 오지 않은 이야기만
        /// 기즈모에서 감춘다.
        /// </summary>
        private static bool UnlockPrerequisitesMet(
            MaidnoidSideStoryDef story,
            MaidnoidCampaignWorldComponent progress)
        {
            if (!story.requiredCompletedStories.NullOrEmpty())
            {
                for (int index = 0;
                    index < story.requiredCompletedStories.Count;
                    index++)
                {
                    MaidnoidSideStoryDef prerequisite =
                        story.requiredCompletedStories[index];
                    if (prerequisite == null
                        || !progress.HasCompletedSideStory(prerequisite))
                    {
                        return false;
                    }
                }
            }

            if (story.requiredMilestone != MaidnoidMilestone.None
                && !progress.HasMilestone(story.requiredMilestone))
            {
                return false;
            }

            if (!story.requiredMorganGrantField.NullOrEmpty()
                && !MorganTacticalDispatchAuthorization.HasPurchased(
                    story.requiredMorganGrantField))
            {
                return false;
            }

            if (!story.requiredOriginalForms.NullOrEmpty())
            {
                for (int index = 0;
                    index < story.requiredOriginalForms.Count;
                    index++)
                {
                    MaidnoidSideStoryOriginalFormRequirement requirement =
                        story.requiredOriginalForms[index];
                    MaidnoidOriginalRecord record = requirement == null
                        ? null
                        : FindRecord(progress, requirement.lineage);
                    if (record?.State != MaidnoidOriginalState.Active
                        || record.Pawn?.def != requirement.pawnDef)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static void AddUniqueStories(
            List<MaidnoidSideStoryDef> destination,
            HashSet<MaidnoidSideStoryDef> explicitCommands,
            List<MaidnoidSideStoryDef> source,
            bool explicitCommand)
        {
            if (source == null)
            {
                return;
            }

            for (int index = 0; index < source.Count; index++)
            {
                MaidnoidSideStoryDef story = source[index];
                if (story != null && !destination.Contains(story))
                {
                    destination.Add(story);
                }

                if (explicitCommand && story != null)
                {
                    explicitCommands.Add(story);
                }
            }
        }

        // 이 기체 종류와 관련해 완료한 외전. 도감 다시 보기 목록이 쓴다.
        // 계보의 어느 형태(개조 전/후)로 보든 같은 이야기가 나와야 하므로
        // primaryLineage.forms 전체와 requiredPawns 를 함께 검사한다.
        internal static List<MaidnoidSideStoryDef> CompletedStoriesForLedger(
            Pawn pawn)
        {
            var result = new List<MaidnoidSideStoryDef>();
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            MaidnoidOriginalRecord record = progress?.FindOriginal(pawn);
            if (progress?.IsScenario != true
                || record?.Pawn != pawn
                || record.State != MaidnoidOriginalState.Active)
            {
                return result;
            }

            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (progress.HasCompletedSideStory(story)
                    && StoryInvolves(story, pawn.def.defName))
                {
                    result.Add(story);
                }
            }

            return result;
        }

        internal static bool HasCompletedStoryForLedger(Pawn pawn)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            MaidnoidOriginalRecord record = progress?.FindOriginal(pawn);
            if (progress?.IsScenario != true
                || record?.Pawn != pawn
                || record.State != MaidnoidOriginalState.Active)
            {
                return false;
            }

            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (progress.HasCompletedSideStory(story)
                    && StoryInvolves(story, pawn.def.defName))
                {
                    return true;
                }
            }

            return false;
        }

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
            if (LineageInvolves(story.primaryLineage, defName))
            {
                return true;
            }

            if (story.requiredOriginals != null)
            {
                for (int index = 0;
                    index < story.requiredOriginals.Count;
                    index++)
                {
                    if (LineageInvolves(
                            story.requiredOriginals[index],
                            defName))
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

        private static bool LineageInvolves(
            MaidnoidOriginalLineageDef lineage,
            string defName)
        {
            return lineage?.forms?.Any(
                    form => form?.defName == defName) == true
                || lineage?.integrationForms?.Any(
                    form => form?.defName == defName) == true;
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
                bool isStandard = story?.upgradeFrom == pawn.def
                    && story.upgradeTo != null;
                bool isIntegration = story?.integrationFrom == pawn.def
                    && (story.integrationTo != null
                        || story.integrationTargetLineage != null);
                if ((isStandard || isIntegration)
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

            if (!IsPoweredOn(primary))
            {
                disabledReason =
                    "MaidnoidAdventures_SideStory_PoweredOff"
                        .Translate(primary.LabelShortCap);
                return false;
            }

            if (story.integrationFrom != null
                && primary.def != story.integrationFrom)
            {
                disabledReason =
                    "MaidnoidAdventures_LineageIntegration_SourceUnavailable"
                        .Translate();
                return false;
            }

            if (!story.requiredMorganGrantField.NullOrEmpty()
                && !MorganTacticalDispatchAuthorization.HasPurchased(
                    story.requiredMorganGrantField))
            {
                disabledReason =
                    "MaidnoidAdventures_LineageIntegration_PurchaseRequired"
                        .Translate();
                return false;
            }

            if (!story.requiredCompletedStories.NullOrEmpty())
            {
                for (int index = 0;
                    index < story.requiredCompletedStories.Count;
                    index++)
                {
                    MaidnoidSideStoryDef prerequisite =
                        story.requiredCompletedStories[index];
                    if (prerequisite == null
                        || !progress.HasCompletedSideStory(prerequisite))
                    {
                        disabledReason =
                            "MaidnoidAdventures_SideStory_Prerequisite"
                                .Translate(prerequisite?.LabelCap ?? "?");
                        return false;
                    }
                }
            }

            if (story.requiredMilestone != MaidnoidMilestone.None
                && !progress.HasMilestone(story.requiredMilestone))
            {
                disabledReason =
                    "MaidnoidAdventures_SideStory_MilestoneRequired"
                        .Translate();
                return false;
            }

            bool isCommandPawn = story.commandPawnDef != null
                && primary.def == story.commandPawnDef;
            if (isCommandPawn)
            {
                participants.Add(primary);
            }
            else
            {
                MaidnoidOriginalRecord primaryRecord =
                    progress.FindOriginal(primary);
                bool acceptsOriginal = story.commandOriginals.NullOrEmpty()
                    ? story.commandPawnDef == null
                        && primaryRecord?.Lineage == story.primaryLineage
                    : story.commandOriginals.Contains(
                        primaryRecord?.Lineage);
                if (!acceptsOriginal
                    || primaryRecord?.Pawn != primary
                    || primaryRecord.State != MaidnoidOriginalState.Active)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_NeedOriginal"
                            .Translate(primaryRecord?.Lineage?.LabelCap
                                ?? story.primaryLineage?.LabelCap
                                ?? "?");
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

                MaidnoidSideStoryOriginalFormRequirement formRequirement =
                    story.requiredOriginalForms?.FirstOrDefault(
                        requirement => requirement?.lineage == lineage);
                if (formRequirement?.pawnDef != null
                    && participant.def != formRequirement.pawnDef)
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_RequiredForm"
                            .Translate(
                                participant.LabelShortCap,
                                formRequirement.pawnDef.LabelCap);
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

                if (!IsPoweredOn(participant))
                {
                    disabledReason =
                        "MaidnoidAdventures_SideStory_PoweredOff"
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
                Pawn poweredOff = null;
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

                    if (!IsPoweredOn(pawn))
                    {
                        poweredOff ??= pawn;
                        continue;
                    }

                    participants.Add(pawn);
                    found++;
                }

                if (found >= requirement.count)
                {
                    continue;
                }

                disabledReason = poweredOff != null
                    ? "MaidnoidAdventures_SideStory_PoweredOff".Translate(
                        poweredOff.LabelShortCap)
                    : "MaidnoidAdventures_SideStory_NeedPawnCount".Translate(
                        requirement.pawnDef.LabelCap,
                        requirement.count);
                return false;
            }

            return true;
        }

        // 자체 종료와 휴면은 다운 상태가 아니어도 대화할 수 없는 상태다.
        // 충전 중인 기체는 전원이 꺼진 것은 아니므로 여기서 막지 않는다.
        private static bool IsPoweredOn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Downed || !pawn.Spawned
                || pawn.TryGetComp<CompCanBeDormant>()?.Awake == false)
            {
                return false;
            }

            Need_MechEnergy energy = pawn.needs?.energy;
            return energy == null
                || (energy.CurLevel > 0f && !energy.IsSelfShutdown);
        }

        internal static bool RequirePoweredParticipants(
            IReadOnlyList<Pawn> participants)
        {
            if (participants == null || participants.Count == 0)
            {
                return false;
            }

            for (int index = 0; index < participants.Count; index++)
            {
                Pawn pawn = participants[index];
                if (IsPoweredOn(pawn))
                {
                    continue;
                }

                Messages.Message(
                    "MaidnoidAdventures_SideStory_PoweredOff".Translate(
                        pawn?.LabelShortCap ?? "?"),
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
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
                || progress.HasCompletedSideStory(story)
                || !RequirePoweredParticipants(participants))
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
            List<Pawn> sharedRewardPawns =
                story.sharedOriginalRewardHediff == null
                    ? null
                    : story.requiredOriginals
                        .Select(lineage => FindParticipant(
                            lineage,
                            participants))
                        .ToList();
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

            if (story.sharedOriginalRewardHediff != null
                && sharedRewardPawns.Any(
                    pawn => pawn?.health?.hediffSet == null))
            {
                Log.Error(
                    "[MaidnoidAdventures] Side story "
                    + story.defName
                    + " could not find every shared reward pawn.");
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

            if (story.sharedOriginalRewardHediff != null)
            {
                for (int index = 0; index < sharedRewardPawns.Count; index++)
                {
                    Pawn pawn = sharedRewardPawns[index];
                    if (pawn.health.hediffSet.HasHediff(
                            story.sharedOriginalRewardHediff))
                    {
                        continue;
                    }

                    Hediff added = pawn.health.AddHediff(
                        story.sharedOriginalRewardHediff);
                    if (added == null)
                    {
                        Log.Error(
                            "[MaidnoidAdventures] Side story "
                            + story.defName
                            + " could not apply shared reward "
                            + story.sharedOriginalRewardHediff.defName
                            + ".");
                        return false;
                    }
                }
            }

            if (!progress.TryCompleteSideStory(story))
            {
                return false;
            }
            Pawn messagePawn = rewardPawn
                ?? sharedRewardPawns?.FirstOrDefault();
            Thing lookTarget = messagePawn;
            Messages.Message(
                "MaidnoidAdventures_SideStory_Completed".Translate(
                    story.LabelCap,
                    messagePawn?.LabelShortCap ?? string.Empty),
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
            storiesByCommandOriginal = new Dictionary<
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

                if (!story.commandOriginals.NullOrEmpty())
                {
                    for (int commandIndex = 0;
                        commandIndex < story.commandOriginals.Count;
                        commandIndex++)
                    {
                        MaidnoidOriginalLineageDef commandOriginal =
                            story.commandOriginals[commandIndex];
                        if (commandOriginal == null)
                        {
                            continue;
                        }

                        if (!storiesByCommandOriginal.TryGetValue(
                                commandOriginal,
                                out List<MaidnoidSideStoryDef>
                                    originalCommandList))
                        {
                            originalCommandList =
                                new List<MaidnoidSideStoryDef>();
                            storiesByCommandOriginal.Add(
                                commandOriginal,
                                originalCommandList);
                        }

                        originalCommandList.Add(story);
                    }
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

        protected virtual string SecondDefNameForScene(int scene)
        {
            return SecondDefName;
        }

        protected virtual string FirstDefNameForScene(int scene)
        {
            return FirstDefName;
        }

        protected virtual string SecondPortraitForScene(int scene)
        {
            return SecondPortrait;
        }

        protected virtual string FirstPortraitForScene(int scene)
        {
            return FirstPortrait;
        }

        protected virtual string FirstPortraitForPawn(Pawn pawn, int scene)
        {
            return FirstPortraitForScene(scene);
        }

        protected virtual string SecondPortraitForPawn(Pawn pawn, int scene)
        {
            return SecondPortraitForScene(scene);
        }

        protected virtual bool IsFirstForScene(Pawn pawn, int scene)
        {
            return FirstDefNameForScene(scene) == FirstDefName
                ? IsFirst(pawn)
                : pawn?.def?.defName == FirstDefNameForScene(scene);
        }

        protected virtual bool IsSecondForScene(Pawn pawn, int scene)
        {
            return SecondDefNameForScene(scene) == SecondDefName
                ? IsSecond(pawn)
                : pawn?.def?.defName == SecondDefNameForScene(scene);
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
            int scene = MaidnoidCampaignUtility.Progress
                ?.NextSideStoryScene(story) ?? 1;
            Pawn first = FindParticipant(
                participants,
                pawn => IsFirstForScene(pawn, scene));
            Pawn second = FindParticipant(
                participants,
                pawn => IsSecondForScene(pawn, scene));
            if (story == null
                || first == null
                || second == null
                || Find.WindowStack == null)
            {
                return;
            }

            ShowScene(
                story,
                first.LabelShortCap,
                second.LabelShortCap,
                participants,
                scene,
                false,
                first,
                second);
        }

        public override bool SupportsReplay => true;

        public override void Replay(MaidnoidSideStoryDef story)
        {
            if (story == null || Find.WindowStack == null)
            {
                return;
            }

            var options = new List<FloatMenuOption>();
            for (int scene = 1; scene <= 3; scene++)
            {
                int capturedScene = scene;
                string firstLabel = ResolveLabel(
                    FirstDefNameForScene(capturedScene));
                string secondLabel = ResolveLabel(
                    SecondDefNameForScene(capturedScene));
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
                                true,
                                null,
                                null);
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
            bool replay,
            Pawn firstPawn,
            Pawn secondPawn)
        {
            string prefix = DialogueKeyPrefix + scene;
            bool secondLeads = SecondLeads(scene);
            string firstDefName = FirstDefNameForScene(scene);
            string secondDefName = SecondDefNameForScene(scene);
            string firstPortrait = FirstPortraitForPawn(firstPawn, scene);
            string secondPortrait = SecondPortraitForPawn(secondPawn, scene);
            Find.WindowStack.Add(
                new Dialog_MaidnoidSideStoryDialogue(
                    DialogueIdPrefix + scene,
                    secondLeads ? secondDefName : firstDefName,
                    (prefix + "_Title").Translate(firstLabel, secondLabel),
                    (prefix + "_Intro").Translate(firstLabel, secondLabel),
                    SecondPortraitOnLeft ? secondLabel : firstLabel,
                    SecondPortraitOnLeft ? secondPortrait : firstPortrait,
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
                                ?.TryAdvanceSideStoryScene(
                                    story,
                                    scene,
                                    participants);
                        }
                        else
                        {
                            MaidnoidSideStoryUtility.TryComplete(
                                story,
                                participants);
                        }
                    },
                    SecondPortraitOnLeft ? firstLabel : secondLabel,
                    SecondPortraitOnLeft ? firstPortrait : secondPortrait));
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

    public sealed class LinlinLinfeiSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Linlin";
        protected override string SecondDefName => "Mech_Linfei";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Linlin/Linlin_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Linfei/Linfei_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_LinlinLinfei_S";
        protected override string DialogueIdPrefix =>
            "side.linlin_linfei.";

        protected override bool SecondLeads(int scene)
        {
            return scene == 1;
        }
    }

    public sealed class HarvesterChaserSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Harvester";
        protected override string SecondDefName => "Mech_Azurtrail";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Harvester/Harvester_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Azurtrail/Azurtrail_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_HarvesterChaser_S";
        protected override string DialogueIdPrefix =>
            "side.harvester_chaser.";
    }

    public sealed class PrimeraRedKnightSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Primera";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Primera/Primera_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_PrimeraRedKnight_S";
        protected override string DialogueIdPrefix =>
            "side.primera_redknight.";
    }

    public sealed class TikiFinalLineagesSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Tiki";
        protected override string SecondDefName => "Mech_Misti";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Tiki/Tiki_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Misti/Misti_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_TikiFinalLineages_S";
        protected override string DialogueIdPrefix =>
            "side.tiki_final_lineages.";

        protected override string SecondDefNameForScene(int scene)
        {
            switch (scene)
            {
                case 2:
                    return "Mech_Porterline";
                case 3:
                    return "Mech_Chaser";
                default:
                    return "Mech_Misti";
            }
        }

        protected override string SecondPortraitForScene(int scene)
        {
            switch (scene)
            {
                case 2:
                    return "Things/Pawn/Mechanoid/Porterline/Porterline_south";
                case 3:
                    return "Things/Pawn/Mechanoid/Chaser/Chaser_south";
                default:
                    return SecondPortrait;
            }
        }

        protected override bool IsSecondForScene(Pawn pawn, int scene)
        {
            return pawn?.def?.defName == SecondDefNameForScene(scene);
        }

        protected override bool SecondLeads(int scene)
        {
            return false;
        }
    }

    public sealed class VivianChariotPastSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_CChariot";
        protected override string SecondDefName => "Mech_Steelvivian";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Chariot/Chariot_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_VivianChariotPast_S";
        protected override string DialogueIdPrefix =>
            "side.vivian_chariot_past.";
    }

    // 솔티의 결전형 통합은 같은 오리지널이 차체만 바꾸는 전환이다.
    // 관계 외전마다 두 defName과 초상 경로를 따로 적으면 새 외전을 추가할 때
    // 한쪽만 빠뜨리기 쉬우므로, 참가 판정과 현재 차체 초상을 한곳에서 관리한다.
    internal static class MaidnoidSideStorySortieForms
    {
        private const string EverydayDefName = "Mech_Sortie";
        private const string DecisiveDefName = "Mech_SortieBuster";
        private const string EverydayPortrait =
            "Things/Pawn/Mechanoid/Sortie/Sortie_south";

        internal static bool Accepts(Pawn pawn)
        {
            string defName = pawn?.def?.defName;
            return defName == EverydayDefName || defName == DecisiveDefName;
        }

        internal static string PortraitFor(Pawn pawn)
        {
            pawn ??= PawnsFinder.AllMapsWorldAndTemporary_Alive
                .FirstOrDefault(candidate =>
                    Accepts(candidate)
                    && MaidnoidCampaignUtility.Progress
                        ?.IsOriginal(candidate) == true);
            return MaidnoidAffinityProfiles.TryGet(
                    pawn,
                    out MaidnoidAffinityProfile profile)
                ? profile.PortraitPath
                : EverydayPortrait;
        }
    }

    public sealed class MaidnoidTeaPartySideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_CChariot";
        protected override string SecondDefName => "Mech_Steelvivian";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Chariot/Chariot_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_TeaParty_S";
        protected override string DialogueIdPrefix =>
            "side.tea_party.";

        protected override string FirstDefNameForScene(int scene)
        {
            switch (scene)
            {
                case 2:
                    return "Mech_Sortie";
                case 3:
                    return "Mech_TechRegina";
                default:
                    return FirstDefName;
            }
        }

        protected override string SecondDefNameForScene(int scene)
        {
            switch (scene)
            {
                case 2:
                    return "Mech_Azurtrail";
                case 3:
                    return "Mech_Grace";
                default:
                    return SecondDefName;
            }
        }

        protected override string FirstPortraitForScene(int scene)
        {
            switch (scene)
            {
                case 2:
                    return "Things/Pawn/Mechanoid/Sortie/Sortie_south";
                case 3:
                    return "Things/Pawn/Mechanoid/TechRegina/TechRegina_south";
                default:
                    return FirstPortrait;
            }
        }

        protected override string SecondPortraitForScene(int scene)
        {
            switch (scene)
            {
                case 2:
                    return "Things/Pawn/Mechanoid/Azurtrail/Azurtrail_south";
                case 3:
                    return "Things/Pawn/Mechanoid/Grace/Grace_south";
                default:
                    return SecondPortrait;
            }
        }

        protected override bool IsFirstForScene(Pawn pawn, int scene)
        {
            return scene == 2
                ? MaidnoidSideStorySortieForms.Accepts(pawn)
                : base.IsFirstForScene(pawn, scene);
        }

        protected override string FirstPortraitForPawn(Pawn pawn, int scene)
        {
            return scene == 2
                ? MaidnoidSideStorySortieForms.PortraitFor(pawn)
                : base.FirstPortraitForPawn(pawn, scene);
        }

        protected override bool SecondLeads(int scene)
        {
            return false;
        }
    }

    public sealed class SortieMagnaSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Sortie";
        protected override string SecondDefName => "Mech_Magna";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Sortie/Sortie_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Magna/Magna_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_SortieMagna_S";
        protected override string DialogueIdPrefix =>
            "side.sortie_magna.";

        protected override bool IsFirst(Pawn pawn)
        {
            return MaidnoidSideStorySortieForms.Accepts(pawn);
        }

        protected override string FirstPortraitForPawn(Pawn pawn, int scene)
        {
            return MaidnoidSideStorySortieForms.PortraitFor(pawn);
        }
    }

    public sealed class VivianMorganSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Morgan";
        protected override string SecondDefName => "Mech_Steelvivian";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Morgan/Morgan_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_VivianMorgan_S";
        protected override string DialogueIdPrefix =>
            "side.vivian_morgan.";
    }

    public sealed class VivianSortieSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Steelvivian";
        protected override string SecondDefName => "Mech_Sortie";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Sortie/Sortie_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_VivianSortie_S";
        protected override string DialogueIdPrefix =>
            "side.vivian_sortie.";

        protected override bool IsSecond(Pawn pawn)
        {
            return MaidnoidSideStorySortieForms.Accepts(pawn);
        }

        protected override string SecondPortraitForPawn(Pawn pawn, int scene)
        {
            return MaidnoidSideStorySortieForms.PortraitFor(pawn);
        }
    }

    public sealed class TechReginaMagnaSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_TechRegina";
        protected override string SecondDefName => "Mech_Magna";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/TechRegina/TechRegina_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Magna/Magna_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_TechReginaMagna_S";
        protected override string DialogueIdPrefix =>
            "side.techregina_magna.";
    }

    public sealed class MarinaFleetSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        protected override string FirstDefName => "Mech_Marina";
        protected override string SecondDefName => "Mech_Seiren";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Marina/Marina_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Seiren/Seiren_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_MarinaFleet_S";
        protected override string DialogueIdPrefix =>
            "side.marina_fleet.";

        protected override bool IsFirst(Pawn pawn)
        {
            return MaidnoidFormSwitchUtility.MatchesFamily(
                pawn,
                "Mech_Marina");
        }
    }

    public sealed class AzurShepherdiEpilogueSideStoryWorker
        : ThreeSceneMaidnoidSideStoryWorker
    {
        private const string AzurLineageDefName =
            "MaidnoidOriginal_Azurtrail";

        protected override string FirstDefName => "Mech_Azurtrail";
        protected override string SecondDefName => "Mech_Shepherdi";
        protected override string FirstPortrait =>
            "Things/Pawn/Mechanoid/Azurtrail/Azurtrail_south";
        protected override string SecondPortrait =>
            "Things/Pawn/Mechanoid/Shepherdi/Shepherdi_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_AzurShepherdiEpilogue_S";
        protected override string DialogueIdPrefix =>
            "side.azur_shepherdi_epilogue.";

        protected override bool IsFirst(Pawn pawn)
        {
            return MaidnoidFormSwitchUtility.MatchesFamily(
                pawn,
                FirstDefName);
        }

        protected override string FirstPortraitForPawn(Pawn pawn, int scene)
        {
            Pawn currentAzur = pawn ?? FindCurrentAzurOriginal();
            return currentAzur?.def?.defName == "Mech_DARaven"
                ? "Things/Pawn/Mechanoid/DARaven/DARaven_south"
                : FirstPortrait;
        }

        private static Pawn FindCurrentAzurOriginal()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress == null)
            {
                return null;
            }

            MaidnoidOriginalLineageDef lineage = DefDatabase<
                MaidnoidOriginalLineageDef>.GetNamedSilentFail(
                    AzurLineageDefName);
            if (lineage == null)
            {
                return null;
            }

            MaidnoidOriginalRecord record = progress.OriginalRecords
                .FirstOrDefault(candidate => candidate?.Lineage == lineage);
            return record?.State == MaidnoidOriginalState.Active
                ? record.Pawn
                : null;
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
                yield return story.integrationFrom != null
                    ? MaidnoidLineageIntegrationUtility.BuildCommand(
                        story,
                        __instance)
                    : MaidnoidLineageUpgradeUtility.BuildCommand(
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
                    if (MaidnoidSideStoryUtility.TryResolveParticipants(
                            story,
                            primary,
                            out List<Pawn> currentParticipants,
                            out string reason))
                    {
                        story.Worker?.Start(
                            story,
                            primary,
                            currentParticipants);
                    }
                    else
                    {
                        Messages.Message(
                            reason,
                            primary,
                            MessageTypeDefOf.RejectInput,
                            false);
                    }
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
