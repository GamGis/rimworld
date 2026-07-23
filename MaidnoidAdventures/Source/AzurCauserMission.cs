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
            ThingDef azur = DefDatabase<ThingDef>.GetNamedSilentFail("Mech_Azurtrail");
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

        // 임무 기준 홈맵 선택. 지표 정착지 우선(사이트 거리·유발기 영향권이 의미 있음),
        // 없으면 우주(중력부양선) 홈맵도 허용 — 스크립트의 GetMap(canBeSpace) 및 [map_definite] 텍스트가 이를 쓴다.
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
            if (!ModsConfig.RoyaltyActive)
            {
                return "로열티 DLC가 필요합니다.";
            }

            MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
            if (progress == null)
            {
                return "월드가 준비되지 않았습니다.";
            }

            if (progress.HasActiveAzurMission)
            {
                return "이미 진행 중인 소탕 임무가 있습니다: " + FacilityLabel(progress.ActiveAzurMissionFacility);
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
                return "모든 유발기 시설을 소탕했습니다.";
            }

            if (Find.AnyPlayerHomeMap == null)
            {
                return "플레이어 정착지가 없습니다.";
            }

            return null;
        }

        public static void OpenFacilityMenu()
        {
            MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
            if (progress == null)
            {
                return;
            }

            List<FloatMenuOption> options = new List<FloatMenuOption>(FacilitySitePartDefNames.Length);
            for (int i = 0; i < FacilitySitePartDefNames.Length; i++)
            {
                int facility = i;
                string label = FacilityLabel(facility);

                if (progress.IsAzurFacilityCleared(facility))
                {
                    options.Add(new FloatMenuOption(label + " (소탕 완료)", null));
                    continue;
                }

                if (FacilitySitePart(facility) == null)
                {
                    options.Add(new FloatMenuOption(label + " (사용 불가)", null));
                    continue;
                }

                options.Add(new FloatMenuOption(label + " 소탕 임무 발주", () => TryLaunchMission(facility)));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        public static void TryLaunchMission(int facility)
        {
            MaidCorpsProtocolWorldComponent progress = MaidCorpsProtocolUtility.Progress;
            if (progress == null || progress.HasActiveAzurMission || progress.IsAzurFacilityCleared(facility))
            {
                return;
            }

            QuestScriptDef script = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestScriptDefName);
            SitePartDef causerPart = FacilitySitePart(facility);
            if (script == null || causerPart == null)
            {
                Messages.Message("소탕 임무를 생성할 수 없습니다 (필요한 Def 누락).", MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            Faction siteFaction = PickSiteFaction(out SitePartDef escortPart);
            if (siteFaction == null || escortPart == null)
            {
                Messages.Message("전초기지를 세울 적 세력(해적 또는 메카노이드)이 없습니다.", MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            Map homeMap = PickHomeMap();
            if (homeMap == null)
            {
                Messages.Message("플레이어 정착지가 없어 소탕 임무를 발주할 수 없습니다.", MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            float points = Mathf.Max(StorytellerUtility.DefaultThreatPointsNow(Find.World), 400f);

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
                Messages.Message("지금은 소탕 임무에 적합한 지점을 찾지 못했습니다. 잠시 후 다시 시도해 주세요.", MessageTypeDefOf.RejectInput, historical: false);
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
                Messages.Message("소탕 임무 생성에 실패했습니다. 잠시 후 다시 시도해 주세요.", MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            if (quest == null || quest.State == QuestState.EndedInvalid)
            {
                Messages.Message("소탕 임무 생성에 실패했습니다. 잠시 후 다시 시도해 주세요.", MessageTypeDefOf.RejectInput, historical: false);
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

    public class Comp_AzurMissionCommand : ThingComp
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

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (!(parent is Pawn pawn) || pawn.Faction == null || !pawn.Faction.IsPlayer)
            {
                yield break;
            }

            Command_Action command = new Command_Action
            {
                defaultLabel = "유발기 소탕 임무",
                defaultDesc = "아주르트레일의 정찰망으로 컨디션 유발기(태양 차단기·독성 물질 살포기·기후 조정기·EMI 다이나모)를 "
                    + "운용하는 적 전초기지를 찾아 소탕 임무를 발주합니다. 시설 하나를 파괴할 때마다 병참망이 확장되어 "
                    + "파견 보상이 5%씩 늘어납니다(최대 20%). 임무는 한 번에 하나만 진행할 수 있습니다.",
                icon = Icon,
                action = AzurCauserMissionUtility.OpenFacilityMenu,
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
