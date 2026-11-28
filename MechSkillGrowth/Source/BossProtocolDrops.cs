using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechSkillGrowth
{
    public sealed class CompProperties_BossProtocolDrop : CompProperties
    {
        public float chance;

        public CompProperties_BossProtocolDrop()
        {
            compClass = typeof(CompBossProtocolDrop);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
            {
                yield return error;
            }

            if (chance < 0f || chance > 1f)
            {
                yield return $"{parentDef?.defName} has a boss protocol drop chance outside 0..1.";
            }
        }
    }

    public sealed class CompBossProtocolDrop : ThingComp
    {
        private bool dropRolled;

        private CompProperties_BossProtocolDrop Props =>
            (CompProperties_BossProtocolDrop)props;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref dropRolled, "architeProtocolDropRolled");
        }

        public override IEnumerable<ThingDefCountClass> GetAdditionalLeavings(
            Map map, DestroyMode mode)
        {
            if (dropRolled || mode != DestroyMode.KillFinalize || map == null)
            {
                yield break;
            }

            dropRolled = true;
            if (!parent.HostileTo(Faction.OfPlayer)
                || MechSkillGrowthDefOf.MSG_ArchiteProtocolChip == null
                || !Rand.Chance(Props.chance))
            {
                yield break;
            }

            yield return new ThingDefCountClass(
                MechSkillGrowthDefOf.MSG_ArchiteProtocolChip, 1);
        }
    }
}
