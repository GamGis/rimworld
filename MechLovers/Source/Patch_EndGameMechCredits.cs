using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    // 로얄티 승천(왕복선) 엔딩의 "탈출한 정착민" 목록에 함께 실려 간 플레이어 메카를 추가한다.
    // 바닐라 CompShuttle.SendLaunchedSignals는 IsColonist만 SENTCOLONISTS에 담으므로
    // 메카는 셔틀에 탑승해도 엔딩 텍스트에서 빠진다. SENTCOLONISTS를 읽는 곳은
    // QuestPart_EndGame뿐이라(전체 디컴파일 확인) 이 지점만 보강하면 다른 셔틀 퀘스트에
    // 영향이 없다. 신호는 내용물이 ActiveTransporter로 옮겨지기 전에 발신되므로
    // (ShipJob_FlyAway) SUBJECT 수송선의 innerContainer에서 메카를 찾을 수 있다.
    public static class Patch_EndGameMechCredits
    {
        public static void Prefix(QuestPart_EndGame __instance, Signal signal)
        {
            if (__instance == null || signal.tag != __instance.inSignal)
            {
                return;
            }

            if (!signal.args.TryGetArg("SENTCOLONISTS", out List<Pawn> sent) || sent == null)
            {
                return;
            }

            IList<Thing> contents = null;
            if (signal.args.TryGetArg("SUBJECT", out Thing subject) && subject != null)
            {
                contents = subject.TryGetComp<CompTransporter>()?.innerContainer;
            }

            if (contents == null && sent.Count > 0)
            {
                contents = sent[0]?.holdingOwner;
            }

            if (contents == null)
            {
                return;
            }

            for (int i = 0; i < contents.Count; i++)
            {
                if (contents[i] is Pawn mech
                    && mech.RaceProps != null
                    && mech.RaceProps.IsMechanoid
                    && mech.Faction != null
                    && mech.Faction.IsPlayer
                    && !sent.Contains(mech))
                {
                    sent.Add(mech);
                }
            }
        }
    }
}
