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
        private static readonly HashSet<string> ManagedPackageIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "silversol.consti",
                "silversol.steelvivian",
                "silversol.sortie",
                "silversol.marina",
                "silversol.azur"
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
                "Gestate_Mech_SortieBuster",
                MaidnoidMilestone.SortieBusterUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Sortie",
                "Mech_SortieBuster"),
            new MaidnoidProductionRule(
                "gestate_Mech_LionSpawn",
                MaidnoidMilestone.SortieDandylionProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Lionetta",
                MaidnoidMilestone.SortieDivisionComplete,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Azurtrail",
                MaidnoidMilestone.AzurCorpsUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Azurtrail"),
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
            new MaidnoidProductionRule(
                "Gestate_Mech_Shepherdi",
                MaidnoidMilestone.ShepherdiRecovered,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Shepherdi"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Magellan",
                MaidnoidMilestone.AzurDivisionComplete,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_DARaven",
                MaidnoidMilestone.DaggerRavenUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_DARaven"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Thirtyfox",
                MaidnoidMilestone.AzurDivisionComplete,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Marinecrew",
                MaidnoidMilestone.MarinaProductionUnlocked,
                MaidnoidProductionTier.MassProduced),
            new MaidnoidProductionRule(
                "Gestate_Mech_Marina",
                MaidnoidMilestone.MarinaStormRecruited,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Marina"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Phanti",
                MaidnoidMilestone.MarinaPhantomsailRecruited,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Phantomsail"),
            new MaidnoidProductionRule(
                "Gestate_Mech_Seiren",
                MaidnoidMilestone.MarinaSeirenUnlocked,
                MaidnoidProductionTier.UniqueIdentity,
                "Mech_Seiren")
        };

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

            if (!TryGetRule(recipe, out MaidnoidProductionRule rule))
            {
                rejectionReason =
                    "MaidnoidAdventures_Production_LineLocked"
                    .Translate(ProductLabel(recipe));
                return false;
            }

            if (!campaign.HasMilestone(rule.RequiredMilestone))
            {
                rejectionReason = LockedReason(rule, recipe);
                return false;
            }

            if (rule.Tier != MaidnoidProductionTier.UniqueIdentity)
            {
                return true;
            }

            if (PlayerHasRecoverableIdentity(rule)
                || !IsFirstPendingIdentityBill(rule, currentBill))
            {
                rejectionReason =
                    "MaidnoidAdventures_Production_DuplicateIdentity"
                    .Translate(recipe.ProducedThingDef?.LabelCap
                        ?? recipe.LabelCap);
                return false;
            }

            return true;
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

        private static bool PlayerHasRecoverableIdentity(
            MaidnoidProductionRule rule)
        {
            List<Pawn> pawns = PawnsFinder.All_AliveOrDead;
            if (pawns == null)
            {
                return false;
            }

            var seen = new HashSet<Pawn>();
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn == null
                    || !seen.Add(pawn)
                    || pawn.Faction != Faction.OfPlayer
                    || !rule.IsIdentityThing(pawn.def))
                {
                    continue;
                }

                if (!pawn.Dead)
                {
                    return true;
                }

                Corpse corpse = pawn.Corpse;
                if (corpse != null && !corpse.Destroyed)
                {
                    return true;
                }
            }

            return false;
        }

        // 메뉴에서 새 작업을 만들 때는 기존 예약 하나만 있어도 차단한다.
        // 이미 저장된 작업을 검사할 때는 맵/건물/작업 순서상 첫 작업만 계속
        // 진행시켜, 구버전 저장에 중복 예약이 있어도 서로를 영구 교착시키지 않는다.
        private static bool IsFirstPendingIdentityBill(
            MaidnoidProductionRule rule,
            Bill currentBill)
        {
            Bill firstPending = null;
            List<Map> maps = Find.Maps;
            if (maps != null)
            {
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
                        List<Bill> bills =
                            gestator?.billStack?.Bills;
                        if (bills == null)
                        {
                            continue;
                        }

                        for (int billIndex = 0;
                            billIndex < bills.Count;
                            billIndex++)
                        {
                            Bill bill = bills[billIndex];
                            if (bill is Bill_ProductionMech
                                && rule.IsIdentityThing(
                                    bill.recipe?.ProducedThingDef))
                            {
                                firstPending = bill;
                                break;
                            }
                        }

                        if (firstPending != null)
                        {
                            break;
                        }
                    }

                    if (firstPending != null)
                    {
                        break;
                    }
                }
            }

            return currentBill != null
                ? firstPending == null
                    || ReferenceEquals(firstPending, currentBill)
                : firstPending == null;
        }
    }

    internal static class MaidnoidProductionPolicy
    {
        private static readonly IMaidnoidProductionPolicy ScenarioPolicy =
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
                    nameof(BillStack.AddBill)),
                prefix: nameof(AddBillPrefix));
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
    }
}
