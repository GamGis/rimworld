using HarmonyLib;
using RimWorld;
using Verse;

namespace HaremBed
{
    // ============================================================
    //  하렘 침대에서는 `침대 공유` 무드를 띄우지 않는다.
    //
    //  [왜]
    //  바닐라 `ThoughtWorker_SharedBed` 는 침대 소유자 중 연인이 아닌 사람이 하나라도 있으면
    //  "이 사람하고 같은 침대에서 자고 싶지는 않은데" 를 띄운다. 2인용 침대에 억지로 끼워
    //  재우는 상황을 벌하려는 장치다.
    //
    //  하렘 침대는 여러 명이 함께 자는 것이 목적이므로 그 전제가 맞지 않는다. 소유자를 늘릴수록
    //  전원이 벌점을 받아, 침대를 쓰는 행위 자체가 손해가 된다.
    //
    //  [무엇을 하는가]
    //  판정 자체를 바꾸지 않고, 그 폰이 소유한 침대가 하렘 침대일 때만 결과를 끈다.
    //  바닐라는 `p.ownership.OwnedBed` 하나만 보고 판정하므로(GetMostDislikedNonPartnerBedOwner),
    //  같은 침대를 보고 판단하면 어긋나지 않는다.
    //
    //  일반 침대에서는 종전 그대로 벌점이 뜬다. 설정에서 끄면 하렘 침대에서도 바닐라와 같아진다.
    // ============================================================
    [StaticConstructorOnStartup]
    internal static class Patch_SharedBedThought
    {
        static Patch_SharedBedThought()
        {
            var target = AccessTools.Method(
                typeof(ThoughtWorker_SharedBed), "CurrentStateInternal");

            if (target == null)
            {
                Log.Warning(
                    "[HaremBed] ThoughtWorker_SharedBed.CurrentStateInternal 을 찾지 못했다. "
                    + "침대 공유 무드는 바닐라 그대로 동작한다.");
                return;
            }

            new Harmony("GG.haremBed.sharedBedThought").Patch(
                target,
                postfix: new HarmonyMethod(
                    typeof(Patch_SharedBedThought), nameof(Postfix)));
        }

        public static void Postfix(Pawn p, ref ThoughtState __result)
        {
            if (!__result.Active) return;
            if (!HaremBedSettingsMod.SuppressSharedBedThought) return;

            Building_Bed bed = p?.ownership?.OwnedBed;
            if (bed == null) return;
            if (!Comp_HaremBed.IsHaremBed(bed)) return;

            __result = ThoughtState.Inactive;
        }
    }
}
