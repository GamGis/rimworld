using System;
using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // 패치 5: 마스코트 죽음 대신 도주
    // ========================================================================
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_Pawn_Kill_MascotEscape
    {
        public static bool Prefix(Pawn __instance, DamageInfo? dinfo)
        {
            if (__instance == null || __instance.def == null) return true;

            CozyMascotRegistry.MascotInfo info = CozyMascotRegistry.GetInfo(__instance.def.defName);
            if (info == null) return true;

            if (__instance.Destroyed || !__instance.Spawned) return true;

            try
            {
                bool wasColony = __instance.Faction != null && __instance.Faction.IsPlayer;

                __instance.DeSpawn(DestroyMode.Vanish);

                if (!__instance.Destroyed)
                {
                    __instance.Destroy(DestroyMode.Vanish);
                }

                // 번역 키로 Letter 발송
                string displayName = info.DisplayName;
                string label = "Cozy_Escape_Label".Translate(displayName);
                string message;
                if (wasColony)
                {
                    message = "Cozy_Escape_Colony".Translate(displayName);
                }
                else
                {
                    message = "Cozy_Escape_Wild".Translate(displayName);
                }

                Find.LetterStack.ReceiveLetter(label, message, LetterDefOf.NeutralEvent);

                Log.Message($"[CozyCompanions] Mascot '{info.defName}' escaped instead of dying.");
            }
            catch (Exception e)
            {
                Log.Error($"[CozyCompanions] Mascot escape error: {e}");
                return true;
            }

            return false;
        }
    }
}
