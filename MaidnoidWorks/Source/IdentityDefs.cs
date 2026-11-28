using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidWorks
{
    // Def references are the only affiliation owner. No pawn scans or per-tick state.
    public sealed class MakerDef : Def
    {
        public int sortOrder;
    }

    public sealed class DepartmentDef : Def
    {
        public MakerDef maker;
        public int sortOrder;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (maker == null) yield return "Department must reference a maker.";
        }
    }

    public sealed class MaidProfileDef : Def
    {
        public DepartmentDef department;
        public PawnKindDef pawnKind;
        public RecipeDef gestationRecipe;
        // For units that are never gestated (e.g. Kaira, recovered on a special mission).
        public string acquisition;
        public MaidProfileDef sister;
        public string portraitPath;
        public string role;
        public string greeting;
        public string grade;
        public string talent;
        public string talentDescription;
        public string talentIconPath;
        public int sortOrder;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (department?.maker == null) yield return "Profile must reference a department with a maker.";
            if (pawnKind?.race == null) yield return "Profile must reference a pawn kind with a race.";
            if (gestationRecipe == null && string.IsNullOrEmpty(acquisition)) yield return "Profile must reference its gestation recipe or describe how it is acquired.";
            if (string.IsNullOrEmpty(portraitPath)) yield return "Profile requires a portrait path.";
            if (string.IsNullOrEmpty(role) || string.IsNullOrEmpty(greeting)) yield return "Profile requires a role and greeting.";
            if (sister == this) yield return "A profile cannot be its own sister.";
        }
    }
}
