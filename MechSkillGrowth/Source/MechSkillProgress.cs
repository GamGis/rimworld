using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechSkillGrowth
{
    public sealed class MechSkillFactor
    {
        public SkillDef skill;
        public float factor = 1f;
    }

    public sealed class MechSkillGrowthExtension : DefModExtension
    {
        public List<MechSkillFactor> skillFactors;

        public float FactorFor(SkillDef skill)
        {
            MechSkillFactor entry = skillFactors?.FirstOrDefault(item => item?.skill == skill);
            return Mathf.Max(0f, entry?.factor ?? 1f);
        }
    }

    public sealed class CompProperties_MechSkillProgress : CompProperties
    {
        public CompProperties_MechSkillProgress()
        {
            compClass = typeof(Comp_MechSkillProgress);
        }
    }

    public sealed class Comp_MechSkillProgress : ThingComp
    {
        private Dictionary<SkillDef, float> experienceBySkill = new Dictionary<SkillDef, float>();
        private List<MechProtocolDef> installedProtocols = new List<MechProtocolDef>();
        private int nextProtocolAnalysisTick;

        public Pawn Pawn => parent as Pawn;
        public IReadOnlyList<MechProtocolDef> InstalledProtocols => installedProtocols;
        public int NextProtocolAnalysisTick => nextProtocolAnalysisTick;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(
                ref experienceBySkill,
                "skillExperience",
                LookMode.Def,
                LookMode.Value);
            Scribe_Collections.Look(ref installedProtocols, "installedProtocols", LookMode.Def);
            Scribe_Values.Look(ref nextProtocolAnalysisTick, "nextProtocolAnalysisTick");

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                experienceBySkill ??= new Dictionary<SkillDef, float>();
                experienceBySkill = experienceBySkill
                    .Where(pair => pair.Key != null && pair.Value > 0f)
                    .ToDictionary(pair => pair.Key, pair => Mathf.Max(0f, pair.Value));
                installedProtocols ??= new List<MechProtocolDef>();
                installedProtocols = installedProtocols
                    .Where(protocol => protocol != null)
                    .Distinct()
                    .ToList();
            }
        }

        public AcceptanceReport InstallProtocols(IEnumerable<MechProtocolDef> protocols)
        {
            List<MechProtocolDef> values = protocols?
                .Where(protocol => protocol != null)
                .Distinct()
                .ToList() ?? new List<MechProtocolDef>();
            AcceptanceReport report = MechProtocolUtility.CanInstall(Pawn, values);
            if (!report.Accepted)
            {
                return report;
            }

            installedProtocols = values;
            Pawn?.Notify_DisabledWorkTypesChanged();
            return true;
        }

        public bool CanAnalyzeNow => Find.TickManager.TicksGame >= nextProtocolAnalysisTick;

        public void NotifyAnalyzed(int cooldownTicks)
        {
            nextProtocolAnalysisTick = Mathf.Max(
                nextProtocolAnalysisTick,
                Find.TickManager.TicksGame + Mathf.Max(0, cooldownTicks));
        }

        public float TotalExperience(SkillDef skill)
        {
            if (skill == null || experienceBySkill == null)
            {
                return 0f;
            }

            return experienceBySkill.TryGetValue(skill, out float value)
                ? Mathf.Max(0f, value)
                : 0f;
        }

        public int GrowthLevel(SkillDef skill)
        {
            return CalculateLevel(BaseLevel, TotalExperience(skill), out _, out _);
        }

        public void GetProgress(
            SkillDef skill,
            out int level,
            out float experienceIntoLevel,
            out float experienceForNextLevel)
        {
            level = CalculateLevel(
                BaseLevel,
                TotalExperience(skill),
                out experienceIntoLevel,
                out experienceForNextLevel);
        }

        public void Learn(SkillDef skill, float rawExperience)
        {
            Pawn pawn = Pawn;
            if (!MechSkillUtility.CanLearn(pawn, skill) || rawExperience <= 0f)
            {
                return;
            }

            int oldLevel = GrowthLevel(skill);
            int oldEffectiveLevel = Mathf.Clamp(
                oldLevel + MechProtocolUtility.SkillOffset(pawn, skill)
                    + MechSkillUtility.ExternalLevelBonus(pawn),
                0,
                MechSkillUtility.MaxLevel);
            if (oldLevel >= MechSkillUtility.MaxLevel)
            {
                return;
            }

            float factor = pawn.def.GetModExtension<MechSkillGrowthExtension>()?.FactorFor(skill) ?? 1f;
            factor *= MechSkillGrowthMod.Settings?.experienceFactor ?? 1f;
            if (factor <= 0f)
            {
                return;
            }

            float updated = TotalExperience(skill) + rawExperience * factor;
            float maximum = ExperienceNeededToReachLevel(BaseLevel, MechSkillUtility.MaxLevel);
            experienceBySkill[skill] = Mathf.Min(updated, maximum);

            int newLevel = GrowthLevel(skill);
            if (newLevel > oldLevel)
            {
                int newEffectiveLevel = Mathf.Clamp(
                    newLevel + MechProtocolUtility.SkillOffset(pawn, skill)
                        + MechSkillUtility.ExternalLevelBonus(pawn),
                    0,
                    MechSkillUtility.MaxLevel);
                if (newEffectiveLevel > oldEffectiveLevel)
                {
                    NotifyLevelUp(pawn, skill, newEffectiveLevel);
                }
            }
        }

        public float LearningFactor(SkillDef skill)
        {
            Pawn pawn = Pawn;
            float raceFactor = pawn?.def.GetModExtension<MechSkillGrowthExtension>()?.FactorFor(skill) ?? 1f;
            return Mathf.Max(0f, raceFactor) * (MechSkillGrowthMod.Settings?.experienceFactor ?? 1f);
        }

        private int BaseLevel => Mathf.Clamp(Pawn?.RaceProps?.mechFixedSkillLevel ?? 0, 0, MechSkillUtility.MaxLevel);

        private static int CalculateLevel(
            int baseLevel,
            float totalExperience,
            out float experienceIntoLevel,
            out float experienceForNextLevel)
        {
            int level = Mathf.Clamp(baseLevel, 0, MechSkillUtility.MaxLevel);
            float remaining = Mathf.Max(0f, totalExperience);

            while (level < MechSkillUtility.MaxLevel)
            {
                float required = SkillRecord.XpRequiredToLevelUpFrom(level);
                if (remaining < required)
                {
                    experienceIntoLevel = remaining;
                    experienceForNextLevel = required;
                    return level;
                }

                remaining -= required;
                level++;
            }

            experienceIntoLevel = 0f;
            experienceForNextLevel = 0f;
            return MechSkillUtility.MaxLevel;
        }

        private static float ExperienceNeededToReachLevel(int baseLevel, int targetLevel)
        {
            float total = 0f;
            for (int level = Mathf.Clamp(baseLevel, 0, targetLevel); level < targetLevel; level++)
            {
                total += SkillRecord.XpRequiredToLevelUpFrom(level);
            }

            return total;
        }

        private static void NotifyLevelUp(Pawn pawn, SkillDef skill, int level)
        {
            if (!(MechSkillGrowthMod.Settings?.levelUpMessages ?? true))
            {
                return;
            }

            if (pawn.Spawned)
            {
                MoteMaker.ThrowText(
                    pawn.DrawPos,
                    pawn.Map,
                    "MechSkillGrowth_LevelUpMote".Translate(skill.LabelCap, level));
            }

            Messages.Message(
                "MechSkillGrowth_LevelUpMessage".Translate(pawn.LabelShortCap, skill.LabelCap, level),
                pawn,
                MessageTypeDefOf.PositiveEvent,
                historical: false);
        }
    }

    public static class MechSkillUtility
    {
        public const int MaxLevel = 20;
        public const float ExperiencePerWorkTick = 0.1f;
        public const string MaidnoidAdventuresPackageId = "gg.maidnoidadventures";
        public const string MaidnoidAdventuresBonusStatDefName =
            "MaidnoidAdventures_MechSkillLevelOffset";

        private static StatDef maidnoidAdventuresBonusStat;
        private static bool maidnoidAdventuresBonusStatResolved;

        // 인간형 지능을 가진 메카노이드는 제외한다. Mechanoid Sentience 처럼 메카를 정착민으로
        // 바꾸는 모드는 IsMechanoid 를 유지한 인간형 종족을 쓰고, 그 개체는 진짜 기술과 열정을
        // 따로 가진다. 여기서 받아 버리면 성장 창·경험치·프로토콜이 이중으로 붙는다.
        public static bool IsEligible(Pawn pawn)
        {
            return pawn?.RaceProps?.IsMechanoid == true
                && !pawn.RaceProps.Humanlike
                && pawn.Faction == Faction.OfPlayer
                && !pawn.Dead;
        }

        public static bool CanLearn(Pawn pawn, SkillDef skill)
        {
            if (!IsEligible(pawn) || skill == null)
            {
                return false;
            }

            // 일하는 메카의 작업 틱마다 불린다. LINQ와 람다는 호출마다 객체를 만들므로 직접 돈다.
            List<WorkTypeDef> workTypes = pawn.RaceProps.mechEnabledWorkTypes;
            if (workTypes == null)
            {
                return false;
            }

            for (int index = 0; index < workTypes.Count; index++)
            {
                List<SkillDef> relevant = workTypes[index]?.relevantSkills;
                if (relevant != null && relevant.Contains(skill))
                {
                    return true;
                }
            }

            return false;
        }

        public static Comp_MechSkillProgress Progress(Pawn pawn)
        {
            return pawn?.GetComp<Comp_MechSkillProgress>();
        }

        public static int EffectiveLevel(Pawn pawn, SkillDef skill)
        {
            if (pawn?.RaceProps == null)
            {
                return 0;
            }

            int baseLevel = Mathf.Clamp(pawn.RaceProps.mechFixedSkillLevel, 0, MaxLevel);
            if (!IsEligible(pawn))
            {
                return baseLevel;
            }

            int growthLevel = skill == null
                ? baseLevel
                : Progress(pawn)?.GrowthLevel(skill) ?? baseLevel;
            return Mathf.Clamp(
                growthLevel + MechProtocolUtility.SkillOffset(pawn, skill) + ExternalLevelBonus(pawn),
                0,
                MaxLevel);
        }

        public static int ExternalLevelBonus(Pawn pawn)
        {
            if (pawn == null || !ModsConfig.IsActive(MaidnoidAdventuresPackageId))
            {
                return 0;
            }

            if (!maidnoidAdventuresBonusStatResolved)
            {
                maidnoidAdventuresBonusStatResolved = true;
                maidnoidAdventuresBonusStat = DefDatabase<StatDef>.GetNamedSilentFail(
                    MaidnoidAdventuresBonusStatDefName);
            }

            return maidnoidAdventuresBonusStat == null
                ? 0
                : Mathf.RoundToInt(pawn.GetStatValue(maidnoidAdventuresBonusStat));
        }

        public static int EffectiveLevelForBill(Pawn pawn, Bill bill)
        {
            return EffectiveLevel(pawn, bill?.recipe?.workSkill);
        }

        public static int EffectiveLevelForRequirement(Pawn pawn, SkillRequirement requirement)
        {
            return EffectiveLevel(pawn, requirement?.skill);
        }

        public static int EffectiveLevelForWorkType(Pawn pawn, WorkTypeDef workType)
        {
            if (workType?.relevantSkills == null || workType.relevantSkills.Count == 0)
            {
                return EffectiveLevel(pawn, null);
            }

            int result = MaxLevel;
            for (int i = 0; i < workType.relevantSkills.Count; i++)
            {
                result = Mathf.Min(result, EffectiveLevel(pawn, workType.relevantSkills[i]));
            }

            return result;
        }

        public static IEnumerable<SkillDef> LearnableSkills(Pawn pawn)
        {
            if (pawn?.RaceProps?.mechEnabledWorkTypes == null)
            {
                yield break;
            }

            var seen = new HashSet<SkillDef>();
            foreach (WorkTypeDef workType in pawn.RaceProps.mechEnabledWorkTypes)
            {
                if (workType?.relevantSkills == null)
                {
                    continue;
                }

                foreach (SkillDef skill in workType.relevantSkills)
                {
                    if (skill != null && seen.Add(skill))
                    {
                        yield return skill;
                    }
                }
            }
        }
    }
}
