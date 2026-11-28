using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    [StaticConstructorOnStartup]
    internal static class LogicalFloorLightingBootstrap
    {
        static LogicalFloorLightingBootstrap()
        {
            LogicalFloorLightingCompatibility.Install();
        }
    }

    // A tightly nested initialization boundary, not a global null-map guard.
    // Keep the original power setter/disconnect/reconnect and all its non-light
    // signals. Map.FinalizeInit's later Thing.PostMapInit -> CompGlower refresh
    // owns the final lighting state; no new queue, saved state or tick loop.
    internal static class LogicalFloorLightingCompatibility
    {
        private const string HarmonyId = "GG.SpeciesDiversity.LogicalFloorLighting";
        private const string PackageId = "moont.dd.logicalfloors";

        internal sealed class InitializationFrame
        {
            internal Map Map;
            internal InitializationFrame Previous;
            internal int Deferred;
            internal string FirstThing;
            internal bool SawNullMap;
        }

        [ThreadStatic] private static InitializationFrame initialization;
        [ThreadStatic] private static PowerNetManager reconnecting;

        internal static void Install()
        {
            if (!ModsConfig.IsActive(PackageId)) return;
            var harmony = new Harmony(HarmonyId);
            MethodInfo mapInit = null, reconnect = null, lighting = null;
            try
            {
                Type type = AccessTools.TypeByName("LogicalFloors.FloorPowerUpdate");
                reconnect = type == null ? null : AccessTools.DeclaredMethod(type,
                    "ConnectionsOnOwnFloor", new[] { typeof(PowerNetManager) });
                mapInit = AccessTools.DeclaredMethod(typeof(Map), "FinalizeInit", Type.EmptyTypes);
                lighting = AccessTools.DeclaredMethod(typeof(CompGlower), "UpdateLit", new[] { typeof(Map) });
                if (reconnect == null || !reconnect.IsStatic || reconnect.ReturnType != typeof(void)
                    || mapInit == null || lighting == null || lighting.ReturnType != typeof(void))
                    throw new NotSupportedException("Unexpected Logical Floors lighting boundary API.");
                ValidateNativeRefreshOwner(mapInit);
                if (Harmony.GetPatchInfo(reconnect)?.Owners.Contains(HarmonyId) == true) return;
                harmony.Patch(mapInit,
                    prefix: Method(nameof(EnterInitialization)), finalizer: Method(nameof(LeaveInitialization)));
                harmony.Patch(reconnect,
                    prefix: Method(nameof(EnterReconnection)), finalizer: Method(nameof(LeaveReconnection)));
                harmony.Patch(lighting, prefix: Method(nameof(RunLightingNow)));
            }
            catch (Exception exception)
            {
                foreach (MethodInfo target in new[] { mapInit, reconnect, lighting })
                    if (target != null) harmony.Unpatch(target, HarmonyPatchType.All, HarmonyId);
                Log.Warning("[RimNeighbors] Logical Floors lighting compatibility skipped: " + exception);
            }
        }

        private static HarmonyMethod Method(string name)
        {
            return new HarmonyMethod(typeof(LogicalFloorLightingCompatibility), name);
        }

        private static void ValidateNativeRefreshOwner(MethodInfo mapInit)
        {
            MethodInfo powerUpdate = AccessTools.Method(typeof(PowerNetManager), "UpdatePowerNetsAndConnections_First");
            MethodInfo thingPostInit = AccessTools.Method(typeof(Thing), "PostMapInit");
            MethodInfo glowerPostInit = AccessTools.DeclaredMethod(typeof(CompGlower), "PostMapInit");
            MethodInfo refresh = AccessTools.DeclaredMethod(typeof(CompGlower), "RefreshGlower");
            MethodInfo update = AccessTools.DeclaredMethod(typeof(CompGlower), "UpdateLit", new[] { typeof(Map) });
            if (powerUpdate == null || thingPostInit == null || glowerPostInit == null || refresh == null || update == null)
                throw new NotSupportedException("Native late lighting refresh is unavailable.");
            var code = PatchProcessor.GetOriginalInstructions(mapInit);
            int powerAt = code.FindIndex(instruction => instruction.Calls(powerUpdate));
            int refreshAt = code.FindIndex(instruction => instruction.Calls(thingPostInit));
            if (powerAt < 0 || refreshAt <= powerAt
                || !PatchProcessor.GetOriginalInstructions(glowerPostInit).Any(instruction => instruction.Calls(refresh))
                || !PatchProcessor.GetOriginalInstructions(refresh).Any(instruction => instruction.Calls(update)))
                throw new NotSupportedException("Native lighting refresh order has changed.");
        }

        internal static void EnterInitialization(Map __instance, out InitializationFrame __state)
        {
            __state = new InitializationFrame { Map = __instance, Previous = initialization };
            initialization = __state;
        }

        internal static Exception LeaveInitialization(Exception __exception, InitializationFrame __state)
        {
            if (__state == null) return __exception;
            initialization = __state.Previous;
            if (__state.Deferred > 0)
            {
                string detail = "map=" + __state.Map.uniqueID + ", lights=" + __state.Deferred
                    + ", first=" + __state.FirstThing + ", null-map=" + __state.SawNullMap;
                if (__exception == null)
                    Log.Message("[RimNeighbors] Logical Floors reconnect lighting refreshed by native PostMapInit: " + detail);
                else
                    Log.Warning("[RimNeighbors] Map initialization failed after deferred reconnect lighting; original error retained: " + detail);
            }
            return __exception; // Never suppress an unrelated load/power/render failure.
        }

        internal static void EnterReconnection(PowerNetManager __0, out PowerNetManager __state)
        {
            __state = reconnecting;
            reconnecting = __0;
        }

        internal static Exception LeaveReconnection(Exception __exception, PowerNetManager __state)
        {
            reconnecting = __state;
            return __exception;
        }

        internal static bool RunLightingNow(CompGlower __instance, Map map)
        {
            InitializationFrame frame = initialization;
            if (frame == null || reconnecting == null || !ReferenceEquals(reconnecting.map, frame.Map)
                || (map != null && !ReferenceEquals(map, frame.Map))) return true;
            frame.Deferred++;
            if (frame.FirstThing == null) frame.FirstThing = __instance.parent?.ThingID ?? "(no parent)";
            frame.SawNullMap |= map == null;
            return false;
        }
    }
}
