using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal enum MaidnoidProductionTier
    {
        MassProduced,
        UniqueIdentity
    }

    internal sealed class MaidnoidProductionRule
    {
        public readonly string RecipeDefName;
        public readonly MaidnoidMilestone RequiredMilestone;
        public readonly MaidnoidProductionTier Tier;
        public readonly string[] IdentityThingDefNames;

        // Either milestone opens the line (e.g. Marina: recruited through the
        // offer, or the no-grav-engine gestation route).
        public MaidnoidMilestone AlternativeMilestone = MaidnoidMilestone.None;

        public bool IsOpen(MaidnoidCampaignWorldComponent campaign)
        {
            return campaign != null
                && (campaign.HasMilestone(RequiredMilestone)
                    || (AlternativeMilestone != MaidnoidMilestone.None
                        && campaign.HasMilestone(AlternativeMilestone)));
        }

        public MaidnoidProductionRule(
            string recipeDefName,
            MaidnoidMilestone requiredMilestone,
            MaidnoidProductionTier tier,
            params string[] identityThingDefNames)
        {
            RecipeDefName = recipeDefName;
            RequiredMilestone = requiredMilestone;
            Tier = tier;
            IdentityThingDefNames =
                identityThingDefNames ?? Array.Empty<string>();
        }

        public bool IsIdentityThing(ThingDef thingDef)
        {
            if (thingDef == null)
            {
                return false;
            }

            for (int index = 0;
                index < IdentityThingDefNames.Length;
                index++)
            {
                if (thingDef.defName == IdentityThingDefNames[index])
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal interface IMaidnoidProductionPolicy
    {
        bool Allows(
            RecipeDef recipe,
            Bill currentBill,
            out TaggedString rejectionReason);
    }

    // Def 이름이나 프로토콜 목록에서 등급을 추론하지 않는다. 원작 설정을
    // 확인한 명시적 목록만 이 정책에 들어오며, 후속 장도 같은 경계에 규칙만
    // 추가한다.
    internal sealed class MaidnoidScenarioProductionPolicy
        : IMaidnoidProductionPolicy
    {
        private const int UniqueStateCacheIntervalTicks = 60;

        private static readonly HashSet<string> ManagedPackageIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "silversol.consti",
                "silversol.steelvivian",
                "silversol.sortie",
                "silversol.marina",
                "silversol.azur"
            };

        // 결전형은 원작의 별도 배양 레시피가 있더라도 MA 시나리오에서는
        // 원본 고유 인격 기체를 개조해서만 얻는다. 일반 모드에서는 원작
        // 레시피를 그대로 보존한다.
        private static readonly HashSet<string> TransformationOnlyRecipeDefNames =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Gestate_Mech_SortieBuster",
                "Gestate_Mech_DARaven",
                "Gestate_Mech_Misti",
                "Gestate_Mech_Porterline"
            };

        private static readonly MaidnoidProductionRule[] Rules =
        {
            new MaidnoidProductionRule(
                "Consti",
                MaidnoidMilestone.CoreProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Sweepy",
                MaidnoidMilestone.CoreProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Mayumi",
                MaidnoidMilestone.CoreProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Vaniya",
                MaidnoidMilestone.CoreProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Tiki",
                MaidnoidMilestone.CoreProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            // 초중반 전선이 시스티·스트릭스 둘에만 의존하지 않도록
            // 원작의 연구·재료·대역폭 비용은 그대로 둔 채 순차 개방한다.
            new MaidnoidProductionRule(
                "Gestate_Mech_ALisa",
                MaidnoidMilestone.VivianDossierTrialCompleted,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Lenoire",
                MaidnoidMilestone.VivianDossierTrialCompleted,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Artemis",
                MaidnoidMilestone.SortieProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Iskorka",
                MaidnoidMilestone.AzurProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Primera",
                MaidnoidMilestone.AzurProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "gestate_Mech_Linlin",
                MaidnoidMilestone.MagnaChapterTwoCompleted,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "gestate_Mech_Fulmina",
                MaidnoidMilestone.MagnaChapterTwoCompleted,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Parvati",
                MaidnoidMilestone.LieutenantChapterCompleted,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_TriSera",
                MaidnoidMilestone.LieutenantChapterCompleted,
                MaidnoidProductionTier.MassProduced),
            // 시스티·하베스터·스트릭스는 외전 개조 뒤 Def 기반 공통 규칙이
            // 일반 배양도 허용한다. 최종형 미스티·포터라인은 위의
            // TransformationOnlyRecipeDefNames가 계속 1기 한정 개조로 묶는다.
            new MaidnoidProductionRule(
                "Gestate_Mech_Vivian",
                MaidnoidMilestone.VivianProductionUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Steelvivian"),
            new MaidnoidProductionRule(
                "Vivianspawn",
                MaidnoidMilestone.VivianProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Aurora",
                MaidnoidMilestone.AuroraProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Grace",
                MaidnoidMilestone.GraceRidgeUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Grace"),
            new MaidnoidProductionRule(
                "Gestate_Mech_CChariot",
                MaidnoidMilestone.CinderChariotUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_CChariot"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Sortie",
                MaidnoidMilestone.SortieCorpsUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Sortie",
                "Mech_SortieBuster"),
            new MaidnoidProductionRule(
                "gestate_Mech_LionSpawn",
                MaidnoidMilestone.SortieDandylionProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Lionetta",
                MaidnoidMilestone.SortieLionettaProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Azurtrail",
                MaidnoidMilestone.AzurCorpsUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Azurtrail",
                "Mech_DARaven"),
            new MaidnoidProductionRule(
                "Honeywing",
                MaidnoidMilestone.AzurProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Shurike",
                MaidnoidMilestone.AzurShurikeProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Raidraven",
                MaidnoidMilestone.AzurDivisionComplete,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Phoenixia",
                MaidnoidMilestone.AzurDivisionComplete,
                MaidnoidProductionTier.MassProduced),
            // 원본 셰퍼디는 6장에서 회수한 코어로만 돌아온다(MA 전용 배양식). 원작의
            // 일반 배양식은 6장을 끝낸 뒤에만 연다. 연구 탭 해금 목록도 같은 시점까지 ???로 가린다.
            new MaidnoidProductionRule(
                "Gestate_Mech_Shepherdi",
                MaidnoidMilestone.CampaignCompleted,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Shepherdi"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Magellan",
                MaidnoidMilestone.MagellanProductionUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Magellan"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Thirtyfox",
                MaidnoidMilestone.SortieThirtyfoxProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_TechRegina",
                MaidnoidMilestone.TechReginaUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_TechRegina"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Marinecrew",
                MaidnoidMilestone.MarinaProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Marina",
                MaidnoidMilestone.MarinaStormRecruited,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Marina")
            {
                AlternativeMilestone =
                    MaidnoidMilestone.MarinaGestationRouteOpened
            },
            new MaidnoidProductionRule(
                "Gestate_Mech_Phanti",
                MaidnoidMilestone.MarinaPhantomsailRecruited,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Phantomsail")
            {
                AlternativeMilestone =
                    MaidnoidMilestone.MarinaGestationRouteOpened
            },
            new MaidnoidProductionRule(
                "Gestate_Mech_Seiren",
                MaidnoidMilestone.MarinaSeirenUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Seiren")
        };

        private sealed class UniqueIdentityState
        {
            public bool HasRecoverableIdentity;
            private readonly WeakReference firstPendingBill =
                new WeakReference(null);

            public Bill GetFirstPendingBill()
            {
                return firstPendingBill.Target as Bill;
            }

            public void SetFirstPendingBill(Bill bill)
            {
                firstPendingBill.Target = bill;
            }
        }

        private readonly Dictionary<MaidnoidProductionRule, UniqueIdentityState>
            uniqueIdentityStates =
                new Dictionary<MaidnoidProductionRule, UniqueIdentityState>();

        private int uniqueStateCacheTick = int.MinValue;

        public bool Allows(
            RecipeDef recipe,
            Bill currentBill,
            out TaggedString rejectionReason)
        {
            rejectionReason = TaggedString.Empty;

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true
                || !IsManagedRecipe(recipe))
            {
                return true;
            }

            if (IsTransformationOnlyRecipe(recipe))
            {
                rejectionReason =
                    "MaidnoidAdventures_Production_TransformationOnly"
                    .Translate(ProductLabel(recipe));
                return false;
            }

            if (!TryGetRule(recipe, out MaidnoidProductionRule rule))
            {
                // 계보 외전으로 한 번 개조할 자격을 얻었다면, 그 뒤에는
                // 이미 거친 차체를 잃지 않고 함께 운용할 수 있어야 한다.
                // 외전 Def가 이미 개조 후 배양식을 소유하므로 별도
                // 마일스톤/기체명 목록을 중복해서 만들지 않는다.
                if (IsCompletedLineageUpgradeRecipe(campaign, recipe))
                {
                    return true;
                }

                rejectionReason =
                    "MaidnoidAdventures_Production_LineLocked"
                    .Translate(ProductLabel(recipe));
                return false;
            }

            if (!rule.IsOpen(campaign))
            {
                rejectionReason = LockedReason(rule, recipe);
                return false;
            }

            if (rule.Tier != MaidnoidProductionTier.UniqueIdentity)
            {
                return true;
            }

            // Once an autonomous bill has left Gathering, the gestator owns
            // that production run. In Formed state its newly created pawn is
            // already visible to PawnsFinder, so the ordinary duplicate scan
            // must not block the final 300-tick extraction work.
            if (IsCommittedAutonomousBill(currentBill))
            {
                return true;
            }

            UniqueIdentityState uniqueState = GetUniqueIdentityState(rule);
            Bill firstPendingBill = uniqueState.GetFirstPendingBill();
            if (uniqueState.HasRecoverableIdentity
                || (currentBill != null
                    ? firstPendingBill != null
                        && !ReferenceEquals(firstPendingBill, currentBill)
                    : firstPendingBill != null))
            {
                rejectionReason =
                    "MaidnoidAdventures_Production_DuplicateIdentity"
                    .Translate(recipe.ProducedThingDef?.LabelCap
                        ?? recipe.LabelCap);
                return false;
            }

            return true;
        }

        private static bool IsCommittedAutonomousBill(Bill currentBill)
        {
            if (!(currentBill is Bill_Autonomous autonomousBill)
                || autonomousBill.State == FormingState.Gathering)
            {
                return false;
            }

            return currentBill.billStack?.billGiver
                    is Building_WorkTableAutonomous workTable
                && ReferenceEquals(workTable.ActiveBill, currentBill);
        }

        internal void InvalidateUniqueStateCache()
        {
            uniqueStateCacheTick = int.MinValue;
        }

        internal bool IsUniqueIdentityThing(ThingDef thingDef)
        {
            if (thingDef == null)
            {
                return false;
            }

            for (int index = 0; index < Rules.Length; index++)
            {
                MaidnoidProductionRule rule = Rules[index];
                if (rule.Tier == MaidnoidProductionTier.UniqueIdentity
                    && rule.IsIdentityThing(thingDef))
                {
                    return true;
                }
            }

            return false;
        }

        internal bool TryGetRequiredMilestone(
            ThingDef thingDef,
            out MaidnoidMilestone milestone)
        {
            milestone = MaidnoidMilestone.None;
            if (thingDef == null)
            {
                return false;
            }

            for (int index = 0; index < Rules.Length; index++)
            {
                MaidnoidProductionRule rule = Rules[index];
                if (rule.IsIdentityThing(thingDef))
                {
                    milestone = rule.RequiredMilestone;
                    return true;
                }

                RecipeDef recipe = DefDatabase<RecipeDef>
                    .GetNamedSilentFail(rule.RecipeDefName);
                if (recipe?.ProducedThingDef == thingDef)
                {
                    milestone = rule.RequiredMilestone;
                    return true;
                }
            }

            return false;
        }

        internal bool ManagesRecipe(RecipeDef recipe)
        {
            return IsManagedRecipe(recipe);
        }

        internal bool IsTransformationOnlyRecipe(RecipeDef recipe)
        {
            return recipe != null
                && TransformationOnlyRecipeDefNames.Contains(recipe.defName);
        }

        internal bool IsLineageProductionUnlocked(RecipeDef recipe)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            return campaign?.IsScenario == true
                && IsCompletedLineageUpgradeRecipe(campaign, recipe);
        }

        private static bool IsManagedRecipe(RecipeDef recipe)
        {
            string packageId = recipe?.modContentPack?.PackageId;
            return !packageId.NullOrEmpty()
                && ManagedPackageIds.Contains(packageId);
        }

        private static bool TryGetRule(
            RecipeDef recipe,
            out MaidnoidProductionRule rule)
        {
            if (recipe != null)
            {
                for (int index = 0; index < Rules.Length; index++)
                {
                    if (Rules[index].RecipeDefName == recipe.defName)
                    {
                        rule = Rules[index];
                        return true;
                    }
                }
            }

            rule = null;
            return false;
        }

        private static bool IsCompletedLineageUpgradeRecipe(
            MaidnoidCampaignWorldComponent campaign,
            RecipeDef recipe)
        {
            if (campaign == null || recipe == null)
            {
                return false;
            }

            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (story?.upgradeToRecipe == recipe
                    && campaign.HasCompletedSideStory(story)
                    && campaign.HasPerformedLineageUpgrade(story))
                {
                    return true;
                }
            }

            return false;
        }

        private static TaggedString LockedReason(
            MaidnoidProductionRule rule,
            RecipeDef recipe)
        {
            TaggedString productLabel = ProductLabel(recipe);
            switch (rule.RequiredMilestone)
            {
                case MaidnoidMilestone.CoreProductionUnlocked:
                case MaidnoidMilestone.VivianProductionUnlocked:
                case MaidnoidMilestone.SortieDandylionProductionUnlocked:
                case MaidnoidMilestone.SortieProductionUnlocked:
                case MaidnoidMilestone.MarinaProductionUnlocked:
                case MaidnoidMilestone.AzurProductionUnlocked:
                case MaidnoidMilestone.AuroraProductionUnlocked:
                    return "MaidnoidAdventures_Production_LineLocked"
                        .Translate(productLabel);
                default:
                    return "MaidnoidAdventures_Production_MissionLocked"
                        .Translate(productLabel);
            }
        }

        private static TaggedString ProductLabel(RecipeDef recipe)
        {
            return recipe?.ProducedThingDef?.LabelCap
                ?? recipe?.LabelCap
                ?? "Unknown".Translate();
        }

        private UniqueIdentityState GetUniqueIdentityState(
            MaidnoidProductionRule rule)
        {
            RefreshUniqueIdentityStatesIfNeeded();
            if (!uniqueIdentityStates.TryGetValue(
                    rule,
                    out UniqueIdentityState state))
            {
                state = new UniqueIdentityState();
                uniqueIdentityStates.Add(rule, state);
            }

            return state;
        }

        private void RefreshUniqueIdentityStatesIfNeeded()
        {
            int currentTick = Find.TickManager?.TicksGame ?? -1;
            if (uniqueStateCacheTick != int.MinValue
                && currentTick >= uniqueStateCacheTick
                && currentTick - uniqueStateCacheTick
                    < UniqueStateCacheIntervalTicks)
            {
                return;
            }

            uniqueStateCacheTick = currentTick;
            ResetUniqueIdentityStates();
            ScanRecoverableIdentities();
            ScanPendingIdentityBills();
        }

        private void ResetUniqueIdentityStates()
        {
            for (int index = 0; index < Rules.Length; index++)
            {
                MaidnoidProductionRule rule = Rules[index];
                if (rule.Tier != MaidnoidProductionTier.UniqueIdentity)
                {
                    continue;
                }

                if (!uniqueIdentityStates.TryGetValue(
                        rule,
                        out UniqueIdentityState state))
                {
                    state = new UniqueIdentityState();
                    uniqueIdentityStates.Add(rule, state);
                }

                state.HasRecoverableIdentity = false;
                state.SetFirstPendingBill(null);
            }
        }

        private void ScanRecoverableIdentities()
        {
            List<Pawn> pawns = PawnsFinder.All_AliveOrDead;
            if (pawns == null)
            {
                return;
            }

            for (int pawnIndex = 0;
                pawnIndex < pawns.Count;
                pawnIndex++)
            {
                Pawn pawn = pawns[pawnIndex];
                if (pawn == null || pawn.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                bool recoverable = !pawn.Dead
                    || (pawn.Corpse != null
                        && !pawn.Corpse.Destroyed);
                if (!recoverable)
                {
                    continue;
                }

                for (int ruleIndex = 0;
                    ruleIndex < Rules.Length;
                    ruleIndex++)
                {
                    MaidnoidProductionRule rule = Rules[ruleIndex];
                    if (rule.Tier == MaidnoidProductionTier.UniqueIdentity
                        && rule.IsIdentityThing(pawn.def))
                    {
                        uniqueIdentityStates[rule]
                            .HasRecoverableIdentity = true;
                    }
                }
            }
        }

        private void ScanPendingIdentityBills()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return;
            }

            for (int mapIndex = 0;
                mapIndex < maps.Count;
                mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.listerBuildings == null)
                {
                    continue;
                }

                foreach (Building_MechGestator gestator
                    in map.listerBuildings
                        .AllBuildingsColonistOfClass<
                            Building_MechGestator>())
                {
                    List<Bill> bills = gestator?.billStack?.Bills;
                    if (bills == null)
                    {
                        continue;
                    }

                    for (int billIndex = 0;
                        billIndex < bills.Count;
                        billIndex++)
                    {
                        Bill bill = bills[billIndex];
                        if (!(bill is Bill_ProductionMech))
                        {
                            continue;
                        }

                        ThingDef producedThing =
                            bill.recipe?.ProducedThingDef;
                        for (int ruleIndex = 0;
                            ruleIndex < Rules.Length;
                            ruleIndex++)
                        {
                            MaidnoidProductionRule rule =
                                Rules[ruleIndex];
                            if (rule.Tier
                                != MaidnoidProductionTier.UniqueIdentity)
                            {
                                continue;
                            }

                            UniqueIdentityState state =
                                uniqueIdentityStates[rule];
                            if (state.GetFirstPendingBill() == null
                                && rule.IsIdentityThing(producedThing))
                            {
                                state.SetFirstPendingBill(bill);
                            }
                        }
                    }
                }
            }
        }
    }

    internal static class MaidnoidProductionPolicy
    {
        private static readonly MaidnoidScenarioProductionPolicy ScenarioPolicy =
            new MaidnoidScenarioProductionPolicy();

        public static bool Allows(
            RecipeDef recipe,
            Bill currentBill,
            out TaggedString rejectionReason)
        {
            return ScenarioPolicy.Allows(
                recipe,
                currentBill,
                out rejectionReason);
        }

        public static void InvalidateUniqueStateCache()
        {
            ScenarioPolicy.InvalidateUniqueStateCache();
        }

        public static bool IsUniqueIdentityThing(ThingDef thingDef)
        {
            return ScenarioPolicy.IsUniqueIdentityThing(thingDef);
        }

        public static bool TryGetRequiredMilestone(
            ThingDef thingDef,
            out MaidnoidMilestone milestone)
        {
            return ScenarioPolicy.TryGetRequiredMilestone(
                thingDef,
                out milestone);
        }

        public static bool ManagesRecipe(RecipeDef recipe)
        {
            return ScenarioPolicy.ManagesRecipe(recipe);
        }

        public static bool IsTransformationOnlyRecipe(RecipeDef recipe)
        {
            return ScenarioPolicy.IsTransformationOnlyRecipe(recipe);
        }

        public static bool IsLineageProductionUnlocked(RecipeDef recipe)
        {
            return ScenarioPolicy.IsLineageProductionUnlocked(recipe);
        }
    }

    internal static class MaidnoidProductionGate
    {
        public static void TryInstall(Harmony harmony)
        {
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(RecipeDef),
                    nameof(RecipeDef.AvailableOnNow)),
                postfix: nameof(AvailableOnNowPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(Bill_Mech),
                    nameof(Bill_Mech.ShouldDoNow)),
                postfix: nameof(ShouldDoNowPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(Bill_Mech),
                    nameof(Bill_Mech.PawnAllowedToStartAnew)),
                postfix: nameof(PawnAllowedToStartAnewPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(Bill_Mech),
                    nameof(Bill_Mech.BillTick)),
                prefix: nameof(BillTickPrefix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(BillStack),
                    nameof(BillStack.AddBill),
                    new[] { typeof(Bill) }),
                prefix: nameof(AddBillPrefix),
                postfix: nameof(BillStackChangedPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(BillStack),
                    nameof(BillStack.Delete),
                    new[] { typeof(Bill) }),
                postfix: nameof(BillStackChangedPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(BillStack),
                    nameof(BillStack.Clear),
                    Type.EmptyTypes),
                postfix: nameof(BillStackChangedPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(Pawn),
                    nameof(Pawn.SpawnSetup),
                    new[] { typeof(Map), typeof(bool) }),
                postfix: nameof(PawnIdentityStateChangedPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(Pawn),
                    nameof(Pawn.SetFaction),
                    new[] { typeof(Faction), typeof(Pawn) }),
                postfix: nameof(PawnIdentityStateChangedPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(Pawn),
                    nameof(Pawn.Destroy),
                    new[] { typeof(DestroyMode) }),
                postfix: nameof(PawnIdentityStateChangedPostfix));
            TryPatch(
                harmony,
                AccessTools.Method(
                    typeof(Corpse),
                    nameof(Corpse.Destroy),
                    new[] { typeof(DestroyMode) }),
                postfix: nameof(CorpseIdentityStateChangedPostfix));
        }

        private static void TryPatch(
            Harmony harmony,
            System.Reflection.MethodInfo target,
            string prefix = null,
            string postfix = null)
        {
            if (target == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] Production gate target was "
                    + "not found; the remaining safety gates will stay active.");
                return;
            }

            harmony.Patch(
                target,
                prefix: prefix == null
                    ? null
                    : new HarmonyMethod(
                        typeof(MaidnoidProductionGate),
                        prefix),
                postfix: postfix == null
                    ? null
                    : new HarmonyMethod(
                        typeof(MaidnoidProductionGate),
                        postfix));
        }

        private static void AvailableOnNowPostfix(
            RecipeDef __instance,
            Thing thing,
            ref bool __result)
        {
            if (!__result || !(thing is Building_MechGestator))
            {
                return;
            }

            if (__instance.defName
                == MaidnoidChapterSixUtility.OriginalGestationRecipeDefName)
            {
                __result = MaidnoidChapterSixUtility.OriginalGestationOpen();
                return;
            }

            __result = MaidnoidProductionPolicy.Allows(
                __instance,
                null,
                out _);
        }

        private static void ShouldDoNowPostfix(
            Bill_Mech __instance,
            ref bool __result)
        {
            if (!__result
                || !(__instance is Bill_ProductionMech)
                || MaidnoidProductionPolicy.Allows(
                    __instance.recipe,
                    __instance,
                    out TaggedString rejectionReason))
            {
                return;
            }

            JobFailReason.Is(rejectionReason);
            __result = false;
        }

        private static void PawnAllowedToStartAnewPostfix(
            Bill_Mech __instance,
            ref bool __result)
        {
            if (!__result
                || !(__instance is Bill_ProductionMech)
                || MaidnoidProductionPolicy.Allows(
                    __instance.recipe,
                    __instance,
                    out TaggedString rejectionReason))
            {
                return;
            }

            JobFailReason.Is(rejectionReason);
            __result = false;
        }

        private static bool BillTickPrefix(Bill_Mech __instance)
        {
            return !(__instance is Bill_ProductionMech)
                || MaidnoidProductionPolicy.Allows(
                    __instance.recipe,
                    __instance,
                    out _);
        }

        private static bool AddBillPrefix(BillStack __instance, Bill bill)
        {
            if (!(bill is Bill_ProductionMech)
                || !(__instance?.billGiver is Building_MechGestator)
                || MaidnoidProductionPolicy.Allows(
                    bill.recipe,
                    null,
                    out TaggedString rejectionReason))
            {
                return true;
            }

            if (Current.ProgramState == ProgramState.Playing)
            {
                Messages.Message(
                    rejectionReason,
                    MessageTypeDefOf.RejectInput,
                    false);
            }

            return false;
        }

        private static void BillStackChangedPostfix()
        {
            MaidnoidProductionPolicy.InvalidateUniqueStateCache();
        }

        private static void PawnIdentityStateChangedPostfix(Pawn __instance)
        {
            MaidnoidCodexUtility.Discover(__instance?.def?.defName);
            if (MaidnoidProductionPolicy.IsUniqueIdentityThing(
                    __instance?.def))
            {
                MaidnoidProductionPolicy.InvalidateUniqueStateCache();
            }
        }

        private static void CorpseIdentityStateChangedPostfix(
            Corpse __instance)
        {
            if (MaidnoidProductionPolicy.IsUniqueIdentityThing(
                    __instance?.InnerPawn?.def))
            {
                MaidnoidProductionPolicy.InvalidateUniqueStateCache();
            }
        }
    }
}
