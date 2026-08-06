using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 충전 침대.
    //
    // [왜 만들었나]
    //   메카노이드는 humanlike 가 아니라 바닐라 침대를 쓸 수 없다.
    //   `RestUtility.CanUseBedEver` 가 맨 앞에서 `p.RaceProps.IsMechanoid` 면 바로 false 를 돌려주고,
    //   그 다음 줄의 `p.RaceProps.Humanlike != bedDef.building.bed_humanlike` 에서 한 번 더 걸린다.
    //   그래서 정착민과 연인이 되어도 같이 누울 수가 없었다(플레이 연재 피드백).
    //
    // [어떻게 우회했나]
    //   바닐라 수면 시스템을 열려고 하면 `CanUseBedEver`, `CompAssignableToPawn_Bed`,
    //   `JobDriver_LayDown` 을 전부 손봐야 하는데, 메카에는 `needs.rest` 자체가 없어서 위험하다.
    //   그래서 침대 시스템에 메카를 끼워 넣는 대신, 자리만 빌린다.
    //
    //   `Building_Bed.GetCurOccupant(slot)` 은 소유권이 아니라 위치와 자세로 판정한다.
    //   해당 수면 칸에 서 있는 폰의 자세가 `InBed()` 면 그 폰을 점유자로 본다.
    //   `RestUtility.CurrentBed` 도 같은 방식이라, 자세만 맞춰 주면 렌더러가 침대에 누운 모습으로 그린다.
    //   따라서 메카를 수면 칸으로 보내고 `pawn.jobs.posture` 를 눕는 자세로 두는 것만으로
    //   정착민 옆에 나란히 누운 상태가 만들어진다. 바닐라 침대 로직은 건드리지 않는다.
    //
    // [충전]
    //   바닐라 충전기와 같은 속도로 충전하고 같은 양의 폐기물을 만든다.
    //   폐기물을 빼면 그냥 상위 호환 충전기가 되어 버리므로 그대로 두었다.
    //
    //   `Need_MechEnergy.currentCharger` 는 건드리지 않는다.
    //   `PawnUtility.GetPosture` 가 `p.IsCharging()`(= currentCharger != null) 이면 자세를
    //   무조건 Standing 으로 되돌리기 때문이다. 그걸 세우면 침대에 서 있는 그림이 된다.
    public class Building_ChargingBed : Building_Bed
    {
        // 바닐라 Building_MechCharger 와 동일한 값. 하루 50 회복.
        public const float ChargePerTick = 0.00083333335f;

        private Pawn assignedMech;
        private float wasteProduced;

        private CompPowerTrader cachedPower;
        private CompWasteProducer cachedWasteProducer;
        private CompThingContainer cachedContainer;

        public Pawn AssignedMech => assignedMech;

        public CompPowerTrader Power =>
            cachedPower ?? (cachedPower = GetComp<CompPowerTrader>());

        private CompWasteProducer WasteProducer =>
            cachedWasteProducer ?? (cachedWasteProducer = GetComp<CompWasteProducer>());

        private CompThingContainer Container =>
            cachedContainer ?? (cachedContainer = GetComp<CompThingContainer>());

        private int WasteProducedPerChargingCycle =>
            Container?.Props?.stackLimit ?? 0;

        // 폐기물 칸이 가득 차면 더 충전할 수 없다. 바닐라 충전기와 같은 규칙.
        public bool IsFullOfWaste =>
            WasteProducedPerChargingCycle > 0
            && wasteProduced >= WasteProducedPerChargingCycle
            && Container.innerContainer.Any;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref assignedMech, "mechLoversAssignedMech");
            Scribe_Values.Look(ref wasteProduced, "mechLoversWasteProduced", 0f);
        }

        // 이 메카에게 배정된 충전 침대. 없으면 null.
        // 메카가 충전을 필요로 할 때만 불리므로 맵 순회를 캐시하지 않는다.
        public static Building_ChargingBed FindFor(Pawn mech)
        {
            if (mech?.Map == null)
                return null;

            foreach (Building_ChargingBed bed in
                     mech.Map.listerBuildings.AllBuildingsColonistOfClass<Building_ChargingBed>())
            {
                if (bed.assignedMech == mech)
                    return bed;
            }

            return null;
        }

        public bool CanMechChargeNow(Pawn mech)
        {
            if (mech == null || assignedMech != mech)
                return false;
            if (mech.needs?.energy == null)
                return false;
            if (Power == null || !Power.PowerOn)
                return false;
            if (IsFullOfWaste)
                return false;
            if (!Building_MechCharger.IsCompatibleWithCharger(def, mech.kindDef))
                return false;

            return FreeSlotFor(mech) >= 0;
        }

        // 메카가 누울 수 있는 수면 칸. 이미 누워 있으면 그 칸을 그대로 돌려준다.
        public int FreeSlotFor(Pawn mech)
        {
            for (int slot = 0; slot < SleepingSlotsCount; slot++)
            {
                Pawn occupant = GetCurOccupant(slot);
                if (occupant == null || occupant == mech)
                    return slot;
            }

            return -1;
        }

        public void ChargeMech(Pawn mech, int delta)
        {
            if (mech?.needs?.energy == null || Power == null || !Power.PowerOn)
                return;

            mech.needs.energy.CurLevel += ChargePerTick * delta;

            int cycle = WasteProducedPerChargingCycle;
            if (cycle <= 0 || WasteProducer == null)
                return;

            // 바닐라와 같은 식. 기체별 WastepacksPerRecharge 스탯에 비례한다.
            float perTick =
                mech.GetStatValue(StatDefOf.WastepacksPerRecharge)
                * (ChargePerTick / mech.needs.energy.MaxLevel);

            wasteProduced = Mathf.Clamp(wasteProduced + perTick * delta, 0f, cycle);
            if (wasteProduced >= cycle && !Container.innerContainer.Any)
            {
                wasteProduced = 0f;
                WasteProducer.ProduceWaste(cycle);
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;

            if (!Spawned || Faction != Faction.OfPlayer)
                yield break;

            if (assignedMech == null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "MechLovers_Gizmo_AssignMech".Translate(),
                    defaultDesc = "MechLovers_Gizmo_AssignMech_Desc".Translate(),
                    icon = TexCommand.Install,
                    action = BeginAssignTargeting
                };
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "MechLovers_Gizmo_UnassignMech".Translate(assignedMech.LabelShort),
                defaultDesc = "MechLovers_Gizmo_UnassignMech_Desc".Translate(),
                icon = TexCommand.ClearPrioritizedWork,
                action = delegate { SetAssignedMech(null); }
            };
        }

        private void BeginAssignTargeting()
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
                    && pawn.needs?.energy != null
            };

            Messages.Message(
                "MechLovers_Gizmo_SelectMechForBed".Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);

            Find.Targeter.BeginTargeting(
                parameters,
                delegate (LocalTargetInfo chosen) { OnMechChosen(chosen.Thing as Pawn); },
                null, null, null, null,
                TexCommand.Install,
                true, null, null);
        }

        private void OnMechChosen(Pawn mech)
        {
            if (mech == null || !Spawned)
                return;

            // 충전기와 같은 체급 제한을 쓴다. 침대 하나에 초중량 기체가 눕는 그림은 맞지 않는다.
            if (!Building_MechCharger.IsCompatibleWithCharger(def, mech.kindDef))
            {
                Messages.Message(
                    "MechLovers_Gizmo_MechTooHeavy".Translate(mech.LabelShort),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            // 한 기체가 여러 침대에 배정되면 어느 쪽으로 갈지 정해지지 않는다. 이전 배정을 푼다.
            Building_ChargingBed previous = FindFor(mech);
            previous?.SetAssignedMech(null);

            SetAssignedMech(mech);
        }

        private void SetAssignedMech(Pawn mech)
        {
            Pawn previous = assignedMech;
            assignedMech = mech;

            if (previous == null || previous == mech)
                return;

            // 배정에서 빠진 기체가 아직 이 침대에 누워 충전 중이면 일어나게 한다.
            // 그냥 두면 배정이 없는데도 자리를 계속 차지한다.
            if (previous.CurJobDef == MechLoversChargingBedDefOf.MechLovers_MechChargeInBed
                && previous.CurJob?.targetA.Thing == this)
            {
                previous.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        public override string GetInspectString()
        {
            string baseString = base.GetInspectString();

            if (assignedMech == null)
                return baseString;

            string line =
                "MechLovers_Inspect_AssignedMech".Translate(assignedMech.LabelShort);

            return baseString.NullOrEmpty() ? line : baseString + "\n" + line;
        }
    }
}
