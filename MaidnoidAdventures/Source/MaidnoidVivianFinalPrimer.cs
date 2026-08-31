using System.Collections.Generic;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using VEF.Storyteller;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal static class MaidnoidVivianFinalPrimerUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_VivianFinalPrimer";
        public const string ArchiveDefName =
            "MaidnoidAdventures_ST01CommandArchive";
        public const string ArchiveSitePartDefName =
            "MaidnoidAdventures_ST01ArchiveCache";

        private static ThingDef archiveDef;
        private static SitePartDef archiveSitePartDef;

        public static ThingDef ArchiveDef =>
            archiveDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(ArchiveDefName);

        public static SitePartDef ArchiveSitePartDef =>
            archiveSitePartDef ??=
                DefDatabase<SitePartDef>.GetNamedSilentFail(
                    ArchiveSitePartDefName);

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisCompleted)
                || progress.HasMilestone(
                    MaidnoidMilestone.VivianFinalPrimerCompleted))
            {
                return false;
            }

            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName);
            GameComponent_QuestChains chains =
                Current.Game?.GetComponent<GameComponent_QuestChains>();
            return questDef != null
                && chains != null
                && chains.TryScheduleQuest(questDef);
        }

        public static Quest FindActiveQuest()
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName);
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (questDef == null || quests == null)
            {
                return null;
            }

            for (int index = 0; index < quests.Count; index++)
            {
                Quest quest = quests[index];
                if (quest?.root == questDef
                    && quest.State == QuestState.Ongoing)
                {
                    return quest;
                }
            }

            return null;
        }

        public static bool ArchiveIsSecuredByPlayer(
            Thing archive,
            out Pawn holder)
        {
            holder = null;
            if (archive == null || archive.Destroyed)
            {
                return false;
            }

            foreach (Pawn pawn in PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (pawn?.carryTracker?.CarriedThing == archive)
                {
                    holder = pawn;
                    return true;
                }

                ThingOwner<Thing> inventory = pawn?.inventory?.innerContainer;
                if (inventory == null)
                {
                    continue;
                }

                for (int index = 0; index < inventory.Count; index++)
                {
                    if (inventory[index] == archive)
                    {
                        holder = pawn;
                        return true;
                    }
                }
            }

            IHaulDestination destination =
                StoreUtility.CurrentHaulDestinationOf(archive);
            if (IsPlayerStorage(destination, archive))
            {
                return true;
            }

            Thing spawnedParent = archive.SpawnedParentOrMe;
            if (spawnedParent != null
                && spawnedParent != archive
                && spawnedParent.Faction == Faction.OfPlayer)
            {
                return true;
            }

            for (IThingHolder parent = archive.ParentHolder;
                parent != null;
                parent = parent.ParentHolder)
            {
                if (parent is Pawn parentPawn
                    && parentPawn.Faction == Faction.OfPlayer)
                {
                    holder = parentPawn;
                    return true;
                }

                if (parent is IHaulDestination parentDestination
                    && IsPlayerStorage(parentDestination, archive))
                {
                    return true;
                }

                if (parent is Thing parentThing
                    && parentThing.Faction == Faction.OfPlayer)
                {
                    return true;
                }

                if (parent is ThingComp parentComp
                    && parentComp.parent?.Faction == Faction.OfPlayer)
                {
                    return true;
                }

                if (parent is WorldObject worldObject
                    && worldObject.Faction == Faction.OfPlayer)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsPlayerStorage(
            IHaulDestination destination,
            Thing archive)
        {
            if (destination == null
                || !destination.HaulDestinationEnabled
                || !destination.Accepts(archive))
            {
                return false;
            }

            if (destination is Building building)
            {
                return building.Faction == Faction.OfPlayer;
            }

            if (destination is Thing thing
                && thing.Faction != null)
            {
                return thing.Faction == Faction.OfPlayer;
            }

            if (destination is ThingComp comp
                && comp.parent?.Faction != null)
            {
                return comp.parent.Faction == Faction.OfPlayer;
            }

            // Stockpile zones and factionless storage parents registered in the
            // player's haul destination manager are player-managed storage.
            return destination.Map != null;
        }
    }

    public sealed class SitePartWorker_MaidnoidST01Archive
        : SitePartWorker_ItemStash
    {
        public override void Notify_GeneratedByQuestGen(
            SitePart part,
            Slate slate,
            List<Rule> outExtraDescriptionRules,
            Dictionary<string, string> outExtraDescriptionConstants)
        {
            ThingDef archiveDef =
                MaidnoidVivianFinalPrimerUtility.ArchiveDef;
            if (archiveDef == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] ST-01 command archive Def "
                    + "was not found while generating the final primer site.");
                return;
            }

            outExtraDescriptionRules.AddRange(
                GrammarUtility.RulesForDef("", part.def));
            outExtraDescriptionConstants.Add("sitePart", part.def.defName);

            Thing archive = ThingMaker.MakeThing(archiveDef);
            var contents = new List<Thing>();
            part.things = new ThingOwner<Thing>(part, false);
            if (!part.things.TryAdd(archive))
            {
                archive.Destroy(DestroyMode.Vanish);
                Log.Error(
                    "[MaidnoidAdventures] Failed to place the ST-01 "
                    + "command archive in its quest stash.");
                return;
            }

            contents.Add(archive);

            // This is the first of six deterministic Lionheart cores in the
            // campaign. Keep it in the same ThingOwner as the archive so the
            // normal stash and the Odyssey underground crate each receive one
            // physical item without a second map-generation owner.
            ThingDef lionheartCoreDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("Subcorelion");
            if (lionheartCoreDef != null)
            {
                Thing lionheartCore = ThingMaker.MakeThing(lionheartCoreDef);
                if (part.things.TryAdd(lionheartCore))
                {
                    contents.Add(lionheartCore);
                }
                else
                {
                    lionheartCore.Destroy(DestroyMode.Vanish);
                    Log.Warning(
                        "[MaidnoidAdventures] Failed to place the "
                        + "Lionheart core in the ST-01 archive stash.");
                }
            }

            slate.Set("generatedItemStashThings", contents);
            slate.Set("generatedST01Archive", archive);
            outExtraDescriptionRules.Add(
                new Rule_String(
                    "itemStashContents",
                    GenLabel.ThingsLabel(contents)));
            outExtraDescriptionRules.Add(
                new Rule_String(
                    "itemStashContentsValue",
                    GenThing.GetMarketValue(contents).ToStringMoney()));
        }
    }

    public sealed class QuestPart_MaidnoidVivianFinalPrimer
        : QuestPartActivable
    {
        public Thing archive;

        private bool completed;
        private bool guardsConfigured;
        private bool departureWarningSent;
        private int archiveMissingSinceTick = -1;
        private Map guardMap;
        public WorldObject targetSite;
        private readonly List<Thing> archiveCandidates = new List<Thing>();

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_FinalPrimer_Complete".Translate()
                : "MaidnoidAdventures_FinalPrimer_Progress".Translate();

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            ResolveGuardMap();
            ResolveArchiveReferenceForLegacyQuest();
            TryRecoverMissingArchive();
            ConfigureDormantGuards();
            WarnOnFirstArrival();
            WakeGuardsOnApproach();
            WakeGuardsOnHaulIntent();

            if (!MaidnoidVivianFinalPrimerUtility.ArchiveIsSecuredByPlayer(
                    archive,
                    out Pawn holder))
            {
                return;
            }

            // 중력함으로 착륙하면 사이트 맵 자체가 IsPlayerHome으로 잡히고, 함께 내려온 함선
            // 저장고·비축 구역이 '플레이어 저장공간' 판정을 통과할 수 있다. 사이트 맵 위에서는
            // 저장 판정만으로 회수를 인정하지 않고, 정착민이 실제로 들었을 때만 회수로 친다.
            if (holder == null && IsQuestSiteMap(archive?.MapHeld))
            {
                return;
            }

            WakeDormantGuards(holder);
            CompleteRecovery();
        }

        // 이 맵이 임무 사이트의 맵인지. 종전에는 map.IsPlayerHome으로 '홈 맵이 아님'을 판별했지만,
        // 1.6에서 중력함 착륙으로 생성된 맵은 wasSpawnedViaGravShipLanding 때문에 IsPlayerHome이
        // true라(디컴파일 확인) 착륙 원정에서 경비 기상 로직 전체가 꺼졌다. 사이트 정체성으로 판별한다.
        private bool IsQuestSiteMap(Map map)
        {
            if (map == null)
            {
                return false;
            }

            if (targetSite != null)
            {
                if (map.Parent == targetSite)
                {
                    return true;
                }

                return map.Parent is PocketMapParent pocket
                    && pocket.sourceMap?.Parent == targetSite;
            }

            return IsArchiveSiteMap(map);
        }

        // SleepingMechanoids 사이트의 경비는 CompCanBeDormant 휴면이 아니라 LordToil_Sleep의
        // SleepForever 임무로 잠들어 있다. 스폰 시점에 comp.WakeUp()이 이미 호출되어 comp.Awake는
        // true이므로(디컴파일 확인), comp 상태만 보면 이들은 '깨어 있음'으로 오판된다.
        private static bool GuardIsAsleep(Pawn guard)
        {
            if (guard.TryGetComp<CompCanBeDormant>()?.Awake == false)
            {
                return true;
            }

            return guard.GetLord()?.CurLordToil is LordToil_Sleep;
        }

        private void ResolveArchiveReferenceForLegacyQuest()
        {
            if (archive != null && !archive.Destroyed)
            {
                if (archive.Spawned)
                {
                    if (IsQuestSiteMap(archive.Map))
                    {
                        guardMap = archive.Map;
                    }
                    return;
                }

                if (MaidnoidVivianFinalPrimerUtility.ArchiveIsSecuredByPlayer(
                        archive,
                        out Pawn exactHolder))
                {
                    if (IsQuestSiteMap(exactHolder?.Map))
                    {
                        guardMap = exactHolder.Map;
                    }
                    return;
                }
            }

            ThingDef def = MaidnoidVivianFinalPrimerUtility.ArchiveDef;
            if (def == null)
            {
                return;
            }

            List<Map> maps = Find.Maps;
            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map == null)
                {
                    continue;
                }

                archiveCandidates.Clear();
                ThingOwnerUtility.GetAllThingsRecursively(
                    map,
                    ThingRequest.ForDef(def),
                    archiveCandidates,
                    allowUnreal: true,
                    passCheck: null,
                    alsoGetSpawnedThings: true);
                if (archiveCandidates.Count > 0)
                {
                    archive = SelectBestArchiveCandidate(archiveCandidates);
                    if (IsQuestSiteMap(map))
                    {
                        guardMap = map;
                    }
                    return;
                }

                IReadOnlyList<Pawn> playerPawns =
                    map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
                for (int pawnIndex = 0;
                    pawnIndex < playerPawns.Count;
                    pawnIndex++)
                {
                    Pawn pawn = playerPawns[pawnIndex];
                    if (pawn.carryTracker?.CarriedThing?.def == def)
                    {
                        archive = pawn.carryTracker.CarriedThing;
                        if (IsQuestSiteMap(map))
                        {
                            guardMap = map;
                        }
                        return;
                    }

                    ThingOwner<Thing> inventory =
                        pawn.inventory?.innerContainer;
                    if (inventory == null)
                    {
                        continue;
                    }

                    for (int itemIndex = 0;
                        itemIndex < inventory.Count;
                        itemIndex++)
                    {
                        if (inventory[itemIndex]?.def == def)
                        {
                            archive = inventory[itemIndex];
                            if (IsQuestSiteMap(map))
                            {
                                guardMap = map;
                            }
                            return;
                        }
                    }
                }
            }

            foreach (Pawn pawn in PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                ThingOwner<Thing> inventory = pawn?.inventory?.innerContainer;
                if (inventory == null)
                {
                    continue;
                }

                for (int index = 0; index < inventory.Count; index++)
                {
                    if (inventory[index]?.def == def)
                    {
                        archive = inventory[index];
                        return;
                    }
                }
            }
        }

        public bool IsTargetMap(Map map)
        {
            return IsQuestSiteMap(map);
        }

        private void WarnOnFirstArrival()
        {
            Map map = guardMap ?? archive?.MapHeld;
            if (departureWarningSent
                || !IsQuestSiteMap(map)
                || map.mapPawns.FreeColonistsSpawnedCount == 0)
            {
                return;
            }

            departureWarningSent = true;
            Find.LetterStack.ReceiveLetter(
                "MaidnoidAdventures_FinalPrimer_DepartureWarningLabel"
                    .Translate(),
                "MaidnoidAdventures_FinalPrimer_DepartureWarningText"
                    .Translate(),
                LetterDefOf.NeutralEvent,
                archive != null
                    ? new LookTargets(archive)
                    : new LookTargets(targetSite));
        }

        private void TryRecoverMissingArchive()
        {
            if (archive != null && !archive.Destroyed)
            {
                archiveMissingSinceTick = -1;
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (archiveMissingSinceTick < 0)
            {
                archiveMissingSinceTick = now;
                return;
            }

            if (now - archiveMissingSinceTick < 2500)
            {
                return;
            }

            ThingDef def = MaidnoidVivianFinalPrimerUtility.ArchiveDef;
            Map recoveryMap = guardMap != null
                    && Find.Maps.Contains(guardMap)
                ? guardMap
                : Find.AnyPlayerHomeMap;
            if (def == null || recoveryMap == null)
            {
                return;
            }

            IntVec3 cell = CellFinder.RandomClosewalkCellNear(
                recoveryMap.Center,
                recoveryMap,
                12);
            Thing replacement = ThingMaker.MakeThing(def);
            if (!GenPlace.TryPlaceThing(
                    replacement,
                    cell,
                    recoveryMap,
                    ThingPlaceMode.Near))
            {
                replacement.Destroy(DestroyMode.Vanish);
                return;
            }

            archive = replacement;
            archiveMissingSinceTick = -1;
            Find.LetterStack.ReceiveLetter(
                "MaidnoidAdventures_FinalPrimer_RecoveryLabel".Translate(),
                (IsQuestSiteMap(recoveryMap)
                    ? "MaidnoidAdventures_FinalPrimer_RecoverySiteText"
                    : "MaidnoidAdventures_FinalPrimer_RecoveryHomeText")
                    .Translate(),
                LetterDefOf.NeutralEvent,
                replacement);
        }

        private static Thing SelectBestArchiveCandidate(
            List<Thing> candidates)
        {
            for (int index = 0; index < candidates.Count; index++)
            {
                Thing candidate = candidates[index];
                if (MaidnoidVivianFinalPrimerUtility
                    .ArchiveIsSecuredByPlayer(candidate, out _))
                {
                    return candidate;
                }
            }

            return candidates[0];
        }

        private void ResolveGuardMap()
        {
            if (guardMap != null)
            {
                return;
            }

            if (targetSite is Site target
                && target.Map != null)
            {
                guardMap = target.Map;
                return;
            }

            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (IsArchiveSiteMap(map))
                {
                    guardMap = map;
                    targetSite = map.Parent;
                    return;
                }
            }
        }

        private static bool IsArchiveSiteMap(Map map)
        {
            Site site = map?.Parent as Site;
            if (site == null
                && map?.Parent is PocketMapParent pocket)
            {
                site = pocket.sourceMap?.Parent as Site;
            }

            if (site == null)
            {
                return false;
            }

            List<SitePart> parts = site.parts;
            for (int index = 0; index < parts.Count; index++)
            {
                string defName = parts[index]?.def?.defName;
                if (defName
                        == MaidnoidVivianFinalPrimerUtility
                            .ArchiveSitePartDefName
                    || defName
                        == "MaidnoidAdventures_ST01UndergroundArchive")
                {
                    return true;
                }
            }

            return false;
        }

        private void ConfigureDormantGuards()
        {
            Map map = guardMap ?? archive?.MapHeld;
            if (!IsQuestSiteMap(map))
            {
                return;
            }

            guardMap = map;
            if (guardsConfigured)
            {
                return;
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn.Faction == Faction.OfMechanoids)
                {
                    CompWakeUpDormant wakeComp =
                        pawn.TryGetComp<CompWakeUpDormant>();
                    if (wakeComp != null)
                    {
                        wakeComp.wakeUpIfTargetClose = true;
                    }
                }
            }

            guardsConfigured = true;
        }

        private void WakeGuardsOnHaulIntent()
        {
            Map map = guardMap ?? archive?.MapHeld;
            if (!IsQuestSiteMap(map))
            {
                return;
            }

            List<Pawn> playerPawns =
                map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
            for (int index = 0; index < playerPawns.Count; index++)
            {
                Pawn pawn = playerPawns[index];
                Job job = pawn.CurJob;
                if (job == null)
                {
                    continue;
                }

                if (IsArchiveThing(pawn.carryTracker?.CarriedThing)
                    || IsArchiveThing(job.GetTarget(TargetIndex.A).Thing)
                    || IsArchiveThing(job.GetTarget(TargetIndex.B).Thing)
                    || IsArchiveThing(job.GetTarget(TargetIndex.C).Thing))
                {
                    WakeDormantGuards(pawn);
                    return;
                }
            }
        }

        private void WakeGuardsOnApproach()
        {
            Map map = guardMap;
            if (!IsQuestSiteMap(map))
            {
                return;
            }

            IReadOnlyList<Pawn> guards = map.mapPawns.AllPawnsSpawned;
            List<Pawn> playerPawns =
                map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
            const int wakeDistanceSquared = 144;

            for (int playerIndex = 0;
                playerIndex < playerPawns.Count;
                playerIndex++)
            {
                Pawn playerPawn = playerPawns[playerIndex];
                for (int guardIndex = 0;
                    guardIndex < guards.Count;
                    guardIndex++)
                {
                    Pawn guard = guards[guardIndex];
                    if (guard.Faction != Faction.OfMechanoids
                        || !GuardIsAsleep(guard))
                    {
                        continue;
                    }

                    if (playerPawn.Position.DistanceToSquared(guard.Position)
                        <= wakeDistanceSquared)
                    {
                        WakeDormantGuards(playerPawn);
                        return;
                    }
                }
            }
        }

        private bool IsArchiveThing(Thing thing)
        {
            return thing != null
                && (thing == archive
                    || thing.def == MaidnoidVivianFinalPrimerUtility.ArchiveDef);
        }

        private void WakeDormantGuards(Pawn waker)
        {
            Map map = guardMap ?? waker?.Map ?? archive?.MapHeld;
            if (!IsQuestSiteMap(map))
            {
                return;
            }

            // SleepingMechanoids 경비의 실제 기상 경로는 Lord 다. LordJob_SleepThenAssaultColony 는
            // DormancyWakeup 신호를 받아야 수면 상태에서 공격 전환으로 넘어간다(전환이 WakeAll 도
            // 함께 수행한다). comp 쪽 WakeUp 은 Awake==true 라 조기 반환되므로 여기서는 통하지 않는다.
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            var notifiedLords = new HashSet<Lord>();
            bool activationSignalSent = false;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn.Faction != Faction.OfMechanoids
                    || !GuardIsAsleep(pawn))
                {
                    continue;
                }

                Lord lord = pawn.GetLord();
                if (lord != null && notifiedLords.Add(lord))
                {
                    lord.Notify_DormancyWakeup();
                }

                // 기상음·이펙트는 첫 기체에서 한 번만.
                if (!activationSignalSent)
                {
                    pawn.TryGetComp<CompWakeUpDormant>()
                        ?.Activate(waker, instant: true);
                    activationSignalSent = true;
                }

                // Lord 없이 comp 휴면으로 잠든 경비가 섞여 있어도 함께 깨운다.
                CompCanBeDormant dormantComp =
                    pawn.TryGetComp<CompCanBeDormant>();
                if (dormantComp?.Awake == false)
                {
                    dormantComp.WakeUp();
                }
            }
        }

        public void CompleteRecovery()
        {
            if (completed)
            {
                return;
            }

            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref archive, "archive");
            Scribe_Values.Look(ref completed, "completed", false);
            Scribe_Values.Look(
                ref guardsConfigured,
                "guardsConfigured",
                false);
            Scribe_Values.Look(
                ref departureWarningSent,
                "departureWarningSent",
                false);
            Scribe_Values.Look(
                ref archiveMissingSinceTick,
                "archiveMissingSinceTick",
                -1);
            Scribe_References.Look(ref guardMap, "guardMap");
            Scribe_References.Look(ref targetSite, "targetSite");
        }
    }

    [HarmonyPatch(typeof(Dialog_FormCaravan), "TryReformCaravan")]
    internal static class Patch_DialogFormCaravan_FinalPrimerArchiveWarning
    {
        private static bool Prefix(
            Map ___map,
            List<TransferableOneWay> ___transferables,
            ref bool __result)
        {
            Quest quest = MaidnoidVivianFinalPrimerUtility.FindActiveQuest();
            if (quest == null || ___map == null || ___transferables == null)
            {
                return true;
            }

            QuestPart_MaidnoidVivianFinalPrimer recoveryPart = null;
            IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
            for (int index = 0; index < parts.Count; index++)
            {
                if (parts[index]
                        is QuestPart_MaidnoidVivianFinalPrimer candidate
                    && candidate.IsTargetMap(___map))
                {
                    recoveryPart = candidate;
                    break;
                }
            }

            if (recoveryPart == null)
            {
                return true;
            }

            ThingDef archiveDef = MaidnoidVivianFinalPrimerUtility.ArchiveDef;
            List<Pawn> selectedPawns =
                TransferableUtility.GetPawnsFromTransferables(___transferables);
            for (int pawnIndex = 0;
                pawnIndex < selectedPawns.Count;
                pawnIndex++)
            {
                ThingOwner<Thing> inventory =
                    selectedPawns[pawnIndex]?.inventory?.innerContainer;
                if (inventory == null)
                {
                    continue;
                }

                for (int itemIndex = 0;
                    itemIndex < inventory.Count;
                    itemIndex++)
                {
                    if (inventory[itemIndex]?.def == archiveDef)
                    {
                        return true;
                    }
                }
            }

            for (int index = 0; index < ___transferables.Count; index++)
            {
                TransferableOneWay transferable = ___transferables[index];
                if (transferable?.ThingDef == archiveDef
                    && transferable.CountToTransfer > 0)
                {
                    return true;
                }
            }

            LookTargets lookTargets = recoveryPart.archive != null
                ? new LookTargets(recoveryPart.archive)
                : new LookTargets(___map.Center, ___map);
            Messages.Message(
                "MaidnoidAdventures_FinalPrimer_CaravanBlocked".Translate(),
                lookTargets,
                MessageTypeDefOf.RejectInput,
                false);
            __result = false;
            return false;
        }
    }

    public sealed class QuestNode_MaidnoidVivianFinalPrimer : QuestNode
    {
        public SlateRef<Thing> archive;
        public SlateRef<List<Thing>> archives;
        public SlateRef<WorldObject> site;
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisCompleted)
                && !progress.HasMilestone(
                    MaidnoidMilestone.VivianFinalPrimerCompleted)
                && MaidnoidVivianFinalPrimerUtility.ArchiveDef != null
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            Thing resolvedArchive = archive.GetValue(slate);
            if (resolvedArchive == null)
            {
                List<Thing> generatedArchives = archives.GetValue(slate);
                if (generatedArchives != null
                    && generatedArchives.Count > 0)
                {
                    resolvedArchive = generatedArchives[0];
                }
            }

            var part = new QuestPart_MaidnoidVivianFinalPrimer
            {
                archive = resolvedArchive,
                targetSite = site.GetValue(slate),
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public static class MaidnoidVivianFinalPrimerDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 5편: 지휘 기록 회수 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled = MaidnoidVivianFinalPrimerUtility.TrySchedule();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_FinalPrimer_DebugIssued".Translate()
                    : "MaidnoidAdventures_FinalPrimer_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "0장 5편: 지휘 기록 회수 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteQuest()
        {
            Quest quest = MaidnoidVivianFinalPrimerUtility.FindActiveQuest();
            if (quest != null)
            {
                IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (parts[index]
                        is QuestPart_MaidnoidVivianFinalPrimer part)
                    {
                        part.CompleteRecovery();
                        Messages.Message(
                            "MaidnoidAdventures_FinalPrimer_DebugCompleted"
                                .Translate(),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                        return;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_FinalPrimer_DebugNoQuest".Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
