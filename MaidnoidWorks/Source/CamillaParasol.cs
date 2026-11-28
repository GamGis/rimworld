using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidWorks
{
    // Camilla's parasol attendance. Whenever she stands in sunlight (outdoors, by day) her parasol
    // is open: the comp adds two render nodes to her tree (behind the body for south/east/west, in
    // front for north) and a worker that only draws them while it is open. While open, nearby
    // non-hostile pawns with a listed UV sensitivity gene who are also in sunlight get a short shade
    // hediff that cancels the gene's move speed factor; an XML patch lets the same hediff nullify the
    // matching sunlight thought. No Harmony: render nodes come from ThingComp.CompRenderNodes.
    public sealed class CompProperties_ParasolAttendance : CompProperties
    {
        public float radius = 2.9f;
        public HediffDef shadeHediff;
        public List<GeneDef> genes;
        public int checkIntervalTicks = 250;
        public int shadeTicks = 300;
        public List<PawnRenderNodeProperties> parasolNodes;

        public CompProperties_ParasolAttendance() { compClass = typeof(CompParasolAttendance); }

        public override void ResolveReferences(ThingDef parentDef)
        {
            base.ResolveReferences(parentDef);
            if (parasolNodes == null) return;
            foreach (PawnRenderNodeProperties node in parasolNodes) node.ResolveReferencesRecursive();
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (shadeHediff == null) yield return "Parasol attendance needs a shade hediff.";
            if (genes.NullOrEmpty()) yield return "Parasol attendance needs at least one gene.";
            if (parasolNodes.NullOrEmpty()) yield return "Parasol attendance needs its render nodes.";
        }
    }

    public sealed class CompParasolAttendance : ThingComp
    {
        private bool open;

        private CompProperties_ParasolAttendance Props => (CompProperties_ParasolAttendance)props;
        private Pawn Pawn => parent as Pawn;

        public bool Open => open;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            Refresh();
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            SetOpen(false);
        }

        public override void CompTickInterval(int delta)
        {
            base.CompTickInterval(delta);
            if (parent.IsHashIntervalTick(Props.checkIntervalTicks, delta)) Refresh();
        }

        private void Refresh()
        {
            Pawn pawn = Pawn;
            bool sunny = pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed
                && pawn.Position.InSunlight(pawn.Map);
            SetOpen(sunny);
            if (sunny) Shade(pawn);
        }

        private void SetOpen(bool value)
        {
            if (open == value) return;
            open = value;
            Pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        private void Shade(Pawn camilla)
        {
            Map map = camilla.Map;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(camilla.Position, Props.radius, true))
            {
                if (!cell.InBounds(map)) continue;
                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Pawn other && other != camilla && Wants(other, camilla))
                        Give(other);
                }
            }
        }

        private bool Wants(Pawn other, Pawn camilla)
        {
            if (other.Dead || other.health == null || other.genes == null || other.HostileTo(camilla)) return false;
            if (!other.Position.InSunlight(other.Map)) return false;
            for (int i = 0; i < Props.genes.Count; i++)
            {
                if (other.genes.HasActiveGene(Props.genes[i])) return true;
            }
            return false;
        }

        private void Give(Pawn other)
        {
            Hediff shade = other.health.hediffSet.GetFirstHediffOfDef(Props.shadeHediff)
                ?? other.health.AddHediff(Props.shadeHediff);
            HediffComp_Disappears disappears = shade?.TryGetComp<HediffComp_Disappears>();
            if (disappears != null) disappears.ticksToDisappear = Props.shadeTicks;
        }

        public override List<PawnRenderNode> CompRenderNodes()
        {
            Pawn pawn = Pawn;
            if (pawn == null || Props.parasolNodes.NullOrEmpty()) return null;
            PawnRenderTree tree = pawn.Drawer?.renderer?.renderTree;
            if (tree == null) return null;
            var nodes = new List<PawnRenderNode>(Props.parasolNodes.Count);
            foreach (PawnRenderNodeProperties nodeProps in Props.parasolNodes)
                nodes.Add((PawnRenderNode)System.Activator.CreateInstance(nodeProps.nodeClass, pawn, nodeProps, tree));
            return nodes;
        }
    }

    // Draws a parasol node only while the parasol is open, and never in portraits (the colonist
    // bar and directory frames are sized for the body alone).
    public sealed class PawnRenderNodeWorker_Parasol : PawnRenderNodeWorker
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            if (parms.flags.FlagSet(PawnRenderFlags.Portrait)) return false;
            if (parms.pawn?.GetComp<CompParasolAttendance>()?.Open != true) return false;
            return base.CanDrawNow(node, parms);
        }
    }

    // Blood wine: a sanguophage with hemogen to spare drinks it before reaching for a plain pack.
    // Vanilla's hemogen job giver only looks for HemogenPack, so this giver is patched into the
    // humanlike think tree right before it (XML, no Harmony) and issues an ordinary Ingest job.
    public sealed class JobGiver_DrinkBloodWine : ThinkNode_JobGiver
    {
        public ThingDef wine;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            var copy = (JobGiver_DrinkBloodWine)base.DeepCopy(resolve);
            copy.wine = wine;
            return copy;
        }

        // Just above vanilla's hemogen giver (9.1) so a pawn reaches for wine before a pack or a
        // prisoner when both would do.
        public override float GetPriority(Pawn pawn)
        {
            if (!ModsConfig.BiotechActive || pawn.genes?.GetFirstGeneOfType<Gene_Hemogen>() == null) return 0f;
            return 9.15f;
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (wine == null || !ModsConfig.BiotechActive || pawn.Map == null) return null;
            Gene_Hemogen hemogen = pawn.genes?.GetFirstGeneOfType<Gene_Hemogen>();
            // The "hemogen packs allowed" toggle covers wine as well: it is a pack in a glass.
            if (hemogen == null || !hemogen.hemogenPacksAllowed || !hemogen.ShouldConsumeHemogenNow()) return null;
            float gain = WineGain();
            if (gain <= 0f || hemogen.Max - hemogen.Value < gain) return null;

            Thing bottle = FindWine(pawn);
            if (bottle == null) return null;
            Job job = JobMaker.MakeJob(JobDefOf.Ingest, bottle);
            job.count = 1;
            return job;
        }

        private float WineGain()
        {
            List<IngestionOutcomeDoer> doers = wine.ingestible?.outcomeDoers;
            if (doers == null) return 0f;
            for (int i = 0; i < doers.Count; i++)
                if (doers[i] is IngestionOutcomeDoer_OffsetHemogen offset) return offset.offset;
            return 0f;
        }

        private Thing FindWine(Pawn pawn)
        {
            Thing carried = pawn.carryTracker?.CarriedThing;
            if (carried != null && carried.def == wine) return carried;
            ThingOwner inventory = pawn.inventory?.innerContainer;
            if (inventory != null)
                for (int i = 0; i < inventory.Count; i++)
                    if (inventory[i].def == wine) return inventory[i];
            return GenClosest.ClosestThing_Global_Reachable(pawn.Position, pawn.Map,
                pawn.Map.listerThings.ThingsOfDef(wine), PathEndMode.OnCell, TraverseParms.For(pawn), 9999f,
                t => pawn.CanReserve(t) && !t.IsForbidden(pawn));
        }
    }
}
