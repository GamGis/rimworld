using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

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
    //   바닐라 충전기와 같은 속도(하루 50)로 충전한다. 폐기물은 만들지 않는다.
    //
    //   폐기물 컴포넌트를 붙였다가 두 번 사고가 나서 걷어냈다.
    //   `CompProperties_WasteProducer` 만 붙이면 컨테이너가 없어 WorkGiver 가 예외를 던지고,
    //   `CompProperties_ThingContainer` 를 나중에 추가하면 이미 지어 둔 침대의 저장 데이터에
    //   그 노드가 없어 `Scribe_Deep` 이 `innerContainer` 를 null 로 덮어쓴다.
    //   그러면 `CompThingContainer.CompTick` 이 매 틱 NullReferenceException 을 낸다.
    //   실측상 명명 메이드노이드는 `WastepacksPerRecharge` 가 0 이라 폐기물이 애초에 안 나온다.
    //   얻는 것이 없으므로 기능을 빼고, 대신 전력 소모를 올려 균형을 맞춘다.
    //
    //   `Need_MechEnergy.currentCharger` 는 건드리지 않는다.
    //   `PawnUtility.GetPosture` 가 `p.IsCharging()`(= currentCharger != null) 이면 자세를
    //   무조건 Standing 으로 되돌리기 때문이다. 그걸 세우면 침대에 서 있는 그림이 된다.
    public class Building_ChargingBed : Building_Bed
    {
        // 바닐라 Building_MechCharger 와 동일한 값. 하루 50 회복.
        public const float ChargePerTick = 0.00083333335f;

        private Pawn assignedMech;

        private CompPowerTrader cachedPower;

        public Pawn AssignedMech => assignedMech;

        public CompPowerTrader Power =>
            cachedPower ?? (cachedPower = GetComp<CompPowerTrader>());

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref assignedMech, "mechLoversAssignedMech");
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
            if (!IsWeightClassAllowed(mech))
                return false;

            return FreeSlotFor(mech) >= 0;
        }

        // 배정할 때와 실제 충전을 시작·유지할 때 같은 체급 판정을 쓴다.
        // 옵션이 꺼져 있으면 XML의 Light/Medium 목록을 그대로 따르고,
        // 켜져 있으면 Heavy/UltraHeavy를 포함한 모든 메카 체급을 허용한다.
        private bool IsWeightClassAllowed(Pawn mech)
        {
            return mech?.kindDef != null
                && (MechLoversMod.AllMechWeightClassesInChargingBedOn
                    || Building_MechCharger.IsCompatibleWithCharger(def, mech.kindDef));
        }

        // 메카가 누울 수 있는 수면 칸. 이미 누워 있으면 그 칸을 그대로 돌려준다.
        //
        // 지금 누워 있는 폰만 보면 안 된다. 바닐라는 소유자 목록의 인덱스를 그대로 수면 칸으로 쓴다
        // (`Building_Bed.IsOwner` 가 `AssignedPawnsForReading.IndexOf(p)` 를 슬롯으로 돌려준다).
        // 정착민이 일하러 나가 있으면 그 칸이 비어 보이므로, 메카가 그 자리를 차지했다가
        // 나중에 돌아온 정착민과 같은 칸에 겹쳐 눕는다. 실제로 그 증상이 났다.
        // 그래서 소유자에게 배정된 칸은 비어 있어도 건너뛴다.
        public int FreeSlotFor(Pawn mech)
        {
            int reserved = CompAssignableToPawn?.AssignedPawnsForReading?.Count ?? 0;

            // 이미 누워 있다면 그 칸을 유지한다. 도중에 칸을 바꾸면 그림이 튄다.
            for (int slot = 0; slot < SleepingSlotsCount; slot++)
            {
                if (GetCurOccupant(slot) == mech)
                    return slot;
            }

            // 뒤쪽 칸부터 고른다.
            //
            // 사람은 소유자 목록 순서대로 앞 칸을 쓰므로 메카가 뒤를 쓰면 자리가 겹치지 않는다.
            // 그리고 MechBaby 의 러빙 파트너 잡이 `Bed.GetSleepingSlotPos(1)` 로 뒤 칸을 쓰기 때문에,
            // 앞에서부터 고르면 소유자가 없는 침대에서 충전은 0번, 러빙은 1번이 되어
            // 같은 침대인데 눕는 자리가 달라진다(사용자 제보). 뒤에서부터 고르면 둘이 일치한다.
            for (int slot = SleepingSlotsCount - 1; slot >= reserved; slot--)
            {
                if (GetCurOccupant(slot) == null)
                    return slot;
            }

            return -1;
        }

        public void ChargeMech(Pawn mech, int delta)
        {
            if (mech?.needs?.energy == null || Power == null || !Power.PowerOn)
                return;

            mech.needs.energy.CurLevel += ChargePerTick * delta;
        }

        // 지금 이 침대에서 실제로 충전 중인 기체. 아니면 null.
        // 인스펙트 문구와 충전 연출이 같은 판정을 쓰도록 한 곳에 모은다.
        public Pawn ChargingMech
        {
            get
            {
                if (assignedMech == null || Power == null || !Power.PowerOn)
                    return null;
                if (assignedMech.CurJobDef
                    != MechLoversChargingBedDefOf.MechLovers_MechChargeInBed)
                    return null;
                if (assignedMech.CurJob?.targetA.Thing != this)
                    return null;

                return assignedMech;
            }
        }

        // 충전 연출.
        //
        // 이게 없으면 충전이 되고 있는지 화면으로 알 수가 없다(사용자 제보).
        // 바닐라 `Mote_MechCharging`의 파란 몸 실루엣은 유지하되, 그 Def 자체는 쓰지 않는다.
        // 원본 Graphic_PawnBodySilhouette가 침대의 폰에게 story가 있다고 가정해 메카에서 NRE를 내므로,
        // 메카 몸체만 그리는 우리 전용 null-safe 그래픽 Def를 연결한다.
        private Mote moteCharging;

        private Sustainer sustainerCharging;

        protected override void Tick()
        {
            base.Tick();

            Pawn mech = ChargingMech;
            if (mech == null)
            {
                EndChargingEffects();
                return;
            }

            if (moteCharging == null || moteCharging.Destroyed)
            {
                moteCharging = MoteMaker.MakeAttachedOverlay(
                    mech,
                    MechLoversChargingBedDefOf.MechLovers_Mote_ChargingBed,
                    Vector3.zero);
            }

            moteCharging?.Maintain();

            if (sustainerCharging == null)
            {
                sustainerCharging =
                    SoundDefOf.MechChargerCharging.TrySpawnSustainer(SoundInfo.InMap(this));
            }

            sustainerCharging?.Maintain();
        }

        private void EndChargingEffects()
        {
            moteCharging = null;

            if (sustainerCharging != null)
            {
                sustainerCharging.End();
                sustainerCharging = null;
            }
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            // 침대가 사라져도 소리가 남으면 맵에서 계속 웅웅거린다.
            EndChargingEffects();
            base.DeSpawn(mode);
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

            if (!IsWeightClassAllowed(mech))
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

            // 왜 안 쓰이는지 침대에서 바로 보이게 한다. 이게 없으면 전력이 끊긴 것인지
            // 조건이 안 된 것인지 알아내려고 게임을 다시 켜 봐야 한다.
            if (Power == null || !Power.PowerOn)
            {
                line += " (" + "MechLovers_Inspect_NoPower".Translate() + ")";
            }
            else if (ChargingMech != null)
            {
                line += " (" + "MechLovers_Inspect_Charging".Translate() + ")";
            }

            return baseString.NullOrEmpty() ? line : baseString + "\n" + line;
        }
    }
}
