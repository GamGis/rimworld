using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 시나리오의 특수 파견 순서만 조정하고, 생성·고유 슬롯·합류 후처리는
    /// 솔티라이언 원본 모드가 쓰는 경로를 그대로 이용한다.
    /// </summary>
    internal static class MaidnoidSortieSpecialDispatch
    {
        internal const int CurrentStateVersion = 1;
        private const string CallCompTypeName =
            "Silversol.Sortielion.CompAbilityEffect_Sortiecall";
        private const string GameComponentTypeName =
            "Silversol.Sortielion.SortieGameComponent";
        private const string InjectorTypeName =
            "Silversol.Sortielion.MapComponent_SortiePostSpawnInjector";

        private const string FailnotDefName = "Maid_Failnot";
        private const string ArondightDefName = "Maid_Arondight";
        private const string GalatinDefName = "Maid_Galatin";
        private const string ThirtyfoxDefName = "Mech_ThirtyfoxU";

        private static readonly HashSet<string> UniqueCallAbilityDefNames =
            new HashSet<string>
            {
                "Sortiecallthree",
                "Sortiecallfour",
                "Sortiecallfive"
            };

        private static Type gameComponentType;
        private static Type injectorType;
        private static MethodInfo getGameComponent;
        private static MethodInfo isUniqueAvailable;
        private static MethodInfo markUniqueUnavailable;
        private static MethodInfo releaseUniqueSlot;
        private static MethodInfo registerUniquePostSpawn;

        public static void TryInstall(Harmony harmony)
        {
            Type callCompType = AccessTools.TypeByName(CallCompTypeName);
            gameComponentType = AccessTools.TypeByName(GameComponentTypeName);
            injectorType = AccessTools.TypeByName(InjectorTypeName);
            if (callCompType == null
                || gameComponentType == null
                || injectorType == null)
            {
                return;
            }

            MethodInfo apply = AccessTools.Method(
                callCompType,
                nameof(CompAbilityEffect.Apply),
                new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo) });
            MethodInfo tryPick = AccessTools.Method(
                gameComponentType,
                "TryPickRandomAvailableUnique",
                new[] { typeof(PawnKindDef).MakeByRefType() });
            MethodInfo applyPostfix = AccessTools.Method(
                typeof(MaidnoidSortieSpecialDispatch),
                nameof(ApplyPostfix));
            MethodInfo tryPickPrefix = AccessTools.Method(
                typeof(MaidnoidSortieSpecialDispatch),
                nameof(TryPickRandomAvailableUniquePrefix));

            getGameComponent = AccessTools.Method(gameComponentType, "Get");
            isUniqueAvailable = AccessTools.Method(
                gameComponentType,
                "IsUniqueAvailable",
                new[] { typeof(string) });
            markUniqueUnavailable = AccessTools.Method(
                gameComponentType,
                "MarkUniqueUnavailable",
                new[] { typeof(PawnKindDef) });
            releaseUniqueSlot = AccessTools.Method(
                gameComponentType,
                "ReleaseUniqueSlot",
                new[] { typeof(string) });
            registerUniquePostSpawn = AccessTools.Method(
                injectorType,
                "RegisterUniquePawnPostSpawn",
                new[] { typeof(Pawn) });

            if (apply == null
                || tryPick == null
                || applyPostfix == null
                || tryPickPrefix == null
                || getGameComponent == null
                || isUniqueAvailable == null
                || markUniqueUnavailable == null
                || releaseUniqueSlot == null
                || registerUniquePostSpawn == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Sortie special-dispatch API was "
                    + "not found; guaranteed scenario dispatch was skipped.");
                return;
            }

            harmony.Patch(
                tryPick,
                prefix: new HarmonyMethod(tryPickPrefix));
            harmony.Patch(
                apply,
                postfix: new HarmonyMethod(applyPostfix));
        }

        public static bool TryPickRandomAvailableUniquePrefix(
            ref PawnKindDef pickedKind,
            ref bool __result)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return true;
            }

            // 시나리오의 영구 3기는 아래의 확정 순서가 소유한다.
            // 원작의 임시 써티폭스 추첨만 그대로 남긴다.
            pickedKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(
                ThirtyfoxDefName);
            __result = pickedKind != null;
            return false;
        }

        public static void ApplyPostfix(
            CompAbilityEffect __instance,
            LocalTargetInfo target)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            Pawn caller = __instance?.parent?.pawn;
            Map map = caller?.Map;
            if (progress?.IsScenario != true
                || caller?.Faction != Faction.OfPlayer
                || map == null
                || !target.IsValid
                || !target.Cell.InBounds(map)
                || !UniqueCallAbilityDefNames.Contains(
                    __instance.parent.def?.defName))
            {
                return;
            }

            object originalState = getGameComponent.Invoke(null, null);
            if (originalState == null)
            {
                return;
            }

            PawnKindDef guaranteedKind = NextGuaranteedKind(
                progress,
                originalState);
            if (guaranteedKind == null)
            {
                return;
            }

            Pawn pawn = null;
            try
            {
                PawnGenerationRequest request = new PawnGenerationRequest(
                    guaranteedKind,
                    Faction.OfPlayer,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    canGeneratePawnRelations: false,
                    mustBeCapableOfViolence: true);
                pawn = PawnGenerator.GeneratePawn(request);
                if (pawn == null)
                {
                    return;
                }

                if (pawn.mindState != null)
                {
                    pawn.mindState.canFleeIndividual = false;
                }

                MapComponent injector = GetOrCreateInjector(map);
                if (injector == null)
                {
                    pawn.Destroy();
                    return;
                }

                DropPodUtility.DropThingsNear(
                    target.Cell,
                    map,
                    new List<Thing> { pawn },
                    110,
                    false,
                    false,
                    true,
                    false,
                    true);

                // DropThingsNear 는 내부 ThingOwner.TryAdd 실패를 반환하지 않는다.
                // 포드나 폰을 대상으로 하는 다른 패치가 끼어도 빈 포드만 내려가지
                // 않도록, 실제로 같은 맵의 포드 안에 들어갔는지 확인한다.
                if (!pawn.SpawnedOrAnyParentSpawned
                    || pawn.MapHeld != map)
                {
                    if (!GenPlace.TryPlaceThing(
                        pawn,
                        target.Cell,
                        map,
                        ThingPlaceMode.Near))
                    {
                        throw new InvalidOperationException(
                            "Guaranteed Sortie pawn was not placed in its drop pod.");
                    }
                }

                // 원본 후처리는 실제 도착 경로가 확보된 뒤 등록한다. 지급 완료와
                // 도착 편지도 같은 시점 뒤에 기록하여 미착륙 고아가 슬롯을 막지 않는다.
                registerUniquePostSpawn.Invoke(
                    injector,
                    new object[] { pawn });
                progress.MarkSortieSpecialDispatchIssued(
                    guaranteedKind.defName);
                markUniqueUnavailable.Invoke(
                    originalState,
                    new object[] { guaranteedKind });
                SendOriginalArrivalLetter(pawn, guaranteedKind.defName);
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[MaidnoidAdventures] Guaranteed Sortie dispatch failed: "
                    + exception);
                bool arrivalSecured = pawn != null
                    && pawn.SpawnedOrAnyParentSpawned
                    && pawn.MapHeld == map;
                if (arrivalSecured)
                {
                    // 편지나 원본 후처리에서 예외가 나더라도 이미 포드에 실린 폰을
                    // 파괴하지 않는다. 슬롯만 닫아 중복 파견을 막는다.
                    TryMarkUnavailable(originalState, guaranteedKind);
                }
                else
                {
                    TryReleaseSlot(originalState, guaranteedKind.defName);
                    if (pawn != null
                        && pawn.ParentHolder == null
                        && !pawn.Spawned
                        && !pawn.Destroyed
                        && !pawn.Discarded)
                    {
                        pawn.Destroy();
                    }
                }
            }
        }

        private static PawnKindDef NextGuaranteedKind(
            MaidnoidCampaignWorldComponent progress,
            object originalState)
        {
            bool arondightIssued = WasIssued(
                progress,
                originalState,
                ArondightDefName);
            if (!arondightIssued)
            {
                return progress.HasMilestone(
                        MaidnoidMilestone.SortieFieldDeploymentCompleted)
                    ? DefDatabase<PawnKindDef>.GetNamedSilentFail(
                        ArondightDefName)
                    : null;
            }

            bool galatinIssued = WasIssued(
                progress,
                originalState,
                GalatinDefName);
            if (!galatinIssued)
            {
                return progress.HasMilestone(
                        MaidnoidMilestone.SortieBusterUnlocked)
                    ? DefDatabase<PawnKindDef>.GetNamedSilentFail(
                        GalatinDefName)
                    : null;
            }

            bool failnotIssued = WasIssued(
                progress,
                originalState,
                FailnotDefName);
            if (!failnotIssued
                && progress.HasMilestone(MaidnoidMilestone.CampaignCompleted))
            {
                return DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    FailnotDefName);
            }

            return null;
        }

        internal static bool TryGetEligiblePendingKind(
            out PawnKindDef pendingKind)
        {
            pendingKind = null;
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || getGameComponent == null)
            {
                return false;
            }

            object originalState;
            try
            {
                originalState = getGameComponent.Invoke(null, null);
            }
            catch
            {
                return false;
            }

            if (originalState == null)
            {
                return false;
            }

            pendingKind = NextGuaranteedKind(progress, originalState);
            return pendingKind != null;
        }

        private static bool WasIssued(
            MaidnoidCampaignWorldComponent progress,
            object originalState,
            string defName)
        {
            if (progress?.HasSortieSpecialDispatchIssued(defName) == true)
            {
                return true;
            }

            List<Pawn> allPawns = PawnsFinder.All_AliveOrDead;
            Pawn existing = allPawns?.FirstOrDefault(
                pawn => MatchesKind(pawn, defName)
                    && (!pawn.Destroyed || pawn.Dead)
                    && !pawn.Discarded);
            if (existing != null)
            {
                progress?.MarkSortieSpecialDispatchIssued(defName);
                PawnKindDef kind = DefDatabase<PawnKindDef>
                    .GetNamedSilentFail(defName);
                if (kind != null)
                {
                    markUniqueUnavailable.Invoke(
                        originalState,
                        new object[] { kind });
                }
                return true;
            }

            // 이전 구현은 포드 안에서 후속 예외가 나면 아직 한 번도 생성되지 않은
            // 폰을 Destroy()하면서 원본 슬롯만 닫을 수 있었다. 그런 고아 개체는
            // Dead=false, Destroyed=true 상태로 WorldPawns의 사망 목록에 남는다.
            // 실제 사망 기체(Dead=true)는 그대로 지급 완료로 존중하고, 이 상태만
            // 슬롯을 되열어 기존 세이브에서도 다시 파견받을 수 있게 한다.
            bool hasNeverArrivedTombstone = allPawns?.Any(
                pawn => MatchesKind(pawn, defName)
                    && pawn.Destroyed
                    && !pawn.Dead) == true;
            if (hasNeverArrivedTombstone)
            {
                TryReleaseSlot(originalState, defName);
            }
            else
            {
                // 원본 슬롯은 예전 착륙 실패 뒤 폰 없이 닫혀 있을 수 있다.
                // 실제 폰이나 MA의 지급 기록이 없으면 닫힌 불리언 하나만으로
                // 지급 완료라 판정하지 않고 다음 확정 파견을 위해 되연다.
                bool available = (bool)isUniqueAvailable.Invoke(
                    originalState,
                    new object[] { defName });
                if (!available)
                {
                    TryReleaseSlot(originalState, defName);
                }
            }

            return false;
        }

        private static bool MatchesKind(Pawn pawn, string defName)
        {
            return pawn != null
                && (pawn.kindDef?.defName == defName
                    || pawn.def?.defName == defName);
        }

        private static void TryMarkUnavailable(
            object originalState,
            PawnKindDef kind)
        {
            if (originalState == null || kind == null) return;
            try
            {
                markUniqueUnavailable.Invoke(
                    originalState,
                    new object[] { kind });
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Could not close Sortie unique slot: "
                    + exception.Message);
            }
        }

        private static void TryReleaseSlot(
            object originalState,
            string defName)
        {
            if (originalState == null || defName.NullOrEmpty()) return;
            try
            {
                releaseUniqueSlot.Invoke(
                    originalState,
                    new object[] { defName });
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Could not reopen Sortie unique slot: "
                    + exception.Message);
            }
        }

        private static MapComponent GetOrCreateInjector(Map map)
        {
            MapComponent injector = map.components.FirstOrDefault(
                component => injectorType.IsInstanceOfType(component));
            if (injector != null)
            {
                return injector;
            }

            injector = Activator.CreateInstance(
                injectorType,
                new object[] { map }) as MapComponent;
            if (injector != null)
            {
                map.components.Add(injector);
            }
            return injector;
        }

        private static void SendOriginalArrivalLetter(Pawn pawn, string defName)
        {
            string labelKey;
            string textKey;
            switch (defName)
            {
                case FailnotDefName:
                    labelKey = "SortieUniqueLetterLabel_Failnot";
                    textKey = "SortieUniqueLetterDesc_Failnot";
                    break;
                case ArondightDefName:
                    labelKey = "SortieUniqueLetterLabel_Arondight";
                    textKey = "SortieUniqueLetterDesc_Arondight";
                    break;
                case GalatinDefName:
                    labelKey = "SortieUniqueLetterLabel_Galatin";
                    textKey = "SortieUniqueLetterDesc_Galatin";
                    break;
                default:
                    return;
            }

            Find.LetterStack?.ReceiveLetter(
                labelKey.Translate(),
                textKey.Translate(),
                LetterDefOf.PositiveEvent,
                pawn);
        }

        internal static void MigrateLegacyIssuedState(
            MaidnoidCampaignWorldComponent progress)
        {
            if (progress?.IsScenario != true)
            {
                return;
            }

            // 과거 저장에는 MA 자체 지급 명단이 없었다. 당시 착륙 실패가
            // 순서 중간의 한 기체만 지울 수도 있었으므로 뒤 기체가 있다고
            // 앞 기체까지 받았다고 추론하지 않는다. 실제 Pawn이 남아 있는
            // 기체만 완료로 옮기고, 나머지는 확정 순서에서 다시 기다린다.
            string[] orderedKinds =
            {
                ArondightDefName,
                GalatinDefName,
                FailnotDefName
            };
            for (int index = 0; index < orderedKinds.Length; index++)
            {
                string defName = orderedKinds[index];
                if (HasIssuedPawn(defName))
                {
                    progress.MarkSortieSpecialDispatchIssued(defName);
                }
            }
        }

        private static bool HasIssuedPawn(string defName)
        {
            return PawnsFinder.All_AliveOrDead?.Any(
                pawn => MatchesKind(pawn, defName)
                    && (!pawn.Destroyed || pawn.Dead)
                    && !pawn.Discarded) == true;
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private List<string> sortieSpecialDispatchIssued =
            new List<string>();
        private int sortieSpecialDispatchStateVersion;

        internal bool HasSortieSpecialDispatchIssued(string defName)
        {
            return !defName.NullOrEmpty()
                && sortieSpecialDispatchIssued?.Contains(defName) == true;
        }

        internal void MarkSortieSpecialDispatchIssued(string defName)
        {
            if (defName.NullOrEmpty())
            {
                return;
            }

            sortieSpecialDispatchIssued ??= new List<string>();
            if (!sortieSpecialDispatchIssued.Contains(defName))
            {
                sortieSpecialDispatchIssued.Add(defName);
            }
        }

        private void ExposeSortieSpecialDispatch()
        {
            Scribe_Collections.Look(
                ref sortieSpecialDispatchIssued,
                "maidnoidSortieSpecialDispatchIssued",
                LookMode.Value);
            Scribe_Values.Look(
                ref sortieSpecialDispatchStateVersion,
                "maidnoidSortieSpecialDispatchStateVersion",
                0);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                sortieSpecialDispatchIssued ??= new List<string>();
                var unique = new HashSet<string>(StringComparer.Ordinal);
                sortieSpecialDispatchIssued.RemoveAll(
                    defName => defName.NullOrEmpty()
                        || !unique.Add(defName));
            }
        }

        private void FinalizeSortieSpecialDispatch(bool fromLoad)
        {
            if (!IsScenario
                || sortieSpecialDispatchStateVersion
                    >= MaidnoidSortieSpecialDispatch.CurrentStateVersion)
            {
                return;
            }

            if (fromLoad)
            {
                MaidnoidSortieSpecialDispatch.MigrateLegacyIssuedState(this);
            }
            sortieSpecialDispatchStateVersion =
                MaidnoidSortieSpecialDispatch.CurrentStateVersion;
        }
    }
}
