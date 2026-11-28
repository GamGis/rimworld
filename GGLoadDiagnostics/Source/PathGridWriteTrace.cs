using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GGLoadDiagnostics.FloorTrace
{
    [StaticConstructorOnStartup]
    internal static class PathGridWriteBootstrap
    {
        static PathGridWriteBootstrap() { PathGridWriteTrace.Install(); }
    }

    // Trace existing writes, not a repair. No floor scopes, recomputation, array stores,
    // path requests, pawn scans or save data. Weak owners are discovered by object identity.
    internal static class PathGridWriteTrace
    {
        private const string OwnerId = "GG.LoadDiagnostics.PathGridWriteTrace", Tag = "[GG PathGridWrite] ";
        private static readonly ConditionalWeakTable<PathGrid, GridOwner> owners = new ConditionalWeakTable<PathGrid, GridOwner>();
        private static readonly ConditionalWeakTable<Map, PathGridWriteBudget> budgets = new ConditionalWeakTable<Map, PathGridWriteBudget>();
        private static Func<Map, int> contextAt;
        private static Func<Thing, int> floorOf;
        private static Func<Map, int, string, Pathing> pathings;
        private static Func<Map, int, string, EdificeGrid> edifices;
        private static Func<Map, int, string, ThingGrid> things;
        private static IEnumerable<int> configuredFloors;
        private static Func<PathGrid, int, int?> readStored;
        [ThreadStatic] private static WriteFrame current;
        [ThreadStatic] private static bool emitting;
        private static bool warned;

        private sealed class GridOwner { internal Map Map; internal int Floor; }
        internal sealed class WriteFrame
        {
            internal WriteFrame Previous;
            internal PathGrid Grid;
            internal Map Map;
            internal IntVec3 Cell;
            internal int Floor, Before, EntryContext, Calculations, Calculated, CalculationContext;
            internal Building Wall;
            internal string Boundary;
        }

        internal static void Install()
        {
            if (!ModsConfig.IsActive("moont.dd.logicalfloors")) return;
            var harmony = new Harmony(OwnerId);
            var targets = new List<MethodBase>();
            try
            {
                BindOptional();
                MethodInfo recalc = AccessTools.DeclaredMethod(typeof(PathGrid), "RecalculatePerceivedPathCostAt", new[] { typeof(IntVec3), typeof(bool).MakeByRefType() });
                MethodInfo direct = AccessTools.DeclaredMethod(typeof(PathGrid), "RecalcuateCellDirect", new[] { typeof(IntVec3) });
                MethodInfo calculation = AccessTools.DeclaredMethod(typeof(PathGrid), "CalculatedCostAt", new[] { typeof(IntVec3), typeof(bool), typeof(IntVec3), typeof(int?) });
                targets.AddRange(new[] { recalc, direct, calculation });
                if (targets.Any(m => m == null) || recalc.ReturnType != typeof(void) || direct.ReturnType != typeof(bool) || calculation.ReturnType != typeof(int))
                    throw new NotSupportedException("Native path-grid write API changed.");
                if (Harmony.GetPatchInfo(recalc)?.Owners.Contains(OwnerId) == true) return;
                foreach (MethodInfo target in new[] { recalc, direct })
                    harmony.Patch(target, prefix: Hook(nameof(BeginWrite), Priority.First), finalizer: Hook(nameof(EndWrite), Priority.Last));
                harmony.Patch(calculation, postfix: Hook(nameof(ObserveCalculation), Priority.Last));
                Log.Message(Tag + "installed; passive normal-grid writes, direct and deferred flush paths; wall/passable anomalies only; max24 unique records per map. No repair or recomputation.");
            }
            catch (Exception error)
            {
                foreach (var target in targets.Where(m => m != null)) harmony.Unpatch(target, HarmonyPatchType.All, OwnerId);
                Warn(error);
            }
        }

        private static void BindOptional()
        {
            Type floors = AccessTools.TypeByName("LogicalFloors.Floors");
            Type context = AccessTools.TypeByName("LogicalFloors.FloorContext");
            Type navigation = AccessTools.TypeByName("LogicalFloors.FloorNavigation");
            contextAt = Bind<Func<Map, int>>(AccessTools.DeclaredMethod(context, "At", new[] { typeof(Map) }));
            floorOf = Bind<Func<Thing, int>>(AccessTools.DeclaredMethod(floors, "Of", new[] { typeof(Thing) }));
            configuredFloors = AccessTools.Field(floors, "Made")?.GetValue(null) as IEnumerable<int>;
            MethodInfo manager = navigation?.GetMethods(BindingFlags.Static | BindingFlags.Public)
                .SingleOrDefault(m => m.Name == "Manager" && m.IsGenericMethodDefinition
                    && m.GetGenericArguments().Length == 1 && m.GetParameters().Select(p => p.ParameterType)
                        .SequenceEqual(new[] { typeof(Map), typeof(int), typeof(string) }));
            if (configuredFloors == null || manager == null) throw new NotSupportedException("Optional read-only floor catalog/manager unavailable.");
            pathings = Bind<Func<Map, int, string, Pathing>>(manager.MakeGenericMethod(typeof(Pathing)));
            edifices = Bind<Func<Map, int, string, EdificeGrid>>(manager.MakeGenericMethod(typeof(EdificeGrid)));
            things = Bind<Func<Map, int, string, ThingGrid>>(manager.MakeGenericMethod(typeof(ThingGrid)));
            readStored = BuildStoredReader();
        }
        private static Func<PathGrid, int, int?> BuildStoredReader()
        {
            // NativeArray moved assemblies in1.7. Bind its real runtime value type
            // without a compile-time Unity1.6 array reference or reflective per-cell reads.
            MethodInfo getter = AccessTools.PropertyGetter(typeof(PathGrid), "Grid_Unsafe");
            if (getter == null) throw new NotSupportedException("Stored grid reader unavailable.");
            var grid = Expression.Parameter(typeof(PathGrid), "grid");
            var index = Expression.Parameter(typeof(int), "index");
            var buffer = Expression.Variable(getter.ReturnType, "buffer");
            PropertyInfo item = getter.ReturnType.GetProperty("Item", new[] { typeof(int) });
            if (item?.PropertyType != typeof(int)) throw new NotSupportedException("Stored grid element type changed.");
            var valid = Expression.AndAlso(Expression.Property(buffer, "IsCreated"),
                Expression.AndAlso(Expression.GreaterThanOrEqual(index, Expression.Constant(0)),
                    Expression.LessThan(index, Expression.Property(buffer, "Length"))));
            var body = Expression.Block(new[] { buffer }, Expression.Assign(buffer, Expression.Call(grid, getter)),
                Expression.Condition(valid, Expression.Convert(Expression.MakeIndex(buffer, item, new[] { index }), typeof(int?)), Expression.Constant(null, typeof(int?))));
            return Expression.Lambda<Func<PathGrid, int, int?>>(body, grid, index).Compile();
        }
        private static T Bind<T>(MethodInfo method) where T : class
        {
            if (method == null || !method.IsStatic) throw new NotSupportedException("Optional path-grid observer reader unavailable.");
            return (T)(object)Delegate.CreateDelegate(typeof(T), method);
        }
        private static HarmonyMethod Hook(string name, int priority) => new HarmonyMethod(typeof(PathGridWriteTrace), name) { priority = priority };
        private static void Warn(Exception error)
        {
            if (warned) return;
            warned = true;
            try { Log.Warning(Tag + "observer unavailable; native behavior retained: " + error); } catch { }
        }
        private static GridOwner ResolveOwner(PathGrid grid)
        {
            // Once per existing normal-grid object. Only manager identities are compared;
            // absent layers are not created and the current scope is never changed.
            foreach (int floor in configuredFloors)
                if (ReferenceEquals(pathings(grid.map, floor, "pathing")?.Normal?.pathGrid, grid))
                    return new GridOwner { Map = grid.map, Floor = floor };
            return null;
        }

        internal static void BeginWrite(PathGrid __instance, IntVec3 __0, MethodBase __originalMethod, out WriteFrame __state)
        {
            __state = null;
            try
            {
                if (emitting || __instance?.map == null || __instance.def?.defName != "Normal" || !__0.InBounds(__instance.map)) return;
                // The public recalc calls direct recalc on the same cell. One frame owns
                // both; distinct nested cell/grid writes still get their own restored frame.
                if (current != null && ReferenceEquals(current.Grid, __instance) && current.Cell == __0) return;
                if (!owners.TryGetValue(__instance, out var owner))
                {
                    owner = ResolveOwner(__instance);
                    if (owner == null) return; // A partially constructed grid can be discovered on a later write.
                    owner = owners.GetValue(__instance, _ => owner);
                }
                var budget = budgets.GetValue(owner.Map, _ => new PathGridWriteBudget());
                if (budget.Full) return;
                Building wall = edifices(owner.Map, owner.Floor, "edificeGrid")?[__0];
                if (!IsWall(wall)) return;
                int index = owner.Map.cellIndices.CellToIndex(__0);
                int? before = readStored(__instance, index);
                if (!before.HasValue) return;
                var frame = new WriteFrame { Previous = current, Grid = __instance, Map = owner.Map, Floor = owner.Floor,
                    Cell = __0, Wall = wall, Before = before.Value, EntryContext = contextAt(owner.Map),
                    CalculationContext = int.MinValue, Boundary = __originalMethod.Name };
                current = frame;
                __state = frame;
            }
            catch (Exception error) { Warn(error); }
        }

        internal static void ObserveCalculation(PathGrid __instance, IntVec3 __0, int __result)
        {
            var frame = current;
            if (frame == null || !ReferenceEquals(frame.Grid, __instance) || frame.Cell != __0) return;
            try
            {
                frame.Calculations++;
                frame.Calculated = __result;
                frame.CalculationContext = contextAt(frame.Map);
            }
            catch (Exception error) { Warn(error); }
        }

        internal static Exception EndWrite(Exception __exception, WriteFrame __state)
        {
            if (__state == null) return __exception;
            current = __state.Previous;
            bool previousEmitting = emitting;
            emitting = true;
            try
            {
                var frame = __state;
                int index = frame.Map.cellIndices.CellToIndex(frame.Cell);
                int? stored = readStored(frame.Grid, index);
                if (!stored.HasValue) return __exception;
                int after = stored.Value;
                Building now = edifices(frame.Map, frame.Floor, "edificeGrid")?[frame.Cell];
                string kind = PathGridWriteBudget.Classify(frame.Before, after, frame.Calculations > 0,
                    ReferenceEquals(now, frame.Wall) && IsWall(now) && now.Spawned);
                if (kind == null) return __exception;
                var budget = budgets.GetValue(frame.Map, _ => new PathGridWriteBudget());
                string key = frame.Floor + ":" + index + ":" + RuntimeHelpers.GetHashCode(frame.Grid) + ":" + kind
                    + ":" + after + ":" + frame.EntryContext + ":" + frame.CalculationContext;
                if (!budget.Take(key)) return __exception;
                Log.Message(Tag + kind + " tick=" + Find.TickManager.TicksGame + " detail=" + budget.Count + "/" + PathGridWriteBudget.Limit
                    + " map=" + frame.Map.uniqueID + " grid=" + RuntimeHelpers.GetHashCode(frame.Grid) + " worker=" + frame.Grid.GetType().FullName
                    + " ownerFloor=" + frame.Floor + " cell=" + frame.Cell + " before=" + frame.Before + " after=" + after
                    + " entryContext=" + frame.EntryContext + " calculationPostContext=" + frame.CalculationContext + " endContext=" + contextAt(frame.Map)
                    + " calculatedCalls=" + frame.Calculations + " calculatedResult=" + (frame.Calculations == 0 ? "unobserved" : frame.Calculated.ToString())
                    + " boundary=" + frame.Boundary + " wall=" + Describe(now)
                    + " nativeError=" + (__exception?.GetType().FullName ?? "none")
                    + "\nownerOccupants=" + Occupants(frame.Map, frame.Floor, frame.Cell)
                    + "\ncalculationContextOccupants=" + (frame.Calculations == 0 ? "unobserved" : Occupants(frame.Map, frame.CalculationContext, frame.Cell))
                    + "\n" + PatchOwners()
                    + "\n" + string.Join("\n", new StackTrace(1, false).ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(36)));
            }
            catch (Exception error) { Warn(error); }
            finally { emitting = previousEmitting; }
            return __exception;
        }

        private static bool IsWall(Building building) => building != null && !(building is Building_Door) && building.def.passability == Traversability.Impassable;
        private static string Describe(Thing thing) => thing == null ? "null" : thing.ThingID + "/" + thing.def?.defName + "/f=" + floorOf(thing) + "/p=" + thing.Position;
        private static string Occupants(Map map, int floor, IntVec3 cell)
        {
            try
            {
                var grid = things(map, floor, "thingGrid");
                return grid == null ? "readerUnavailable" : string.Join(";", grid.ThingsListAt(cell).Take(12).Select(Describe));
            }
            catch (Exception error) { return "readError/" + error.GetType().Name; }
        }
        private static string PatchOwners()
        {
            var method = AccessTools.DeclaredMethod(typeof(PathGrid), "CalculatedCostAt", new[] { typeof(IntVec3), typeof(bool), typeof(IntVec3), typeof(int?) });
            return "CalculatedCostAt owners=" + string.Join(",", Harmony.GetPatchInfo(method)?.Owners ?? Enumerable.Empty<string>());
        }
    }
}
