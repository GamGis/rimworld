using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    internal enum MaidnoidCodexState
    {
        Unknown = 0,
        Encountered = 1,
        ResearchPending = 2,
        ProductionUnlocked = 3,
        Owned = 4
    }

    internal sealed class MaidnoidCodexEntry
    {
        public readonly PawnKindDef KindDef;
        public readonly ThingDef ThingDef;
        public readonly string DivisionId;
        public readonly bool Named;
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
            bool named,
            RecipeDef productionRecipe)
        {
            KindDef = kindDef;
            ThingDef = thingDef;
            DivisionId = divisionId;
            Named = named;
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
                // 원작자 요청에 따라 인격체 마그나(Mech_Magna)는 남기고,
                // 결전병기 본체만 도감에서 제외한다. 독립 MaidnoidCodex와
                // 같은 기준을 사용해 일반/시나리오 모드에서 다르게 새지 않게 한다.
                "Mech_Zerosix"
            };

        private static readonly HashSet<string> NamedDefNames =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Mech_Steelvivian",
                "Mech_VivianX",
                "Mech_Grace",
                "Mech_CChariot",
                "Mech_TechRegina",
                "Mech_Sortie",
                "Mech_SortieBuster",
                "Mech_Azurtrail",
                "Mech_DARaven",
                "Mech_Magellan",
                "Mech_Shepherdi",
                "Mech_Marina",
                "Mech_MarinaX",
                "Mech_Phantomsail",
                "Mech_PhantomX",
                "Mech_Seiren",
                "Mech_Magna",
                "Mech_Morgan",
                "Mech_VivianX",
                "Mech_Chaser",
                "Maid_Galatin",
                "Maid_Failnot",
                "Maid_Arondight"
            };

        private static List<MaidnoidCodexEntry> entries;
        private static Dictionary<string, MaidnoidCodexEntry> entriesByDefName;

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
        // 분류 로직(정렬, 기즈모 진입 등)은 전혀 건드리지 않아도 된다.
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
            return "MaidnoidAdventures_Codex_Division_" + divisionId;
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
                        NamedDefNames.Contains(defName),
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

                int named = left.Named.CompareTo(right.Named);
                if (named != 0)
                {
                    return named;
                }

                int serial = CompareSerialCodes(
                    left.SerialCode,
                    right.SerialCode);
                return serial != 0
                    ? serial
                    : string.Compare(
                        left.Label.ToString(),
                        right.Label.ToString(),
                        StringComparison.CurrentCulture);
            });
            entriesByDefName = entries.ToDictionary(
                entry => entry.DefName,
                StringComparer.Ordinal);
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

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private List<string> discoveredMaidnoidDefNames =
            new List<string>();

        internal bool HasDiscoveredMaidnoid(string thingDefName)
        {
            return !thingDefName.NullOrEmpty()
                && discoveredMaidnoidDefNames.Contains(thingDefName);
        }

        internal bool DiscoverMaidnoid(string thingDefName)
        {
            if (!MaidnoidCodexCatalog.Contains(thingDefName)
                || discoveredMaidnoidDefNames.Contains(thingDefName))
            {
                return false;
            }

            discoveredMaidnoidDefNames.Add(thingDefName);
            return true;
        }

        private void ExposeMaidnoidCodex()
        {
            Scribe_Collections.Look(
                ref discoveredMaidnoidDefNames,
                "discoveredMaidnoidDefNames",
                LookMode.Value);
            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            discoveredMaidnoidDefNames ??= new List<string>();
            var unique = new HashSet<string>(StringComparer.Ordinal);
            discoveredMaidnoidDefNames.RemoveAll(
                defName => defName.NullOrEmpty() || !unique.Add(defName));
        }

        private void FinalizeMaidnoidCodex()
        {
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                List<Pawn> pawns = PawnsFinder.All_AliveOrDead;
                if (pawns == null)
                {
                    return;
                }

                for (int index = 0; index < pawns.Count; index++)
                {
                    Pawn pawn = pawns[index];
                    if (pawn == null
                        || (!pawn.Spawned
                            && pawn.Faction != Faction.OfPlayer))
                    {
                        continue;
                    }

                    DiscoverMaidnoid(pawn.def?.defName);
                }
            });
        }
    }

    internal static class MaidnoidCodexUtility
    {
        public static void Discover(string thingDefName)
        {
            MaidnoidCampaignUtility.Progress?.DiscoverMaidnoid(thingDefName);
        }

        public static MaidnoidCodexState GetState(
            MaidnoidCodexEntry entry,
            int ownedCount)
        {
            if (ownedCount > 0)
            {
                return MaidnoidCodexState.Owned;
            }

            if (IsProductionUnlocked(entry))
            {
                return MaidnoidCodexState.ProductionUnlocked;
            }

            if (IsStoryProductionAuthorized(entry))
            {
                return MaidnoidCodexState.ResearchPending;
            }

            return MaidnoidCampaignUtility.Progress
                    ?.HasDiscoveredMaidnoid(entry.DefName) == true
                ? MaidnoidCodexState.Encountered
                : MaidnoidCodexState.Unknown;
        }

        // 생산 가능 판정.
        //   시나리오 모드는 장 진행이 생산을 통제한다. 고유 인격 기체도 명시적인 생산 규칙과
        //   마일스톤이 있으면 한 기체 배양 대상으로 표시하고, 규칙이 없는 서사 합류 기체만 제외한다.
        //   일반 모드에는 장 진행이 없으므로 그 조건을 모두 빼고 연구 완료 여부만 본다.
        //   즉 원작 모드가 정한 배양 레시피의 연구 선행 조건이 그대로 기준이 된다(사용자 결정 2026-08-02).
        public static bool IsProductionUnlocked(MaidnoidCodexEntry entry)
        {
            RecipeDef recipe = entry?.ProductionRecipe;
            if (recipe == null)
            {
                return false;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario == true)
            {
                if (MaidnoidProductionPolicy
                    .IsTransformationOnlyRecipe(recipe))
                {
                    return false;
                }

                if (MaidnoidProductionPolicy.TryGetRequiredMilestone(
                        entry.ThingDef,
                        out MaidnoidMilestone milestone))
                {
                    return campaign.HasMilestone(milestone)
                        && recipe.AvailableNow;
                }

                if (MaidnoidProductionPolicy
                    .IsLineageProductionUnlocked(recipe))
                {
                    return recipe.AvailableNow;
                }

                if (entry.Named && entry.DefName != "Mech_Seiren")
                {
                    return false;
                }

                if (MaidnoidProductionPolicy.ManagesRecipe(recipe))
                {
                    return false;
                }
            }

            return recipe.AvailableNow;
        }

        public static bool IsStoryProductionAuthorized(
            MaidnoidCodexEntry entry)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            return campaign?.IsScenario == true
                && entry?.ProductionRecipe != null
                && !MaidnoidProductionPolicy.IsTransformationOnlyRecipe(
                    entry.ProductionRecipe)
                && ((MaidnoidProductionPolicy.TryGetRequiredMilestone(
                        entry.ThingDef,
                        out MaidnoidMilestone milestone)
                    && campaign.HasMilestone(milestone))
                    || MaidnoidProductionPolicy
                        .IsLineageProductionUnlocked(
                            entry.ProductionRecipe));
        }

        public static string RequiredResearchLabel(
            MaidnoidCodexEntry entry)
        {
            RecipeDef recipe = entry?.ProductionRecipe;
            if (recipe == null)
            {
                return "MaidnoidAdventures_Codex_ResearchUnknown"
                    .Translate();
            }

            var requirements = new List<ResearchProjectDef>();
            if (recipe.researchPrerequisite != null)
            {
                requirements.Add(recipe.researchPrerequisite);
            }
            if (!recipe.researchPrerequisites.NullOrEmpty())
            {
                requirements.AddRange(recipe.researchPrerequisites);
            }

            List<ResearchProjectDef> unique = requirements
                .Where(project => project != null)
                .Distinct()
                .ToList();
            List<ResearchProjectDef> unfinished = unique
                .Where(project => !project.IsFinished)
                .ToList();
            List<ResearchProjectDef> shown = unfinished.Count > 0
                ? unfinished
                : unique;
            return shown.Count > 0
                ? shown.Select(project => project.LabelCap.ToString())
                    .ToCommaList()
                : "MaidnoidAdventures_Codex_ResearchUnknown"
                    .Translate();
        }

        public static Dictionary<string, int> SnapshotOwnedCounts()
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Pawn pawn in SnapshotOwnedPawns())
            {
                AddOwnedCount(counts, pawn.def.defName);

                // 결전형은 기본형의 기억과 인격을 유지한 한 기체다. 실제 PawnDef는
                // 결전형 하나뿐이어도 도감에서는 획득한 두 외형을 모두 보유로 표시한다.
                MaidnoidFormPair pair = MaidnoidFormSwitchUtility.FindPair(
                    pawn, out bool isDecisive);
                if (isDecisive && pair != null)
                {
                    AddOwnedCount(counts, pair.BaseDefName);
                }
            }

            return counts;
        }

        private static void AddOwnedCount(
            Dictionary<string, int> counts,
            string defName)
        {
            if (defName.NullOrEmpty())
            {
                return;
            }

            counts.TryGetValue(defName, out int count);
            MaidnoidCodexEntry entry = MaidnoidCodexCatalog.Entries
                .FirstOrDefault(candidate => candidate.DefName == defName);
            counts[defName] = entry?.Named == true ? 1 : count + 1;
        }

        public static Pawn FindOwnedPawn(string defName)
        {
            return SnapshotOwnedPawns().FirstOrDefault(
                pawn => pawn.def?.defName == defName);
        }

        // 보유 기체 목록. 두 출처를 합치고 폰 단위로 중복을 제거한다.
        //
        //   PawnsFinder 의 넓은 컬렉션(All_AliveOrDead 등)은 같은 폰을 여러 번 담는다. 특히
        //   AllMapsWorldAndTemporary_AliveOrDead 는 Find.CurrentGravship.Pawns 를 두 번 AddRange 하고
        //   맵 목록과도 겹쳐, 중력함 저장에서 한 기체가 3기로 집계됐다(바닐라 디컴파일로 확인).
        //   그래서 좁은 컬렉션을 쓰되, 그쪽에는 비행 중인 중력함 탑승 인원이 빠져 있으므로
        //   CurrentGravship 을 따로 더한다. 착륙 상태에서는 두 출처가 겹치지만 HashSet 이 걸러 준다.
        private static List<Pawn> SnapshotOwnedPawns()
        {
            var result = new List<Pawn>();
            var seen = new HashSet<Pawn>();

            AddOwnedPawns(
                PawnsFinder
                    .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction,
                result,
                seen);
            AddOwnedPawns(Find.CurrentGravship?.Pawns, result, seen);

            return result;
        }

        // Gravship.Pawns 가 IEnumerable 이라 인덱스 순회 대신 foreach 를 쓴다.
        // 도감을 열 때만 부르는 경로라 열거자 비용은 문제되지 않는다.
        private static void AddOwnedPawns(
            IEnumerable<Pawn> pawns,
            List<Pawn> result,
            HashSet<Pawn> seen)
        {
            if (pawns == null)
            {
                return;
            }

            foreach (Pawn pawn in pawns)
            {
                if (pawn == null
                    || pawn.Dead
                    || pawn.Faction != Faction.OfPlayer
                    || !seen.Add(pawn)
                    || !MaidnoidCodexCatalog.Contains(pawn.def?.defName))
                {
                    continue;
                }

                result.Add(pawn);
            }
        }
    }

    public sealed class Dialog_MaidnoidCodex : Window
    {
        private const float CardWidth = 112f;
        private const float CardHeight = 136f;
        private const float CardGap = 10f;
        private const float NamedStripHeight = 184f;

        private static readonly Color UnknownColor = Color.black;
        private static readonly Color EncounteredColor =
            new Color(0.36f, 0.36f, 0.36f, 1f);
        private static readonly Color ResearchPendingColor =
            new Color(0.43f, 0.43f, 0.43f, 1f);
        // 배양은 열렸지만 아직 한 기도 보유하지 않은 상태. 보유중과 같은 흰색이면 구분이 되지 않으므로
        // 절반 밝기로 낮춘다. 조우(0.36)보다는 밝아 미조우 → 조우 → 배양 가능 → 보유 순으로 읽힌다.
        private static readonly Color ProductionColor =
            new Color(0.5f, 0.5f, 0.5f, 1f);
        private static readonly Color OwnedColor = Color.white;
        private static readonly Color ProductionBorder =
            new Color(0.25f, 0.62f, 0.95f, 1f);
        private static readonly Color ResearchPendingBorder =
            new Color(0.72f, 0.58f, 0.28f, 1f);
        private static readonly Color OwnedBorder =
            new Color(0.95f, 0.72f, 0.25f, 1f);

        private string selectedDivision;
        private MaidnoidCodexEntry selectedEntry;
        private Vector2 massScroll;
        private Vector2 namedScroll;
        private Vector2 detailScroll;
        private string searchQuery = string.Empty;
        private string tagInput = string.Empty;
        private Dictionary<string, int> ownedCounts =
            new Dictionary<string, int>();

        public override Vector2 InitialSize => new Vector2(1320f, 790f);

        // 기즈모로 열었을 때 그 기체를 바로 펼쳐 주기 위한 진입 대상.
        private readonly string focusDefName;

        public Dialog_MaidnoidCodex()
            : this(null)
        {
        }

        public Dialog_MaidnoidCodex(string focusDefName)
        {
            this.focusDefName = focusDefName;
            doCloseX = true;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            draggable = true;
            onlyOneOfTypeAllowed = true;
        }

        public override void PreOpen()
        {
            base.PreOpen();
            IReadOnlyList<string> divisions =
                MaidnoidCodexCatalog.InstalledDivisions;

            if (FocusEntry(focusDefName))
            {
                return;
            }

            if (selectedDivision.NullOrEmpty()
                || !divisions.Contains(selectedDivision))
            {
                selectedDivision = divisions.FirstOrDefault();
            }

            RefreshSnapshot();
        }

        // 이미 열려 있는 창을 다른 기체로 갈아 끼울 때 쓴다.
        // 같은 기체를 다시 눌렀으면 false 를 돌려 호출부가 창을 닫게 한다.
        public bool TryFocusEntry(string defName)
        {
            if (selectedEntry != null && selectedEntry.DefName == defName)
            {
                return false;
            }

            return FocusEntry(defName);
        }

        // 대상 기체의 계열 탭을 열고 카드를 선택한다.
        // 미조우 기체는 정체를 감춰야 하므로 계열만 맞추고 선택은 비운다.
        private bool FocusEntry(string defName)
        {
            if (defName.NullOrEmpty())
            {
                return false;
            }

            MaidnoidCodexEntry focus = MaidnoidCodexCatalog.Entries
                .FirstOrDefault(entry => entry.DefName == defName);
            if (focus == null
                || !MaidnoidCodexCatalog.InstalledDivisions
                    .Contains(focus.DivisionId))
            {
                return false;
            }

            selectedDivision = focus.DivisionId;
            RefreshSnapshot();
            selectedEntry = MaidnoidCodexUtility.GetState(
                    focus,
                    OwnedCount(focus.DefName)) == MaidnoidCodexState.Unknown
                ? null
                : focus;
            massScroll = Vector2.zero;
            namedScroll = Vector2.zero;
            detailScroll = Vector2.zero;
            return true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            float returnButtonWidth =
                MaidnoidCampaignUtility.Progress?.IsScenario == true
                    ? 190f
                    : 0f;
            float networkButtonWidth =
                returnButtonWidth > 0f && MaidnoidOperationsNetwork.Enabled
                    ? 150f
                    : 0f;
            Widgets.Label(
                new Rect(
                    inRect.x,
                    inRect.y,
                    inRect.width - returnButtonWidth - networkButtonWidth - 16f,
                    32f),
                "MaidnoidAdventures_Codex_Title".Translate());

            if (networkButtonWidth > 0f
                && Widgets.ButtonText(
                    new Rect(
                        inRect.xMax - returnButtonWidth - networkButtonWidth - 8f,
                        inRect.y,
                        networkButtonWidth,
                        32f),
                    "MaidnoidAdventures_Network_Open".Translate()))
            {
                MaidnoidOperationsNetwork.Open();
            }

            if (returnButtonWidth > 0f
                && Widgets.ButtonText(
                    new Rect(
                        inRect.xMax - returnButtonWidth,
                        inRect.y,
                        returnButtonWidth,
                        32f),
                    "MaidnoidAdventures_Return_Status_Button".Translate()))
            {
                MaidnoidCampaignUtility.Progress
                    ?.OpenOrbitalReturnStatus();
            }

            DrawDivisionTabs(
                new Rect(inRect.x, inRect.y + 38f, inRect.width, 36f));

            Rect body = new Rect(
                inRect.x,
                inRect.y + 82f,
                inRect.width,
                inRect.height - 82f);
            float detailWidth = Mathf.Clamp(body.width * 0.29f, 330f, 390f);
            Rect collectionRect = new Rect(
                body.x,
                body.y,
                body.width - detailWidth - 12f,
                body.height);
            Rect detailRect = new Rect(
                collectionRect.xMax + 12f,
                body.y,
                detailWidth,
                body.height);

            DrawCollection(collectionRect);
            DrawDetails(detailRect);
        }

        private void DrawDivisionTabs(Rect rect)
        {
            IReadOnlyList<string> divisions =
                MaidnoidCodexCatalog.InstalledDivisions;
            if (divisions.Count == 0)
            {
                return;
            }

            float width = (rect.width - (divisions.Count - 1) * 6f)
                / divisions.Count;
            for (int index = 0; index < divisions.Count; index++)
            {
                string division = divisions[index];
                Rect tabRect = new Rect(
                    rect.x + index * (width + 6f),
                    rect.y,
                    width,
                    rect.height);
                bool selected = division == selectedDivision;
                Widgets.DrawBoxSolid(
                    tabRect,
                    selected
                        ? new Color(0.16f, 0.19f, 0.24f, 1f)
                        : new Color(0.27f, 0.22f, 0.15f, 1f));
                Widgets.DrawBox(tabRect);
                if (!selected && Mouse.IsOver(tabRect))
                {
                    Widgets.DrawHighlight(tabRect);
                }

                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(
                    tabRect,
                    MaidnoidCodexCatalog
                        .DivisionLabelKey(division)
                        .Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;

                if (Widgets.ButtonInvisible(tabRect))
                {
                    selectedDivision = division;
                    selectedEntry = null;
                    massScroll = Vector2.zero;
                    namedScroll = Vector2.zero;
                }
            }
        }

        private void DrawCollection(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(12f);
            // 전체 탭은 사단으로 거르지 않는다. Entries 가 이미 사단 순으로 정렬되어 있어
            // 목록에서도 사단별로 묶여 나온다.
            bool allDivisions =
                selectedDivision == MaidnoidCodexCatalog.AllDivisionId;
            List<MaidnoidCodexEntry> divisionEntries =
                MaidnoidCodexCatalog.Entries
                    .Where(entry => allDivisions
                        || entry.DivisionId == selectedDivision)
                    .Where(entry => MaidnoidCodexTags.MatchesSearch(
                        entry,
                        MaidnoidCodexUtility.GetState(
                            entry,
                            OwnedCount(entry.DefName)),
                        searchQuery))
                    .ToList();
            List<MaidnoidCodexEntry> massEntries = divisionEntries
                .Where(entry => !entry.Named)
                .ToList();
            List<MaidnoidCodexEntry> namedEntries = divisionEntries
                .Where(entry => entry.Named)
                .ToList();

            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(inner.x, inner.y, inner.width, 24f),
                "MaidnoidAdventures_Codex_MassProduced".Translate());
            int known = divisionEntries.Count(entry =>
                MaidnoidCodexUtility.GetState(
                    entry,
                    OwnedCount(entry.DefName)) != MaidnoidCodexState.Unknown);
            int owned = divisionEntries.Count(entry =>
                OwnedCount(entry.DefName) > 0);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(
                new Rect(inner.x, inner.y + 2f, inner.width, 22f),
                "MaidnoidAdventures_Codex_Progress".Translate(
                    known,
                    divisionEntries.Count,
                    owned));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            DrawSearchBar(
                new Rect(inner.x, inner.y + 26f, inner.width, 26f));

            if (divisionEntries.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(
                    new Rect(
                        inner.x,
                        inner.y + 58f,
                        inner.width,
                        inner.height - 58f),
                    searchQuery.NullOrEmpty()
                        ? "MaidnoidAdventures_Codex_Empty".Translate()
                        : "MaidnoidAdventures_Codex_SearchEmpty".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            Rect massRect = new Rect(
                inner.x,
                inner.y + 58f,
                inner.width,
                Mathf.Max(120f, inner.height - NamedStripHeight - 66f));
            DrawMassGrid(massRect, massEntries);

            float namedY = massRect.yMax + 8f;
            Widgets.Label(
                new Rect(inner.x, namedY, inner.width, 24f),
                "MaidnoidAdventures_Codex_Named".Translate());
            Rect namedRect = new Rect(
                inner.x,
                namedY + 24f,
                inner.width,
                inner.yMax - namedY - 24f);
            DrawNamedStrip(namedRect, namedEntries);
        }

        // 이름, 일련번호, 자동 태그와 개인 태그를 한꺼번에 찾는다.
        // 여러 낱말은 모두 만족해야 하므로 "운반 동생"처럼 좁힐 수 있다.
        private void DrawSearchBar(Rect rect)
        {
            Rect clearRect = new Rect(
                rect.xMax - 24f,
                rect.y + 2f,
                22f,
                22f);
            Rect fieldRect = new Rect(
                rect.x,
                rect.y,
                rect.width - (searchQuery.NullOrEmpty() ? 0f : 28f),
                26f);

            string next = Widgets.TextField(fieldRect, searchQuery);
            if (next != searchQuery)
            {
                searchQuery = next;
                massScroll = Vector2.zero;
                namedScroll = Vector2.zero;
            }

            if (searchQuery.NullOrEmpty())
            {
                Color previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(
                    new Rect(
                        fieldRect.x + 6f,
                        fieldRect.y,
                        fieldRect.width - 12f,
                        26f),
                    "MaidnoidAdventures_Codex_SearchHint".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = previous;
            }
            else if (Widgets.ButtonText(clearRect, "x"))
            {
                searchQuery = string.Empty;
                massScroll = Vector2.zero;
                namedScroll = Vector2.zero;
            }
        }

        // 자동 태그는 회색, 개인 태그는 파랑으로 표시한다. 개인 태그만
        // 클릭해서 지울 수 있고 입력창의 엔터나 + 버튼으로 추가한다.
        private float DrawTagSection(Rect rect, MaidnoidCodexEntry entry)
        {
            const float chipHeight = 22f;
            const float chipGap = 4f;
            const float rowGap = 3f;

            float x = rect.x;
            float y = rect.y;
            bool drewChip = false;

            void Chip(string text, bool personal)
            {
                float width = Mathf.Min(
                    rect.width,
                    Text.CalcSize(text).x + 16f);
                if (x + width > rect.xMax && x > rect.x)
                {
                    x = rect.x;
                    y += chipHeight + rowGap;
                }

                Rect chip = new Rect(x, y, width, chipHeight);
                Color previous = GUI.color;
                GUI.color = personal
                    ? new Color(0.35f, 0.62f, 0.92f, 0.30f)
                    : new Color(1f, 1f, 1f, 0.10f);
                Widgets.DrawBoxSolid(chip, GUI.color);
                GUI.color = previous;

                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Tiny;
                Widgets.Label(chip, text);
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;

                if (personal)
                {
                    TooltipHandler.TipRegion(
                        chip,
                        "MaidnoidAdventures_Codex_TagRemoveTip".Translate());
                    if (Widgets.ButtonInvisible(chip))
                    {
                        MaidnoidCodexTags.RemovePersonalTag(
                            entry.DefName,
                            text);
                    }
                }

                x += width + chipGap;
                drewChip = true;
            }

            foreach (string tag in MaidnoidCodexTags.AutoTags(entry))
            {
                Chip(tag, false);
            }
            foreach (string tag in
                     MaidnoidCodexTags.PersonalTags(entry.DefName).ToList())
            {
                Chip(tag, true);
            }

            if (drewChip)
            {
                y += chipHeight + rowGap;
            }

            Rect inputRect = new Rect(rect.x, y, rect.width - 56f, 24f);
            Rect addRect = new Rect(rect.xMax - 52f, y, 24f, 24f);
            Rect pickRect = new Rect(rect.xMax - 24f, y, 24f, 24f);

            GUI.SetNextControlName("MaidnoidAdventuresCodexTagInput");
            tagInput = Widgets.TextField(inputRect, tagInput);
            if (tagInput.NullOrEmpty())
            {
                Color previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.Font = GameFont.Tiny;
                Widgets.Label(
                    new Rect(
                        inputRect.x + 6f,
                        inputRect.y,
                        inputRect.width - 12f,
                        24f),
                    "MaidnoidAdventures_Codex_TagHint".Translate());
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = previous;
            }

            bool submit = Event.current.type == EventType.KeyDown
                && (Event.current.keyCode == KeyCode.Return
                    || Event.current.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl()
                    == "MaidnoidAdventuresCodexTagInput";
            if (Widgets.ButtonText(addRect, "+") || submit)
            {
                if (MaidnoidCodexTags.AddPersonalTag(
                    entry.DefName,
                    tagInput))
                {
                    tagInput = string.Empty;
                }

                if (submit)
                {
                    Event.current.Use();
                }
            }

            List<string> known = MaidnoidCodexTags.AllPersonalTags();
            if (Widgets.ButtonText(pickRect, "▾") && known.Count > 0)
            {
                var options = new List<FloatMenuOption>();
                foreach (string tag in known)
                {
                    string captured = tag;
                    options.Add(new FloatMenuOption(
                        captured,
                        () => MaidnoidCodexTags.AddPersonalTag(
                            entry.DefName,
                            captured)));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            return y + 24f + 8f - rect.y;
        }

        private void DrawMassGrid(
            Rect rect,
            List<MaidnoidCodexEntry> entries)
        {
            int columns = Mathf.Max(
                1,
                Mathf.FloorToInt((rect.width - 16f) / (CardWidth + CardGap)));
            int rows = Mathf.CeilToInt(entries.Count / (float)columns);
            float viewHeight = Mathf.Max(
                rect.height,
                rows * (CardHeight + CardGap));
            Rect view = new Rect(0f, 0f, rect.width - 16f, viewHeight);
            Widgets.BeginScrollView(rect, ref massScroll, view);
            for (int index = 0; index < entries.Count; index++)
            {
                int column = index % columns;
                int row = index / columns;
                DrawCard(
                    new Rect(
                        column * (CardWidth + CardGap),
                        row * (CardHeight + CardGap),
                        CardWidth,
                        CardHeight),
                    entries[index]);
            }
            Widgets.EndScrollView();
        }

        private void DrawNamedStrip(
            Rect rect,
            List<MaidnoidCodexEntry> entries)
        {
            float viewWidth = Mathf.Max(
                rect.width,
                entries.Count * (CardWidth + CardGap));
            Rect view = new Rect(0f, 0f, viewWidth, rect.height - 16f);
            Widgets.BeginScrollView(rect, ref namedScroll, view);
            for (int index = 0; index < entries.Count; index++)
            {
                DrawCard(
                    new Rect(
                        index * (CardWidth + CardGap),
                        0f,
                        CardWidth,
                        Mathf.Min(CardHeight, view.height)),
                    entries[index]);
            }
            Widgets.EndScrollView();
        }

        private void DrawCard(Rect rect, MaidnoidCodexEntry entry)
        {
            int owned = OwnedCount(entry.DefName);
            MaidnoidCodexState state =
                MaidnoidCodexUtility.GetState(entry, owned);
            Color previous = GUI.color;
            Widgets.DrawBoxSolid(rect, new Color(0.08f, 0.09f, 0.11f, 0.96f));

            Rect portraitRect = new Rect(
                rect.x + 5f,
                rect.y + 5f,
                rect.width - 10f,
                rect.height - 34f);
            Texture2D texture = entry.Portrait;
            if (texture != null)
            {
                GUI.color = PortraitColor(state);
                GUI.DrawTexture(
                    portraitRect,
                    texture,
                    ScaleMode.ScaleToFit,
                    true);
            }

            GUI.color = Color.white;
            Rect labelRect = new Rect(
                rect.x + 3f,
                rect.yMax - 27f,
                rect.width - 6f,
                24f);
            Widgets.DrawBoxSolid(labelRect, new Color(0f, 0f, 0f, 0.72f));
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(
                labelRect,
                state == MaidnoidCodexState.Unknown
                    ? "???"
                    : entry.Label.ToString()
                        + (owned > 1 ? " ×" + owned : string.Empty));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            if (!entry.SerialCode.NullOrEmpty())
            {
                GUI.color = state == MaidnoidCodexState.Unknown
                    ? new Color(0.62f, 0.62f, 0.62f, 1f)
                    : Color.white;
                Text.Font = GameFont.Tiny;
                Widgets.Label(
                    new Rect(rect.x + 5f, rect.y + 4f, 58f, 20f),
                    entry.SerialCode);
                Text.Font = GameFont.Small;
            }

            DrawStateBadge(rect, state);

            if (ReferenceEquals(selectedEntry, entry))
            {
                GUI.color = SelectedBorderColor(state);
                Widgets.DrawBox(rect, 2);
            }

            GUI.color = previous;
            if (Widgets.ButtonInvisible(rect))
            {
                selectedEntry = entry;
                detailScroll = Vector2.zero;
            }

            TooltipHandler.TipRegion(
                rect,
                StateLabel(entry, state, owned));
        }

        private void DrawDetails(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(16f);
            if (selectedEntry == null)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(
                    inner,
                    "MaidnoidAdventures_Codex_SelectEntry".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            int owned = OwnedCount(selectedEntry.DefName);
            MaidnoidCodexState state =
                MaidnoidCodexUtility.GetState(selectedEntry, owned);
            float portraitHeight = 210f;
            Texture2D texture = selectedEntry.Portrait;
            if (texture != null)
            {
                Color previous = GUI.color;
                GUI.color = PortraitColor(state);
                GUI.DrawTexture(
                    new Rect(inner.x, inner.y, inner.width, portraitHeight),
                    texture,
                    ScaleMode.ScaleToFit,
                    true);
                GUI.color = previous;
            }

            float textY = inner.y + portraitHeight + 8f;
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inner.x, textY, inner.width, 32f),
                state == MaidnoidCodexState.Unknown
                    ? "???"
                    : selectedEntry.Label.ToString());
            Text.Font = GameFont.Small;
            textY += 34f;

            float tagHeight = DrawTagSection(
                new Rect(inner.x, textY, inner.width, 0f),
                selectedEntry);
            textY += tagHeight;

            string status = StateLabel(selectedEntry, state, owned);
            string production = ProductionLabel(selectedEntry);
            string description = state == MaidnoidCodexState.Unknown
                ? "MaidnoidAdventures_Codex_UnknownDescription".Translate()
                : selectedEntry.Description;
            string scenarioEffect = state == MaidnoidCodexState.Unknown
                ? null
                : MaidnoidCodexScenarioEffects.For(selectedEntry);

            // 미조우 기체는 정체를 감춰야 하므로 요약도 보여 주지 않는다.
            string summary = state == MaidnoidCodexState.Unknown
                ? null
                : SummaryBlock(selectedEntry);
            string body = status + "\n" + production;
            if (!scenarioEffect.NullOrEmpty())
            {
                body += "\n" + scenarioEffect;
            }

            if (!summary.NullOrEmpty())
            {
                body += "\n\n" + summary;
            }

            body += "\n\n" + description;
            const float infoButtonHeight = 34f;
            const float infoButtonGap = 8f;
            float scrollHeight = inner.yMax - textY;
            bool canInspect = state != MaidnoidCodexState.Unknown;
            if (canInspect)
            {
                scrollHeight -= infoButtonHeight + infoButtonGap;
            }

            // 완료한 외전 다시 보기. 미조우 기체는 정체를 감춰야 하므로 제외.
            // 완료 처리와 보상은 다시 주지 않는다(워커의 replay 경로).
            List<MaidnoidSideStoryDef> replayStories =
                canInspect
                    ? MaidnoidSideStoryUtility.CompletedStoriesForDef(
                        selectedEntry.DefName)
                    : new List<MaidnoidSideStoryDef>();
            const float replayButtonHeight = 30f;
            const float replayButtonGap = 4f;
            if (replayStories.Count > 0)
            {
                scrollHeight -= replayStories.Count
                    * (replayButtonHeight + replayButtonGap);
            }

            float viewHeight = Mathf.Max(
                scrollHeight,
                Text.CalcHeight(body, inner.width - 18f) + 8f);
            Rect scrollRect = new Rect(
                inner.x,
                textY,
                inner.width,
                scrollHeight);
            Rect viewRect = new Rect(0f, 0f, inner.width - 18f, viewHeight);
            Widgets.BeginScrollView(scrollRect, ref detailScroll, viewRect);
            Widgets.Label(viewRect, body);
            Widgets.EndScrollView();

            float replayY = inner.yMax - infoButtonHeight
                - replayStories.Count * (replayButtonHeight + replayButtonGap);
            for (int index = 0; index < replayStories.Count; index++)
            {
                MaidnoidSideStoryDef story = replayStories[index];
                Rect replayRect = new Rect(
                    inner.x,
                    replayY + index * (replayButtonHeight + replayButtonGap),
                    inner.width,
                    replayButtonHeight);
                if (Widgets.ButtonText(
                        replayRect,
                        "MaidnoidAdventures_Codex_ReplayStory".Translate(
                            story.LabelCap)))
                {
                    story.Worker?.Replay(story);
                }
            }

            if (canInspect
                && Widgets.ButtonImageWithBG(
                    new Rect(
                        inner.x,
                        inner.yMax - infoButtonHeight,
                        infoButtonHeight,
                        infoButtonHeight),
                    TexButton.Info))
            {
                OpenInformation(selectedEntry);
            }
            if (canInspect)
            {
                Rect infoLabelRect = new Rect(
                    inner.x + infoButtonHeight + 6f,
                    inner.yMax - infoButtonHeight,
                    inner.width - infoButtonHeight - 6f,
                    infoButtonHeight);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(
                    infoLabelRect,
                    "MaidnoidAdventures_Codex_Information".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonInvisible(infoLabelRect))
                {
                    OpenInformation(selectedEntry);
                }
            }
        }

        private void RefreshSnapshot()
        {
            ownedCounts = MaidnoidCodexUtility.SnapshotOwnedCounts();
        }

        private int OwnedCount(string defName)
        {
            return ownedCounts.TryGetValue(defName, out int count)
                ? count
                : 0;
        }

        private static Color PortraitColor(MaidnoidCodexState state)
        {
            switch (state)
            {
                case MaidnoidCodexState.Encountered:
                    return EncounteredColor;
                case MaidnoidCodexState.ResearchPending:
                    return ResearchPendingColor;
                case MaidnoidCodexState.ProductionUnlocked:
                    return ProductionColor;
                case MaidnoidCodexState.Owned:
                    return OwnedColor;
                default:
                    return UnknownColor;
            }
        }

        private static Color SelectedBorderColor(MaidnoidCodexState state)
        {
            switch (state)
            {
                case MaidnoidCodexState.ProductionUnlocked:
                    return ProductionBorder;
                case MaidnoidCodexState.ResearchPending:
                    return ResearchPendingBorder;
                case MaidnoidCodexState.Owned:
                    return OwnedBorder;
                case MaidnoidCodexState.Encountered:
                    return new Color(0.7f, 0.7f, 0.7f, 1f);
                default:
                    return new Color(0.45f, 0.45f, 0.45f, 1f);
            }
        }

        private static void DrawStateBadge(
            Rect cardRect,
            MaidnoidCodexState state)
        {
            string symbol;
            Color color;
            if (state == MaidnoidCodexState.Owned)
            {
                symbol = "●";
                color = OwnedBorder;
            }
            else if (state == MaidnoidCodexState.ProductionUnlocked)
            {
                symbol = "◆";
                color = ProductionBorder;
            }
            else if (state == MaidnoidCodexState.ResearchPending)
            {
                symbol = "◇";
                color = ResearchPendingBorder;
            }
            else
            {
                return;
            }

            Color previous = GUI.color;
            GUI.color = color;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(
                new Rect(cardRect.xMax - 22f, cardRect.y + 2f, 20f, 20f),
                symbol);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            GUI.color = previous;
        }

        // 도감은 기체 종류를 설명하는 자료이므로 항상 ThingDef 정보를 연다.
        // 보유 중인 개체를 넘기면 그 개체의 현재 상태(부상·장비 등)가 떠서 도감의 맥락과 어긋난다.
        private static void OpenInformation(MaidnoidCodexEntry entry)
        {
            Find.WindowStack.Add(new Dialog_InfoCard(entry.ThingDef));
        }

        private static string StateLabel(
            MaidnoidCodexEntry entry,
            MaidnoidCodexState state,
            int owned)
        {
            switch (state)
            {
                case MaidnoidCodexState.Owned:
                    return "MaidnoidAdventures_Codex_StateOwned"
                        .Translate(owned);
                case MaidnoidCodexState.ProductionUnlocked:
                    return "MaidnoidAdventures_Codex_StateProduction"
                        .Translate();
                case MaidnoidCodexState.ResearchPending:
                    return "MaidnoidAdventures_Codex_StateResearchPending"
                        .Translate(
                            MaidnoidCodexUtility
                                .RequiredResearchLabel(entry));
                case MaidnoidCodexState.Encountered:
                    return "MaidnoidAdventures_Codex_StateEncountered"
                        .Translate();
                default:
                    return "MaidnoidAdventures_Codex_StateUnknown"
                        .Translate();
            }
        }

        private static string ProductionLabel(MaidnoidCodexEntry entry)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (entry.ProductionRecipe != null
                && campaign?.IsScenario == true
                && MaidnoidProductionPolicy.IsTransformationOnlyRecipe(
                    entry.ProductionRecipe))
            {
                return "MaidnoidAdventures_Codex_TransformationOnly"
                    .Translate();
            }

            MaidnoidMilestone milestone = MaidnoidMilestone.None;
            bool hasScenarioRule = entry.ProductionRecipe != null
                && campaign?.IsScenario == true
                && MaidnoidProductionPolicy.TryGetRequiredMilestone(
                    entry.ThingDef,
                    out milestone);
            bool lineageProductionUnlocked =
                entry.ProductionRecipe != null
                && campaign?.IsScenario == true
                && MaidnoidProductionPolicy.IsLineageProductionUnlocked(
                    entry.ProductionRecipe);
            if (entry.Named && hasScenarioRule)
            {
                if (!campaign.HasMilestone(milestone))
                {
                    return "MaidnoidAdventures_Codex_UniqueProductionLocked"
                        .Translate(entry.ProductionRecipe.LabelCap);
                }

                return entry.ProductionRecipe.AvailableNow
                    ? "MaidnoidAdventures_Codex_UniqueProductionReady"
                        .Translate(entry.ProductionRecipe.LabelCap)
                    : "MaidnoidAdventures_Codex_UniqueProductionResearchPending"
                        .Translate(
                            entry.ProductionRecipe.LabelCap,
                            MaidnoidCodexUtility
                                .RequiredResearchLabel(entry));
            }

            if (lineageProductionUnlocked)
            {
                return entry.ProductionRecipe.AvailableNow
                    ? "MaidnoidAdventures_Codex_ProductionReady".Translate(
                        entry.ProductionRecipe.LabelCap)
                    : "MaidnoidAdventures_Codex_ProductionResearchPending"
                        .Translate(
                            entry.ProductionRecipe.LabelCap,
                            MaidnoidCodexUtility.RequiredResearchLabel(entry));
            }

            // 스토리 해금 규칙이 없는 고유 인격 기체만 직접 배양 불가로 표시한다.
            // 일반 모드에서는 원작 레시피와 연구 조건을 그대로 따른다.
            if (entry.Named
                && entry.DefName != "Mech_Seiren"
                && campaign?.IsScenario == true)
            {
                return "MaidnoidAdventures_Codex_UniqueNoProduction"
                    .Translate();
            }

            if (entry.ProductionRecipe == null)
            {
                return "MaidnoidAdventures_Codex_NoProductionRecipe"
                    .Translate();
            }

            if (hasScenarioRule
                && campaign.HasMilestone(milestone)
                && !entry.ProductionRecipe.AvailableNow)
            {
                return "MaidnoidAdventures_Codex_ProductionResearchPending"
                    .Translate(
                        entry.ProductionRecipe.LabelCap,
                        MaidnoidCodexUtility.RequiredResearchLabel(entry));
            }

            return MaidnoidCodexUtility.IsProductionUnlocked(entry)
                ? "MaidnoidAdventures_Codex_ProductionReady".Translate(
                    entry.ProductionRecipe.LabelCap)
                : "MaidnoidAdventures_Codex_ProductionLocked".Translate(
                    entry.ProductionRecipe.LabelCap);
        }

        // 작업과 대역폭은 자동 태그가 담당한다. 같은 값을 본문에도 반복하면
        // 화면만 길어지므로 태그로 만들기 어려운 배양 재료만 남긴다.
        private static string SummaryBlock(MaidnoidCodexEntry entry)
        {
            ThingDef def = entry?.ThingDef;
            if (def == null)
            {
                return null;
            }

            var lines = new List<string>();

            List<IngredientCount> ingredients =
                entry.ProductionRecipe?.ingredients;
            if (!ingredients.NullOrEmpty())
            {
                lines.Add("MaidnoidAdventures_Codex_SummaryMaterials".Translate(
                    ingredients
                        .Select(ingredient => ingredient.SummaryFilterFirst)
                        .ToCommaList()));
            }

            return lines.Count > 0 ? string.Join("\n", lines) : null;
        }
    }

    internal static class MaidnoidCodexGizmoPatches
    {
        private const int CodexGizmoGroupKey = 9137024;

        public static void TryInstall(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(
                    typeof(Pawn),
                    nameof(Pawn.GetGizmos),
                    Type.EmptyTypes),
                postfix: new HarmonyMethod(
                    typeof(MaidnoidCodexGizmoPatches),
                    nameof(GetGizmosPostfix)));
        }

        public static IEnumerable<Gizmo> GetGizmosPostfix(
            IEnumerable<Gizmo> values,
            Pawn __instance)
        {
            if (values != null)
            {
                foreach (Gizmo value in values)
                {
                    yield return value;
                }
            }

            // MA 도감은 일반 모드와 시나리오 모드 양쪽에서 쓸 수 있다.
            // 도감 등재 여부는 해시셋 조회 한 번이고 메카나이터 판정은 그보다 무겁다.
            // 폰을 선택할 때마다 도는 경로이므로 싼 검사를 먼저 둔다.
            if (__instance?.Faction != Faction.OfPlayer
                || (!MaidnoidCodexCatalog.Contains(__instance.def?.defName)
                    && !MechanitorUtility.IsMechanitor(__instance)))
            {
                yield break;
            }

            // 메이드노이드에서 눌렀으면 그 기체를 펼쳐 준다.
            // 통제관은 도감 등재 대상이 아니므로 종전대로 첫 계열부터 연다.
            string focusDefName =
                MaidnoidCodexCatalog.Contains(__instance.def?.defName)
                    ? __instance.def.defName
                    : null;

            yield return new Command_Action
            {
                defaultLabel = "MaidnoidAdventures_Codex_Open".Translate(),
                defaultDesc = "MaidnoidAdventures_Codex_OpenDesc".Translate(),
                icon = TexButton.Info,
                groupKey = CodexGizmoGroupKey,
                action = delegate
                {
                    MaidnoidCodexWindowUtility.Toggle(focusDefName);
                }
            };
        }
    }

    internal static class MaidnoidCodexWindowUtility
    {
        // focusDefName 을 주면 그 기체의 계열 탭을 열고 카드를 선택한 상태로 뜬다.
        // 이미 열려 있을 때는 종전대로 닫는다. 다른 기체에서 다시 누른 경우에는 닫지 않고
        // 그 기체로 갈아 끼워 준다. 같은 창을 두 번 눌러 닫는 조작감은 유지하면서
        // 기체를 바꿔 누를 때 창이 사라지는 어색함을 피한다.
        public static void Toggle(string focusDefName = null)
        {
            var existing = Find.WindowStack
                ?.WindowOfType<Dialog_MaidnoidCodex>();
            if (existing != null)
            {
                if (!focusDefName.NullOrEmpty()
                    && existing.TryFocusEntry(focusDefName))
                {
                    return;
                }

                Find.WindowStack.TryRemove(typeof(Dialog_MaidnoidCodex));
                return;
            }

            Find.WindowStack.Add(new Dialog_MaidnoidCodex(focusDefName));
        }
    }

    public sealed class MainButtonWorker_MaidnoidCodex : MainButtonWorker
    {
        // MA 도감은 일반 모드와 시나리오 모드에서 모두 표시할 수 있다.
        public override bool Visible =>
            base.Visible
            && MaidnoidAdventuresMod.Settings?.showCodexMainButton == true;

        public override void Activate()
        {
            MaidnoidCodexWindowUtility.Toggle();
        }
    }
}
