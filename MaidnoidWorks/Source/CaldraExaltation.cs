using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    // Caldra's battle exaltation and true-form release. This comp is the single owner of the
    // exaltation value, the hediffs that display it, and the pawn kind swap for the true form.
    // Combat is read from the pawn's own attack and harm ticks, so nothing scans the map.
    public sealed class CompProperties_DragonExaltation : CompProperties
    {
        public HediffDef exaltationHediff;
        public HediffDef trueFormHediff;
        public PawnKindDef trueFormKind;
        public float maxExaltation = 100f;
        public int combatWindowTicks = 300;
        public int coolDelayTicks = 600;
        public float gainPerSecond = 2f;
        public float coolPerSecond = 1f;
        public float trueFormDrainInCombatPerSecond = 1.33f;
        public float trueFormDrainIdlePerSecond = 4f;
        public float chargeImpactGain = 10f;
        public float releaseFireRadius = 5.9f;
        public AbilityDef breathAbility;
        public PawnKindDef breathKind;
        public int breathHoldTicks = 45;
        public string releaseIconPath;
        public string revertIconPath;

        public CompProperties_DragonExaltation() { compClass = typeof(CompDragonExaltation); }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (exaltationHediff == null || trueFormHediff == null || trueFormKind == null)
                yield return "Dragon exaltation needs both hediffs and the true form kind.";
            else if (trueFormKind.race != parentDef)
                yield return "True form kind must use the same race.";
        }
    }

    public sealed class CompDragonExaltation : ThingComp
    {
        private const int UpdateTicks = 30;
        private const int SpriteCheckTicks = 6;

        private float exaltation;
        private bool trueForm;
        private int breathSpriteUntilTick = -1;

        private CompProperties_DragonExaltation Props => (CompProperties_DragonExaltation)props;
        private Pawn Pawn => parent as Pawn;

        public float Exaltation => exaltation;
        public bool InTrueForm => trueForm;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            Pawn pawn = Pawn;
            if (pawn == null) return;
            // A corpse resurrected from the true form, or a save edited by hand, keeps the swapped kind.
            if (!trueForm && IsTrueFormKind(pawn.kindDef)) RestoreNormalKind(pawn);
            if (!trueForm) RemoveBreath(pawn);
            else EnsureBreath(pawn);
            SyncHediffs(pawn);
        }

        private bool IsTrueFormKind(PawnKindDef kind)
            => kind != null && (kind == Props.trueFormKind || kind == Props.breathKind);

        public override void CompTickInterval(int delta)
        {
            base.CompTickInterval(delta);
            Pawn pawn = Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead) return;
            if (trueForm && parent.IsHashIntervalTick(SpriteCheckTicks, delta)) UpdateBreathSprite(pawn);
            if (!parent.IsHashIntervalTick(UpdateTicks, delta)) return;

            if (pawn.Downed)
            {
                if (trueForm) EndTrueForm(pawn, false);
                exaltation = 0f;
                SyncHediffs(pawn);
                return;
            }

            int now = Find.TickManager.TicksGame;
            int lastFight = Mathf.Max(pawn.mindState?.lastAttackTargetTick ?? -99999, pawn.mindState?.lastHarmTick ?? -99999);
            int sinceFight = now - lastFight;
            float seconds = UpdateTicks / 60f;
            bool inCombat = sinceFight <= Props.combatWindowTicks;

            if (trueForm)
            {
                float drain = inCombat ? Props.trueFormDrainInCombatPerSecond : Props.trueFormDrainIdlePerSecond;
                exaltation = Mathf.Max(0f, exaltation - drain * seconds);
                if (exaltation <= 0f) EndTrueForm(pawn, true);
            }
            else if (inCombat)
            {
                exaltation = Mathf.Min(Props.maxExaltation, exaltation + Props.gainPerSecond * seconds);
            }
            else if (sinceFight > Props.coolDelayTicks)
            {
                exaltation = Mathf.Max(0f, exaltation - Props.coolPerSecond * seconds);
            }
            SyncHediffs(pawn);
        }

        internal void OnChargeImpact() => AddExaltation(Props.chargeImpactGain);

        // The open-mouth sprite shows while the breath warms up and briefly after it fires.
        internal void OnBreathFired()
        {
            breathSpriteUntilTick = Find.TickManager.TicksGame + Props.breathHoldTicks;
            if (Pawn != null) UpdateBreathSprite(Pawn);
        }

        private bool IsBreathing(Pawn pawn)
        {
            if (Props.breathAbility == null) return false;
            if (Find.TickManager.TicksGame < breathSpriteUntilTick) return true;
            return pawn.stances?.curStance is Stance_Warmup warmup
                && warmup.verb is Verb_CastAbility cast
                && cast.ability?.def == Props.breathAbility;
        }

        private void UpdateBreathSprite(Pawn pawn)
        {
            if (!trueForm || Props.breathKind == null) return;
            PawnKindDef wanted = IsBreathing(pawn) ? Props.breathKind : Props.trueFormKind;
            if (pawn.kindDef == wanted) return;
            pawn.kindDef = wanted;
            RefreshGraphics(pawn);
        }

        private void EnsureBreath(Pawn pawn)
        {
            if (Props.breathAbility != null && pawn.abilities != null && pawn.abilities.GetAbility(Props.breathAbility) == null)
                pawn.abilities.GainAbility(Props.breathAbility);
        }

        private void RemoveBreath(Pawn pawn)
        {
            if (Props.breathAbility != null && pawn.abilities?.GetAbility(Props.breathAbility) != null)
                pawn.abilities.RemoveAbility(Props.breathAbility);
        }

        internal void AddExaltation(float amount)
        {
            if (trueForm) return;
            exaltation = Mathf.Clamp(exaltation + amount, 0f, Props.maxExaltation);
            if (Pawn != null) SyncHediffs(Pawn);
        }

        private void SyncHediffs(Pawn pawn)
        {
            if (pawn.health?.hediffSet == null) return;
            Hediff exalt = pawn.health.hediffSet.GetFirstHediffOfDef(Props.exaltationHediff)
                ?? pawn.health.AddHediff(Props.exaltationHediff);
            // Hediffs at zero severity are removed, so the calm floor is a sliver above zero.
            if (exalt != null) exalt.Severity = Mathf.Max(0.01f, exaltation);

            Hediff form = pawn.health.hediffSet.GetFirstHediffOfDef(Props.trueFormHediff);
            if (trueForm && form == null) pawn.health.AddHediff(Props.trueFormHediff);
            else if (!trueForm && form != null) pawn.health.RemoveHediff(form);
        }

        private bool CanRelease(Pawn pawn, out string reason)
        {
            reason = null;
            if (trueForm) return false;
            if (!pawn.Spawned || pawn.Downed)
            {
                reason = "MW_TrueFormUnavailable".Translate();
                return false;
            }
            if (exaltation < Props.maxExaltation - 0.01f)
            {
                reason = "MW_TrueFormNeedExaltation".Translate(Mathf.FloorToInt(exaltation), Mathf.RoundToInt(Props.maxExaltation));
                return false;
            }
            return true;
        }

        private void BeginTrueForm(Pawn pawn)
        {
            trueForm = true;
            breathSpriteUntilTick = -1;
            pawn.kindDef = Props.trueFormKind;
            RefreshGraphics(pawn);
            SyncHediffs(pawn);
            EnsureBreath(pawn);
            // The release clears the charge cooldown so the dragon can open with it.
            pawn.abilities?.GetAbility(MaidnoidWorksAbilityDefOf.MW_DragonCharge)?.ResetCooldown();
            HealFully(pawn);
            if (pawn.Map != null)
            {
                FleckMaker.Static(pawn.Position, pawn.Map, FleckDefOf.ExplosionFlash, 10f);
                FleckMaker.Static(pawn.Position, pawn.Map, FleckDefOf.PsycastAreaEffect, 6f);
                ReleaseFireBurst(pawn);
            }
            Messages.Message("MW_TrueFormReleased".Translate(pawn.LabelShortCap), pawn, MessageTypeDefOf.PositiveEvent, false);
        }

        // Shedding the polymorph rebuilds the frame: every injury and lost part is restored.
        private static void HealFully(Pawn pawn)
        {
            if (pawn.health?.hediffSet == null) return;
            var hediffs = new List<Hediff>(pawn.health.hediffSet.hediffs);
            for (int i = 0; i < hediffs.Count; i++)
                if (hediffs[i] is Hediff_Injury injury && pawn.health.hediffSet.hediffs.Contains(injury))
                    pawn.health.RemoveHediff(injury);
            for (int i = 0; i < hediffs.Count; i++)
                if (hediffs[i] is Hediff_MissingPart missing && missing.Part != null
                    && pawn.health.hediffSet.hediffs.Contains(missing))
                    pawn.health.RestorePart(missing.Part);
        }

        // Burning fuel bursts around her. Friendly pawns are spared the blast itself,
        // but the fire it leaves can still spread to them.
        private void ReleaseFireBurst(Pawn pawn)
        {
            Map map = pawn.Map;
            var ignored = new List<Thing> { pawn };
            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(pawn.Position, map, Props.releaseFireRadius, true))
                if (thing is Pawn other && other != pawn && !other.HostileTo(pawn)) ignored.Add(other);
            GenExplosion.DoExplosion(pawn.Position, map, Props.releaseFireRadius, DamageDefOf.Flame, pawn,
                preExplosionSpawnThingDef: ThingDefOf.Filth_Fuel, preExplosionSpawnChance: 1f,
                preExplosionSpawnThingCount: 1, applyDamageToExplosionCellsNeighbors: false,
                ignoredThings: ignored, propagationSpeed: 0.6f);
        }

        private void EndTrueForm(Pawn pawn, bool announce)
        {
            trueForm = false;
            exaltation = 0f;
            breathSpriteUntilTick = -1;
            RestoreNormalKind(pawn);
            RemoveBreath(pawn);
            SyncHediffs(pawn);
            if (announce && pawn.Spawned)
                Messages.Message("MW_TrueFormEnded".Translate(pawn.LabelShortCap), pawn, MessageTypeDefOf.NeutralEvent, false);
        }

        private void RestoreNormalKind(Pawn pawn)
        {
            PawnKindDef normal = DefDatabase<PawnKindDef>.AllDefsListForReading.Find(
                k => k.race == parent.def && !IsTrueFormKind(k) && k.defName == parent.def.defName)
                ?? DefDatabase<PawnKindDef>.AllDefsListForReading.Find(k => k.race == parent.def && !IsTrueFormKind(k));
            if (normal != null && pawn.kindDef != normal)
            {
                pawn.kindDef = normal;
                RefreshGraphics(pawn);
            }
        }

        private static void RefreshGraphics(Pawn pawn)
        {
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
        }

        public override void Notify_Killed(Map prevMap, DamageInfo? dinfo = null)
        {
            base.Notify_Killed(prevMap, dinfo);
            Pawn pawn = Pawn;
            if (pawn == null) return;
            trueForm = false;
            exaltation = 0f;
            breathSpriteUntilTick = -1;
            RestoreNormalKind(pawn);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Pawn pawn = Pawn;
            if (pawn == null || pawn.Faction != Faction.OfPlayer || !pawn.Spawned) yield break;
            if (trueForm)
            {
                yield return new Command_Action
                {
                    defaultLabel = "MW_TrueFormRevert".Translate(),
                    defaultDesc = "MW_TrueFormRevertDesc".Translate(),
                    icon = Icon(Props.revertIconPath),
                    action = () => EndTrueForm(pawn, true)
                };
                yield break;
            }

            var release = new Command_Action
            {
                defaultLabel = "MW_TrueFormRelease".Translate(),
                defaultDesc = "MW_TrueFormReleaseDesc".Translate(Mathf.FloorToInt(exaltation), Mathf.RoundToInt(Props.maxExaltation)),
                icon = Icon(Props.releaseIconPath),
                action = () => { if (CanRelease(pawn, out _)) BeginTrueForm(pawn); }
            };
            if (!CanRelease(pawn, out string reason)) release.Disable(reason);
            yield return release;
        }

        private static Texture2D Icon(string path)
            => (path.NullOrEmpty() ? null : ContentFinder<Texture2D>.Get(path, false)) ?? BaseContent.BadTex;

        public override string CompInspectStringExtra()
        {
            if (Pawn == null) return null;
            string key = trueForm ? "MW_ExaltationInspectTrueForm" : "MW_ExaltationInspect";
            return key.Translate(Mathf.FloorToInt(exaltation), Mathf.RoundToInt(Props.maxExaltation)).ToString();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref exaltation, "mwDragonExaltation", 0f);
            Scribe_Values.Look(ref trueForm, "mwDragonTrueForm", false);
            Scribe_Values.Look(ref breathSpriteUntilTick, "mwDragonBreathSpriteUntil", -1);
        }
    }

    // Vanilla fire spew, scaled up for the true form, that also tells the owner comp
    // to hold the open-mouth sprite for a moment after the flames leave.
    public sealed class CompProperties_DragonBreath : CompProperties_AbilityFireSpew
    {
        public CompProperties_DragonBreath() { compClass = typeof(CompAbilityEffect_DragonBreath); }
    }

    public sealed class CompAbilityEffect_DragonBreath : CompAbilityEffect_FireSpew
    {
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            parent.pawn?.GetComp<CompDragonExaltation>()?.OnBreathFired();
        }
    }
}
