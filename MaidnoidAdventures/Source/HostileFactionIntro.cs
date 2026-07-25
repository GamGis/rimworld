using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MaidnoidAdventures
{
    // MA-004: 두 적대 세력의 등장 연출.
    //
    // 스틸비비안 계열과의 협력이 시작된 뒤 1분기(15일)가 지나면, 유니카 재건 선단과 신 셴롱 상회가
    // 정착지의 실버테크제 기체를 "회수 대상 자산"으로 통보하는 편지가 한 번 도착한다.
    // 이 통보로 두 세력의 존재와 적대 이유를 먼저 알리고, 실제 기체 구출·합류는 시나리오 후반으로 미룬다.
    //
    // 설계 문서 §10 경계: 캠페인 조정기(Codex 소유)의 장 진행 상태를 읽지 않는다. 대신 "플레이어 소유
    // 비비안 계열 기체가 존재한다"는 것을 협력 시작 근사값으로 삼아, 시나리오 모드와 일반 모드 모두에서
    // 동일하게 동작하게 한다. 시나리오 모드에서 장 진행과 연동할 필요가 생기면 조정기가
    // NotifyCooperationStarted 를 직접 호출하면 된다.

    public class MaidnoidHostileIntroWorldComponent : WorldComponent
    {
        // 1분기 = 15일.
        private const int DeclarationDelayTicks = 900000;
        private const int CheckIntervalTicks = 2500;

        private static readonly string[] VivianLineDefNames =
        {
            "Mech_Steelvivian",
            "Mech_Vivianspawn",
        };

        private static readonly string[] HostileFactionDefNames =
        {
            "MaidnoidAdventures_UnicaReclamation",
            "MaidnoidAdventures_NeoShenlong",
        };

        private int cooperationStartTick = -1;
        private bool declarationSent;

        public MaidnoidHostileIntroWorldComponent(World world) : base(world)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cooperationStartTick, "maidnoidHostileIntroCooperationTick", -1);
            Scribe_Values.Look(ref declarationSent, "maidnoidHostileIntroDeclarationSent", false);
        }

        // 캠페인 조정기가 장 진행에 맞춰 직접 시점을 잡고 싶을 때 쓰는 진입점.
        public void NotifyCooperationStarted()
        {
            if (!declarationSent && cooperationStartTick < 0)
            {
                cooperationStartTick = Find.TickManager?.TicksGame ?? 0;
            }
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();

            if (declarationSent || Find.TickManager == null
                || Find.TickManager.TicksGame % CheckIntervalTicks != 0)
            {
                return;
            }

            if (cooperationStartTick < 0)
            {
                if (AnyPlayerVivianLineMech())
                {
                    cooperationStartTick = Find.TickManager.TicksGame;
                }

                return;
            }

            if (Find.TickManager.TicksGame - cooperationStartTick < DeclarationDelayTicks)
            {
                return;
            }

            TrySendDeclaration();
        }

        private static bool AnyPlayerVivianLineMech()
        {
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (pawn?.def == null || pawn.Dead || pawn.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                string defName = pawn.def.defName;
                for (int i = 0; i < VivianLineDefNames.Length; i++)
                {
                    if (defName == VivianLineDefNames[i])
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void TrySendDeclaration()
        {
            List<Faction> senders = new List<Faction>(HostileFactionDefNames.Length);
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
                    senders.Add(faction);
                }
            }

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
