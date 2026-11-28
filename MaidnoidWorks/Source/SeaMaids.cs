using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    // ---------------------------------------------------------------- Orcina: pack hunt
    // Marks one hostile pawn. When Orcina and two different allies of her faction have each landed
    // damage on it before the mark fades, the hunt completes: a bonus blunt hit and a short stun.
    // One completion per mark; a pawn can carry only one mark, whoever placed it.
    public sealed class CompProperties_AbilityPackHunt : CompProperties_AbilityEffect
    {
        public HediffDef markHediff;

        public CompProperties_AbilityPackHunt() { compClass = typeof(CompAbilityEffect_PackHunt); }
    }

    public sealed class CompAbilityEffect_PackHunt : CompAbilityEffect
    {
        private CompProperties_AbilityPackHunt Props => (CompProperties_AbilityPackHunt)props;

        private bool IsQuarry(LocalTargetInfo target)
        {
            Pawn p = target.Pawn;
            return p != null && p.Spawned && !p.Dead && p.HostileTo(parent.pawn)
                && p.health?.hediffSet != null && !p.health.hediffSet.HasHediff(Props.markHediff);
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!IsQuarry(target))
            {
                if (throwMessages)
                    Messages.Message("MW_PackHunt_Invalid".Translate(), target.Pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
            => IsQuarry(target) && base.CanApplyOn(target, dest);

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn quarry = target.Pawn;
            if (!IsQuarry(target)) return;
            Hediff mark = HediffMaker.MakeHediff(Props.markHediff, quarry);
            mark.TryGetComp<HediffComp_PackHuntMark>()?.SetHunter(parent.pawn);
            quarry.health.AddHediff(mark);
            FleckMaker.Static(quarry.Position, quarry.Map, FleckDefOf.PsycastAreaEffect, 1.2f);
        }
    }

    public sealed class HediffCompProperties_PackHuntMark : HediffCompProperties
    {
        public int requiredAllies = 2;
        public float bonusDamage = 25f;
        public float bonusArmorPenetration = 0.3f;
        public int stunTicks = 60;

        public HediffCompProperties_PackHuntMark() { compClass = typeof(HediffComp_PackHuntMark); }
    }

    public sealed class HediffComp_PackHuntMark : HediffComp
    {
        private Pawn hunter;
        private bool hunterHit;
        private List<Pawn> allies = new List<Pawn>();
        private bool complete;
        private bool fired;

        private HediffCompProperties_PackHuntMark Props => (HediffCompProperties_PackHuntMark)props;

        public void SetHunter(Pawn pawn) { hunter = pawn; }

        public override bool CompShouldRemove => base.CompShouldRemove || fired;

        public override string CompLabelInBracketsExtra
            => (hunterHit ? 1 : 0) + allies.Count + "/" + (Props.requiredAllies + 1);

        public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);
            if (complete || totalDamageDealt <= 0f || hunter == null) return;
            if (!(dinfo.Instigator is Pawn attacker)) return;
            if (attacker == hunter) hunterHit = true;
            else if (attacker.Faction != null && attacker.Faction == hunter.Faction && !allies.Contains(attacker)) allies.Add(attacker);
            // Resolved on the next tick: the hediff list is being walked right now.
            if (hunterHit && allies.Count >= Props.requiredAllies) complete = true;
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (!complete || fired) return;
            // The mark is removed by CompShouldRemove after this tick.
            fired = true;
            Pawn quarry = Pawn;
            Pawn source = hunter;
            if (quarry == null || quarry.Dead || !quarry.Spawned) return;
            MoteMaker.ThrowText(quarry.DrawPos, quarry.Map, "MW_PackHunt_Complete".Translate(), new Color(0.45f, 0.85f, 1f));
            var dinfo = new DamageInfo(DamageDefOf.Blunt, Props.bonusDamage, Props.bonusArmorPenetration, -1f, source);
            quarry.TakeDamage(dinfo);
            if (!quarry.Dead) quarry.stances?.stunner?.StunFor(Props.stunTicks, source, false);
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_References.Look(ref hunter, "hunter");
            Scribe_Values.Look(ref hunterHit, "hunterHit");
            Scribe_Values.Look(ref complete, "complete");
            Scribe_Values.Look(ref fired, "fired");
            Scribe_Collections.Look(ref allies, "allies", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (allies == null) allies = new List<Pawn>();
                allies.RemoveAll(p => p == null);
            }
        }
    }

    // ---------------------------------------------------------------- Serrata: abyssal jaws
    // A touch-range bite on one hostile pawn or building. Targets at or below half health (summary
    // health for pawns, hit points for buildings) take 1.5 times the damage. Her own bite damage
    // def doubles damage to buildings, which is also what her ordinary melee uses.
    public sealed class CompProperties_AbilityAbyssalJaws : CompProperties_AbilityEffect
    {
        public DamageDef damageDef;
        public float damage = 28f;
        public float armorPenetration = 0.9f;
        public float woundedThreshold = 0.5f;
        public float woundedFactor = 1.5f;

        public CompProperties_AbilityAbyssalJaws() { compClass = typeof(CompAbilityEffect_AbyssalJaws); }
    }

    public sealed class CompAbilityEffect_AbyssalJaws : CompAbilityEffect
    {
        private CompProperties_AbilityAbyssalJaws Props => (CompProperties_AbilityAbyssalJaws)props;

        private bool IsPrey(LocalTargetInfo target)
        {
            Thing t = target.Thing;
            if (t == null || !t.Spawned || t.Destroyed || !t.HostileTo(parent.pawn)) return false;
            if (t is Pawn p) return !p.Dead;
            return t is Building && t.def.useHitPoints;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!IsPrey(target))
            {
                if (throwMessages)
                    Messages.Message("MW_AbyssalJaws_Invalid".Translate(), target.Thing, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
            => IsPrey(target) && base.CanApplyOn(target, dest);

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Thing prey = target.Thing;
            if (!IsPrey(target)) return;
            float fraction = prey is Pawn p ? p.health.summaryHealth.SummaryHealthPercent
                : (float)prey.HitPoints / Mathf.Max(1, prey.MaxHitPoints);
            float amount = Props.damage * (fraction <= Props.woundedThreshold ? Props.woundedFactor : 1f);
            Vector3 dir = (prey.DrawPos - parent.pawn.DrawPos).normalized;
            var dinfo = new DamageInfo(Props.damageDef ?? DamageDefOf.Bite, amount, Props.armorPenetration,
                dir.AngleFlat(), parent.pawn);
            prey.TakeDamage(dinfo);
            if (prey.Spawned) FleckMaker.ThrowMicroSparks(prey.DrawPos, prey.Map);
        }
    }

    // ---------------------------------------------------------------- Thalassa: deep sea embrace
    // While the self hediff lasts, every non-hostile pawn within the radius carries a short guard
    // hediff (refreshed each pulse) that cuts incoming damage to 70%. The guard reports what its
    // pawn took; the 30% it saved is applied to Thalassa ignoring her armor. Once she has absorbed
    // the cap, the embrace ends early.
    public sealed class HediffCompProperties_DeepSeaEmbrace : HediffCompProperties
    {
        public float radius = 3.9f;
        public HediffDef guardHediff;
        public int guardTicks = 45;
        public int pulseInterval = 30;
        public float absorbCap = 120f;

        public HediffCompProperties_DeepSeaEmbrace() { compClass = typeof(HediffComp_DeepSeaEmbrace); }

        public override IEnumerable<string> ConfigErrors(HediffDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (guardHediff == null) yield return "Deep sea embrace needs its guard hediff.";
        }
    }

    public sealed class HediffComp_DeepSeaEmbrace : HediffComp
    {
        private float absorbed;
        private bool spent;

        public HediffCompProperties_DeepSeaEmbrace Props => (HediffCompProperties_DeepSeaEmbrace)props;

        public override bool CompShouldRemove => base.CompShouldRemove || spent;

        public override string CompLabelInBracketsExtra => Mathf.RoundToInt(absorbed) + "/" + Mathf.RoundToInt(Props.absorbCap);

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            Pulse(true);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn pawn = Pawn;
            if (pawn != null && pawn.IsHashIntervalTick(Props.pulseInterval)) Pulse(pawn.IsHashIntervalTick(Props.pulseInterval * 6));
        }

        private void Pulse(bool fleck)
        {
            Pawn thalassa = Pawn;
            if (spent || thalassa == null || thalassa.Dead || !thalassa.Spawned) return;
            Map map = thalassa.Map;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(thalassa.Position, Props.radius, true))
            {
                if (!cell.InBounds(map)) continue;
                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Pawn other && other != thalassa && !other.Dead && other.health != null && !other.HostileTo(thalassa))
                        Guard(other, thalassa);
                }
            }
            if (fleck) FleckMaker.Static(thalassa.Position, map, FleckDefOf.PsycastAreaEffect, Props.radius);
        }

        private void Guard(Pawn other, Pawn thalassa)
        {
            Hediff guard = other.health.hediffSet.GetFirstHediffOfDef(Props.guardHediff);
            if (guard == null)
            {
                guard = HediffMaker.MakeHediff(Props.guardHediff, other);
                other.health.AddHediff(guard);
            }
            guard.TryGetComp<HediffComp_EmbraceGuard>()?.SetProtector(thalassa);
            HediffComp_Disappears disappears = guard.TryGetComp<HediffComp_Disappears>();
            if (disappears != null) disappears.ticksToDisappear = Props.guardTicks;
        }

        // Called by a guard after its pawn took damage.
        public void Absorb(float amount, Thing instigator)
        {
            Pawn thalassa = Pawn;
            if (spent || amount <= 0f || thalassa == null || thalassa.Dead) return;
            float take = Mathf.Min(amount, Props.absorbCap - absorbed);
            if (take <= 0f) { spent = true; return; }
            absorbed += take;
            var dinfo = new DamageInfo(DamageDefOf.Blunt, take, 0f, -1f, instigator);
            dinfo.SetIgnoreArmor(true);
            // Outer parts only, so a transferred hit never lands straight on her brain or core.
            dinfo.SetBodyRegion(BodyPartHeight.Undefined, BodyPartDepth.Outside);
            thalassa.TakeDamage(dinfo);
            if (absorbed >= Props.absorbCap - 0.01f) spent = true;
        }

        public bool Active => !spent && Pawn != null && !Pawn.Dead;

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref absorbed, "absorbed");
            Scribe_Values.Look(ref spent, "spent");
        }
    }

    public sealed class HediffCompProperties_EmbraceGuard : HediffCompProperties
    {
        public HediffDef embraceHediff;
        public float incomingFactor = 0.7f;

        public HediffCompProperties_EmbraceGuard() { compClass = typeof(HediffComp_EmbraceGuard); }
    }

    public sealed class HediffComp_EmbraceGuard : HediffComp
    {
        private Pawn protector;

        private HediffCompProperties_EmbraceGuard Props => (HediffCompProperties_EmbraceGuard)props;

        public void SetProtector(Pawn pawn) { protector = pawn; }

        public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);
            if (totalDamageDealt <= 0f || protector == null || protector == Pawn || Props.embraceHediff == null) return;
            HediffComp_DeepSeaEmbrace embrace = protector.health?.hediffSet?.GetFirstHediffOfDef(Props.embraceHediff)
                ?.TryGetComp<HediffComp_DeepSeaEmbrace>();
            if (embrace == null || !embrace.Active) return;
            // The pawn took factor x the original; the share Thalassa saved is the rest.
            float saved = totalDamageDealt * (1f - Props.incomingFactor) / Mathf.Max(0.01f, Props.incomingFactor);
            embrace.Absorb(saved, dinfo.Instigator);
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_References.Look(ref protector, "protector");
        }
    }
}
