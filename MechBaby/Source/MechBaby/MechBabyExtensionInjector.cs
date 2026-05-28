using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechBaby
{
    // ============================================================
    //  게임 시작 시 모든 메카 ThingDef에 CompProperties_CanGestate
    //  익스텐션을 동적으로 부여.
    //                                                          
    //  XML 패치는 상속된 노드를 못 보므로 (race가 부모 추상     
    //  ThingDef에 정의된 경우 등), 코드로 일괄 처리.            
    // ============================================================
    [StaticConstructorOnStartup]
    public static class MechBabyExtensionInjector
    {
        static MechBabyExtensionInjector()
        {
            int count = 0;
            foreach (ThingDef td in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (td.race == null) continue;
                if (!td.race.IsMechanoid) continue;

                // 이미 익스텐션이 있으면 스킵
                if (td.HasModExtension<CompProperties_CanGestate>()) continue;

                if (td.modExtensions == null)
                {
                    td.modExtensions = new List<DefModExtension>();
                }

                CompProperties_CanGestate ext = new CompProperties_CanGestate
                {
                    gestationDays = 18f,
                    ovulationCycleDays = 28f,
                    ovulationWindowDays = 5f,
                    combatPenaltyOnLateStage = 0.4f,
                };
                td.modExtensions.Add(ext);
                count++;
            }
            Log.Message($"[MechBaby] {count}개 메카노이드 ThingDef에 자궁 호환 익스텐션 부여 완료");
        }
    }
}
