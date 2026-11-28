using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace SpeciesDiversity
{
    [StaticConstructorOnStartup]
    internal static class PumpkinFloorLoadingBootstrap
    {
        static PumpkinFloorLoadingBootstrap() { PumpkinFloorLoadingCompatibility.Install(); }
    }

    // Pumpkin replaces native building loading in its prefix, before DDLF's native
    // prefix can run. Wrap that replacement using DDLF's OWN entry policy, including
    // its stair/conduit deferral, rather than copying its placement or floor logic.
    internal static class PumpkinFloorLoadingCompatibility
    {
        private const string Owner = "GG.SpeciesDiversity.PumpkinFloorLoading";
        private static Func<Thing, int> floorOf;
        private static Func<Building, Map, bool, EntryResult> enter;
        private delegate bool CanonicalEntry<TScope>(Building building, Map map, bool loading, out TScope scope)
            where TScope : class, IDisposable;
        internal sealed class EntryResult
        {
            internal IDisposable Scope;
            internal bool Allow;
        }

        internal static void Install()
        {
            if (!ModsConfig.IsActive("moont.dd.logicalfloors") || !ModsConfig.IsActive("pumpkin.pumpkinlibrary")) return;
            var harmony = new Harmony(Owner);
            MethodInfo replacement = null;
            try
            {
                var pumpkin = AccessTools.TypeByName("PumpkinLib.Flight.PumpkinFlightPatch_SpawnBuilding");
                var policy = AccessTools.TypeByName("LogicalFloors.BuildingLoadScope");
                var floors = AccessTools.TypeByName("LogicalFloors.Floors");
                replacement = pumpkin == null ? null : AccessTools.DeclaredMethod(pumpkin, "Prefix", new[] { typeof(Building), typeof(Map), typeof(bool) });
                MethodInfo canonical = policy == null ? null : AccessTools.GetDeclaredMethods(policy).SingleOrDefault(m => m.Name == "Prefix");
                MethodInfo of = floors == null ? null : AccessTools.DeclaredMethod(floors, "Of", new[] { typeof(Thing) });
                if (replacement == null || !replacement.IsStatic || replacement.ReturnType != typeof(bool)
                    || canonical == null || !canonical.IsStatic || canonical.ReturnType != typeof(bool)
                    || of == null || !of.IsStatic || of.ReturnType != typeof(int))
                    throw new NotSupportedException("Optional Pumpkin/DDLF load API changed.");
                var args = canonical.GetParameters();
                if (args.Length != 4 || args[0].ParameterType != typeof(Building) || args[1].ParameterType != typeof(Map)
                    || args[2].ParameterType != typeof(bool) || !args[3].IsOut || !args[3].ParameterType.IsByRef)
                    throw new NotSupportedException("DDLF load entry signature changed.");
                Type scope = args[3].ParameterType.GetElementType();
                if (!scope.IsClass || !typeof(IDisposable).IsAssignableFrom(scope))
                    throw new NotSupportedException("DDLF load scope changed.");
                if (Harmony.GetPatchInfo(replacement)?.Owners.Contains(Owner) == true) return;
                floorOf = (Func<Thing, int>)Delegate.CreateDelegate(typeof(Func<Thing, int>), of);
                // Close a typed bridge once at installation. A direct out delegate keeps
                // the acquired scope accessible even if canonical entry throws afterwards;
                // MethodInfo.Invoke per load would lose that out value on some runtimes.
                enter = (Func<Building, Map, bool, EntryResult>)AccessTools.DeclaredMethod(typeof(PumpkinFloorLoadingCompatibility), nameof(BindEntry))
                    .MakeGenericMethod(scope).Invoke(null, new object[] { canonical });
                harmony.Patch(replacement,
                    prefix: new HarmonyMethod(typeof(PumpkinFloorLoadingCompatibility), nameof(BeforeReplacement)),
                    finalizer: new HarmonyMethod(typeof(PumpkinFloorLoadingCompatibility), nameof(AfterReplacement)));
                Log.Message("[RimNeighbors] Pumpkin/DDLF saved-floor building loading compatibility installed.");
            }
            catch (Exception error)
            {
                if (replacement != null) harmony.Unpatch(replacement, HarmonyPatchType.All, Owner);
                Log.Warning("[RimNeighbors] Pumpkin/DDLF loading compatibility skipped: " + error);
            }
        }

        private static Func<Building, Map, bool, EntryResult> BindEntry<TScope>(MethodInfo method)
            where TScope : class, IDisposable
        {
            var canonical = (CanonicalEntry<TScope>)Delegate.CreateDelegate(typeof(CanonicalEntry<TScope>), method);
            return (building, map, loading) =>
            {
                TScope scope = null;
                try
                {
                    bool allow = canonical(building, map, loading, out scope);
                    return new EntryResult { Scope = scope, Allow = allow };
                }
                catch
                {
                    // Preserve the canonical exception, not a secondary cleanup failure.
                    try { scope?.Dispose(); } catch { }
                    throw;
                }
            };
        }

        internal static bool BeforeReplacement(Building __0, Map __1, bool __2, ref bool __result, out IDisposable __state)
        {
            __state = null;
            if (!__2 || floorOf(__0) == 0) return true; // Ground and ordinary runtime are untouched.
            EntryResult result = enter(__0, __1, __2);
            __state = result.Scope;
            if (result.Allow) return true; // Pumpkin retains its own high-flying pawn/placement policy.
            __result = false; // DDLF owns this deferred stair: skip Pumpkin AND the native placement.
            return false;
        }

        internal static Exception AfterReplacement(Exception __exception, IDisposable __state)
        {
            try { __state?.Dispose(); }
            catch (Exception cleanup) { return __exception ?? cleanup; }
            return __exception;
        }
    }
}
