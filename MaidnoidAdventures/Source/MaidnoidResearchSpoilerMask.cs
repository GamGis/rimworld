using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 연구 탭의 "해금 항목" 목록에서 본편이 아직 밝히지 않은 기체를 ???로 가린다.
    ///
    /// 바닐라는 연구를 선행 조건으로 둔 배양식의 결과물을 모두 해금 목록에 올린다. 셰퍼디는
    /// 원작 배양식과 6장 원본 배양식이 모두 기본 기계공학을 요구하므로, 3장에서도 이름과
    /// 정보 카드가 그대로 보였다. 배양 자체는 생산 게이트가 이미 막고 있으니 여기서는
    /// 표시만 가린다.
    ///
    /// 시나리오 모드에서만 가리며, 정해 둔 마일스톤을 얻으면 원래대로 보인다.
    /// </summary>
    internal static class MaidnoidResearchSpoilerMask
    {
        private static readonly (string defName, MaidnoidMilestone revealAt)[] MaskedDefs =
        {
            ("Mech_Shepherdi", MaidnoidMilestone.CampaignCompleted),
        };

        private static Dictionary<Def, MaidnoidMilestone> masked;

        private static readonly MethodInfo HyperlinkWithIcon = AccessTools.Method(
            typeof(Widgets),
            nameof(Widgets.HyperlinkWithIcon),
            new[]
            {
                typeof(Rect), typeof(Dialog_InfoCard.Hyperlink), typeof(string), typeof(float),
                typeof(float), typeof(Color?), typeof(bool), typeof(string)
            });

        internal static void TryInstall(Harmony harmony)
        {
            MethodInfo draw = AccessTools.Method(typeof(MainTabWindow_Research), "DrawUnlockableHyperlinks");
            MethodInfo match = AccessTools.Method(typeof(MainTabWindow_Research), "MatchesUnlockedDef");
            if (draw == null || HyperlinkWithIcon == null)
            {
                Log.Warning("[MaidnoidAdventures] Research unlock list target was not found; spoiler mask skipped.");
                return;
            }

            harmony.Patch(draw, transpiler: new HarmonyMethod(typeof(MaidnoidResearchSpoilerMask), nameof(Transpiler)));
            if (match != null)
            {
                harmony.Patch(match, postfix: new HarmonyMethod(typeof(MaidnoidResearchSpoilerMask), nameof(MatchPostfix)));
            }
        }

        internal static bool IsMasked(Def def)
        {
            if (def == null) return false;
            MaidnoidCampaignWorldComponent campaign = MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true) return false;

            if (masked == null)
            {
                masked = new Dictionary<Def, MaidnoidMilestone>();
                foreach ((string defName, MaidnoidMilestone revealAt) in MaskedDefs)
                {
                    ThingDef thing = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                    if (thing != null) masked[thing] = revealAt;
                }
            }

            return masked.TryGetValue(def, out MaidnoidMilestone milestone)
                && !campaign.HasMilestone(milestone);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo replacement = AccessTools.Method(typeof(MaidnoidResearchSpoilerMask), nameof(DrawUnlockedEntry));
            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(HyperlinkWithIcon))
                {
                    instruction.operand = replacement;
                    replaced++;
                }
                yield return instruction;
            }

            if (replaced != 1)
            {
                Log.Warning("[MaidnoidAdventures] Research unlock list: expected 1 hyperlink call, found "
                    + replaced + ". Spoiler mask may not apply.");
            }
        }

        // Widgets.HyperlinkWithIcon과 같은 인자. 가릴 대상이 아니면 그대로 넘긴다.
        private static void DrawUnlockedEntry(
            Rect rect,
            Dialog_InfoCard.Hyperlink hyperlink,
            string text,
            float iconMargin,
            float textOffsetX,
            Color? color,
            bool truncateLabel,
            string textSuffix)
        {
            if (!IsMasked(hyperlink.def))
            {
                Widgets.HyperlinkWithIcon(rect, hyperlink, text, iconMargin, textOffsetX, color, truncateLabel, textSuffix);
                return;
            }

            // 아이콘 자리는 비우고 이름만 ???로 둔다. 눌러도 정보 카드가 열리지 않는다.
            Rect label = new Rect(rect.x + rect.height + textOffsetX, rect.y, rect.width - rect.height - textOffsetX, rect.height);
            Color previous = GUI.color;
            GUI.color = color ?? Color.gray;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(label, "MaidnoidAdventures_ResearchSpoiler_Label".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = previous;
            TooltipHandler.TipRegion(rect, "MaidnoidAdventures_ResearchSpoiler_Tip".Translate());
        }

        // 연구 탭 검색어로 숨긴 이름을 찾아낼 수 없게 한다.
        private static void MatchPostfix(Def unlocked, ref bool __result)
        {
            if (__result && IsMasked(unlocked))
            {
                __result = false;
            }
        }
    }
}
