using RimWorld;
using Verse;

namespace MechLovers
{
    [DefOf]
    public static class MechLoversInjectorDefOf
    {
        public static JobDef MechLovers_UsePersonaInjector;

        static MechLoversInjectorDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoversInjectorDefOf));
        }
    }
}
