using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace HaremBed
{
    public class CompProperties_HaremBed : CompProperties
    {
        public CompProperties_HaremBed() { compClass = typeof(Comp_HaremBed); }
    }

    // 침대를 '하렘침대'로 지정하는 컴포넌트 + 기즈모 토글.
    public class Comp_HaremBed : ThingComp
    {
        public bool isHaremBed;
        private Pawn primaryOwner;
        private bool clearingAssignments;

        private Building_Bed Bed => parent as Building_Bed;
        public Pawn PrimaryOwner
        {
            get
            {
                EnsurePrimaryOwner();
                return primaryOwner;
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref isHaremBed, "haremBed_isHaremBed", false);
            Scribe_References.Look(ref primaryOwner, "haremBed_primaryOwner");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                EnsurePrimaryOwner();
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Building_Bed bed = Bed;
            if (bed == null || bed.Faction != Faction.OfPlayer) yield break;
            if (bed.def.building == null || !bed.def.building.bed_humanlike) yield break;
            if (bed.SleepingSlotsCount < 2) yield break;
            if (bed.Medical) yield break;

            yield return new Command_Toggle
            {
                defaultLabel = "HaremBed_ToggleLabel".Translate(),
                defaultDesc = "HaremBed_ToggleDesc".Translate(HaremBedUtil.ConfiguredCapacity),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/HaremBed", true),
                isActive = () => isHaremBed,
                toggleAction = delegate
                {
                    if (isHaremBed) DisableAndTrimAssignments();
                    else Enable();
                    bed.Map?.GetComponent<BedGroupManager>()?.SetDirty();
                }
            };
        }

        public AcceptanceReport CanAssignPawn(Pawn pawn)
        {
            Building_Bed bed = Bed;
            if (bed == null || pawn == null || !isHaremBed)
                return AcceptanceReport.WasAccepted;
            if (bed.IsOwner(pawn))
                return AcceptanceReport.WasAccepted;
            if (bed.OwnersForReading.Count >= HaremBedUtil.ConfiguredCapacity)
                return "HaremBed_AssignmentFull".Translate(HaremBedUtil.ConfiguredCapacity);

            Pawn anchor = PrimaryOwner;
            if (anchor == null)
                return AcceptanceReport.WasAccepted;
            if (!LovePartnerRelationUtility.LovePartnerRelationExists(anchor, pawn))
                return "HaremBed_AssignmentNotLover".Translate(anchor.Named("PRIMARY"));
            return AcceptanceReport.WasAccepted;
        }

        public void NotifyOwnerAdded(Pawn pawn)
        {
            if (!isHaremBed || pawn == null) return;
            EnsurePrimaryOwner();
            if (primaryOwner == null) primaryOwner = pawn;
        }

        public void NotifyOwnerRemoved(Pawn pawn)
        {
            if (clearingAssignments || pawn == null || pawn != primaryOwner) return;

            primaryOwner = null;
            Building_Bed bed = Bed;
            if (!isHaremBed || bed == null || bed.OwnersForReading.Count == 0) return;

            clearingAssignments = true;
            try
            {
                var remaining = new List<Pawn>(bed.OwnersForReading);
                for (int i = remaining.Count - 1; i >= 0; i--)
                    remaining[i]?.ownership?.UnclaimBed();
            }
            finally
            {
                clearingAssignments = false;
            }

            if (bed.Spawned)
                Messages.Message("HaremBed_PrimaryRemoved".Translate(),
                    bed, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        public void ReconcileLoveAssignments()
        {
            Building_Bed bed = Bed;
            if (!isHaremBed || bed == null || clearingAssignments) return;
            Pawn anchor = PrimaryOwner;
            if (anchor == null) return;

            var owners = new List<Pawn>(bed.OwnersForReading);
            clearingAssignments = true;
            try
            {
                for (int i = owners.Count - 1; i >= 0; i--)
                {
                    Pawn owner = owners[i];
                    if (owner != null && owner != anchor
                        && !LovePartnerRelationUtility.LovePartnerRelationExists(anchor, owner))
                        owner.ownership?.UnclaimBed();
                }
            }
            finally
            {
                clearingAssignments = false;
            }
        }

        private void Enable()
        {
            HaremBedUtil.ForgetPhysicalSlots(Bed);
            isHaremBed = true;
            primaryOwner = null;
            EnsurePrimaryOwner();

            Building_Bed bed = Bed;
            if (primaryOwner == null || bed == null) return;
            var owners = new List<Pawn>(bed.OwnersForReading);
            for (int i = owners.Count - 1; i >= 0; i--)
            {
                Pawn owner = owners[i];
                if (owner != primaryOwner
                    && !LovePartnerRelationUtility.LovePartnerRelationExists(primaryOwner, owner))
                    owner.ownership?.UnclaimBed();
            }
        }

        private void DisableAndTrimAssignments()
        {
            Building_Bed bed = Bed;
            HaremBedUtil.ForgetPhysicalSlots(bed);
            isHaremBed = false;
            primaryOwner = null;
            if (bed == null) return;

            for (int i = bed.OwnersForReading.Count - 1; i >= bed.SleepingSlotsCount; i--)
            {
                Pawn formerOwner = bed.OwnersForReading[i];
                formerOwner?.ownership?.UnclaimBed();
                if (formerOwner?.jobs == null) continue;
                // Native Lovin/lying-down continuations may already have queued this bed.
                // An overflow owner no longer has a valid slot after disabling the pile.
                if (IsSleepAt(formerOwner.CurJob, bed))
                    formerOwner.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
                formerOwner.jobs.jobQueue.RemoveAll(formerOwner, queued => IsSleepAt(queued, bed));
            }
        }

        private static bool IsSleepAt(Job job, Building_Bed bed)
        {
            return job != null && ((job.targetA.Thing == bed
                    && (job.def == JobDefOf.LayDown || job.def == HaremBedDefOf.HaremBed_JoinPile))
                || (job.targetB.Thing == bed && job.def == HaremBedDefOf.HaremBed_GroupLovinParticipant));
        }

        private void EnsurePrimaryOwner()
        {
            Building_Bed bed = Bed;
            if (!isHaremBed || bed == null)
            {
                primaryOwner = null;
                return;
            }
            if (primaryOwner != null && bed.OwnersForReading.Contains(primaryOwner)) return;
            primaryOwner = bed.OwnersForReading.Count > 0 ? bed.OwnersForReading[0] : null;
        }

        public static bool IsHaremBed(Building_Bed bed)
        {
            if (bed == null || bed.Medical || bed.SleepingSlotsCount < 2) return false;
            Comp_HaremBed comp = bed.GetComp<Comp_HaremBed>();
            return comp != null && comp.isHaremBed;
        }
    }
}
