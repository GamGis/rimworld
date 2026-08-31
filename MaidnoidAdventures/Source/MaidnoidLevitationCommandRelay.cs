using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Unity.Collections;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 메카나이터의 부양 지휘 중계기를 현재 직접 감독 중인 메카에게만 전달한다.
    /// 수신 헤디프 하나만 이 상태의 정본이며, 감독자 변경과 세력 변경 뒤에도
    /// 오래 남지 않도록 하나의 GameComponent가 제한된 주기로 조정한다.
    /// </summary>
    internal static class MaidnoidLevitationCommandRelay
    {
        private const int RecheckInterval = 250;
        private const string ImplantDefName =
            "MaidnoidAdventures_LevitationCommandRelayImplant";
        private const string LinkDefName =
            "MaidnoidAdventures_LevitationCommandLink";

        internal static HediffDef ImplantDef =>
            DefDatabase<HediffDef>.GetNamedSilentFail(ImplantDefName);

        internal static HediffDef LinkDef =>
            DefDatabase<HediffDef>.GetNamedSilentFail(LinkDefName);

        internal static void Reconcile(bool force = false)
        {
            TickManager ticks = Find.TickManager;
            if (ticks == null
                || (!force && ticks.TicksGame % RecheckInterval != 0))
            {
                return;
            }

            HediffDef implantDef = ImplantDef;
            HediffDef linkDef = LinkDef;
            if (implantDef == null || linkDef == null)
            {
                return;
            }

            List<Pawn> pawns =
                PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
            Faction player = Faction.OfPlayer;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn mech = pawns[index];
                if (mech?.RaceProps?.IsMechanoid != true
                    || mech.Dead
                    || mech.Destroyed
                    || mech.Discarded
                    || mech.health?.hediffSet == null)
                {
                    continue;
                }

                Pawn overseer = mech.GetOverseer();
                bool shouldHave = mech.Faction == player
                    && overseer?.Faction == player
                    && overseer.health?.hediffSet?.HasHediff(implantDef) == true;
                EnsureLink(mech, linkDef, shouldHave);
            }
        }

        private static void EnsureLink(
            Pawn mech,
            HediffDef linkDef,
            bool shouldHave)
        {
            Hediff current =
                mech.health.hediffSet.GetFirstHediffOfDef(linkDef);
            if (shouldHave)
            {
                if (current == null)
                {
                    mech.health.AddHediff(
                        HediffMaker.MakeHediff(linkDef, mech));
                }
                return;
            }

            if (current != null)
            {
                mech.health.RemoveHediff(current);
            }
        }

        internal static bool HasActiveLink(Pawn pawn)
        {
            HediffDef linkDef = LinkDef;
            return linkDef != null
                && pawn?.health?.hediffSet?.HasHediff(linkDef) == true;
        }
    }

    public sealed class GameComponent_MaidnoidLevitationCommandRelay
        : GameComponent
    {
        public GameComponent_MaidnoidLevitationCommandRelay(Game game)
        {
        }

        public override void StartedNewGame()
        {
            MaidnoidLevitationCommandRelay.Reconcile(force: true);
        }

        public override void LoadedGame()
        {
            MaidnoidLevitationCommandRelay.Reconcile(force: true);
        }

        public override void GameComponentTick()
        {
            MaidnoidLevitationCommandRelay.Reconcile();
        }
    }

    /// <summary>
    /// VEF Floating은 실제 한 칸 이동 시간만 평탄화한다. 이 패치는 부양 지휘
    /// 회선을 받은 메카의 경로 요청에만 별도 비용 격자를 써서 늪, 강, 통과 가능한
    /// 건물을 원래부터 싼 칸처럼 선택하게 한다. 허가 구역과 위험, 문, 충돌 비용은
    /// PathGridJob의 다른 입력에 남겨 둔다.
    /// </summary>
    internal static class MaidnoidLevitationCommandPathing
    {
        private const string VefSettingsTypeName =
            "VEF.AnimalBehaviours.AnimalBehaviours_Settings";

        private static FieldInfo hoveringEnabledField;
        private static bool installed;

        internal static void TryInstall(Harmony harmony)
        {
            Type settingsType = AccessTools.TypeByName(VefSettingsTypeName);
            hoveringEnabledField = settingsType == null
                ? null
                : AccessTools.Field(settingsType, "flagHovering");

            ConstructorInfo requestConstructor = AccessTools.Constructor(
                typeof(PathRequest),
                new[]
                {
                    typeof(Map),
                    typeof(IntVec3),
                    typeof(LocalTargetInfo),
                    typeof(IntVec3?),
                    typeof(TraverseParms),
                    typeof(PathFinderCostTuning),
                    typeof(PathEndMode),
                    typeof(Pawn),
                    typeof(int),
                    typeof(int),
                    typeof(int),
                    typeof(PathRequest.IPathGridCustomizer)
                });
            MethodInfo parameterizeGridJob = AccessTools.Method(
                typeof(PathFinderMapData),
                nameof(PathFinderMapData.ParameterizeGridJob));

            if (hoveringEnabledField == null
                || requestConstructor == null
                || parameterizeGridJob == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 부양 지휘 회선의 경로 탐색 대상을 "
                    + "찾지 못했습니다. VEF의 실제 이동 효과만 유지합니다.");
                return;
            }

            harmony.Patch(
                requestConstructor,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidLevitationCommandPathing),
                    nameof(MarkLinkedRequest)));
            harmony.Patch(
                parameterizeGridJob,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidLevitationCommandPathing),
                    nameof(UseFlatCostGrid)));
            installed = true;
        }

        private static void MarkLinkedRequest(PathRequest __instance)
        {
            Pawn pawn = __instance?.pawn;
            if (!ShouldUseFlatPathing(pawn))
            {
                return;
            }

            MaidnoidLevitationPathingMapComponent component =
                pawn.Map?.GetComponent<
                    MaidnoidLevitationPathingMapComponent>();
            if (component != null)
            {
                __instance.customizer = component.WrapCustomizer(
                    __instance.customizer);
            }
        }

        private static void UseFlatCostGrid(
            PathRequest request,
            ref PathGridJob job)
        {
            MaidnoidLevitationGridMarker marker =
                request?.customizer as MaidnoidLevitationGridMarker;
            if (marker != null)
            {
                job.pathGridDirect = marker.GetFlatCostGrid();
            }
        }

        private static bool ShouldUseFlatPathing(Pawn pawn)
        {
            if (!installed
                || pawn?.Map == null
                || !MaidnoidLevitationCommandRelay.HasActiveLink(pawn))
            {
                return false;
            }

            try
            {
                return (bool)hoveringEnabledField.GetValue(null);
            }
            catch
            {
                return false;
            }
        }
    }

    internal sealed class MaidnoidLevitationGridMarker
        : PathRequest.IPathGridCustomizer
    {
        private readonly MaidnoidLevitationPathingMapComponent owner;
        private readonly PathRequest.IPathGridCustomizer original;

        internal MaidnoidLevitationGridMarker(
            MaidnoidLevitationPathingMapComponent owner,
            PathRequest.IPathGridCustomizer original)
        {
            this.owner = owner;
            this.original = original;
        }

        public NativeArray<ushort> GetOffsetGrid()
        {
            return original?.GetOffsetGrid() ?? owner.GetEmptyOffsetGrid();
        }

        internal NativeArray<int>.ReadOnly GetFlatCostGrid()
        {
            return owner.GetFlatCostGrid();
        }
    }

    internal sealed class MaidnoidLevitationPathingMapComponent
        : MapComponent
    {
        private readonly HashSet<int> dirtyIndices = new HashSet<int>();

        private NativeArray<int> flatCostGrid;
        private NativeArray<ushort> emptyOffsetGrid;
        private MaidnoidLevitationGridMarker sharedMarker;
        private bool initialized;
        private bool rebuildAll;

        public MaidnoidLevitationPathingMapComponent(Map map)
            : base(map)
        {
        }

        internal PathRequest.IPathGridCustomizer WrapCustomizer(
            PathRequest.IPathGridCustomizer original)
        {
            EnsureInitialized();
            if (original is MaidnoidLevitationGridMarker)
            {
                return original;
            }

            return original == null
                ? sharedMarker
                : new MaidnoidLevitationGridMarker(this, original);
        }

        internal NativeArray<int>.ReadOnly GetFlatCostGrid()
        {
            EnsureInitialized();
            RebuildDirtyCells();
            return flatCostGrid.AsReadOnly();
        }

        internal NativeArray<ushort> GetEmptyOffsetGrid()
        {
            EnsureInitialized();
            return emptyOffsetGrid;
        }

        private void EnsureInitialized()
        {
            if (initialized)
            {
                return;
            }

            flatCostGrid = new NativeArray<int>(
                map.cellIndices.NumGridCells,
                Allocator.Persistent);
            emptyOffsetGrid = new NativeArray<ushort>(
                0,
                Allocator.Persistent);
            sharedMarker = new MaidnoidLevitationGridMarker(this, null);
            rebuildAll = true;
            initialized = true;

            map.events.BuildingSpawned += MarkBuildingDirty;
            map.events.BuildingDespawned += MarkBuildingDirty;
            map.events.ThingSpawned += MarkThingDirty;
            map.events.ThingDespawned += MarkThingDirty;
            map.events.TerrainChanged += MarkCellDirty;
            map.events.PathCostRecalculate += MarkCellDirty;
        }

        private void RebuildDirtyCells()
        {
            if (rebuildAll)
            {
                for (int index = 0;
                    index < map.cellIndices.NumGridCells;
                    index++)
                {
                    flatCostGrid[index] = CalculateFlatCost(
                        map.cellIndices.IndexToCell(index));
                }

                rebuildAll = false;
                dirtyIndices.Clear();
                return;
            }

            foreach (int index in dirtyIndices)
            {
                flatCostGrid[index] = CalculateFlatCost(
                    map.cellIndices.IndexToCell(index));
            }
            dirtyIndices.Clear();
        }

        private int CalculateFlatCost(IntVec3 cell)
        {
            TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
            if (terrain == null
                || terrain.passability == Traversability.Impassable)
            {
                return PathGrid.ImpassableCost;
            }

            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int index = 0; index < things.Count; index++)
            {
                if (things[index].def.passability
                    == Traversability.Impassable)
                {
                    return PathGrid.ImpassableCost;
                }
            }

            int cost = 0;
            for (int offsetIndex = 0;
                offsetIndex < GenAdj.AdjacentCellsAndInside.Length;
                offsetIndex++)
            {
                IntVec3 offset = GenAdj.AdjacentCellsAndInside[offsetIndex];
                IntVec3 nearby = cell + offset;
                if (!nearby.InBounds(map))
                {
                    continue;
                }

                List<Thing> nearbyThings =
                    map.thingGrid.ThingsListAtFast(nearby);
                bool hasGroundFire = false;
                for (int thingIndex = 0;
                    thingIndex < nearbyThings.Count;
                    thingIndex++)
                {
                    Fire fire = nearbyThings[thingIndex] as Fire;
                    if (fire != null && fire.parent == null)
                    {
                        hasGroundFire = true;
                        break;
                    }
                }

                if (hasGroundFire)
                {
                    cost += offset.x == 0 && offset.z == 0
                        ? 1000
                        : 150;
                }
            }

            return cost;
        }

        private void MarkBuildingDirty(Building building)
        {
            if (initialized && building != null)
            {
                MarkRectDirty(building.OccupiedRect());
            }
        }

        private void MarkThingDirty(Thing thing)
        {
            if (!initialized || thing == null)
            {
                return;
            }

            Fire fire = thing as Fire;
            if (fire != null)
            {
                MarkRectDirty(
                    CellRect.FromCell(fire.Position)
                        .ExpandedBy(1)
                        .ClipInsideMap(map));
                return;
            }

            if (thing.def.passability == Traversability.Impassable)
            {
                MarkRectDirty(thing.OccupiedRect());
            }
        }

        private void MarkCellDirty(IntVec3 cell)
        {
            if (initialized && cell.InBounds(map))
            {
                dirtyIndices.Add(map.cellIndices.CellToIndex(cell));
            }
        }

        private void MarkRectDirty(CellRect rect)
        {
            foreach (IntVec3 cell in rect.Cells)
            {
                MarkCellDirty(cell);
            }
        }

        public override void MapRemoved()
        {
            if (!initialized)
            {
                return;
            }

            map.events.BuildingSpawned -= MarkBuildingDirty;
            map.events.BuildingDespawned -= MarkBuildingDirty;
            map.events.ThingSpawned -= MarkThingDirty;
            map.events.ThingDespawned -= MarkThingDirty;
            map.events.TerrainChanged -= MarkCellDirty;
            map.events.PathCostRecalculate -= MarkCellDirty;

            if (flatCostGrid.IsCreated)
            {
                flatCostGrid.Dispose();
            }
            if (emptyOffsetGrid.IsCreated)
            {
                emptyOffsetGrid.Dispose();
            }

            dirtyIndices.Clear();
            initialized = false;
        }
    }
}
