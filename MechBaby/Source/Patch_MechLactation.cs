using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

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

    // 관문 3: 젖은 차도 메카가 먹이러 가는 길이 없었다(커뮤니티 제보 "육아결격이라 수유를 못해").
    //   - 엄마가 스스로 먹이러 가는 `JobGiver_Autofeed` 는 인간형 사고 트리에만 있다.
    //   - `WorkGiver_Breastfeed` 는 육아 작업 유형에 묶여 있고 메카는 육아를 못 한다.
    //   사고 트리에 노드를 끼우면 저장 키가 어긋날 수 있어서, 다음 작업을 정하는 지점에서
    //   수유 중인 메카에게만 같은 판단을 한 번 더 해 준다. 자기 젖으로 먹일 수 있을 때만 끼어든다.
    [HarmonyPatch(typeof(Pawn_JobTracker), "DetermineNextJob")]
    public static class Patch_PawnJobTracker_DetermineNextJob_MechAutofeed
    {
        // CheckForJobOverride 가 SourceNode 의 우선순위를 읽으므로 노드가 있어야 한다.
        // 저장 키를 -1 로 두어 잡을 저장해도 사고 트리에서 노드를 찾지 않게 한다.
        private static readonly JobGiver_Autofeed SourceNode = MakeSourceNode();

        private static JobGiver_Autofeed MakeSourceNode()
        {
            JobGiver_Autofeed node = new JobGiver_Autofeed();
            AccessTools.Field(typeof(ThinkNode), "uniqueSaveKeyInt")?.SetValue(node, -1);
            return node;
        }

        public static void Postfix(Pawn ___pawn, ref ThinkResult __result, ref ThinkTreeDef thinkTree)
        {
            Pawn mom = ___pawn;
            if (mom == null || !MechLactationUtil.UsesEnergyForMilk(mom)) return;
            if (mom.health?.hediffSet?.HasHediff(HediffDefOf.Lactating) != true) return;

            // 상수 사고 트리(도주 등)와 대기열 잡은 건드리지 않는다.
            if (__result.Job != null && (__result.FromQueue || thinkTree == mom.thinker?.ConstantThinkTree)) return;
            if (mom.Faction != Faction.OfPlayer || mom.Drafted || mom.InMentalState || mom.Downed) return;
            if (mom.GetLord() != null) return;

            JobDef cur = mom.CurJobDef;
            if (cur == JobDefOf.Breastfeed || cur == JobDefOf.BreastfeedCarryToMom) return;
            JobDef next = __result.Job?.def;
            if (next != null && (next == JobDefOf.Breastfeed || next == JobDefOf.SelfShutdown || next == JobDefOf.MechCharge)) return;

            if (!ChildcareUtility.CanBreastfeedNow(mom, out _)) return;
            if (!mom.CanReserve(mom)) return;

            // 메카는 육아 작업을 못 하므로 육아 모드로 맡긴 아기도 여기서 함께 본다.
            Pawn baby = ChildcareUtility.FindAutofeedBaby(mom, AutofeedMode.Urgent, out Thing food);
            if (baby == null || food != mom)
            {
                baby = ChildcareUtility.FindAutofeedBaby(mom, AutofeedMode.Childcare, out food);
            }
            if (baby == null || !baby.Spawned || food != mom) return;

            Job job = ChildcareUtility.MakeBreastfeedJob(baby);
            if (job == null) return;
            __result = new ThinkResult(job, SourceNode, JobTag.Misc);
            thinkTree = mom.thinker?.MainThinkTree;
        }
    }

    // 관문 4: 먹이기를 마치면 바닐라가 엄마에게 무드 기억을 붙인다. 메카는 무드가 없어 NRE 가 난다.
    //   `pawn.needs.mood.thoughts.memories.TryGainMemory(BreastfedBaby, ...)` 를
    //   무드가 있을 때만 기억을 붙이는 호출로 바꾼다. 수유 잡과 캐러밴 수유 두 곳이다.
    [HarmonyPatch]
    public static class Patch_BreastfedBabyMemory_NoMood
    {
        private static readonly FieldInfo MoodField = AccessTools.Field(typeof(Pawn_NeedsTracker), nameof(Pawn_NeedsTracker.mood));
        private static readonly FieldInfo BreastfedBabyField = AccessTools.Field(typeof(ThoughtDefOf), nameof(ThoughtDefOf.BreastfedBaby));
        private static readonly MethodInfo Helper = AccessTools.Method(typeof(Patch_BreastfedBabyMemory_NoMood), nameof(GainMemoryIfMood));

        private static List<MethodBase> targets;

        private static List<MethodBase> FindTargets()
        {
            if (targets != null) return targets;
            targets = new List<MethodBase>();
            if (BreastfedBabyField == null) return targets;
            foreach (System.Type type in new[] { typeof(JobDriver_Breastfeed), typeof(Pawn_MindState) })
            {
                foreach (MethodInfo m in AccessTools.GetDeclaredMethods(type))
                {
                    if (m.IsAbstract || m.GetMethodBody() == null) continue;
                    try
                    {
                        if (PatchProcessor.ReadMethodBody(m).Any(p => p.Key == OpCodes.Ldsfld && Equals(p.Value, BreastfedBabyField)))
                        {
                            targets.Add(m);
                        }
                    }
                    catch
                    {
                        // 읽을 수 없는 메서드는 건너뛴다.
                    }
                }
            }
            return targets;
        }

        public static bool Prepare()
        {
            if (FindTargets().Count == 0)
            {
                Log.Warning("[MechBaby] 수유 무드 기억 호출을 찾지 못해 메카 엄마 보호 패치를 건너뜁니다.");
                return false;
            }
            return true;
        }

        public static IEnumerable<MethodBase> TargetMethods() => FindTargets();

        // 스택: needs, def, otherPawn, precept
        public static void GainMemoryIfMood(Pawn_NeedsTracker needs, ThoughtDef def, Pawn otherPawn, Precept sourcePrecept)
        {
            needs?.mood?.thoughts?.memories?.TryGainMemory(def, otherPawn, sourcePrecept);
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codes = instructions.ToList();
            for (int i = 3; i < codes.Count; i++)
            {
                if (!(codes[i].opcode == OpCodes.Ldsfld && Equals(codes[i].operand, BreastfedBabyField))) continue;
                // 바로 앞이 needs.mood.thoughts.memories 로 이어지는 세 번의 ldfld 인지 확인한다.
                if (!(codes[i - 3].opcode == OpCodes.Ldfld && Equals(codes[i - 3].operand, MoodField))) continue;
                if (codes[i - 2].opcode != OpCodes.Ldfld || codes[i - 1].opcode != OpCodes.Ldfld) continue;

                int call = -1;
                for (int j = i + 1; j < codes.Count && j <= i + 8; j++)
                {
                    if ((codes[j].opcode == OpCodes.Callvirt || codes[j].opcode == OpCodes.Call)
                        && codes[j].operand is MethodInfo mi && mi.Name == "TryGainMemory"
                        && mi.GetParameters().Length == 3)
                    {
                        call = j;
                        break;
                    }
                }
                if (call < 0) continue;

                codes[call] = new CodeInstruction(OpCodes.Call, Helper).MoveLabelsFrom(codes[call]);
                for (int k = i - 3; k < i; k++)
                {
                    codes[k].opcode = OpCodes.Nop;
                    codes[k].operand = null;
                }
            }
            return codes;
        }
    }
}
