using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechBaby
{
    // 출산한 메카가 아기에게 젖을 먹일 수 있게 한다.
    //
    // [왜 필요한가]
    //   바닐라는 출산 시 산모에게 `HediffDefOf.Lactating` 을 붙이고, 그 hediff 가 있어야
    //   수유가 가능하다. MB 는 그 단계를 빼먹어 아기가 이유식만 먹을 수 있었다(사용자 제보).
    //   그런데 hediff 만 붙여서는 동작하지 않는다. 디컴파일로 확인한 관문이 두 개 더 있다.
    //
    // [관문 1] `ChildcareUtility.CanFeed` 가 `!mom.RaceProps.Humanlike` 이면
    //   `MomNotHumanLike` 로 막는다. 수유 경로에서 산모 쪽 Humanlike 검사는 여기 한 곳뿐이다.
    //   아기 쪽 검사는 아기가 사람이라 통과하고, `JobDriver_Breastfeed` 는 아기의 food need 만 본다.
    //
    // [관문 2] `HediffComp_Lactating.TryCharge` 가
    //       if (Pawn?.needs?.food != null) { ... }
    //   로 감싸여 있다. 메카는 food need 가 없으므로 젖이 영영 차지 않고,
    //   `CanBreastfeedNow` 가 계속 `MomNotEnoughMilk` 로 막힌다.
    //   그래서 메카는 식량 대신 자기 에너지를 쓰도록 대체 경로를 둔다.
    internal static class MechLactationUtil
    {
        // 젖을 가득 채우는 동안 최대 에너지의 10% 를 쓴다.
        // 바닐라가 산모의 영양을 소모하는 것과 같은 자리의 비용이다.
        public const float EnergyCostPerFullCharge = 0.10f;

        // 이 아래로는 젖을 만들지 않는다. 굶주린 산모의 젖이 마르는 바닐라 규칙과 같은 자리다.
        public const float MinEnergyFraction = 0.15f;

        // 식량 대신 에너지로 젖을 채워야 하는 폰인가.
        public static bool UsesEnergyForMilk(Pawn pawn)
        {
            return pawn != null
                && pawn.RaceProps.IsMechanoid
                && pawn.needs?.food == null
                && pawn.needs?.energy != null;
        }
    }

    // 관문 1: 메카 산모에게 걸린 Humanlike 게이트만 열어 준다.
    [HarmonyPatch(typeof(ChildcareUtility), nameof(ChildcareUtility.CanFeed))]
    public static class Patch_ChildcareUtility_CanFeed_Mech
    {
        public static void Postfix(
            Pawn mom,
            ref ChildcareUtility.BreastfeedFailReason? reason,
            ref bool __result)
        {
            if (__result) return;

            // Humanlike 때문에 막힌 경우에만 개입한다. 죽었거나 null 인 경우는 그대로 둔다.
            if (reason != ChildcareUtility.BreastfeedFailReason.MomNotHumanLike) return;

            if (!MechLactationUtil.UsesEnergyForMilk(mom)) return;
            if (mom.health?.hediffSet?.HasHediff(HediffDefOf.Lactating) != true) return;

            reason = null;
            __result = true;
        }
    }

    // 관문 2: 메카는 식량이 없으므로 에너지로 젖을 채운다.
    [HarmonyPatch(typeof(HediffComp_Lactating), nameof(HediffComp_Lactating.TryCharge))]
    public static class Patch_HediffCompLactating_TryCharge_Mech
    {
        private static readonly AccessTools.FieldRef<HediffComp_Chargeable, float> ChargeRef =
            AccessTools.FieldRefAccess<HediffComp_Chargeable, float>("charge");

        public static bool Prefix(HediffComp_Lactating __instance, float desiredChargeAmount)
        {
            Pawn pawn = __instance?.Pawn;
            if (!MechLactationUtil.UsesEnergyForMilk(pawn))
            {
                return true;   // 사람은 바닐라 경로 그대로
            }

            HediffCompProperties_Chargeable props = __instance.Props;
            if (props == null || props.fullChargeAmount <= 0f || desiredChargeAmount <= 0f)
            {
                return false;
            }

            Need energy = pawn.needs.energy;
            float minLevel = energy.MaxLevel * MechLactationUtil.MinEnergyFraction;
            float available = energy.CurLevel - minLevel;
            if (available <= 0f)
            {
                return false;   // 에너지가 바닥이면 젖을 만들지 않는다
            }

            float cost =
                desiredChargeAmount / props.fullChargeAmount
                * energy.MaxLevel
                * MechLactationUtil.EnergyCostPerFullCharge;
            if (cost <= 0f)
            {
                return false;
            }

            float spent = Mathf.Min(cost, available);
            energy.CurLevel -= spent;

            // 실제로 쓴 에너지에 비례해서만 채운다. 에너지가 모자라면 그만큼 덜 찬다.
            float gained = desiredChargeAmount * (spent / cost);
            ChargeRef(__instance) = Mathf.Min(
                props.fullChargeAmount, ChargeRef(__instance) + gained);

            return false;
        }
    }
}
