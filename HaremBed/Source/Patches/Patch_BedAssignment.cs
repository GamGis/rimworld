using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    /// <summary>
    /// 그룹 침대 배정 관련 패치.
    /// 
    /// IsValidBedFor 패치 제거!
    /// 대신 RestUtility.FindBedFor나 GetRest에서만 개입.
    /// 
    /// 틱 비용: 잠잘 때 1회만 호출.
    /// </summary>
    [HarmonyPatch(typeof(JobGiver_GetRest), "TryGiveJob")]
    public static class Patch_GetRest
    {
        public static void Postfix(Pawn pawn, ref Job __result)
        {
            if (pawn == null || !pawn.RaceProps.Humanlike) return;

            // 바닐라가 잡을 줬으면 → 그대로
            if (__result != null) return;

            // 바닐라가 잡 안 줬음 → own bed가 그룹에 속하는데 꽉 찬 경우 대비
            if (pawn.Map == null) return;
            var ownBed = pawn.ownership?.OwnedBed;
            if (ownBed == null) return;

            var manager = HaremBedUtil.GetManager(pawn.Map);
            if (manager == null) return;

            var group = manager.GetGroup(ownBed);
            if (group == null) return;
            if (!group.IsMember(pawn)) return;

            var available = group.FindAvailableBed(pawn);
            if (available != null)
                __result = JobMaker.MakeJob(JobDefOf.LayDown, available);
        }
    }
}
