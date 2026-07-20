using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MarinaFleetProgressIntegration
    {
        private const string GravshipControllerTypeName = "Verse.WorldComponent_GravshipController";
        private const string GravshipTypeName = "RimWorld.Planet.Gravship";
        private const string LaunchInfoTypeName = "RimWorld.LaunchInfo";

        private static FieldInfo gravshipEngineField;
        private static FieldInfo engineLaunchInfoField;
        private static FieldInfo launchInfoPilotField;
        private static FieldInfo launchInfoCopilotField;
        private static FieldInfo questRootField;

        public static void TryInstall(Harmony harmony)
        {
            if (harmony == null || !MarinaFleetProgressUtility.ModuleAvailable)
            {
                return;
            }

            TryInstallGravshipLaunchPatch(harmony);

            questRootField = AccessTools.Field(typeof(Quest), "root");
            MethodInfo questEnd = AccessTools.Method(
                typeof(Quest),
                nameof(Quest.End),
                new[] { typeof(QuestEndOutcome), typeof(bool), typeof(bool) });
            TryPatch(
                harmony,
                questEnd,
                postfix: new HarmonyMethod(typeof(MarinaFleetProgressIntegration), nameof(QuestEndPostfix)),
                label: "Quest.End");

            MethodInfo pawnKill = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.Kill),
                new[] { typeof(DamageInfo?), typeof(Hediff) });
            TryPatch(
                harmony,
                pawnKill,
                prefix: new HarmonyMethod(typeof(MarinaFleetProgressIntegration), nameof(PawnKillPrefix)),
                postfix: new HarmonyMethod(typeof(MarinaFleetProgressIntegration), nameof(PawnKillPostfix)),
                label: "Pawn.Kill");

            MethodInfo startCooldown = AccessTools.Method(
                typeof(Ability),
                nameof(Ability.StartCooldown),
                new[] { typeof(int) });
            TryPatch(
                harmony,
                startCooldown,
                prefix: new HarmonyMethod(typeof(MarinaFleetProgressIntegration), nameof(AbilityStartCooldownPrefix)),
                label: "Ability.StartCooldown");

            MethodInfo abilityTooltip = AccessTools.Method(
                typeof(AbilityDef),
                nameof(AbilityDef.GetTooltip),
                new[] { typeof(Pawn) });
            TryPatch(
                harmony,
                abilityTooltip,
                postfix: new HarmonyMethod(typeof(MarinaFleetProgressIntegration), nameof(AbilityGetTooltipPostfix)),
                label: "AbilityDef.GetTooltip");

            MethodInfo repairTicksPerHeal = AccessTools.PropertyGetter(
                typeof(JobDriver_RepairMech), "TicksPerHeal");
            TryPatch(
                harmony,
                repairTicksPerHeal,
                postfix: new HarmonyMethod(typeof(MarinaFleetProgressIntegration), nameof(RepairTicksPerHealPostfix)),
                label: "JobDriver_RepairMech.TicksPerHeal");
        }

        private static void TryInstallGravshipLaunchPatch(Harmony harmony)
        {
            Type controllerType = AccessTools.TypeByName(GravshipControllerTypeName);
            Type gravshipType = AccessTools.TypeByName(GravshipTypeName);
            Type launchInfoType = AccessTools.TypeByName(LaunchInfoTypeName);
            Type engineType = typeof(Building_GravEngine);

            gravshipEngineField = gravshipType == null ? null : AccessTools.Field(gravshipType, "engine");
            engineLaunchInfoField = AccessTools.Field(engineType, "launchInfo");
            launchInfoPilotField = launchInfoType == null ? null : AccessTools.Field(launchInfoType, "pilot");
            launchInfoCopilotField = launchInfoType == null ? null : AccessTools.Field(launchInfoType, "copilot");

            if (controllerType == null
                || gravshipEngineField == null
                || engineLaunchInfoField == null
                || launchInfoPilotField == null
                || launchInfoCopilotField == null)
            {
                Log.Warning("[Maidnoid Adventures] Gravship launch metadata was not found. Stormmarina launch progress was disabled.");
                return;
            }

            MethodInfo takeoffEnded = AccessTools.Method(controllerType, "TakeoffEnded");
            TryPatch(
                harmony,
                takeoffEnded,
                prefix: new HarmonyMethod(typeof(MarinaFleetProgressIntegration), nameof(GravshipTakeoffEndedPrefix)),
                label: "WorldComponent_GravshipController.TakeoffEnded");
        }

        private static void GravshipTakeoffEndedPrefix(object ___gravship)
        {
            if (___gravship == null)
            {
                return;
            }

            object engine = gravshipEngineField.GetValue(___gravship);
            object launchInfo = engine == null ? null : engineLaunchInfoField.GetValue(engine);
            Pawn pilot = launchInfo == null ? null : launchInfoPilotField.GetValue(launchInfo) as Pawn;
            Pawn copilot = launchInfo == null ? null : launchInfoCopilotField.GetValue(launchInfo) as Pawn;
            MarinaFleetProgressUtility.Progress?.NotifyGravshipLaunch(pilot, copilot);
        }

        private static void QuestEndPostfix(Quest __instance, QuestEndOutcome outcome)
        {
            if (__instance == null || outcome != QuestEndOutcome.Success || questRootField == null)
            {
                return;
            }

            Def root = questRootField.GetValue(__instance) as Def;
            MarinaFleetProgressUtility.Progress?.NotifyGravshipQuestCompleted(root?.defName);
        }

        private static void PawnKillPrefix(Pawn __instance, DamageInfo? dinfo, out Pawn __state)
        {
            __state = null;
            if (__instance?.RaceProps?.Humanlike != true || __instance.Dead || !dinfo.HasValue)
            {
                return;
            }

            Pawn killer = dinfo.Value.Instigator as Pawn;
            if (!MarinaFleetProgressUtility.IsPlayerFleetPawn(
                    killer,
                    MarinaFleetProgressUtility.PhantomsailDefName)
                || __instance.Faction == null
                || !__instance.HostileTo(killer))
            {
                return;
            }

            __state = killer;
        }

        private static void PawnKillPostfix(Pawn __instance, Pawn __state)
        {
            if (__state != null && __instance?.Dead == true)
            {
                MarinaFleetProgressUtility.Progress?.NotifyPhantomsailHostileHumanlikeKill(__state);
            }
        }

        private static void AbilityStartCooldownPrefix(Ability __instance, ref int ticks)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null
                || __instance?.def?.defName != MarinaFleetProgressUtility.TransportPodAbilityDefName
                || !MarinaFleetProgressUtility.HasHediff(
                    __instance.pawn,
                    MarinaFleetProgressUtility.PhantomsailRewardHediff))
            {
                return;
            }

            ticks = Math.Min(ticks, config.privateerPodCooldownTicks);
        }

        // 사략선장 인가 보유 폰의 포드 능력 툴팁에서 원본 재사용 대기시간(4.5일)을
        // 단축된 값(3일)으로 치환한다. 실제 쿨다운은 StartCooldown prefix가 처리한다.
        private static void AbilityGetTooltipPostfix(AbilityDef __instance, Pawn pawn, ref string __result)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null
                || __instance?.defName != MarinaFleetProgressUtility.TransportPodAbilityDefName
                || pawn == null
                || string.IsNullOrEmpty(__result)
                || !MarinaFleetProgressUtility.HasHediff(
                    pawn,
                    MarinaFleetProgressUtility.PhantomsailRewardHediff))
            {
                return;
            }

            string original = __instance.cooldownTicksRange.min.ToStringTicksToPeriod(
                allowSeconds: true, shortForm: false, canUseDecimals: true, allowYears: false);
            string reduced = config.privateerPodCooldownTicks.ToStringTicksToPeriod(
                allowSeconds: true, shortForm: false, canUseDecimals: true, allowYears: false);
            if (original != reduced)
            {
                __result = __result.Replace(original, reduced);
            }
        }

        // 자매 정비: 스톰마리나가 팬텀세일을 수리할 때 수리 간격을 단축한다.
        private static void RepairTicksPerHealPostfix(JobDriver_RepairMech __instance, ref int __result)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null || config.sisterRepairSpeedFactor <= 1f)
            {
                return;
            }

            Pawn worker = __instance?.pawn;
            Pawn target = __instance?.job?.GetTarget(Verse.AI.TargetIndex.A).Pawn;
            if (worker?.def?.defName != MarinaFleetProgressUtility.StormDefName
                || target?.def?.defName != MarinaFleetProgressUtility.PhantomsailDefName)
            {
                return;
            }

            __result = Math.Max(
                1,
                (int)Math.Round(__result / config.sisterRepairSpeedFactor));
        }

        private static void TryPatch(
            Harmony harmony,
            MethodInfo target,
            HarmonyMethod prefix = null,
            HarmonyMethod postfix = null,
            string label = null)
        {
            if (target == null)
            {
                Log.Warning("[Maidnoid Adventures] Patch target not found: " + (label ?? "unknown"));
                return;
            }

            try
            {
                harmony.Patch(target, prefix, postfix);
            }
            catch (Exception exception)
            {
                Log.Warning("[Maidnoid Adventures] Could not patch " + (label ?? target.Name) + ": " + exception.Message);
            }
        }
    }
}
