using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    public sealed class CompProperties_DragonCharge : CompProperties_AbilityEffect
    {
        public ThingDef flyerDef;
        public ThingDef dashFlyerDef;
        // Cells the victim is driven back, measured from where it stands at the grab.
        public float pushDistance = 5f;
        // Pawns with a body size below this can be grabbed.
        public float maxTargetBodySize = 4f;
        public float fireRadius = 3.9f;
        public int impactDamage = 22;
        public float impactArmorPenetration = 0.35f;
        public int stunTicks = 150;

        public CompProperties_DragonCharge()
        {
            compClass = typeof(CompAbilityEffect_DragonCharge);
        }
    }

    // Grab an enemy and drive it straight back along the line of the rush, then slam and fire-burst
    // where it stops. There is no destination to pick: the push runs up to pushDistance cells or until
    // a wall or closed door. Targeting only checks who can be grabbed; the cast job walks the caster
    // into reach first.
    public sealed class CompAbilityEffect_DragonCharge : CompAbilityEffect
    {
        private CompProperties_DragonCharge Charge => (CompProperties_DragonCharge)props;

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!CanGrab(target.Pawn))
            {
                if (throwMessages)
                    Messages.Message("MW_DragonChargeEnemy".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest) =>
            CanGrab(target.Pawn) && base.CanApplyOn(target, dest);

        // Dash to the enemy, grab on arrival, then drive it back.
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent.pawn;
            Pawn victim = target.Pawn;
            if (!CanGrab(victim))
            {
                Refund();
                return;
            }
            if (InReach(caster, victim))
            {
                StartCharge(victim);
                return;
            }

            IntVec3 dashCell = FindDashCell(caster, victim);
            if (!dashCell.IsValid || Charge.dashFlyerDef == null)
            {
                Refund();
                return;
            }
            Map map = caster.Map;
            IntVec3 start = caster.Position;
            caster.Rotation = Rot4.FromAngleFlat((victim.Position - start).ToVector3().AngleFlat());
            var dash = (DragonDashFlyer)PawnFlyer.MakeFlyer(Charge.dashFlyerDef, caster, dashCell, null, null,
                triggeringAbility: parent);
            dash.Setup(victim);
            GenSpawn.Spawn(dash, start, map, caster.Rotation);
        }

        // Called once the caster stands next to the victim, either at cast time or after the dash lands.
        internal void StartCharge(Pawn victim)
        {
            Pawn caster = parent.pawn;
            if (!CanGrab(victim) || !caster.Position.InHorDistOf(victim.Position, 2.9f)
                || !GenSight.LineOfSight(caster.Position, victim.Position, caster.Map))
            {
                Refund();
                return;
            }

            List<IntVec3> path = PushBackPath(caster, victim);
            if (path.Count == 0)
            {
                // Already pinned against a wall: slam it where it stands.
                Impact(caster, victim, victim.Position);
                return;
            }

            IntVec3 victimLanding = path[path.Count - 1];
            IntVec3 casterLanding = path.Count >= 2 ? path[path.Count - 2] : victim.Position;
            Map map = caster.Map;
            IntVec3 start = caster.Position;
            caster.Rotation = Rot4.FromAngleFlat((victimLanding - start).ToVector3().AngleFlat());

            var flyer = (DragonChargeFlyer)PawnFlyer.MakeFlyer(Charge.flyerDef, caster, casterLanding, null, null,
                triggeringAbility: parent);
            GenSpawn.Spawn(flyer, start, map, caster.Rotation);
            flyer.Grab(victim, victimLanding);
        }

        // The victim slipped away: refund the cooldown instead of wasting it.
        internal void Refund()
        {
            parent.ResetCooldown();
            Messages.Message("MW_DragonChargeLost".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
        }

        // Nearest free cell beside the victim that the caster can rush to in a straight line.
        private IntVec3 FindDashCell(Pawn caster, Pawn victim)
        {
            Map map = caster.Map;
            IntVec3 best = IntVec3.Invalid;
            float bestDist = float.MaxValue;
            foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(victim))
            {
                if (!OpenCell(cell, map) || BlockedByPawn(cell, map, victim) || !ClearStep(cell, victim.Position, map)
                    || !GenSight.LineOfSight(caster.Position, cell, map)) continue;
                float dist = cell.DistanceToSquared(caster.Position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = cell;
                }
            }
            return best;
        }

        private bool CanGrab(Pawn victim)
        {
            Pawn caster = parent.pawn;
            return Charge.flyerDef != null && caster.Spawned && !caster.Downed && victim != null
                && victim != caster && victim.Spawned && !victim.Dead && victim.Map == caster.Map
                && victim.HostileTo(caster)
                && victim.BodySize < Charge.maxTargetBodySize;
        }

        private static bool InReach(Pawn caster, Pawn victim) =>
            caster.Position.AdjacentTo8WayOrInside(victim.Position)
            && ClearStep(caster.Position, victim.Position, caster.Map);

        // The push continues the rush: from the caster through the victim and onward. The direction
        // is taken at the grab, after the dash, so a moving enemy is still driven away from Caldra.
        private List<IntVec3> PushBackPath(Pawn caster, Pawn victim)
        {
            Vector3 heading = (victim.Position - caster.Position).ToVector3();
            heading.y = 0f;
            if (heading.sqrMagnitude < 0.01f) return new List<IntVec3>();
            heading.Normalize();

            IntVec3 from = victim.Position;
            IntVec3 dest = new IntVec3(
                from.x + Mathf.RoundToInt(heading.x * Charge.pushDistance), 0,
                from.z + Mathf.RoundToInt(heading.z * Charge.pushDistance));
            return PushPath(victim, dest);
        }

        // Cells the victim passes through, start excluded. Walls and closed doors stop the push;
        // other pawns are shoved through, but the victim never lands on a cell another pawn holds.
        private List<IntVec3> PushPath(Pawn victim, IntVec3 dest)
        {
            var path = new List<IntVec3>();
            Map map = victim.Map;
            IntVec3 from = victim.Position;
            IntVec3 delta = dest - from;
            int steps = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.z));
            if (steps == 0) return path;

            IntVec3 previous = from;
            for (int i = 1; i <= steps; i++)
            {
                var cell = new IntVec3(from.x + Mathf.RoundToInt(delta.x * (float)i / steps), 0,
                    from.z + Mathf.RoundToInt(delta.z * (float)i / steps));
                if (!ClearStep(previous, cell, map)) break;
                path.Add(cell);
                previous = cell;
            }
            while (path.Count > 0 && BlockedByPawn(path[path.Count - 1], map, victim))
                path.RemoveAt(path.Count - 1);
            return path;
        }

        private bool BlockedByPawn(IntVec3 cell, Map map, Pawn victim)
        {
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
                if (things[i] is Pawn other && other != victim && other != parent.pawn) return true;
            return false;
        }

        private static bool ClearStep(IntVec3 from, IntVec3 to, Map map)
        {
            if (!OpenCell(to, map)) return false;
            if (from.x == to.x || from.z == to.z) return true;
            return OpenCell(new IntVec3(from.x, 0, to.z), map) && OpenCell(new IntVec3(to.x, 0, from.z), map);
        }

        private static bool OpenCell(IntVec3 cell, Map map) =>
            cell.InBounds(map) && !cell.Fogged(map) && cell.Standable(map)
            && !(cell.GetEdifice(map) is Building_Door door && !door.Open);

        // Slam the victim, then burst burning fuel around the impact point like the diabolus fire burst.
        internal void Impact(Pawn caster, Pawn victim, IntVec3 center)
        {
            Map map = caster.MapHeld;
            if (map == null) return;
            caster.GetComp<CompDragonExaltation>()?.OnChargeImpact();
            if (victim != null && victim.Spawned && !victim.Dead)
            {
                victim.TakeDamage(new DamageInfo(DamageDefOf.Blunt, Charge.impactDamage, Charge.impactArmorPenetration,
                    instigator: caster));
                if (!victim.Dead) victim.stances?.stunner?.StunFor(Charge.stunTicks, caster);
            }

            // Fuel goes down before each cell's ignition roll; spawned afterwards it only burns on
            // already flammable ground, so stone and metal floors would barely catch.
            GenExplosion.DoExplosion(center, map, Charge.fireRadius, DamageDefOf.Flame, caster,
                preExplosionSpawnThingDef: ThingDefOf.Filth_Fuel, preExplosionSpawnChance: 1f,
                preExplosionSpawnThingCount: 1, applyDamageToExplosionCellsNeighbors: false,
                ignoredThings: new List<Thing> { caster }, propagationSpeed: 0.6f);
        }
    }

    // The vanilla flyer's saved container holds the caster first and the grabbed victim second.
    public sealed class DragonChargeFlyer : PawnFlyer
    {
        private IntVec3 victimLanding = IntVec3.Invalid;

        private Pawn Victim
        {
            get
            {
                ThingOwner contents = GetDirectlyHeldThings();
                return contents.Count > 1 ? contents[1] as Pawn : null;
            }
        }

        internal void Grab(Pawn victim, IntVec3 landing)
        {
            Map map = victim.Map;
            IntVec3 cell = victim.Position;
            Rot4 facing = victim.Rotation;
            victimLanding = landing;
            victim.DeSpawn(DestroyMode.WillReplace);
            if (!GetDirectlyHeldThings().TryAdd(victim))
            {
                victimLanding = IntVec3.Invalid;
                GenSpawn.Spawn(victim, cell, map, facing);
            }
        }

        public override void DynamicDrawPhaseAt(DrawPhase phase, Vector3 drawLoc, bool flip = false)
        {
            base.DynamicDrawPhaseAt(phase, drawLoc, flip);
            Pawn victim = Victim;
            if (victim == null) return;
            Vector3 heading = DestinationPos - startVec;
            heading.y = 0f;
            Vector3 offset = (heading.sqrMagnitude > 0.01f ? heading.normalized : Vector3.zero) + Altitudes.AltIncVect;
            victim.DynamicDrawPhaseAt(phase, DrawPos + offset);
        }

        protected override void RespawnPawn()
        {
            Pawn caster = FlyingPawn;
            Pawn victim = Victim;
            Map map = Map;
            base.RespawnPawn();

            if (victim == null || map == null) return;
            ThingOwner contents = GetDirectlyHeldThings();
            IntVec3 fallback = caster?.Spawned == true ? caster.Position : Position;
            IntVec3 cell = victimLanding.IsValid && victimLanding.InBounds(map) ? victimLanding : fallback;
            if (!contents.TryDrop(victim, cell, map, ThingPlaceMode.Near, out _))
                contents.TryDropAll(fallback, map, ThingPlaceMode.Near);

            if (caster?.Spawned == true && !caster.Dead)
                caster.abilities?.GetAbility(MaidnoidWorksAbilityDefOf.MW_DragonCharge)
                    ?.CompOfType<CompAbilityEffect_DragonCharge>()
                    ?.Impact(caster, victim, victim.Spawned ? victim.Position : cell);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref victimLanding, "victimLanding", IntVec3.Invalid);
        }
    }

    // First leg: the caster alone rushes to the victim, then hands off to the charge flyer on landing.
    public sealed class DragonDashFlyer : PawnFlyer
    {
        private Pawn victim;

        internal void Setup(Pawn target)
        {
            victim = target;
        }

        protected override void RespawnPawn()
        {
            Pawn caster = FlyingPawn;
            base.RespawnPawn();
            if (caster?.Spawned != true || caster.Dead || caster.Downed) return;
            var comp = caster.abilities?.GetAbility(MaidnoidWorksAbilityDefOf.MW_DragonCharge)
                ?.CompOfType<CompAbilityEffect_DragonCharge>();
            if (comp == null) return;
            if (victim == null) comp.Refund();
            else comp.StartCharge(victim);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            // Older saves also stored chargeDest and pushOffset; the push no longer uses them.
            Scribe_References.Look(ref victim, "victim");
        }
    }

    [DefOf]
    public static class MaidnoidWorksAbilityDefOf
    {
        public static AbilityDef MW_DragonCharge;

        static MaidnoidWorksAbilityDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(MaidnoidWorksAbilityDefOf));
    }
}
