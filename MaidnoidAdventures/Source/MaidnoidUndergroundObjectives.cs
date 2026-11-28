using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    public sealed class MaidnoidArchiveHatch : AncientHatch
    {
        private const float ArchiveHackDefence = 6000f;

        public string objectiveSitePartDefName;

        protected override IEnumerable<GenStepWithParams> GetExtraGenSteps()
        {
            foreach (GenStepWithParams step in base.GetExtraGenSteps())
            {
                yield return step;
            }

            GenStepDef objectiveStep =
                DefDatabase<GenStepDef>.GetNamedSilentFail(
                    "MaidnoidAdventures_UndergroundObjectiveCrate");
            if (objectiveStep != null)
            {
                yield return new GenStepWithParams(
                    objectiveStep,
                    default(GenStepParams));
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref objectiveSitePartDefName,
                "objectiveSitePartDefName");

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                MigrateLegacyHackDefence();
            }
        }

        private void MigrateLegacyHackDefence()
        {
            CompHackable hackable = this.TryGetComp<CompHackable>();
            if (hackable == null || hackable.defence <= ArchiveHackDefence)
            {
                return;
            }

            // CompHackable saves defence per instance, so an XML-only reduction would
            // leave already generated 200-point hatches unchanged. Preserve their raw
            // progress, lower only the old defence, and finish immediately when the
            // saved progress has already crossed the new 100-point threshold.
            float savedProgress = hackable.ProgressPercent * hackable.defence;
            hackable.defence = ArchiveHackDefence;
            if (!hackable.IsHacked && savedProgress >= ArchiveHackDefence)
            {
                hackable.Hack(0f, null, true);
            }
        }
    }

    public sealed class GenStep_MaidnoidUndergroundEntrance : GenStep
    {
        public ThingDef entranceDef;
        public string objectiveSitePartDefName;

        public override int SeedPart => 718242031;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (map == null || entranceDef == null)
            {
                return;
            }

            if (map.listerThings.ThingsOfDef(entranceDef).Count > 0)
            {
                return;
            }

            IntVec3 cell = CellFinder.FindNoWipeSpawnLocNear(
                map.Center,
                map,
                entranceDef,
                Rot4.North,
                40);
            if (!cell.IsValid)
            {
                Log.Error(
                    "[Maidnoid Adventures] Could not place underground "
                    + "archive entrance on "
                    + map.Parent);
                return;
            }

            var hatch = ThingMaker.MakeThing(entranceDef)
                as MaidnoidArchiveHatch;
            if (hatch == null)
            {
                Log.Error(
                    "[Maidnoid Adventures] Underground archive entrance "
                    + "Def does not create MaidnoidArchiveHatch.");
                return;
            }

            hatch.objectiveSitePartDefName = objectiveSitePartDefName;
            GenSpawn.Spawn(
                hatch,
                cell,
                map,
                Rot4.North,
                WipeMode.Vanish);
        }
    }

    public sealed class GenStep_MaidnoidUndergroundObjectiveCrate : GenStep
    {
        public ThingDef crateDef;

        public override int SeedPart => 194782612;

        public override void Generate(Map map, GenStepParams parms)
        {
            var hatch = PocketMapUtility.currentlyGeneratingPortal
                as MaidnoidArchiveHatch;
            Site site = hatch?.Map?.Parent as Site;
            if (map == null || hatch == null || site == null || crateDef == null)
            {
                return;
            }

            SitePart objectivePart = site.parts.FirstOrDefault(part =>
                part?.def?.defName == hatch.objectiveSitePartDefName);
            if (objectivePart?.things == null
                || objectivePart.things.Count == 0)
            {
                Log.Error(
                    "[Maidnoid Adventures] Underground archive site "
                    + "contains no objective item.");
                return;
            }

            IntVec3 cell = CellFinder.FindNoWipeSpawnLocNear(
                map.Center,
                map,
                crateDef,
                Rot4.North,
                25);
            if (!cell.IsValid)
            {
                Log.Error(
                    "[Maidnoid Adventures] Could not place underground "
                    + "objective crate.");
                return;
            }

            var crate = ThingMaker.MakeThing(crateDef) as Building_Crate;
            if (crate == null)
            {
                Log.Error(
                    "[Maidnoid Adventures] Underground objective crate "
                    + "Def does not create Building_Crate.");
                return;
            }

            GenSpawn.Spawn(crate, cell, map, Rot4.North, WipeMode.Vanish);
            Thing[] contents = objectivePart.things.ToArray();
            for (int index = 0; index < contents.Length; index++)
            {
                objectivePart.things.TryTransferToContainer(
                    contents[index],
                    crate.GetDirectlyHeldThings(),
                    false);
            }
        }
    }

    public sealed class QuestNode_MaidnoidVivianArchiveSiteSelection
        : QuestNode
    {
        public SlateRef<string> storeAs;

        protected override bool TestRunInt(Slate slate)
        {
            return DefDatabase<SitePartDef>.GetNamedSilentFail(
                MaidnoidVivianFinalPrimerUtility.ArchiveSitePartDefName)
                != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var parts = new List<SitePartDef>();
            SitePartDef underground = ModsConfig.OdysseyActive
                ? DefDatabase<SitePartDef>.GetNamedSilentFail(
                    "MaidnoidAdventures_ST01UndergroundArchive")
                : null;

            if (underground != null)
            {
                parts.Add(underground);
            }
            else
            {
                SitePartDef archive =
                    MaidnoidVivianFinalPrimerUtility.ArchiveSitePartDef;
                SitePartDef guards =
                    DefDatabase<SitePartDef>.GetNamedSilentFail(
                        "SleepingMechanoids");
                if (archive != null)
                {
                    parts.Add(archive);
                }
                if (guards != null)
                {
                    parts.Add(guards);
                }
            }

            slate.Set(storeAs.GetValue(slate), parts);
        }
    }
}
