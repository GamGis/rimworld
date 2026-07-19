using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    public static class MechLoversInjectorUtil
    {
        // 맵 위 비금지 인격 주입기 중, 지정 def과 일치하는 것 하나
        public static Thing FindInjector(Pawn worker, ThingDef onlyDef = null)
        {
            if (worker?.Map == null) return null;
            List<Thing> all = worker.Map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t?.def == null) continue;
                if (t.def.GetModExtension<PersonaInjectorExtension>() == null) continue;
                if (onlyDef != null && t.def != onlyDef) continue;
                if (t.IsForbidden(worker)) continue;
                return t;
            }
            return null;
        }

        // 주입 적용 — 들고 온 주입기를 메카에 사용
        public static bool CanApply(Thing injector, Pawn mech)
        {
            PersonaInjectorExtension ext = injector?.def?.GetModExtension<PersonaInjectorExtension>();
            Comp_MechPersonality comp = mech?.TryGetComp<Comp_MechPersonality>();
            if (ext == null || comp == null)
                return false;

            if (ext.personality != null)
                return comp.Personality != ext.personality;

            List<PersonalityDef> all = DefDatabase<PersonalityDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != comp.Personality)
                    return true;
            }

            return false;
        }

        // Keep the final consumption check here as well as in the menu/job.
        // Queued jobs or other callers must not consume a no-op injector.
        public static bool Apply(Pawn worker, Pawn mech)
        {
            Thing carried = worker?.carryTracker?.CarriedThing;
            if (!CanApply(carried, mech))
                return false;

            PersonaInjectorExtension ext = carried?.def?.GetModExtension<PersonaInjectorExtension>();
            Comp_MechPersonality comp = mech?.TryGetComp<Comp_MechPersonality>();
            if (comp != null)
            {
                if (ext?.personality != null) comp.SetPersonality(ext.personality);
                else comp.RerollPersonality();
            }
            carried?.Destroy();

            if (mech != null)
            {
                string pname = comp?.Personality?.LabelCap ?? "";
                Messages.Message("MechLovers_PersonaReroll_Done".Translate(mech.LabelShort, pname),
                    mech, MessageTypeDefOf.PositiveEvent);
            }

            return true;
        }
    }
}
