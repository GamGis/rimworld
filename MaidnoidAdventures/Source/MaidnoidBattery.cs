using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    // 메이드노이드 전용 소모품 배터리.
    //
    // [왜 만들었나]
    //   메이드노이드는 충전기로 돌아가야만 에너지를 채울 수 있다.
    //   원정 중이거나 충전기에서 멀리 떨어져 있으면 그냥 멈춰 서서 기다리는 수밖에 없었다.
    //   현장에서 한 번 쓰고 없어지는 보급품을 두어 원정에 숨통을 틔운다.
    //
    // [사용 방식]
    //   ML 성격 주입기, MB 자궁과 같은 형태로 맞췄다. 아이템을 고르면 기즈모가 뜨고,
    //   대상 기체를 지정하면 가장 가까운 정착민이 들고 가서 사용한다.
    //   모드마다 조작이 다르면 쓰는 법을 또 찾아야 한다.
    public class MaidnoidBatteryExtension : DefModExtension
    {
        // 최대 에너지 대비 회복 비율. 0.25 면 25%.
        public float energyFraction = 0.25f;
    }

    public class CompProperties_MaidnoidBattery : CompProperties
    {
        public CompProperties_MaidnoidBattery()
        {
            compClass = typeof(Comp_MaidnoidBattery);
        }
    }

    public class Comp_MaidnoidBattery : ThingComp
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Thing battery = parent;
            if (battery?.Map == null || !battery.Spawned)
            {
                yield break;
            }

            MaidnoidBatteryExtension ext =
                battery.def.GetModExtension<MaidnoidBatteryExtension>();
            if (ext == null)
            {
                yield break;
            }

            var command = new Command_Action
            {
                defaultLabel = "MaidnoidAdventures_Gizmo_UseBattery".Translate(),
                defaultDesc = "MaidnoidAdventures_Gizmo_UseBattery_Desc".Translate(
                    Mathf.RoundToInt(ext.energyFraction * 100f)),
                icon = battery.def.uiIcon,
                iconAngle = battery.def.uiIconAngle,
                iconOffset = battery.def.uiIconOffset,
                action = delegate { BeginTargeting(battery); }
            };

            if (battery.IsForbidden(Faction.OfPlayer))
            {
                command.Disable("MaidnoidAdventures_Gizmo_BatteryForbidden".Translate());
            }

            yield return command;
        }

        private static void BeginTargeting(Thing battery)
        {
            var parameters = new TargetingParameters
            {
                canTargetPawns = true,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target =>
                    target.Thing is Pawn pawn
                    && MaidnoidRaceUtil.CanReceiveCharge(pawn)
            };

            Messages.Message(
                "MaidnoidAdventures_Gizmo_SelectBatteryTarget".Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);

            Find.Targeter.BeginTargeting(
                parameters,
                delegate (LocalTargetInfo chosen) { OnMechChosen(battery, chosen.Thing as Pawn); },
                null, null, null, null,
                TexCommand.Install,
                true, null, null);
        }

        private static void OnMechChosen(Thing battery, Pawn mech)
        {
            if (battery == null || !battery.Spawned || mech == null)
            {
                return;
            }

            // 메이드노이드가 아닌 기체는 규격이 맞지 않는다.
            // 대상 지정 단계에서 이미 걸리지만, 사유를 보여 줘야 왜 안 되는지 알 수 있다.
            if (!MaidnoidRaceUtil.IsMaidnoid(mech))
            {
                Messages.Message(
                    "MaidnoidAdventures_Battery_NotMaidnoid".Translate(mech.LabelShort),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (!MaidnoidRaceUtil.CanReceiveCharge(mech))
            {
                Messages.Message(
                    "MaidnoidAdventures_Battery_AlreadyFull".Translate(mech.LabelShort),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Pawn worker = FindWorker(battery, mech);
            if (worker == null)
            {
                Messages.Message(
                    "MaidnoidAdventures_Battery_NoWorker".Translate(),
                    mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Job job = JobMaker.MakeJob(
                MaidnoidBatteryDefOf.MaidnoidAdventures_UseMaidnoidBattery, mech, battery);
            job.count = 1;
            worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        private static Pawn FindWorker(Thing battery, Pawn mech)
        {
            Map map = battery.Map;
            if (map == null)
            {
                return null;
            }

            Pawn best = null;
            float bestDistance = float.MaxValue;

            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
            for (int index = 0; index < colonists.Count; index++)
            {
                Pawn candidate = colonists[index];
                if (candidate == null
                    || candidate.Dead
                    || candidate.Downed
                    || !candidate.RaceProps.Humanlike
                    || candidate.RaceProps.IsMechanoid)
                {
                    continue;
                }

                if (!candidate.CanReserveAndReach(
                        battery, PathEndMode.ClosestTouch, Danger.Deadly, 1, 1))
                {
                    continue;
                }

                if (!candidate.CanReach(mech, PathEndMode.Touch, Danger.Deadly))
                {
                    continue;
                }

                float distance = candidate.Position.DistanceToSquared(battery.Position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            return best;
        }

        // 배터리 한 개를 소모해 기체 에너지를 채운다.
        public static bool Apply(Thing battery, Pawn mech)
        {
            MaidnoidBatteryExtension ext =
                battery?.def?.GetModExtension<MaidnoidBatteryExtension>();
            Need_MechEnergy energy = mech?.needs?.energy;
            if (ext == null || energy == null)
            {
                return false;
            }

            float before = energy.CurLevel;
            energy.CurLevel = Mathf.Min(
                energy.MaxLevel,
                energy.CurLevel + energy.MaxLevel * ext.energyFraction);

            // 낱개로만 소모한다. 더미째 사라지면 손해가 크다.
            if (battery.stackCount > 1)
            {
                battery.SplitOff(1).Destroy();
            }
            else
            {
                battery.Destroy();
            }

            Messages.Message(
                "MaidnoidAdventures_Battery_Done".Translate(
                    mech.LabelShort,
                    Mathf.RoundToInt(energy.CurLevel - before)),
                mech, MessageTypeDefOf.PositiveEvent, false);
            return true;
        }
    }

    [DefOf]
    public static class MaidnoidBatteryDefOf
    {
        public static JobDef MaidnoidAdventures_UseMaidnoidBattery;

        static MaidnoidBatteryDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MaidnoidBatteryDefOf));
        }
    }
}
