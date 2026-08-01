using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MaidnoidAdventures
{
    // MA-004: 두 적대 세력의 등장 연출.
    //
    // 유니카 재건 선단과 신 셴롱 상회는 모드를 가리지 않고 모든 새 지구에 생성된다
    // (FactionDef 의 requiredCountAtGameStart). 일반 모드에서는 거기까지다. 두 세력은 그냥 처음부터
    // 적대인 세력으로 존재할 뿐, 통보나 첫 회수반 같은 서사 이벤트는 일어나지 않는다.
    //
    // 통보와 회수반은 시나리오 모드 1장이 직접 소유한다(사용자 결정 2026-08-02).
    // 종전에는 이 컴포넌트가 "플레이어 소유 비비안 계열 기체 등장 + 15일" 이라는 시간제 경로로
    // 일반 모드에서도 통보와 첫 회수반을 발생시켰다. 그러나 일반 모드에는 그 사건을 받아 줄 장 진행이
    // 없어 맥락 없는 편지와 습격이 되므로, 시간제 경로 전체를 걷어냈다.
    // 이제 이 컴포넌트는 1장이 호출하는 진입점과 통보 상태만 들고 있는다.

    public class MaidnoidHostileIntroWorldComponent : WorldComponent
    {
        private static readonly string[] HostileFactionDefNames =
        {
            "MaidnoidAdventures_UnicaReclamation",
            "MaidnoidAdventures_NeoShenlong",
        };

        private bool declarationSent;

        public MaidnoidHostileIntroWorldComponent(World world) : base(world)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref declarationSent, "maidnoidHostileIntroDeclarationSent", false);
        }

        // 시나리오 모드 1장이 두 후계 세력의 첫 통보를 직접 소유한다.
        // 회수대는 1장 6편(회수대 격퇴)이 각본으로 처리하므로 여기서 별도 습격을 만들지 않는다.
        public void NotifyScenarioChapterOneStarted(bool sendDeclaration)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return;
            }

            if (!declarationSent && sendDeclaration)
            {
                TrySendDeclaration();
            }

            // 1장이 사건을 인계한 사실 자체는 확정해 중복 통보를 막는다.
            declarationSent = true;
        }

        // 살아 있는 MA-004 세력 목록. 통보 순서(유니카 우선)를 그대로 쓴다.
        private static List<Faction> LivingHostileFactions()
        {
            List<Faction> factions = new List<Faction>(HostileFactionDefNames.Length);
            for (int i = 0; i < HostileFactionDefNames.Length; i++)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(HostileFactionDefNames[i]);
                if (def == null)
                {
                    continue;
                }

                Faction faction = Find.FactionManager?.FirstFactionOfDef(def);
                if (faction != null && !faction.defeated)
                {
                    factions.Add(faction);
                }
            }

            return factions;
        }

        private void TrySendDeclaration()
        {
            List<Faction> senders = LivingHostileFactions();

            // 두 세력 모두 없으면(구세이브·세력 제외 등) 통보 자체를 보류한다. 한쪽만 있어도 문구는 성립한다.
            if (senders.Count == 0)
            {
                return;
            }

            declarationSent = true;
            Find.LetterStack?.ReceiveLetter(
                "MaidnoidAdventures_HostileIntro_Label".Translate(),
                "MaidnoidAdventures_HostileIntro_Text".Translate(),
                LetterDefOf.NegativeEvent,
                null,
                senders[0]);
        }
    }
}
