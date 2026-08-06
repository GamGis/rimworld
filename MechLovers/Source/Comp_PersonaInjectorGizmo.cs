using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 주입기를 선택했을 때 뜨는 '사용' 기즈모.
    //
    // [왜 만들었나]
    //   지금까지 주입기를 쓰려면 정착민을 고른 다음 메카를 우클릭해야 했다.
    //   물건을 손에 넣은 사람이 그 물건을 클릭해 보는 것이 자연스러운데,
    //   아이템 쪽에는 아무 안내도 없어서 쓰는 법을 모르는 경우가 있었다(플레이 연재 피드백).
    //
    // [플로트 메뉴와의 관계]
    //   최종적으로 만드는 잡은 우클릭 경로와 완전히 같다.
    //   FloatMenuOptionProvider_PersonaInjector 가 (메카, 주입기) 순서로 만드는 것과
    //   동일한 MechLovers_UsePersonaInjector 잡을 만든다. 방향만 반대다.
    //     우클릭: 일꾼을 고르고 → 메카를 눌러 → 주입기를 고른다
    //     기즈모: 주입기를 고르고 → 메카를 눌러 → 일꾼은 자동으로 정한다
    //
    // [일꾼 선정]
    //   기즈모에는 선택된 일꾼이 없으므로 직접 골라야 한다.
    //   주입기와 대상 메카에 둘 다 닿을 수 있는 정착민 중 주입기에서 가장 가까운 쪽을 쓴다.
    //   손이 비어 있는 사람을 먼저 찾는 식의 우선순위는 두지 않는다.
    //   TryTakeOrderedJob 은 플레이어 지시이므로 하던 일을 밀어내는 것이 정상 동작이다.
    public class CompProperties_PersonaInjectorGizmo : CompProperties
    {
        public CompProperties_PersonaInjectorGizmo()
        {
            compClass = typeof(Comp_PersonaInjectorGizmo);
        }
    }

    public class Comp_PersonaInjectorGizmo : ThingComp
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (!MechLoversMod.PersonalitiesOn || !MechLoversMod.PersonaRerollOn)
                yield break;

            Thing injector = parent;
            if (injector?.Map == null || !injector.Spawned)
                yield break;

            PersonaInjectorExtension ext =
                injector.def.GetModExtension<PersonaInjectorExtension>();
            if (ext == null)
                yield break;

            var command = new Command_Action
            {
                defaultLabel = "MechLovers_Gizmo_UseInjector".Translate(),
                defaultDesc = "MechLovers_Gizmo_UseInjector_Desc".Translate(),
                icon = injector.def.uiIcon,
                iconAngle = injector.def.uiIconAngle,
                iconOffset = injector.def.uiIconOffset,
                action = delegate { BeginTargeting(injector); }
            };

            if (injector.IsForbidden(Faction.OfPlayer))
            {
                command.Disable("MechLovers_Gizmo_InjectorForbidden".Translate());
            }

            yield return command;
        }

        private static void BeginTargeting(Thing injector)
        {
            var parameters = new TargetingParameters
            {
                canTargetPawns = true,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target =>
                    target.Thing is Pawn pawn
                    && pawn.RaceProps.IsMechanoid
                    && pawn.Faction == Faction.OfPlayer
                    && pawn.TryGetComp<Comp_MechPersonality>() != null
            };

            Messages.Message(
                "MechLovers_Gizmo_SelectMech".Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);

            Find.Targeter.BeginTargeting(
                parameters,
                delegate (LocalTargetInfo chosen) { OnMechChosen(injector, chosen.Thing as Pawn); },
                null, null, null, null,
                TexCommand.Install,
                true, null, null);
        }

        private static void OnMechChosen(Thing injector, Pawn mech)
        {
            if (injector == null || !injector.Spawned || mech == null)
                return;

            // 이미 같은 성격이면 주입기만 소모되고 아무 변화가 없다.
            // 잡을 만들기 전에 여기서 끊는다.
            if (!MechLoversInjectorUtil.CanApply(injector, mech))
            {
                Messages.Message(
                    "MechLovers_Gizmo_AlreadySamePersonality".Translate(mech.LabelShort),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Pawn worker = FindWorker(injector, mech);
            if (worker == null)
            {
                Messages.Message(
                    "MechLovers_Gizmo_NoWorker".Translate(),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Job job = JobMaker.MakeJob(
                MechLoversInjectorDefOf.MechLovers_UsePersonaInjector, mech, injector);
            job.count = 1;
            worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        // 주입기와 메카 양쪽에 닿을 수 있는 정착민 중 주입기에서 가장 가까운 사람.
        private static Pawn FindWorker(Thing injector, Pawn mech)
        {
            Map map = injector.Map;
            if (map == null)
                return null;

            Pawn best = null;
            float bestDistance = float.MaxValue;

            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
            for (int index = 0; index < colonists.Count; index++)
            {
                Pawn candidate = colonists[index];
                if (candidate == null
                    || candidate.Downed
                    || candidate.Dead
                    || candidate.RaceProps.IsMechanoid
                    || !candidate.RaceProps.Humanlike)
                {
                    continue;
                }

                if (!candidate.CanReserveAndReach(
                        injector, PathEndMode.ClosestTouch, Danger.Deadly, 1, 1))
                {
                    continue;
                }

                if (!candidate.CanReach(mech, PathEndMode.Touch, Danger.Deadly))
                {
                    continue;
                }

                float distance =
                    candidate.Position.DistanceToSquared(injector.Position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            return best;
        }
    }
}
