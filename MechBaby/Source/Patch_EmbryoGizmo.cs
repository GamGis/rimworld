using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechBaby
{
    // Vanilla embryo validation assumes a normal biological pregnancy target. Mechs
    // use MechBaby's artificial-womb workflow instead.
    [HarmonyPatch(typeof(HumanEmbryo), "CanImplantReport")]
    public static class Patch_HumanEmbryo_CanImplantReport
    {
        public static bool Prefix(Pawn pawn, ref AcceptanceReport __result)
        {
            if (pawn?.RaceProps?.IsMechanoid != true)
                return true;

            __result = new AcceptanceReport("MechBaby_UseEmbryoTransferProcedure".Translate());
            return false;
        }

        // Some race mods leave vanilla's candidate scan with an incomplete pawn
        // setup. A failed report should disable that candidate, never break the
        // entire embryo gizmo while the item is being carried.
        public static Exception Finalizer(Exception __exception, ref AcceptanceReport __result)
        {
            if (!(__exception is NullReferenceException))
                return __exception;

            __result = new AcceptanceReport("MechBaby_CannotReceiveHumanEmbryo".Translate());
            return null;
        }
    }

    // Replaces only the click action behind vanilla's embryo gizmo. Its regular
    // human entries are rebuilt through the private helper, then womb mechs join
    // the same FloatMenu instead of receiving a separate command.
    [HarmonyPatch(typeof(HumanEmbryo), nameof(HumanEmbryo.GetGizmos))]
    public static class Patch_HumanEmbryo_ImplantMenu
    {
        private static readonly MethodInfo VanillaImplantOption = AccessTools.Method(
            typeof(HumanEmbryo),
            "CanImplantFloatOption",
            new[] { typeof(Pawn), typeof(bool) });

        public static void Postfix(ref IEnumerable<Gizmo> __result, HumanEmbryo __instance)
        {
            __result = ReplaceImplantAction(__result, __instance);
        }

        private static IEnumerable<Gizmo> ReplaceImplantAction(
            IEnumerable<Gizmo> gizmos,
            HumanEmbryo embryo)
        {
            foreach (Gizmo gizmo in gizmos)
            {
                Command_Action command = gizmo as Command_Action;
                if (command != null && IsVanillaImplantCommand(command))
                {
                    command.action = delegate { ShowCombinedImplantMenu(embryo); };
                }

                yield return gizmo;
            }
        }

        private static bool IsVanillaImplantCommand(Command_Action command)
        {
            if (command.action == null || command.action.Target == null)
                return false;

            Type targetType = command.action.Target.GetType();
            return command.action.Method.Name == "<GetGizmos>b__0"
                && targetType.FullName != null
                && targetType.FullName.Contains("HumanEmbryo+<>c__DisplayClass11_0");
        }

        private static void ShowCombinedImplantMenu(HumanEmbryo embryo)
        {
            // 배아가 놓인 맵을 쓴다. `Find.CurrentMap` 은 플레이어가 지금 보고 있는 맵이라
            // 다른 맵의 배아를 조작하면 엉뚱한 폰 목록이 나온다.
            Map map = embryo?.MapHeld ?? Find.CurrentMap;
            if (embryo == null || map == null || VanillaImplantOption == null)
                return;

            List<FloatMenuOption> options = new List<FloatMenuOption>();

            // 바닐라와 같은 후보 집합을 쓴다.
            //
            // [버그 이력] 여기서 `FreeColonistsSpawned` 를 쓰는 바람에 **수감자가 통째로 빠졌다.**
            // 바닐라 `HumanEmbryo.GetGizmos` 는 `FreeColonistsAndPrisonersSpawned` 를 순회하므로
            // 이 모드를 켜면 수감자 대리모 이식이 불가능해졌다(커뮤니티 제보).
            // 우리는 이 메뉴의 동작만 바꿔 끼우는 입장이므로 후보 집합은 바닐라를 그대로 따라야 한다.
            List<Pawn> candidates = map.mapPawns.FreeColonistsAndPrisonersSpawned;
            for (int i = 0; i < candidates.Count; i++)
            {
                FloatMenuOption option = VanillaImplantOption.Invoke(
                    embryo,
                    new object[] { candidates[i], true }) as FloatMenuOption;
                if (option != null)
                    options.Add(option);
            }

            // Add only player mechs with a MechBaby artificial womb.
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn mech = pawns[i];
                if (IsEligibleMech(mech))
                    options.Add(CreateMechOption(embryo, mech));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static bool IsEligibleMech(Pawn pawn)
        {
            return pawn != null
                && pawn.Faction == Faction.OfPlayer
                && pawn.RaceProps?.IsMechanoid == true
                && !pawn.Dead
                && MechBabyValidator.HasWomb(pawn)
                && !MechBabyValidator.IsPregnant(pawn);
        }

        private static FloatMenuOption CreateMechOption(HumanEmbryo embryo, Pawn mech)
        {
            string label = "MechBaby_MenuImplantEmbryo".Translate(mech.LabelShort);
            Pawn worker = mech.GetOverseer();

            if (!MechBabyValidator.IsValidEmbryoItem(embryo))
                return CreateMechFloatMenuOption(
                    label + " (" + "MechBaby_InvalidEmbryo".Translate() + ")", null, mech);

            if (worker == null || worker.Dead || worker.Downed || worker.Drafted || worker.InMentalState)
                return CreateMechFloatMenuOption(
                    label + " (" + "MechBaby_NotOverseer".Translate() + ")", null, mech);

            if (!worker.CanReach(embryo, PathEndMode.ClosestTouch, Danger.Deadly)
                || !worker.CanReserve(embryo, 1, 1, null, false)
                || !worker.CanReach(mech, PathEndMode.Touch, Danger.Deadly)
                || !worker.CanReserve(mech, 1, 1, null, false))
            {
                return CreateMechFloatMenuOption(
                    label + " (" + "MechBaby_CannotReach".Translate() + ")", null, mech);
            }

            return CreateMechFloatMenuOption(label, delegate
            {
                JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail("MechBaby_DoImplantEmbryo");
                if (jobDef == null)
                    return;

                Job job = JobMaker.MakeJob(jobDef, embryo, mech);
                job.count = 1;
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, mech, MenuOptionPriority.High);
        }

        private static FloatMenuOption CreateMechFloatMenuOption(
            string label,
            Action action,
            Pawn mech,
            MenuOptionPriority priority = MenuOptionPriority.Default)
        {
            return new FloatMenuOption(
                label,
                action,
                mech,
                UnityEngine.Color.white,
                priority,
                null,
                mech);
        }
    }
}
