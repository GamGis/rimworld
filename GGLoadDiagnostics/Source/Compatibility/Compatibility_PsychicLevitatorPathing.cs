using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Unity.Collections;
using Verse;
using Verse.AI;

namespace SpeciesDiversity
{
    /// <summary>
    /// Integrated Implants의 Psychic Levitator는 VEF의 Floating comp를 사용한다.
    /// VEF는 실제 한 칸 이동 시간만 평탄화하므로, 경로 탐색기는 여전히 늪·강·
    /// 통과 가능한 건물의 원래 이동 비용을 보고 우회한다.
    ///
    /// 이 호환은 해당 보철물을 가진 폰의 PathRequest만 별도 비용 격자로 분리하고,
    /// PathGridJob의 pathGridDirect만 평탄화한다. 허가 구역, avoid grid, 화재와
    /// 지속 위험, 진영 비용, 문·충돌 비용은 PathGridJob의 나머지 입력에 그대로
    /// 남는다. 벽과 원래 통행 불가 지형도 통과 가능하게 만들지 않는다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class PsychicLevitatorPathingCompatibility
    {
        private const string HarmonyId =
            "GG.SpeciesDiversity.PsychicLevitatorPathingCompatibility";
        private const string ImplantPackageId = "lts.I";
        private const string VefPackageId =
            "OskarPotocki.VanillaFactionsExpanded.Core";
        private const string LevitatorDefName = "PsychicLevitator";
        private const string VefSettingsTypeName =
            "VEF.AnimalBehaviours.AnimalBehaviours_Settings";

        private const string LogicalFloorsPackageId = "moont.dd.logicalfloors";

        private static readonly FieldInfo HoveringEnabledField;
        private static readonly HediffDef LevitatorDef;
        private static readonly bool Installed;

        // The flat grid is one map-wide array built from the native ground-floor grids.
        // With Logical Floors upper floors present, it would hide upper-floor walls from
        // the path finder while the pather still blocks them, so the pawn loops in place
        // beside doors. Read Logical Floors' own flag and stand down while it is set.
        private static readonly bool LogicalFloorsActive;
        private static readonly FieldInfo LogicalFloorsAnyUpperField;

        static PsychicLevitatorPathingCompatibility()
        {
            if (!ModsConfig.IsActive(ImplantPackageId)
                || !ModsConfig.IsActive(VefPackageId))
            {
                return;
            }

            try
            {
                LogicalFloorsActive = ModsConfig.IsActive(LogicalFloorsPackageId);
                if (LogicalFloorsActive)
                {
                    LogicalFloorsAnyUpperField = AccessTools.Field(
                        AccessTools.TypeByName("LogicalFloors.Floors"),
                        "AnyUpper");
                }

                LevitatorDef = DefDatabase<HediffDef>.GetNamedSilentFail(
                    LevitatorDefName);
                Type vefSettingsType = AccessTools.TypeByName(
                    VefSettingsTypeName);
                HoveringEnabledField = vefSettingsType == null
                    ? null
                    : AccessTools.Field(vefSettingsType, "flagHovering");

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

                if (LevitatorDef == null
                    || HoveringEnabledField == null
                    || requestConstructor == null
                    || parameterizeGridJob == null)
                {
                    Log.Warning(
                        "[Species Diversity] Psychic Levitator 경로 호환의 "
                        + "대상을 찾지 못했습니다. 원본 동작을 유지합니다.");
                    return;
                }

                Harmony harmony = new Harmony(HarmonyId);
                harmony.Patch(
                    requestConstructor,
                    postfix: new HarmonyMethod(
                        typeof(PsychicLevitatorPathingCompatibility),
                        nameof(MarkLevitatorRequest)));
                harmony.Patch(
                    parameterizeGridJob,
                    postfix: new HarmonyMethod(
                        typeof(PsychicLevitatorPathingCompatibility),
                        nameof(UseLevitatorCostGrid)));
                Installed = true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Species Diversity] Psychic Levitator 경로 호환 패치를 "
                    + "설치하지 못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static void MarkLevitatorRequest(PathRequest __instance)
        {
            Pawn pawn = __instance?.pawn;
            if (!ShouldUseLevitatorPathing(pawn))
            {
                return;
            }

            PsychicLevitatorPathingMapComponent component =
                pawn.Map?.GetComponent<PsychicLevitatorPathingMapComponent>();
            if (component == null)
            {
                return;
            }

            __instance.customizer = component.WrapCustomizer(
                __instance.customizer);
        }

        private static void UseLevitatorCostGrid(
            PathRequest request,
            ref PathGridJob job)
        {
            PsychicLevitatorGridMarker marker =
                request?.customizer as PsychicLevitatorGridMarker;
            if (marker == null)
            {
                return;
            }

            job.pathGridDirect = marker.GetFlatCostGrid();
        }

        private static bool ShouldUseLevitatorPathing(Pawn pawn)
        {
            if (!Installed
                || pawn?.Map == null
                || pawn.health?.hediffSet == null)
            {
                return false;
            }

            if (LogicalFloorsHasUpperFloors())
            {
                return false;
            }

            bool hoveringEnabled;
            try
            {
                hoveringEnabled = (bool)HoveringEnabledField.GetValue(null);
            }
            catch
            {
                return false;
            }

            return hoveringEnabled
                && pawn.health.hediffSet.HasHediff(LevitatorDef);
        }

        // Fails safe: if Logical Floors is loaded but its flag cannot be read, assume
        // upper floors exist and keep the vanilla floor-aware grid.
        private static bool LogicalFloorsHasUpperFloors()
        {
            if (!LogicalFloorsActive)
            {
                return false;
            }

            try
            {
                return LogicalFloorsAnyUpperField == null
                    || (bool)LogicalFloorsAnyUpperField.GetValue(null);
            }
            catch
            {
                return true;
            }
        }
    }

    /// <summary>
    /// MapGridRequest의 캐시 키를 일반 폰과 분리하면서 기존 customizer의 비용은
    /// 그대로 전달한다. null customizer는 지도마다 하나의 표식을 공유해 여러
    /// 부양 폰이 같은 계산 결과를 재사용한다.
    /// </summary>
    internal sealed class PsychicLevitatorGridMarker
        : PathRequest.IPathGridCustomizer
    {
        private readonly PsychicLevitatorPathingMapComponent owner;
        private readonly PathRequest.IPathGridCustomizer original;

        internal PsychicLevitatorGridMarker(
            PsychicLevitatorPathingMapComponent owner,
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

    /// <summary>
    /// 부양 경로용 정적 비용 격자를 지도당 하나 소유한다. 지도 변경 알림에서는
    /// 관리형 dirty 목록만 갱신하고, 다음 경로 요청이 원본 경로 작업을 모두 정리한
    /// 뒤에 실제 NativeArray를 수정한다.
    /// </summary>
    internal sealed class PsychicLevitatorPathingMapComponent : MapComponent
    {
        private readonly HashSet<int> dirtyIndices = new HashSet<int>();

        private NativeArray<int> flatCostGrid;
        private NativeArray<ushort> emptyOffsetGrid;
        private PsychicLevitatorGridMarker sharedMarker;
        private bool initialized;
        private bool rebuildAll;

        public PsychicLevitatorPathingMapComponent(Map map)
            : base(map)
        {
        }

        internal PathRequest.IPathGridCustomizer WrapCustomizer(
            PathRequest.IPathGridCustomizer original)
        {
            EnsureInitialized();
            if (original is PsychicLevitatorGridMarker)
            {
                return original;
            }

            if (original == null)
            {
                return sharedMarker;
            }

            return new PsychicLevitatorGridMarker(this, original);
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
            sharedMarker = new PsychicLevitatorGridMarker(this, null);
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

            // PathGrid.CalculatedCostAt의 화재 비용만 남긴다. 위험 회피 비용은
            // PathGridJob의 persistentDanger 입력에도 별도로 남아 있다.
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
            if (!initialized || building == null)
            {
                return;
            }

            MarkRectDirty(building.OccupiedRect());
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
            if (!initialized || !cell.InBounds(map))
            {
                return;
            }

            dirtyIndices.Add(map.cellIndices.CellToIndex(cell));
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
