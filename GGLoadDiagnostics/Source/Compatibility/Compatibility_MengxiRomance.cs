using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    [StaticConstructorOnStartup]
    internal static class MengxiRomanceBootstrap
    {
        static MengxiRomanceBootstrap() { MengxiRomanceCompatibility.Install(); }
    }

    // One policy owner for all original Mengxi romance/marriage callers. Change
    // only its extra rejection, never the native eligibility/chance or relations.
    internal static class MengxiRomanceCompatibility
    {
        private const string Owner = "GG.SpeciesDiversity.MengxiRomance";
        private static Func<Pawn, bool> soulLinked;
        private static bool warned;

        internal static void Install()
        {
            if (!ModsConfig.IdeologyActive || !ModsConfig.IsActive("pumpkin.mengximagic")) return;
            var harmony = new Harmony(Owner);
            MethodInfo target = null;
            try
            {
                Type utility = AccessTools.TypeByName("MengxiMagic.MengxiUtility");
                target = utility == null ? null : AccessTools.DeclaredMethod(utility,
                    "IsBlockedPureLoveRomance", new[] { typeof(Pawn), typeof(Pawn) });
                MethodInfo linked = utility == null ? null : AccessTools.DeclaredMethod(utility,
                    "IsPureLoveLinked", new[] { typeof(Pawn) });
                if (target == null || !target.IsStatic || target.ReturnType != typeof(bool)
                    || linked == null || !linked.IsStatic || linked.ReturnType != typeof(bool))
                    throw new NotSupportedException("Optional Mengxi romance API changed.");
                if (Harmony.GetPatchInfo(target)?.Owners.Contains(Owner) == true) return;
                soulLinked = (Func<Pawn, bool>)Delegate.CreateDelegate(typeof(Func<Pawn, bool>), linked);
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(MengxiRomanceCompatibility), nameof(RespectIdeology)));
                Log.Message("[RimNeighbors] Mengxi extra romance restriction now respects both pawns' ideology relationship limits.");
            }
            catch (Exception error)
            {
                if (target != null) harmony.Unpatch(target, HarmonyPatchType.All, Owner);
                Log.Warning("[RimNeighbors] Mengxi romance compatibility skipped: " + error);
            }
        }

        internal static void RespectIdeology(Pawn __0, Pawn __1, ref bool __result)
        {
            if (!__result || !ModsConfig.IdeologyActive || __0 == null || __1 == null || __0 == __1) return;
            try
            {
                // Existing pairs do not add another relationship (e.g. a proposal).
                bool existing = LovePartnerRelationUtility.LovePartnerRelationExists(__0, __1);
                if (AllowsPair(__0, existing) && AllowsPair(__1, existing)) __result = false;
            }
            catch (Exception error)
            {
                // Missing/incomplete optional or pawn data retains Mengxi's rejection.
                if (warned) return;
                warned = true;
                Log.Warning("[RimNeighbors] Mengxi ideology check unavailable; original restriction retained: " + error);
            }
        }

        private static bool AllowsPair(Pawn pawn, bool existing)
        {
            if (pawn.Ideo == null || pawn.relations == null) return false;
            var relations = pawn.GetLoveRelations(includeDead: false);
            if (relations == null) return false;
            HistoryEventDef relationCount = existing ? pawn.GetHistoryEventLoveRelationCount()
                : pawn.GetHistoryEventForLoveRelationCountPlusOne();
            // A soul link can exist without a formal Lover/Fiance/Spouse relation.
            // Do not treat that exclusive partner as a free slot in a monogamous ideo.
            if (relations.Count == 0 && soulLinked(pawn)) relationCount = HistoryEventDefOf.GotMarried_SpouseCount_Two;
            return relationCount != null && new HistoryEvent(relationCount, pawn.Named(HistoryEventArgsNames.Doer)).DoerWillingToDo();
        }
    }
}
