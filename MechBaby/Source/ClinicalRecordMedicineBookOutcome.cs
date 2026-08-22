using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace MechBaby
{
    /// <summary>
    /// The clinical record combines research progress with Medicine XP. Vanilla's
    /// research and skill book doers both scribe a dictionary under the label
    /// "values", so the second doer reads the first doer's dictionary on load.
    /// This fixed-skill doer owns a unique node and keeps the two outcomes
    /// save-compatible without patching every book in the game.
    /// </summary>
    public sealed class BookOutcomeProperties_ClinicalMedicine
        : BookOutcomeProperties
    {
        public override Type DoerClass =>
            typeof(BookOutcomeDoerClinicalMedicine);
    }

    public sealed class BookOutcomeDoerClinicalMedicine : BookOutcomeDoer
    {
        private const string SaveLabel = "mechBabyMedicineXpPerTick";

        private static readonly SimpleCurve QualityMaxLevel = new SimpleCurve
        {
            new CurvePoint(0f, 2f),
            new CurvePoint(1f, 5f),
            new CurvePoint(2f, 8f),
            new CurvePoint(3f, 10f),
            new CurvePoint(4f, 12f),
            new CurvePoint(5f, 14f),
            new CurvePoint(6f, 16f)
        };

        private float xpPerTick;

        public override void OnBookGenerated(Pawn author = null)
        {
            xpPerTick = BookUtility.GetSkillExpForQuality(Quality);
        }

        public override bool DoesProvidesOutcome(Pawn reader)
        {
            return CanProgress(reader);
        }

        public override void OnReadingTick(Pawn reader, float factor)
        {
            EnsureValue();
            if (CanProgress(reader))
            {
                reader.skills.GetSkill(SkillDefOf.Medicine)
                    .Learn(xpPerTick * factor);
            }
        }

        public override string GetBenefitsString(Pawn reader = null)
        {
            EnsureValue();
            float adjustedXp = xpPerTick;
            float learnRate = 1f;
            if (reader?.skills != null)
            {
                learnRate = reader.skills.GetSkill(SkillDefOf.Medicine)
                    .LearnRateFactor();
                adjustedXp *= learnRate;
            }

            string text = SkillDefOf.Medicine.LabelCap
                + ": "
                + "XpPerHour".Translate(
                    (adjustedXp * 2500f).ToStringDecimalIfSmall());
            text += " ("
                + "BookMaxLevel".Translate(GetMaxSkillLevel())
                + ")";
            if (!Mathf.Approximately(learnRate, 1f))
            {
                text += " (x"
                    + learnRate.ToStringPercent("0")
                    + " "
                    + "BookLearningModifier".Translate()
                    + ")";
            }

            return " - " + text;
        }

        public override IEnumerable<RulePack> GetTopicRulePacks()
        {
            yield return SkillDefOf.Medicine.generalRules;
        }

        public override void Reset()
        {
            xpPerTick = 0f;
        }

        public override void PostExposeData()
        {
            Scribe_Values.Look(ref xpPerTick, SaveLabel, 0f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                EnsureValue();
            }
        }

        private void EnsureValue()
        {
            if (xpPerTick <= 0f)
            {
                xpPerTick = BookUtility.GetSkillExpForQuality(Quality);
            }
        }

        private bool CanProgress(Pawn reader)
        {
            if (reader?.skills == null)
            {
                return false;
            }

            SkillRecord medicine = reader.skills.GetSkill(SkillDefOf.Medicine);
            return medicine != null
                && !medicine.TotallyDisabled
                && medicine.GetLevel(includeAptitudes: false)
                    < GetMaxSkillLevel();
        }

        private int GetMaxSkillLevel()
        {
            return Mathf.RoundToInt(QualityMaxLevel.Evaluate((int)Quality));
        }
    }
}
