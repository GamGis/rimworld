using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    // MaidnoidWorks' only Harmony patch (2026-11-25: the user allowed Harmony in MW). Projectiles
    // inside an active Kaira's World zone skip their movement tick, so they hang in the air until
    // time flows again. Installed defensively: if the target is missing, the zone still stops
    // pawns and only bullets keep flying.
    [StaticConstructorOnStartup]
    internal static class MaidnoidWorksHarmony
    {
        internal const string Owner = "GG.MaidnoidWorks";

        static MaidnoidWorksHarmony()
        {
            try
            {
                var harmony = new Harmony(Owner);
                var target = AccessTools.Method(typeof(Projectile), "TickInterval", new[] { typeof(int) });
                if (target == null)
                {
                    Log.Warning("[MaidnoidWorks] Projectile.TickInterval not found; Kaira's World will not freeze projectiles.");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(MaidnoidWorksHarmony), nameof(ProjectileTickPrefix)));
            }
            catch (Exception e)
            {
                Log.Warning("[MaidnoidWorks] Final round projectile freeze skipped: " + e);
            }
        }

        internal static bool ProjectileTickPrefix(Projectile __instance)
            => !FinalRoundZones.IsFrozen(__instance.Map, __instance.ExactPosition);
    }

    // Active zones as an immutable snapshot, so a projectile tick on any thread reads a consistent
    // array while the main thread swaps it.
    internal static class FinalRoundZones
    {
        private static volatile FinalRoundZone[] snapshot = Array.Empty<FinalRoundZone>();

        internal static void Publish(List<FinalRoundZone> zones) { snapshot = zones.ToArray(); }

        internal static bool IsFrozen(Map map, Vector3 pos)
        {
            FinalRoundZone[] zones = snapshot;
            if (zones.Length == 0 || map == null) return false;
            for (int i = 0; i < zones.Length; i++)
            {
                FinalRoundZone z = zones[i];
                if (z.map != map) continue;
                float dx = pos.x - (z.center.x + 0.5f), dz = pos.z - (z.center.z + 0.5f);
                if (dx * dx + dz * dz <= z.radius * z.radius) return true;
            }
            return false;
        }
    }

    public sealed class FinalRoundZone : IExposable
    {
        public Map map;
        public IntVec3 center;
        public float radius;
        public int endTick;
        public Pawn caster;
        public List<Pawn> daggerTargets = new List<Pawn>();
        public ThingDef daggerDef;
        public AbilityDef daggerAbility;
        public int maxDaggers = 3;

        public bool Contains(IntVec3 cell) => cell.InHorDistOf(center, radius);

        public void ExposeData()
        {
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref center, "center");
            Scribe_Values.Look(ref radius, "radius");
            Scribe_Values.Look(ref endTick, "endTick");
            Scribe_References.Look(ref caster, "caster");
            Scribe_Collections.Look(ref daggerTargets, "daggerTargets", LookMode.Reference);
            Scribe_Defs.Look(ref daggerDef, "daggerDef");
            Scribe_Defs.Look(ref daggerAbility, "daggerAbility");
            Scribe_Values.Look(ref maxDaggers, "maxDaggers", 3);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (daggerTargets == null) daggerTargets = new List<Pawn>();
                daggerTargets.RemoveAll(p => p == null);
            }
        }
    }

    public sealed class GameComponent_FinalRound : GameComponent
    {
        private static readonly Color RingColor = new Color(0.78f, 0.86f, 0.72f);
        private List<FinalRoundZone> zones = new List<FinalRoundZone>();

        public GameComponent_FinalRound(Game game) { }

        public static GameComponent_FinalRound Instance => Current.Game?.GetComponent<GameComponent_FinalRound>();

        public FinalRoundZone ZoneOf(Pawn caster)
        {
            for (int i = 0; i < zones.Count; i++)
                if (zones[i].caster == caster) return zones[i];
            return null;
        }

        public void Begin(FinalRoundZone zone)
        {
            zones.RemoveAll(z => z.caster == zone.caster);
            zones.Add(zone);
            FinalRoundZones.Publish(zones);
            Hold(zone);
            if (zone.daggerAbility != null && zone.caster?.abilities != null && zone.caster.abilities.GetAbility(zone.daggerAbility) == null)
                zone.caster.abilities.GainAbility(zone.daggerAbility);
        }

        public override void GameComponentTick()
        {
            if (zones.Count == 0) return;
            int now = Find.TickManager.TicksGame;
            for (int i = zones.Count - 1; i >= 0; i--)
            {
                FinalRoundZone zone = zones[i];
                if (zone.map == null || zone.caster == null || zone.caster.Dead || zone.caster.Map != zone.map || now >= zone.endTick)
                {
                    zones.RemoveAt(i);
                    FinalRoundZones.Publish(zones);
                    End(zone);
                    continue;
                }
                if (now % 10 == 0) Hold(zone);
            }
        }

        // Everyone but the caster who stands in the zone stays still until it ends.
        private static void Hold(FinalRoundZone zone)
        {
            int left = zone.endTick - Find.TickManager.TicksGame;
            if (left <= 0 || zone.map == null) return;
            IReadOnlyList<Pawn> pawns = zone.map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == zone.caster || p.Dead || !zone.Contains(p.Position)) continue;
                p.stances?.stunner?.StunFor(left, zone.caster, false, false, true);
            }
        }

        private static void End(FinalRoundZone zone)
        {
            Pawn caster = zone.caster;
            if (zone.daggerAbility != null && caster?.abilities?.GetAbility(zone.daggerAbility) != null)
                caster.abilities.RemoveAbility(zone.daggerAbility);
            if (caster == null || caster.Dead || !caster.Spawned || caster.Map != zone.map || zone.daggerDef == null) return;

            // Placed daggers first; unplaced ones go to the nearest enemies left in the zone.
            var targets = new List<Pawn>(zone.daggerTargets);
            if (targets.Count < zone.maxDaggers)
            {
                var candidates = new List<Pawn>();
                foreach (Pawn p in zone.map.mapPawns.AllPawnsSpawned)
                    if (!p.Dead && p.HostileTo(caster) && zone.Contains(p.Position) && !targets.Contains(p)) candidates.Add(p);
                candidates.SortBy(p => p.Position.DistanceToSquared(caster.Position));
                for (int i = 0; i < candidates.Count && targets.Count < zone.maxDaggers; i++) targets.Add(candidates[i]);
            }

            for (int i = 0; i < targets.Count; i++)
            {
                Pawn target = targets[i];
                if (target == null || target.Dead || !target.Spawned || target.Map != zone.map) continue;
                var dagger = (Projectile)GenSpawn.Spawn(zone.daggerDef, caster.Position, zone.map);
                dagger.Launch(caster, caster.DrawPos, target, target, ProjectileHitFlags.IntendedTarget, false, null);
            }
            FleckMaker.Static(zone.center, zone.map, FleckDefOf.PsycastAreaEffect, 2f);
        }

        public override void GameComponentUpdate()
        {
            if (zones.Count == 0 || WorldRendererUtility.WorldSelected) return;
            Map current = Find.CurrentMap;
            for (int i = 0; i < zones.Count; i++)
            {
                FinalRoundZone zone = zones[i];
                if (zone.map != current) continue;
                GenDraw.DrawRadiusRing(zone.center, zone.radius, RingColor);
                if (zone.caster == null || !zone.caster.Spawned) continue;
                for (int d = 0; d < zone.daggerTargets.Count; d++)
                {
                    Pawn t = zone.daggerTargets[d];
                    if (t != null && t.Spawned && t.Map == current)
                        GenDraw.DrawLineBetween(zone.caster.DrawPos, t.DrawPos, SimpleColor.White);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref zones, "zones", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (zones == null) zones = new List<FinalRoundZone>();
                zones.RemoveAll(z => z == null || z.map == null || z.caster == null);
                FinalRoundZones.Publish(zones);
            }
        }
    }

    // ---------------------------------------------------------------- abilities
    public sealed class CompProperties_AbilityFinalRound : CompProperties_AbilityEffect
    {
        public float radius = 8f;
        public int durationTicks = 180;
        public float energyCost = 0.1f;
        public int maxDaggers = 3;
        public ThingDef daggerDef;
        public AbilityDef daggerAbility;

        public CompProperties_AbilityFinalRound() { compClass = typeof(CompAbilityEffect_FinalRound); }
    }

    public sealed class CompAbilityEffect_FinalRound : CompAbilityEffect
    {
        private CompProperties_AbilityFinalRound Props => (CompProperties_AbilityFinalRound)props;

        private bool HasEnergy(Pawn pawn)
        {
            Need_MechEnergy energy = pawn.needs?.energy;
            return energy == null || energy.CurLevelPercentage >= Props.energyCost;
        }

        public override bool GizmoDisabled(out string reason)
        {
            if (!HasEnergy(parent.pawn))
            {
                reason = "MW_FinalRound_NoEnergy".Translate();
                return true;
            }
            return base.GizmoDisabled(out reason);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn kaira = parent.pawn;
            if (kaira?.Map == null) return;
            Need_MechEnergy energy = kaira.needs?.energy;
            if (energy != null) energy.CurLevelPercentage = Mathf.Max(0f, energy.CurLevelPercentage - Props.energyCost);
            GameComponent_FinalRound.Instance?.Begin(new FinalRoundZone
            {
                map = kaira.Map,
                center = kaira.Position,
                radius = Props.radius,
                endTick = Find.TickManager.TicksGame + Props.durationTicks,
                caster = kaira,
                daggerDef = Props.daggerDef,
                daggerAbility = Props.daggerAbility,
                maxDaggers = Props.maxDaggers,
            });
            FleckMaker.Static(kaira.Position, kaira.Map, FleckDefOf.PsycastAreaEffect, Props.radius);
        }
    }

    // Usable only while Kaira's own zone is up: each use sets one dagger on an enemy in the zone.
    public sealed class CompProperties_AbilityPlaceDagger : CompProperties_AbilityEffect
    {
        public CompProperties_AbilityPlaceDagger() { compClass = typeof(CompAbilityEffect_PlaceDagger); }
    }

    public sealed class CompAbilityEffect_PlaceDagger : CompAbilityEffect
    {
        private FinalRoundZone Zone => GameComponent_FinalRound.Instance?.ZoneOf(parent.pawn);

        public override bool GizmoDisabled(out string reason)
        {
            FinalRoundZone zone = Zone;
            if (zone == null || zone.daggerTargets.Count >= zone.maxDaggers)
            {
                reason = "MW_FinalRound_NoDaggers".Translate();
                return true;
            }
            return base.GizmoDisabled(out reason);
        }

        private bool IsMark(LocalTargetInfo target)
        {
            FinalRoundZone zone = Zone;
            Pawn p = target.Pawn;
            return zone != null && p != null && p.Spawned && !p.Dead && p.Map == zone.map
                && p.HostileTo(parent.pawn) && zone.Contains(p.Position) && zone.daggerTargets.Count < zone.maxDaggers;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!IsMark(target))
            {
                if (throwMessages)
                    Messages.Message("MW_FinalRound_DaggerInvalid".Translate(), target.Pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
            => IsMark(target) && base.CanApplyOn(target, dest);

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            FinalRoundZone zone = Zone;
            if (zone != null && IsMark(target)) zone.daggerTargets.Add(target.Pawn);
        }
    }
}
