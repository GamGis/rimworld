using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal static class MaidnoidRecallMissionUtility
    {
        private const string ProtectionDefName =
            "MaidnoidAdventures_RecallProtection";
        private const string ParticipantProtectionDefName =
            "MaidnoidAdventures_RecallParticipantProtection";
        private const string FrozenDefName =
            "MaidnoidAdventures_RecallFrozen";
        private const string ResolveDefName =
            "MaidnoidAdventures_RecallResolve";

        private static readonly IntVec3 PocketSize =
            new IntVec3(75, 1, 75);

        public static bool TryBegin(
            Pawn overseer,
            Pawn companion,
            MapGeneratorDef generator,
            MaidnoidMilestone rewardMilestone,
            string victoryLetterKey,
            string defeatedLetterKey,
            out string failReason)
        {
            failReason = null;
            MaidnoidRecallMissionComponent component =
                MaidnoidRecallMissionComponent.Get;
            if (component == null)
            {
                failReason = "MaidnoidAdventures_Recall_NoComponent"
                    .Translate();
                return false;
            }

            if (component.AnyActive)
            {
                failReason = "MaidnoidAdventures_Recall_AlreadyActive"
                    .Translate();
                return false;
            }

            if (overseer?.Spawned != true
                || companion?.Spawned != true
                || overseer.Map != companion.Map)
            {
                failReason = "MaidnoidAdventures_Recall_NotSpawned"
                    .Translate();
                return false;
            }

            Map sourceMap = overseer.Map;
            if (!MaidnoidMapValidity.IsUsableHome(sourceMap)
                || sourceMap.IsPocketMap)
            {
                failReason = "MaidnoidAdventures_Recall_NeedHome".Translate();
                return false;
            }

            if (!IsMedicallyStable(overseer)
                || !IsMedicallyStable(companion))
            {
                failReason = "MaidnoidAdventures_Recall_NeedStable"
                    .Translate();
                return false;
            }

            if (GenHostility.AnyHostileActiveThreatToPlayer(sourceMap))
            {
                failReason = "MaidnoidAdventures_Recall_HomeThreat"
                    .Translate();
                return false;
            }

            if (generator == null)
            {
                failReason = "MaidnoidAdventures_Recall_NoGenerator"
                    .Translate();
                return false;
            }

            Map pocket = null;
            MaidnoidRecallState state = null;
            var mapsBeforeLaunch = new HashSet<Map>(Find.Maps);
            try
            {
                pocket = GenerateRecallPocketMap(
                    generator,
                    sourceMap);
                if (pocket == null)
                {
                    failReason = "MaidnoidAdventures_Recall_NoMap"
                        .Translate();
                    return false;
                }

                var participants = new List<Pawn> { overseer, companion };
                state = new MaidnoidRecallState(
                    pocket,
                    sourceMap,
                    overseer.Position,
                    participants,
                    overseer,
                    rewardMilestone,
                    victoryLetterKey,
                    defeatedLetterKey);
                component.Begin(state);
                BeginProtection(sourceMap);
                ApplyParticipantProtection(overseer);
                ApplyParticipantProtection(companion);

                MaidnoidRecallFormation.PrepareArena(pocket);
                if (!MovePawn(
                        companion,
                        pocket,
                        MaidnoidRecallFormation.SortieCell(pocket))
                    || !MovePawn(
                        overseer,
                        pocket,
                        MaidnoidRecallFormation.OverseerCell(pocket)))
                {
                    failReason = "MaidnoidAdventures_Recall_MoveFailed"
                        .Translate();
                    state.AbortLaunch();
                    return false;
                }

                // Do not leave a one-second window where vanilla AI can pick
                // Sortie instead of the controller before the world component
                // performs its first periodic order.
                state.PrimeEnemyOrders();
                CameraJumper.TryJump(overseer);
                return true;
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[Maidnoid Adventures] Recall launch failed: "
                    + exception);
                failReason = "MaidnoidAdventures_Recall_NoMap".Translate();
                if (state != null)
                {
                    state.AbortLaunch();
                }
                else if (pocket != null
                    && MaidnoidMapValidity.Exists(pocket))
                {
                    PocketMapUtility.DestroyPocketMap(pocket);
                }
                else
                {
                    CleanupFailedPocketMaps(
                        mapsBeforeLaunch,
                        sourceMap);
                }

                return false;
            }
        }

        private static Map GenerateRecallPocketMap(
            MapGeneratorDef generator,
            Map sourceMap)
        {
            var parent = WorldObjectMaker.MakeWorldObject(
                WorldObjectDefOf.PocketMap) as PocketMapParent;
            if (parent == null)
            {
                throw new InvalidOperationException(
                    "PocketMap world object was unavailable.");
            }

            parent.sourceMap = sourceMap;
            parent.mapGenerator = generator;

            Map map = MapGenerator.GenerateMap(
                PocketSize,
                parent,
                generator,
                null,
                null,
                true,
                false);
            Find.World.pocketMaps.Add(parent);
            return map;
        }

        private static void CleanupFailedPocketMaps(
            HashSet<Map> mapsBeforeLaunch,
            Map returnMap)
        {
            List<Map> createdMaps = Find.Maps?
                .Where(map => map != null
                    && !mapsBeforeLaunch.Contains(map))
                .ToList();
            if (createdMaps.NullOrEmpty())
            {
                return;
            }

            for (int index = createdMaps.Count - 1; index >= 0; index--)
            {
                Map map = createdMaps[index];
                PocketMapParent parent = map.Parent as PocketMapParent;
                if (parent != null)
                {
                    Find.World?.pocketMaps?.Remove(parent);
                }

                try
                {
                    Current.Game.DeinitAndRemoveMap(map, false);
                }
                catch (Exception cleanupException)
                {
                    // A map which failed before FinalizeInit can also fail its
                    // ordinary deinitializer. It must not remain in the game
                    // map list, where MapUpdate would repeatedly tick its
                    // incomplete grids and components.
                    Find.Maps?.Remove(map);
                    Log.Error(
                        "[Maidnoid Adventures] Failed recall map cleanup: "
                        + cleanupException);
                }
            }

            if (MaidnoidMapValidity.Exists(returnMap))
            {
                Current.Game.CurrentMap = returnMap;
            }
        }

        public static bool MovePawn(Pawn pawn, Map target, IntVec3 cell)
        {
            if (pawn == null
                || pawn.Destroyed
                || target == null
                || !MaidnoidMapValidity.Exists(target))
            {
                return false;
            }

            try
            {
                pawn.jobs?.StopAll();
                if (pawn.Spawned)
                {
                    pawn.DeSpawn(DestroyMode.Vanish);
                }

                IntVec3 landing = cell.IsValid
                    && cell.InBounds(target)
                    && cell.Standable(target)
                        ? cell
                        : NearestFree(target, target.Center);
                GenSpawn.Spawn(pawn, landing, target);
                pawn.Notify_Teleported(false, true);
                return true;
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[Maidnoid Adventures] Failed to move recall pawn "
                    + pawn + ": " + exception);
                return false;
            }
        }

        public static Map ResolveReturnMap(Map preferred)
        {
            if (MaidnoidMapValidity.Exists(preferred)
                && !preferred.IsPocketMap)
            {
                return preferred;
            }

            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return null;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map != null && !map.IsPocketMap && map.IsPlayerHome)
                {
                    return map;
                }
            }

            return maps.FirstOrDefault(map => map != null && !map.IsPocketMap);
        }

        public static bool IsMedicallyStable(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null
                || pawn.Dead
                || pawn.Downed
                || pawn.InMentalState)
            {
                return false;
            }

            return !pawn.health.hediffSet.hediffs.Any(
                hediff => hediff is Hediff_Injury injury
                    && !injury.IsPermanent());
        }

        public static void RemoveMissionHediffs(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return;
            }

            string[] names =
            {
                ParticipantProtectionDefName,
                FrozenDefName,
                ResolveDefName
            };
            for (int index = 0; index < names.Length; index++)
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(
                    names[index]);
                if (def == null)
                {
                    continue;
                }

                Hediff hediff = pawn.health.hediffSet
                    .GetFirstHediffOfDef(def);
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }

        public static void EndProtection(Map map)
        {
            GameConditionDef def = ProtectionDef;
            if (def == null || map?.gameConditionManager == null)
            {
                return;
            }

            GameCondition condition = map.gameConditionManager
                .GetActiveCondition(def);
            if (condition != null)
            {
                condition.suppressEndMessage = true;
                condition.End();
            }
        }

        public static void EndOrphanProtection()
        {
            GameConditionDef def = ProtectionDef;
            List<Map> maps = Find.Maps;
            if (def == null || maps == null)
            {
                return;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                EndProtection(maps[index]);
            }
        }

        private static GameConditionDef ProtectionDef =>
            DefDatabase<GameConditionDef>.GetNamedSilentFail(
                ProtectionDefName);

        private static void BeginProtection(Map map)
        {
            GameConditionDef def = ProtectionDef;
            if (def == null || map?.gameConditionManager == null)
            {
                return;
            }

            if (map.gameConditionManager.GetActiveCondition(def) != null)
            {
                return;
            }

            GameCondition condition =
                GameConditionMaker.MakeConditionPermanent(def);
            condition.suppressEndMessage = true;
            map.gameConditionManager.RegisterCondition(condition);
        }

        private static void ApplyParticipantProtection(Pawn pawn)
        {
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(
                ParticipantProtectionDefName);
            if (def != null
                && pawn?.health?.hediffSet != null
                && !pawn.health.hediffSet.HasHediff(def))
            {
                pawn.health.AddHediff(def);
            }
        }

        private static IntVec3 NearestFree(Map map, IntVec3 origin)
        {
            if (CellFinder.TryFindRandomCellNear(
                    origin,
                    map,
                    12,
                    cell => cell.Standable(map) && !cell.Fogged(map),
                    out IntVec3 found))
            {
                return found;
            }

            return CellFinder.RandomNotEdgeCell(10, map);
        }
    }
}
