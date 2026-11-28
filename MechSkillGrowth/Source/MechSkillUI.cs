using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MechSkillGrowth
{
    internal static class MechSkillUiPatches
    {
        public static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn), nameof(Pawn.GetGizmos)),
                    postfix: new HarmonyMethod(typeof(MechSkillUiPatches), nameof(PawnGizmosPostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning($"[MechSkillGrowth] Skill-growth gizmo patch was skipped: {exception.Message}");
            }

            TryInstallMechWorkTab(harmony);
        }

        private static IEnumerable<Gizmo> PawnGizmosPostfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            foreach (Gizmo value in __result)
            {
                yield return value;
            }

            if (!MechSkillUtility.IsEligible(__instance)
                || MechSkillUtility.Progress(__instance) == null)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "MechSkillGrowth_Gizmo_Label".Translate(),
                defaultDesc = "MechSkillGrowth_Gizmo_Desc".Translate(),
                icon = SkillUI.PassionMajorIcon,
                action = () => Find.WindowStack.Add(new Dialog_MechSkillGrowth(__instance))
            };

            var install = new Command_Action
            {
                defaultLabel = "MechSkillGrowth_Protocol_Install".Translate(),
                defaultDesc = "MechSkillGrowth_Protocol_InstallDesc".Translate(),
                icon = MechSkillGrowthDefOf.MSG_ProtocolCore.uiIcon,
                action = () => BeginCoreTargeting(__instance)
            };
            if (__instance.Map?.listerThings.ThingsOfDef(MechSkillGrowthDefOf.MSG_ProtocolCore)
                .OfType<Thing_ProtocolCore>()
                .Any(core => MechProtocolUtility.CanInstall(__instance, core.Protocols).Accepted) != true)
            {
                install.Disable("MechSkillGrowth_Protocol_NoCore".Translate());
            }
            yield return install;
        }

        private static void BeginCoreTargeting(Pawn pawn)
        {
            var parameters = new TargetingParameters
            {
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = true,
                validator = target => target.Thing is Thing_ProtocolCore core
                    && core.Spawned
                    && core.Map == pawn.Map
                    && !core.IsForbidden(pawn)
                    && MechProtocolUtility.CanInstall(pawn, core.Protocols).Accepted
            };

            Find.Targeter.BeginTargeting(
                parameters,
                chosen =>
                {
                    if (chosen.Thing is Thing_ProtocolCore core)
                    {
                        void IssueJob()
                        {
                            pawn.jobs.TryTakeOrderedJob(
                                JobMaker.MakeJob(MechSkillGrowthDefOf.MSG_InstallProtocolCore, core),
                                JobTag.Misc);
                        }

                        if (MechProtocolUtility.Installed(pawn).Count > 0)
                        {
                            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                                "MechSkillGrowth_Protocol_ReplaceConfirm".Translate(pawn.LabelShortCap),
                                IssueJob,
                                destructive: true));
                        }
                        else
                        {
                            IssueJob();
                        }
                    }
                },
                null, null, null, null,
                MechSkillGrowthDefOf.MSG_ProtocolCore.uiIcon,
                playSoundOnAction: true,
                null, null);
        }

        private static void TryInstallMechWorkTab(Harmony harmony)
        {
            Type type = AccessTools.TypeByName("SM_MechTab.WidgetMechWork");
            if (type == null)
            {
                return;
            }

            PatchWorkTabMethod(harmony,
                AccessTools.Method(type, "TipForPawnWorker", new[] { typeof(Pawn), typeof(WorkTypeDef), typeof(bool) }));
            PatchWorkTabMethod(harmony,
                AccessTools.Method(type, "DrawMechWorkBoxBackground", new[] { typeof(Rect), typeof(Pawn), typeof(WorkTypeDef) }));
            PatchWorkTabMethod(harmony,
                AccessTools.Method(type, "DrawMechWorkBoxFor", new[] { typeof(float), typeof(float), typeof(Pawn), typeof(WorkTypeDef), typeof(bool) }));
        }

        private static void PatchWorkTabMethod(Harmony harmony, MethodBase target)
        {
            if (target == null)
            {
                Log.Warning("[MechSkillGrowth] A Mech Work Tab display method was not found; remaining display patches will still be attempted.");
                return;
            }

            var method = new HarmonyMethod(typeof(MechSkillUiPatches), nameof(MechWorkTabTranspiler))
            {
                priority = Priority.First
            };
            try
            {
                harmony.Patch(target, transpiler: method);
            }
            catch (Exception exception)
            {
                Log.Warning($"[MechSkillGrowth] Mech Work Tab patch for {target.Name} was skipped: {exception.Message}");
            }
        }

        public static IEnumerable<CodeInstruction> MechWorkTabTranspiler(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original)
        {
            int argument = FindWorkTypeArgument(original);
            return MechSkillPatches.WorkTabTranspiler(instructions, original, argument);
        }

        private static int FindWorkTypeArgument(MethodBase method)
        {
            ParameterInfo[] parameters = method.GetParameters();
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].ParameterType == typeof(WorkTypeDef))
                {
                    return i;
                }
            }

            throw new InvalidOperationException($"No WorkTypeDef argument exists in {method}.");
        }
    }

    internal sealed class Dialog_MechSkillGrowth : Window
    {
        private readonly Pawn pawn;
        private Vector2 scrollPosition;

        public Dialog_MechSkillGrowth(Pawn pawn)
        {
            this.pawn = pawn;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(560f, 520f);

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 35f),
                "MechSkillGrowth_Window_Title".Translate(pawn.LabelShortCap));
            Text.Font = GameFont.Small;

            Rect descriptionRect = new Rect(inRect.x, inRect.y + 38f, inRect.width, 70f);
            Widgets.Label(descriptionRect,
                "MechSkillGrowth_Window_Description".Translate(pawn.RaceProps.mechFixedSkillLevel));

            IReadOnlyList<MechProtocolDef> protocols = MechProtocolUtility.Installed(pawn);
            string protocolText = protocols.Count == 0
                ? "MechSkillGrowth_Protocol_None".Translate()
                : protocols.Select(protocol => protocol.LabelCap.ToString()).ToCommaList();
            Widgets.Label(new Rect(descriptionRect.x, descriptionRect.y + 42f, descriptionRect.width, 28f),
                "MechSkillGrowth_Protocol_Current".Translate(
                    protocolText,
                    MechProtocolUtility.EnergyFactor(pawn).ToStringPercent()));

            List<SkillDef> skills = MechSkillUtility.LearnableSkills(pawn)
                .OrderByDescending(skill => skill.listOrder)
                .ToList();
            Rect outRect = new Rect(inRect.x, descriptionRect.yMax + 8f, inRect.width, inRect.height - descriptionRect.yMax - 8f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 18f, Mathf.Max(outRect.height, skills.Count * 64f));

            Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
            try
            {
                float y = 0f;
                Comp_MechSkillProgress progress = MechSkillUtility.Progress(pawn);
                if (progress == null)
                {
                    Widgets.Label(viewRect, "MechSkillGrowth_NoProgressComp".Translate());
                    return;
                }

                if (skills.Count == 0)
                {
                    Widgets.Label(viewRect, "MechSkillGrowth_NoLearnableSkills".Translate());
                    return;
                }

                foreach (SkillDef skill in skills)
                {
                    DrawSkillRow(new Rect(0f, y, viewRect.width, 58f), progress, skill);
                    y += 64f;
                }
            }
            finally
            {
                Widgets.EndScrollView();
            }
        }

        private static void DrawSkillRow(Rect rect, Comp_MechSkillProgress progress, SkillDef skill)
        {
            Widgets.DrawHighlightIfMouseover(rect);
            progress.GetProgress(skill, out int level, out float current, out float required);
            int externalBonus = MechSkillUtility.ExternalLevelBonus(progress.Pawn);
            int protocolBonus = MechProtocolUtility.SkillOffset(progress.Pawn, skill);
            int effectiveLevel = Mathf.Clamp(level + protocolBonus + externalBonus, 0, MechSkillUtility.MaxLevel);
            float factor = progress.LearningFactor(skill);

            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(rect.x + 8f, rect.y, 170f, 26f), skill.LabelCap);
            Widgets.Label(new Rect(rect.x + 182f, rect.y, 175f, 26f),
                externalBonus == 0 && protocolBonus == 0
                    ? "MechSkillGrowth_Level".Translate(effectiveLevel)
                    : "MechSkillGrowth_LevelWithBonuses".Translate(
                        effectiveLevel,
                        protocolBonus.ToString("+#;-#;0"),
                        externalBonus.ToString("+#;-#;0")));
            if (!Mathf.Approximately(factor, 1f))
            {
                Widgets.Label(new Rect(rect.xMax - 105f, rect.y, 97f, 26f),
                    "MechSkillGrowth_LearningFactor".Translate(factor.ToString("0.##")));
            }

            Rect barRect = new Rect(rect.x + 8f, rect.y + 30f, rect.width - 16f, 20f);
            if (level >= MechSkillUtility.MaxLevel || required <= 0f)
            {
                Widgets.FillableBar(barRect, 1f);
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(barRect, "MechSkillGrowth_MaxLevel".Translate());
            }
            else
            {
                Widgets.FillableBar(barRect, Mathf.Clamp01(current / required));
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(barRect, "MechSkillGrowth_Experience".Translate(Mathf.FloorToInt(current), Mathf.CeilToInt(required)));
            }

            Text.Anchor = TextAnchor.UpperLeft;
        }
    }

    internal sealed class Dialog_ProtocolAssembler : Window
    {
        private readonly Building_ProtocolAssembler assembler;
        private readonly List<MechProtocolDef> selected = new List<MechProtocolDef>();
        private Vector2 scrollPosition;

        public Dialog_ProtocolAssembler(Building_ProtocolAssembler assembler)
        {
            this.assembler = assembler;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(720f, 650f);

        public override void DoWindowContents(Rect inRect)
        {
            if (assembler == null || !assembler.Spawned)
            {
                Close();
                return;
            }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 35f),
                "MechSkillGrowth_Assembler_WindowTitle".Translate());
            Text.Font = GameFont.Small;

            int complexity = MechProtocolUtility.Complexity(selected);
            int architeCost = MechProtocolUtility.ArchiteCost(selected);
            int availableCapsules = assembler.AvailableArchiteCapsules();
            float energyFactor = Mathf.Clamp(
                1f + selected.Sum(protocol => protocol.energyUsageOffset),
                MechProtocolUtility.MinimumEnergyFactor,
                MechProtocolUtility.MaximumEnergyFactor);
            TaggedString summary = "MechSkillGrowth_Assembler_Summary".Translate(
                complexity,
                assembler.MaxComplexity(),
                energyFactor.ToStringPercent());
            if (architeCost > 0)
            {
                summary += "MechSkillGrowth_Assembler_ArchiteSummary".Translate(
                    architeCost, availableCapsules);
            }
            Widgets.Label(new Rect(inRect.x, inRect.y + 38f, inRect.width, 30f), summary);

            List<MechProtocolDef> available = assembler.AvailableProtocols()
                .OrderBy(protocol => protocol.skill?.listOrder ?? -1)
                .ThenBy(protocol => protocol.label)
                .ToList();
            Rect outRect = new Rect(inRect.x, inRect.y + 72f, inRect.width, inRect.height - 126f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 18f,
                Mathf.Max(outRect.height, available.Count * 58f));
            Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
            try
            {
                float y = 0f;
                foreach (MechProtocolDef protocol in available)
                {
                    DrawProtocolRow(new Rect(0f, y, viewRect.width, 52f), protocol);
                    y += 58f;
                }
            }
            finally
            {
                Widgets.EndScrollView();
            }

            Rect acceptRect = new Rect(inRect.xMax - 180f, inRect.yMax - 42f, 180f, 38f);
            bool valid = selected.Count > 0
                && complexity <= assembler.MaxComplexity()
                && architeCost <= availableCapsules;
            if (Widgets.ButtonText(acceptRect, "MechSkillGrowth_Assembler_Start".Translate(), active: valid))
            {
                AcceptanceReport report = assembler.Start(selected);
                if (report.Accepted)
                {
                    Close();
                }
                else
                {
                    Messages.Message(report.Reason, assembler, MessageTypeDefOf.RejectInput, historical: false);
                }
            }
        }

        private void DrawProtocolRow(Rect rect, MechProtocolDef protocol)
        {
            Widgets.DrawHighlightIfMouseover(rect);
            GUI.DrawTexture(new Rect(rect.x + 4f, rect.y + 4f, 44f, 44f), protocol.Icon);
            bool chosen = selected.Contains(protocol);
            bool blocked = !chosen && !protocol.exclusionTag.NullOrEmpty()
                && selected.Any(other => other.exclusionTag == protocol.exclusionTag);

            string detail = "MechSkillGrowth_Assembler_Row".Translate(
                protocol.complexity,
                protocol.energyUsageOffset.ToStringPercent("+#;-#;0"));
            if (protocol.architeCost > 0)
            {
                detail += "MechSkillGrowth_Assembler_ArchiteRow".Translate(protocol.architeCost);
            }
            Widgets.Label(new Rect(rect.x + 56f, rect.y + 2f, rect.width - 105f, 24f), protocol.LabelCap);
            Widgets.Label(new Rect(rect.x + 56f, rect.y + 26f, rect.width - 105f, 22f), detail);

            bool next = chosen;
            GUI.color = blocked ? Color.gray : Color.white;
            Widgets.Checkbox(new Vector2(rect.xMax - 36f, rect.y + 12f), ref next, 28f, disabled: blocked);
            GUI.color = Color.white;
            if (next != chosen)
            {
                if (next)
                {
                    selected.Add(protocol);
                }
                else
                {
                    selected.Remove(protocol);
                }
            }
        }
    }
}
