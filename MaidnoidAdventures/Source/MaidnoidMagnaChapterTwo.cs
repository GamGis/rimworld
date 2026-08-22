using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using VEF.Storyteller;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal static class MaidnoidMagnaChapterUtility
    {
        public const string ContactQuestDefName =
            "MaidnoidAdventures_MagnaPa00Contact";
        public const string ArrivalQuestDefName =
            "MaidnoidAdventures_MagnaArrival";
        public const string FieldTestQuestDefName =
            "MaidnoidAdventures_MagnaFieldTest";
        public const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const string MagnaDefName = "Mech_Magna";

        public static bool HasPlayerMagna()
        {
            IEnumerable<Pawn> pawns =
                PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == MagnaDefName)
                {
                    return true;
                }
            }

            return false;
        }

        public static Pawn FindPlayerMagnaOnHomeMap()
        {
            List<Map> maps = Find.Maps;
            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.IsPlayerHome != true)
                {
                    continue;
                }

                IReadOnlyList<Pawn> pawns =
                    map.mapPawns.AllPawnsSpawned;
                for (int pawnIndex = 0;
                     pawnIndex < pawns.Count;
                     pawnIndex++)
                {
                    Pawn pawn = pawns[pawnIndex];
                    if (pawn?.Faction == Faction.OfPlayer
                        && pawn.def?.defName == MagnaDefName)
                    {
                        return pawn;
                    }
                }
            }

            return null;
        }

        public static bool TrySchedule(string questDefName)
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    questDefName);
            GameComponent_QuestChains chains =
                Current.Game?.GetComponent<GameComponent_QuestChains>();
            return questDef != null
                && chains != null
                && chains.TryScheduleQuest(questDef);
        }
    }

    public sealed class QuestPart_MaidnoidMagnaContact
        : QuestPartActivable
    {
        private bool completed;
        private bool dialogueQueued;

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_MagnaContact_Complete".Translate()
                : "MaidnoidAdventures_MagnaContact_Awaiting".Translate();

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (completed
                || dialogueQueued
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            dialogueQueued = true;
            int score =
                MagnaFortressArrivalAdapter.ReadStoredMorganScore();
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (completed)
                {
                    dialogueQueued = false;
                    return;
                }

                Find.WindowStack.Add(
                    new Dialog_MaidnoidMorganContact(
                        score,
                        AcceptContact));
            });
        }

        private void AcceptContact(int response)
        {
            if (completed)
            {
                return;
            }

            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.MagnaContactEstablished);
            completed = true;
            dialogueQueued = false;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref completed, "completed", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                dialogueQueued = false;
            }
        }
    }

    public sealed class QuestNode_MaidnoidMagnaContact : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            return campaign?.IsScenario == true
                && campaign.HasMilestone(
                    MaidnoidMilestone.MagnaSignalDetected)
                && !campaign.HasMilestone(
                    MaidnoidMilestone.MagnaContactEstablished)
                && MaidnoidChapterZeroUtility.HasPlayerCommandEndpoint();
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidMagnaContact
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    internal sealed class Dialog_MaidnoidMorganContact
        : Dialog_MaidnoidChoiceDialogue
    {
        public Dialog_MaidnoidMorganContact(
            int score,
            Action<int> onAccepted)
            : base(
                "chapter2.morgan.pa00_contact",
                "Mech_Morgan",
                "MaidnoidAdventures_MagnaContact_Title".Translate(),
                "MaidnoidAdventures_MagnaContact_Intro"
                    .Translate(Mathf.Max(0, score)),
                "Things/Pawn/Mechanoid/Morgan/Morgan_south",
                BuildChoices(),
                onAccepted,
                "MaidnoidAdventures_MagnaContact_Continue".Translate(),
                "Things/Pawn/Mechanoid/Morgan/Morgan_south",
                portraitPresentation:
                    MaidnoidPortraitPresentation.Silhouette)
        {
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices()
        {
            var tones = new[]
            {
                MaidnoidDialogueTone.Direct,
                MaidnoidDialogueTone.Warm,
                MaidnoidDialogueTone.Playful
            };
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < tones.Length; index++)
            {
                choices.Add(
                    new MaidnoidDialogueChoice(
                        ("MaidnoidAdventures_MagnaContact_Choice"
                            + (index + 1)).Translate(),
                        ("MaidnoidAdventures_MagnaContact_Reply"
                            + (index + 1)).Translate(),
                        tones[index]));
            }

            return choices;
        }
    }

    public sealed class QuestPart_MaidnoidMagnaArrival
        : QuestPartActivable
    {
        private const int RetryTicks = 2500;

        private bool dialogueAccepted;
        private bool completed;
        private bool dialogueQueued;
        private int nextGrantTick = -1;

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_MagnaArrival_Complete"
                        .Translate();
                }

                return dialogueAccepted
                    ? "MaidnoidAdventures_MagnaArrival_Inbound"
                        .Translate()
                    : "MaidnoidAdventures_MagnaArrival_Awaiting"
                        .Translate();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            if (!dialogueAccepted)
            {
                QueueDialogue();
                return;
            }

            if (MaidnoidMagnaChapterUtility.HasPlayerMagna())
            {
                completed = true;
                Complete();
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (nextGrantTick < 0 || now >= nextGrantTick)
            {
                MagnaFortressArrivalAdapter.TryGrantScenarioMagna();
                nextGrantTick = now + RetryTicks;
            }
        }

        private void QueueDialogue()
        {
            if (dialogueQueued)
            {
                return;
            }

            dialogueQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (dialogueAccepted || completed)
                {
                    dialogueQueued = false;
                    return;
                }

                Find.WindowStack.Add(
                    new Dialog_MaidnoidMagnaArrival(
                        MagnaFortressArrivalAdapter.ReadStoredMorganScore(),
                        AcceptArrival));
            });
        }

        private void AcceptArrival(int response)
        {
            if (dialogueAccepted || completed)
            {
                return;
            }

            dialogueAccepted = true;
            dialogueQueued = false;
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.MagnaArrivalUnlocked);
            MagnaFortressArrivalAdapter.TryGrantScenarioMagna();
            nextGrantTick =
                (Find.TickManager?.TicksGame ?? 0) + RetryTicks;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref dialogueAccepted,
                "dialogueAccepted",
                false);
            Scribe_Values.Look(ref completed, "completed", false);
            Scribe_Values.Look(
                ref nextGrantTick,
                "nextGrantTick",
                -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                dialogueQueued = false;
            }
        }
    }

    public sealed class QuestNode_MaidnoidMagnaArrival : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            return campaign?.IsScenario == true
                && campaign.HasMilestone(
                    MaidnoidMilestone.MagnaSignalStabilized)
                && !campaign.HasMilestone(
                    MaidnoidMilestone.MagnaArrivalUnlocked)
                && MaidnoidChapterZeroUtility.HasPlayerCommandEndpoint()
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidMagnaArrival
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    internal sealed class Dialog_MaidnoidMagnaArrival
        : Dialog_MaidnoidChoiceDialogue
    {
        // 모르건 장부의 잔액에 따라 첫인상이 갈린다.
        //
        // 경계값은 마그나 모드의 실제 상품 가격에서 잡았다(`MorganGachaUtil` 디컴파일).
        //   N   60~160, R 100~400, SR 600~2400, SSR 2500~6000
        //   SSR 안에서 명명 서브코어가 3600, 왕관 코드가 6000 이다.
        //
        // 처음에는 상한을 2000 으로 뒀으나 원작자가 "2천점은 생각보다 금방 모인다,
        // 보통은 넘길 것"이라고 알려 주어 올렸다. 2000 은 SR 중간이라 흔한 구간이다.
        // 감탄 분기는 SSR 에 손이 닿을 때여야 의미가 있으므로 명명 서브코어 가격에 맞춘다.
        // 하한도 함께 올렸다. SR 최저가(600)조차 버거운 수준이 "적음"이다.
        private const int LowScoreThreshold = 1000;
        private const int HighScoreThreshold = 3600;

        private static string IntroKeyFor(int score)
        {
            if (score < LowScoreThreshold)
            {
                return "MaidnoidAdventures_MagnaArrival_Intro_Low";
            }

            if (score >= HighScoreThreshold)
            {
                return "MaidnoidAdventures_MagnaArrival_Intro_High";
            }

            return "MaidnoidAdventures_MagnaArrival_Intro";
        }

        public Dialog_MaidnoidMagnaArrival(int score, Action<int> onAccepted)
            : base(
                "chapter2.magna.arrival",
                "Mech_Magna",
                "MaidnoidAdventures_MagnaArrival_Title".Translate(),
                IntroKeyFor(score).Translate(Mathf.Max(0, score)),
                "Things/Pawn/Mechanoid/Magna/Magna_south",
                BuildChoices(),
                onAccepted,
                "MaidnoidAdventures_MagnaArrival_Continue".Translate(),
                "Things/Pawn/Mechanoid/Magna/Magna_south",
                portraitPresentation:
                    MaidnoidPortraitPresentation.Silhouette)
        {
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices()
        {
            var tones = new[]
            {
                MaidnoidDialogueTone.Direct,
                MaidnoidDialogueTone.Warm,
                MaidnoidDialogueTone.Playful
            };
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < tones.Length; index++)
            {
                choices.Add(
                    new MaidnoidDialogueChoice(
                        ("MaidnoidAdventures_MagnaArrival_Choice"
                            + (index + 1)).Translate(),
                        ("MaidnoidAdventures_MagnaArrival_Reply"
                            + (index + 1)).Translate(),
                        tones[index]));
            }

            return choices;
        }
    }

    internal enum MaidnoidMagnaFieldTestStage
    {
        Warning,
        Active,
        Completed
    }

    public sealed class QuestPart_MaidnoidMagnaFieldTest
        : QuestPartActivable
    {
        private const int WarningTicks = 60000;
        private const int RetryTicks = 2500;

        private MaidnoidMagnaFieldTestStage stage;
        private Map targetMap;
        private int raidTick = -1;
        private bool warningSent;
        private List<Pawn> trackedRaiders = new List<Pawn>();

        public override string DescriptionPart
        {
            get
            {
                switch (stage)
                {
                    case MaidnoidMagnaFieldTestStage.Active:
                        return "MaidnoidAdventures_MagnaFieldTest_Active"
                            .Translate();
                    case MaidnoidMagnaFieldTestStage.Completed:
                        return "MaidnoidAdventures_MagnaFieldTest_Complete"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_MagnaFieldTest_Warning"
                            .Translate();
                }
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            if (stage == MaidnoidMagnaFieldTestStage.Warning)
            {
                PrepareRaid();
            }
            else if (stage == MaidnoidMagnaFieldTestStage.Active
                && WaveDefeated())
            {
                stage = MaidnoidMagnaFieldTestStage.Completed;
                trackedRaiders.Clear();
                MaidnoidCampaignThreatUtility.Release(
                    targetMap,
                    quest.id);
                Complete();
            }
        }

        private void PrepareRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (!MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                targetMap = Find.AnyPlayerHomeMap;
            }

            if (targetMap == null)
            {
                raidTick = now + RetryTicks;
                return;
            }

            MaidnoidCampaignThreatUtility.Reserve(targetMap, quest.id);
            if (!warningSent)
            {
                warningSent = true;
                raidTick = now + WarningTicks;
                Find.LetterStack?.ReceiveLetter(
                    "MaidnoidAdventures_MagnaFieldTest_BriefingLabel"
                        .Translate(),
                    "MaidnoidAdventures_MagnaFieldTest_BriefingText"
                        .Translate(),
                    LetterDefOf.ThreatSmall,
                    new TargetInfo(targetMap.Center, targetMap));
            }

            if (now < raidTick)
            {
                return;
            }

            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    MaidnoidMagnaChapterUtility.ShenlongFactionDefName);
            if (TryAdoptExistingRaid(faction))
            {
                return;
            }

            if (!MaidnoidCampaignThreatUtility.CanLaunch(
                    targetMap,
                    quest.id))
            {
                return;
            }

            if (!TryStartRaid(faction))
            {
                raidTick = now + RetryTicks;
            }
        }

        private bool TryStartRaid(Faction faction)
        {
            if (faction == null || targetMap == null)
            {
                return false;
            }

            var before = new HashSet<int>();
            var mapPawns = new List<Pawn>();
            CollectMapPawns(targetMap, mapPawns);
            for (int index = 0; index < mapPawns.Count; index++)
            {
                before.Add(mapPawns[index].thingIDNumber);
            }

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    targetMap);
            parms.faction = faction;
            parms.forced = true;
            parms.raidArrivalMode = MaidnoidRaidArrivalUtility.ResolveDef(
                MaidnoidRaidArrivalPolicy.EdgeDropGroups);
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.points =
                MaidnoidCampaignThreatUtility.ApplyChapterBudget(
                    parms.points,
                    1.35f,
                    850f,
                    2200f);

            if (!RimWorld.IncidentDefOf.RaidEnemy.Worker.TryExecute(
                    parms))
            {
                return false;
            }

            trackedRaiders.Clear();
            CollectMapPawns(targetMap, mapPawns);
            for (int index = 0; index < mapPawns.Count; index++)
            {
                Pawn pawn = mapPawns[index];
                if (!before.Contains(pawn.thingIDNumber)
                    && pawn.Faction == faction)
                {
                    trackedRaiders.Add(pawn);
                }
            }

            if (trackedRaiders.Count == 0)
            {
                return false;
            }

            stage = MaidnoidMagnaFieldTestStage.Active;
            raidTick = -1;
            return true;
        }

        // EdgeDropGroups는 사건 실행 직후 폰을 지도에 Spawn하지 않고
        // DropPodIncoming의 ThingOwner 안에 둔다. 지도에 직접 스폰된 폰만 보면
        // 성공한 강하를 실패로 오인해 같은 습격을 계속 재발주하게 된다.
        private static void CollectMapPawns(Map map, List<Pawn> pawns)
        {
            pawns.Clear();
            if (!MaidnoidMapValidity.Exists(map))
            {
                return;
            }

            ThingOwnerUtility.GetAllThingsRecursively(
                map,
                ThingRequest.ForGroup(ThingRequestGroup.Pawn),
                pawns,
                allowUnreal: true,
                passCheck: null,
                alsoGetSpawnedThings: true);
        }

        // 구버전에서 포드 내부 병력을 놓쳐 Warning 단계에 남은 저장을 회복한다.
        // 다음 재시도 시점에 이미 지도에 도착했거나 아직 포드 안에 있는 셴롱 병력을
        // 이 퀘스트의 단일 웨이브로 인계받아 추가 강하를 막는다.
        private bool TryAdoptExistingRaid(Faction faction)
        {
            if (faction == null || targetMap == null)
            {
                return false;
            }

            var candidates = new List<Pawn>();
            CollectMapPawns(targetMap, candidates);
            trackedRaiders.Clear();
            for (int index = 0; index < candidates.Count; index++)
            {
                Pawn pawn = candidates[index];
                if (pawn?.Faction == faction
                    && !pawn.Destroyed
                    && !pawn.Dead
                    && !pawn.Downed)
                {
                    trackedRaiders.Add(pawn);
                }
            }

            if (trackedRaiders.Count == 0)
            {
                return false;
            }

            stage = MaidnoidMagnaFieldTestStage.Active;
            raidTick = -1;
            return true;
        }

        private bool WaveDefeated()
        {
            if (trackedRaiders == null || trackedRaiders.Count == 0)
            {
                return true;
            }

            for (int index = trackedRaiders.Count - 1;
                 index >= 0;
                 index--)
            {
                Pawn pawn = trackedRaiders[index];
                Map pawnMap = pawn?.MapHeld;
                if (pawn != null && pawnMap == null)
                {
                    pawnMap = ThingOwnerUtility.GetRootMap(pawn);
                }

                if (pawn == null
                    || pawn.Destroyed
                    || pawn.Dead
                    || pawn.Downed
                    || pawnMap != targetMap
                    || pawn.Faction == Faction.OfPlayer)
                {
                    trackedRaiders.RemoveAt(index);
                }
            }

            return trackedRaiders.Count == 0;
        }

        public override void Cleanup()
        {
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            base.Cleanup();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidMagnaFieldTestStage.Warning);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref raidTick, "raidTick", -1);
            Scribe_Values.Look(ref warningSent, "warningSent", false);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trackedRaiders ??= new List<Pawn>();
            }
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            warningSent = true;
            raidTick = (Find.TickManager?.TicksGame ?? 0) + 60;
        }
    }

    public sealed class QuestNode_MaidnoidMagnaFieldTest : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            return campaign?.IsScenario == true
                && campaign.HasMilestone(
                    MaidnoidMilestone.MagnaArrivalUnlocked)
                && !campaign.HasMilestone(
                    MaidnoidMilestone.MagnaFieldTestCompleted)
                && MaidnoidMagnaChapterUtility
                    .FindPlayerMagnaOnHomeMap() != null
                && MaidnoidChapterOneUtility.FindLivingFaction(
                    MaidnoidMagnaChapterUtility
                        .ShenlongFactionDefName) != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidMagnaFieldTest
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public static class MaidnoidMagnaChapterDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "3장 1편: PA-00의 호출 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueContact()
        {
            ShowResult(
                MaidnoidMagnaChapterUtility.TrySchedule(
                    MaidnoidMagnaChapterUtility.ContactQuestDefName));
        }

        [DebugAction(
            "Maidnoid Adventures",
            "3장 4편: 작은 몸의 거함 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueArrival()
        {
            ShowResult(
                MaidnoidMagnaChapterUtility.TrySchedule(
                    MaidnoidMagnaChapterUtility.ArrivalQuestDefName));
        }

        [DebugAction(
            "Maidnoid Adventures",
            "3장 5편: 첫 포격선 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueFieldTest()
        {
            ShowResult(
                MaidnoidMagnaChapterUtility.TrySchedule(
                    MaidnoidMagnaChapterUtility.FieldTestQuestDefName));
        }

        private static void ShowResult(bool scheduled)
        {
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_MagnaDebug_Issued".Translate()
                    : "MaidnoidAdventures_MagnaDebug_Failed".Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
