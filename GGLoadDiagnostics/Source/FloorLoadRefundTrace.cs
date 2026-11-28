using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace GGLoadDiagnostics.FloorTrace
{
    [StaticConstructorOnStartup]
    internal static class Bootstrap
    {
        static Bootstrap() { FloorLoadRefundTrace.Install(); }
    }

    // Observation only: no floor scopes, gameplay writes, replacement decisions,
    // transpilers, tick work or serialized state. Every hook retains the original.
    internal static class FloorLoadRefundTrace
    {
        internal const int DetailLimit = 64;
        private const string Owner = "GG.LoadDiagnostics.FloorTrace";
        private const string Tag = "[GG FloorLoadTrace] ";
        [ThreadStatic] private static Session session;
        [ThreadStatic] private static Attempt attempt;
        private static Func<Thing, int> floorOf;
        private static Func<Map, int> contextAt;
        private static bool warned;

        internal sealed class Session
        {
            internal Session Previous;
            internal Map Map;
            internal int Attempts, Refunds, Detailed, FailedAttempts;
        }
        internal sealed class Attempt
        {
            internal Attempt Previous;
            internal Building Building;
            internal Map Map;
            internal int SavedFloor, EntryContext, ReadContext;
            internal IntVec3 Cell;
            internal List<Thing> Read;
            internal string Decision = "no true SpawningWipes decision observed (check pawn/out-of-bounds/other caller)";
        }

        internal static void Install()
        {
            if (!ModsConfig.IsActive("moont.dd.logicalfloors")) return;
            var harmony = new Harmony(Owner);
            var targets = new List<MethodBase>();
            try
            {
                Type floors = AccessTools.TypeByName("LogicalFloors.Floors");
                Type context = AccessTools.TypeByName("LogicalFloors.FloorContext");
                floorOf = Bind<Thing>(floors, "Of");
                contextAt = Bind<Map>(context, "At");
                MethodInfo mapLoad = AccessTools.DeclaredMethod(typeof(Map), "FinalizeLoading", Type.EmptyTypes);
                MethodInfo spawn = AccessTools.DeclaredMethod(typeof(GenSpawn), "SpawnBuildingAsPossible", new[] { typeof(Building), typeof(Map), typeof(bool) });
                MethodInfo read = AccessTools.DeclaredMethod(typeof(GridsUtility), "GetThingList", new[] { typeof(IntVec3), typeof(Map) });
                MethodInfo wipe = AccessTools.DeclaredMethod(typeof(GenSpawn), "SpawningWipes", new[] { typeof(BuildableDef), typeof(BuildableDef), typeof(bool) });
                MethodInfo refund = AccessTools.DeclaredMethod(typeof(GenSpawn), "Refund", new[] { typeof(Thing), typeof(Map), typeof(CellRect), typeof(bool), typeof(bool) });
                targets.AddRange(new[] { mapLoad, spawn, read, wipe, refund });
                if (targets.Any(t => t == null) || read.ReturnType != typeof(List<Thing>) || wipe.ReturnType != typeof(bool)
                    || mapLoad.ReturnType != typeof(void) || spawn.ReturnType != typeof(void) || refund.ReturnType != typeof(void))
                    throw new NotSupportedException("Native load/refund API changed.");
                if (Harmony.GetPatchInfo(spawn)?.Owners.Contains(Owner) == true) return;
                harmony.Patch(mapLoad, prefix: Hook(nameof(BeginLoad), Priority.First), finalizer: Hook(nameof(EndLoad), Priority.Last));
                harmony.Patch(spawn, prefix: Hook(nameof(BeginAttempt), Priority.First), finalizer: Hook(nameof(EndAttempt), Priority.Last));
                harmony.Patch(read, postfix: Hook(nameof(ObserveRead), Priority.Last));
                harmony.Patch(wipe, postfix: Hook(nameof(ObserveWipe), Priority.Last));
                harmony.Patch(refund, prefix: Hook(nameof(ObserveRefund), Priority.First));
                Log.Message(Tag + "installed; observation only; upper-building load refunds; details limited to " + DetailLimit + " per map/load.");
                foreach (var target in targets)
                    Log.Message(Tag + "owners " + target.DeclaringType.FullName + "." + target.Name + ": "
                        + string.Join(",", Harmony.GetPatchInfo(target)?.Owners ?? Enumerable.Empty<string>()));
            }
            catch (Exception error)
            {
                foreach (var target in targets.Where(t => t != null)) harmony.Unpatch(target, HarmonyPatchType.All, Owner);
                Warn(error);
            }
        }

        private static Func<T, int> Bind<T>(Type type, string name)
        {
            MethodInfo method = type == null ? null : AccessTools.DeclaredMethod(type, name, new[] { typeof(T) });
            if (method == null || !method.IsStatic || method.ReturnType != typeof(int))
                throw new NotSupportedException("Optional floor API changed: " + name);
            return (Func<T, int>)Delegate.CreateDelegate(typeof(Func<T, int>), method);
        }
        private static HarmonyMethod Hook(string name, int priority)
            => new HarmonyMethod(typeof(FloorLoadRefundTrace), name) { priority = priority };
        private static void Warn(Exception error)
        {
            if (warned) return;
            warned = true;
            try { Log.Warning(Tag + "observer unavailable; original behavior retained: " + error); } catch { }
        }
        private static void Observe(Action action)
        {
            try { action(); } catch (Exception error) { Warn(error); }
        }
        internal static void BeginLoad(Map __instance, out Session __state)
        {
            __state = new Session { Previous = session, Map = __instance };
            session = __state;
        }
        internal static Exception EndLoad(Exception __exception, Session __state)
        {
            if (__state == null) return __exception;
            session = __state.Previous;
            Observe(() => Log.Message(Tag + "summary map=" + __state.Map.uniqueID + " upperAttempts=" + __state.Attempts
                + " refunds=" + __state.Refunds + " detailed=" + __state.Detailed + " nativeAttemptErrors=" + __state.FailedAttempts
                + " nativeLoadError=" + (__exception?.GetType().FullName ?? "none")));
            return __exception;
        }
        internal static void BeginAttempt(Building __0, Map __1, bool __2, out Attempt __state)
        {
            __state = null;
            Attempt state = null;
            Attempt previous = attempt;
            // A nested unrelated spawn must not inherit the outer diagnostic subject.
            if (previous != null) { state = new Attempt { Previous = previous }; attempt = null; }
            Observe(() =>
            {
                if (!__2 || session == null || !ReferenceEquals(session.Map, __1)) return;
                int floor = floorOf(__0);
                if (floor != 1 && floor != 2) return;
                state = new Attempt { Previous = previous, Building = __0, Map = __1, SavedFloor = floor, EntryContext = contextAt(__1) };
                session.Attempts++;
                attempt = state;
            });
            __state = state;
        }
        internal static Exception EndAttempt(Exception __exception, Attempt __state)
        {
            if (__state == null) return __exception;
            attempt = __state.Previous;
            if (__exception != null && __state.Building != null && session != null) session.FailedAttempts++;
            return __exception;
        }
        internal static void ObserveRead(IntVec3 __0, Map __1, List<Thing> __result)
        {
            if (attempt == null || !ReferenceEquals(attempt.Map, __1)) return;
            Observe(() => { attempt.Cell = __0; attempt.Read = __result; attempt.ReadContext = contextAt(__1); });
        }
        internal static void ObserveWipe(BuildableDef __0, BuildableDef __1, bool __result)
        {
            if (attempt == null || !__result) return;
            attempt.Decision = "SpawningWipes=true new=" + __0?.defName + " old=" + __1?.defName;
        }
        internal static void ObserveRefund(Thing __0, Map __1)
        {
            if (attempt == null || session == null || !ReferenceEquals(attempt.Map, __1)) return;
            Observe(() =>
            {
                session.Refunds++;
                if (session.Detailed >= DetailLimit) return;
                session.Detailed++;
                Attempt frame = attempt;
                string occupants = frame.Read == null ? "(no grid read observed)" : string.Join(";", frame.Read.Take(12).Select(Describe));
                string stack = new StackTrace(1, false).ToString();
                stack = string.Join("\n", stack.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(18));
                Log.Message(Tag + "REFUND map=" + __1.uniqueID + " subject=" + Describe(__0)
                    + " attempting=" + Describe(frame.Building) + " savedFloor=" + frame.SavedFloor
                    + " entryContext=" + frame.EntryContext + " refundContext=" + contextAt(__1)
                    + " lastReadCell=" + frame.Cell + " readContext=" + frame.ReadContext
                    + " decision=" + frame.Decision + " occupants=[" + occupants + "]\n" + stack);
            });
        }
        private static string Describe(Thing thing)
            => thing == null ? "null" : thing.ThingID + "/" + thing.def?.defName + "/floor=" + floorOf(thing)
                + "/pos=" + thing.Position + "/spawned=" + thing.Spawned + "/destroyed=" + thing.Destroyed;
    }
}
