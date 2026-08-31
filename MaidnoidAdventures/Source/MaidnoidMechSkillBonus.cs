using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 외전 완료 기억에 붙이는 개체별 메카 스킬 보너스 선언이다.
    /// 실제 스킬 읽기 패치는 MechSkillPatches 한 곳만 소유한다.
    /// </summary>
    public sealed class MaidnoidSkillBonusExtension : DefModExtension
    {
        public int offset;

        [Unsaved]
        internal bool injected;
    }

    internal static class MaidnoidSideStorySkillBonusInjector
    {
        internal static void Apply()
        {
            StatDef skillStat = MechSkillLevelUtility.ActiveStat;
            if (skillStat == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Side-story mech skill bonuses "
                    + "were skipped because no skill-offset stat is available.");
                return;
            }

            foreach (HediffDef hediff in DefDatabase<HediffDef>.AllDefsListForReading)
            {
                MaidnoidSkillBonusExtension extension =
                    hediff?.GetModExtension<MaidnoidSkillBonusExtension>();
                if (extension == null
                    || extension.injected
                    || extension.offset == 0)
                {
                    continue;
                }

                extension.injected = true;
                hediff.stages ??= new List<HediffStage>();
                if (hediff.stages.Count == 0)
                {
                    hediff.stages.Add(new HediffStage());
                }

                for (int stageIndex = 0;
                     stageIndex < hediff.stages.Count;
                     stageIndex++)
                {
                    HediffStage stage = hediff.stages[stageIndex];
                    stage.statOffsets ??= new List<StatModifier>();
                    StatModifier existing = stage.statOffsets.Find(
                        modifier => modifier?.stat == skillStat);
                    if (existing == null)
                    {
                        stage.statOffsets.Add(new StatModifier
                        {
                            stat = skillStat,
                            value = extension.offset
                        });
                    }
                    else
                    {
                        existing.value += extension.offset;
                    }
                }

                hediff.description += "\n\n"
                    + "MaidnoidAdventures_SideStory_SkillBonusDesc"
                        .Translate(extension.offset);
            }
        }
    }
}
