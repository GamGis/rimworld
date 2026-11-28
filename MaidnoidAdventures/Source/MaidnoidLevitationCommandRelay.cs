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
    /// 메카나이터의 지휘 중계기를 현재 직접 감독 중인 메카에게만 전달한다.
    /// 모든 중계기는 이 조정기 하나를 공유하므로 중계기 수만큼 전역 폰 목록을
    /// 다시 훑지 않는다. 수신 헤디프가 각 효과의 유일한 정본이다.
    /// </summary>
    internal static class MaidnoidCommandRelayNetwork
    {
        private const int RecheckInterval = 60;
        private const int RepairInterval = 600;
        private const int MaxMaintenanceRelayLevel = 2;
        private const string LevitationImplantDefName =
            "MaidnoidAdventures_LevitationCommandRelayImplant";
        private const string LevitationLinkDefName =
            "MaidnoidAdventures_LevitationCommandLink";
        private const string MaintenanceImplantDefName =
            "MaidnoidAdventures_FieldMaintenanceCommandRelayImplant";
        private const string MaintenanceLinkDefName =
            "MaidnoidAdventures_FieldMaintenanceCommandLink";
        private const string ReturnImplantDefName =
            "MaidnoidAdventures_ReturnRouteCommandRelayImplant";
        private const string ReturnLinkDefName =
            "MaidnoidAdventures_ReturnRouteCommandLink";
        private const string TacticalImplantDefName =
            "MaidnoidAdventures_TacticalSharingCommandRelayImplant";
        private const string TacticalLinkDefName =
            "MaidnoidAdventures_TacticalSharingCommandLink";
        private const string EmergencyImplantDefName =
            "MaidnoidAdventures_EmergencyCutoffCommandRelayImplant";
        private const string EmergencyLinkDefName =
            "MaidnoidAdventures_EmergencyCutoffCommandLink";
        private const string ElectromagneticInsulationImplantDefName =
            "MaidnoidAdventures_ElectromagneticInsulationCommandRelayImplant";
        private const string ElectromagneticInsulationLinkDefName =
            "MaidnoidAdventures_ElectromagneticInsulationCommandLink";
        private const string MechLoversChargeJobDefName =
            "MechLovers_MechChargeInBed";

        private static readonly List<TacticalCandidate> TacticalCandidates =
            new List<TacticalCandidate>();
        private static readonly Dictionary<TacticalGroup, int>
            TacticalGroupCounts = new Dictionary<TacticalGroup, int>();

        internal static HediffDef LevitationImplantDef =>
            GetHediffDef(LevitationImplantDefName);

        internal static HediffDef LevitationLinkDef =>
            GetHediffDef(LevitationLinkDefName);

        internal static HediffDef EmergencyLinkDef =>
            GetHediffDef(EmergencyLinkDefName);

        internal static void Reconcile(bool force = false)
        {
            TickManager ticks = Find.TickManager;
            if (ticks == null
                || (!force && ticks.TicksGame % RecheckInterval != 0))
            {
                return;
            }

            HediffDef levitationImplant = LevitationImplantDef;
            HediffDef levitationLink = LevitationLinkDef;
            HediffDef maintenanceImplant =
                GetHediffDef(MaintenanceImplantDefName);
            HediffDef maintenanceLink =
                GetHediffDef(MaintenanceLinkDefName);
            HediffDef returnImplant = GetHediffDef(ReturnImplantDefName);
            HediffDef returnLink = GetHediffDef(ReturnLinkDefName);
            HediffDef tacticalImplant = GetHediffDef(TacticalImplantDefName);
            HediffDef tacticalLink = GetHediffDef(TacticalLinkDefName);
            HediffDef emergencyImplant = GetHediffDef(EmergencyImplantDefName);
            HediffDef emergencyLink = EmergencyLinkDef;
            HediffDef electromagneticInsulationImplant = GetHediffDef(
                ElectromagneticInsulationImplantDefName);
            HediffDef electromagneticInsulationLink = GetHediffDef(
                ElectromagneticInsulationLinkDefName);
            HediffDef trustImplant =
                GetHediffDef(MaidnoidTrustLineRelay.ImplantDefName);
            HediffDef proxyImplant =
                GetHediffDef(MaidnoidProxyCommandRelay.ImplantDefName);

            List<Pawn> pawns =
                PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
            Faction player = Faction.OfPlayer;
            TacticalCandidates.Clear();
            TacticalGroupCounts.Clear();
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
                bool hasValidOverseer = mech.Faction == player
                    && overseer?.Faction == player
                    && overseer.health?.hediffSet != null;

                bool hasLevitation = hasValidOverseer
                    && HasHediff(overseer, levitationImplant);
                int maintenanceRelayLevel = hasValidOverseer
                    ? GetImplantLevel(
                        overseer,
                        maintenanceImplant,
                        MaxMaintenanceRelayLevel)
                    : 0;
                bool hasMaintenance = maintenanceRelayLevel > 0;
                bool hasReturnRoute = hasValidOverseer
                    && HasHediff(overseer, returnImplant);
                bool hasTacticalSharing = hasValidOverseer
                    && HasHediff(overseer, tacticalImplant);
                bool hasEmergencyCutoff = hasValidOverseer
                    && HasHediff(overseer, emergencyImplant);
                bool hasElectromagneticInsulation = hasValidOverseer
                    && HasHediff(overseer, electromagneticInsulationImplant);
                bool hasTrustLine = hasValidOverseer
                    && HasHediff(overseer, trustImplant);
                bool hasProxyCommand = hasValidOverseer
                    && HasHediff(overseer, proxyImplant);

                EnsureLink(mech, levitationLink, hasLevitation);
                EnsureLink(
                    mech,
                    maintenanceLink,
                    hasMaintenance,
                    maintenanceRelayLevel);
                EnsureLink(mech, emergencyLink, hasEmergencyCutoff);
                EnsureLink(
                    mech,
                    electromagneticInsulationLink,
                    hasElectromagneticInsulation);
                EnsureLink(
                    mech,
                    returnLink,
                    hasReturnRoute && IsReturning(mech, overseer));
                MaidnoidTrustLineRelay.ApplyTo(mech, overseer, hasTrustLine);
                MaidnoidProxyCommandRelay.ApplyTo(
                    mech,
                    overseer,
                    hasProxyCommand);

                if (!force
                    && hasMaintenance
                    && IsRepairTick(
                        mech,
                        ticks.TicksGame,
                        RepairInterval / maintenanceRelayLevel)
                    && mech.IsCharging())
                {
                    RepairOnePoint(mech);
                }

                Thing combatTarget = hasTacticalSharing
                    ? GetSharedCombatTarget(mech)
                    : null;
                if (combatTarget == null)
                {
                    EnsureLink(mech, tacticalLink, false);
                    MaidnoidStatusLedger.Reconcile(mech);
                    continue;
                }

                TacticalGroup group = new TacticalGroup(
                    overseer,
                    combatTarget);
                TacticalCandidates.Add(new TacticalCandidate(mech, group));
                TacticalGroupCounts.TryGetValue(group, out int currentCount);
                TacticalGroupCounts[group] = currentCount + 1;
            }

            for (int index = 0; index < TacticalCandidates.Count; index++)
            {
                TacticalCandidate candidate = TacticalCandidates[index];
                int count = TacticalGroupCounts[candidate.Group];
                int additionalMechs = Math.Min(count - 1, 5);
                EnsureLink(
                    candidate.Mech,
                    tacticalLink,
                    additionalMechs > 0,
                    additionalMechs);
                MaidnoidStatusLedger.Reconcile(candidate.Mech);
            }

            MaidnoidProxyCommandRelay.FinishPass();
        }

        internal static bool HasActiveLevitationLink(Pawn pawn)
        {
            return HasHediff(pawn, LevitationLinkDef);
        }

        internal static bool HasActiveEmergencyLink(Pawn pawn)
        {
            return HasHediff(pawn, EmergencyLinkDef);
        }

        private static HediffDef GetHediffDef(string defName)
        {
            return DefDatabase<HediffDef>.GetNamedSilentFail(defName);
        }

        private static bool HasHediff(Pawn pawn, HediffDef def)
        {
            return def != null
                && pawn?.health?.hediffSet?.HasHediff(def) == true;
        }

        private static int GetImplantLevel(
            Pawn pawn,
            HediffDef def,
            int maximumLevel)
        {
            if (def == null || pawn?.health?.hediffSet == null)
            {
                return 0;
            }

            Hediff current = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (current == null)
            {
                return 0;
            }

            if (current is Hediff_Level leveled)
            {
                return Math.Max(1, Math.Min(leveled.level, maximumLevel));
            }

            // 구버전 저장의 단일 일반 Hediff를 바닐라식 레벨 이식물로 교체한다.
            // 같은 Def와 부위만 옮기므로 효과나 설치 수는 변하지 않는다.
            BodyPartRecord part = current.Part;
            Hediff replacement = HediffMaker.MakeHediff(def, pawn, part);
            if (!(replacement is Hediff_Level replacementLevel))
            {
                return 1;
            }

            pawn.health.RemoveHediff(current);
            pawn.health.AddHediff(replacement, part);
            return Math.Max(1, Math.Min(replacementLevel.level, maximumLevel));
        }

        internal static void EnsureLink(
            Pawn mech,
            HediffDef linkDef,
            bool shouldHave,
            float severity = 1f)
        {
            if (linkDef == null)
            {
                return;
            }

            Hediff current =
                mech.health.hediffSet.GetFirstHediffOfDef(linkDef);
            if (shouldHave)
            {
                if (current == null)
                {
                    current = HediffMaker.MakeHediff(linkDef, mech);
                    current.Severity = severity;
                    mech.health.AddHediff(current);
                }
                else if (Math.Abs(current.Severity - severity) > 0.001f)
                {
                    current.Severity = severity;
                    mech.health.Notify_HediffChanged(current);
                }
                return;
            }

            if (current != null)
            {
                mech.health.RemoveHediff(current);
            }
        }

        private static void RepairOnePoint(Pawn mech)
        {
            Hediff_Injury worst = null;
            List<Hediff> hediffs = mech.health.hediffSet.hediffs;
            for (int index = 0; index < hediffs.Count; index++)
            {
                Hediff_Injury injury = hediffs[index] as Hediff_Injury;
                if (injury == null
                    || injury.IsPermanent()
                    || injury.Severity <= 0f
                    || (worst != null && injury.Severity <= worst.Severity))
                {
                    continue;
                }

                worst = injury;
            }

            worst?.Heal(1f);
        }

        private static bool IsRepairTick(
            Pawn mech,
            int currentTick,
            int repairInterval)
        {
            // Reconcile itself runs every 60 ticks. A full IsHashIntervalTick
            // equality check here would permanently skip pawns whose ID falls
            // between those sampled ticks, so use one 60-tick bucket instead.
            int interval = Math.Max(RecheckInterval, repairInterval);
            int offset = Math.Abs(mech.thingIDNumber % interval);
            return (currentTick + offset) % interval < RecheckInterval;
        }

        private static bool IsReturning(Pawn mech, Pawn overseer)
        {
            if (mech?.pather?.Moving != true
                || mech.Drafted
                || mech.CurJob == null)
            {
                return false;
            }

            JobDef jobDef = mech.CurJob.def;
            if (jobDef == JobDefOf.AttackStatic
                || jobDef == JobDefOf.AttackMelee
                || jobDef == JobDefOf.Wait_Combat)
            {
                return false;
            }

            Thing jobTarget = mech.CurJob.targetA.Thing;
            if (jobDef == JobDefOf.MechCharge
                || jobDef?.defName == MechLoversChargeJobDefName
                || jobTarget is Building_MechCharger
                || jobTarget == overseer)
            {
                return true;
            }

            LocalTargetInfo destination = mech.pather.Destination;
            if (destination.HasThing && destination.Thing == overseer)
            {
                return true;
            }

            return overseer?.MapHeld == mech.MapHeld
                && destination.IsValid
                && destination.Cell.InHorDistOf(overseer.PositionHeld, 5f);
        }

        private static Thing GetSharedCombatTarget(Pawn mech)
        {
            if (mech?.CurJob == null || mech.Downed || mech.IsCharging())
            {
                return null;
            }

            JobDef jobDef = mech.CurJob.def;
            if (jobDef != JobDefOf.AttackStatic
                && jobDef != JobDefOf.AttackMelee)
            {
                return null;
            }

            Thing target = mech.CurJob.targetA.Thing;
            return target != null
                && !target.Destroyed
                && target.HostileTo(mech)
                    ? target
                    : null;
        }

        private readonly struct TacticalCandidate
        {
            internal readonly Pawn Mech;
            internal readonly TacticalGroup Group;

            internal TacticalCandidate(Pawn mech, TacticalGroup group)
            {
                Mech = mech;
                Group = group;
            }
        }

        private readonly struct TacticalGroup : IEquatable<TacticalGroup>
        {
            private readonly Pawn overseer;
            private readonly Thing target;

            internal TacticalGroup(Pawn overseer, Thing target)
            {
                this.overseer = overseer;
                this.target = target;
            }

            public bool Equals(TacticalGroup other)
            {
                return overseer == other.overseer && target == other.target;
            }

            public override bool Equals(object obj)
            {
                return obj is TacticalGroup other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return ((overseer?.thingIDNumber ?? 0) * 397)
                        ^ (target?.thingIDNumber ?? 0);
                }
            }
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
            MaidnoidCommandRelayNetwork.Reconcile(force: true);
        }

        public override void LoadedGame()
        {
            MaidnoidCommandRelayNetwork.Reconcile(force: true);
        }

        public override void GameComponentTick()
        {
            MaidnoidCommandRelayNetwork.Reconcile();
        }
    }

    /// <summary>
    /// 피해가 확정된 직후에만 비상 차단을 판정한다. 주기 조정기는 수신 여부만
    /// 관리하고, 실제 발동과 재사용 대기시간은 폰별 헤디프로 저장한다.
    /// </summary>
    internal static class MaidnoidEmergencyCutoffPatches
    {
        private const float TriggerHealthPercent = 0.2f;
        private const string ShutdownDefName =
            "MaidnoidAdventures_EmergencyCutoffShutdown";
        private const string CooldownDefName =
            "MaidnoidAdventures_EmergencyCutoffCooldown";

        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn>
            PawnField = AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>(
                "pawn");

        internal static void TryInstall(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(Pawn_HealthTracker),
                nameof(Pawn_HealthTracker.PostApplyDamage));
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 비상 차단 중계기의 피해 판정 대상을 "
                    + "찾지 못했습니다. 다른 지휘 중계기는 계속 작동합니다.");
                return;
            }

            harmony.Patch(
                target,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidEmergencyCutoffPatches),
                    nameof(PostApplyDamagePostfix)));
        }

        private static void PostApplyDamagePostfix(
            Pawn_HealthTracker __instance,
            float totalDamageDealt)
        {
            if (totalDamageDealt <= 0f)
            {
                return;
            }

            Pawn pawn = PawnField(__instance);
            if (pawn?.RaceProps?.IsMechanoid != true
                || pawn.Faction != Faction.OfPlayer
                || pawn.Dead
                || pawn.Downed
                || !MaidnoidCommandRelayNetwork
                    .HasActiveEmergencyLink(pawn)
                || pawn.health?.summaryHealth == null
                || pawn.health.summaryHealth.SummaryHealthPercent
                    > TriggerHealthPercent)
            {
                return;
            }

            HediffDef shutdownDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(ShutdownDefName);
            HediffDef cooldownDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(CooldownDefName);
            if (shutdownDef == null
                || cooldownDef == null
                || pawn.health.hediffSet.HasHediff(shutdownDef)
                || pawn.health.hediffSet.HasHediff(cooldownDef))
            {
                return;
            }

            // Cooldown first: adding the shutdown hediff immediately interrupts
            // the current job and downs the mech.
            pawn.health.AddHediff(
                HediffMaker.MakeHediff(cooldownDef, pawn));
            pawn.health.AddHediff(
                HediffMaker.MakeHediff(shutdownDef, pawn));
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
                || !MaidnoidCommandRelayNetwork
                    .HasActiveLevitationLink(pawn))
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
