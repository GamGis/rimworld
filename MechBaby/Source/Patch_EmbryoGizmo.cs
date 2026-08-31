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

            List<Pawn> candidates = CollectBiologicalCandidates(map);
            for (int i = 0; i < candidates.Count; i++)
            {
                Pawn candidate = candidates[i];
                FloatMenuOption option = VanillaImplantOption.Invoke(
                    embryo,
                    new object[] { candidate, true }) as FloatMenuOption;

                // HAR deliberately returns a bare rejection when the embryo's source race
                // differs from the surrogate. Preserve that restriction, but show its reason.
                if (option == null && HasHarSurrogateRaceMismatch(embryo, candidate))
                {
                    string reason = "MechBaby_HarSurrogateRaceMismatch".Translate();
                    string label = "DisabledOption".Translate(candidate.LabelShort, reason);
                    option = new FloatMenuOption(label, null, candidate, UnityEngine.Color.white);
                }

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

        private static List<Pawn> CollectBiologicalCandidates(Map map)
        {
            // 자유 정착민은 바닐라 목록을 유지한다. 수감자는 현재 맵의 실제 guest 상태로 다시 모은다.
            //
            // [버그 이력] `FreeColonistsAndPrisonersSpawned` 는 MapPawns의 수감자 캐시에 의존한다.
            // 모드로 생성·전환된 일부 정식 수감자는 저장 데이터상 Prisoner이고 침대도 배정되어 있는데
            // 이 캐시에서 빠져 배아 이식 메뉴에 아예 나타나지 않았다. 후보만 복구하며, 실제 이식
            // 가능 여부는 호출자가 계속 바닐라 `CanImplantFloatOption`에 맡긴다.
            List<Pawn> candidates = new List<Pawn>();
            HashSet<Pawn> seen = new HashSet<Pawn>();

            List<Pawn> freeColonists = map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < freeColonists.Count; i++)
            {
                Pawn pawn = freeColonists[i];
                if (pawn != null && seen.Add(pawn))
                    candidates.Add(pawn);
            }

            // AllPawnsSpawned도 MapPawns.pawnsSpawned를 그대로 돌려주므로 같은 등록 누락을 공유한다.
            // ListerThings는 지도에 실제 Spawn된 Thing을 기준으로 하므로 그 장부를 완전히 우회한다.
            List<Thing> spawnedPawnThings = map.listerThings.ThingsInGroup(ThingRequestGroup.Pawn);
            for (int i = 0; i < spawnedPawnThings.Count; i++)
            {
                Pawn pawn = spawnedPawnThings[i] as Pawn;
                if (pawn != null
                    && pawn.Spawned
                    && pawn.Map == map
                    && pawn.IsPrisonerOfColony
                    && seen.Add(pawn))
                {
                    candidates.Add(pawn);
                }
            }

            return candidates;
        }

        private static bool HasHarSurrogateRaceMismatch(HumanEmbryo embryo, Pawn candidate)
        {
            if (embryo == null
                || candidate == null
                || candidate.gender != Gender.Female
                || candidate.IsQuestLodger()
                || !ModsConfig.IsActive("erdelf.HumanoidAlienRaces"))
                return false;

            // HAR reuses vanilla's RimWorld.CompHasPawnSources; it does not define an
            // AlienRace-namespaced comp. Match HAR's FirstOrDefault() semantics exactly.
            CompHasPawnSources sourcesComp = embryo.TryGetComp<CompHasPawnSources>();
            Pawn source = sourcesComp?.pawnSources != null && sourcesComp.pawnSources.Count > 0
                ? sourcesComp.pawnSources[0]
                : null;
            return source != null && source.def != candidate.def;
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
