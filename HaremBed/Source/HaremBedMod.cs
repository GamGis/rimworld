using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace HaremBed
{
    [StaticConstructorOnStartup]
    public static class HaremBedMod
    {
        public const string HarmonyId = "Gamgi.HaremBed";

        static HaremBedMod()
        {
            var harmony = new Harmony(HarmonyId);
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            Log.Message("[HaremBed] v5 Loaded — lovin recovery and configurable capacity.");
        }
    }

    /// <summary>
    /// 침대 Spawn 시 BedGroupManager에 dirty 알림.
    /// </summary>
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.SpawnSetup))]
    public static class Patch_Building_Bed_SpawnSetup
    {
        public static void Postfix(Building_Bed __instance)
        {
            HaremBedUtil.GetManager(__instance.Map)?.SetDirty();
        }
    }

    /// <summary>
    /// 침대 DeSpawn 시 BedGroupManager에 dirty 알림.
    /// DeSpawn 전에 Map 참조를 캐시해야 함 (DeSpawn 후 Map이 null).
    /// </summary>
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.DeSpawn))]
    public static class Patch_Building_Bed_DeSpawn
    {
        public static void Prefix(Building_Bed __instance, out Map __state)
        {
            __state = __instance.Map;
        }

        public static void Postfix(Map __state)
        {
            if (__state != null)
                HaremBedUtil.GetManager(__state)?.SetDirty();
        }
    }
}
