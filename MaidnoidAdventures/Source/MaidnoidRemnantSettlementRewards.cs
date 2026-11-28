using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidRemnantSettlementRewards
    {
        internal const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        internal const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";

        private sealed class DefeatState
        {
            internal Map Map;
            internal string FactionDefName;
            internal int SettlementId;
        }

        internal static void TryInstall(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(SettlementDefeatUtility),
                nameof(SettlementDefeatUtility.CheckDefeated));
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Settlement defeat method was not "
                    + "found; remnant rewards are disabled.");
                return;
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(
                    typeof(MaidnoidRemnantSettlementRewards),
                    nameof(Prefix)),
                postfix: new HarmonyMethod(
                    typeof(MaidnoidRemnantSettlementRewards),
                    nameof(Postfix)));
        }

        private static void Prefix(Settlement factionBase, ref DefeatState __state)
        {
            try
            {
                MaidnoidCampaignWorldComponent progress =
                    MaidnoidCampaignUtility.Progress;
                Map map = factionBase?.Map;
                string factionDefName = factionBase?.Faction?.def?.defName;
                if (progress?.IsScenario != true
                    || !progress.HasMilestone(
                        MaidnoidMilestone.CampaignCompleted)
                    || !progress.HasMilestone(
                        MaidnoidMilestone.ShepherdiOriginalRestored)
                    || !IsCampaignEnemy(factionDefName)
                    || map == null
                    || !map.mapPawns.AllPawnsSpawned.Any(
                        pawn => pawn.Faction == Faction.OfPlayer)
                    || !SettlementDefeatUtility.IsDefeated(
                        map,
                        factionBase.Faction)
                    || progress.HasClaimedRemnantSettlement(
                        factionDefName,
                        factionBase.ID))
                {
                    return;
                }

                __state = new DefeatState
                {
                    Map = map,
                    FactionDefName = factionDefName,
                    SettlementId = factionBase.ID
                };
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Could not prepare a remnant "
                    + "settlement reward: "
                    + exception.GetBaseException().Message);
            }
        }

        private static void Postfix(DefeatState __state)
        {
            if (__state?.Map?.Parent is not DestroyedSettlement)
            {
                return;
            }

            try
            {
                MaidnoidCampaignWorldComponent progress =
                    MaidnoidCampaignUtility.Progress;
                if (progress == null
                    || progress.HasClaimedRemnantSettlement(
                        __state.FactionDefName,
                        __state.SettlementId))
                {
                    return;
                }

                ThingDef cacheDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    __state.FactionDefName == UnicaFactionDefName
                        ? "MaidnoidAdventures_UnicaRemnantCache"
                        : "MaidnoidAdventures_ShenlongRemnantCache");
                IntVec3 position = FindDropPosition(__state.Map);
                Thing cache = cacheDef == null
                    ? null
                    : ThingMaker.MakeThing(cacheDef);
                if (cache == null
                    || !position.IsValid
                    || !GenPlace.TryPlaceThing(
                        cache,
                        position,
                        __state.Map,
                        ThingPlaceMode.Near))
                {
                    if (cache != null && !cache.Destroyed)
                    {
                        cache.Destroy(DestroyMode.Vanish);
                    }

                    Log.Warning(
                        "[MaidnoidAdventures] A remnant cache could not be "
                        + "placed, so this settlement remains unclaimed.");
                    return;
                }

                bool firstForFaction =
                    !progress.HasAnyClaimedRemnantSettlement(
                        __state.FactionDefName);
                if (firstForFaction)
                {
                    SpawnTrophy(__state.FactionDefName, cache);
                }

                progress.RecordClaimedRemnantSettlement(
                    __state.FactionDefName,
                    __state.SettlementId);
                Find.LetterStack?.ReceiveLetter(
                    "MaidnoidAdventures_RemnantCacheLetterLabel".Translate(),
                    "MaidnoidAdventures_RemnantCacheLetterText".Translate(
                        cache.LabelCap),
                    LetterDefOf.PositiveEvent,
                    cache);
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Could not issue a remnant "
                    + "settlement reward: "
                    + exception.GetBaseException().Message);
            }
        }

        private static IntVec3 FindDropPosition(Map map)
        {
            Pawn pawn = map.mapPawns.AllPawnsSpawned.FirstOrDefault(
                candidate => candidate.Faction == Faction.OfPlayer
                    && !candidate.Dead);
            return pawn?.Position ?? map.Center;
        }

        private static void SpawnTrophy(string factionDefName, Thing cache)
        {
            ThingDef trophyDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                factionDefName == UnicaFactionDefName
                    ? "MaidnoidAdventures_UnicaRemnantTrophy"
                    : "MaidnoidAdventures_ShenlongRemnantTrophy");
            if (trophyDef == null || cache?.Map == null)
            {
                return;
            }

            Thing trophy = ThingMaker.MakeThing(trophyDef);
            if (!GenPlace.TryPlaceThing(
                    trophy,
                    cache.Position,
                    cache.Map,
                    ThingPlaceMode.Near))
            {
                trophy.Destroy(DestroyMode.Vanish);
            }
        }

        internal static bool IsCampaignEnemy(string factionDefName)
        {
            return factionDefName == UnicaFactionDefName
                || factionDefName == ShenlongFactionDefName;
        }
    }

    public sealed class Thing_RemnantSettlementCache : ThingWithComps
    {
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_OpenRemnantCacheLabel".Translate(),
                defaultDesc =
                    "MaidnoidAdventures_OpenRemnantCacheDesc".Translate(),
                icon = def.uiIcon,
                action = OpenChoiceMenu
            };
            if (Map?.IsPlayerHome != true)
            {
                command.Disable(
                    "MaidnoidAdventures_OpenRemnantCacheHomeOnly".Translate());
            }

            yield return command;
        }

        private void OpenChoiceMenu()
        {
            if (Destroyed || !Spawned || Map?.IsPlayerHome != true)
            {
                return;
            }

            bool unica = def.defName ==
                "MaidnoidAdventures_UnicaRemnantCache";
            var choices = unica
                ? new[]
                {
                    new RewardChoice(
                        "MaidnoidAdventures_UnicaCacheChoiceComponents",
                        new ThingDefCountClass(ThingDefOf.ComponentSpacer, 8)),
                    new RewardChoice(
                        "MaidnoidAdventures_UnicaCacheChoicePersona",
                        new ThingDefCountClass(ThingDefOf.AIPersonaCore, 1)),
                    new RewardChoice(
                        "MaidnoidAdventures_UnicaCacheChoiceSubcores",
                        new ThingDefCountClass(
                            DefDatabase<ThingDef>.GetNamed("SubcoreHigh"),
                            2))
                }
                : new[]
                {
                    new RewardChoice(
                        "MaidnoidAdventures_ShenlongCacheChoicePlasteel",
                        new ThingDefCountClass(ThingDefOf.Plasteel, 200)),
                    new RewardChoice(
                        "MaidnoidAdventures_ShenlongCacheChoiceUranium",
                        new ThingDefCountClass(ThingDefOf.Uranium, 300)),
                    new RewardChoice(
                        "MaidnoidAdventures_ShenlongCacheChoiceAntigrain",
                        new ThingDefCountClass(
                            ThingDefOf.Shell_AntigrainWarhead, 2))
                };

            Find.WindowStack.Add(
                new FloatMenu(
                    choices.Select(
                        choice => new FloatMenuOption(
                            choice.LabelKey.Translate(),
                            () => Claim(choice))).ToList()));
        }

        private void Claim(RewardChoice choice)
        {
            if (Destroyed || !Spawned || Map?.IsPlayerHome != true)
            {
                return;
            }

            Map map = Map;
            IntVec3 position = Position;
            Thing reward = ThingMaker.MakeThing(choice.Reward.thingDef);
            reward.stackCount = choice.Reward.count;
            if (!GenPlace.TryPlaceThing(
                    reward,
                    position,
                    map,
                    ThingPlaceMode.Near))
            {
                reward.Destroy(DestroyMode.Vanish);
                Messages.Message(
                    "MaidnoidAdventures_RemnantCacheNoRoom".Translate(),
                    this,
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            Destroy(DestroyMode.Vanish);
            Messages.Message(
                "MaidnoidAdventures_RemnantCacheOpened".Translate(
                    reward.LabelCap),
                reward,
                MessageTypeDefOf.PositiveEvent,
                historical: false);
        }

        private sealed class RewardChoice
        {
            internal readonly string LabelKey;
            internal readonly ThingDefCountClass Reward;

            internal RewardChoice(
                string labelKey,
                ThingDefCountClass reward)
            {
                LabelKey = labelKey;
                Reward = reward;
            }
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private List<string> claimedRemnantSettlements = new List<string>();

        internal bool HasClaimedRemnantSettlement(
            string factionDefName,
            int settlementId)
        {
            return claimedRemnantSettlements.Contains(
                RemnantSettlementKey(factionDefName, settlementId));
        }

        internal bool HasAnyClaimedRemnantSettlement(string factionDefName)
        {
            string prefix = factionDefName + ":";
            return claimedRemnantSettlements.Any(
                entry => entry != null
                    && entry.StartsWith(prefix, StringComparison.Ordinal));
        }

        internal void RecordClaimedRemnantSettlement(
            string factionDefName,
            int settlementId)
        {
            string key = RemnantSettlementKey(factionDefName, settlementId);
            if (!claimedRemnantSettlements.Contains(key))
            {
                claimedRemnantSettlements.Add(key);
            }
        }

        private void ExposeRemnantSettlementRewards()
        {
            Scribe_Collections.Look(
                ref claimedRemnantSettlements,
                "maidnoidClaimedRemnantSettlements",
                LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                claimedRemnantSettlements ??= new List<string>();
                claimedRemnantSettlements = claimedRemnantSettlements
                    .Where(entry => !entry.NullOrEmpty())
                    .Distinct()
                    .ToList();
            }
        }

        private static string RemnantSettlementKey(
            string factionDefName,
            int settlementId)
        {
            return factionDefName + ":" + settlementId;
        }
    }
}
