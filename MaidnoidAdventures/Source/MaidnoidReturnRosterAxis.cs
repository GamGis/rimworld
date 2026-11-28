using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MaidnoidAdventures
{
    // ============================================================
    //  본편 연결축 `회수 목록에 없는 이름`
    //
    //  원고는 MAdocuments/MA_SCENARIO_BEATS.md 1.8절이 정본이다.
    //
    //  [구조]
    //  이 축의 편은 전투도 현장도 없는 대화 한 장면이다. 그래서 다른 본편 편처럼
    //  단계 기계를 두지 않고, 임무가 열리면 대화를 띄우고 선택이 끝나면 완료한다.
    //
    //  두 편이 같은 모양이므로 QuestPart 하나를 문자열 키로 매개변수화했다. 편마다
    //  클래스를 늘리면 같은 코드가 두 벌이 되고, 나중에 세 편이 더 들어올 때 다섯 벌이 된다.
    //
    //  [다음 장과의 연결]
    //  1장 10편은 원고대로 2장 1편의 선행 편이며, 나머지 편은 각 장의 마지막 본편 뒤에
    //  병렬로 열린다. 자세한 배경은 ReturnRosterAxis.xml 머리 주석 참고.
    // ============================================================

    /// <summary>
    /// 대화 한 장면으로 끝나는 연결축 편. 열리면 대화를 띄우고 선택이 끝나면 완료한다.
    /// </summary>
    public class QuestPart_MaidnoidReturnRosterScene : QuestPartActivable
    {
        // 번역 키 접두사. `<접두사>_Title`, `_Intro`, `_Choice1`~`3`,
        // `_Reply1`~`3`, `_CompleteLabel`, `_CompleteText` 를 찾는다.
        public string keyPrefix;
        public string speakerDefName;
        public string portraitPath;

        private const int ChoiceCount = 3;

        private bool dialogueShown;
        private int chosenResponse = -1;

        public override string DescriptionPart =>
            dialogueShown
                ? (keyPrefix + "_Waiting").Translate()
                : (keyPrefix + "_Pending").Translate();

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            dialogueShown = false;
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (dialogueShown || State != QuestPartState.Enabled) return;
            if (Find.AnyPlayerHomeMap == null) return;

            // 창을 겹쳐 띄우지 않는다. 다른 대화가 열려 있으면 다음 틱에 다시 본다.
            if (Find.WindowStack?.WindowOfType<Dialog_MaidnoidChoiceDialogue>()
                != null)
            {
                return;
            }

            dialogueShown = true;
            ShowDialogue();
        }

        private void ShowDialogue()
        {
            var choices = new List<MaidnoidDialogueChoice>();
            for (int i = 1; i <= ChoiceCount; i++)
            {
                choices.Add(new MaidnoidDialogueChoice(
                    (keyPrefix + "_Choice" + i).Translate(),
                    (keyPrefix + "_Reply" + i).Translate(),
                    MaidnoidDialogueTone.Direct));
            }

            Find.WindowStack.Add(new Dialog_MaidnoidChoiceDialogue(
                keyPrefix + "." + (quest?.id ?? 0),
                speakerDefName,
                (keyPrefix + "_Title").Translate(),
                (keyPrefix + "_Intro").Translate(),
                portraitPath,
                choices,
                OnChoiceAccepted));
        }

        private void OnChoiceAccepted(int selected)
        {
            // 세 선택 모두 같은 완료로 이어진다. 어느 것을 골랐는지만 남긴다.
            chosenResponse = selected;

            Find.LetterStack.ReceiveLetter(
                (keyPrefix + "_CompleteLabel").Translate(),
                (keyPrefix + "_CompleteText").Translate(),
                LetterDefOf.PositiveEvent);

            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref keyPrefix, "keyPrefix");
            Scribe_Values.Look(ref speakerDefName, "speakerDefName");
            Scribe_Values.Look(ref portraitPath, "portraitPath");
            Scribe_Values.Look(ref dialogueShown, "dialogueShown", false);
            Scribe_Values.Look(ref chosenResponse, "chosenResponse", -1);
        }
    }

    /// <summary>
    /// 연결축 편의 공통 QuestNode. 하위 클래스가 키와 화자만 정한다.
    /// </summary>
    public abstract class QuestNode_MaidnoidReturnRosterScene : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected abstract string KeyPrefix { get; }
        protected abstract string SpeakerDefName { get; }
        protected abstract string PortraitPath { get; }
        protected abstract MaidnoidMilestone RequiredMilestone { get; }
        protected abstract MaidnoidMilestone BlockingMilestone { get; }

        /// <summary>
        /// 이 편의 시점이 이미 지났다고 볼 마일스톤.
        ///
        /// 나머지 연결축 편은 다음 장을 막지 않으려고 병렬로 열린다. 1장 10편도
        /// 업데이트 전 진행 저장에서 시점이 지난 장면으로 되살아나지 않아야 한다.
        /// 그래서 장면이 가리키는 순간이 지난 저장에서는 열지 않는다.
        /// </summary>
        protected abstract MaidnoidMilestone ExpiredMilestone { get; }

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(RequiredMilestone)
                && !progress.HasMilestone(BlockingMilestone)
                && !progress.HasMilestone(ExpiredMilestone)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidReturnRosterScene
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                keyPrefix = KeyPrefix,
                speakerDefName = SpeakerDefName,
                portraitPath = PortraitPath
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    /// <summary>1장 10편 - 명단의 첫 줄. 솔티라이언이 귀환 명단을 만든다.</summary>
    public sealed class QuestNode_MaidnoidReturnRoster
        : QuestNode_MaidnoidReturnRosterScene
    {
        protected override string KeyPrefix =>
            "MaidnoidAdventures_ReturnRoster_FirstLine";
        protected override string SpeakerDefName => "Mech_Sortie";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Sortie/Sortie_south";
        protected override MaidnoidMilestone RequiredMilestone =>
            MaidnoidMilestone.SortieFieldDeploymentCompleted;
        protected override MaidnoidMilestone BlockingMilestone =>
            MaidnoidMilestone.ReturnRosterOpened;

        // 2장을 끝낸 구세이브에는 열지 않는다. 신규 진행에서는 2장 1편이 이 편의
        // 완료를 기다리므로 함께 발행되지 않는다.
        protected override MaidnoidMilestone ExpiredMilestone =>
            MaidnoidMilestone.AzurChapterTwoCompleted;
    }

    /// <summary>3장 6편 - ST-06의 소유권. 마그나가 직접 잔류 의사를 밝힌다.</summary>
    public sealed class QuestNode_MaidnoidMagnaOwnership
        : QuestNode_MaidnoidReturnRosterScene
    {
        protected override string KeyPrefix =>
            "MaidnoidAdventures_ReturnRoster_MagnaOwnership";
        protected override string SpeakerDefName => "Mech_Magna";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Magna/Magna_south";
        protected override MaidnoidMilestone RequiredMilestone =>
            MaidnoidMilestone.MagnaChapterTwoCompleted;
        protected override MaidnoidMilestone BlockingMilestone =>
            MaidnoidMilestone.MagnaOwnershipDeclared;

        // 4장 부관 편제가 갖춰진 저장에는 열지 않는다. 3장 5편 직후의 장면이다.
        protected override MaidnoidMilestone ExpiredMilestone =>
            MaidnoidMilestone.SortieShieldSquadUnlocked;
    }

    // ============================================================
    //  4장 8편 - 퇴로의 가격
    //
    //  선택 목표는 대화 선택이 아니라 실제 현장 참가 폰으로 판정한다(원고 검토
    //  항목). 수송대가 무너진 순간 현장에 서 있던 플레이어 기체 중 장급이 하나도
    //  없으면 달성이다.
    //
    //  그레이스와 신더 채리엇은 부관급이므로 데려가도 달성에 지장이 없다. 원고가
    //  요구하는 그림이 `장급을 정착지에 남겨 둔 채 중형 편제가 스스로 끝낸다`이기
    //  때문이다.
    // ============================================================

    /// <summary>
    /// 지정한 지도에 장급 기체가 한 기도 없으면 마일스톤을 남기고 별도 편지를 띄운다.
    /// </summary>
    public class QuestPart_MaidnoidCommanderFreeCheck : QuestPart
    {
        public string inSignal;
        public MapParent mapParent;
        public MaidnoidMilestone milestone;
        public string letterLabelKey;
        public string letterTextKey;

        // 장급·고위 기체. 각 장을 이끄는 오리지널과 별도 서사를 가진 상위 기체다.
        // 부관급(그레이스, 신더 채리엇, 세이렌)과 양산형은 여기에 넣지 않는다.
        private static readonly HashSet<string> CommanderDefNames =
            new HashSet<string>
            {
                "Mech_Sortie",
                "Mech_SortieBuster",
                "Mech_Azurtrail",
                "Mech_DARaven",
                "Mech_Magna",
                "Mech_Steelvivian",
                "Mech_VivianX",
                "Mech_Marina",
                "Mech_MarinaX",
                "Mech_Phantomsail",
                "Mech_PhantomX",
                "Mech_Magellan"
            };

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (mapParent != null)
                {
                    yield return mapParent;
                }
            }
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal)
            {
                return;
            }

            Map map = mapParent?.Map;
            if (map == null || HasCommanderPresent(map))
            {
                return;
            }

            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(milestone);
            if (letterLabelKey.NullOrEmpty() || letterTextKey.NullOrEmpty())
            {
                return;
            }

            Find.LetterStack.ReceiveLetter(
                letterLabelKey.Translate(),
                letterTextKey.Translate(),
                LetterDefOf.PositiveEvent);
        }

        private static bool HasCommanderPresent(Map map)
        {
            return FirstCommanderPresent(map) != null;
        }

        internal static Pawn FirstCommanderPresent(Map map)
        {
            Faction player = Faction.OfPlayer;
            IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null)
            {
                return null;
            }

            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == player
                    && pawn.def != null
                    && CommanderDefNames.Contains(pawn.def.defName))
                {
                    return pawn;
                }
            }

            return null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref milestone, "milestone");
            Scribe_Values.Look(ref letterLabelKey, "letterLabelKey");
            Scribe_Values.Look(ref letterTextKey, "letterTextKey");
        }
    }

    public sealed class QuestNode_MaidnoidCommanderFreeCheck : QuestNode
    {
        public SlateRef<string> inSignal;
        public SlateRef<MapParent> mapParent;
        public MaidnoidMilestone milestone;
        public SlateRef<string> letterLabelKey;
        public SlateRef<string> letterTextKey;

        protected override bool TestRunInt(Slate slate)
        {
            return milestone != MaidnoidMilestone.None
                && !inSignal.GetValue(slate).NullOrEmpty();
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            RimWorld.QuestGen.QuestGen.quest.AddPart(
                new QuestPart_MaidnoidCommanderFreeCheck
                {
                    inSignal = QuestGenUtility.HardcodedSignalWithQuestID(
                        inSignal.GetValue(slate)),
                    mapParent = mapParent.GetValue(slate),
                    milestone = milestone,
                    letterLabelKey = letterLabelKey.GetValue(slate),
                    letterTextKey = letterTextKey.GetValue(slate)
                });
        }
    }

    // ============================================================
    //  4장 8편 작전 지시
    //
    //  브리핑 대화의 세 선택지가 작전 지시가 된다.
    //   1. 부관 편제 서약: 장급 기체가 수송대 현장 맵에 한 번이라도 들어오면
    //      서약이 깨진다. 지킨 채 수송대를 끊으면 4장 9편 신 셴롱 후속대 ×0.70.
    //   2. 지휘관 투입 허가: 현장 맵이 생성되기 전에 거점 위협을 ×0.85로 낮춘다.
    //      대신 선택 목표는 없다.
    //   3. 배차표 복사: 싸우지 않고 끝난다(퀘스트 XML이 종료를 맡는다).
    //      4장 9편 신 셴롱 후속대가 강하 대신 가장자리로 걸어 들어온다.
    //  지시를 받지 못한 경우(대화 전 구세이브 등)는 예전 규칙대로 수송대가 무너진
    //  순간 장급이 없으면 ×0.85를 기록한다.
    // ============================================================
    public sealed class QuestPart_MaidnoidConvoyOrder : QuestPartActivable
    {
        private enum ConvoyOrder
        {
            None,
            Pledge,
            Commit,
            Intel
        }

        private const int PledgeCheckInterval = 250;

        public string inSignalPledge;
        public string inSignalCommit;
        public string inSignalIntel;
        public string inSignalCollapse;
        public MapParent site;
        public float commitThreatFactor = 0.85f;

        private ConvoyOrder order;
        private bool pledgeBroken;
        private bool commitApplied;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (site != null)
                {
                    yield return site;
                }
            }
        }

        public override string DescriptionPart
        {
            get
            {
                switch (order)
                {
                    case ConvoyOrder.Pledge:
                        return (pledgeBroken
                            ? "MaidnoidAdventures_ConvoyOrder_PledgeBrokenStatus"
                            : "MaidnoidAdventures_ConvoyOrder_PledgeStatus").Translate();
                    case ConvoyOrder.Commit:
                        return "MaidnoidAdventures_ConvoyOrder_CommitStatus".Translate();
                    default:
                        return null;
                }
            }
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == inSignalPledge)
            {
                order = ConvoyOrder.Pledge;
                Messages.Message(
                    "MaidnoidAdventures_ConvoyOrder_PledgeSet".Translate(),
                    site,
                    MessageTypeDefOf.NeutralEvent,
                    false);
            }
            else if (signal.tag == inSignalCommit)
            {
                order = ConvoyOrder.Commit;
                ApplyCommitThreat();
            }
            else if (signal.tag == inSignalIntel)
            {
                order = ConvoyOrder.Intel;
                MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                    MaidnoidMilestone.ReturnRosterConvoyIntel);
            }
            else if (signal.tag == inSignalCollapse)
            {
                EvaluateCollapse();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (order != ConvoyOrder.Pledge
                || pledgeBroken
                || Find.TickManager == null
                || Find.TickManager.TicksGame % PledgeCheckInterval
                    != quest.id % PledgeCheckInterval)
            {
                return;
            }

            Pawn commander =
                QuestPart_MaidnoidCommanderFreeCheck.FirstCommanderPresent(
                    site?.Map);
            if (commander == null)
            {
                return;
            }

            pledgeBroken = true;
            Find.LetterStack.ReceiveLetter(
                "MaidnoidAdventures_ConvoyOrder_PledgeBrokenLabel".Translate(),
                "MaidnoidAdventures_ConvoyOrder_PledgeBrokenText".Translate(
                    commander.LabelShortCap),
                LetterDefOf.NegativeEvent,
                commander);
        }

        private void ApplyCommitThreat()
        {
            if (commitApplied)
            {
                return;
            }

            commitApplied = true;
            // The convoy map is generated on arrival, so lowering the stored threat
            // before then shrinks the garrison the ranked outpost will build.
            if (site is Site convoySite && !convoySite.HasMap)
            {
                foreach (SitePart part in convoySite.parts)
                {
                    if (part?.parms != null)
                    {
                        part.parms.threatPoints *= commitThreatFactor;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_ConvoyOrder_CommitSet".Translate(),
                site,
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        private void EvaluateCollapse()
        {
            Map map = site?.Map;
            if (map == null)
            {
                return;
            }

            bool commanderFree =
                QuestPart_MaidnoidCommanderFreeCheck.FirstCommanderPresent(map)
                    == null;
            MaidnoidMilestone reward;
            if (order == ConvoyOrder.Pledge && !pledgeBroken && commanderFree)
            {
                reward = MaidnoidMilestone.ReturnRosterConvoyPledgeKept;
            }
            else if (order == ConvoyOrder.None && commanderFree)
            {
                reward = MaidnoidMilestone.ReturnRosterConvoyCommanderFree;
            }
            else
            {
                return;
            }

            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(reward);
            Find.LetterStack.ReceiveLetter(
                "MaidnoidAdventures_ReturnRoster_ConvoyPrice_CleanLabel"
                    .Translate(),
                (reward == MaidnoidMilestone.ReturnRosterConvoyPledgeKept
                    ? "MaidnoidAdventures_ConvoyOrder_PledgeKeptText"
                    : "MaidnoidAdventures_ReturnRoster_ConvoyPrice_CleanText")
                    .Translate(),
                LetterDefOf.PositiveEvent,
                site);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignalPledge, "inSignalPledge");
            Scribe_Values.Look(ref inSignalCommit, "inSignalCommit");
            Scribe_Values.Look(ref inSignalIntel, "inSignalIntel");
            Scribe_Values.Look(ref inSignalCollapse, "inSignalCollapse");
            Scribe_References.Look(ref site, "site");
            Scribe_Values.Look(
                ref commitThreatFactor,
                "commitThreatFactor",
                0.85f);
            Scribe_Values.Look(ref order, "order", ConvoyOrder.None);
            Scribe_Values.Look(ref pledgeBroken, "pledgeBroken", false);
            Scribe_Values.Look(ref commitApplied, "commitApplied", false);
        }
    }

    public sealed class QuestNode_MaidnoidConvoyOrder : QuestNode
    {
        public SlateRef<MapParent> site;
        public SlateRef<string> inSignalPledge;
        public SlateRef<string> inSignalCommit;
        public SlateRef<string> inSignalIntel;
        public SlateRef<string> inSignalCollapse;
        public float commitThreatFactor = 0.85f;

        protected override bool TestRunInt(Slate slate)
        {
            return site.GetValue(slate) != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            RimWorld.QuestGen.QuestGen.quest.AddPart(
                new QuestPart_MaidnoidConvoyOrder
                {
                    inSignalEnable =
                        RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                    site = site.GetValue(slate),
                    inSignalPledge = Hardcoded(inSignalPledge, slate),
                    inSignalCommit = Hardcoded(inSignalCommit, slate),
                    inSignalIntel = Hardcoded(inSignalIntel, slate),
                    inSignalCollapse = Hardcoded(inSignalCollapse, slate),
                    commitThreatFactor = commitThreatFactor
                });
        }

        private static string Hardcoded(SlateRef<string> signal, Slate slate)
        {
            string value = signal.GetValue(slate);
            return value.NullOrEmpty()
                ? null
                : QuestGenUtility.HardcodedSignalWithQuestID(value);
        }
    }

    /// <summary>
    /// 키와 화자를 XML에서 받는 연결축 편. 편마다 클래스를 늘리지 않는다.
    ///
    /// 선행·차단 판정은 <see cref="MaidnoidScenarioQuestExtension"/>이 맡는다.
    /// 이미 지나간 장면을 뒤늦게 띄우지 않는 만료 판정도 같은 확장의
    /// `blockedByMilestones` 목록으로 처리하므로 여기서 다시 검사하지 않는다.
    /// </summary>
    public sealed class QuestNode_MaidnoidReturnRosterKeyed : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public string keyPrefix;
        public string speakerDefName;
        public string portraitPath;

        protected override bool TestRunInt(Slate slate)
        {
            return !keyPrefix.NullOrEmpty()
                && MaidnoidCampaignUtility.Progress?.IsScenario == true
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidReturnRosterScene
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                keyPrefix = keyPrefix,
                speakerDefName = speakerDefName,
                portraitPath = portraitPath
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }
}
