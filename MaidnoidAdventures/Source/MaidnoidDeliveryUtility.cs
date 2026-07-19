using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal static class MaidnoidDeliveryUtility
    {
        private const int HoldExpiryTicks = 900;

        public static bool HoldRecipient(Pawn recipient, Pawn giver)
        {
            if (recipient?.jobs == null || giver == null || recipient.Dead || !recipient.Spawned)
            {
                return false;
            }

            Job wait = JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture, giver);
            wait.expiryInterval = HoldExpiryTicks;
            recipient.jobs.StartJob(wait, JobCondition.InterruptForced);
            return recipient.CurJob == wait;
        }

        public static void ReleaseRecipient(Pawn recipient, Pawn giver)
        {
            Job current = recipient?.CurJob;
            if (current == null
                || current.def != JobDefOf.Wait_MaintainPosture
                || current.GetTarget(TargetIndex.A).Pawn != giver)
            {
                return;
            }

            recipient.jobs.EndCurrentJob(JobCondition.Succeeded);
        }

        public static Toil HoldRecipientToil(Pawn giver, System.Func<Pawn> recipientGetter)
        {
            Toil hold = ToilMaker.MakeToil("HoldMaidnoidDeliveryRecipient");
            hold.initAction = delegate
            {
                Pawn recipient = recipientGetter();
                if (!HoldRecipient(recipient, giver))
                {
                    giver.jobs.EndCurrentJob(JobCondition.Incompletable);
                }
            };
            hold.defaultCompleteMode = ToilCompleteMode.Instant;
            return hold;
        }

        public static void AttachRelease(Toil transferToil, Pawn giver, System.Func<Pawn> recipientGetter)
        {
            transferToil.AddFinishAction(delegate
            {
                ReleaseRecipient(recipientGetter(), giver);
            });
        }
    }
}
