using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    // MA-002 Phase 3: 아주르 유발기 소탕 임무.
    //
    // 아주르트레일(Mech_Azurtrail) 기즈모로 4종 컨디션 유발기(태양 차단기/독성 살포기/기후 조정기/EMI 다이나모)
    // 소탕 임무를 직접 발주한다. 임무는 바닐라 Royalty ProblemCauser 구조를 재활용한 전용 QuestScriptDef
    // (MaidnoidAdventures_AzurCauserHunt)로, 해적 전초기지 또는 메카노이드 클러스터에 지정 유발기를 배치한다.
    // 유발기 파괴(conditionCauser.Destroyed) → 퀘스트 Success → WorldComponent 폴링이 시설 비트를 기록하고
    // AzurProtocolTier(= 완료 시설 수, 0~4)를 올린다. tier는 파견 보상 부스트(Phase 2)가 실시간으로 읽는다.
    //
    // 게이트: Royalty 활성(유발기·사이트파트가 Royalty Def) / 동시 1건 / 시설당 1회 / 발주 가능한 적 세력 존재.

    [StaticConstructorOnStartup]
    internal static class AzurCauserMissionInjector
    {
        static AzurCauserMissionInjector()
        {
            ThingDef azur = DefDatabase<ThingDef>.GetNamedSilentFail(AzurCauserMissionUtility.AzurCarrierDefName);
            if (azur?.race == null || !azur.race.IsMechanoid)
            {
                return; // Azurtrail 애드온 미로드 — 조용히 스킵
            }

            if (azur.comps == null)
            {
                azur.comps = new List<CompProperties>();
            }

            for (int i = 0; i < azur.comps.Count; i++)
            {
                if (azur.comps[i] is CompProperties_AzurMissionCommand)
                {
                    return;
                }
            }

            azur.comps.Add(new CompProperties_AzurMissionCommand());
        }
    }

    public static class AzurCauserMissionUtility
    {
        // 시설 인덱스는 세이브(azurFacilityCleared 비트)와 1:1 — 순서를 바꾸면 안 된다.
        public static readonly string[] FacilitySitePartDefNames =
        {
            "SunBlocker",       // 태양 차단기
            "ToxicSpewer",      // 독성 물질 살포기 (유독성 낙진)
            "ClimateAdjuster",  // 기후 조정기
            "EMIDynamo",        // EMI 다이나모
        };

        public const string QuestScriptDefName = "MaidnoidAdventures_AzurCauserHunt";

        // 아주르 병참 프로토콜(정보용 헤디프)과 소탕 임무 기즈모를 다는 본체 기체.
        public const string AzurCarrierDefName = "Mech_Azurtrail";

        public static SitePartDef FacilitySitePart(int facility)
        {
            if (facility < 0 || facility >= FacilitySitePartDefNames.Length)
            {
                return null;
            }

            return DefDatabase<SitePartDef>.GetNamedSilentFail(FacilitySitePartDefNames[facility]);
        }

        public static string FacilityLabel(int facility)
        {
            SitePartDef def = FacilitySitePart(facility);
            return def != null ? def.LabelCap.ToString() : FacilitySitePartDefNames[facility];
        }

        // 임무 기준 지도 선택. 지표 정착지 우선(사이트 거리·유발기 영향권이 의미 있음),
        // 없으면 우주(중력부양선) 지도도 허용 — 스크립트의 GetMap(canBeSpace) 및 [map_definite] 텍스트가 이를 쓴다.
        private static Map PickHomeMap()
        {
            Map surface = null;
            Map any = null;

            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                Map map = maps[i];
                if (map == null || !map.IsPlayerHome || map.IsPocketMap)
                {
                    continue;
                }

                if (any == null)
                {
                    any = map;
                }

                bool isSpace = map.Tile.Valid && map.Tile.LayerDef != null && map.Tile.LayerDef.isSpace;
                if (!isSpace && (surface == null || map.mapPawns.FreeColonists.Count > surface.mapPawns.FreeColonists.Count))
                {
                    surface = map;
                }
            }

            return surface ?? any;
        }

        // 전초기지를 세울 적 세력 선택: 해적 우선 후보 + 메카노이드, 있는 쪽 중 무작위.
        private static Faction PickSiteFaction(out SitePartDef escortPart)
        {
            List<(Faction faction, string escortDefName)> candidates = new List<(Faction, string)>(2);

            Faction pirate = Find.FactionManager?.FirstFactionOfDef(FactionDefOf.Pirate);
            if (pirate != null && !pirate.defeated)
            {
                candidates.Add((pirate, "Outpost"));
            }

            Faction mech = Find.FactionManager?.FirstFactionOfDef(FactionDefOf.Mechanoid);
            if (mech != null && !mech.defeated)
            {
                candidates.Add((mech, "MechClusterForceNoConditionCauser"));
            }

            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                if (DefDatabase<SitePartDef>.GetNamedSilentFail(candidates[i].escortDefName) == null)
                {
                    candidates.RemoveAt(i);
                }
            }

            if (candidates.Count == 0)
            {
                escortPart = null;
                return null;
            }

            (Faction faction, string escortDefName) pick = candidates[Rand.Range(0, candidates.Count)];
            escortPart = DefDatabase<SitePartDef>.GetNamedSilentFail(pick.escortDefName);
            return pick.faction;
        }

        // 기즈모 비활성 사유. null 이면 발주 가능.
        public static string DisabledReason()
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return "MaidnoidAdventures_AzurMission_Disabled_Scenario"
                    .Translate();
            }

            if (!ModsConfig.RoyaltyActive)
            {
                return "MaidnoidAdventures_AzurMission_Disabled_Royalty".Translate();
            }

            MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
            if (progress == null)
            {
                return "MaidnoidAdventures_AzurMission_Disabled_NoWorld".Translate();
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario == true
                && !campaign.HasMilestone(
                    MaidnoidMilestone.AzurToxicRouteCleared))
            {
                return "MaidnoidAdventures_AzurMission_Disabled_Story"
                    .Translate();
            }

            if (progress.HasActiveAzurMission)
            {
                return "MaidnoidAdventures_AzurMission_Disabled_Active".Translate(FacilityLabel(progress.ActiveAzurMissionFacility));
            }

            bool anyRemaining = false;
            for (int i = 0; i < FacilitySitePartDefNames.Length; i++)
            {
                if (!progress.IsAzurFacilityCleared(i))
                {
                    anyRemaining = true;
                    break;
                }
            }

            if (!anyRemaining)
            {
                return "MaidnoidAdventures_AzurMission_Disabled_AllCleared".Translate();
            }

            if (Find.AnyPlayerHomeMap == null)
            {
                return "MaidnoidAdventures_AzurMission_Disabled_NoHome".Translate();
            }

            return null;
        }

        // 남은 시설 중 하나를 무작위로 골라 발주한다 (사용자 결정: 아주르트레일이 정찰 중 발견한 것을
        // 소탕해 달라고 요청하는 서사 — 어떤 시설이 걸릴지는 상황에 달렸다).
        public static void LaunchRandomMission()
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }

            MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
            if (progress == null)
            {
                return;
            }

            List<int> remaining = new List<int>(FacilitySitePartDefNames.Length);
            for (int i = 0; i < FacilitySitePartDefNames.Length; i++)
            {
                if (!progress.IsAzurFacilityCleared(i) && FacilitySitePart(i) != null)
                {
                    remaining.Add(i);
                }
            }

            if (remaining.Count == 0)
            {
                return; // DisabledReason 이 이미 걸러주지만 방어적으로.
            }

            TryLaunchMission(remaining[Rand.Range(0, remaining.Count)]);
        }

        public static void TryLaunchMission(int facility)
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }

            MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
            if (progress == null || progress.HasActiveAzurMission || progress.IsAzurFacilityCleared(facility))
            {
                return;
            }

            QuestScriptDef script = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestScriptDefName);
            SitePartDef causerPart = FacilitySitePart(facility);
            if (script == null || causerPart == null)
            {
                Messages.Message("MaidnoidAdventures_AzurMission_Fail_MissingDef".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            Faction siteFaction = PickSiteFaction(out SitePartDef escortPart);
            if (siteFaction == null || escortPart == null)
            {
                Messages.Message("MaidnoidAdventures_AzurMission_Fail_NoFaction".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            Map homeMap = PickHomeMap();
            if (homeMap == null)
            {
                Messages.Message("MaidnoidAdventures_AzurMission_Fail_NoHome".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            float points =
                MaidnoidCampaignThreatUtility.ApplyChapterBudget(
                    StorytellerUtility.DefaultThreatPointsNow(Find.World),
                    1f,
                    400f,
                    1400f);

            Slate slate = new Slate();
            slate.Set("points", points);
            slate.Set("map", homeMap);
            slate.Set("siteFaction", siteFaction);
            slate.Set("sitePartDefs", new List<SitePartDef> { causerPart, escortPart });

            // 발주 전 생성 가능 검사 (GPT 검토 반영): 유효한 사이트 타일이 없으면
            // 사이트 없는 빈 퀘스트가 Ongoing 으로 남아 다음 임무를 막을 수 있다.
            // CanRun 은 내부에서 slate.DeepCopy() 를 쓰므로 이 슬레이트를 그대로 넘겨도 안전하다.
            bool canRun;
            try
            {
                canRun = script.CanRun(slate, homeMap);
            }
            catch (System.Exception e)
            {
                Log.Warning("[MaidnoidAdventures] Azur causer-hunt CanRun check failed: " + e.Message);
                canRun = false;
            }

            if (!canRun)
            {
                Messages.Message("MaidnoidAdventures_AzurMission_Fail_NoSite".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            Quest quest;
            try
            {
                quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
            }
            catch (System.Exception e)
            {
                Log.Error("[MaidnoidAdventures] Azur causer-hunt quest generation failed: " + e);
                Messages.Message("MaidnoidAdventures_AzurMission_Fail_GenFailed".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            if (quest == null || quest.State == QuestState.EndedInvalid)
            {
                Messages.Message("MaidnoidAdventures_AzurMission_Fail_GenFailed".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            progress.BeginAzurMission(facility, quest);
            QuestUtility.SendLetterQuestAvailable(quest);
        }
    }

    public class CompProperties_AzurMissionCommand : CompProperties
    {
        public CompProperties_AzurMissionCommand()
        {
            compClass = typeof(Comp_AzurMissionCommand);
        }
    }

    [StaticConstructorOnStartup]
    public class Comp_AzurMissionCommand : ThingComp, IMaidnoidPersonalMissionStatus
    {
        private static Texture2D _icon;

        private static Texture2D Icon
        {
            get
            {
                if (_icon == null)
                {
                    _icon = ContentFinder<Texture2D>.Get("UI/Abilities/ATReturn", reportFailure: false)
                        ?? ContentFinder<Texture2D>.Get("UI/Commands/Attack");
                }

                return _icon;
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            // 아주르 병참 프로토콜 정보용 헤디프를 즉시 반영(다음 주기 폴링을 기다리지 않도록).
            MaidCorpsProtocolUtility.ReconcilePawn(parent as Pawn);
        }

        public string GetPersonalMissionStatus()
        {
            return GetCompactPersonalMissionStatus();
        }

        public string GetCompactPersonalMissionStatus()
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return null;
            }

            MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
            if (progress == null)
            {
                return null;
            }

            string key = progress.HasActiveAzurMission
                ? "MaidnoidAdventures_RimHUD_AzurRoute_Active"
                : "MaidnoidAdventures_RimHUD_AzurRoute";
            return key.Translate(
                progress.AzurProtocolTier,
                MaidCorpsProtocolWorldComponent.MaxAzurProtocolTier,
                progress.AzurProtocolTier * 5);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (!MaidCorpsProtocolUtility.ScenarioActive
                || !(parent is Pawn pawn)
                || pawn.Faction == null
                || !pawn.Faction.IsPlayer)
            {
                yield break;
            }

            Command_Action command = new Command_Action
            {
                defaultLabel = "MaidnoidAdventures_AzurMission_GizmoLabel".Translate(),
                defaultDesc = "MaidnoidAdventures_AzurMission_GizmoDesc".Translate(),
                icon = Icon,
                action = AzurCauserMissionUtility.LaunchRandomMission,
            };

            string reason = AzurCauserMissionUtility.DisabledReason();
            if (reason != null)
            {
                command.Disable(reason);
            }

            yield return command;
        }
    }
}
