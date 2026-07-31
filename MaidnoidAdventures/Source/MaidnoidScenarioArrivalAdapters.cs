using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 원본 애드온별 자동 합류 경로는 서로 다르므로, 각 경로를 독립 어댑터로 둔다.
    // 이 첫 어댑터는 원본 설정이나 저장 필드를 바꾸지 않고, 시나리오 저장에서만
    // 비비안의 "메크링크 감지" 진입점 하나를 보류한다.
    internal static class MaidnoidScenarioArrivalAdapters
    {
        public static void TryInstall(Harmony harmony)
        {
            TryInstallAdapter(
                "SteelVivian",
                () => SteelVivianArrivalAdapter.TryInstall(harmony));
            TryInstallAdapter(
                "Stormmarina",
                () => StormmarinaArrivalAdapter.TryInstall(harmony));
            TryInstallAdapter(
                "SortieLion",
                () => SortieLionArrivalAdapter.TryInstall(harmony));
            TryInstallAdapter(
                "Azurtrail",
                () => AzurtrailArrivalAdapter.TryInstall(harmony));
            TryInstallAdapter(
                "Magna Fortress",
                () => MagnaFortressArrivalAdapter.TryInstall(harmony));
        }

        private static void TryInstallAdapter(
            string displayName,
            Action installer)
        {
            try
            {
                installer();
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] "
                    + displayName
                    + " scenario arrival adapter was skipped: "
                    + exception.GetBaseException().Message);
            }
        }

        public static bool AllowOriginalArrival()
        {
            return !(MaidnoidCampaignUtility.Progress?.IsScenario ?? false);
        }

        public static void TryPatchGate(
            Harmony harmony,
            string componentTypeName,
            string methodName,
            Type patchType,
            string prefixName,
            string displayName)
        {
            Type componentType = AccessTools.TypeByName(componentTypeName);
            if (componentType == null)
            {
                return;
            }

            MethodInfo target = AccessTools.Method(componentType, methodName);
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] "
                    + displayName
                    + " arrival entry point "
                    + methodName
                    + " was not found; that scenario route is inactive.");
                return;
            }

            try
            {
                harmony.Patch(
                    target,
                    prefix: new HarmonyMethod(patchType, prefixName));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] "
                    + displayName
                    + " scenario arrival hold could not be installed: "
                    + exception.Message);
            }
        }
    }

    internal static class SteelVivianArrivalAdapter
    {
        private const string PromptComponentTypeName =
            "proj.vivian.WorldComp_VivianMechlinkPrompt";
        private const string MechlinkDetectedMethodName =
            "OnMechlinkDetected";
        private const string MarkResolvedMethodName =
            "MarkResolved";
        private const string GrantVivianAndSpawnMethodName =
            "DoOption1_GrantSteelVivianAndSpawn";
        private const string GrantSpawnAndSubcoreMethodName =
            "DoOption2_GrantSpawnAndSubcoreSamePod";
        private const string GrantSpawnOnlyMethodName =
            "DoOption3_GrantSpawnOnly";

        private static MethodInfo getComponentMethod;
        private static MethodInfo markResolvedMethod;
        private static MethodInfo grantVivianAndSpawnMethod;
        private static MethodInfo grantSpawnAndSubcoreMethod;
        private static MethodInfo grantSpawnOnlyMethod;
        private static FieldInfo promptResolvedField;

        public static void TryInstall(Harmony harmony)
        {
            Type promptComponentType =
                AccessTools.TypeByName(PromptComponentTypeName);
            if (promptComponentType == null)
            {
                return;
            }

            MethodInfo mechlinkDetected = AccessTools.Method(
                promptComponentType,
                MechlinkDetectedMethodName);
            MethodInfo markResolved = AccessTools.Method(
                promptComponentType,
                MarkResolvedMethodName);
            markResolvedMethod = markResolved;
            getComponentMethod = AccessTools.Method(promptComponentType, "Get");
            grantVivianAndSpawnMethod = AccessTools.Method(
                promptComponentType,
                GrantVivianAndSpawnMethodName);
            grantSpawnAndSubcoreMethod = AccessTools.Method(
                promptComponentType,
                GrantSpawnAndSubcoreMethodName);
            grantSpawnOnlyMethod = AccessTools.Method(
                promptComponentType,
                GrantSpawnOnlyMethodName);
            promptResolvedField = AccessTools.Field(
                promptComponentType,
                "promptResolved");

            if (mechlinkDetected == null
                || markResolved == null
                || getComponentMethod == null
                || grantVivianAndSpawnMethod == null
                || grantSpawnAndSubcoreMethod == null
                || grantSpawnOnlyMethod == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SteelVivian mechlink arrival "
                    + "or negotiation entry point was not found; "
                    + "scenario arrival hold is inactive.");
                return;
            }

            try
            {
                harmony.Patch(
                    mechlinkDetected,
                    prefix: new HarmonyMethod(
                        typeof(SteelVivianArrivalAdapter),
                        nameof(MechlinkDetectedPrefix)));
                harmony.Patch(
                    markResolved,
                    postfix: new HarmonyMethod(
                        typeof(SteelVivianArrivalAdapter),
                        nameof(MarkResolvedPostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SteelVivian scenario arrival hold "
                    + "could not be installed: "
                    + exception.Message);
            }
        }

        // 원본은 이 메서드에서 3일 뒤의 비비안 통신 제안을 예약한다.
        // 일반 모드와 기존 저장은 원본 흐름을 그대로 통과시키고, 시나리오만 보류한다.
        public static bool MechlinkDetectedPrefix()
        {
            if (MaidnoidScenarioArrivalAdapters.AllowOriginalArrival())
            {
                return true;
            }

            MaidnoidChapterZeroUtility.TryScheduleIfReady();
            return false;
        }

        public static void MarkResolvedPostfix()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario == true)
            {
                progress.ResolveChapterZeroNegotiation();
            }
        }

        public static bool TryOpenScenarioNegotiation()
        {
            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                if (component == null)
                {
                    return false;
                }

                if (promptResolvedField?.GetValue(component) is bool resolved
                    && resolved)
                {
                    MaidnoidCampaignUtility.Progress
                        ?.ResolveChapterZeroNegotiation();
                    return true;
                }

                MaidnoidCampaignWorldComponent progress =
                    MaidnoidCampaignUtility.Progress;
                return progress?.TryOpenChapterZeroVivianDialogue() == true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SteelVivian scenario negotiation "
                    + "could not be opened: "
                    + exception.Message);
                return false;
            }
        }

        public static bool TryResolveScenarioChoice(
            MaidnoidVivianArrivalChoice choice)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return false;
            }

            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                MethodInfo grantMethod = choice switch
                {
                    MaidnoidVivianArrivalChoice.SteelVivianAndSpawn =>
                        grantVivianAndSpawnMethod,
                    MaidnoidVivianArrivalChoice.SpawnAndSubcore =>
                        grantSpawnAndSubcoreMethod,
                    MaidnoidVivianArrivalChoice.SpawnOnly =>
                        grantSpawnOnlyMethod,
                    _ => null
                };
                if (component == null
                    || grantMethod == null
                    || markResolvedMethod == null)
                {
                    return false;
                }

                grantMethod.Invoke(component, null);
                MaidnoidCampaignUtility.Progress
                    ?.RecordVivianArrivalChoice(choice);
                markResolvedMethod.Invoke(component, null);
                return true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SteelVivian scenario choice "
                    + "could not be resolved: "
                    + exception.GetBaseException().Message);
                return false;
            }
        }
    }

    internal static class StormmarinaArrivalAdapter
    {
        private const string ArrivalComponentTypeName =
            "Marina.WorldComp_MarinaOnce";
        private const string ShowChoiceMethodName =
            "ShowGrantChoiceDialog";
        private const string ScenarioGrantMethodName =
            "GrantMarinaOnMap";

        private static MethodInfo getComponentMethod;
        private static MethodInfo scenarioGrantMethod;
        private static FieldInfo grantedField;

        public static void TryInstall(Harmony harmony)
        {
            Type arrivalComponentType =
                AccessTools.TypeByName(ArrivalComponentTypeName);
            if (arrivalComponentType == null)
            {
                return;
            }

            MethodInfo showChoice = AccessTools.Method(
                arrivalComponentType,
                ShowChoiceMethodName,
                new[] { typeof(Map) });
            getComponentMethod = AccessTools.Method(
                arrivalComponentType,
                "Get",
                Type.EmptyTypes);
            scenarioGrantMethod = AccessTools.Method(
                arrivalComponentType,
                ScenarioGrantMethodName,
                new[] { typeof(Map), typeof(string) });
            grantedField = AccessTools.Field(
                arrivalComponentType,
                "Granted");
            if (showChoice == null
                || getComponentMethod == null
                || scenarioGrantMethod == null
                || grantedField == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Stormmarina arrival choice "
                    + "contract was not found; scenario arrival route is inactive.");
                return;
            }

            try
            {
                harmony.Patch(
                    showChoice,
                    prefix: new HarmonyMethod(
                        typeof(StormmarinaArrivalAdapter),
                        nameof(ShowChoicePrefix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Stormmarina scenario arrival hold "
                    + "could not be installed: "
                    + exception.Message);
            }
        }

        // 원본은 새 게임 초기 스캔과 메크링크 설치 이벤트 양쪽에서 이 메서드로
        // 합류 선택창을 연다. 공통 출구 하나만 막아 원본 상태를 훼손하지 않는다.
        public static bool ShowChoicePrefix()
        {
            return MaidnoidScenarioArrivalAdapters.AllowOriginalArrival();
        }

        public static bool TryGrantScenarioPawn(
            Map map,
            string mechDefName)
        {
            if (map == null
                || !map.IsPlayerHome
                || mechDefName.NullOrEmpty()
                || MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return false;
            }

            if (PlayerAlreadyHas(mechDefName))
            {
                MarkOriginalGrantResolved();
                return true;
            }

            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                if (component == null || scenarioGrantMethod == null)
                {
                    return false;
                }

                scenarioGrantMethod.Invoke(
                    component,
                    new object[] { map, mechDefName });
                grantedField?.SetValue(component, true);
                MarinaFleetProgressUtility.ReconcileFleetConnections();
                MarinaFleetProgressUtility
                    .ScheduleFleetConnectionReconcile();
                return true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Stormmarina route could not "
                    + "grant "
                    + mechDefName
                    + ": "
                    + exception.GetBaseException().Message);
                return false;
            }
        }

        public static void MarkOriginalGrantResolved()
        {
            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                grantedField?.SetValue(component, true);
            }
            catch
            {
                // The MA campaign owns this route. Failing to mirror the
                // optional source component must not revoke an existing pawn.
            }
        }

        private static bool PlayerAlreadyHas(string mechDefName)
        {
            IEnumerable<Pawn> pawns =
                PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == mechDefName)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal static class SortieLionArrivalAdapter
    {
        private const string ArrivalComponentTypeName =
            "Sortie.WorldComp_SortieOnce";
        private const string GrantMethodName =
            "GrantOrConsumeBySetting";
        private const string ScenarioGrantMethodName =
            "GrantSortieOnMap";

        private static MethodInfo getComponentMethod;
        private static MethodInfo scenarioGrantMethod;
        private static FieldInfo grantedField;

        public static void TryInstall(Harmony harmony)
        {
            Type arrivalComponentType =
                AccessTools.TypeByName(ArrivalComponentTypeName);
            if (arrivalComponentType == null)
            {
                return;
            }

            MethodInfo originalGrant = AccessTools.Method(
                arrivalComponentType,
                GrantMethodName);
            getComponentMethod = AccessTools.Method(
                arrivalComponentType,
                "Get");
            scenarioGrantMethod = AccessTools.Method(
                arrivalComponentType,
                ScenarioGrantMethodName);
            grantedField = AccessTools.Field(
                arrivalComponentType,
                "Granted");

            if (originalGrant == null
                || getComponentMethod == null
                || scenarioGrantMethod == null
                || grantedField == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SortieLion scenario grant "
                    + "contract was not found; that scenario route is inactive.");
                return;
            }

            try
            {
                harmony.Patch(
                    originalGrant,
                    prefix: new HarmonyMethod(
                        typeof(SortieLionArrivalAdapter),
                        nameof(GrantPrefix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SortieLion scenario arrival "
                    + "adapter could not be installed: "
                    + exception.Message);
            }
        }

        public static bool GrantPrefix()
        {
            return MaidnoidScenarioArrivalAdapters.AllowOriginalArrival();
        }

        public static bool TryGrantScenarioSortie(Map map)
        {
            if (map == null || !map.IsPlayerHome)
            {
                return false;
            }

            if (PlayerAlreadyHasSortie())
            {
                MarkOriginalGrantResolved();
                return true;
            }

            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                if (component == null || scenarioGrantMethod == null)
                {
                    return false;
                }

                scenarioGrantMethod.Invoke(component, new object[] { map });
                grantedField?.SetValue(component, true);
                return true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SortieLion could not join after "
                    + "chapter one: "
                    + exception.GetBaseException().Message);
                return false;
            }
        }

        private static bool PlayerAlreadyHasSortie()
        {
            IEnumerable<Pawn> pawns =
                PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == "Mech_Sortie")
                {
                    return true;
                }
            }

            return false;
        }

        private static void MarkOriginalGrantResolved()
        {
            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                grantedField?.SetValue(component, true);
            }
            catch
            {
                // The player already owns Sortie; failure to mirror the optional
                // source component must not duplicate or revoke that pawn.
            }
        }
    }

    internal static class AzurtrailArrivalAdapter
    {
        private const string ArrivalComponentTypeName =
            "Azur.WorldComp_AzurOnce";
        private const string ScenarioGrantMethodName =
            "GrantMechOnMap";

        private static MethodInfo getComponentMethod;
        private static MethodInfo scenarioGrantMethod;
        private static FieldInfo grantedField;

        public static void TryInstall(Harmony harmony)
        {
            Type arrivalComponentType =
                AccessTools.TypeByName(ArrivalComponentTypeName);
            if (arrivalComponentType == null)
            {
                return;
            }

            getComponentMethod = AccessTools.Method(
                arrivalComponentType,
                "Get");
            scenarioGrantMethod = AccessTools.Method(
                arrivalComponentType,
                ScenarioGrantMethodName);
            grantedField = AccessTools.Field(
                arrivalComponentType,
                "Granted");

            MaidnoidScenarioArrivalAdapters.TryPatchGate(
                harmony,
                ArrivalComponentTypeName,
                "InitialScanAndMaybeGrant",
                typeof(AzurtrailArrivalAdapter),
                nameof(ArrivalPrefix),
                "Azurtrail");
            MaidnoidScenarioArrivalAdapters.TryPatchGate(
                harmony,
                ArrivalComponentTypeName,
                "OnMechlinkInstalled",
                typeof(AzurtrailArrivalAdapter),
                nameof(ArrivalPrefix),
                "Azurtrail");
        }

        public static bool ArrivalPrefix()
        {
            return MaidnoidScenarioArrivalAdapters.AllowOriginalArrival();
        }

        public static bool TryGrantScenarioAzur(Map map)
        {
            if (map == null || !map.IsPlayerHome)
            {
                return false;
            }

            if (PlayerAlreadyHasAzur())
            {
                MarkOriginalGrantResolved();
                return true;
            }

            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                if (component == null || scenarioGrantMethod == null)
                {
                    return false;
                }

                scenarioGrantMethod.Invoke(component, new object[] { map });
                grantedField?.SetValue(component, true);
                return true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Azurtrail could not join after "
                    + "chapter two: "
                    + exception.GetBaseException().Message);
                return false;
            }
        }

        private static bool PlayerAlreadyHasAzur()
        {
            IEnumerable<Pawn> pawns =
                PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == "Mech_Azurtrail")
                {
                    return true;
                }
            }

            return false;
        }

        private static void MarkOriginalGrantResolved()
        {
            try
            {
                object component = getComponentMethod?.Invoke(null, null);
                grantedField?.SetValue(component, true);
            }
            catch
            {
                // The source component is optional; an already-owned Azurtrail
                // must never be duplicated or revoked because mirroring failed.
            }
        }
    }

    internal static class MagnaFortressArrivalAdapter
    {
        private const string ArrivalComponentTypeName =
            "proj.morgan.MorganTickComponent";
        private const string ScoreComponentTypeName =
            "proj.morgan.MorganGameComponent";
        private const string GrantMethodName = "TryGrantMagna";
        private static FieldInfo magnaGrantedField;
        private static FieldInfo morganScoreField;
        private static Type scoreComponentType;

        public static void TryInstall(Harmony harmony)
        {
            MaidnoidScenarioArrivalAdapters.TryPatchGate(
                harmony,
                ArrivalComponentTypeName,
                GrantMethodName,
                typeof(MagnaFortressArrivalAdapter),
                nameof(GrantPrefix),
                "Magna Fortress");

            Type componentType =
                AccessTools.TypeByName(ArrivalComponentTypeName);
            MethodInfo target = componentType == null
                ? null
                : AccessTools.Method(
                    componentType,
                    GrantMethodName,
                    Type.EmptyTypes);
            if (target == null)
            {
                return;
            }

            magnaGrantedField =
                AccessTools.Field(componentType, "magnaGranted");
            scoreComponentType =
                AccessTools.TypeByName(ScoreComponentTypeName);
            morganScoreField = scoreComponentType == null
                ? null
                : AccessTools.Field(scoreComponentType, "MorganScore");

            harmony.Patch(
                target,
                postfix: new HarmonyMethod(
                    typeof(MagnaFortressArrivalAdapter),
                    nameof(GrantPostfix)));
        }

        // 원본 모드는 메크링크를 찾는 즉시 마그나를 지급한다. 일반 모드에서는
        // 그대로 통과시키고, 시나리오에서는 3장 종료의 4장 진입 승인까지 보류한다.
        public static bool GrantPrefix(
            object __instance,
            out bool __state)
        {
            __state = WasAlreadyGranted(__instance);
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true)
            {
                return true;
            }

            return campaign.HasMilestone(
                MaidnoidMilestone.MagnaArrivalUnlocked);
        }

        public static void GrantPostfix(
            object __instance,
            bool __state)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true
                || __state
                || !WasAlreadyGranted(__instance))
            {
                return;
            }

            if (!TryReadMorganScore(out int score))
            {
                return;
            }

            Messages.Message(
                "MaidnoidAdventures_MagnaArrivalStoredScore"
                    .Translate(score),
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        private static bool WasAlreadyGranted(object instance)
        {
            try
            {
                return magnaGrantedField?.GetValue(instance)
                    is bool granted
                    && granted;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryReadMorganScore(out int score)
        {
            score = 0;
            try
            {
                Game game = Current.Game;
                GameComponent component =
                    game?.GetComponent(scoreComponentType);
                if (component == null
                    || morganScoreField?.GetValue(component)
                        is not int storedScore)
                {
                    return false;
                }

                score = Math.Max(0, storedScore);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
