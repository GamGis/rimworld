using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    // Isolde's frost veil: a cold field that follows her for a while. The self hediff carries the
    // duration and the energy cost; its comp pulses once a second, putting out fires in the field,
    // keeping every non-hostile pawn inside from catching fire (a short guard hediff with zero
    // flammability, refreshed each pulse) and drawing heat out of the room she stands in.
    // Unlike Katya's thrown snow grenade it has no range, smoke or snow: it protects where she is.
    public sealed class HediffCompProperties_FrostVeil : HediffCompProperties
    {
        public float radius = 4.9f;
        public HediffDef guardHediff;
        public int guardTicks = 150;
        public float heatPerSecond = -10f;
        public float minTemperature = 0f;
        public int pulseInterval = 60;
        public int fleckInterval = 360;

        public HediffCompProperties_FrostVeil() { compClass = typeof(HediffComp_FrostVeil); }

        public override IEnumerable<string> ConfigErrors(HediffDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (guardHediff == null) yield return "Frost veil needs its guard hediff.";
        }
    }

    public sealed class HediffComp_FrostVeil : HediffComp
    {
        public HediffCompProperties_FrostVeil Props => (HediffCompProperties_FrostVeil)props;

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            Pulse(true);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn pawn = Pawn;
            if (pawn == null || !pawn.IsHashIntervalTick(Props.pulseInterval)) return;
            Pulse(pawn.IsHashIntervalTick(Props.fleckInterval));
        }

        private void Pulse(bool showFleck)
        {
            Pawn pawn = Pawn;
            if (pawn == null || pawn.Dead || !pawn.Spawned) return;
            Map map = pawn.Map;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, Props.radius, true))
            {
                if (!cell.InBounds(map)) continue;
                List<Thing> things = cell.GetThingList(map);
                for (int i = things.Count - 1; i >= 0; i--)
                {
                    if (i >= things.Count) continue;
                    Thing thing = things[i];
                    if (thing is Fire fire)
                    {
                        if (!fire.Destroyed) fire.Destroy();
                        continue;
                    }
                    if (thing is Pawn other && !other.Dead && other.health != null && !other.HostileTo(pawn))
                        Guard(other);
                }
            }

            Room room = pawn.GetRoom();
            if (room != null && !room.UsesOutdoorTemperature && room.Temperature > Props.minTemperature)
                GenTemperature.PushHeat(pawn.Position, map, Props.heatPerSecond * Props.pulseInterval / 60f);

            if (showFleck)
                FleckMaker.Static(pawn.Position, map, FleckDefOf.PsycastAreaEffect, Props.radius);
        }

        private void Guard(Pawn other)
        {
            Hediff guard = other.health.hediffSet.GetFirstHediffOfDef(Props.guardHediff);
            if (guard == null)
                guard = other.health.AddHediff(Props.guardHediff);
            HediffComp_Disappears disappears = guard?.TryGetComp<HediffComp_Disappears>();
            if (disappears != null) disappears.ticksToDisappear = Props.guardTicks;
        }
    }

    // Draws the field's edge while Isolde is selected and the veil is up.
    public sealed class CompProperties_FrostVeilRing : CompProperties
    {
        public HediffDef veilHediff;
        public float radius = 4.9f;

        public CompProperties_FrostVeilRing() { compClass = typeof(CompFrostVeilRing); }
    }

    public sealed class CompFrostVeilRing : ThingComp
    {
        private static readonly Color RingColor = new Color(0.55f, 0.85f, 1f);

        private CompProperties_FrostVeilRing Props => (CompProperties_FrostVeilRing)props;

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            if (parent is Pawn pawn && pawn.Spawned && Props.veilHediff != null
                && pawn.health?.hediffSet?.HasHediff(Props.veilHediff) == true)
                GenDraw.DrawRadiusRing(pawn.Position, Props.radius, RingColor);
        }
    }
}
