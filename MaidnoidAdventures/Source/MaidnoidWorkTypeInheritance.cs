using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 결전형이 기본형에서 맡던 생활 역할을 잃지 않도록, 빠진 작업만 합친다.
    /// 원본 모드가 작업 목록을 바꾸면 하드코딩된 사본 없이 새 목록을 따라간다.
    /// </summary>
    internal static class MaidnoidWorkTypeInheritanceUtility
    {
        internal static void CopyMissingWorkTypes(ThingDef source, ThingDef target)
        {
            if (source?.race?.mechEnabledWorkTypes == null || target?.race == null)
            {
                return;
            }

            foreach (WorkTypeDef workType in source.race.mechEnabledWorkTypes)
            {
                EnsureWorkType(target, workType, null);
            }

            if (source.race.mechWorkTypePriorities == null)
            {
                return;
            }

            foreach (MechWorkTypePriority sourcePriority in
                     source.race.mechWorkTypePriorities)
            {
                if (sourcePriority?.def != null)
                {
                    EnsureWorkType(
                        target,
                        sourcePriority.def,
                        sourcePriority.priority);
                }
            }
        }

        internal static void EnsureWorkType(
            ThingDef raceDef,
            WorkTypeDef workType,
            int? priority)
        {
            if (raceDef?.race == null || workType == null)
            {
                return;
            }

            raceDef.race.mechEnabledWorkTypes ??= new List<WorkTypeDef>();
            if (!raceDef.race.mechEnabledWorkTypes.Contains(workType))
            {
                raceDef.race.mechEnabledWorkTypes.Add(workType);
            }

            if (!priority.HasValue)
            {
                return;
            }

            raceDef.race.mechWorkTypePriorities ??=
                new List<MechWorkTypePriority>();
            if (!raceDef.race.mechWorkTypePriorities.Any(entry =>
                    entry?.def == workType))
            {
                raceDef.race.mechWorkTypePriorities.Add(
                    new MechWorkTypePriority
                    {
                        def = workType,
                        priority = priority.Value
                    });
            }
        }
    }

    [StaticConstructorOnStartup]
    internal static class MaidnoidDecisiveWorkTypeInjector
    {
        private static readonly (string BaseDefName, string DecisiveDefName)[]
            InheritancePairs =
            {
                ("Mech_Sortie", "Mech_SortieBuster"),
                ("Mech_Azurtrail", "Mech_DARaven")
            };

        static MaidnoidDecisiveWorkTypeInjector()
        {
            foreach ((string baseDefName, string decisiveDefName) in
                     InheritancePairs)
            {
                ThingDef baseDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    baseDefName);
                ThingDef decisiveDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    decisiveDefName);
                MaidnoidWorkTypeInheritanceUtility.CopyMissingWorkTypes(
                    baseDef,
                    decisiveDef);
            }
        }
    }
}
