using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidWorks
{
    // Each maid's signature talent. Passive talents are stat factors read from the race def;
    // routine talents are restricted work givers; timed talents are abilities. No Harmony.

    public enum MaidTalentCondition { Carrying, Night, Job, Always, CarryingCorpse, CarryingDownedPawn }

    public sealed class MaidStatFactor
    {
        public MaidTalentCondition condition;
        public StatDef stat;
        public float factor = 1f;
        public List<JobDef> jobs;
    }

    public sealed class MaidTalentExtension : DefModExtension
    {
        public List<MaidStatFactor> statFactors;
        public int nightStartHour = 22;
        public int nightEndHour = 6;

        public bool Applies(Pawn pawn, MaidStatFactor f)
        {
            switch (f.condition)
            {
                case MaidTalentCondition.Carrying:
                    return pawn.carryTracker?.CarriedThing != null;
                case MaidTalentCondition.Night:
                    if (!pawn.Spawned) return false;
                    int hour = GenLocalDate.HourOfDay(pawn);
                    return nightStartHour > nightEndHour
                        ? hour >= nightStartHour || hour < nightEndHour
                        : hour >= nightStartHour && hour < nightEndHour;
                case MaidTalentCondition.Job:
                    JobDef job = pawn.CurJobDef;
                    return job != null && f.jobs != null && f.jobs.Contains(job);
                case MaidTalentCondition.Always:
                    return true;
                case MaidTalentCondition.CarryingCorpse:
                    return pawn.carryTracker?.CarriedThing is Corpse;
                case MaidTalentCondition.CarryingDownedPawn:
                    return pawn.carryTracker?.CarriedThing is Pawn carried && carried.Downed;
            }
            return false;
        }
    }

    // Added to MoveSpeed, CleaningSpeed, ConstructionSpeed and CookSpeed by patch. Only pawns whose race
    // carries a MaidTalentExtension pay more than one null check.
    public sealed class StatPart_MaidTalent : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            if (!(req.Thing is Pawn pawn) || pawn.def.modExtensions == null) return;
            var ext = pawn.def.GetModExtension<MaidTalentExtension>();
            if (ext?.statFactors == null) return;
            for (int i = 0; i < ext.statFactors.Count; i++)
            {
                MaidStatFactor f = ext.statFactors[i];
                if (f.stat == parentStat && ext.Applies(pawn, f)) val *= f.factor;
            }
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (!(req.Thing is Pawn pawn) || pawn.def.modExtensions == null) return null;
            var ext = pawn.def.GetModExtension<MaidTalentExtension>();
            if (ext?.statFactors == null) return null;
            StringBuilder text = null;
            for (int i = 0; i < ext.statFactors.Count; i++)
            {
                MaidStatFactor f = ext.statFactors[i];
                if (f.stat != parentStat || !ext.Applies(pawn, f)) continue;
                text ??= new StringBuilder();
                if (text.Length > 0) text.AppendLine();
                text.Append(("MW_TalentCondition_" + f.condition).Translate() + ": x" + f.factor.ToStringPercent());
            }
            return text?.ToString();
        }
    }

    public sealed class MaidWorkGiverExtension : DefModExtension
    {
        public List<ThingDef> pawns;

        public static bool Allows(Def def, Pawn pawn)
        {
            var ext = def?.GetModExtension<MaidWorkGiverExtension>();
            return ext?.pawns != null && pawn != null && ext.pawns.Contains(pawn.def);
        }
    }

    // Exclusive bills: the recipe names the hidden MW_MaidSpecialty work type, so vanilla
    // DoBill givers skip it, and this giver only runs for the maids listed on its def.
    public sealed class WorkGiver_MaidSpecialtyBill : WorkGiver_DoBill
    {
        public override bool ShouldSkip(Pawn pawn, bool forced = false)
            => !MaidWorkGiverExtension.Allows(def, pawn) || base.ShouldSkip(pawn, forced);
    }

    // Nephra's mending keeps the garment: it is returned to full hit points instead of consumed.
    public sealed class RecipeWorker_MendApparel : RecipeWorker
    {
        public override void ConsumeIngredient(Thing ingredient, RecipeDef recipe, Map map)
        {
            if (ingredient is Apparel && ingredient.def.useHitPoints && !ingredient.Destroyed)
            {
                ingredient.HitPoints = ingredient.MaxHitPoints;
                return;
            }
            base.ConsumeIngredient(ingredient, recipe, map);
        }
    }

    public static class MaidTalentTuning
    {
        public const int GroomDurationTicks = 180000;
        public const int GroomRefreshMarginTicks = 60000;
        public const int GroomWorkTicks = 360;
    }

    // Lunette's bed grooming. One owner per map; keyed by thing id so minifying a bed keeps it.
    public sealed class MapComponent_MaidBedding : MapComponent
    {
        private Dictionary<int, int> groomedUntil = new Dictionary<int, int>();
        private List<int> keys;
        private List<int> values;

        public MapComponent_MaidBedding(Map map) : base(map) { }

        public static MapComponent_MaidBedding Get(Map map) => map?.GetComponent<MapComponent_MaidBedding>();

        public int TicksLeft(Thing bed)
            => groomedUntil.TryGetValue(bed.thingIDNumber, out int until) ? Mathf.Max(0, until - Find.TickManager.TicksGame) : 0;

        public bool IsGroomed(Thing bed) => TicksLeft(bed) > 0;

        public bool NeedsGrooming(Thing bed) => TicksLeft(bed) < MaidTalentTuning.GroomRefreshMarginTicks;

        public void Groom(Thing bed) => groomedUntil[bed.thingIDNumber] = Find.TickManager.TicksGame + MaidTalentTuning.GroomDurationTicks;

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                int now = Find.TickManager.TicksGame;
                var expired = new List<int>();
                foreach (var pair in groomedUntil) if (pair.Value <= now) expired.Add(pair.Key);
                for (int i = 0; i < expired.Count; i++) groomedUntil.Remove(expired[i]);
            }
            Scribe_Collections.Look(ref groomedUntil, "mwGroomedUntil", LookMode.Value, LookMode.Value, ref keys, ref values);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && groomedUntil == null) groomedUntil = new Dictionary<int, int>();
        }
    }

    public sealed class StatPart_GroomedBed : StatPart
    {
        public float offset = 0.1f;

        public override void TransformValue(StatRequest req, ref float val)
        {
            if (req.Thing is Building_Bed bed && bed.Spawned && MapComponent_MaidBedding.Get(bed.Map)?.IsGroomed(bed) == true)
                val += offset;
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (!(req.Thing is Building_Bed bed) || !bed.Spawned) return null;
            var comp = MapComponent_MaidBedding.Get(bed.Map);
            if (comp == null || !comp.IsGroomed(bed)) return null;
            return "MW_GroomedBedStat".Translate(comp.TicksLeft(bed).ToStringTicksToPeriod()) + ": +" + offset.ToString("0.##");
        }
    }

    public sealed class WorkGiver_TendBedding : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.Bed);

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
            => !MaidWorkGiverExtension.Allows(def, pawn) || MapComponent_MaidBedding.Get(pawn.Map) == null;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_Bed bed) || bed.Faction != pawn.Faction || bed.AnyOccupants || bed.IsBurning() || bed.IsForbidden(pawn))
                return false;
            if (!forced && !MapComponent_MaidBedding.Get(pawn.Map).NeedsGrooming(bed)) return false;
            return pawn.CanReserve(bed, 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
            => JobMaker.MakeJob(MaidTalentDefOf.MW_TendBedding, t);
    }

    public sealed class JobDriver_TendBedding : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => job.targetA.Thing is Building_Bed bed && bed.AnyOccupants);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil work = Toils_General.Wait(MaidTalentTuning.GroomWorkTicks, TargetIndex.A);
            work.WithProgressBarToilDelay(TargetIndex.A);
            work.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            yield return work;
            yield return Toils_General.Do(() => MapComponent_MaidBedding.Get(pawn.Map)?.Groom(job.targetA.Thing));
        }
    }

    // Rose's small talk: an hourly check that cheers the lowest-mood colonist in sight.
    public sealed class CompProperties_MaidCompanion : CompProperties
    {
        public ThoughtDef thought;
        public int checkIntervalTicks = 2500;
        public int cooldownTicks = 15000;
        public float radius = 9f;

        public CompProperties_MaidCompanion() { compClass = typeof(CompMaidCompanion); }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (thought == null) yield return "Companion talent needs a thought.";
        }
    }

    public sealed class CompMaidCompanion : ThingComp
    {
        private int nextChatTick;

        private CompProperties_MaidCompanion Props => (CompProperties_MaidCompanion)props;

        public override void CompTickInterval(int delta)
        {
            base.CompTickInterval(delta);
            if (parent.IsHashIntervalTick(Props.checkIntervalTicks, delta)) TryChat();
        }

        private void TryChat()
        {
            if (!(parent is Pawn maid) || !maid.Spawned || maid.Downed || maid.Drafted || maid.Faction != Faction.OfPlayer) return;
            if (Find.TickManager.TicksGame < nextChatTick) return;
            JobDef job = maid.CurJobDef;
            if (job == JobDefOf.SelfShutdown || job == JobDefOf.MechCharge) return;

            Pawn best = null;
            float bestMood = float.MaxValue;
            IReadOnlyList<Pawn> colonists = maid.Map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn p = colonists[i];
                if (p.Downed || p.InMentalState || p.needs?.mood == null || !RestUtility.Awake(p)) continue;
                if (!p.Position.InHorDistOf(maid.Position, Props.radius) || !GenSight.LineOfSight(maid.Position, p.Position, maid.Map)) continue;
                if (p.needs.mood.thoughts.memories.GetFirstMemoryOfDef(Props.thought) != null) continue;
                float mood = p.needs.mood.CurLevelPercentage;
                if (mood < bestMood) { best = p; bestMood = mood; }
            }
            if (best == null) return;

            best.needs.mood.thoughts.memories.TryGainMemory(Props.thought, maid);
            MoteMaker.ThrowText(maid.DrawPos, maid.Map, "MW_CompanionChatMote".Translate(best.LabelShort), 3f);
            nextChatTick = Find.TickManager.TicksGame + Props.cooldownTicks;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref nextChatTick, "mwNextCompanionChatTick", 0);
        }
    }

    // Cordelia's supply point: the player picks one storage, and a dedicated hauling giver fills it first.
    public sealed class CompProperties_MaidRestock : CompProperties
    {
        public CompProperties_MaidRestock() { compClass = typeof(CompMaidRestock); }
    }

    public sealed class CompMaidRestock : ThingComp
    {
        private IntVec3 restockCell = IntVec3.Invalid;
        private Map restockMap;

        public SlotGroup TargetGroup
        {
            get
            {
                Map map = (parent as Pawn)?.Map;
                if (map == null || map != restockMap || !restockCell.IsValid || !restockCell.InBounds(map)) return null;
                return restockCell.GetSlotGroup(map);
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (!(parent is Pawn maid) || maid.Faction != Faction.OfPlayer || !maid.Spawned) yield break;
            Map map = maid.Map;
            yield return new Command_Target
            {
                defaultLabel = "MW_RestockSet".Translate(),
                defaultDesc = "MW_RestockSetDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/MaidnoidWorks/Talents/RestockSupply", false) ?? BaseContent.BadTex,
                targetingParams = new TargetingParameters
                {
                    canTargetLocations = true,
                    canTargetPawns = false,
                    canTargetItems = false,
                    canTargetBuildings = true,
                    validator = t => t.Cell.InBounds(map) && t.Cell.GetSlotGroup(map) != null
                },
                action = target =>
                {
                    restockCell = target.Cell;
                    restockMap = map;
                }
            };
            if (TargetGroup != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "MW_RestockClear".Translate(),
                    defaultDesc = "MW_RestockClearDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", false) ?? BaseContent.BadTex,
                    action = () => { restockCell = IntVec3.Invalid; restockMap = null; }
                };
            }
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            SlotGroup group = TargetGroup;
            if (group != null) GenDraw.DrawFieldEdges(group.CellsList, new Color(0.55f, 0.85f, 1f));
        }

        public override string CompInspectStringExtra()
        {
            SlotGroup group = TargetGroup;
            return group == null ? null : "MW_RestockTarget".Translate(group.parent.SlotYielderLabel()).ToString();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref restockCell, "mwRestockCell", IntVec3.Invalid);
            Scribe_References.Look(ref restockMap, "mwRestockMap");
        }
    }

    public sealed class WorkGiver_MaidRestock : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

        private static SlotGroup Group(Pawn pawn) => pawn.GetComp<CompMaidRestock>()?.TargetGroup;

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
            => !MaidWorkGiverExtension.Allows(def, pawn) || Group(pawn) == null;

        // Pulls only from unstored items or storage of equal or lower priority, so vanilla
        // haulers never move the same item back out of the supply point.
        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            SlotGroup group = Group(pawn);
            if (group == null) yield break;
            StoragePriority target = group.Settings.Priority;
            List<Thing> things = pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (!t.Spawned || !group.Settings.AllowedToAccept(t)) continue;
                SlotGroup current = t.GetSlotGroup();
                if (current == group || (current != null && current.Settings.Priority > target)) continue;
                yield return t;
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            SlotGroup group = Group(pawn);
            if (group == null || t.IsForbidden(pawn) || t.GetSlotGroup() == group) return false;
            if (!HaulAIUtility.PawnCanAutomaticallyHaulFast(pawn, t, forced)) return false;
            return StoreUtility.TryFindBestBetterStoreCellForIn(t, pawn, pawn.Map, StoragePriority.Unstored, pawn.Faction, group, out _);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            SlotGroup group = Group(pawn);
            if (group == null || !StoreUtility.TryFindBestBetterStoreCellForIn(t, pawn, pawn.Map, StoragePriority.Unstored, pawn.Faction, group, out IntVec3 cell))
                return null;
            return HaulAIUtility.HaulToCellStorageJob(pawn, t, cell, false);
        }
    }

    // Lucia's bedside care: only a patient lying in bed can be treated.
    public sealed class CompProperties_AbilityBedsideCare : CompProperties_AbilityGiveHediff
    {
        public CompProperties_AbilityBedsideCare() { compClass = typeof(CompAbilityEffect_BedsideCare); }
    }

    public sealed class CompAbilityEffect_BedsideCare : CompAbilityEffect_GiveHediff
    {
        private bool IsPatient(LocalTargetInfo target)
        {
            Pawn p = target.Pawn;
            return p != null && p.Spawned && p.RaceProps.IsFlesh && p.InBed() && !p.HostileTo(parent.pawn);
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!IsPatient(target))
            {
                if (throwMessages)
                    Messages.Message("MW_BedsideCareInvalid".Translate(), target.Pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
            => IsPatient(target) && base.CanApplyOn(target, dest);
    }

    [DefOf]
    public static class MaidTalentDefOf
    {
        public static JobDef MW_TendBedding;

        static MaidTalentDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(MaidTalentDefOf)); }
    }
}
