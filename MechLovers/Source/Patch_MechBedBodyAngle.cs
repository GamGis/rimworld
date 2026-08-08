using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    // 충전 침대에 누운 메카를 침대 방향에 맞춰 그린다.
    //
    // [무엇이 문제였나]
    //   메카가 눕기는 하는데 침대와 나란하지 않고 가로로 누웠다.
    //   `PawnRenderer.BodyAngle` 이 침대 방향을 쓰는 분기를 humanlike 로 막고 있다.
    //
    //     Building_Bed building_Bed = pawn.CurrentBed();
    //     if (building_Bed != null && pawn.RaceProps.Humanlike)   // <- 메카는 여기서 탈락
    //     {
    //         Rot4 rotation = building_Bed.Rotation;
    //         rotation.AsInt += 2;
    //         return rotation.AsAngle;
    //     }
    //
    //   메카는 이 게이트를 통과하지 못해 아래쪽 바닥 눕기 각도로 떨어진다.
    //   `RestUtility.CanUseBedEver`, `ChildcareUtility.CanFeed` 와 같은 종류의 humanlike 관문이다.
    //
    // [어떻게 여는가]
    //   바닐라와 똑같은 계산을 그대로 돌려준다. 값을 새로 만들지 않는다.
    //   대상은 우리 충전 침대에 누운 메카뿐이다. 다른 침대나 다른 폰은 건드리지 않는다.
    //   `CurrentBed()` 는 폰이 그 수면 칸에 정확히 서 있어야 침대를 돌려주므로,
    //   그것이 null 이 아니라는 사실 자체가 "제대로 누워 있다"는 확인이 된다.
    public static class Patch_PawnRenderer_BodyAngle_MechInBed
    {
        public static void TryInstall(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(PawnRenderer), nameof(PawnRenderer.BodyAngle)),
                postfix: new HarmonyMethod(
                    typeof(Patch_PawnRenderer_BodyAngle_MechInBed),
                    nameof(Postfix)));
        }

        public static void Postfix(Pawn ___pawn, ref float __result)
        {
            if (___pawn == null || !___pawn.RaceProps.IsMechanoid)
            {
                return;
            }

            // 서 있으면 바닐라가 이미 0 을 돌려줬다. 건드릴 이유가 없다.
            if (___pawn.GetPosture() == PawnPosture.Standing)
            {
                return;
            }

            if (!(___pawn.CurrentBed() is Building_ChargingBed bed))
            {
                return;
            }

            Rot4 rotation = bed.Rotation;
            rotation.AsInt += 2;
            __result = rotation.AsAngle;
        }
    }
}
