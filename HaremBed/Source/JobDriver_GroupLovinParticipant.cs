using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using HaremBed.Patches;

namespace HaremBed
{
    // 바닐라 JobDriver_Lovin 두 개가 실제 한 쌍의 행동과 임신·심령 유대를 계속 소유한다.
    // 이 잡은 같은 하렘 침대에서 자던 추가 연인만 그 시간에 맞춰 눕히는 참가자 역할이다.
    public sealed class JobDriver_GroupLovinParticipant : JobDriver
    {
        private const TargetIndex LeaderInd = TargetIndex.A;
        private const TargetIndex BedInd = TargetIndex.B;
        private const TargetIndex PartnerInd = TargetIndex.C;
        private const int TicksBetweenHeartMotes = 100;

        private int leaderJobId;
        private int partnerJobId;
        private bool awarded;

        private Pawn Leader => job.GetTarget(LeaderInd).Pawn;
        private Pawn Partner => job.GetTarget(PartnerInd).Pawn;
        private Building_Bed Bed => job.GetTarget(BedInd).Thing as Building_Bed;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref leaderJobId, "leaderJobId", 0);
            Scribe_Values.Look(ref partnerJobId, "partnerJobId", 0);
            Scribe_Values.Look(ref awarded, "awarded", false);
        }

        private bool EnsureSession()
        {
            if (leaderJobId > 0 && partnerJobId > 0)
                return PairJobsStillMatch();

            Job leader = Leader?.CurJob;
            Job partner = Partner?.CurJob;
            if (leader?.def != JobDefOf.Lovin || partner?.def != JobDefOf.Lovin
                || leader.targetA.Pawn != Partner || partner.targetA.Pawn != Leader
                || leader.targetB.Thing != Bed || partner.targetB.Thing != Bed)
                return false;
            leaderJobId = leader.loadID;
            partnerJobId = partner.loadID;
            return true;
        }

        public bool MatchesPair(Pawn first, Pawn second, Building_Bed bed)
        {
            if (bed == null || Bed != bed)
            {
                return false;
            }

            return (Leader == first && Partner == second)
                || (Leader == second && Partner == first);
        }

        public bool TryAward(Pawn first, Pawn second)
        {
            if (awarded || !MatchesPair(first, second, Bed))
            {
                return false;
            }

            Pawn lovedPartner = LovePartnerRelationUtility
                .LovePartnerRelationExists(pawn, Leader)
                ? Leader
                : LovePartnerRelationUtility
                    .LovePartnerRelationExists(pawn, Partner)
                    ? Partner
                    : null;
            if (lovedPartner == null)
            {
                return false;
            }

            awarded = true;
            GroupLovinUtil.AwardParticipant(pawn, lovedPartner);
            return true;
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            // 원래 한 쌍이 침대와 서로를 예약한다. 추가 참가자가 같은 대상을 다시
            // 예약하면 바닐라 사랑나누기 작업을 방해하므로 별도 예약을 만들지 않는다.
            // StartJob may run the first toil synchronously before its caller returns.
            // Bind IDs here, before any fail condition, rather than in the caller's postfix.
            return EnsureSession();
        }

        public override bool CanBeginNowWhileLyingDown()
        {
            return Bed != null && pawn.CurrentBed() == Bed;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            // Also supports an old saved participant without initialized IDs.
            if (!EnsureSession())
            {
                yield return Toils_General.Do(() => EndJobWith(JobCondition.Incompletable));
                yield break;
            }
            this.FailOnDespawnedOrNull(LeaderInd);
            this.FailOnDespawnedOrNull(PartnerInd);
            this.FailOnDespawnedOrNull(BedInd);
            this.FailOn(() => !PairJobsStillMatch());
            this.KeepLyingDown(BedInd);

            yield return Toils_Bed.GotoBed(BedInd);

            Toil participate = Toils_LayDown.LayDown(
                BedInd,
                hasBed: true,
                lookForOtherJobs: false,
                canSleep: false,
                gainRestAndHealth: false);
            participate.AddPreTickIntervalAction(delegate(int delta)
            {
                if (!PairJobsStillMatch())
                {
                    ReadyForNextToil();
                }
                else if (pawn.IsHashIntervalTick(
                    TicksBetweenHeartMotes,
                    delta))
                {
                    FleckMaker.ThrowMetaIcon(
                        pawn.Position,
                        pawn.Map,
                        FleckDefOf.Heart);
                }
            });
            participate.socialMode = RandomSocialMode.Off;
            yield return participate;
        }

        private bool PairJobsStillMatch()
        {
            return IsMatchingLovinJob(
                    Leader,
                    Partner,
                    Bed,
                    leaderJobId)
                && IsMatchingLovinJob(
                    Partner,
                    Leader,
                    Bed,
                    partnerJobId);
        }

        private static bool IsMatchingLovinJob(
            Pawn owner,
            Pawn target,
            Building_Bed bed,
            int expectedJobId)
        {
            Job current = owner?.CurJob;
            return current != null
                && current.def == JobDefOf.Lovin
                && current.loadID == expectedJobId
                && current.targetA.Pawn == target
                && current.targetB.Thing == bed;
        }
    }
}
