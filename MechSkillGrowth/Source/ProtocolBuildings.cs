using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MechSkillGrowth
{
    [DefOf]
    public static class MechSkillGrowthDefOf
    {
        public static ThingDef MSG_ProtocolChip;
        public static ThingDef MSG_ArchiteProtocolChip;
        public static ThingDef MSG_ProtocolCore;
        public static ThingDef MSG_ProtocolAssembler;
        public static ThingDef MSG_ProtocolDataBank;
        public static ThingDef MSG_ProtocolProcessor;
        public static JobDef MSG_AnalyzeProtocol;
        public static JobDef MSG_AssembleProtocolCore;
        public static JobDef MSG_InstallProtocolCore;

        static MechSkillGrowthDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechSkillGrowthDefOf));
        }
    }

    public sealed class Building_ProtocolAnalyzer : Building
    {
        public const int AnalysisDurationTicks = 30000;
        public const int AnalysisCooldownTicks = 300000;

        private Pawn analysisTarget;
        private float workDone;

        public Pawn AnalysisTarget => analysisTarget;
        public float ProgressPercent => Mathf.Clamp01(workDone / AnalysisDurationTicks);
        public bool Working => analysisTarget != null;
        public bool PowerOn => this.TryGetComp<CompPowerTrader>()?.PowerOn ?? true;

        public AcceptanceReport CanWorkNow(Pawn pawn)
        {
            if (pawn == null || pawn != analysisTarget || !MechSkillUtility.IsEligible(pawn))
            {
                return false;
            }

            if (!PowerOn)
            {
                return "NoPower".Translate().CapitalizeFirst();
            }

            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref analysisTarget, "analysisTarget");
            Scribe_Values.Look(ref workDone, "analysisWorkDone");
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            if (!Working)
            {
                var analyze = new Command_Action
                {
                    defaultLabel = "MechSkillGrowth_Analyzer_Start".Translate(),
                    defaultDesc = "MechSkillGrowth_Analyzer_StartDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Gizmos/InsertPawn", false)
                        ?? TexCommand.Install,
                    action = BeginTargeting
                };
                if (!PowerOn)
                {
                    analyze.Disable("NoPower".Translate().CapitalizeFirst());
                }
                yield return analyze;
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "MechSkillGrowth_Analyzer_Resume".Translate(),
                defaultDesc = "MechSkillGrowth_Analyzer_ResumeDesc".Translate(analysisTarget.LabelShortCap),
                icon = TexCommand.Install,
                action = IssueAnalysisJob
            };
            yield return new Command_Action
            {
                defaultLabel = "CommandCancel".Translate(),
                defaultDesc = "MechSkillGrowth_Analyzer_CancelDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                action = Cancel
            };
        }

        public override string GetInspectString()
        {
            string value = base.GetInspectString();
            if (analysisTarget != null)
            {
                value += (value.NullOrEmpty() ? string.Empty : "\n")
                    + "MechSkillGrowth_Analyzer_Inspect".Translate(
                        analysisTarget.LabelShortCap,
                        ProgressPercent.ToStringPercent());
            }
            return value;
        }

        public void DoWork(Pawn pawn, int delta)
        {
            if (!CanWorkNow(pawn).Accepted)
            {
                return;
            }

            workDone += Mathf.Max(1, delta);
            if (workDone < AnalysisDurationTicks)
            {
                return;
            }

            List<MechProtocolDef> pool = MechProtocolUtility.AnalysisPool(pawn).ToList();
            if (pool.Count == 0)
            {
                Messages.Message("MechSkillGrowth_Analyzer_NoResult".Translate(), pawn,
                    MessageTypeDefOf.RejectInput, historical: false);
                Cancel();
                return;
            }

            MechProtocolDef result = pool.RandomElement();
            var chip = (Thing_ProtocolChip)ThingMaker.MakeThing(MechSkillGrowthDefOf.MSG_ProtocolChip);
            chip.Initialize(result);
            GenPlace.TryPlaceThing(chip, InteractionCell, Map, ThingPlaceMode.Near);
            MechSkillUtility.Progress(pawn)?.NotifyAnalyzed(AnalysisCooldownTicks);
            Messages.Message("MechSkillGrowth_Analyzer_Complete".Translate(result.LabelCap), chip,
                MessageTypeDefOf.PositiveEvent, historical: false);
            SoundDefOf.GeneAssembler_Complete.PlayOneShot(SoundInfo.InMap(this));
            analysisTarget = null;
            workDone = 0f;
        }

        private void BeginTargeting()
        {
            var parameters = new TargetingParameters
            {
                canTargetPawns = true,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target => target.Thing is Pawn pawn
                    && MechSkillUtility.IsEligible(pawn)
                    && MechSkillUtility.Progress(pawn)?.CanAnalyzeNow == true
            };

            Find.Targeter.BeginTargeting(
                parameters,
                chosen => StartAnalysis(chosen.Thing as Pawn),
                null, null, null, null,
                TexCommand.Install,
                playSoundOnAction: true,
                null, null);
        }

        private void StartAnalysis(Pawn pawn)
        {
            if (pawn == null || !Spawned || Working)
            {
                return;
            }

            Comp_MechSkillProgress progress = MechSkillUtility.Progress(pawn);
            if (progress == null || !progress.CanAnalyzeNow)
            {
                int remaining = Mathf.Max(0, (progress?.NextProtocolAnalysisTick ?? 0) - Find.TickManager.TicksGame);
                Messages.Message("MechSkillGrowth_Analyzer_Cooldown".Translate(remaining.ToStringTicksToPeriod()),
                    pawn, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            analysisTarget = pawn;
            workDone = 0f;
            IssueAnalysisJob();
        }

        private void IssueAnalysisJob()
        {
            if (analysisTarget == null || !analysisTarget.Spawned || analysisTarget.Map != Map)
            {
                Messages.Message("MechSkillGrowth_Analyzer_TargetUnavailable".Translate(), this,
                    MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            Job job = JobMaker.MakeJob(MechSkillGrowthDefOf.MSG_AnalyzeProtocol, this);
            analysisTarget.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        private void Cancel()
        {
            analysisTarget = null;
            workDone = 0f;
        }
    }

    public sealed class Building_ProtocolAssembler : Building
    {
        private const int BaseComplexity = 6;
        private const float WorkPerComplexity = 2500f;

        private List<MechProtocolDef> protocols = new List<MechProtocolDef>();
        private float workDone;
        private float totalWorkRequired;

        public bool Working => !protocols.NullOrEmpty();
        public float ProgressPercent => totalWorkRequired <= 0f ? 0f : Mathf.Clamp01(workDone / totalWorkRequired);
        public bool PowerOn => this.TryGetComp<CompPowerTrader>()?.PowerOn ?? true;
        public IReadOnlyList<MechProtocolDef> SelectedProtocols => protocols;

        public List<Thing> ConnectedFacilities =>
            this.TryGetComp<CompAffectedByFacilities>()?.LinkedFacilitiesListForReading
            ?? new List<Thing>();

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref protocols, "protocols", LookMode.Def);
            Scribe_Values.Look(ref workDone, "workDone");
            Scribe_Values.Look(ref totalWorkRequired, "totalWorkRequired");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                protocols ??= new List<MechProtocolDef>();
                protocols = protocols.Where(protocol => protocol != null).Distinct().ToList();
                if (Working && totalWorkRequired <= 0f)
                {
                    totalWorkRequired = Mathf.Max(1, MechProtocolUtility.Complexity(protocols)) * WorkPerComplexity;
                }
            }
        }

        public IEnumerable<Thing_ProtocolChip> AvailableChips(bool poweredOnly = true)
        {
            var seen = new HashSet<int>();
            foreach (Thing thing in AvailableStoredThings(poweredOnly))
            {
                if (thing is Thing_ProtocolChip chip && seen.Add(chip.thingIDNumber))
                {
                    yield return chip;
                }
            }
        }

        public int AvailableArchiteCapsules(bool poweredOnly = true)
        {
            return AvailableStoredThings(poweredOnly)
                .Where(thing => thing.def == ThingDefOf.ArchiteCapsule)
                .Sum(thing => thing.stackCount);
        }

        public IEnumerable<MechProtocolDef> AvailableProtocols(bool poweredOnly = true)
        {
            return AvailableChips(poweredOnly)
                .Select(chip => chip.Protocol)
                .Where(protocol => protocol != null)
                .Distinct();
        }

        public int MaxComplexity()
        {
            int result = BaseComplexity;
            foreach (Thing facility in ConnectedFacilities)
            {
                if (facility?.def != MechSkillGrowthDefOf.MSG_ProtocolProcessor)
                {
                    continue;
                }

                CompPowerTrader power = facility.TryGetComp<CompPowerTrader>();
                if (power == null || power.PowerOn)
                {
                    result += 2;
                }
            }
            return result;
        }

        public AcceptanceReport CanBeWorkedOnNow
        {
            get
            {
                if (!Working)
                {
                    return false;
                }
                if (!PowerOn)
                {
                    return "NoPower".Translate().CapitalizeFirst();
                }
                if (MechProtocolUtility.Complexity(protocols) > MaxComplexity())
                {
                    return "MechSkillGrowth_Assembler_InsufficientComplexity".Translate();
                }

                HashSet<MechProtocolDef> available = AvailableProtocols().ToHashSet();
                if (protocols.Any(protocol => !available.Contains(protocol)))
                {
                    return "MechSkillGrowth_Assembler_MissingChip".Translate();
                }
                int architeCost = MechProtocolUtility.ArchiteCost(protocols);
                int availableCapsules = AvailableArchiteCapsules();
                if (architeCost > availableCapsules)
                {
                    return "MechSkillGrowth_Assembler_MissingArchiteCapsules".Translate(
                        architeCost, availableCapsules);
                }
                return true;
            }
        }

        public AcceptanceReport Start(IEnumerable<MechProtocolDef> values)
        {
            List<MechProtocolDef> selected = values?
                .Where(protocol => protocol != null)
                .Distinct()
                .ToList() ?? new List<MechProtocolDef>();
            if (selected.Count == 0)
            {
                return "MechSkillGrowth_Protocol_Empty".Translate();
            }
            if (selected.Any(protocol => !AvailableProtocols().Contains(protocol)))
            {
                return "MechSkillGrowth_Assembler_MissingChip".Translate();
            }
            if (selected.Where(protocol => !protocol.exclusionTag.NullOrEmpty())
                .GroupBy(protocol => protocol.exclusionTag).Any(group => group.Count() > 1))
            {
                return "MechSkillGrowth_Protocol_Conflict".Translate();
            }
            int complexity = MechProtocolUtility.Complexity(selected);
            if (complexity > MaxComplexity())
            {
                return "MechSkillGrowth_Assembler_TooComplex".Translate(complexity, MaxComplexity());
            }
            int architeCost = MechProtocolUtility.ArchiteCost(selected);
            int availableCapsules = AvailableArchiteCapsules();
            if (architeCost > availableCapsules)
            {
                return "MechSkillGrowth_Assembler_MissingArchiteCapsules".Translate(
                    architeCost, availableCapsules);
            }

            protocols = selected;
            workDone = 0f;
            totalWorkRequired = Mathf.Max(1, complexity) * WorkPerComplexity;
            return true;
        }

        public void DoWork(float amount)
        {
            if (!CanBeWorkedOnNow.Accepted)
            {
                return;
            }

            workDone += Mathf.Max(0f, amount);
            if (workDone >= totalWorkRequired)
            {
                Finish();
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            if (!Working)
            {
                var configure = new Command_Action
                {
                    defaultLabel = "MechSkillGrowth_Assembler_Configure".Translate(),
                    defaultDesc = "MechSkillGrowth_Assembler_ConfigureDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Gizmos/RecombineGenes", false) ?? TexCommand.Install,
                    action = () => Find.WindowStack.Add(new Dialog_ProtocolAssembler(this))
                };
                if (!AvailableProtocols().Any())
                {
                    configure.Disable("MechSkillGrowth_Assembler_NoChips".Translate());
                }
                yield return configure;
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "CommandCancel".Translate(),
                defaultDesc = "MechSkillGrowth_Assembler_CancelDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                action = Reset
            };
        }

        public override string GetInspectString()
        {
            string value = base.GetInspectString();
            value += (value.NullOrEmpty() ? string.Empty : "\n")
                + "MechSkillGrowth_Assembler_Capacity".Translate(MaxComplexity());
            if (Working)
            {
                value += "\n" + "MechSkillGrowth_Assembler_Inspect".Translate(
                    protocols.Select(protocol => protocol.LabelCap.ToString()).ToCommaList(),
                    ProgressPercent.ToStringPercent());
                int architeCost = MechProtocolUtility.ArchiteCost(protocols);
                if (architeCost > 0)
                {
                    value += "\n" + "MechSkillGrowth_Assembler_ArchiteInspect".Translate(
                        architeCost, AvailableArchiteCapsules());
                }
            }
            return value;
        }

        private void Finish()
        {
            int architeCost = MechProtocolUtility.ArchiteCost(protocols);
            if (!TryConsumeArchiteCapsules(architeCost))
            {
                return;
            }

            var core = (Thing_ProtocolCore)ThingMaker.MakeThing(MechSkillGrowthDefOf.MSG_ProtocolCore);
            core.Initialize(protocols);
            GenPlace.TryPlaceThing(core, InteractionCell, Map, ThingPlaceMode.Near);
            Messages.Message("MechSkillGrowth_Assembler_Complete".Translate(), core,
                MessageTypeDefOf.PositiveEvent, historical: false);
            SoundDefOf.GeneAssembler_Complete.PlayOneShot(SoundInfo.InMap(this));
            Reset();
        }

        private void Reset()
        {
            protocols = new List<MechProtocolDef>();
            workDone = 0f;
            totalWorkRequired = 0f;
        }

        private IEnumerable<Thing> AvailableStoredThings(bool poweredOnly)
        {
            var seen = new HashSet<int>();
            foreach (Thing facility in ConnectedFacilities)
            {
                if (facility?.def != MechSkillGrowthDefOf.MSG_ProtocolDataBank
                    || !(facility is Building_Storage storage))
                {
                    continue;
                }

                CompPowerTrader power = facility.TryGetComp<CompPowerTrader>();
                if (poweredOnly && power != null && !power.PowerOn)
                {
                    continue;
                }

                foreach (IntVec3 cell in storage.AllSlotCells())
                {
                    foreach (Thing thing in cell.GetThingList(Map))
                    {
                        if (seen.Add(thing.thingIDNumber))
                        {
                            yield return thing;
                        }
                    }
                }
            }
        }

        private bool TryConsumeArchiteCapsules(int count)
        {
            if (count <= 0)
            {
                return true;
            }

            List<Thing> stacks = AvailableStoredThings(poweredOnly: true)
                .Where(thing => thing.def == ThingDefOf.ArchiteCapsule)
                .ToList();
            if (stacks.Sum(thing => thing.stackCount) < count)
            {
                return false;
            }

            int remaining = count;
            foreach (Thing stack in stacks)
            {
                int taken = Mathf.Min(remaining, stack.stackCount);
                Thing consumed = stack.SplitOff(taken);
                consumed.Destroy(DestroyMode.Vanish);
                remaining -= taken;
                if (remaining <= 0)
                {
                    break;
                }
            }
            return true;
        }
    }

    public sealed class WorkGiver_AssembleProtocolCore : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(MechSkillGrowthDefOf.MSG_ProtocolAssembler);

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            return t is Building_ProtocolAssembler assembler
                && assembler.CanBeWorkedOnNow.Accepted
                && pawn.CanReserve(t, 1, -1, null, forced)
                && pawn.CanReserveSittableOrSpot(t.InteractionCell, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            return JobMaker.MakeJob(MechSkillGrowthDefOf.MSG_AssembleProtocolCore, t, 1200,
                checkOverrideOnExpiry: true);
        }
    }
}
