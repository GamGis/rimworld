using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    public sealed class MaidnoidRecallMissionComponent : WorldComponent
    {
        private MaidnoidRecallState active;
        private bool checkedOrphanProtection;

        public MaidnoidRecallMissionComponent(World world) : base(world)
        {
        }

        public MaidnoidRecallState Active => active;
        public bool AnyActive => active?.HasParticipants == true;
        public static MaidnoidRecallMissionComponent Get =>
            Find.World?.GetComponent<MaidnoidRecallMissionComponent>();

        public bool IsParticipant(Pawn pawn)
        {
            return active?.Contains(pawn) == true;
        }

        public bool TryRegisterTemporarySupport(Pawn pawn)
        {
            return active?.TryRegisterTemporarySupport(pawn) == true;
        }

        public bool IsProtectedMap(Map map)
        {
            return active?.ReturnMap == map;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref active, "maidnoidRecall");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                checkedOrphanProtection = false;
            }
        }

        public void Begin(MaidnoidRecallState state)
        {
            active = state;
            checkedOrphanProtection = true;
        }

        public void Clear()
        {
            active = null;
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            if (active == null)
            {
                if (!checkedOrphanProtection)
                {
                    checkedOrphanProtection = true;
                    MaidnoidRecallMissionUtility.EndOrphanProtection();
                }

                return;
            }

            // The temporary preventsDeath hediff holds the participants alive
            // until this next world tick. This closes the old one-second
            // instant-death window without moving a pawn from inside damage code.
            if (active.MustFailImmediately)
            {
                active.Resolve(false);
                return;
            }

            if (Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != 0)
            {
                return;
            }

            active.TickCheck();
        }
    }

    public sealed class MaidnoidRecallParticipantSnapshot : IExposable
    {
        private Pawn pawn;
        private List<int> initiallyMissingParts = new List<int>();

        public MaidnoidRecallParticipantSnapshot()
        {
        }

        public MaidnoidRecallParticipantSnapshot(Pawn pawn)
        {
            this.pawn = pawn;
            CaptureMissingParts();
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Collections.Look(
                ref initiallyMissingParts,
                "initiallyMissingParts",
                LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                initiallyMissingParts ??= new List<int>();
            }
        }

        public void RestoreRecallDamage()
        {
            if (pawn?.health?.hediffSet == null || pawn.Dead)
            {
                return;
            }

            // Entry is blocked while either participant has a fresh injury.
            // Every non-permanent injury here was created by the memory battle.
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int index = hediffs.Count - 1; index >= 0; index--)
            {
                if (hediffs[index] is Hediff_Injury injury
                    && !injury.IsPermanent())
                {
                    pawn.health.RemoveHediff(injury);
                }
            }

            IReadOnlyList<BodyPartRecord> allParts =
                pawn.RaceProps?.body?.AllParts;
            if (allParts != null)
            {
                for (int index = 0; index < allParts.Count; index++)
                {
                    if (initiallyMissingParts.Contains(index))
                    {
                        continue;
                    }

                    BodyPartRecord part = allParts[index];
                    if (pawn.health.hediffSet.PartIsMissing(part))
                    {
                        pawn.health.RestorePart(part);
                    }
                }
            }

            MaidnoidRecallMissionUtility.RemoveMissionHediffs(pawn);
        }

        private void CaptureMissingParts()
        {
            initiallyMissingParts.Clear();
            IReadOnlyList<BodyPartRecord> allParts =
                pawn?.RaceProps?.body?.AllParts;
            if (allParts == null || pawn.health?.hediffSet == null)
            {
                return;
            }

            for (int index = 0; index < allParts.Count; index++)
            {
                if (pawn.health.hediffSet.PartIsMissing(allParts[index]))
                {
                    initiallyMissingParts.Add(index);
                }
            }
        }
    }

    public sealed class MaidnoidRecallState : IExposable
    {
        private Map pocketMap;
        private Map returnMap;
        private IntVec3 returnCell = IntVec3.Invalid;
        private List<Pawn> participants = new List<Pawn>();
        private List<Pawn> temporarySupport = new List<Pawn>();
        private List<MaidnoidRecallParticipantSnapshot> snapshots =
            new List<MaidnoidRecallParticipantSnapshot>();
        private Pawn overseer;
        private string defeatedLetterKey;
        private string victoryLetterKey;
        private MaidnoidMilestone rewardMilestone = MaidnoidMilestone.None;
        private bool coreEchoReleased;
        private bool victoryDialoguePending;
        private bool victoryDialogueOpen;
        private bool resolving;

        public MaidnoidRecallState()
        {
        }

        public MaidnoidRecallState(
            Map pocketMap,
            Map returnMap,
            IntVec3 returnCell,
            IEnumerable<Pawn> participants,
            Pawn overseer,
            MaidnoidMilestone rewardMilestone,
            string victoryLetterKey,
            string defeatedLetterKey)
        {
            this.pocketMap = pocketMap;
            this.returnMap = returnMap;
            this.returnCell = returnCell;
            this.participants = participants?.Where(pawn => pawn != null)
                .ToList() ?? new List<Pawn>();
            snapshots = this.participants
                .Select(pawn => new MaidnoidRecallParticipantSnapshot(pawn))
                .ToList();
            this.overseer = overseer;
            this.rewardMilestone = rewardMilestone;
            this.victoryLetterKey = victoryLetterKey;
            this.defeatedLetterKey = defeatedLetterKey;
        }

        public Map ReturnMap => returnMap;
        public bool HasParticipants => participants?.Any(
            pawn => pawn != null && !pawn.Destroyed) == true;
        public bool MustFailImmediately =>
            overseer == null
            || overseer.Destroyed
            || overseer.Dead
            || overseer.Downed
            || participants.Any(
                pawn => pawn != null
                    && !pawn.Destroyed
                    && (pawn.Dead || pawn.Downed));

        public bool Contains(Pawn pawn)
        {
            return pawn != null && participants?.Contains(pawn) == true;
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref pocketMap, "pocketMap");
            Scribe_References.Look(ref returnMap, "returnMap");
            Scribe_Values.Look(ref returnCell, "returnCell", IntVec3.Invalid);
            Scribe_Collections.Look(
                ref participants,
                "participants",
                LookMode.Reference);
            Scribe_Collections.Look(
                ref temporarySupport,
                "temporarySupport",
                LookMode.Reference);
            Scribe_Collections.Look(ref snapshots, "snapshots", LookMode.Deep);
            Scribe_References.Look(ref overseer, "overseer");
            Scribe_Values.Look(
                ref rewardMilestone,
                "rewardMilestone",
                MaidnoidMilestone.None);
            Scribe_Values.Look(ref victoryLetterKey, "victoryLetterKey");
            Scribe_Values.Look(ref defeatedLetterKey, "defeatedLetterKey");
            Scribe_Values.Look(
                ref coreEchoReleased,
                "coreEchoReleased",
                false);
            Scribe_Values.Look(
                ref victoryDialoguePending,
                "victoryDialoguePending",
                false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                participants ??= new List<Pawn>();
                temporarySupport ??= new List<Pawn>();
                snapshots ??= new List<MaidnoidRecallParticipantSnapshot>();
                // The first recall prototype did not save snapshots. Preserve
                // an active save by creating conservative snapshots on load.
                if (snapshots.Count == 0 && participants.Count > 0)
                {
                    snapshots = participants
                        .Where(pawn => pawn != null)
                        .Select(pawn =>
                            new MaidnoidRecallParticipantSnapshot(pawn))
                        .ToList();
                }
                victoryDialogueOpen = false;
                resolving = false;
            }
        }

        public bool TryRegisterTemporarySupport(Pawn pawn)
        {
            if (pawn == null
                || pawn.Destroyed
                || pawn.Faction != Faction.OfPlayer
                || participants.Contains(pawn))
            {
                return false;
            }

            if (!temporarySupport.Contains(pawn))
            {
                temporarySupport.Add(pawn);
            }

            return true;
        }

        public void TickCheck()
        {
            if (resolving)
            {
                return;
            }

            if (!MaidnoidMapValidity.Exists(pocketMap))
            {
                Resolve(false);
                return;
            }

            ReturnUninvitedPlayerPawns();
            if (victoryDialoguePending)
            {
                TryOpenVictoryDialogue();
                return;
            }

            DirectEchoesAtOverseer();
            Pawn companion = participants.FirstOrDefault(
                pawn => pawn != null && pawn != overseer);
            if (companion != null && overseer != null)
            {
                MaidnoidSortieTraumaScene.CheckRelease(companion, overseer);
            }

            if (!AnyEchoLeft())
            {
                victoryDialoguePending = true;
                TryOpenVictoryDialogue();
            }
        }

        public void PrimeEnemyOrders()
        {
            if (!resolving && MaidnoidMapValidity.Exists(pocketMap))
            {
                ReturnUninvitedPlayerPawns();
                DirectEchoesAtOverseer();
            }
        }

        public void Resolve(bool victory)
        {
            if (resolving)
            {
                return;
            }

            Map destination = MaidnoidRecallMissionUtility
                .ResolveReturnMap(returnMap);
            if (destination == null)
            {
                Log.ErrorOnce(
                    "[Maidnoid Adventures] Recall participants have no "
                    + "live return map. The pocket map is preserved instead "
                    + "of deleting player pawns.",
                    193740551);
                return;
            }

            resolving = true;
            victoryDialoguePending = false;
            victoryDialogueOpen = false;
            bool returned = false;
            try
            {
                returned = ReturnParticipants(destination);
                if (!returned)
                {
                    return;
                }

                RestoreParticipantHealth();
                if (victory && rewardMilestone != MaidnoidMilestone.None)
                {
                    MaidnoidCampaignUtility.Progress
                        ?.TryCompleteMilestone(rewardMilestone);
                    MaidnoidSortieTraumaProgression
                        .NotifyRecallCompleted(rewardMilestone);
                }

                SendLetter(victory);
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[Maidnoid Adventures] Recall resolution failed: "
                    + exception);
            }
            finally
            {
                if (returned)
                {
                    MaidnoidRecallMissionUtility.EndProtection(returnMap);
                    if (destination != returnMap)
                    {
                        MaidnoidRecallMissionUtility.EndProtection(destination);
                    }
                    if (DestroyPocket(destination))
                    {
                        MaidnoidRecallMissionComponent.Get?.Clear();
                    }
                    else
                    {
                        resolving = false;
                    }
                }
                else
                {
                    resolving = false;
                }
            }
        }

        public void AbortLaunch()
        {
            Map destination = MaidnoidRecallMissionUtility
                .ResolveReturnMap(returnMap);
            if (destination != null)
            {
                ReturnParticipants(destination);
                RestoreParticipantHealth();
            }

            MaidnoidRecallMissionUtility.EndProtection(returnMap);
            if (DestroyPocket(destination))
            {
                MaidnoidRecallMissionComponent.Get?.Clear();
            }
            else
            {
                resolving = false;
            }
        }

        private bool ReturnParticipants(Map destination)
        {
            for (int index = 0; index < participants.Count; index++)
            {
                Pawn pawn = participants[index];
                if (pawn == null || pawn.Destroyed)
                {
                    continue;
                }

                if (!MaidnoidRecallMissionUtility.MovePawn(
                        pawn,
                        destination,
                        returnCell))
                {
                    return false;
                }
            }

            return true;
        }

        private void RestoreParticipantHealth()
        {
            for (int index = 0; index < snapshots.Count; index++)
            {
                snapshots[index]?.RestoreRecallDamage();
            }
        }

        private void ReturnUninvitedPlayerPawns()
        {
            if (!MaidnoidMapValidity.Exists(pocketMap))
            {
                return;
            }

            Map destination = MaidnoidRecallMissionUtility
                .ResolveReturnMap(returnMap);
            if (destination == null)
            {
                return;
            }

            List<Pawn> pawns = pocketMap.mapPawns.AllPawnsSpawned.ToList();
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction != Faction.OfPlayer
                    || participants.Contains(pawn)
                    || temporarySupport.Contains(pawn))
                {
                    continue;
                }

                if (!MaidnoidRecallMissionUtility.MovePawn(
                        pawn,
                        destination,
                        returnCell))
                {
                    Log.ErrorOnce(
                        "[Maidnoid Adventures] Could not eject an uninvited "
                        + "player pawn from the recall map: " + pawn,
                        Gen.HashCombineInt(88195743, pawn.thingIDNumber));
                }
            }
        }

        private void TryOpenVictoryDialogue()
        {
            if (!victoryDialoguePending
                || victoryDialogueOpen
                || Find.WindowStack == null
                || Find.WindowStack.IsOpen<Dialog_MaidnoidChoiceDialogue>())
            {
                return;
            }

            Pawn companion = participants.FirstOrDefault(
                pawn => pawn != null && pawn != overseer && !pawn.Destroyed);
            if (companion == null)
            {
                victoryDialoguePending = false;
                Resolve(true);
                return;
            }

            string portrait = MaidnoidAffinityProfiles.TryGet(
                    companion,
                    out MaidnoidAffinityProfile profile)
                ? profile.PortraitPath
                : "Things/Pawn/Mechanoid/Sortie/Sortie_south";
            var choices = new List<MaidnoidDialogueChoice>
            {
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_SortieTrauma_Victory_Choice1"
                        .Translate(),
                    "MaidnoidAdventures_SortieTrauma_Victory_Reply1"
                        .Translate(),
                    MaidnoidDialogueTone.Warm),
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_SortieTrauma_Victory_Choice2"
                        .Translate(),
                    "MaidnoidAdventures_SortieTrauma_Victory_Reply2"
                        .Translate(),
                    MaidnoidDialogueTone.Direct),
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_SortieTrauma_Victory_Choice3"
                        .Translate(),
                    "MaidnoidAdventures_SortieTrauma_Victory_Reply3"
                        .Translate(),
                    MaidnoidDialogueTone.Neutral)
            };

            victoryDialogueOpen = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "MaidnoidAdventures_SortieTraumaVictory",
                    companion.def?.defName,
                    "MaidnoidAdventures_SortieTrauma_Victory_DialogueTitle"
                        .Translate(),
                    "MaidnoidAdventures_SortieTrauma_Victory_Intro"
                        .Translate(companion.LabelShortCap),
                    portrait,
                    choices,
                    delegate(int _)
                    {
                        victoryDialogueOpen = false;
                        victoryDialoguePending = false;
                        Resolve(true);
                    }));
        }

        private void DirectEchoesAtOverseer()
        {
            if (overseer?.Spawned != true || overseer.Map != pocketMap)
            {
                return;
            }

            IReadOnlyList<Pawn> pawns = pocketMap.mapPawns.AllPawnsSpawned;
            bool lineEchoAlive = pawns.Any(
                pawn => MaidnoidRecallEcho.IsEcho(pawn)
                    && !MaidnoidRecallEcho.IsCoreEcho(pawn)
                    && !pawn.Dead
                    && !pawn.Downed);
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn echo = pawns[index];
                if (!MaidnoidRecallEcho.IsEcho(echo)
                    || echo.Dead
                    || echo.Downed)
                {
                    continue;
                }

                MaidnoidRecallEcho.StripAbilities(echo);
                if (MaidnoidRecallEcho.IsCoreEcho(echo))
                {
                    if (lineEchoAlive)
                    {
                        Job wait = JobMaker.MakeJob(JobDefOf.Wait);
                        wait.expiryInterval = 90;
                        echo.jobs?.StartJob(
                            wait,
                            JobCondition.InterruptForced,
                            null,
                            false,
                            true);
                        continue;
                    }

                    MaidnoidRecallEcho.ReleaseCore(echo);
                    if (!coreEchoReleased)
                    {
                        coreEchoReleased = true;
                        Messages.Message(
                            "MaidnoidAdventures_SortieTrauma_CoreAwakens"
                                .Translate(),
                            new LookTargets(echo),
                            MessageTypeDefOf.ThreatBig,
                            false);
                    }
                }

                if (echo.stances?.FullBodyBusy == true)
                {
                    continue;
                }

                LocalTargetInfo current = echo.CurJob?.targetA
                    ?? LocalTargetInfo.Invalid;
                if (current.Thing == overseer
                    && (echo.CurJob.def == JobDefOf.Goto
                        || echo.CurJob.def == JobDefOf.AttackStatic))
                {
                    continue;
                }

                Verb verb = echo.TryGetAttackVerb(overseer, false);
                Job job;
                if (verb != null
                    && verb.CanHitTargetFrom(echo.Position, overseer))
                {
                    job = JobMaker.MakeJob(JobDefOf.AttackStatic, overseer);
                    job.maxNumStaticAttacks = 3;
                }
                else
                {
                    job = JobMaker.MakeJob(JobDefOf.Goto, overseer);
                    job.expiryInterval = 180;
                    job.locomotionUrgency = LocomotionUrgency.Jog;
                }

                echo.jobs?.StartJob(
                    job,
                    JobCondition.InterruptForced,
                    null,
                    false,
                    true);
            }
        }

        private bool AnyEchoLeft()
        {
            IReadOnlyList<Pawn> pawns = pocketMap?.mapPawns?.AllPawnsSpawned;
            if (pawns == null)
            {
                return false;
            }

            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (MaidnoidRecallEcho.IsEcho(pawn)
                    && !pawn.Dead
                    && !pawn.Downed
                    && !pawn.Destroyed)
                {
                    return true;
                }
            }

            return false;
        }

        private void SendLetter(bool victory)
        {
            string key = victory ? victoryLetterKey : defeatedLetterKey;
            if (key.NullOrEmpty())
            {
                return;
            }

            Pawn look = participants.FirstOrDefault(
                pawn => pawn?.Spawned == true);
            Find.LetterStack?.ReceiveLetter(
                (key + "_Label").Translate(),
                key.Translate(),
                victory
                    ? LetterDefOf.PositiveEvent
                    : LetterDefOf.NegativeEvent,
                look != null ? new LookTargets(look) : null);
        }

        private bool DestroyPocket(Map destination)
        {
            if (!MaidnoidMapValidity.Exists(pocketMap))
            {
                pocketMap = null;
                return true;
            }

            Map doomed = pocketMap;
            RemoveTemporarySupport(doomed);
            List<Pawn> stragglers = doomed.mapPawns.AllPawnsSpawned.ToList();
            for (int index = 0; index < stragglers.Count; index++)
            {
                Pawn pawn = stragglers[index];
                if (pawn?.Faction == Faction.OfPlayer)
                {
                    if (destination == null
                        || !MaidnoidRecallMissionUtility.MovePawn(
                            pawn,
                            destination,
                            returnCell))
                    {
                        Log.Error(
                            "[Maidnoid Adventures] Refused to destroy recall "
                            + "map because player pawn " + pawn
                            + " could not be returned safely.");
                        return false;
                    }

                    continue;
                }

                if (pawn != null && !pawn.Destroyed)
                {
                    pawn.Destroy(DestroyMode.Vanish);
                }
            }

            try
            {
                PocketMapUtility.DestroyPocketMap(doomed);
                pocketMap = null;
                return true;
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[Maidnoid Adventures] Failed to destroy recall map: "
                    + exception);
                return false;
            }
        }

        private void RemoveTemporarySupport(Map doomed)
        {
            if (temporarySupport == null)
            {
                return;
            }

            for (int index = temporarySupport.Count - 1; index >= 0; index--)
            {
                Pawn pawn = temporarySupport[index];
                if (pawn == null || pawn.Destroyed)
                {
                    continue;
                }

                // 솔티 능력이 만든 호출체는 원본 모드의 수명 제한을 가진 임시 전력이다.
                // 회상에서 꺼내 본진에 정착시키면 복제 보상이 되므로 귀환 직전에 소멸시킨다.
                if (pawn.MapHeld == doomed || pawn.Map == doomed)
                {
                    pawn.Destroy(DestroyMode.Vanish);
                }
            }

            temporarySupport.Clear();
        }
    }
}
