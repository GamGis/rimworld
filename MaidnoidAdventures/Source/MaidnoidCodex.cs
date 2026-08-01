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
        ProductionUnlocked = 2,
        Owned = 3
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
        private static readonly Regex SerialCodePattern = new Regex(
            @"\bST-\d{2}[A-Z]?\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Dictionary<string, string> DivisionsByPackage =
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
                "Mech_MagdroneB"
            };

        private static readonly HashSet<string> NamedDefNames =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Mech_Steelvivian",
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
                "Mech_Phantomsail",
                "Mech_Seiren",
                "Mech_Magna",
                "Mech_Zerosix",
                "Mech_Morgan",
                "Mech_VivianX",
                "Mech_Chaser",
                "Mech_Katya",
                "Mech_Linfei",
                "Mech_Nilokesis",
                "Mech_RedKnight"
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

        public static IReadOnlyList<string> InstalledDivisions
        {
            get
            {
                EnsureBuilt();
                return DivisionOrder
                    .Where(division => entries.Any(
                        entry => entry.DivisionId == division))
                    .ToList();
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

        internal static string ExtractSerialCode(string description)
        {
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

        private static int CompareSerialCodes(string left, string right)
        {
            if (left.NullOrEmpty())
            {
                return right.NullOrEmpty() ? 0 : 1;
            }

            if (right.NullOrEmpty())
            {
                return -1;
            }

            return string.Compare(left, right, StringComparison.Ordinal);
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

            return MaidnoidCampaignUtility.Progress
                    ?.HasDiscoveredMaidnoid(entry.DefName) == true
                ? MaidnoidCodexState.Encountered
                : MaidnoidCodexState.Unknown;
        }

        public static bool IsProductionUnlocked(MaidnoidCodexEntry entry)
        {
            if (entry == null
                || (entry.Named && entry.DefName != "Mech_Seiren"))
            {
                return false;
            }

            RecipeDef recipe = entry?.ProductionRecipe;
            if (recipe == null)
            {
                return false;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario == true)
            {
                if (MaidnoidProductionPolicy.TryGetRequiredMilestone(
                        entry.ThingDef,
                        out MaidnoidMilestone milestone))
                {
                    return campaign.HasMilestone(milestone);
                }

                if (MaidnoidProductionPolicy.ManagesRecipe(recipe))
                {
                    return false;
                }
            }

            return recipe.AvailableNow;
        }

        public static Dictionary<string, int> SnapshotOwnedCounts()
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Pawn pawn in SnapshotOwnedPawns())
            {
                counts.TryGetValue(pawn.def.defName, out int count);
                MaidnoidCodexEntry entry = MaidnoidCodexCatalog.Entries
                    .FirstOrDefault(candidate =>
                        candidate.DefName == pawn.def.defName);
                counts[pawn.def.defName] = entry?.Named == true
                    ? 1
                    : count + 1;
            }

            return counts;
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
        private static readonly Color ProductionColor = Color.white;
        private static readonly Color OwnedColor = Color.white;
        private static readonly Color ProductionBorder =
            new Color(0.25f, 0.62f, 0.95f, 1f);
        private static readonly Color OwnedBorder =
            new Color(0.95f, 0.72f, 0.25f, 1f);

        private string selectedDivision;
        private MaidnoidCodexEntry selectedEntry;
        private Vector2 massScroll;
        private Vector2 namedScroll;
        private Vector2 detailScroll;
        private Dictionary<string, int> ownedCounts =
            new Dictionary<string, int>();

        public override Vector2 InitialSize => new Vector2(1320f, 790f);

        public Dialog_MaidnoidCodex()
        {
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
            if (selectedDivision.NullOrEmpty()
                || !divisions.Contains(selectedDivision))
            {
                selectedDivision = divisions.FirstOrDefault();
            }

            RefreshSnapshot();
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 32f),
                "MaidnoidAdventures_Codex_Title".Translate());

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
            List<MaidnoidCodexEntry> divisionEntries =
                MaidnoidCodexCatalog.Entries
                    .Where(entry => entry.DivisionId == selectedDivision)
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
            Rect massRect = new Rect(
                inner.x,
                inner.y + 26f,
                inner.width,
                Mathf.Max(120f, inner.height - NamedStripHeight - 34f));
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
                StateLabel(state, owned));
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

            string status = StateLabel(state, owned);
            string production = ProductionLabel(selectedEntry);
            string description = state == MaidnoidCodexState.Unknown
                ? "MaidnoidAdventures_Codex_UnknownDescription".Translate()
                : selectedEntry.Description;
            string body = status + "\n" + production + "\n\n" + description;
            const float infoButtonHeight = 34f;
            const float infoButtonGap = 8f;
            float scrollHeight = inner.yMax - textY;
            bool canInspect = state != MaidnoidCodexState.Unknown;
            if (canInspect)
            {
                scrollHeight -= infoButtonHeight + infoButtonGap;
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

        private static void OpenInformation(MaidnoidCodexEntry entry)
        {
            Pawn ownedPawn = MaidnoidCodexUtility.FindOwnedPawn(
                entry.DefName);
            Find.WindowStack.Add(ownedPawn != null
                ? new Dialog_InfoCard(ownedPawn)
                : new Dialog_InfoCard(entry.ThingDef));
        }

        private static string StateLabel(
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
            if (entry.Named && entry.DefName != "Mech_Seiren")
            {
                return "MaidnoidAdventures_Codex_UniqueNoProduction"
                    .Translate();
            }

            if (entry.ProductionRecipe == null)
            {
                return "MaidnoidAdventures_Codex_NoProductionRecipe"
                    .Translate();
            }

            return MaidnoidCodexUtility.IsProductionUnlocked(entry)
                ? "MaidnoidAdventures_Codex_ProductionReady".Translate(
                    entry.ProductionRecipe.LabelCap)
                : "MaidnoidAdventures_Codex_ProductionLocked".Translate(
                    entry.ProductionRecipe.LabelCap);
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

            // 도감 등재 여부는 해시셋 조회 한 번이고 메카나이터 판정은 그보다 무겁다.
            // 폰을 선택할 때마다 도는 경로이므로 싼 검사를 먼저 둔다.
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true
                || __instance?.Faction != Faction.OfPlayer
                || (!MaidnoidCodexCatalog.Contains(__instance.def?.defName)
                    && !MechanitorUtility.IsMechanitor(__instance)))
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "MaidnoidAdventures_Codex_Open".Translate(),
                defaultDesc = "MaidnoidAdventures_Codex_OpenDesc".Translate(),
                icon = TexButton.Info,
                groupKey = CodexGizmoGroupKey,
                action = delegate
                {
                    Find.WindowStack.Add(new Dialog_MaidnoidCodex());
                }
            };
        }
    }
}
