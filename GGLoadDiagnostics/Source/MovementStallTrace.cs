using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GGLoadDiagnostics.FloorTrace
{
    [StaticConstructorOnStartup]
    internal static class MovementTraceBootstrap
    {
        static MovementTraceBootstrap() { MovementStallTrace.Install(); }
    }

    // Passive observers only. Never enter a floor scope, request/recompute a path,
    // alter a result, end a job, move a pawn or serialize diagnostic data.
    internal static class MovementStallTrace
    {
        private const string Owner = "GG.LoadDiagnostics.MovementTrace", Tag = "[GG MovementTrace] ";
        internal const int MapLimit = 24, ErrorLimit = 8;
        private static readonly ConditionalWeakTable<Pawn, PawnState> pawns = new ConditionalWeakTable<Pawn, PawnState>();
        private static readonly ConditionalWeakTable<Map, Budget> maps = new ConditionalWeakTable<Map, Budget>();
        private static Func<Thing, int> floorOf;
        private static Func<Map, int> contextAt;
        private static Func<Map, int, string, EdificeGrid> edifices;
        private static Func<Map, int, string, PathFinder> finders;
        private static Func<Map, int, string, Pathing> pathings;
        private static Func<Pawn, bool> highFlying, lowFlying;
        private static object pending;
        private static MethodInfo tryPending;
        private static bool warned;

        internal sealed class PawnState
        {
            public PawnState() { }
            internal readonly WallStallWindow Window = new WallStallWindow();
            internal int Next, NativeTick = -1, NativeFloor;
            internal Building NativeBlocker;
            internal bool Watching;
        }
        private sealed class Budget { public Budget() { } internal int Details, Errors; }
        internal struct StartState
        {
            internal Pawn Pawn;
            internal LocalTargetInfo Target;
            internal PathEndMode Mode;
            internal int Context;
        }

        internal static void Install()
        {
            if (!ModsConfig.IsActive("moont.dd.logicalfloors")) return;
            var harmony = new Harmony(Owner);
            var targets = new List<MethodBase>();
            try
            {
                BindOptional();
                MethodInfo tick = AccessTools.DeclaredMethod(typeof(Pawn_PathFollower), "PatherTick", Type.EmptyTypes);
                MethodInfo blocker = AccessTools.DeclaredMethod(typeof(Pawn_PathFollower), "BuildingBlockingNextPathCell", Type.EmptyTypes);
                MethodInfo start = AccessTools.DeclaredMethod(typeof(Pawn_PathFollower), "StartPath", new[] { typeof(LocalTargetInfo), typeof(PathEndMode) });
                Type navigation = AccessTools.TypeByName("LogicalFloors.FloorNavigation");
                MethodInfo continuation = AccessTools.DeclaredMethod(navigation, "StartPathOnFloor", new[] { typeof(Pawn), typeof(LocalTargetInfo), typeof(int), typeof(PathEndMode) });
                targets.AddRange(new[] { tick, blocker, start, continuation });
                if (targets.Any(t => t == null) || blocker.ReturnType != typeof(Building)
                    || tick.ReturnType != typeof(void) || start.ReturnType != typeof(void) || continuation.ReturnType != typeof(void))
                    throw new NotSupportedException("Movement observer API changed.");
                if (Harmony.GetPatchInfo(tick)?.Owners.Contains(Owner) == true) return;
                harmony.Patch(tick, postfix: Hook(nameof(Sample), Priority.Last));
                harmony.Patch(blocker, postfix: Hook(nameof(ObserveBlocker), Priority.Last));
                harmony.Patch(start, prefix: Hook(nameof(BeginStart), Priority.First), finalizer: Hook(nameof(EndStart), Priority.Last));
                harmony.Patch(continuation, prefix: Hook(nameof(BeginContinuation), Priority.First), finalizer: Hook(nameof(EndContinuation), Priority.Last));
                Log.Message(Tag + "installed; passive wall sampling every120 ticks, stable240 ticks, per-pawn cooldown1800 ticks; max24 wall/8 path-error details per map instance. No job/path/floor changes.");
            }
            catch (Exception error)
            {
                foreach (var target in targets.Where(t => t != null)) harmony.Unpatch(target, HarmonyPatchType.All, Owner);
                Warn(error);
            }
        }

        private static void BindOptional()
        {
            Type floors = AccessTools.TypeByName("LogicalFloors.Floors");
            Type context = AccessTools.TypeByName("LogicalFloors.FloorContext");
            Type navigation = AccessTools.TypeByName("LogicalFloors.FloorNavigation");
            floorOf = Bind<Func<Thing, int>>(AccessTools.DeclaredMethod(floors, "Of", new[] { typeof(Thing) }));
            contextAt = Bind<Func<Map, int>>(AccessTools.DeclaredMethod(context, "At", new[] { typeof(Map) }));
            MethodInfo manager = navigation?.GetMethods(BindingFlags.Static | BindingFlags.Public)
                .SingleOrDefault(m => m.Name == "Manager" && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1
                    && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(Map), typeof(int), typeof(string) }));
            if (manager == null) throw new NotSupportedException("Optional floor manager API changed.");
            edifices = Bind<Func<Map, int, string, EdificeGrid>>(manager.MakeGenericMethod(typeof(EdificeGrid)));
            finders = Bind<Func<Map, int, string, PathFinder>>(manager.MakeGenericMethod(typeof(PathFinder)));
            pathings = Bind<Func<Map, int, string, Pathing>>(manager.MakeGenericMethod(typeof(Pathing)));
            // Read-only route lookup is optional; absence does not prevent wall capture.
            pending = AccessTools.Field(navigation, "pending")?.GetValue(null);
            tryPending = pending?.GetType().GetMethod("TryGetValue");
            Type flight = AccessTools.TypeByName("PumpkinLib.Flight.PumpkinFlightRegistry");
            if (flight == null) return;
            // A changed flight API must not disable the independent floor observers.
            MethodInfo high = AccessTools.DeclaredMethod(flight, "HighFlying", new[] { typeof(Pawn) });
            MethodInfo low = AccessTools.DeclaredMethod(flight, "LowFlying", new[] { typeof(Pawn) });
            if (high?.ReturnType == typeof(bool) && high.IsStatic) highFlying = Bind<Func<Pawn, bool>>(high);
            if (low?.ReturnType == typeof(bool) && low.IsStatic) lowFlying = Bind<Func<Pawn, bool>>(low);
        }
        private static T Bind<T>(MethodInfo method) where T : class
        {
            if (method == null || !method.IsStatic) throw new NotSupportedException("Optional diagnostic reader unavailable.");
            return (T)(object)Delegate.CreateDelegate(typeof(T), method);
        }
        private static HarmonyMethod Hook(string name, int priority)
            => new HarmonyMethod(typeof(MovementStallTrace), name) { priority = priority };
        private static void Warn(Exception error)
        {
            if (warned) return;
            warned = true;
            try { Log.Warning(Tag + "observer read failed; gameplay left unchanged: " + error); } catch { }
        }

        internal static void ObserveBlocker(Pawn ___pawn, IntVec3 ___nextCell, Building __result)
        {
            try
            {
                if (___pawn == null || !pawns.TryGetValue(___pawn, out var state) || !state.Watching) return;
                Map map = ___pawn.Map;
                if (map == null || !___nextCell.InBounds(map) || map.cellIndices.CellToIndex(___nextCell) != state.Next) return;
                state.NativeBlocker = __result;
                state.NativeTick = Find.TickManager.TicksGame;
                state.NativeFloor = contextAt(map);
            }
            catch (Exception error) { Warn(error); }
        }

        internal static void Sample(Pawn_PathFollower __instance, Pawn ___pawn)
        {
            try
            {
                if (___pawn?.Spawned != true || ___pawn.Faction?.IsPlayer != true || !___pawn.IsHashIntervalTick(WallStallWindow.SampleTicks)) return;
                Map map = ___pawn.Map;
                PawnState state = pawns.GetOrCreateValue(___pawn);
                var job = ___pawn.CurJob;
                IntVec3 cell = __instance.nextCell;
                if (!__instance.Moving || job == null || !cell.InBounds(map) || cell == ___pawn.Position)
                { state.Watching = false; state.Window.Clear(); return; }
                int floor = floorOf(___pawn);
                Building wall = edifices(map, floor, "edificeGrid")?[cell];
                if (wall == null || wall is Building_Door || wall.def.passability != Traversability.Impassable)
                { state.Watching = false; state.Window.Clear(); return; }
                int index = map.cellIndices.CellToIndex(cell), now = Find.TickManager.TicksGame;
                if (!state.Watching || state.Next != index) state.NativeTick = -1;
                state.Watching = true; state.Next = index;
                if (!state.Window.Observe(now, map.uniqueID, job.loadID, map.cellIndices.CellToIndex(___pawn.Position), index, wall.thingIDNumber)) return;
                Budget budget = maps.GetOrCreateValue(map);
                if (budget.Details >= MapLimit) return;
                budget.Details++;
                Log.Message(Tag + "WALL tick=" + now + " detail=" + budget.Details + "/" + MapLimit
                    + " pawn=" + Describe(___pawn) + " job=" + job.def?.defName + "/" + job.loadID
                    + " jobStart=" + job.startTick + " context=" + contextAt(map)
                    + " next=" + cell + " ownEdifice=" + Describe(wall)
                    + " nativeBlocker=" + Describe(state.NativeBlocker) + " nativeObservedTick=" + state.NativeTick + " nativeContext=" + state.NativeFloor
                    + " costLeft=" + __instance.nextCellCostLeft + " costTotal=" + __instance.nextCellCostTotal
                    + " lastMoved=" + __instance.LastMovedTick + " mode=" + Field(__instance, "peMode")
                    + " destination=" + __instance.Destination + " targetA=" + job.targetA
                    + " request=" + Request(__instance) + " nodes=" + Nodes(__instance)
                    + " route=" + Route(___pawn) + " highFly=" + Flight(highFlying, ___pawn) + " lowFly=" + Flight(lowFlying, ___pawn)
                    + " hediffs=" + string.Join(",", ___pawn.health.hediffSet.hediffs.Take(20).Select(h => h.def.defName))
                    + "\n" + Grid(map, floor, cell, "own")
                    + (contextAt(map) != floor ? "\n" + Grid(map, contextAt(map), cell, "context") : "")
                    + "\n" + Owners(typeof(Pawn_PathFollower), "StartPath") + "\n" + Owners(typeof(Pawn_PathFollower), "BuildingBlockingNextPathCell"));
            }
            catch (Exception error) { Warn(error); }
        }

        internal static void BeginStart(Pawn ___pawn, LocalTargetInfo dest, PathEndMode peMode, out StartState __state)
            => __state = Start(___pawn, dest, peMode);
        internal static void BeginContinuation(Pawn __0, LocalTargetInfo __1, int __2, PathEndMode __3, out StartState __state)
            => __state = Start(__0, __1, __3);
        private static StartState Start(Pawn pawn, LocalTargetInfo target, PathEndMode mode)
        {
            try { return new StartState { Pawn = pawn, Target = target, Mode = mode, Context = pawn?.Map == null ? -1 : contextAt(pawn.Map) }; }
            catch (Exception error) { Warn(error); return default; }
        }
        internal static Exception EndStart(Exception __exception, StartState __state)
        { ObserveStart(__state, __exception, "nativeStart"); return __exception; }
        internal static Exception EndContinuation(Exception __exception, StartState __state)
        { ObserveStart(__state, __exception, "floorContinuation"); return __exception; }
        private static void ObserveStart(StartState state, Exception error, string boundary)
        {
            try
            {
                if (state.Pawn?.Map == null || (error == null && (state.Target.HasThing || state.Mode != PathEndMode.InteractionCell))) return;
                Budget budget = maps.GetOrCreateValue(state.Pawn.Map);
                if (budget.Errors >= ErrorLimit) return;
                budget.Errors++;
                Log.Message(Tag + "PATH boundary=" + boundary + " pawn=" + Describe(state.Pawn)
                    + " input=" + state.Target + " mode=" + state.Mode + " entryContext=" + state.Context
                    + " nowContext=" + contextAt(state.Pawn.Map) + " route=" + Route(state.Pawn)
                    + " exception=" + (error == null ? "none" : error.GetType().FullName + ":" + error.Message)
                    + "\n" + string.Join("\n", new StackTrace(2, false).ToString()
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(24)));
            }
            catch (Exception observerError) { Warn(observerError); }
        }

        // Snapshot readers below do not schedule a search, rebuild a grid, enter a scope
        // or call the movement/reachability queries that we are trying to observe.
        private static object Field(object obj, string name) => obj == null ? null : AccessTools.Field(obj.GetType(), name)?.GetValue(obj);
        private static object Property(object obj, string name) => obj == null ? null : AccessTools.Property(obj.GetType(), name)?.GetValue(obj, null);
        private static string At(object grid, int index)
        {
            try
            {
                if (grid == null) return "unavailable";
                object length = Property(grid, "Length");
                if (length is int size && (index < 0 || index >= size)) return "outOfRange/" + size;
                var item = grid.GetType().GetProperty("Item", new[] { typeof(int) });
                if (item != null) return Convert.ToString(item.GetValue(grid, new object[] { index }));
                var bit = grid.GetType().GetMethod("IsSet", new[] { typeof(int) });
                return bit == null ? "unavailable/" + grid.GetType().FullName : Convert.ToString(bit.Invoke(grid, new object[] { index }));
            }
            catch (Exception error) { return "readError/" + error.GetType().Name; }
        }
        private static string Grid(Map map, int floor, IntVec3 cell, string label)
        {
            try
            {
                object finder = finders(map, floor, "pathFinder");
                object data = Property(finder, "MapData");
                int index = map.cellIndices.CellToIndex(cell);
                var text = label + "Grid floor=" + floor + " finder=" + (finder == null ? "null" : RuntimeHelpers.GetHashCode(finder).ToString());
                foreach (string name in new[] { "normalCost", "fenceBlockedCost", "flyingCost" })
                    text += " " + name + "=" + At(Property(Field(data, name), "Data"), index);
                text += " buildingBit=" + At(Property(Field(data, "buildings"), "Buildings"), index);
                object pathing = pathings(map, floor, "pathing");
                object normal = Property(pathing, "Normal") ?? Field(pathing, "Normal");
                object grid = Field(normal, "pathGrid");
                text += " pathingNormal=" + At(Property(grid, "Grid_Unsafe"), index);
                return text;
            }
            catch (Exception error) { return label + "Grid readError=" + error.GetType().Name; }
        }
        private static string Request(Pawn_PathFollower follower)
        {
            object request = Field(follower, "curPathRequest");
            return request == null ? "none" : "start=" + Property(request, "Start") + "/target=" + Property(request, "Target")
                + "/mode=" + Property(request, "EndMode") + "/found=" + Property(request, "Found")
                + "/customizer=" + Field(request, "customizer")?.GetType().FullName;
        }
        private static string Nodes(Pawn_PathFollower follower)
        {
            var path = follower.curPath;
            return path == null ? "none" : string.Join(";", path.PeekNextCells(6));
        }
        private static string Route(Pawn pawn)
        {
            if (pending == null || tryPending == null) return "readerUnavailable";
            object[] args = { pawn, null };
            if (!(bool)tryPending.Invoke(pending, args)) return "none";
            object route = args[1];
            return string.Join("/", new[] { "Origin", "Destination", "TargetFloor", "Ladder", "Target", "Mode", "WaitSince" }
                .Select(name => name + "=" + Field(route, name)));
        }
        private static string Describe(Thing thing) => thing == null ? "null" : thing.ThingID + "/" + thing.LabelShort
            + "/f=" + floorOf(thing) + "/p=" + thing.Position;
        private static string Flight(Func<Pawn, bool> reader, Pawn pawn) => reader == null ? "readerUnavailable" : reader(pawn).ToString();
        private static string Owners(Type type, string method)
        {
            var target = AccessTools.Method(type, method);
            return "owners " + type.Name + "." + method + "=" + string.Join(",", Harmony.GetPatchInfo(target)?.Owners ?? Enumerable.Empty<string>());
        }
    }
}
