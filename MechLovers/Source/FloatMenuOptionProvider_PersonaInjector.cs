using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 메카 우클릭 → 인격 재부여기/성격 부여기 사용 (맵에 주입기가 있을 때).
    public class FloatMenuOptionProvider_PersonaInjector : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            if (!MechLoversMod.PersonalitiesOn || !MechLoversMod.PersonaRerollOn) yield break;

            Pawn worker = context.FirstSelectedPawn;
            if (worker == null || clickedPawn == null) yield break;
            if (!clickedPawn.RaceProps.IsMechanoid || clickedPawn.Faction != Faction.OfPlayer) yield break;
            if (!worker.RaceProps.Humanlike || worker.RaceProps.IsMechanoid) yield break;
            if (worker.Map == null) yield break;

            // 사용 가능한 주입기 종류별로 옵션 1개씩
            HashSet<ThingDef> shown = new HashSet<ThingDef>();
            List<Thing> all = worker.Map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t?.def == null) continue;
                PersonaInjectorExtension ext = t.def.GetModExtension<PersonaInjectorExtension>();
                if (ext == null) continue;
                if (t.IsForbidden(worker)) continue;
                if (!shown.Add(t.def)) continue;

                ThingDef injDef = t.def;
                Comp_MechPersonality comp = clickedPawn.TryGetComp<Comp_MechPersonality>();
                bool alreadySamePersonality = ext.personality != null && comp?.Personality == ext.personality;
                string label = ext.personality != null
                    ? "MechLovers_Menu_PersonaApply".Translate(clickedPawn.LabelShort, ext.personality.LabelCap)
                    : "MechLovers_Menu_PersonaReroll".Translate(clickedPawn.LabelShort);

                if (alreadySamePersonality)
                {
                    yield return new FloatMenuOption(
                        label + " (" + "MechLovers_Gizmo_AlreadySameShort".Translate() + ")", null,
                        MenuOptionPriority.High, null, clickedPawn);
                    continue;
                }

                yield return new FloatMenuOption(label, delegate
                {
                    Thing inj = MechLoversInjectorUtil.FindInjector(worker, injDef);
                    if (inj == null) return;
                    Job job = JobMaker.MakeJob(MechLoversInjectorDefOf.MechLovers_UsePersonaInjector, clickedPawn, inj);
                    job.count = 1;
                    worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                }, MenuOptionPriority.High, null, clickedPawn);
            }
        }
    }
}
