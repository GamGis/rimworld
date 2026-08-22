using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Marks a pawn as a recall-mission echo and strips it down to a memory.
    /// </summary>
    ///
    /// 표식과 감산을 한 헤디프로 묶는다. 둘을 나누면 한쪽만 붙은 개체가 생길 수 있고,
    /// 그러면 원작 점수 억제(`Patch_MorganScoreEchoSuppress`)가 새어 나간다.
    internal static class MaidnoidRecallEcho
    {
        public const string EchoHediffDefName = "MaidnoidAdventures_RecallEcho";
        public const string DormantHediffDefName =
            "MaidnoidAdventures_RecallEchoDormant";
        public const string CoreHediffDefName =
            "MaidnoidAdventures_RecallCoreEcho";
        private const string CoreEchoDefName = "Mech_Zerosix";

        // 환영은 과거의 잔상이지 그때의 병기가 아니다.
        // 마그나 포트리스는 combatPower 1500 급이므로 그대로 두면 회상이 아니라 처형이 된다.
        private static readonly Color EchoTint = new Color(0.55f, 0.72f, 1f);

        public static bool IsEcho(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return false;
            }

            HediffDef def = EchoDef;
            return def != null
                && pawn.health.hediffSet.HasHediff(def);
        }

        public static HediffDef EchoDef =>
            DefDatabase<HediffDef>.GetNamedSilentFail(EchoHediffDefName);

        public static bool IsCoreEcho(Pawn pawn)
        {
            return IsEcho(pawn) && pawn.def?.defName == CoreEchoDefName;
        }

        /// <summary>Turns a freshly generated pawn into an echo.</summary>
        public static void Apply(Pawn pawn)
        {
            if (pawn?.health == null)
            {
                return;
            }

            HediffDef def = EchoDef;
            if (def == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] " + EchoHediffDefName
                    + " 정의를 찾지 못해 환영 표식을 붙이지 못했다. "
                    + "환영이 원본 성능으로 동작하고 원작 점수도 오른다.");
                return;
            }

            if (!pawn.health.hediffSet.HasHediff(def))
            {
                pawn.health.AddHediff(def);
            }

            StripAbilities(pawn);
        }

        public static void ApplyCore(Pawn pawn)
        {
            Apply(pawn);
            HediffDef core = DefDatabase<HediffDef>.GetNamedSilentFail(
                CoreHediffDefName);
            if (core != null
                && pawn?.health?.hediffSet != null
                && !pawn.health.hediffSet.HasHediff(core))
            {
                pawn.health.AddHediff(core);
            }

            // 원본 요새의 3,600점 방어막은 환영 전투의 규모와 맞지 않는다.
            // 공유 ThingDef를 바꾸지 않고 이 개체의 방어막만 완전히 소진시킨다.
            CompProjectileInterceptor shield =
                pawn?.GetComp<CompProjectileInterceptor>();
            if (shield != null)
            {
                shield.maxHitPointsOverride = 0;
                shield.currentHitPoints = 0;
                shield.Deactivate();
            }

            HediffDef dormant = DefDatabase<HediffDef>.GetNamedSilentFail(
                DormantHediffDefName);
            if (dormant != null
                && pawn?.health?.hediffSet != null
                && !pawn.health.hediffSet.HasHediff(dormant))
            {
                pawn.health.AddHediff(dormant);
            }
        }

        public static void ReleaseCore(Pawn pawn)
        {
            HediffDef dormant = DefDatabase<HediffDef>.GetNamedSilentFail(
                DormantHediffDefName);
            Hediff held = dormant == null
                ? null
                : pawn?.health?.hediffSet?.GetFirstHediffOfDef(dormant);
            if (held != null)
            {
                pawn.health.RemoveHediff(held);
            }
        }

        /// <summary>
        /// Removes granted abilities so an echo cannot fire the real weapon.
        /// </summary>
        ///
        /// 마그나의 차원포격 같은 능력은 회상에 나오면 안 된다.
        /// 능력은 원작 comp 나 헤디프가 부여하므로, 생성 직후 한 번 걷어 낸다.
        /// 원작이 매 틱 다시 부여하는 구조라면 이것만으로는 부족하다.
        /// 그 경우 실측에서 드러나며, 그때 개별 대응한다.
        internal static void StripAbilities(Pawn pawn)
        {
            Pawn_AbilityTracker abilities = pawn?.abilities;
            if (abilities?.abilities == null)
            {
                return;
            }

            var defs = new List<AbilityDef>();
            foreach (Ability ability in abilities.abilities)
            {
                if (ability?.def != null)
                {
                    defs.Add(ability.def);
                }
            }

            for (int index = 0; index < defs.Count; index++)
            {
                abilities.RemoveAbility(defs[index]);
            }
        }

        /// <summary>Cold, washed-out tint that reads as a memory.</summary>
        ///
        /// 폰은 Cutout 계열로 그려져 색에 알파를 넣어도 반투명이 되지 않는다.
        /// 진짜 반투명은 셰이더를 갈아야 하므로 1단계에서는 색조만 쓴다.
        /// 색 곱연산은 Cutout 에서도 먹으므로 이것만으로 잔상 느낌이 나온다.
        public static Color Tint => EchoTint;
    }

    /// <summary>The echo hediff itself. Exists so the tint has an owner.</summary>
    public class Hediff_MaidnoidRecallEcho : HediffWithComps
    {
        public override bool ShouldRemove => false;

        public override string LabelInBrackets => null;
    }

    /// <summary>Gives only recall echoes the cold memory tint.</summary>
    internal static class Patch_PawnRenderNode_RecallEchoTint
    {
        public static void TryInstall(Harmony harmony)
        {
            harmony?.Patch(
                AccessTools.Method(
                    typeof(PawnRenderNode),
                    nameof(PawnRenderNode.ColorFor)),
                postfix: new HarmonyMethod(
                    typeof(Patch_PawnRenderNode_RecallEchoTint),
                    nameof(Postfix)));
        }

        private static void Postfix(Pawn pawn, ref Color __result)
        {
            if (!MaidnoidRecallEcho.IsEcho(pawn))
            {
                return;
            }

            Color tint = MaidnoidRecallEcho.Tint;
            __result = new Color(
                __result.r * tint.r,
                __result.g * tint.g,
                __result.b * tint.b,
                __result.a);
        }
    }
}
