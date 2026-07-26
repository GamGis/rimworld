using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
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

        // 통보 뒤 첫 회수반이 오기까지의 간격(3~6일). 통보가 빈말이 아니었음을 보여주는 1회성 습격.
        private const int FirstRaidMinDelayTicks = 180000;
        private const int FirstRaidMaxDelayTicks = 360000;
        private const int FirstRaidRetryTicks = 60000;

        // 첫 회수반은 위협이 아니라 시연이므로 평시 위협도의 일부만 쓴다.
        private const float FirstRaidPointsFactor = 0.75f;
        private const float FirstRaidMinPoints = 300f;

        private int cooperationStartTick = -1;
        private bool declarationSent;
        private int firstRaidTick = -1;
        private bool firstRaidDone;

        public MaidnoidHostileIntroWorldComponent(World world) : base(world)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cooperationStartTick, "maidnoidHostileIntroCooperationTick", -1);
            Scribe_Values.Look(ref declarationSent, "maidnoidHostileIntroDeclarationSent", false);
            Scribe_Values.Look(ref firstRaidTick, "maidnoidHostileIntroFirstRaidTick", -1);
            Scribe_Values.Look(ref firstRaidDone, "maidnoidHostileIntroFirstRaidDone", false);
        }

        // 캠페인 조정기가 장 진행에 맞춰 직접 시점을 잡고 싶을 때 쓰는 진입점.
        public void NotifyCooperationStarted()
        {
            if (!declarationSent && cooperationStartTick < 0)
            {
                cooperationStartTick = Find.TickManager?.TicksGame ?? 0;
            }
        }

        // 시나리오 모드에서는 1장이 두 후계 세력의 첫 통보와 회수대를
        // 직접 소유한다. 기존 시간제 이벤트를 완료 처리해 같은 사건이
        // 약 20일 뒤 다시 시작되는 시간선 충돌을 막는다.
        public void NotifyScenarioChapterOneStarted(bool sendDeclaration)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return;
            }

            cooperationStartTick = -1;
            firstRaidTick = -1;
            firstRaidDone = true;

            if (!declarationSent && sendDeclaration)
            {
                TrySendDeclaration();
            }

            // 세력이 빠진 구세이브에서도 나중에 시간제 통보가 되살아나지
            // 않도록 1장이 사건을 인계한 사실 자체는 확정한다.
            declarationSent = true;
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();

            if (Find.TickManager == null || Find.TickManager.TicksGame % CheckIntervalTicks != 0)
            {
                return;
            }

            if (MaidnoidCampaignUtility.Progress?.IsScenario == true)
            {
                return;
            }

            if (declarationSent)
            {
                TryFirstRecoveryRaid();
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

        // 통보 며칠 뒤, 자산을 실제로 걷으러 오는 첫 회수반. 한 번만 발생한다.
        private void TryFirstRecoveryRaid()
        {
            if (firstRaidDone)
            {
                return;
            }

            if (firstRaidTick < 0)
            {
                firstRaidTick = Find.TickManager.TicksGame
                    + Rand.RangeInclusive(FirstRaidMinDelayTicks, FirstRaidMaxDelayTicks);
                return;
            }

            if (Find.TickManager.TicksGame < firstRaidTick)
            {
                return;
            }

            List<Faction> factions = LivingHostileFactions();
            Map map = Find.AnyPlayerHomeMap;
            if (factions.Count == 0 || map == null)
            {
                // 정착지가 없거나 두 세력이 사라진 동안에는 미루기만 한다(통보만 남기고 조용히 폐기하지 않는다).
                firstRaidTick = Find.TickManager.TicksGame + FirstRaidRetryTicks;
                return;
            }

            // 자산을 "회수"하겠다고 통보한 쪽이 먼저 온다.
            Faction raider = factions[0];
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            parms.faction = raider;
            parms.forced = true;
            parms.points = Mathf.Max(FirstRaidMinPoints, parms.points * FirstRaidPointsFactor);
            parms.customLetterLabel = "MaidnoidAdventures_HostileFirstRaid_Label".Translate();
            parms.customLetterText = "MaidnoidAdventures_HostileFirstRaid_Text".Translate(raider.Name);

            if (IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
            {
                firstRaidDone = true;
            }
            else
            {
                firstRaidTick = Find.TickManager.TicksGame + FirstRaidRetryTicks;
            }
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
