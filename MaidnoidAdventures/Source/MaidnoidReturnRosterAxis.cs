using System;
using System.Collections.Generic;
using RimWorld;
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
    //  [왜 다음 장을 열지 않는가]
    //  각 장의 마지막 본편 뒤에 병렬로 열리고, 아무 편도 이 축의 마일스톤을 선행 조건으로
    //  요구하지 않는다. 이 축을 건너뛰어도 캠페인 진행이 막히지 않는다. 자세한 배경은
    //  ReturnRosterAxis.xml 머리 주석 참고.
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
        /// 이 축은 다음 장을 막지 않으려고 병렬로 열린다. 그 대가로, 아무 제약이 없으면
        /// 캠페인을 이미 끝낸 저장에도 1장 이야기가 뜬다(사용자 제보로 확인). 장면이
        /// 가리키는 순간이 지난 저장에서는 열지 않는다.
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

        // 2장을 끝낸 저장에는 열지 않는다. 1장 9편 직후의 장면이기 때문이다.
        // 2장 1편(AzurLinkEstablished)이 아니라 2장 완료를 기준으로 삼아,
        // 두 임무가 같이 떠 있는 동안 어느 것을 먼저 해도 놓치지 않게 한다.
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
}
