using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SpeciesDiversity
{
    /// <summary>
    /// 규율을 따르는 플레이어 정착민에게 현황과 직접 손질 명령을 붙인다.
    /// Pawn.GetGizmos 전체를 교체하지 않고 결과 열거형 뒤에 두 명령만 덧붙인다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class SpeciesDiversityGizmoPatch
    {
        private const string HarmonyId = "GG.SpeciesDiversity.Gizmos";
        private static readonly Texture2D Icon = ContentFinder<Texture2D>.Get(
            "UI/Issues/SpeciesDiversity", false);

        static SpeciesDiversityGizmoPatch()
        {
            MethodInfo original = AccessTools.Method(typeof(Pawn), nameof(Pawn.GetGizmos));
            MethodInfo postfix = AccessTools.Method(
                typeof(SpeciesDiversityGizmoPatch), nameof(Postfix));
            if (original == null || postfix == null)
            {
                Log.Warning(
                    "[Species Diversity] 다양성 기즈모 대상을 찾지 못했습니다. "
                    + "기존 게임 동작을 유지합니다.");
                return;
            }

            new Harmony(HarmonyId).Patch(
                original,
                postfix: new HarmonyMethod(postfix));
        }

        private static void Postfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (!ShouldShowFor(__instance))
            {
                return;
            }

            __result = AppendCommands(__result, __instance);
        }

        private static bool ShouldShowFor(Pawn pawn)
        {
            return ModsConfig.IdeologyActive
                && pawn != null
                && pawn.Faction == Faction.OfPlayer
                && pawn.IsColonist
                && !pawn.IsSlave
                && !pawn.IsPrisoner
                && pawn.RaceProps.Humanlike
                && pawn.Spawned
                && !pawn.Dead
                && Find.Selector != null
                && Find.Selector.NumSelected == 1
                && SpeciesDiversityUtility.HasDiversityPrecept(pawn);
        }

        private static IEnumerable<Gizmo> AppendCommands(
            IEnumerable<Gizmo> original,
            Pawn pawn)
        {
            if (original != null)
            {
                foreach (Gizmo gizmo in original)
                {
                    yield return gizmo;
                }
            }

            int count = SpeciesDiversityUtility.GetSpeciesCount(pawn.Map, pawn.Ideo);
            string stage = SpeciesDiversityUtility.GetStageLabel(count);
            int? next = SpeciesDiversityUtility.GetNextThreshold(count);
            Command_Action status = new Command_Action
            {
                defaultLabel = "SpeciesDiversity_Status_Label".Translate(count),
                defaultDesc = next.HasValue
                    ? "SpeciesDiversity_Status_DescNext".Translate(
                        stage, count, next.Value)
                    : "SpeciesDiversity_Status_DescMaximum".Translate(stage, count),
                icon = Icon,
                action = delegate { OpenStatus(pawn); }
            };
            yield return status;

            Command_Action groom = new Command_Action
            {
                defaultLabel = "SpeciesDiversity_GroomCommand_Label".Translate(),
                defaultDesc = "SpeciesDiversity_GroomCommand_Desc".Translate(),
                icon = Icon,
                action = delegate { BeginTargeting(pawn); }
            };

            if (pawn.Drafted)
            {
                groom.Disable("SpeciesDiversity_GroomCommand_Drafted".Translate());
            }
            else if (pawn.Downed || pawn.InMentalState || pawn.jobs == null)
            {
                groom.Disable("SpeciesDiversity_GroomCommand_Unavailable".Translate());
            }

            yield return groom;
        }

        private static void OpenStatus(Pawn pawn)
        {
            if (!ShouldShowFor(pawn))
            {
                return;
            }

            int count = SpeciesDiversityUtility.GetSpeciesCount(pawn.Map, pawn.Ideo);
            string stage = SpeciesDiversityUtility.GetStageLabel(count);
            int? next = SpeciesDiversityUtility.GetNextThreshold(count);
            StringBuilder text = new StringBuilder();
            text.AppendLine("SpeciesDiversity_Status_Current".Translate(stage, count));
            text.AppendLine();
            text.AppendLine(next.HasValue
                ? "SpeciesDiversity_Status_Next".Translate(next.Value)
                : "SpeciesDiversity_Status_Maximum".Translate());
            text.AppendLine();
            text.AppendLine("SpeciesDiversity_Status_ListHeader".Translate());

            List<string> labels = SpeciesDiversityUtility.GetSpeciesLabels(
                pawn.Map, pawn.Ideo);
            for (int index = 0; index < labels.Count; index++)
            {
                text.Append("• ").AppendLine(labels[index]);
            }

            Find.WindowStack.Add(new Dialog_MessageBox(text.ToString()));
        }

        private static void BeginTargeting(Pawn initiator)
        {
            if (!ShouldShowFor(initiator) || initiator.Drafted)
            {
                return;
            }

            TargetingParameters parameters = new TargetingParameters
            {
                canTargetPawns = true,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target =>
                {
                    Pawn recipient = target.Thing as Pawn;
                    return recipient != null
                        && GetAvailableTypes(initiator, recipient).Count > 0
                        && initiator.CanReach(
                            recipient, PathEndMode.Touch, Danger.Deadly);
                }
            };

            Messages.Message(
                "SpeciesDiversity_GroomCommand_Select".Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);
            Find.Targeter.BeginTargeting(
                parameters,
                target => OnTargetSelected(initiator, target.Pawn),
                null, null, null, null,
                Icon,
                true, null, null);
        }

        private static void OnTargetSelected(Pawn initiator, Pawn recipient)
        {
            List<GroomType> types = GetAvailableTypes(initiator, recipient);
            if (types.Count == 0)
            {
                Messages.Message(
                    "SpeciesDiversity_GroomCommand_NoLongerAvailable".Translate(),
                    recipient,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            if (types.Count == 1)
            {
                StartGrooming(initiator, recipient, types[0]);
                return;
            }

            List<FloatMenuOption> options = new List<FloatMenuOption>();
            for (int index = 0; index < types.Count; index++)
            {
                GroomType type = types[index];
                options.Add(new FloatMenuOption(
                    GroomingUtility.GetTypeLabel(type),
                    delegate { StartGrooming(initiator, recipient, type); }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static List<GroomType> GetAvailableTypes(
            Pawn initiator,
            Pawn recipient)
        {
            GroomableExtension extension =
                recipient?.def?.GetModExtension<GroomableExtension>();
            if (extension == null)
            {
                return new List<GroomType>();
            }

            return extension.GroomTypes
                .Distinct()
                .Where(type => GroomingUtility.CanGroom(
                    initiator, recipient, type))
                .OrderBy(type => (int)type)
                .ToList();
        }

        private static void StartGrooming(
            Pawn initiator,
            Pawn recipient,
            GroomType type)
        {
            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(
                "SpeciesDiversity_GroomPawn");
            if (jobDef == null
                || !GroomingUtility.CanGroom(initiator, recipient, type)
                || !initiator.CanReach(
                    recipient, PathEndMode.Touch, Danger.Deadly))
            {
                Messages.Message(
                    "SpeciesDiversity_GroomCommand_NoLongerAvailable".Translate(),
                    recipient,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Job job = JobMaker.MakeJob(jobDef, recipient);
            job.count = (int)type;
            initiator.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }
}
