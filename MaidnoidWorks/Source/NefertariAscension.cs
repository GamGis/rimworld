using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace MaidnoidWorks
{
    // Nephra's true name. Reading her name at the sarcophagus in a sealed Nocturne Works vault swaps
    // her pawn kind to Nefertari (same race, so relations, work settings, control group and the
    // corpse resurrection recipe all carry over) and grants the royal seal. The pawn kind is saved
    // with the pawn, so the kind itself is the only "ascended" state.
    public sealed class CompProperties_NefertariAscension : CompProperties
    {
        public PawnKindDef ascendedKind;
        public AbilityDef ascendedAbility;
        // Nefertari shares Nephra's race, so her medium-awakened stats (bandwidth 3, sturdier frame)
        // come from a permanent hediff instead of a separate ThingDef.
        public HediffDef ascendedHediff;

        public CompProperties_NefertariAscension() { compClass = typeof(CompNefertariAscension); }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (ascendedKind == null) yield return "Nefertari ascension needs the ascended pawn kind.";
            else if (ascendedKind.race != parentDef) yield return "Ascended pawn kind must use the same race.";
        }
    }

    public sealed class CompNefertariAscension : ThingComp
    {
        private CompProperties_NefertariAscension Props => (CompProperties_NefertariAscension)props;
        private Pawn Pawn => parent as Pawn;

        public bool Ascended => Pawn?.kindDef != null && Pawn.kindDef == Props.ascendedKind;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (Ascended) EnsureAscendedTraits();
        }

        public void Ascend()
        {
            Pawn pawn = Pawn;
            if (pawn == null || Ascended) return;
            pawn.kindDef = Props.ascendedKind;
            EnsureAscendedTraits();
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
        }

        // Saves from before the hediff existed get it on the next spawn, as do resurrected corpses.
        private void EnsureAscendedTraits()
        {
            Pawn pawn = Pawn;
            if (pawn == null) return;
            if (Props.ascendedAbility != null && pawn.abilities != null
                && pawn.abilities.GetAbility(Props.ascendedAbility) == null)
                pawn.abilities.GainAbility(Props.ascendedAbility);
            if (Props.ascendedHediff != null && pawn.health?.hediffSet != null
                && !pawn.health.hediffSet.HasHediff(Props.ascendedHediff))
                pawn.health.AddHediff(Props.ascendedHediff);
        }
    }

    [DefOf]
    public static class MW_NefertariDefOf
    {
        public static ThingDef MW_NocturneVaultSarcophagus;
        public static JobDef MW_ReadVaultName;
        public static QuestScriptDef MW_NefertariVault;

        static MW_NefertariDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(MW_NefertariDefOf)); }
    }

    // Right-click the vault sarcophagus with a Nephra who has not yet recovered her name.
    public sealed class FloatMenuOptionProvider_ReadVaultName : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool MechanoidCanDo => true;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            if (clickedThing?.def != MW_NefertariDefOf.MW_NocturneVaultSarcophagus) return null;
            Pawn pawn = context.FirstSelectedPawn;
            CompNefertariAscension comp = pawn?.TryGetComp<CompNefertariAscension>();
            if (comp == null || comp.Ascended || pawn.Faction != Faction.OfPlayer) return null;
            string label = "MW_Nefertari_ReadName".Translate();
            if (!pawn.CanReach(clickedThing, PathEndMode.Touch, Danger.Deadly))
                return new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                Job job = JobMaker.MakeJob(MW_NefertariDefOf.MW_ReadVaultName, clickedThing);
                pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }), pawn, clickedThing);
        }
    }

    public sealed class JobDriver_ReadVaultName : JobDriver
    {
        private const int ReadTicks = 300;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => pawn.TryGetComp<CompNefertariAscension>()?.Ascended != false);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil read = Toils_General.Wait(ReadTicks, TargetIndex.A)
                .WithProgressBarToilDelay(TargetIndex.A);
            read.handlingFacing = true;
            yield return read;
            Toil finish = ToilMaker.MakeToil("ReadVaultName");
            finish.initAction = () =>
            {
                CompNefertariAscension comp = pawn.TryGetComp<CompNefertariAscension>();
                if (comp == null || comp.Ascended) return;
                comp.Ascend();
                // Psycast flecks come from Royalty; the swap itself does not depend on them.
                if (FleckDefOf.PsycastAreaEffect != null)
                    FleckMaker.Static(pawn.Position, pawn.Map, FleckDefOf.PsycastAreaEffect, 2.4f);
                Find.LetterStack.ReceiveLetter("MW_Nefertari_AscendedLabel".Translate(),
                    "MW_Nefertari_AscendedText".Translate(),
                    LetterDefOf.PositiveEvent, pawn);
                QuestPart_NefertariVault.NotifyNameRead();
                GameComponent_NefertariVault.Get?.MarkDone();
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    // A small sealed vault around the map centre: granite walls, one door, a roof and the sarcophagus.
    // It registers itself as the rect of interest so the vanilla sleeping mechanoids guard it.
    public sealed class GenStep_NocturneVault : GenStep
    {
        private const int HalfSize = 4;

        public override int SeedPart => 482119077;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 24, c => CanPlaceAt(c, map), out IntVec3 center))
                center = map.Center;
            CellRect rect = CellRect.CenteredOn(center, HalfSize).ClipInsideMap(map);
            ThingDef stuff = ThingDefOf.BlocksGranite;
            TerrainDef floor = DefDatabase<TerrainDef>.GetNamedSilentFail("TileGranite") ?? TerrainDefOf.Concrete;
            IntVec3 doorCell = new IntVec3(rect.CenterCell.x, 0, rect.minZ);

            foreach (IntVec3 cell in rect)
            {
                foreach (Thing thing in cell.GetThingList(map).ToList())
                    if (!(thing is Pawn)) thing.Destroy(DestroyMode.Vanish);
                map.terrainGrid.SetTerrain(cell, floor);
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            }
            foreach (IntVec3 cell in rect.EdgeCells)
            {
                ThingDef wallOrDoor = cell == doorCell ? ThingDefOf.Door : ThingDefOf.Wall;
                GenSpawn.Spawn(ThingMaker.MakeThing(wallOrDoor, stuff), cell, map, WipeMode.Vanish);
            }
            GenSpawn.Spawn(ThingMaker.MakeThing(MW_NefertariDefOf.MW_NocturneVaultSarcophagus),
                rect.CenterCell, map, Rot4.North, WipeMode.Vanish);

            MapGenerator.SetVar("RectOfInterest", rect);
            MapGenerator.GetOrGenerateVar<List<CellRect>>("UsedRects").Add(rect);
        }

        private static bool CanPlaceAt(IntVec3 center, Map map)
        {
            CellRect rect = CellRect.CenteredOn(center, HalfSize);
            if (!rect.InBounds(map)) return false;
            foreach (IntVec3 cell in rect)
            {
                TerrainDef terrain = cell.GetTerrain(map);
                if (terrain == null || terrain.passability == Traversability.Impassable || terrain.IsWater
                    || !cell.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy))
                    return false;
            }
            return true;
        }
    }

    public sealed class QuestPart_NefertariVault : QuestPartActivable
    {
        public static void NotifyNameRead()
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null) return;
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].State != QuestState.Ongoing) continue;
                foreach (QuestPart part in quests[i].PartsListForReading)
                    if (part is QuestPart_NefertariVault vault && vault.State == QuestPartState.Enabled)
                        vault.Complete();
            }
        }
    }

    public sealed class QuestNode_NefertariVault : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_NefertariVault { inSignalEnable = QuestGen.quest.InitiateSignal };
            part.outSignalsCompleted.Add(QuestGenUtility.HardcodedSignalWithQuestID(outSignalComplete.GetValue(slate)));
            QuestGen.quest.AddPart(part);
        }
    }

    // Issues the vault request once a player Nephra has been in service for a while, and again later
    // if that quest ends without her name being read. Nothing is issued once a Nefertari exists.
    public sealed class GameComponent_NefertariVault : GameComponent
    {
        private const int CheckIntervalTicks = 2500;
        private const int ServiceDaysTicks = 5 * GenDate.TicksPerDay;
        private const int RetryTicks = 5 * GenDate.TicksPerDay;
        private const int CannotRunRetryTicks = GenDate.TicksPerDay;

        private int nephraSinceTick = -1;
        private int nextIssueTick = -1;
        private int questId = -1;
        private bool done;

        public static GameComponent_NefertariVault Get => Current.Game?.GetComponent<GameComponent_NefertariVault>();

        public GameComponent_NefertariVault(Game game) { }

        public void MarkDone()
        {
            done = true;
            questId = -1;
        }

        public override void GameComponentTick()
        {
            if (done || Find.TickManager.TicksGame % CheckIntervalTicks != 0) return;
            int now = Find.TickManager.TicksGame;

            if (questId >= 0)
            {
                Quest quest = Find.QuestManager.QuestsListForReading.Find(q => q.id == questId);
                if (quest != null && (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted)) return;
                questId = -1;
                nextIssueTick = now + RetryTicks;
            }

            bool hasNephra = false;
            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                CompNefertariAscension comp = pawn.TryGetComp<CompNefertariAscension>();
                if (comp == null) continue;
                if (comp.Ascended) { MarkDone(); return; }
                hasNephra = true;
            }
            if (!hasNephra) { nephraSinceTick = -1; return; }
            if (nephraSinceTick < 0) nephraSinceTick = now;
            if (now - nephraSinceTick < ServiceDaysTicks || now < nextIssueTick) return;
            TryIssue(now);
        }

        private void TryIssue(int now)
        {
            Map map = Find.AnyPlayerHomeMap;
            QuestScriptDef script = MW_NefertariDefOf.MW_NefertariVault;
            if (map == null || script == null) return;
            var slate = new Slate();
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
            if (!script.CanRun(slate, map))
            {
                nextIssueTick = now + CannotRunRetryTicks;
                return;
            }
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
            if (quest == null)
            {
                nextIssueTick = now + CannotRunRetryTicks;
                return;
            }
            QuestUtility.SendLetterQuestAvailable(quest);
            questId = quest.id;
        }

        // Dev mode shortcuts so the vault and the swap can be checked without waiting five days.
        [DebugAction("Maidnoid Works", "네프라 보관고 임무 바로 발행", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugIssueVault()
        {
            GameComponent_NefertariVault component = Get;
            if (component == null) return;
            component.done = false;
            component.TryIssue(Find.TickManager.TicksGame);
            Messages.Message(component.questId >= 0 ? "보관고 임무를 발행했습니다." : "임무 조건이 맞지 않아 발행하지 못했습니다.",
                MessageTypeDefOf.NeutralEvent, false);
        }

        [DebugAction("Maidnoid Works", "네페르타리로 전환", actionType = DebugActionType.ToolMapForPawns,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugAscend(Pawn pawn)
        {
            CompNefertariAscension comp = pawn?.TryGetComp<CompNefertariAscension>();
            if (comp == null || comp.Ascended) return;
            comp.Ascend();
            QuestPart_NefertariVault.NotifyNameRead();
            Get?.MarkDone();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nephraSinceTick, "nephraSinceTick", -1);
            Scribe_Values.Look(ref nextIssueTick, "nextIssueTick", -1);
            Scribe_Values.Look(ref questId, "questId", -1);
            Scribe_Values.Look(ref done, "done", false);
        }
    }
}
