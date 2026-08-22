using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MaidnoidCodex
{
    internal enum MaidnoidCodexState
    {
        Unresearched = 0,
        ProductionUnlocked = 1,
        Owned = 2
    }

    internal enum MaidnoidCodexSortMode
    {
        // Legacy saved value. The UI now uses a dedicated research-tier
        // filter and migrates this mode to Name.
        Research = 0,
        Bandwidth = 1,
        Name = 2
    }

    internal enum MaidnoidCodexResearchTier
    {
        All = 0,
        Basic = 1,
        Standard = 2,
        High = 3,
        Ultra = 4,
        // 연구 단계로 오해하기 쉬운 예외 기체를 위한 독립 분류다.
        // 기존 저장의 0~4 값은 바꾸지 않는다.
        Special = 5
    }

    internal sealed class MaidnoidCodexEntry
    {
        public readonly PawnKindDef KindDef;
        public readonly ThingDef ThingDef;
        public readonly string DivisionId;
        public readonly RecipeDef ProductionRecipe;
        public readonly string SerialCode;

        private Texture2D portrait;
        private bool portraitResolved;

        public string DefName => ThingDef.defName;
        public TaggedString Label => ThingDef.LabelCap;
        public string Description => ThingDef.description ?? string.Empty;

        public MaidnoidCodexEntry(
            PawnKindDef kindDef,
            ThingDef thingDef,
            string divisionId,
            RecipeDef productionRecipe)
        {
            KindDef = kindDef;
            ThingDef = thingDef;
            DivisionId = divisionId;
            ProductionRecipe = productionRecipe;
            SerialCode = MaidnoidCodexCatalog.ExtractSerialCode(
                thingDef.defName,
                thingDef.description);
        }

        public Texture2D Portrait
        {
            get
            {
                if (portraitResolved)
                {
                    return portrait;
                }

                portraitResolved = true;
                string path = KindDef.lifeStages?
                    .LastOrDefault(stage => stage?.bodyGraphicData != null)
                    ?.bodyGraphicData?.texPath;
                if (path.NullOrEmpty())
                {
                    return null;
                }

                portrait = ContentFinder<Texture2D>.Get(
                    path + "_south",
                    false)
                    ?? ContentFinder<Texture2D>.Get(path, false);
                return portrait;
            }
        }
    }

    internal static class MaidnoidCodexCatalog
    {
        // 넘버링은 설명문에서 추출하되, 설명이 남의 번호를 언급하거나 자기 번호를 적지 않는 경우가 있어
        // 명시 표를 먼저 본다. 값이 null 이면 "이 기체에는 넘버링을 붙이지 않는다"는 뜻이다.
        private static readonly Dictionary<string, string> SerialCodeOverrides =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // 설명에 자기 번호가 없다.
                { "Mech_Azurtrail", "ST-02" },
                { "Mech_VivianX", "ST-00X" },
                // 설명이 다른 기체의 번호를 언급해 그쪽이 먼저 잡힌다.
                { "Mech_SortieBuster", "ST-01X" },
                // 티키는 넘버링이 없는 기체인데 설명에서 테크레기나(ST-03)를 언급한다.
                { "Mech_Tiki", null }
            };

        // PA 계열도 함께 인식한다. 종전에는 ST 만 봐서 모르건(PA-00)이 본문의 ST-00 을 집었고
        // 마젤란(PA-02)은 아예 추출되지 않았다.
        private static readonly Regex SerialCodePattern = new Regex(
            @"\b(?:ST|PA)-\d{2}[A-Z]?\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // 메이드노이드 판정의 단일 기준. 배터리 등 다른 기능도 이 목록을 본다.
        // 복사본을 만들면 애드온이 늘 때 한쪽만 갱신되어 어긋난다.
        internal static readonly Dictionary<string, string> DivisionsByPackage =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "silversol.consti", "Common" },
                { "silversol.steelvivian", "Vivian" },
                { "silversol.sortie", "Lionheart" },
                { "silversol.marina", "Stormmarine" },
                { "silversol.azur", "Azur" },
                { "silversol.magna", "Magna" }
            };

        // 범용 양산 기체 묶음. 연구 없이 만드는 것이 정상인 유일한 사단이다.
        private const string CommonDivisionId = "Common";

        private static readonly string[] DivisionOrder =
        {
            "Common",
            "Vivian",
            "Lionheart",
            "Stormmarine",
            "Azur",
            "Magna"
        };

        private static readonly HashSet<string> ExcludedDefNames =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Mech_LifterU",
                "Mech_TRUrchin",
                "Mech_ShieldUrchin",
                "Mech_LionettaU",
                "Mech_LionSpawnU",
                "Mech_ThirtyfoxU",
                "Mech_SlagA",
                "Mech_SlagB",
                "Mech_SlagC",
                "Mech_SlagD",
                "Mech_Magdrone",
                "Mech_MagdroneB",
                "Mech_Zerosix"
            };

        // 마그나 포트리스 패키지 전체는 원본의 시험·상점·특수 합류 경로에 속한다.
        //
        // 예전에는 여기에 `Mech_Marina`, `Mech_Phantom` 접두사 목록이 있었다. 그런데 접두사 매칭이라
        // EX 파생형뿐 아니라 **기본형까지** 특수로 끌려갔다. 스톰마리나와 팬텀세일 기본형은
        // `MediumMechanoidRecipe` 를 상속해 `StandardMechtech` 를 요구하는 기본 단계 기체다(사용자 제보).
        //
        // 목록을 고치는 대신 없앴다. EX 파생형은 배양 레시피가 아예 없어서 아래 규칙이
        // 이미 특수로 분류한다. 이름 목록을 유지하면 기체가 늘 때마다 같은 실수를 반복하게 된다.

        private static List<MaidnoidCodexEntry> entries;
        private static Dictionary<string, MaidnoidCodexEntry> entriesByDefName;
        private static readonly Dictionary<ResearchProjectDef, int>
            ResearchDepthCache = new Dictionary<ResearchProjectDef, int>();
        private static readonly Dictionary<ResearchProjectDef,
            MaidnoidCodexResearchTier> ResearchTierCache =
                new Dictionary<ResearchProjectDef,
                    MaidnoidCodexResearchTier>();

        private static readonly Dictionary<string,
            MaidnoidCodexResearchTier> MechtechTiers =
                new Dictionary<string, MaidnoidCodexResearchTier>(
                    StringComparer.Ordinal)
                {
                    { "BasicMechtech", MaidnoidCodexResearchTier.Basic },
                    { "StandardMechtech", MaidnoidCodexResearchTier.Standard },
                    { "HighMechtech", MaidnoidCodexResearchTier.High },
                    { "UltraMechtech", MaidnoidCodexResearchTier.Ultra }
                };

        public static IReadOnlyList<MaidnoidCodexEntry> Entries
        {
            get
            {
                EnsureBuilt();
                return entries;
            }
        }

        // 모든 사단을 한 목록으로 보는 가상 탭.
        //
        // 실제 사단이 아니라 화면에만 존재한다. 어떤 entry 도 이 값을 DivisionId 로 갖지 않으므로
        // 분류 로직(IsSpecial, 정렬, 기즈모 진입 등)은 전혀 건드리지 않아도 된다.
        // 필터하는 쪽에서만 "이 값이면 사단으로 거르지 않는다"고 처리한다.
        public const string AllDivisionId = "All";

        public static IReadOnlyList<string> InstalledDivisions
        {
            get
            {
                EnsureBuilt();
                var installed = DivisionOrder
                    .Where(division => entries.Any(
                        entry => entry.DivisionId == division))
                    .ToList();

                // 사단이 하나뿐이면 전체 탭이 그 탭과 같은 내용이라 의미가 없다.
                if (installed.Count > 1)
                {
                    installed.Insert(0, AllDivisionId);
                }

                return installed;
            }
        }

        // 전체 탭에서 쓰는 사단 순서 비교. 정렬 기준이 같을 때만 갈라 준다.
        public static int CompareDivisionOrder(
            MaidnoidCodexEntry left,
            MaidnoidCodexEntry right)
        {
            return Array.IndexOf(DivisionOrder, left?.DivisionId)
                .CompareTo(Array.IndexOf(DivisionOrder, right?.DivisionId));
        }

        public static bool Contains(string thingDefName)
        {
            if (thingDefName.NullOrEmpty())
            {
                return false;
            }

            EnsureBuilt();
            return entriesByDefName.ContainsKey(thingDefName);
        }

        public static string DivisionLabelKey(string divisionId)
        {
            return "MaidnoidCodex_Division_" + divisionId;
        }

        internal static string ExtractSerialCode(
            string defName,
            string description)
        {
            // 표에 있으면 그 값을 그대로 쓴다. null 도 유효한 값(넘버링 없음)이다.
            if (!defName.NullOrEmpty()
                && SerialCodeOverrides.TryGetValue(defName, out string forced))
            {
                return forced;
            }

            if (description.NullOrEmpty())
            {
                return null;
            }

            Match match = SerialCodePattern.Match(description);
            return match.Success ? match.Value : null;
        }

        private static void EnsureBuilt()
        {
            if (entries != null)
            {
                return;
            }

            var recipeByProduct = new Dictionary<ThingDef, RecipeDef>();
            foreach (RecipeDef recipe in DefDatabase<RecipeDef>
                .AllDefsListForReading)
            {
                ThingDef product = recipe?.ProducedThingDef;
                if (product != null && !recipeByProduct.ContainsKey(product))
                {
                    recipeByProduct.Add(product, recipe);
                }
            }

            entries = new List<MaidnoidCodexEntry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (PawnKindDef kindDef in DefDatabase<PawnKindDef>
                .AllDefsListForReading)
            {
                ThingDef race = kindDef?.race;
                string defName = race?.defName;
                string packageId = kindDef?.modContentPack?.PackageId
                    ?? race?.modContentPack?.PackageId;
                if (race == null
                    || defName.NullOrEmpty()
                    || ExcludedDefNames.Contains(defName)
                    || !seen.Add(defName)
                    || packageId.NullOrEmpty()
                    || !DivisionsByPackage.TryGetValue(
                        packageId,
                        out string divisionId))
                {
                    continue;
                }

                recipeByProduct.TryGetValue(race, out RecipeDef recipe);
                entries.Add(
                    new MaidnoidCodexEntry(
                        kindDef,
                        race,
                        divisionId,
                        recipe));
            }

            entries.Sort((left, right) =>
            {
                int division = Array.IndexOf(
                    DivisionOrder,
                    left.DivisionId).CompareTo(
                        Array.IndexOf(DivisionOrder, right.DivisionId));
                if (division != 0)
                {
                    return division;
                }

                return CompareWithinDivision(
                    left,
                    right,
                    MaidnoidCodexSortMode.Research);
            });
            entriesByDefName = entries.ToDictionary(
                entry => entry.DefName,
                StringComparer.Ordinal);
        }

        internal static int CompareWithinDivision(
            MaidnoidCodexEntry left,
            MaidnoidCodexEntry right,
            MaidnoidCodexSortMode sortMode)
        {
            int primary;
            switch (sortMode)
            {
                case MaidnoidCodexSortMode.Bandwidth:
                    primary = left.ThingDef
                        .GetStatValueAbstract(StatDefOf.BandwidthCost)
                        .CompareTo(right.ThingDef.GetStatValueAbstract(
                            StatDefOf.BandwidthCost));
                    break;
                case MaidnoidCodexSortMode.Name:
                    primary = string.Compare(
                        NormalizeSortLabel(left.Label.ToString()),
                        NormalizeSortLabel(right.Label.ToString()),
                        StringComparison.CurrentCulture);
                    break;
                default:
                    // 실제 배양 레시피가 요구하는 연구 사슬 순서다. 특정 연구 Def 이름을
                    // 하드코딩하지 않아 새 기체도 연구 조건만 올바르면 자동 배치된다.
                    primary = ResearchSortRank(left.ProductionRecipe)
                        .CompareTo(ResearchSortRank(right.ProductionRecipe));
                    break;
            }

            if (primary != 0)
            {
                return primary;
            }

            int serial = CompareSerialCodes(left.SerialCode, right.SerialCode);
            if (serial != 0)
            {
                return serial;
            }

            int label = string.Compare(
                left.Label.ToString(),
                right.Label.ToString(),
                StringComparison.CurrentCulture);
            return label != 0
                ? label
                : string.Compare(
                    left.DefName,
                    right.DefName,
                    StringComparison.Ordinal);
        }

        internal static MaidnoidCodexResearchTier ResearchTier(
            MaidnoidCodexEntry entry)
        {
            if (IsSpecial(entry))
            {
                return MaidnoidCodexResearchTier.Special;
            }

            RecipeDef recipe = entry?.ProductionRecipe;
            if (recipe == null)
            {
                // 직접 배양 레시피나 연구가 없는 기체도 도감에서 사라지지 않게
                // 첫 단계에 둔다.
                return MaidnoidCodexResearchTier.Basic;
            }

            MaidnoidCodexResearchTier tier =
                MaidnoidCodexResearchTier.Basic;
            foreach (ResearchProjectDef project in ResearchProjects(recipe))
            {
                MaidnoidCodexResearchTier projectTier = ResearchTier(
                    project,
                    new HashSet<ResearchProjectDef>());
                if (projectTier > tier)
                {
                    tier = projectTier;
                }
            }

            return tier;
        }

        internal static string ResearchTierLabelKey(
            MaidnoidCodexResearchTier tier)
        {
            switch (tier)
            {
                case MaidnoidCodexResearchTier.Basic:
                    return "MaidnoidCodex_ResearchTierBasic";
                case MaidnoidCodexResearchTier.Standard:
                    return "MaidnoidCodex_ResearchTierStandard";
                case MaidnoidCodexResearchTier.High:
                    return "MaidnoidCodex_ResearchTierHigh";
                case MaidnoidCodexResearchTier.Ultra:
                    return "MaidnoidCodex_ResearchTierUltra";
                case MaidnoidCodexResearchTier.Special:
                    return "MaidnoidCodex_ResearchTierSpecial";
                default:
                    return "MaidnoidCodex_ResearchTierAll";
            }
        }

        private static bool IsSpecial(MaidnoidCodexEntry entry)
        {
            if (entry == null)
            {
                return false;
            }

            if (entry.DivisionId == "Magna")
            {
                return true;
            }

            // 연구로 열 수 없는 기체는 연구 단계 축에 속하지 않는다.
            //
            // 이 판정이 없으면 솔티라이언·라이오네타·댄디라이온처럼 서사로 합류하는 기체가
            // "연구 요구가 없다"는 이유로 기초에 섞인다(사용자 제보). 연구 단계 필터인데
            // 연구가 없는 기체를 첫 단계에 두면 실제로 첫 단계에서 여는 기체와 구분되지 않는다.
            //
            // 다만 Common 사단은 예외다. 그쪽은 "연구 없이 바로 만드는 범용 양산 기체" 묶음이라
            // 연구가 없는 것이 정상이고 기초가 맞는 분류다. 콘스티·스위피·마유미·티키가 그렇다.
            // 나머지 사단은 특정 함선과 인물에 속한 명단이므로, 거기서 연구 없이 나온다면
            // 연구 축이 아니라 서사나 특수 경로로 오는 기체로 본다.
            if (entry.DivisionId == CommonDivisionId)
            {
                return false;
            }

            return !HasResearchGate(entry);
        }

        // 배양 레시피가 있고 그 레시피에 연구 선행이 하나라도 걸려 있는가.
        private static bool HasResearchGate(MaidnoidCodexEntry entry)
        {
            RecipeDef recipe = entry?.ProductionRecipe;
            return recipe != null && ResearchProjects(recipe).Any();
        }

        private static string NormalizeSortLabel(string label)
        {
            if (label.NullOrEmpty())
            {
                return string.Empty;
            }

            // 번역자가 가독성을 위해 넣은 공백·하이픈·따옴표가 가나다/ABC 순서를
            // 바꾸지 않게 실제 문자와 숫자만 비교 키에 남긴다.
            return new string(label.Where(char.IsLetterOrDigit).ToArray());
        }

        private static int ResearchSortRank(RecipeDef recipe)
        {
            if (recipe == null)
            {
                // 직접 배양할 수 없는 기체는 같은 일반/고유 분류의 마지막으로 보낸다.
                return int.MaxValue;
            }

            List<ResearchProjectDef> projects =
                ResearchProjects(recipe).ToList();
            return projects.Count == 0
                ? 0
                : projects.Max(project => ResearchDepth(
                    project,
                    new HashSet<ResearchProjectDef>()));
        }

        private static IEnumerable<ResearchProjectDef> ResearchProjects(
            RecipeDef recipe)
        {
            if (recipe == null)
            {
                yield break;
            }

            var seen = new HashSet<ResearchProjectDef>();
            if (recipe.researchPrerequisite != null
                && seen.Add(recipe.researchPrerequisite))
            {
                yield return recipe.researchPrerequisite;
            }

            if (recipe.researchPrerequisites.NullOrEmpty())
            {
                yield break;
            }

            for (int index = 0;
                index < recipe.researchPrerequisites.Count;
                index++)
            {
                ResearchProjectDef project =
                    recipe.researchPrerequisites[index];
                if (project != null && seen.Add(project))
                {
                    yield return project;
                }
            }
        }

        private static MaidnoidCodexResearchTier ResearchTier(
            ResearchProjectDef project,
            HashSet<ResearchProjectDef> visiting)
        {
            if (project == null)
            {
                return MaidnoidCodexResearchTier.Basic;
            }
            if (MechtechTiers.TryGetValue(
                project.defName,
                out MaidnoidCodexResearchTier knownTier))
            {
                return knownTier;
            }
            if (ResearchTierCache.TryGetValue(project, out var cached))
            {
                return cached;
            }
            if (!visiting.Add(project))
            {
                return MaidnoidCodexResearchTier.Basic;
            }

            MaidnoidCodexResearchTier tier =
                MaidnoidCodexResearchTier.Basic;
            if (!project.prerequisites.NullOrEmpty())
            {
                for (int index = 0;
                    index < project.prerequisites.Count;
                    index++)
                {
                    MaidnoidCodexResearchTier prerequisiteTier =
                        ResearchTier(project.prerequisites[index], visiting);
                    if (prerequisiteTier > tier)
                    {
                        tier = prerequisiteTier;
                    }
                }
            }

            visiting.Remove(project);
            ResearchTierCache[project] = tier;
            return tier;
        }

        private static int ResearchDepth(
            ResearchProjectDef project,
            HashSet<ResearchProjectDef> visiting)
        {
            if (project == null)
            {
                return 0;
            }
            if (ResearchDepthCache.TryGetValue(project, out int cached))
            {
                return cached;
            }
            if (!visiting.Add(project))
            {
                // 잘못 정의된 외부 연구 순환이 있어도 도감 생성 전체를 막지 않는다.
                return 0;
            }

            int depth = 1;
            if (!project.prerequisites.NullOrEmpty())
            {
                depth += project.prerequisites.Max(
                    prerequisite => ResearchDepth(prerequisite, visiting));
            }

            visiting.Remove(project);
            ResearchDepthCache[project] = depth;
            return depth;
        }

        // 넘버링 정렬 규칙. 단순 문자열 비교로는 "PA-02"가 "ST-02"보다 앞서고 파생기가 원본 바로 뒤에
        // 붙어, 아주르 계열이 마젤란 → 아주르트레일 → 대거레이븐 순으로 나왔다.
        //   1) 큰 묶음 순서: 번호 있는 본체 → 번호 없는 기체 → 파생기(끝에 영문자가 붙은 번호).
        //      파생기를 넘버링 없는 기체보다도 뒤에 두어야 대거레이븐이 계열의 진짜 마지막이 된다.
        //   2) 묶음 안에서는 접두어 순서(ST 먼저, PA 나중).
        //   3) 마지막으로 번호 오름차순.
        // 결과: 아주르트레일(ST-02) → 마젤란(PA-02) → 셰퍼디(없음) → 대거레이븐(ST-02X).
        private const int SerialRankBase = 0;
        private const int SerialRankNone = 1;
        private const int SerialRankVariant = 2;

        private static int CompareSerialCodes(string left, string right)
        {
            int leftRank = SerialRank(left);
            int rightRank = SerialRank(right);
            if (leftRank != rightRank)
            {
                return leftRank.CompareTo(rightRank);
            }

            if (leftRank == SerialRankNone)
            {
                // 둘 다 넘버링이 없으면 호출부의 이름 비교로 넘긴다.
                return 0;
            }

            ParseSerialCode(left, out int leftPrefix, out int leftNumber);
            ParseSerialCode(right, out int rightPrefix, out int rightNumber);

            int prefix = leftPrefix.CompareTo(rightPrefix);
            if (prefix != 0)
            {
                return prefix;
            }

            int number = leftNumber.CompareTo(rightNumber);
            return number != 0
                ? number
                : string.Compare(left, right, StringComparison.Ordinal);
        }

        private static int SerialRank(string code)
        {
            if (code.NullOrEmpty())
            {
                return SerialRankNone;
            }

            return char.IsLetter(code[code.Length - 1])
                ? SerialRankVariant
                : SerialRankBase;
        }

        private static void ParseSerialCode(
            string code,
            out int prefixRank,
            out int number)
        {
            prefixRank = code.StartsWith("PA", StringComparison.Ordinal) ? 1 : 0;

            number = int.MaxValue;
            Match digits = Regex.Match(code, @"\d+");
            if (digits.Success
                && int.TryParse(digits.Value, out int parsed))
            {
                number = parsed;
            }
        }
    }
}
