using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechSkillGrowth
{
    public sealed class MechProtocolDef : Def
    {
        public SkillDef skill;
        public int skillOffset;
        public int allSkillsOffset;
        public List<StatModifier> statOffsets;
        public List<StatModifier> statFactors;
        public float energyUsageOffset;
        public int complexity = 1;
        public int architeCost;
        public string exclusionTag;
        public string iconPath;
        public bool analysisCandidate = true;

        [Unsaved(false)]
        private Texture2D cachedIcon;

        public Texture2D Icon => cachedIcon ??=
            ContentFinder<Texture2D>.Get(iconPath, reportFailure: false) ?? BaseContent.BadTex;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (complexity < 1)
            {
                yield return $"{defName} has protocol complexity below 1.";
            }

            if (skill == null && skillOffset != 0)
            {
                yield return $"{defName} has a skill offset but no skill.";
            }

            if (skill != null && allSkillsOffset != 0)
            {
                yield return $"{defName} has both a specific skill and an all-skills offset.";
            }

            if (architeCost < 0)
            {
                yield return $"{defName} has a negative archite cost.";
            }

            if (iconPath.NullOrEmpty())
            {
                yield return $"{defName} has no icon path.";
            }
        }
    }

    public static class MechProtocolUtility
    {
        public const float MinimumEnergyFactor = 0.5f;
        public const float MaximumEnergyFactor = 2f;

        public static IReadOnlyList<MechProtocolDef> Installed(Pawn pawn)
        {
            return MechSkillUtility.Progress(pawn)?.InstalledProtocols
                ?? (IReadOnlyList<MechProtocolDef>)System.Array.Empty<MechProtocolDef>();
        }

        public static int SkillOffset(Pawn pawn, SkillDef skill)
        {
            if (skill == null)
            {
                return 0;
            }

            return Installed(pawn)
                .Where(protocol => protocol != null)
                .Sum(protocol => (protocol.skill == skill ? protocol.skillOffset : 0)
                    + protocol.allSkillsOffset);
        }

        public static float EnergyFactor(Pawn pawn)
        {
            float offset = Installed(pawn)
                .Where(protocol => protocol != null)
                .Sum(protocol => protocol.energyUsageOffset);
            return Mathf.Clamp(1f + offset, MinimumEnergyFactor, MaximumEnergyFactor);
        }

        public static int Complexity(IEnumerable<MechProtocolDef> protocols)
        {
            return protocols?.Where(protocol => protocol != null).Sum(protocol => protocol.complexity) ?? 0;
        }

        public static int ArchiteCost(IEnumerable<MechProtocolDef> protocols)
        {
            return protocols?.Where(protocol => protocol != null).Sum(protocol => protocol.architeCost) ?? 0;
        }

        public static AcceptanceReport CanInstall(Pawn pawn, IEnumerable<MechProtocolDef> protocols)
        {
            if (!MechSkillUtility.IsEligible(pawn))
            {
                return "MechSkillGrowth_Protocol_InvalidMech".Translate();
            }

            List<MechProtocolDef> list = protocols?
                .Where(protocol => protocol != null)
                .Distinct()
                .ToList() ?? new List<MechProtocolDef>();
            if (list.Count == 0)
            {
                return "MechSkillGrowth_Protocol_Empty".Translate();
            }

            string duplicateTag = list
                .Where(protocol => !protocol.exclusionTag.NullOrEmpty())
                .GroupBy(protocol => protocol.exclusionTag)
                .FirstOrDefault(group => group.Count() > 1)?.Key;
            if (!duplicateTag.NullOrEmpty())
            {
                return "MechSkillGrowth_Protocol_Conflict".Translate();
            }

            MechProtocolDef unusable = list.FirstOrDefault(protocol =>
                protocol.skill != null && !MechSkillUtility.CanLearn(pawn, protocol.skill));
            if (unusable != null)
            {
                return "MechSkillGrowth_Protocol_UnusableSkill".Translate(unusable.skill.LabelCap);
            }

            return true;
        }

        public static IEnumerable<MechProtocolDef> AnalysisPool(Pawn pawn)
        {
            foreach (MechProtocolDef protocol in DefDatabase<MechProtocolDef>.AllDefsListForReading)
            {
                if (protocol == null || !protocol.analysisCandidate)
                {
                    continue;
                }

                if (protocol.skill == null || MechSkillUtility.CanLearn(pawn, protocol.skill))
                {
                    yield return protocol;
                }
            }
        }

        public static float StatOffset(Pawn pawn, StatDef stat)
        {
            float result = 0f;
            foreach (MechProtocolDef protocol in Installed(pawn))
            {
                if (protocol?.statOffsets == null)
                {
                    continue;
                }

                foreach (StatModifier modifier in protocol.statOffsets)
                {
                    if (modifier?.stat == stat)
                    {
                        result += modifier.value;
                    }
                }
            }

            return result;
        }

        public static float StatFactor(Pawn pawn, StatDef stat)
        {
            float result = 1f;
            foreach (MechProtocolDef protocol in Installed(pawn))
            {
                if (protocol?.statFactors == null)
                {
                    continue;
                }

                foreach (StatModifier modifier in protocol.statFactors)
                {
                    if (modifier?.stat == stat)
                    {
                        result *= modifier.value;
                    }
                }
            }

            return result;
        }
    }

    public sealed class StatPart_MechProtocols : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            if (!(req.Thing is Pawn pawn) || !MechSkillUtility.IsEligible(pawn))
            {
                return;
            }

            if (parentStat == StatDefOf.MechEnergyUsageFactor)
            {
                val *= MechProtocolUtility.EnergyFactor(pawn);
                return;
            }

            val += MechProtocolUtility.StatOffset(pawn, parentStat);
            val *= MechProtocolUtility.StatFactor(pawn, parentStat);
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (!(req.Thing is Pawn pawn) || !MechSkillUtility.IsEligible(pawn)
                || MechProtocolUtility.Installed(pawn).Count == 0)
            {
                return null;
            }

            if (parentStat == StatDefOf.MechEnergyUsageFactor)
            {
                float factor = MechProtocolUtility.EnergyFactor(pawn);
                return Mathf.Approximately(factor, 1f)
                    ? null
                    : "MechSkillGrowth_Protocol_StatExplanation".Translate(factor.ToStringPercent());
            }

            float offset = MechProtocolUtility.StatOffset(pawn, parentStat);
            float statFactor = MechProtocolUtility.StatFactor(pawn, parentStat);
            if (Mathf.Approximately(offset, 0f) && Mathf.Approximately(statFactor, 1f))
            {
                return null;
            }

            string value = !Mathf.Approximately(offset, 0f)
                ? offset.ToStringByStyle(parentStat.toStringStyle, ToStringNumberSense.Offset)
                : statFactor.ToStringPercent();
            return "MechSkillGrowth_Protocol_StatExplanation".Translate(value);
        }
    }

    public sealed class Thing_ProtocolChip : ThingWithComps
    {
        private MechProtocolDef protocol;

        public MechProtocolDef Protocol => protocol;

        public override string LabelNoCount => protocol == null
            ? base.LabelNoCount
            : "MechSkillGrowth_ProtocolChip_Label".Translate(protocol.LabelCap);

        public override Texture UIIconOverride => protocol?.Icon ?? base.UIIconOverride;

        public void Initialize(MechProtocolDef value)
        {
            protocol = value;
        }

        public override void PostMake()
        {
            base.PostMake();
            if (protocol == null)
            {
                bool architeChip = def == MechSkillGrowthDefOf.MSG_ArchiteProtocolChip;
                protocol = DefDatabase<MechProtocolDef>.AllDefsListForReading
                    .Where(definition => architeChip
                        ? definition.architeCost > 0
                        : definition.analysisCandidate)
                    .RandomElementWithFallback();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref protocol, "protocol");
        }

        public override string GetInspectString()
        {
            string value = base.GetInspectString();
            if (protocol == null)
            {
                return value;
            }

            string inspect = "MechSkillGrowth_ProtocolChip_Inspect".Translate(
                protocol.LabelCap,
                protocol.complexity,
                protocol.energyUsageOffset.ToStringPercent("+#;-#;0"));
            if (protocol.architeCost > 0)
            {
                inspect += "\n" + "MechSkillGrowth_ProtocolChip_ArchiteInspect".Translate(protocol.architeCost);
            }

            return value + (value.NullOrEmpty() ? string.Empty : "\n")
                + inspect;
        }
    }

    public sealed class Thing_ProtocolCore : ThingWithComps
    {
        private List<MechProtocolDef> protocols = new List<MechProtocolDef>();

        public IReadOnlyList<MechProtocolDef> Protocols => protocols;

        public override string LabelNoCount => protocols.NullOrEmpty()
            ? base.LabelNoCount
            : "MechSkillGrowth_ProtocolCore_Label".Translate(protocols.Count);

        public void Initialize(IEnumerable<MechProtocolDef> values)
        {
            protocols = values?.Where(value => value != null).Distinct().ToList()
                ?? new List<MechProtocolDef>();
        }

        public override void PostMake()
        {
            base.PostMake();
            if (protocols.NullOrEmpty())
            {
                MechProtocolDef random = DefDatabase<MechProtocolDef>.AllDefsListForReading
                    .Where(definition => definition.analysisCandidate)
                    .RandomElementWithFallback();
                if (random != null)
                {
                    protocols.Add(random);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref protocols, "protocols", LookMode.Def);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                protocols ??= new List<MechProtocolDef>();
                protocols = protocols.Where(value => value != null).Distinct().ToList();
            }
        }

        public override string GetInspectString()
        {
            string value = base.GetInspectString();
            if (protocols.NullOrEmpty())
            {
                return value;
            }

            return value + (value.NullOrEmpty() ? string.Empty : "\n")
                + "MechSkillGrowth_ProtocolCore_Inspect".Translate(
                    protocols.Select(protocol => protocol.LabelCap.ToString()).ToCommaList(),
                    MechProtocolUtility.Complexity(protocols),
                    Mathf.Clamp(1f + protocols.Sum(protocol => protocol.energyUsageOffset),
                        MechProtocolUtility.MinimumEnergyFactor,
                        MechProtocolUtility.MaximumEnergyFactor).ToStringPercent());
        }
    }
}
