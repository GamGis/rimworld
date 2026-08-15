using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    public sealed class GenStep_MaidnoidMissionTerminal : GenStep
    {
        public ThingDef terminalDef;

        public override int SeedPart => 174019337;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (map == null || terminalDef == null)
            {
                return;
            }

            // Site GenSteps are Def-driven, so they can also run for a site
            // that belongs to an already-issued legacy quest. Only place the
            // terminal when that exact world object has the new objective
            // part; old quests keep their original completion condition and
            // do not receive a misleading, unused terminal.
            if (!QuestPart_MaidnoidHackObjective.HasObjectiveFor(map.Parent))
            {
                return;
            }

            List<Thing> existing = map.listerThings.ThingsOfDef(terminalDef);
            if (existing != null && existing.Count > 0)
            {
                return;
            }

            IntVec3 cell = CellFinder.FindNoWipeSpawnLocNear(
                map.Center,
                map,
                terminalDef,
                Rot4.North,
                30);
            if (!cell.IsValid)
            {
                Log.Warning(
                    "[Maidnoid Adventures] Could not place mission terminal "
                    + terminalDef.defName
                    + " on "
                    + map.Parent);
                return;
            }

            Thing terminal = ThingMaker.MakeThing(terminalDef);
            terminal.SetFaction(map.ParentFaction);
            GenSpawn.Spawn(
                terminal,
                cell,
                map,
                Rot4.North,
                WipeMode.Vanish);
        }
    }

    public sealed class QuestPart_MaidnoidHackObjective
        : QuestPartActivable
    {
        public WorldObject targetSite;
        public string terminalDefName;
        public string activeDescriptionKey;
        public string completedDescriptionKey;

        private Thing terminal;
        private bool completed;

        public static bool HasObjectiveFor(WorldObject worldObject)
        {
            if (worldObject == null || Find.QuestManager == null)
            {
                return false;
            }

            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int questIndex = 0; questIndex < quests.Count; questIndex++)
            {
                IReadOnlyList<QuestPart> parts =
                    quests[questIndex].PartsListForReading;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    if (parts[partIndex]
                            is QuestPart_MaidnoidHackObjective objective
                        && objective.targetSite == worldObject)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public override string DescriptionPart
        {
            get
            {
                string key = completed
                    ? completedDescriptionKey
                    : activeDescriptionKey;
                return key.NullOrEmpty() ? null : key.Translate();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            ResolveTerminal();
            CompHackable hackable = terminal?.TryGetComp<CompHackable>();
            if (hackable?.IsHacked != true)
            {
                return;
            }

            completed = true;
            Complete();
        }

        private void ResolveTerminal()
        {
            if (terminal != null && !terminal.Destroyed)
            {
                return;
            }

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(
                terminalDefName);
            Map map = (targetSite as MapParent)?.Map;
            if (def == null || map == null)
            {
                return;
            }

            List<Thing> candidates = map.listerThings.ThingsOfDef(def);
            if (candidates != null && candidates.Count > 0)
            {
                terminal = candidates[0];
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref targetSite, "targetSite");
            Scribe_Values.Look(ref terminalDefName, "terminalDefName");
            Scribe_Values.Look(
                ref activeDescriptionKey,
                "activeDescriptionKey");
            Scribe_Values.Look(
                ref completedDescriptionKey,
                "completedDescriptionKey");
            Scribe_References.Look(ref terminal, "terminal");
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public sealed class QuestNode_MaidnoidHackObjective : QuestNode
    {
        public SlateRef<WorldObject> site;
        public SlateRef<string> terminalDefName;
        public SlateRef<string> outSignalComplete;
        public SlateRef<string> activeDescriptionKey;
        public SlateRef<string> completedDescriptionKey;

        protected override bool TestRunInt(Slate slate)
        {
            return site.GetValue(slate) != null
                && DefDatabase<ThingDef>.GetNamedSilentFail(
                    terminalDefName.GetValue(slate)) != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidHackObjective
            {
                targetSite = site.GetValue(slate),
                terminalDefName = terminalDefName.GetValue(slate),
                activeDescriptionKey = activeDescriptionKey.GetValue(slate),
                completedDescriptionKey =
                    completedDescriptionKey.GetValue(slate),
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }
}
