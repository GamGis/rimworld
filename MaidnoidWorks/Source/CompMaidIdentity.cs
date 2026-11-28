using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    public sealed class CompProperties_MaidIdentity : CompProperties
    {
        public MaidProfileDef profile;
        public AbilityDef innateAbility;

        public CompProperties_MaidIdentity() { compClass = typeof(CompMaidIdentity); }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (profile == null) yield return "Missing maid profile.";
            else if (profile.pawnKind?.race != parentDef) yield return "Profile race does not match its identity comp parent.";
        }
    }

    public sealed class CompMaidIdentity : ThingComp
    {
        public MaidProfileDef Profile => ((CompProperties_MaidIdentity)props).profile;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            var ability = ((CompProperties_MaidIdentity)props).innateAbility;
            if (ability != null && parent is Pawn pawn && pawn.abilities != null
                && pawn.abilities.GetAbility(ability) == null)
                pawn.abilities.GainAbility(ability);
            EnableNewRaceWork(parent as Pawn);
        }

        // Mechs only receive race work priorities at creation. A work type added in an update
        // stays at 0 on existing maids, so fill in only the ones that were never set.
        private static void EnableNewRaceWork(Pawn pawn)
        {
            var priorities = pawn?.RaceProps?.mechWorkTypePriorities;
            if (priorities == null || pawn.workSettings == null || !pawn.workSettings.EverWork) return;
            for (int i = 0; i < priorities.Count; i++)
            {
                WorkTypeDef work = priorities[i].def;
                if (work != null && !pawn.WorkTypeIsDisabled(work) && pawn.workSettings.GetPriority(work) == 0)
                    pawn.workSettings.SetPriority(work, priorities[i].priority);
            }
        }

        public override string CompInspectStringExtra()
        {
            if (Profile?.department?.maker == null) return null;
            return "MW_Affiliation".Translate(Profile.department.maker.LabelCap, Profile.department.LabelCap);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (Profile?.department?.maker == null || parent.Faction != Faction.OfPlayer) yield break;
            yield return new Command_Action
            {
                defaultLabel = "MW_OpenDirectory".Translate(),
                defaultDesc = "MW_OpenDirectoryDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get(Profile.portraitPath, false) ?? BaseContent.BadTex,
                action = () => Find.WindowStack.Add(new MaidDirectoryWindow(Profile))
            };
        }
    }
}
