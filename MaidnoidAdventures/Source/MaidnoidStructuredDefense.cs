using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Keeps one Lord for mission bookkeeping while distributing its pawns
    /// across the authored defensive sectors of a structured outpost.
    /// </summary>
    public sealed class LordJob_MaidnoidStructuredDefense : LordJob
    {
        private Faction faction;
        private List<IntVec3> defenseAnchors = new List<IntVec3>();
        private bool attackWhenPlayerBecameEnemy;
        private int delayBeforeAssault = 25000;

        public LordJob_MaidnoidStructuredDefense()
        {
        }

        public LordJob_MaidnoidStructuredDefense(
            Faction faction,
            IEnumerable<IntVec3> defenseAnchors,
            int delayBeforeAssault,
            bool attackWhenPlayerBecameEnemy = false)
        {
            this.faction = faction;
            this.defenseAnchors = defenseAnchors == null
                ? new List<IntVec3>()
                : new List<IntVec3>(defenseAnchors);
            this.delayBeforeAssault = delayBeforeAssault;
            this.attackWhenPlayerBecameEnemy =
                attackWhenPlayerBecameEnemy;
        }

        public override StateGraph CreateGraph()
        {
            EnsureAnchorFallback();

            var graph = new StateGraph();
            var defend = new LordToil_MaidnoidDefendAnchors(
                defenseAnchors);
            graph.StartingToil = defend;

            var defendNonHostile =
                new LordToil_MaidnoidDefendAnchors(defenseAnchors);
            graph.AddToil(defendNonHostile);

            var assault = new LordToil_AssaultColony(
                attackDownedIfStarving: true)
            {
                useAvoidGrid = true
            };
            graph.AddToil(assault);

            var becameNonHostile = new Transition(
                defend,
                defendNonHostile);
            becameNonHostile.AddSource(assault);
            becameNonHostile.AddTrigger(
                new Trigger_BecameNonHostileToPlayer());
            graph.AddTransition(becameNonHostile);

            var becameEnemy = new Transition(
                defendNonHostile,
                attackWhenPlayerBecameEnemy
                    ? (LordToil)assault
                    : defend);
            if (attackWhenPlayerBecameEnemy)
            {
                becameEnemy.AddSource(defend);
            }

            becameEnemy.AddTrigger(new Trigger_BecamePlayerEnemy());
            graph.AddTransition(becameEnemy);

            var beginAssault = new Transition(defend, assault);
            beginAssault.AddTrigger(
                new Trigger_FractionPawnsLost(0.2f));
            beginAssault.AddTrigger(new Trigger_PawnHarmed(0.4f));
            beginAssault.AddTrigger(
                new Trigger_ChanceOnTickInterval(2500, 0.03f));
            beginAssault.AddTrigger(
                new Trigger_TicksPassed(delayBeforeAssault));
            beginAssault.AddTrigger(new Trigger_UrgentlyHungry());
            beginAssault.AddTrigger(
                new Trigger_ChanceOnPlayerHarmNPCBuilding(0.4f));
            beginAssault.AddTrigger(
                new Trigger_OnClamor(ClamorDefOf.Ability));
            beginAssault.AddPostAction(new TransitionAction_WakeAll());

            if (faction?.def?.messageDefendersAttacking != null)
            {
                TaggedString message = faction.def
                    .messageDefendersAttacking
                    .Formatted(
                        faction.def.pawnsPlural,
                        faction.Name,
                        Faction.OfPlayer.def.pawnsPlural)
                    .CapitalizeFirst();
                beginAssault.AddPreAction(
                    new TransitionAction_Message(
                        message,
                        MessageTypeDefOf.ThreatBig));
            }

            graph.AddTransition(beginAssault);
            return graph;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref faction, "faction");
            Scribe_Collections.Look(
                ref defenseAnchors,
                "defenseAnchors",
                LookMode.Value);
            Scribe_Values.Look(
                ref attackWhenPlayerBecameEnemy,
                "attackWhenPlayerBecameEnemy",
                defaultValue: false);
            Scribe_Values.Look(
                ref delayBeforeAssault,
                "delayBeforeAssault",
                25000);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                EnsureAnchorFallback();
            }
        }

        private void EnsureAnchorFallback()
        {
            defenseAnchors ??= new List<IntVec3>();
            if (defenseAnchors.Count == 0)
            {
                defenseAnchors.Add(IntVec3.Zero);
            }
        }
    }

    public sealed class LordToil_MaidnoidDefendAnchors : LordToil
    {
        private const float DefenseRadius = 14f;
        private readonly List<IntVec3> defenseAnchors;

        public override IntVec3 FlagLoc =>
            defenseAnchors != null && defenseAnchors.Count > 0
                ? defenseAnchors[0]
                : IntVec3.Invalid;

        public LordToil_MaidnoidDefendAnchors(
            IEnumerable<IntVec3> defenseAnchors)
        {
            this.defenseAnchors = defenseAnchors == null
                ? new List<IntVec3>()
                : new List<IntVec3>(defenseAnchors);
        }

        public override void UpdateAllDuties()
        {
            if (defenseAnchors == null || defenseAnchors.Count == 0)
            {
                return;
            }

            for (int index = 0; index < lord.ownedPawns.Count; index++)
            {
                Pawn pawn = lord.ownedPawns[index];
                if (pawn?.mindState == null)
                {
                    continue;
                }

                IntVec3 anchor = ClosestAnchor(pawn.Position);
                pawn.mindState.duty = new PawnDuty(
                    DutyDefOf.DefendBase,
                    anchor,
                    DefenseRadius);
            }
        }

        private IntVec3 ClosestAnchor(IntVec3 position)
        {
            IntVec3 best = defenseAnchors[0];
            int bestDistance = position.DistanceToSquared(best);
            for (int index = 1; index < defenseAnchors.Count; index++)
            {
                IntVec3 candidate = defenseAnchors[index];
                int distance = position.DistanceToSquared(candidate);
                if (distance >= bestDistance)
                {
                    continue;
                }

                best = candidate;
                bestDistance = distance;
            }

            return best;
        }
    }
}
