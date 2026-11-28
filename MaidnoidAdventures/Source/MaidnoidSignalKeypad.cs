using System;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    // 2-7의 잠긴 송신원 기록. 입력 중인 글자는 창을 닫으면 버려진다.
    // 퀘스트 완료 상태만 기존 QuestPart가 저장하므로 중단·재시도가 안전하다.
    internal sealed class Dialog_MaidnoidSignalKeypad : Window
    {
        private const string AccessCode = "EVAC";
        private const string Noise = "QEMVRATCPZKD";
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        private readonly Action onSolved;
        private string entered = string.Empty;
        private bool wrongCode;

        public override Vector2 InitialSize => new Vector2(720f, 630f);

        public Dialog_MaidnoidSignalKeypad(Action onSolved)
        {
            this.onSolved = onSolved;
            doCloseX = true;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            onlyOneOfTypeAllowed = true;
            forcePause = true;
            absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 36f),
                "MaidnoidAdventures_AzurKeypad_Title".Translate());

            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(inRect.x, inRect.y + 46f, inRect.width, 64f),
                "MaidnoidAdventures_AzurKeypad_Intro".Translate());
            Widgets.Label(
                new Rect(inRect.x, inRect.y + 118f, inRect.width, 28f),
                "MaidnoidAdventures_AzurKeypad_Hint".Translate());

            DrawSignal(new Rect(
                inRect.x,
                inRect.y + 154f,
                inRect.width,
                46f));

            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(
                new Rect(inRect.x, inRect.y + 216f, inRect.width, 46f),
                entered.PadRight(AccessCode.Length, '_'));
            Text.Anchor = TextAnchor.UpperLeft;

            if (wrongCode)
            {
                GUI.color = new Color(1f, 0.55f, 0.5f);
                Widgets.Label(
                    new Rect(inRect.x, inRect.y + 272f, inRect.width, 27f),
                    "MaidnoidAdventures_AzurKeypad_Wrong".Translate());
                GUI.color = Color.white;
            }

            DrawKeypad(new Rect(
                inRect.x,
                inRect.y + 305f,
                inRect.width,
                211f));

            float buttonWidth = (inRect.width - 20f) / 3f;
            float footerY = inRect.y + 530f;
            if (Widgets.ButtonText(
                    new Rect(inRect.x, footerY, buttonWidth, 40f),
                    "MaidnoidAdventures_AzurKeypad_Backspace".Translate())
                && entered.Length > 0)
            {
                entered = entered.Substring(0, entered.Length - 1);
                wrongCode = false;
            }

            if (Widgets.ButtonText(
                    new Rect(
                        inRect.x + buttonWidth + 10f,
                        footerY,
                        buttonWidth,
                        40f),
                    "MaidnoidAdventures_AzurKeypad_Clear".Translate()))
            {
                entered = string.Empty;
                wrongCode = false;
            }

            if (Widgets.ButtonText(
                    new Rect(
                        inRect.x + (buttonWidth + 10f) * 2f,
                        footerY,
                        buttonWidth,
                        40f),
                    "MaidnoidAdventures_AzurKeypad_Confirm".Translate()))
            {
                Confirm();
            }
        }

        private static void DrawSignal(Rect area)
        {
            const float cellWidth = 42f;
            const float gap = 8f;
            float totalWidth = Noise.Length * cellWidth
                + (Noise.Length - 1) * gap;
            float left = area.x + (area.width - totalWidth) * 0.5f;

            Text.Anchor = TextAnchor.MiddleCenter;
            for (int index = 0; index < Noise.Length; index++)
            {
                Rect cell = new Rect(
                    left + index * (cellWidth + gap),
                    area.y,
                    cellWidth,
                    area.height);
                bool clue = index == 1 || index == 3
                    || index == 5 || index == 7;
                bool glowing = clue && Mouse.IsOver(cell);
                Widgets.DrawBoxSolid(
                    cell,
                    glowing
                        ? new Color(0.26f, 0.29f, 0.19f)
                        : new Color(0.10f, 0.12f, 0.14f));
                GUI.color = glowing
                    ? new Color(1f, 0.94f, 0.55f)
                    : new Color(0.43f, 0.47f, 0.48f);
                Widgets.Label(cell, Noise[index].ToString());
            }

            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawKeypad(Rect area)
        {
            const int columns = 7;
            const float buttonWidth = 48f;
            const float buttonHeight = 43f;
            const float gap = 8f;
            float rowWidth = columns * buttonWidth
                + (columns - 1) * gap;
            float left = area.x + (area.width - rowWidth) * 0.5f;

            for (int index = 0; index < Alphabet.Length; index++)
            {
                int row = index / columns;
                int column = index % columns;
                Rect button = new Rect(
                    left + column * (buttonWidth + gap),
                    area.y + row * (buttonHeight + gap),
                    buttonWidth,
                    buttonHeight);
                if (Widgets.ButtonText(
                        button,
                        Alphabet[index].ToString())
                    && entered.Length < AccessCode.Length)
                {
                    entered += Alphabet[index];
                    wrongCode = false;
                }
            }
        }

        private void Confirm()
        {
            if (entered.Length != AccessCode.Length
                || !string.Equals(
                    entered,
                    AccessCode,
                    StringComparison.Ordinal))
            {
                entered = string.Empty;
                wrongCode = true;
                return;
            }

            Close();
            onSolved?.Invoke();
        }
    }
}
