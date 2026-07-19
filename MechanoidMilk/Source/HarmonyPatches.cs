using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechanoidMilk
{
    [StaticConstructorOnStartup]
    public static class HarmonyPatches
    {
        static HarmonyPatches()
        {
            var harmony = new Harmony("gamgi.mechanoidmilk");
            harmony.PatchAll();
            Log.Message("[MechanoidMilk] Harmony patches applied.");
        }
    }

    /// <summary>
    /// Postfix on Pawn.GetInspectString to show milking status on registered mechanoids.
    /// Shows "Next milking: X.X days" or "Ready to milk" on the inspect panel.
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    public static class Patch_Pawn_GetInspectString
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, ref string __result)
        {
            if (__instance == null || __instance.Dead)
                return;

            if (!__instance.RaceProps.IsMechanoid)
                return;

            if (!MilkRegistry.IsMilkable(__instance.def))
                return;

            // Only show for player faction mechs
            if (__instance.Faction == null || !__instance.Faction.IsPlayer)
                return;

            // === 메카노이드 아기 모드 호환: 임신/출산 경험 없으면 정보 숨김 ===
            if (MechBabyCompat.IsMechBabyLoaded
                && MechanoidMilkSettings.requireMotherhood
                && !MechBabyCompat.HasMotherhood(__instance))
            {
                return;
            }

            MilkTracker tracker = MilkTracker.Get;
            if (tracker == null)
                return;

            MilkEntry entry = MilkRegistry.GetEntry(__instance.def);
            if (entry == null)
                return;

            StringBuilder sb = new StringBuilder(__result);

            if (tracker.CanBeMilked(__instance))
            {
                sb.AppendLine();
                sb.Append("MechMilk_ReadyToMilk".Translate());
            }
            else
            {
                float progress = tracker.GetMilkProgress(__instance);
                float daysRemaining = (1f - progress) * ((float)entry.EffectiveIntervalTicks / 60000f);

                sb.AppendLine();
                sb.Append("MechMilk_NextMilking".Translate(daysRemaining.ToString("F1")));
            }

            __result = sb.ToString();
        }
    }
}
