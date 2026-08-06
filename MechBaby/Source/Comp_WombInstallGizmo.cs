using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechBaby
{
    // 자궁 아이템을 선택했을 때 뜨는 '이식' 기즈모.
    //
    // [왜 만들었나]
    //   지금까지 자궁을 쓰려면 통제관을 고른 다음 메카를 우클릭하고 다시 자궁을 골라야 했다.
    //   자궁을 손에 넣은 사람이 그 자궁을 클릭해 보는 것이 자연스러운데,
    //   아이템 쪽에는 아무 안내가 없어 쓰는 법을 못 찾는 경우가 있었다(플레이 연재 피드백).
    //
    // [플로트 메뉴와의 관계]
    //   최종적으로 만드는 잡은 우클릭 경로와 완전히 같다.
    //   FloatMenuOptionProvider_MechBaby.BuildInstallWombOption 이 만드는 것과 동일한
    //   MechBaby_DoInstallWomb 잡을 (자궁, 메카) 순서로 만든다. 방향만 반대다.
    //     우클릭: 통제관을 고르고 → 메카를 눌러 → 자궁을 고른다
    //     기즈모: 자궁을 고르고 → 메카를 눌러 → 통제관은 자동으로 정한다
    //
    // [일꾼 선정]
    //   자궁 이식은 대상 메카의 통제관만 할 수 있다(우클릭 경로의 isOverseer 조건).
    //   따라서 고를 여지가 없다. 대상을 정하면 일꾼도 자동으로 정해진다.
    //   통제관이 없거나 자궁에 닿을 수 없으면 이유를 띄우고 끝낸다.
    public class CompProperties_WombInstallGizmo : CompProperties
    {
        public CompProperties_WombInstallGizmo()
        {
            compClass = typeof(Comp_WombInstallGizmo);
        }
    }

    public class Comp_WombInstallGizmo : ThingComp
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Thing womb = parent;
            if (womb?.Map == null || !womb.Spawned)
                yield break;

            if (!womb.def.HasModExtension<WombTierExtension>())
                yield break;

            var command = new Command_Action
            {
                defaultLabel = "MechBaby_Gizmo_InstallWomb".Translate(),
                defaultDesc = "MechBaby_Gizmo_InstallWomb_Desc".Translate(),
                icon = womb.def.uiIcon,
                iconAngle = womb.def.uiIconAngle,
                iconOffset = womb.def.uiIconOffset,
                action = delegate { BeginTargeting(womb); }
            };

            // 연구 미완료와 금지 상태는 눌러도 끝까지 갈 수 없다.
            // 옵션을 숨기지 않고 사유를 붙여 비활성으로 보여 준다(우클릭 경로와 같은 방침).
            if (!MechBabyValidator.IsWombResearchDone())
            {
                command.Disable("MechBaby_NeedsWombResearch".Translate());
            }
            else if (womb.IsForbidden(Faction.OfPlayer))
            {
                command.Disable("MechBaby_Gizmo_WombForbidden".Translate());
            }

            yield return command;
        }

        private static void BeginTargeting(Thing womb)
        {
            var parameters = new TargetingParameters
            {
                canTargetPawns = true,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target =>
                    target.Thing is Pawn pawn
                    && MechBabyValidator.IsValidMech(pawn)
                    && !MechBabyValidator.HasWomb(pawn)
                    && !MechBabyValidator.IsPregnant(pawn)
            };

            Messages.Message(
                "MechBaby_Gizmo_SelectMech".Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);

            Find.Targeter.BeginTargeting(
                parameters,
                delegate (LocalTargetInfo chosen) { OnMechChosen(womb, chosen.Thing as Pawn); },
                null, null, null, null,
                TexCommand.Install,
                true, null, null);
        }

        private static void OnMechChosen(Thing womb, Pawn mech)
        {
            if (womb == null || !womb.Spawned || mech == null)
                return;

            if (!MechBabyValidator.IsDormant(mech))
            {
                Messages.Message(
                    "MechBaby_NeedsDormant".Translate(),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Pawn overseer = mech.GetOverseer();
            if (overseer == null || !overseer.IsColonist)
            {
                Messages.Message(
                    "MechBaby_NotOverseer".Translate(),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (!overseer.CanReach(womb, PathEndMode.ClosestTouch, Danger.Deadly)
                || !overseer.CanReserve(womb, 1, 1, null, false)
                || !overseer.CanReach(mech, PathEndMode.Touch, Danger.Deadly))
            {
                Messages.Message(
                    "MechBaby_CannotReach".Translate(),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            JobDef installDef = DefDatabase<JobDef>.GetNamedSilentFail("MechBaby_DoInstallWomb");
            if (installDef == null)
                return;

            Job job = JobMaker.MakeJob(installDef, womb, mech);
            job.count = 1;
            overseer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }
}
