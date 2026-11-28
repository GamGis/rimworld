using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    internal sealed class MaidDirectoryWindow : Window
    {
        private readonly List<MaidProfileDef> profiles;
        private MaidProfileDef selected;
        private Vector2 rosterScroll;
        private Vector2 detailScroll;

        public override Vector2 InitialSize => new Vector2(1100f, 700f);

        public MaidDirectoryWindow(MaidProfileDef initial)
        {
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            profiles = DefDatabase<MaidProfileDef>.AllDefsListForReading
                .Where(p => p.department?.maker != null && p.pawnKind?.race != null)
                .OrderBy(p => p.department.maker.sortOrder).ThenBy(p => p.department.maker.defName, StringComparer.Ordinal)
                .ThenBy(p => p.department.sortOrder).ThenBy(p => p.department.defName, StringComparer.Ordinal)
                .ThenBy(p => p.sortOrder).ThenBy(p => p.defName, StringComparer.Ordinal).ToList();
            selected = profiles.Contains(initial) ? initial : profiles.FirstOrDefault();
        }

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width - 35f, 35f), "MW_DirectoryTitle".Translate());
            Text.Font = GameFont.Small;
            var roster = new Rect(rect.x, rect.y + 44f, 265f, rect.height - 44f);
            var detail = new Rect(roster.xMax + 14f, roster.y, rect.width - roster.width - 14f, roster.height);
            DrawRoster(roster);
            if (selected == null) Widgets.Label(detail, "MW_EmptyDirectory".Translate());
            else DrawDetail(detail, selected);
        }

        private void DrawRoster(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(10f);
            float height = 0f;
            MakerDef previousMaker = null;
            DepartmentDef previousDepartment = null;
            foreach (MaidProfileDef profile in profiles)
            {
                if (previousMaker != profile.department.maker) height += 38f;
                if (previousDepartment != profile.department) height += 28f;
                height += 37f;
                previousMaker = profile.department.maker;
                previousDepartment = profile.department;
            }
            var view = new Rect(0f, 0f, inner.width - 18f, Math.Max(inner.height, height));
            Widgets.BeginScrollView(inner, ref rosterScroll, view);
            float y = 0f;
            previousMaker = null;
            previousDepartment = null;
            foreach (MaidProfileDef profile in profiles)
            {
                if (previousMaker != profile.department.maker)
                {
                    Widgets.Label(new Rect(0f, y + 8f, view.width, 28f), profile.department.maker.LabelCap);
                    y += 38f;
                }
                if (previousDepartment != profile.department)
                {
                    Widgets.Label(new Rect(10f, y, view.width - 10f, 26f), profile.department.LabelCap);
                    y += 28f;
                }
                var button = new Rect(18f, y, view.width - 18f, 32f);
                if (profile == selected) Widgets.DrawHighlightSelected(button);
                if (Widgets.ButtonText(button, profile.LabelCap)) { selected = profile; detailScroll = Vector2.zero; }
                y += 37f;
                previousMaker = profile.department.maker;
                previousDepartment = profile.department;
            }
            Widgets.EndScrollView();
        }

        private void DrawDetail(Rect rect, MaidProfileDef profile)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(14f);
            const float TalentIconSize = 60f;
            float headerWidth = inner.width - TalentIconSize - 8f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, inner.y, headerWidth, 32f), profile.LabelCap);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(inner.x, inner.y + 36f, headerWidth, 28f),
                "MW_Affiliation".Translate(profile.department.maker.LabelCap, profile.department.LabelCap));
            Widgets.Label(new Rect(inner.x, inner.y + 66f, headerWidth, 28f), "MW_Role".Translate(profile.role));

            Texture2D talentIcon = string.IsNullOrEmpty(profile.talentIconPath)
                ? null : ContentFinder<Texture2D>.Get(profile.talentIconPath, false);
            if (talentIcon != null)
            {
                var iconRect = new Rect(inner.xMax - TalentIconSize, inner.y, TalentIconSize, TalentIconSize);
                Widgets.DrawTextureFitted(iconRect, talentIcon, 1f);
                if (!string.IsNullOrEmpty(profile.talent))
                    TooltipHandler.TipRegion(iconRect, "MW_Talent".Translate(profile.talent) + "\n\n" + profile.talentDescription);
            }

            var portrait = new Rect(inner.x, inner.y + 102f, 225f, 290f);
            Texture2D texture = ContentFinder<Texture2D>.Get(profile.portraitPath, false);
            if (texture != null) Widgets.DrawTextureFitted(portrait, texture, 1f);

            var body = new Rect(portrait.xMax + 14f, portrait.y, inner.width - portrait.width - 14f, inner.height - 156f);
            string text = DetailText(profile);
            var view = new Rect(0f, 0f, body.width - 18f, Math.Max(body.height, Text.CalcHeight(text, body.width - 18f)));
            Widgets.BeginScrollView(body, ref detailScroll, view);
            Widgets.Label(view, text);
            Widgets.EndScrollView();

            float y = inner.yMax - 38f;
            if (Widgets.ButtonText(new Rect(inner.x, y, 130f, 34f), "MW_Greeting".Translate()))
                Find.WindowStack.Add(new Dialog_MessageBox(profile.greeting, title: profile.LabelCap));
            if (Widgets.ButtonText(new Rect(inner.x + 140f, y, 130f, 34f), "MW_Stats".Translate()))
                Find.WindowStack.Add(new Dialog_InfoCard(profile.pawnKind.race));
            if (profile.sister != null && profiles.Contains(profile.sister) &&
                Widgets.ButtonText(new Rect(inner.x + 280f, y, inner.width - 280f, 34f), "MW_Sister".Translate(profile.sister.LabelCap)))
            { selected = profile.sister; detailScroll = Vector2.zero; }
        }

        // 바닐라 작업 유형에는 label이 없다. 작업 탭 열 이름인 labelShort를 쓰고,
        // 그것도 비운 모드 작업 유형은 다른 표기로 내려간다.
        private static string WorkTypeName(WorkTypeDef work)
        {
            string name = work.labelShort;
            if (name.NullOrEmpty()) name = work.gerundLabel;
            if (name.NullOrEmpty()) name = work.pawnLabel;
            if (name.NullOrEmpty()) name = work.label;
            if (name.NullOrEmpty()) name = work.defName;
            return name.CapitalizeFirst();
        }

        private static string DetailText(MaidProfileDef profile)
        {
            var text = new StringBuilder();
            if (!string.IsNullOrEmpty(profile.grade)) text.Append("MW_Grade".Translate(profile.grade)).Append("\n");
            if (!string.IsNullOrEmpty(profile.talent))
            {
                text.Append("MW_Talent".Translate(profile.talent)).Append("\n");
                if (!string.IsNullOrEmpty(profile.talentDescription)) text.Append(profile.talentDescription).Append("\n");
            }
            if (text.Length > 0) text.Append("\n");
            text.Append(profile.description ?? string.Empty);
            var work = profile.pawnKind.race.race?.mechEnabledWorkTypes?.Where(w => w.visible).ToList();
            if (work != null && work.Count > 0)
                text.Append("\n\n").Append("MW_WorkTypes".Translate(string.Join(", ", work.Select(WorkTypeName).ToArray())));
            if (profile.gestationRecipe != null)
                text.Append("\n\n").Append("MW_Gestation".Translate(profile.gestationRecipe.LabelCap));
            else if (!profile.acquisition.NullOrEmpty())
                text.Append("\n\n").Append("MW_Acquisition".Translate(profile.acquisition));
            text.Append("\n\n").Append("MW_MakerHeading".Translate()).Append("\n").Append(profile.department.maker.description);
            text.Append("\n\n").Append("MW_DepartmentHeading".Translate()).Append("\n").Append(profile.department.description);
            return text.ToString();
        }
    }
}
