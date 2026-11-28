using System.Collections.Generic;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using VEF.Storyteller;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal enum MaidnoidSortieFieldDeploymentStage
    {
        RaidPending,
        RaidActive,
        AwaitingCapture,
        Completed
    }

    public sealed class Hediff_SortieHoundProtection : Hediff
    {
        // Existing saves may have serialized the old visible state. A hidden
        // stage alone would not hide those instances after loading.
        public override bool Visible => false;
    }

    internal static class MaidnoidSortieForemanIdentity
    {
        private const string ForemanKindDefName =
            "MaidnoidAdventures_UnicaRecoveryForeman";
        internal const string HoundKindDefName =
            "MaidnoidAdventures_SortieHound";

        public static void Assign(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            pawn.Name = new NameTriple(
                "MaidnoidAdventures_SortieField_ForemanFirst"
                    .Translate()
                    .ToString(),
                "MaidnoidAdventures_SortieField_ForemanNick"
                    .Translate()
                    .ToString(),
                "MaidnoidAdventures_SortieField_ForemanLast"
                    .Translate()
                    .ToString());
        }

        public static void RepairLegacyName(Pawn pawn)
        {
            if ((pawn?.kindDef?.defName != ForemanKindDefName
                    && pawn?.kindDef?.defName != HoundKindDefName)
                || !(pawn.Name is NameSingle legacyName))
            {
                return;
            }

            string fullName = legacyName.Name;
            if (fullName == "세르게이 ‘하운드’ 수리코프"
                || fullName == "Sergei “Hound” Surikov"
                || fullName == "유니카 회수대 반장"
                || fullName == "Unica recovery foreman")
            {
                Assign(pawn);
            }
        }

        public static bool IsNamedHound(Pawn pawn)
        {
            string kind = pawn?.kindDef?.defName;
            if (kind == HoundKindDefName)
            {
                return true;
            }

            if (kind != ForemanKindDefName)
            {
                return false;
            }

            if (pawn.Name is NameTriple triple)
            {
                return (triple.First == "세르게이"
                        && triple.Nick == "하운드"
                        && triple.Last == "수리코프")
                    || (triple.First == "Sergei"
                        && triple.Nick == "Hound"
                        && triple.Last == "Surikov");
            }

            string name = (pawn.Name as NameSingle)?.Name;
            return name == "세르게이 ‘하운드’ 수리코프"
                || name == "세르게이 '하운드' 수리코프"
                || name == "Sergei “Hound” Surikov"
                || name == "Sergei 'Hound' Surikov";
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private const int HoundCorpseWaitTicks = 60000;
        private const int HoundExtractedWaitTicks = 2500;
        private Pawn sortieHound;
        private int sortieHoundEscapeTick = -1;
        private bool sortieHoundImplantExtracted;

        internal Pawn SortieHound => sortieHound;

        internal void RememberSortieHound(Pawn pawn)
        {
            if (pawn != null && !pawn.Destroyed && !pawn.Dead)
            {
                sortieHound = pawn;
            }
        }

        private void ExposeSortieHound()
        {
            Scribe_References.Look(ref sortieHound, "sortieHound");
            Scribe_Values.Look(ref sortieHoundEscapeTick,
                "sortieHoundEscapeTick", -1);
            Scribe_Values.Look(ref sortieHoundImplantExtracted,
                "sortieHoundImplantExtracted", false);
        }

        internal void ScheduleSortieHoundEscape(Pawn pawn)
        {
            if (pawn == null || !pawn.Dead || pawn.IsPrisonerOfColony)
            {
                return;
            }

            sortieHound = pawn;
            sortieHoundEscapeTick =
                (Find.TickManager?.TicksGame ?? 0) + HoundCorpseWaitTicks;
            sortieHoundImplantExtracted = false;
        }

        internal bool IsPendingSortieHoundEscape(Pawn pawn)
        {
            return sortieHoundEscapeTick >= 0 && sortieHound == pawn;
        }

        private void TickSortieHoundEscape()
        {
            if (sortieHoundEscapeTick < 0
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != 0)
            {
                return;
            }

            Pawn pawn = sortieHound;
            if (pawn == null || !pawn.Dead || pawn.Discarded)
            {
                sortieHoundEscapeTick = -1;
                return;
            }

            int now = Find.TickManager.TicksGame;
            Corpse corpse = pawn.Corpse;
            if (!sortieHoundImplantExtracted && corpse != null
                && MaidnoidEnemyCommandUtility.CommandImplantDef != null
                && !pawn.health.hediffSet.HasHediff(
                    MaidnoidEnemyCommandUtility.CommandImplantDef))
            {
                sortieHoundImplantExtracted = true;
                sortieHoundEscapeTick = System.Math.Min(
                    sortieHoundEscapeTick,
                    now + HoundExtractedWaitTicks);
            }

            if (now < sortieHoundEscapeTick && corpse != null)
            {
                return;
            }

            Map map = corpse?.MapHeld;
            IntVec3 cell = corpse?.PositionHeld ?? IntVec3.Invalid;
            // Old saves or a companion corpse-removal hook can leave the pawn
            // held by an already destroyed corpse. Native resurrection destroys
            // any non-null Corpse again; detach that obsolete holder first.
            if (corpse?.Destroyed == true)
            {
                corpse.InnerPawn = null;
            }
            if (!ResurrectionUtility.TryResurrect(pawn,
                new ResurrectionParams { dontSpawn = true, noLord = true }))
            {
                // Keep the corpse and retry instead of silently losing the
                // recurring character when another mod blocks resurrection.
                sortieHoundEscapeTick = now + 2500;
                return;
            }

            sortieHoundEscapeTick = -1;
            sortieHoundImplantExtracted = false;
            MaidnoidSortieHoundEscape.PreserveIfGone(pawn);
            if (map != null && cell.IsValid)
            {
                Messages.Message(
                    "MaidnoidAdventures_SortieField_HoundEscaped"
                        .Translate(),
                    new TargetInfo(cell, map),
                    MessageTypeDefOf.CautionInput,
                    false);
            }
        }
    }

    internal static class MaidnoidSortieHoundEscape
    {
        private const string ProtectionDefName =
            "MaidnoidAdventures_SortieHoundProtection";

        public static void TryInstall(Harmony harmony)
        {
            var makeDowned = AccessTools.Method(
                typeof(Pawn_HealthTracker),
                "MakeDowned");
            var kill = AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill));
            var destroyCorpse = AccessTools.Method(
                typeof(Corpse), nameof(Corpse.Destroy));
            var visible = AccessTools.PropertyGetter(
                typeof(Hediff), nameof(Hediff.Visible));
            if (makeDowned == null || kill == null
                || destroyCorpse == null || visible == null)
            {
                Log.Warning("[MaidnoidAdventures] Hound death hooks were not found.");
                return;
            }

            harmony.Patch(
                makeDowned,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidSortieHoundEscape),
                    nameof(MakeDownedPostfix)));
            harmony.Patch(
                kill,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidSortieHoundEscape),
                    nameof(KillPostfix)));
            harmony.Patch(
                destroyCorpse,
                prefix: new HarmonyMethod(
                    typeof(MaidnoidSortieHoundEscape),
                    nameof(CorpseDestroyPrefix)),
                postfix: new HarmonyMethod(
                    typeof(MaidnoidSortieHoundEscape),
                    nameof(CorpseDestroyPostfix)));
            harmony.Patch(
                visible,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidSortieHoundEscape),
                    nameof(VisiblePostfix)));
        }

        public static void ProtectAndRemember(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead
                || pawn.IsPrisonerOfColony || pawn.Faction == Faction.OfPlayer)
            {
                return;
            }

            HediffDef protection = DefDatabase<HediffDef>.GetNamedSilentFail(
                ProtectionDefName);
            if (protection != null
                && pawn.health?.hediffSet?.HasHediff(protection) == false)
            {
                pawn.health.AddHediff(protection);
            }

            MaidnoidCampaignUtility.Progress?.RememberSortieHound(pawn);
        }

        public static void PreserveIfGone(Pawn pawn)
        {
            if (pawn != null && !pawn.Destroyed && !pawn.Dead
                && !pawn.Spawned && !pawn.IsPrisonerOfColony
                && Find.WorldPawns != null
                && !Find.WorldPawns.Contains(pawn))
            {
                Find.WorldPawns.PassToWorld(
                    pawn, PawnDiscardDecideMode.KeepForever);
            }
        }

        public static void WithdrawAfterWorkshopHack(Map map)
        {
            Pawn pawn = MaidnoidCampaignUtility.Progress?.SortieHound;
            if (map == null || pawn?.Map != map || !pawn.Spawned
                || pawn.Dead || pawn.IsPrisonerOfColony
                || pawn.Faction == Faction.OfPlayer
                || Find.WorldPawns == null)
            {
                return;
            }

            if (pawn.Downed)
            {
                EnsureFeignDeath(pawn);
                return;
            }

            IntVec3 cell = pawn.Position;
            // Despawning alone does not remove the defender from its Lord.
            // Release that ownership before putting the recurring pawn in world storage.
            pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.LeftVoluntarily);
            pawn.DeSpawn(DestroyMode.Vanish);
            PreserveIfGone(pawn);
            Messages.Message(
                "MaidnoidAdventures_SortieField_HoundWithdrew".Translate(),
                new TargetInfo(cell, map),
                MessageTypeDefOf.CautionInput,
                false);
        }

        private static void MakeDownedPostfix(
            Pawn ___pawn,
            DamageInfo? dinfo)
        {
            EnsureFeignDeath(___pawn, dinfo);
        }

        private static void KillPostfix(Pawn __instance)
        {
            if (__instance?.Dead == true
                && __instance.Faction != Faction.OfPlayer
                && !__instance.IsPrisonerOfColony
                && (__instance.kindDef?.defName
                        == MaidnoidSortieForemanIdentity.HoundKindDefName
                    || MaidnoidCampaignUtility.Progress?.SortieHound
                        == __instance))
            {
                MaidnoidCampaignUtility.Progress
                    ?.ScheduleSortieHoundEscape(__instance);
            }
        }

        private static void VisiblePostfix(
            Hediff __instance,
            ref bool __result)
        {
            if (__instance?.def?.defName == ProtectionDefName)
            {
                __result = false;
            }
        }

        private static void CorpseDestroyPrefix(
            Corpse __instance,
            out Pawn __state)
        {
            __state = __instance?.InnerPawn;
        }

        private static void CorpseDestroyPostfix(
            Corpse __instance,
            Pawn __state)
        {
            // Cremation or damage can remove the body before the escape
            // timer. Keep the same pawn alive in world storage for the
            // delayed return; normal corpses are never affected.
            if (__instance?.Destroyed == true
                && __state != null
                && MaidnoidCampaignUtility.Progress
                    ?.IsPendingSortieHoundEscape(__state) == true
                && Find.WorldPawns != null
                && !Find.WorldPawns.Contains(__state))
            {
                Find.WorldPawns.PassToWorld(
                    __state, PawnDiscardDecideMode.KeepForever);
            }
        }

        public static void EnsureFeignDeath(
            Pawn pawn,
            DamageInfo? dinfo = null)
        {
            if (pawn == null || !pawn.Downed || pawn.Dead
                || !pawn.Spawned || pawn.IsPrisonerOfColony
                || pawn.Faction == Faction.OfPlayer
                || (pawn.kindDef?.defName
                        != MaidnoidSortieForemanIdentity.HoundKindDefName
                    && MaidnoidCampaignUtility.Progress?.SortieHound != pawn)
                || Find.WorldPawns == null)
            {
                return;
            }

            MaidnoidCampaignUtility.Progress?.RememberSortieHound(pawn);
            // A real corpse is needed for the normal implant extraction job.
            // The saved world component quietly removes it later.
            pawn.Kill(dinfo);
        }
    }

    internal static class MaidnoidSortieFieldDeploymentUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_SortieFieldDeployment";

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.SortieLocalFrontDeclared)
                || progress.HasMilestone(
                    MaidnoidMilestone.SortieRecoveryTeamDefeated))
            {
                return false;
            }

            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    QuestDefName);
            GameComponent_QuestChains chains =
                Current.Game?.GetComponent<GameComponent_QuestChains>();
            return questDef != null
                && chains != null
                && chains.TryScheduleQuest(questDef);
        }

        public static Map FindReadyMap()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return null;
            }

            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.IsPlayerHome != true)
                {
                    continue;
                }

                bool hasSortie = false;
                int dandylionCount = 0;
                IReadOnlyList<Pawn> pawns =
                    map.mapPawns.AllPawnsSpawned;
                for (int pawnIndex = 0;
                    pawnIndex < pawns.Count;
                    pawnIndex++)
                {
                    Pawn pawn = pawns[pawnIndex];
                    if (pawn?.Faction != Faction.OfPlayer
                        || pawn.Dead
                        || pawn.Downed)
                    {
                        continue;
                    }

                    if (SortieCoreUtility.IsSupportedSortie(pawn))
                    {
                        hasSortie = true;
                    }
                    else if (pawn.def?.defName == "Mech_LionSpawn")
                    {
                        dandylionCount++;
                    }
                }

                if (hasSortie && dandylionCount >= 2)
                {
                    return map;
                }
            }

            return null;
        }
    }

    public sealed class QuestPart_MaidnoidSortieFieldDeployment
        : QuestPartActivable
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string LionheartCoreDefName = "Subcorelion";

        // 1장 회수대는 일반 로스터 추첨에 맡기지 않고 총 습격 포인트 안에서
        // 이 종류 한 명을 먼저 예약한다. Def가 사라진 비정상 환경에서는
        // 일반 인간형을 지휘관으로 고르는 구세이브용 예비 경로만 사용한다.
        private const string ForemanKindDefName =
            MaidnoidSortieForemanIdentity.HoundKindDefName;
        private const int BriefingToRaidDelayTicks = 120000;
        private const int RaidRetryTicks = 2500;

        public float raidPointsFactor = 0.9f;
        public float raidMinPoints = 360f;

        private MaidnoidSortieFieldDeploymentStage stage;
        private Map targetMap;
        private int nextActionTick = -1;
        private List<Pawn> trackedRaiders = new List<Pawn>();
        private Pawn recoveryForeman;
        private Thing recoveredCore;
        private bool briefingSent;
        private bool rewardDelivered;
        private bool corePlacementValidated;
        private int captureDeadlineTick = -1;

        public override string DescriptionPart
        {
            get
            {
                switch (stage)
                {
                    case MaidnoidSortieFieldDeploymentStage.RaidPending:
                        return "MaidnoidAdventures_SortieField_RaidPending"
                            .Translate();
                    case MaidnoidSortieFieldDeploymentStage.RaidActive:
                        return "MaidnoidAdventures_SortieField_RaidActive"
                            .Translate();
                    case MaidnoidSortieFieldDeploymentStage.AwaitingCapture:
                        return "MaidnoidAdventures_SortieField_AwaitingCapture"
                            .Translate();
                    case MaidnoidSortieFieldDeploymentStage.Completed:
                        return "MaidnoidAdventures_SortieField_Complete"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_SortieField_RaidPending"
                            .Translate();
                }
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            MaintainThreatReservation();
            MaidnoidSortieForemanIdentity.RepairLegacyName(
                recoveryForeman);
            if (stage == MaidnoidSortieFieldDeploymentStage.RaidActive)
            {
                MaidnoidSortieHoundEscape.ProtectAndRemember(recoveryForeman);
                MaidnoidSortieHoundEscape.EnsureFeignDeath(recoveryForeman);
                MaidnoidSortieHoundEscape.PreserveIfGone(recoveryForeman);
            }
            switch (stage)
            {
                case MaidnoidSortieFieldDeploymentStage.RaidPending:
                    PrepareAndStartRaid();
                    break;
                case MaidnoidSortieFieldDeploymentStage.RaidActive:
                    if (WaveDefeated())
                    {
                        BeginAftermath();
                    }
                    break;
                case MaidnoidSortieFieldDeploymentStage.AwaitingCapture:
                    CheckCaptureOutcome();
                    break;
            }
        }

        private void PrepareAndStartRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (!MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                targetMap = Find.AnyPlayerHomeMap;
            }

            if (targetMap != null)
            {
                MaidnoidCampaignThreatUtility.Reserve(targetMap, quest.id);
            }
            else
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            if (!briefingSent)
            {
                briefingSent = true;
                nextActionTick = now + BriefingToRaidDelayTicks;
                Find.LetterStack?.ReceiveLetter(
                    "MaidnoidAdventures_SortieField_BriefingLabel"
                        .Translate(),
                    "MaidnoidAdventures_SortieField_BriefingText"
                        .Translate(),
                    LetterDefOf.ThreatSmall,
                    new TargetInfo(targetMap.Center, targetMap));
            }

            if (nextActionTick >= 0 && now < nextActionTick)
            {
                return;
            }

            TryStartRaid();
        }

        private void TryStartRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (nextActionTick >= 0 && now < nextActionTick)
            {
                return;
            }

            if (!MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                MaidnoidCampaignThreatUtility.Release(
                    targetMap,
                    quest.id);
                targetMap = Find.AnyPlayerHomeMap;
                nextActionTick = -1;
                return;
            }

            if (!MaidnoidCampaignThreatUtility.CanLaunch(
                targetMap,
                quest.id))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    UnicaFactionDefName);
            if (faction == null)
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    targetMap);
            float totalPoints = Mathf.Max(
                raidMinPoints,
                parms.points * raidPointsFactor);
            PawnKindDef foremanKind =
                DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    ForemanKindDefName);
            if (!MaidnoidFixedRaidUtility.TrySpawnBudgetedEdgeAssault(
                    targetMap,
                    faction,
                    foremanKind,
                    totalPoints,
                    "MaidnoidAdventures_SortieField_RaidLabel"
                        .Translate(),
                    "MaidnoidAdventures_SortieField_RaidText"
                        .Translate(faction.Name),
                    out List<Pawn> spawnedRaiders,
                    out Pawn spawnedForeman))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            trackedRaiders.Clear();
            trackedRaiders.AddRange(spawnedRaiders);
            recoveryForeman = spawnedForeman;
            if (recoveryForeman == null)
            {
                for (int index = 0;
                     index < trackedRaiders.Count;
                     index++)
                {
                    Pawn pawn = trackedRaiders[index];
                    if (pawn?.RaceProps?.Humanlike == true)
                    {
                        recoveryForeman = pawn;
                        break;
                    }
                }
            }

            if (recoveryForeman != null)
            {
                MaidnoidSortieForemanIdentity.Assign(recoveryForeman);
                MaidnoidSortieHoundEscape.ProtectAndRemember(recoveryForeman);
                Messages.Message(
                    "MaidnoidAdventures_SortieField_ForemanIdentified"
                        .Translate(recoveryForeman.Name.ToStringFull),
                    recoveryForeman,
                    MessageTypeDefOf.CautionInput,
                    false);
            }

            TryGiveCoreToForeman();
            stage = MaidnoidSortieFieldDeploymentStage.RaidActive;
            nextActionTick = -1;
        }

        private void TryGiveCoreToForeman()
        {
            if (recoveryForeman?.inventory?.innerContainer == null)
            {
                return;
            }

            ThingDef coreDef =
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    LionheartCoreDefName);
            if (coreDef == null)
            {
                return;
            }

            Thing core = ThingMaker.MakeThing(coreDef);
            if (recoveryForeman.inventory.innerContainer.TryAdd(core))
            {
                recoveredCore = core;
            }
            else
            {
                core.Destroy(DestroyMode.Vanish);
            }
        }

        private bool WaveDefeated()
        {
            if (trackedRaiders == null || trackedRaiders.Count == 0)
            {
                return true;
            }

            for (int index = trackedRaiders.Count - 1; index >= 0; index--)
            {
                Pawn pawn = trackedRaiders[index];
                if (pawn == null
                    || pawn.Destroyed
                    || pawn.Dead
                    || pawn.Downed
                    || pawn.IsPrisonerOfColony
                    || !pawn.Spawned
                    || pawn.Map != targetMap
                    || pawn.Faction == Faction.OfPlayer)
                {
                    trackedRaiders.RemoveAt(index);
                }
            }

            return trackedRaiders.Count == 0;
        }

        private void BeginAftermath()
        {
            if (!rewardDelivered)
            {
                rewardDelivered = TryDeliverRecoveredCore();
                if (!rewardDelivered)
                {
                    return;
                }
            }

            trackedRaiders.Clear();
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            stage = MaidnoidSortieFieldDeploymentStage.Completed;
            Find.LetterStack?.ReceiveLetter(
                "MaidnoidAdventures_SortieField_AftermathLabel"
                    .Translate(),
                "MaidnoidAdventures_SortieField_AftermathText"
                    .Translate(),
                LetterDefOf.NeutralEvent,
                targetMap == null
                    ? null
                    : new TargetInfo(targetMap.Center, targetMap));
            Complete();
        }

        private void CheckCaptureOutcome()
        {
            // Old saves can still contain this stage. Preserve any existing
            // prisoner, but do not hold the quest for the removed capture route.
            stage = MaidnoidSortieFieldDeploymentStage.Completed;
            Complete();
        }

        private void MaintainThreatReservation()
        {
            if ((stage
                    == MaidnoidSortieFieldDeploymentStage.RaidPending
                 || stage
                    == MaidnoidSortieFieldDeploymentStage.RaidActive)
                && targetMap != null)
            {
                MaidnoidCampaignThreatUtility.Reserve(
                    targetMap,
                    quest.id);
            }
        }

        public override void Cleanup()
        {
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            base.Cleanup();
        }

        private bool TryDeliverRecoveredCore()
        {
            ThingDef coreDef =
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    LionheartCoreDefName);
            if (coreDef == null
                || !MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                Log.Warning(
                    "[MaidnoidAdventures] The recovered Lionheart "
                    + "subcore could not be delivered; retrying.");
                return false;
            }

            Thing core = recoveredCore;
            if (core != null && !core.Destroyed)
            {
                if (core.Spawned && core.Map == targetMap)
                {
                    corePlacementValidated =
                        IsReachableByPlayerPawn(core.Position);
                    if (corePlacementValidated)
                    {
                        return true;
                    }

                    return TryRelocateSpawnedCore(core);
                }

                core.holdingOwner?.Remove(core);
            }
            else
            {
                core = ThingMaker.MakeThing(coreDef);
                recoveredCore = core;
            }

            if (!TryPlaceRecoveredCore(core))
            {
                core.Destroy(DestroyMode.Vanish);
                return false;
            }

            corePlacementValidated = true;
            return true;
        }

        private bool TryPlaceRecoveredCore(Thing core)
        {
            return core != null
                && GenPlace.TryPlaceThing(
                    core,
                    RecoveredCoreDropAnchor(),
                    targetMap,
                    ThingPlaceMode.Near);
        }

        private bool TryRelocateSpawnedCore(Thing core)
        {
            if (core?.Spawned != true || core.Map != targetMap)
            {
                return false;
            }

            IntVec3 previousPosition = core.Position;
            Map previousMap = core.Map;
            core.DeSpawn();
            if (TryPlaceRecoveredCore(core))
            {
                corePlacementValidated = true;
                return true;
            }

            GenSpawn.Spawn(
                core,
                previousPosition,
                previousMap,
                WipeMode.Vanish);
            return false;
        }

        private IntVec3 RecoveredCoreDropAnchor()
        {
            if (recoveryForeman?.Spawned == true
                && recoveryForeman.Map == targetMap)
            {
                return recoveryForeman.Position;
            }

            Corpse corpse = recoveryForeman?.Corpse;
            if (corpse?.Spawned == true && corpse.Map == targetMap)
            {
                return corpse.Position;
            }

            IReadOnlyList<Pawn> pawns = targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer && !pawn.Dead)
                {
                    return pawn.Position;
                }
            }

            return targetMap.Center;
        }

        private bool IsReachableByPlayerPawn(IntVec3 cell)
        {
            if (targetMap == null || !cell.InBounds(targetMap))
            {
                return false;
            }

            IReadOnlyList<Pawn> pawns = targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer
                    && !pawn.Dead
                    && !pawn.Downed
                    && pawn.CanReach(
                        cell,
                        PathEndMode.OnCell,
                        Danger.Deadly))
                {
                    return true;
                }
            }

            return false;
        }

        private void RepairLegacyCorePlacement()
        {
            if (corePlacementValidated
                || !rewardDelivered
                || recoveredCore?.Spawned != true
                || recoveredCore.Map != targetMap)
            {
                return;
            }

            if (IsReachableByPlayerPawn(recoveredCore.Position))
            {
                corePlacementValidated = true;
                return;
            }

            TryRelocateSpawnedCore(recoveredCore);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidSortieFieldDeploymentStage.RaidPending);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref nextActionTick, "nextActionTick", -1);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            Scribe_References.Look(
                ref recoveryForeman,
                "recoveryForeman");
            Scribe_References.Look(ref recoveredCore, "recoveredCore");
            Scribe_Values.Look(ref briefingSent, "briefingSent", false);
            Scribe_Values.Look(ref rewardDelivered, "rewardDelivered", false);
            Scribe_Values.Look(
                ref corePlacementValidated,
                "corePlacementValidated",
                false);
            Scribe_Values.Look(
                ref captureDeadlineTick,
                "captureDeadlineTick",
                -1);
            Scribe_Values.Look(
                ref raidPointsFactor,
                "raidPointsFactor",
                0.9f);
            Scribe_Values.Look(
                ref raidMinPoints,
                "raidMinPoints",
                360f);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trackedRaiders ??= new List<Pawn>();
                LongEventHandler.ExecuteWhenFinished(
                    RepairLegacyCorePlacement);
            }
        }
    }

    public sealed class QuestNode_MaidnoidSortieFieldDeployment
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public float raidPointsFactor = 0.9f;
        public float raidMinPoints = 360f;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.SortieLocalFrontDeclared)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieRecoveryTeamDefeated)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidSortieFieldDeployment
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                raidPointsFactor = raidPointsFactor,
                raidMinPoints = raidMinPoints
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

}
