using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 메카가 충전 침대의 수면 칸에 누워 충전한다.
    //
    // 자세를 직접 세우는 것이 이 잡의 핵심이다.
    // `Building_Bed.GetCurOccupant` 과 `RestUtility.CurrentBed` 이 위치와 자세만 보므로,
    // 수면 칸 위에서 `pawn.jobs.posture` 를 눕는 값으로 두면 침대에 누운 것으로 취급된다.
    //
    // 매 틱 다시 세우는 이유는 다른 코드가 자세를 되돌릴 수 있기 때문이다.
    // 한 번만 세우고 두면 중간에 서 있는 그림으로 돌아갈 수 있다.
    public class JobDriver_MechChargeInBed : JobDriver
    {
        private const TargetIndex BedInd = TargetIndex.A;
        private const TargetIndex SlotInd = TargetIndex.B;

        // 바닐라 성인 체형의 BaseHeadOffsetAt(South).z(0.34)에 실제 침대 텍스처 정렬용
        // 0.03을 더한 값이다.
        // 메카에는 story/bodyType이 없어 PawnRenderer.GetBodyPos의 침대 보정 분기를 타지 못하므로,
        // 이 잡이 누워 있는 동안에만 같은 깊이만큼 침대 안쪽으로 보낸다.
        private const float InBedBodyOffset = 0.37f;

        // 남향 침대 인게임 화면에서 왼쪽으로 요청된 미세 정렬값. 침대를 회전해도
        // 같은 침대 기준 옆 방향을 유지하도록 월드 X 고정값 대신 RighthandCell을 쓴다.
        private const float InBedLateralOffset = 0.03f;

        private int slotIndex = -1;

        private Building_ChargingBed Bed => job.GetTarget(BedInd).Thing as Building_ChargingBed;

        public override Vector3 ForcedBodyOffset
        {
            get
            {
                Building_ChargingBed bed = Bed;
                if (pawn == null
                    || bed == null
                    || pawn.GetPosture() == PawnPosture.Standing
                    || pawn.CurrentBed() != bed)
                {
                    return Vector3.zero;
                }

                // SleepingSlotPos는 머리 쪽 칸이다. 침대가 바라보는 방향이 그 칸에서
                // 발치/중앙으로 향하는 방향이므로 네 회전 모두 같은 계산을 쓸 수 있다.
                return bed.Rotation.FacingCell.ToVector3() * InBedBodyOffset
                    + bed.Rotation.RighthandCell.ToVector3() * InBedLateralOffset;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref slotIndex, "mechLoversSlotIndex", -1);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            Building_ChargingBed bed = Bed;
            if (bed == null)
                return false;

            // 바닐라 JobDriver_LayDown 과 같은 형태로 예약한다.
            // maxPawns 를 수면 칸 수로 맞춰야 정착민의 LayDown 예약과 충돌하지 않는다.
            // 값이 다르면 ReservationManager 가 maxPawns 불일치로 예약을 거부한다.
            return pawn.Reserve(job.targetA, job, bed.SleepingSlotsCount, 0, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(BedInd);
            this.FailOn(() => Bed == null || !Bed.CanMechChargeNow(pawn));

            Toil pickSlot = new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Instant
            };
            pickSlot.initAction = delegate
            {
                Building_ChargingBed bed = Bed;
                slotIndex = bed?.FreeSlotFor(pawn) ?? -1;
                if (slotIndex < 0)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                job.SetTarget(SlotInd, bed.GetSleepingSlotPos(slotIndex));
            };
            yield return pickSlot;

            yield return Toils_Goto.GotoCell(SlotInd, PathEndMode.OnCell);

            Toil lieAndCharge = new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Never,
                handlingFacing = true
            };
            lieAndCharge.initAction = delegate
            {
                // 바닐라 `Toils_LayDown.LayDown` 도 눕기 직전에 이것을 부른다.
                // 빠뜨리면 패서가 아직 이동 중이라고 보고 서 있는 그림이 남는다.
                pawn.pather?.StopDead();
                pawn.jobs.posture = PawnPosture.LayingInBed;
                PortraitsCache.SetDirty(pawn);
            };
            lieAndCharge.tickIntervalAction = (Action<int>)delegate (int delta)
            {
                // 다른 코드가 자세를 되돌릴 수 있으므로 매 틱 다시 세운다.
                pawn.jobs.posture = PawnPosture.LayingInBed;

                Building_ChargingBed bed = Bed;
                if (bed == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                bed.ChargeMech(pawn, delta);

                Need_MechEnergy energy = pawn.needs?.energy;
                if (energy == null
                    || energy.CurLevel >= JobGiver_GetEnergy.GetMaxRechargeLimit(pawn))
                {
                    ReadyForNextToil();
                }
            };
            lieAndCharge.AddFinishAction(delegate
            {
                if (pawn.jobs != null)
                    pawn.jobs.posture = PawnPosture.Standing;
            });
            yield return lieAndCharge;
        }
    }
}
