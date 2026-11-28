using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    public sealed class CompProperties_AbilityStoredThingCost
        : AbilityCompProperties
    {
        public ThingDef thingDef;
        public int count = 1;

        public CompProperties_AbilityStoredThingCost()
        {
            compClass = typeof(AbilityComp_StoredThingCost);
        }

        public override IEnumerable<string> ConfigErrors(AbilityDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
            {
                yield return error;
            }

            if (thingDef == null)
            {
                yield return "thingDef is null";
            }

            if (count < 1)
            {
                yield return "count must be at least 1";
            }
        }
    }

    public sealed class AbilityComp_StoredThingCost : AbilityComp
    {
        private CompProperties_AbilityStoredThingCost Props =>
            (CompProperties_AbilityStoredThingCost)props;

        public override bool CanCast => base.CanCast && HasEnoughStored();

        public override bool GizmoDisabled(out string reason)
        {
            if (!HasEnoughStored())
            {
                reason = "MaidnoidAdventures_RaidravenAntigrain_NoWarhead"
                    .Translate(Props.thingDef?.LabelCap ?? "?", Props.count);
                return true;
            }

            reason = null;
            return false;
        }

        internal bool TryConsume()
        {
            List<Thing> candidates = StoredCandidates();
            int available = 0;
            for (int index = 0; index < candidates.Count; index++)
            {
                available += candidates[index].stackCount;
            }

            if (available < Props.count)
            {
                return false;
            }

            int remaining = Props.count;
            for (int index = 0; index < candidates.Count && remaining > 0;
                 index++)
            {
                Thing thing = candidates[index];
                int consume = System.Math.Min(remaining, thing.stackCount);
                if (consume >= thing.stackCount)
                {
                    remaining -= thing.stackCount;
                    thing.Destroy(DestroyMode.Vanish);
                }
                else
                {
                    Thing split = thing.SplitOff(consume);
                    remaining -= split.stackCount;
                    split.Destroy(DestroyMode.Vanish);
                }
            }

            return remaining == 0;
        }

        private bool HasEnoughStored()
        {
            int total = 0;
            List<Thing> candidates = StoredCandidates();
            for (int index = 0; index < candidates.Count; index++)
            {
                total += candidates[index].stackCount;
                if (total >= Props.count)
                {
                    return true;
                }
            }

            return false;
        }

        private List<Thing> StoredCandidates()
        {
            Pawn pawn = parent?.pawn;
            Map map = pawn?.Map;
            var result = new List<Thing>();
            List<Thing> listed = Props.thingDef == null
                ? null
                : map?.listerThings?.ThingsOfDef(Props.thingDef);
            if (listed == null)
            {
                return result;
            }

            for (int index = 0; index < listed.Count; index++)
            {
                Thing thing = listed[index];
                if (thing != null
                    && thing.Spawned
                    && !thing.Destroyed
                    && !thing.IsForbidden(pawn)
                    && thing.IsInValidStorage())
                {
                    result.Add(thing);
                }
            }

            return result;
        }
    }

    internal static class RaidravenAntigrainStrikePatches
    {
        internal static void TryInstall(Harmony harmony)
        {
            var target = AccessTools.Method(
                typeof(Ability),
                nameof(Ability.Activate),
                new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo) });
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Ability.Activate was not found; "
                    + "the Raidraven antigrain strike is inactive.");
                return;
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(
                    typeof(RaidravenAntigrainStrikePatches),
                    nameof(ConsumeStoredCostPrefix)));
        }

        private static bool ConsumeStoredCostPrefix(Ability __instance)
        {
            List<AbilityComp> comps = __instance?.comps;
            if (comps == null)
            {
                return true;
            }

            for (int index = 0; index < comps.Count; index++)
            {
                if (!(comps[index] is AbilityComp_StoredThingCost cost))
                {
                    continue;
                }

                if (cost.TryConsume())
                {
                    return true;
                }

                var costProps =
                    (CompProperties_AbilityStoredThingCost)cost.props;
                Messages.Message(
                    "MaidnoidAdventures_RaidravenAntigrain_NoWarhead"
                        .Translate(
                            costProps.thingDef?.LabelCap ?? "?",
                            costProps.count),
                    __instance.pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            return true;
        }
    }
}
