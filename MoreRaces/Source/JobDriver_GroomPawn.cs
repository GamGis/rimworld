using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace SpeciesDiversity
{
    public sealed class JobDriver_GroomPawn : JobDriver
    {
        private Pawn Recipient => job.GetTarget(TargetIndex.A).Pawn;

        private GroomType SelectedType => Enum.IsDefined(typeof(GroomType), job.count)
            ? (GroomType)job.count
            : GroomType.General;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            // 대상의 평상시 작업을 막지 않도록 폰 자체는 예약하지 않는다.
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => !GroomingUtility.CanGroom(
                pawn, Recipient, SelectedType));

            yield return Toils_Goto.GotoThing(
                TargetIndex.A, PathEndMode.Touch);

            Toil interact = new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Instant,
                initAction = delegate
                {
                    Pawn recipient = Recipient;
                    InteractionDef interaction =
                        GroomingUtility.GetInteractionDef(SelectedType);
                    if (recipient == null
                        || interaction == null
                        || !GroomingUtility.CanGroom(
                            pawn, recipient, SelectedType)
                        || !pawn.interactions.TryInteractWith(
                            recipient, interaction))
                    {
                        EndJobWith(JobCondition.Incompletable);
                    }
                }
            };
            yield return interact;
        }
    }
}
