using HarmonyLib;
using RimWorld;
using Verse;

namespace HaremBed.Patches
{
    /// <summary>
    /// ThoughtWorker 패치 모음 — "혼자 잠" + "침대 공유" 무드 보정.
    /// 
    /// 틱 비용: ThoughtWorker는 매 틱이 아니라 SituationalThoughtInterval
    /// (150틱 간격)에 호출됨. 그 안에서도 O(1) 체크만.
    /// </summary>

    // === "혼자 잠" 디버프 억제 ===
    [StaticConstructorOnStartup]
    internal static class Patch_SleptAlone_Init
    {
        static Patch_SleptAlone_Init()
        {
            var harmony = new Harmony(HaremBedMod.HarmonyId + ".SleptAlone");
            var type = AccessTools.TypeByName("RimWorld.ThoughtWorker_WantToSleepWithSpouseOrLover");
            if (type == null) return;
            var target = AccessTools.Method(type, "CurrentStateInternal");
            if (target == null) return;
            harmony.Patch(target, postfix: new HarmonyMethod(
                AccessTools.Method(typeof(SleptAloneHook), nameof(SleptAloneHook.Postfix))));
        }
    }

    public static class SleptAloneHook
    {
        public static void Postfix(Pawn p, ref ThoughtState __result)
        {
            if (!__result.Active) return;

            var bed = p?.CurrentBed();
            if (bed == null) return;

            var group = HaremBedUtil.GetGroup(bed);
            if (group != null && group.HasPartnerLyingInGroup(p))
                __result = ThoughtState.Inactive;
        }
    }

    // === "침대 공유" 부정 무드 억제 ===
    [StaticConstructorOnStartup]
    internal static class Patch_SharedBed_Init
    {
        static Patch_SharedBed_Init()
        {
            var harmony = new Harmony(HaremBedMod.HarmonyId + ".SharedBed");
            var type = AccessTools.TypeByName("RimWorld.ThoughtWorker_SharedBed");
            if (type == null) return;
            var target = AccessTools.Method(type, "CurrentStateInternal");
            if (target == null) return;
            harmony.Patch(target, postfix: new HarmonyMethod(
                AccessTools.Method(typeof(SharedBedHook), nameof(SharedBedHook.Postfix))));
        }
    }

    public static class SharedBedHook
    {
        public static void Postfix(Pawn p, ref ThoughtState __result)
        {
            if (!__result.Active) return;

            var bed = p?.CurrentBed();
            if (bed == null) return;

            if (HaremBedUtil.GetGroup(bed) != null)
                __result = ThoughtState.Inactive;
        }
    }

    // === GotSomeLovin 무드 그룹 확산 ===
    [HarmonyPatch]
    public static class Patch_LovinThought
    {
        [System.ThreadStatic]
        private static bool _spreading;

        static System.Reflection.MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(MemoryThoughtHandler),
                nameof(MemoryThoughtHandler.TryGainMemory),
                new[] { typeof(Thought_Memory), typeof(Pawn) });
        }

        static void Postfix(MemoryThoughtHandler __instance, Thought_Memory newThought, Pawn otherPawn)
        {
            if (_spreading) return;
            if (newThought?.def != ThoughtDefOf.GotSomeLovin) return;

            var receiver = __instance.pawn;
            var bed = receiver?.CurrentBed();
            if (bed == null) return;

            var group = HaremBedUtil.GetGroup(bed);
            if (group == null) return;

            _spreading = true;
            try
            {
                var partners = group.GetPartnersLyingInGroup(receiver);
                for (int i = 0; i < partners.Count; i++)
                {
                    if (partners[i] == otherPawn) continue;
                    // GotSomeLovin 무드
                    var t = (Thought_Memory)ThoughtMaker.MakeThought(ThoughtDefOf.GotSomeLovin);
                    partners[i].needs?.mood?.thoughts?.memories?.TryGainMemory(t, receiver);
                }

                // 하트 이펙트 + RomanceOnTheRim 연애 욕구
                GroupLovinUtil.ApplyGroupLovinEffects(receiver, otherPawn, group);
            }
            finally { _spreading = false; }
        }
    }
}
