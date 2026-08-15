using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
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
            MaidnoidScenarioArrivalAgeUtility.TryInstall(harmony);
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

    // 시나리오의 대장들은 오래된 인격을 새 현지 차체에 연결해 보내는
    // 방식으로 합류한다. 원본 모드가 PawnKind의 무작위 연령을 쓰더라도,
    // MA가 직접 호출한 합류 생성 범위 안에서만 새 차체의 두 연령을 0으로
    // 맞춘다. 일반 모드의 자동 합류와 배양·적 생성에는 개입하지 않는다.
    internal static class MaidnoidScenarioArrivalAgeUtility
    {
        private static readonly HashSet<string> ScenarioArrivalDefNames =
            new HashSet<string>
            {
                "Mech_Steelvivian",
                "Mech_Vivianspawn",
                "Mech_Marina",
                "Mech_Phantomsail",
                "Mech_Sortie",
                "Mech_Azurtrail",
                "Mech_Magna"
            };

        private static int scenarioGrantDepth;

        public static void TryInstall(Harmony harmony)
        {
            MethodInfo generatePawn = AccessTools.Method(
                typeof(PawnGenerator),
                nameof(PawnGenerator.GeneratePawn),
                new[]
                {
                    typeof(PawnKindDef),
                    typeof(Faction),
                    typeof(PlanetTile?)
                });
            if (generatePawn == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Scenario arrival age hook "
                    + "was not found; newly linked command chassis may "
                    + "keep their source PawnKind age.");
                return;
            }

            harmony.Patch(
                generatePawn,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidScenarioArrivalAgeUtility),
                    nameof(GeneratePawnPostfix)));
        }

        public static object InvokeGrant(
            MethodInfo method,
            object instance,
            object[] arguments)
        {
            if (method == null)
            {
                return null;
            }

            scenarioGrantDepth++;
            try
            {
                return method.Invoke(instance, arguments);
            }
            finally
            {
                scenarioGrantDepth--;
            }
        }

        public static void GeneratePawnPostfix(Pawn __result)
        {
            if (scenarioGrantDepth <= 0
                || MaidnoidCampaignUtility.Progress?.IsScenario != true
                || __result?.ageTracker == null
                || __result.Faction != Faction.OfPlayer
                || !ScenarioArrivalDefNames.Contains(
                    __result.def?.defName ?? string.Empty))
            {
                return;
            }

            __result.ageTracker.AgeBiologicalTicks = 0L;
            __result.ageTracker.AgeChronologicalTicks = 0L;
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

                MaidnoidScenarioArrivalAgeUtility.InvokeGrant(
                    grantMethod,
                    component,
                    null);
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

                MaidnoidScenarioArrivalAgeUtility.InvokeGrant(
                    scenarioGrantMethod,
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

                MaidnoidScenarioArrivalAgeUtility.InvokeGrant(
                    scenarioGrantMethod,
                    component,
                    new object[] { map });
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

                MaidnoidScenarioArrivalAgeUtility.InvokeGrant(
                    scenarioGrantMethod,
                    component,
                    new object[] { map });
                grantedField?.SetValue(component, true);
                return true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Azurtrail could not join after "
                    + "chapter three: "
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
        private const string MorganHediffCompTypeName =
            "proj.morgan.HediffComp_Morgan";
        private const string GrantMethodName = "TryGrantMagna";
        private const string CheckMechanitorsMethodName =
            "CheckMechanitors";
        private const string MorganGizmosMethodName =
            "CompGetGizmos";
        private static FieldInfo magnaGrantedField;
        private static FieldInfo morganScoreField;
        private static Type scoreComponentType;
        private static MethodInfo checkMechanitorsMethod;
        private static Type arrivalComponentType;
        private static MethodInfo grantMethod;

        public static void TryInstall(Harmony harmony)
        {
            TryInstallMorganContentGate(harmony);

            MaidnoidScenarioArrivalAdapters.TryPatchGate(
                harmony,
                ArrivalComponentTypeName,
                GrantMethodName,
                typeof(MagnaFortressArrivalAdapter),
                nameof(GrantPrefix),
                "Magna Fortress");

            Type componentType =
                AccessTools.TypeByName(ArrivalComponentTypeName);
            arrivalComponentType = componentType;
            MethodInfo target = componentType == null
                ? null
                : AccessTools.Method(
                    componentType,
                    GrantMethodName,
                    Type.EmptyTypes);
            grantMethod = target;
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

        private static void TryInstallMorganContentGate(
            Harmony harmony)
        {
            Type gameComponentType =
                AccessTools.TypeByName(ScoreComponentTypeName);
            MethodInfo checkMechanitors =
                gameComponentType == null
                    ? null
                    : AccessTools.Method(
                        gameComponentType,
                        CheckMechanitorsMethodName,
                        Type.EmptyTypes);
            checkMechanitorsMethod = checkMechanitors;

            Type hediffCompType =
                AccessTools.TypeByName(MorganHediffCompTypeName);
            MethodInfo getGizmos =
                hediffCompType == null
                    ? null
                    : AccessTools.Method(
                        hediffCompType,
                        MorganGizmosMethodName,
                        Type.EmptyTypes);

            if (checkMechanitors == null || getGizmos == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Magna Fortress Morgan tune "
                    + "gate entry points were not found; the original "
                    + "tune and PA-00 call gizmo remain unchanged.");
                return;
            }

            harmony.Patch(
                checkMechanitors,
                prefix: new HarmonyMethod(
                    typeof(MagnaFortressArrivalAdapter),
                    nameof(CheckMechanitorsPrefix)));
            harmony.Patch(
                getGizmos,
                prefix: new HarmonyMethod(
                    typeof(MagnaFortressArrivalAdapter),
                    nameof(MorganGizmosPrefix)));
        }

        // 원본은 30,000틱마다 모든 메카링크 보유자에게 모르건 튠을
        // 다시 부여한다. 시나리오 해금 전에는 재부여 자체를 보류한다.
        public static bool CheckMechanitorsPrefix()
        {
            return !ShouldHoldMorganContent();
        }

        // PA-00 호출은 능력이 아니라 모르건 튠 HediffComp가 직접 만드는
        // 기즈모다. 잠금 중에는 빈 열거자를 반환하고 원본 창을 만들지 않는다.
        public static bool MorganGizmosPrefix(
            ref IEnumerable<Gizmo> __result)
        {
            if (!ShouldHoldMorganContent())
            {
                return true;
            }

            __result = Array.Empty<Gizmo>();
            return false;
        }

        private static bool ShouldHoldMorganContent()
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            return campaign?.IsScenario == true
                && !campaign.HasMilestone(
                    MaidnoidMilestone.MagnaArrivalUnlocked);
        }

        public static void NotifyMilestoneCompleted(
            MaidnoidMilestone milestone)
        {
            if (milestone != MaidnoidMilestone.MagnaArrivalUnlocked)
            {
                return;
            }

            if (checkMechanitorsMethod != null)
            {
                try
                {
                    // 마일스톤은 이미 저장된 뒤 호출된다. Harmony 잠금 Prefix가
                    // 즉시 통과해 원본이 모르건 튠과 PA-00 호출을 복원한다.
                    checkMechanitorsMethod.Invoke(null, null);
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        "[MaidnoidAdventures] Morgan tune could not be "
                        + "restored immediately after Magna unlock: "
                        + exception.GetBaseException().Message);
                }
            }

            TryGrantScenarioMagna();
        }

        // 원본 모드는 메크링크를 찾는 즉시 마그나를 지급한다. 일반 모드에서는
        // 그대로 통과시키고, 시나리오에서는 3장 4편의 합류 승인까지 보류한다.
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

        public static int ReadStoredMorganScore()
        {
            return TryReadMorganScore(out int score) ? score : 0;
        }

        public static bool TryGrantScenarioMagna()
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true
                || !campaign.HasMilestone(
                    MaidnoidMilestone.MagnaArrivalUnlocked)
                || grantMethod == null
                || arrivalComponentType == null)
            {
                return false;
            }

            try
            {
                GameComponent component =
                    Current.Game?.GetComponent(arrivalComponentType);
                if (component == null)
                {
                    return false;
                }

                if (MaidnoidMagnaChapterUtility.HasPlayerMagna())
                {
                    magnaGrantedField?.SetValue(component, true);
                    return true;
                }

                bool wasGranted = WasAlreadyGranted(component);
                MaidnoidScenarioArrivalAgeUtility.InvokeGrant(
                    grantMethod,
                    component,
                    null);
                return wasGranted || WasAlreadyGranted(component);
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Magna Fortress scenario "
                    + "arrival retry failed: "
                    + exception.GetBaseException().Message);
                return false;
            }
        }
    }
}
