using System;
using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace GGLoadDiagnostics.Compatibility
{
    [StaticConstructorOnStartup]
    internal static class RatkinDrawScaleCacheBootstrap
    {
        static RatkinDrawScaleCacheBootstrap() { RatkinDrawScaleCacheCompatibility.Install(); }
    }

    // NewRatkin caches each pawn's gene draw scale in a plain static Dictionary and fills it from
    // PawnRenderNodeWorker_DrawScale.CanDrawNow. Waylith runs pawn pre-draw on worker threads, so a
    // frame that first shows several unseen ratkin (a trader caravan) writes to it concurrently,
    // corrupts it, and every later ratkin draw throws "Operations that change non-concurrent
    // collections must have exclusive access". Both cache entry points keep their exact logic but
    // run over a ConcurrentDictionary; the original dictionary is never touched again.
    internal static class RatkinDrawScaleCacheCompatibility
    {
        internal const string Owner = "GG.LoadDiagnostics.RatkinDrawScaleCache";
        private const string PackageId = "Solaris.RatkinRaceMod";

        private static readonly ConcurrentDictionary<Pawn, float> Cache = new ConcurrentDictionary<Pawn, float>();
        private static Func<Pawn, Gene, float> compute;

        internal static void Install()
        {
            if (!ModsConfig.IsActive(PackageId)) return;
            var harmony = new Harmony(Owner);
            MethodInfo get = null, recalculate = null;
            try
            {
                Type cacheType = AccessTools.TypeByName("NewRatkin.GeneDrawScaleCache");
                Type geneType = AccessTools.TypeByName("NewRatkin.Gene_DrawScale");
                if (cacheType == null || geneType == null) return;

                MethodInfo computeInfo = AccessTools.Method(geneType, "DrawScaleForPawn", new[] { typeof(Pawn), typeof(Gene) });
                get = AccessTools.Method(cacheType, "Get", new[] { typeof(Pawn) });
                recalculate = AccessTools.Method(cacheType, "Recalculate", new[] { typeof(Pawn), typeof(float).MakeByRefType() });
                if (computeInfo == null || !computeInfo.IsStatic || computeInfo.ReturnType != typeof(float)
                    || get == null || get.ReturnType != typeof(float)
                    || recalculate == null || recalculate.ReturnType != typeof(bool))
                    throw new NotSupportedException("Unexpected NewRatkin draw scale cache shape.");
                if (Harmony.GetPatchInfo(get)?.Owners.Contains(Owner) == true) return;

                compute = AccessTools.MethodDelegate<Func<Pawn, Gene, float>>(computeInfo);
                harmony.Patch(get, prefix: new HarmonyMethod(typeof(RatkinDrawScaleCacheCompatibility), nameof(GetPrefix)));
                harmony.Patch(recalculate, prefix: new HarmonyMethod(typeof(RatkinDrawScaleCacheCompatibility), nameof(RecalculatePrefix)));
            }
            catch (Exception exception)
            {
                if (get != null) harmony.Unpatch(get, HarmonyPatchType.All, Owner);
                if (recalculate != null) harmony.Unpatch(recalculate, HarmonyPatchType.All, Owner);
                Log.Warning("[GGLoadDiagnostics] Ratkin draw scale cache compatibility skipped: " + exception);
            }
        }

        internal static bool GetPrefix(Pawn pawn, ref float __result)
        {
            __result = pawn == null ? 1f : Cache.GetOrAdd(pawn, p => compute(p, null));
            return false;
        }

        internal static bool RecalculatePrefix(Pawn pawn, out float drawScale, ref bool __result)
        {
            if (pawn == null)
            {
                drawScale = 1f;
                __result = false;
                return false;
            }

            bool had = Cache.TryGetValue(pawn, out float previous);
            drawScale = compute(pawn, null);
            Cache[pawn] = drawScale;
            __result = had ? !Mathf.Approximately(previous, drawScale) : !Mathf.Approximately(drawScale, 1f);
            return false;
        }
    }
}
