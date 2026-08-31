using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    public enum GroomType
    {
        Tail,
        Ear,
        Wing,
        Scale,
        Mane,
        Surface,
        Mechanical,
        Web,
        Ritual,
        General
    }

    /// <summary>
    /// 실제 종족 ThingDef에 런타임으로 붙는 손질 정보다.
    /// 종족 지원 목록 자체는 GroomingProfileDef가 소유한다.
    /// </summary>
    public sealed class GroomableExtension : DefModExtension
    {
        public GroomType groomType = GroomType.General;
        public List<GroomType> groomTypes;

        public IEnumerable<GroomType> GroomTypes
        {
            get
            {
                if (groomTypes != null && groomTypes.Count > 0)
                {
                    return groomTypes;
                }

                return new[] { groomType };
            }
        }

        public int TypeCount => groomTypes != null && groomTypes.Count > 0
            ? groomTypes.Count
            : 1;

        public bool HasGroomType(GroomType type)
        {
            return groomTypes != null && groomTypes.Count > 0
                ? groomTypes.Contains(type)
                : groomType == type;
        }

        public void AddTypes(IEnumerable<GroomType> types)
        {
            HashSet<GroomType> combined = new HashSet<GroomType>(GroomTypes);
            if (types != null)
            {
                combined.UnionWith(types);
            }

            groomTypes = combined.OrderBy(type => (int)type).ToList();
            groomType = groomTypes.Count > 0 ? groomTypes[0] : GroomType.General;
        }
    }

    /// <summary>
    /// 선택 종족 모드가 없어도 XML 오류를 내지 않도록 ThingDef 대신 defName 문자열을 쓴다.
    /// 다른 호환 모드도 이 Def를 추가하는 것만으로 손질 유형을 확장할 수 있다.
    /// </summary>
    public sealed class GroomingProfileDef : Def
    {
        public string raceDefName;
        public List<GroomType> groomingTypes;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (raceDefName.NullOrEmpty())
            {
                yield return "raceDefName is required";
            }

            if (groomingTypes == null || groomingTypes.Count == 0)
            {
                yield return "at least one groomingTypes entry is required";
            }
        }
    }

    public static class SpeciesDiversityUtility
    {
        private struct SpeciesCountCache
        {
            public int tick;
            public int count;
        }

        private const int CacheStaleTicks = 250;
        private static readonly Dictionary<long, SpeciesCountCache> CountCache =
            new Dictionary<long, SpeciesCountCache>();
        private static PreceptDef diversityPrecept;

        public static bool HasDiversityPrecept(Pawn pawn)
        {
            if (diversityPrecept == null)
            {
                diversityPrecept = DefDatabase<PreceptDef>.GetNamedSilentFail(
                    "SpeciesDiversity_Precept_SpeciesUnity");
            }

            return pawn?.Ideo != null
                && diversityPrecept != null
                && pawn.Ideo.HasPrecept(diversityPrecept);
        }

        public static int GetSpeciesCount(Map map, Ideo ideo)
        {
            if (map == null || ideo == null)
            {
                return 0;
            }

            long key = ((long)map.uniqueID << 32) | (uint)ideo.id;
            int now = Find.TickManager.TicksGame;
            SpeciesCountCache entry;
            if (CountCache.TryGetValue(key, out entry)
                && now >= entry.tick
                && now - entry.tick < CacheStaleTicks)
            {
                return entry.count;
            }

            HashSet<string> speciesKeys = new HashSet<string>();
            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
            for (int index = 0; index < colonists.Count; index++)
            {
                Pawn other = colonists[index];
                if (!other.IsSlave && !other.IsPrisoner && other.Ideo == ideo)
                {
                    speciesKeys.Add(IdentifySpecies(other));
                }
            }

            int count = speciesKeys.Count;
            CountCache[key] = new SpeciesCountCache { tick = now, count = count };
            return count;
        }

        public static int GetStageIndex(int count)
        {
            if (count <= 1) return 0;
            if (count <= 3) return 1;
            if (count <= 6) return 2;
            if (count <= 10) return 3;
            return 4;
        }

        public static int? GetNextThreshold(int count)
        {
            if (count < 2) return 2;
            if (count < 4) return 4;
            if (count < 7) return 7;
            if (count < 11) return 11;
            return null;
        }

        public static string GetStageLabel(int count)
        {
            ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamedSilentFail(
                "SpeciesDiversity_Thought_SpeciesUnity");
            int stageIndex = GetStageIndex(count);
            if (thought?.stages != null && stageIndex < thought.stages.Count)
            {
                return thought.stages[stageIndex].label.CapitalizeFirst();
            }

            return string.Empty;
        }

        public static List<string> GetSpeciesLabels(Map map, Ideo ideo)
        {
            Dictionary<string, string> labels = new Dictionary<string, string>();
            if (map == null || ideo == null)
            {
                return new List<string>();
            }

            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
            for (int index = 0; index < colonists.Count; index++)
            {
                Pawn pawn = colonists[index];
                if (pawn.IsSlave || pawn.IsPrisoner || pawn.Ideo != ideo)
                {
                    continue;
                }

                string label = pawn.def.LabelCap;
                if (ModsConfig.BiotechActive && pawn.genes?.Xenotype != null)
                {
                    label += " / " + pawn.genes.Xenotype.LabelCap;
                }

                labels[IdentifySpecies(pawn)] = label;
            }

            List<string> result = labels.Values.ToList();
            result.Sort(StringComparer.CurrentCultureIgnoreCase);
            return result;
        }

        private static string IdentifySpecies(Pawn pawn)
        {
            string key = pawn.def.defName;
            if (ModsConfig.BiotechActive && pawn.genes?.Xenotype != null)
            {
                key += "_" + pawn.genes.Xenotype.defName;
            }

            return key;
        }
    }

    public static class GroomingUtility
    {
        private static readonly Dictionary<GroomType, string> InteractionDefNames =
            new Dictionary<GroomType, string>
            {
                { GroomType.Tail, "SpeciesDiversity_Interact_GroomTail" },
                { GroomType.Ear, "SpeciesDiversity_Interact_GroomEar" },
                { GroomType.Wing, "SpeciesDiversity_Interact_GroomWing" },
                { GroomType.Scale, "SpeciesDiversity_Interact_GroomScale" },
                { GroomType.Mane, "SpeciesDiversity_Interact_GroomMane" },
                { GroomType.Surface, "SpeciesDiversity_Interact_GroomSurface" },
                { GroomType.Mechanical, "SpeciesDiversity_Interact_GroomMechanical" },
                { GroomType.Web, "SpeciesDiversity_Interact_GroomWeb" },
                { GroomType.Ritual, "SpeciesDiversity_Interact_GroomRitual" },
                { GroomType.General, "SpeciesDiversity_Interact_GroomGeneral" }
            };

        private static readonly Dictionary<GroomType, string> HediffDefNames =
            new Dictionary<GroomType, string>
            {
                { GroomType.Tail, "SpeciesDiversity_Groomed_Tail" },
                { GroomType.Ear, "SpeciesDiversity_Groomed_Ear" },
                { GroomType.Wing, "SpeciesDiversity_Groomed_Wing" },
                { GroomType.Scale, "SpeciesDiversity_Groomed_Scale" },
                { GroomType.Mane, "SpeciesDiversity_Groomed_Mane" },
                { GroomType.Surface, "SpeciesDiversity_Groomed_Surface" },
                { GroomType.Mechanical, "SpeciesDiversity_Groomed_Mechanical" },
                { GroomType.Web, "SpeciesDiversity_Groomed_Web" },
                { GroomType.Ritual, "SpeciesDiversity_Groomed_Ritual" },
                { GroomType.General, "SpeciesDiversity_Groomed_General" }
            };
        private static readonly HashSet<string> GroomingHediffDefNames =
            new HashSet<string>(HediffDefNames.Values);

        public static InteractionDef GetInteractionDef(GroomType type)
        {
            string defName;
            return InteractionDefNames.TryGetValue(type, out defName)
                ? DefDatabase<InteractionDef>.GetNamedSilentFail(defName)
                : null;
        }

        public static HediffDef GetHediffDef(GroomType type)
        {
            string defName;
            return HediffDefNames.TryGetValue(type, out defName)
                ? DefDatabase<HediffDef>.GetNamedSilentFail(defName)
                : null;
        }

        public static bool HasAnyGroomingEffect(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return false;
            }

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int index = 0; index < hediffs.Count; index++)
            {
                Hediff hediff = hediffs[index];
                if (hediff?.def != null
                    && GroomingHediffDefNames.Contains(hediff.def.defName))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool CanGroom(Pawn initiator, Pawn recipient, GroomType type)
        {
            if (initiator == null
                || recipient == null
                || initiator == recipient
                || initiator.Dead
                || recipient.Dead
                || initiator.Downed
                || recipient.Downed
                || !initiator.Awake()
                || !recipient.Awake()
                || initiator.Drafted
                || initiator.InMentalState
                || recipient.InMentalState
                || initiator.Map == null
                || initiator.Map != recipient.Map
                || !initiator.Spawned
                || !recipient.Spawned
                || initiator.interactions == null
                || recipient.interactions == null
                || initiator.relations == null
                || recipient.relations == null
                || initiator.Ideo == null
                || initiator.Ideo != recipient.Ideo
                || !SpeciesDiversityUtility.HasDiversityPrecept(initiator)
                || !SpeciesDiversityUtility.HasDiversityPrecept(recipient)
                || HasAnyGroomingEffect(recipient))
            {
                return false;
            }

            GroomableExtension extension =
                recipient.def.GetModExtension<GroomableExtension>();
            return extension != null && extension.HasGroomType(type);
        }

        public static string GetTypeLabel(GroomType type)
        {
            return ("SpeciesDiversity_GroomType_" + type).Translate();
        }
    }
}
