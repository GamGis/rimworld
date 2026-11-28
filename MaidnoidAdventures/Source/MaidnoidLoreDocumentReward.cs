using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    // 바닐라 GainSkillExp는 <skills>의 숫자를 읽지 않고 후보 기술만
    // 무작위로 고른다. 설정 문서는 모든 지정 기술과 배율을 그대로
    // 유지해야 하므로 전용 outcome doer가 한 객체에서 전부 소유한다.
    public sealed class BookOutcomeProperties_MaidnoidFixedSkillExp
        : BookOutcomeProperties
    {
        public List<MaidnoidFixedSkillReward> skills =
            new List<MaidnoidFixedSkillReward>();

        public override Type DoerClass =>
            typeof(BookOutcomeDoerMaidnoidFixedSkillExp);
    }

    public sealed class MaidnoidFixedSkillReward
    {
        public SkillDef skill;
        public float factor = 1f;

        public void LoadDataFromXmlCustom(XmlNode xmlRoot)
        {
            DirectXmlCrossRefLoader.RegisterObjectWantsCrossRef(
                this,
                nameof(skill),
                xmlRoot.Name);

            string value = xmlRoot.InnerText?.Trim();
            factor = value.NullOrEmpty()
                ? 1f
                : ParseHelper.FromString<float>(value);
        }
    }

    public sealed class BookOutcomeDoerMaidnoidFixedSkillExp
        : BookOutcomeDoer
    {
        private const string SaveLabel =
            "maidnoidFixedSkillOutcomeVersion";
        private const int CurrentVersion = 2;
        private const string GraceRequestSlipsDefName =
            "MaidnoidAdventures_LoreDocument_GraceRequestSlips";
        private const int TicksPerHour = 2500;

        private static readonly SimpleCurve QualityMaxLevel =
            new SimpleCurve
            {
                new CurvePoint(0f, 2f),
                new CurvePoint(1f, 5f),
                new CurvePoint(2f, 8f),
                new CurvePoint(3f, 10f),
                new CurvePoint(4f, 12f),
                new CurvePoint(5f, 14f),
                new CurvePoint(6f, 16f)
            };

        private readonly Dictionary<SkillDef, float> values =
            new Dictionary<SkillDef, float>();
        private int savedVersion;

        private BookOutcomeProperties_MaidnoidFixedSkillExp FixedProps =>
            (BookOutcomeProperties_MaidnoidFixedSkillExp)props;

        public override bool DoesProvidesOutcome(Pawn reader)
        {
            return values.Keys.Any(
                skill => CanProgressSkill(reader, skill, Quality));
        }

        public override void OnBookGenerated(Pawn author = null)
        {
            BuildValues();
            savedVersion = CurrentVersion;
        }

        public override void Reset()
        {
            values.Clear();
        }

        public override void OnReadingTick(Pawn reader, float factor)
        {
            foreach (KeyValuePair<SkillDef, float> pair in values)
            {
                if (CanProgressSkill(reader, pair.Key, Quality))
                {
                    reader.skills.GetSkill(pair.Key).Learn(pair.Value * factor);
                }
            }
        }

        public override string GetBenefitsString(Pawn reader = null)
        {
            if (values.Count == 0)
            {
                return null;
            }

            var result = new StringBuilder();
            foreach (KeyValuePair<SkillDef, float> pair in values)
            {
                float value = pair.Value;
                float learnRate = 1f;
                if (reader != null)
                {
                    learnRate = reader.skills.GetSkill(pair.Key)
                        .LearnRateFactor();
                    value *= learnRate;
                }

                string line = string.Format(
                    "{0}: {1}",
                    pair.Key.LabelCap,
                    "XpPerHour".Translate(
                        (value * TicksPerHour).ToStringDecimalIfSmall()));
                line += string.Format(
                    " ({0})",
                    "BookMaxLevel".Translate(GetMaxSkillLevel(Quality)));
                if (!Mathf.Approximately(learnRate, 1f))
                {
                    line += string.Format(
                        " (x{0} {1})",
                        learnRate.ToStringPercent("0"),
                        "BookLearningModifier".Translate());
                }

                result.AppendLine(" - " + line);
            }

            return result.ToString();
        }

        public override IEnumerable<RulePack> GetTopicRulePacks()
        {
            return values.Keys.Select(skill => skill.generalRules);
        }

        public override void PostExposeData()
        {
            Scribe_Values.Look(
                ref savedVersion,
                SaveLabel,
                0);

            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            BuildValues();
            if (savedVersion >= CurrentVersion)
            {
                return;
            }

            // Version 0 used vanilla random skill values. Version 1 already
            // has the fixed outcomes, but the Grace book saved its old text.
            // Regenerate only that book at version 1; leave every other
            // existing book's saved title and prose untouched.
            bool regenerate = savedVersion == 0
                || Book?.def?.defName == GraceRequestSlipsDefName;
            savedVersion = CurrentVersion;
            if (!regenerate)
            {
                return;
            }

            Book book = Book;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (book != null && !book.Destroyed)
                {
                    book.GenerateBook();
                }
            });
        }

        private void BuildValues()
        {
            values.Clear();
            float qualityValue = BookUtility.GetSkillExpForQuality(Quality);
            List<MaidnoidFixedSkillReward> configured = FixedProps.skills;
            if (configured == null)
            {
                return;
            }

            for (int index = 0; index < configured.Count; index++)
            {
                MaidnoidFixedSkillReward reward = configured[index];
                if (reward?.skill == null || reward.factor <= 0f)
                {
                    continue;
                }

                values[reward.skill] = qualityValue * reward.factor;
            }
        }

        private static bool CanProgressSkill(
            Pawn pawn,
            SkillDef skill,
            QualityCategory quality)
        {
            SkillRecord record = pawn.skills.GetSkill(skill);
            return !record.TotallyDisabled
                && record.GetLevel(includeAptitudes: false)
                    < GetMaxSkillLevel(quality);
        }

        private static int GetMaxSkillLevel(QualityCategory quality)
        {
            return Mathf.RoundToInt(QualityMaxLevel.Evaluate((int)quality));
        }
    }

    // 설정 문서 책(Books_MaidnoidLore.xml)을 퀘스트 신호에 맞춰 정착지로 보낸다.
    // 문서 책은 무작위 획득 경로를 모두 막아 두었으므로 이 보상이 사실상 유일한 입수 경로다.
    public sealed class QuestPart_MaidnoidLoreDocumentReward : QuestPart
    {
        public string inSignal;
        public ThingDef document;
        private bool delivered;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);

            if (delivered || document == null || signal.tag != inSignal)
            {
                return;
            }

            try
            {
                MaidnoidCampaignWorldComponent progress =
                    MaidnoidCampaignUtility.Progress;
                if (progress == null)
                {
                    Log.Warning(
                        "[MaidnoidAdventures] Lore document reward could "
                        + "not be queued because campaign progress is missing.");
                    return;
                }

                // 실제 투하와 재시도는 저장되는 월드 컴포넌트 한 곳이 소유한다.
                // 여기서 인계에 성공한 뒤에만 퀘스트 파트를 완료 처리한다.
                delivered = progress.RequestLoreDocument(document);
            }
            catch (Exception ex)
            {
                Log.Error("[MaidnoidAdventures] Failed to queue lore document "
                    + document.defName + ": " + ex);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Defs.Look(ref document, "document");
            Scribe_Values.Look(ref delivered, "delivered", false);
        }
    }

    // QuestScriptDef XML 에서 문서 보상을 붙이는 얇은 노드.
    public sealed class QuestNode_MaidnoidLoreDocumentReward : QuestNode
    {
        public SlateRef<string> inSignal;
        public ThingDef document;

        protected override bool TestRunInt(Slate slate)
        {
            return document != null && !inSignal.GetValue(slate).NullOrEmpty();
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            RimWorld.QuestGen.QuestGen.quest.AddPart(new QuestPart_MaidnoidLoreDocumentReward
            {
                inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)),
                document = document
            });
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private const int LoreDocumentRetryIntervalTicks = 250;
        private const int CurrentLoreDocumentQualityVersion = 1;

        private static readonly Dictionary<MaidnoidMilestone, string>
            LoreDocumentByMilestone =
                new Dictionary<MaidnoidMilestone, string>
                {
                    {
                        MaidnoidMilestone.SortieCorpsUnlocked,
                        "MaidnoidAdventures_LoreDocument_SortieCoreNotebook"
                    },
                    {
                        MaidnoidMilestone.AzurLinkEstablished,
                        "MaidnoidAdventures_LoreDocument_AzurExpenseClaim"
                    },
                    {
                        MaidnoidMilestone.GraceWorkshopRecovered,
                        "MaidnoidAdventures_LoreDocument_GraceRequestSlips"
                    },
                    {
                        MaidnoidMilestone.CinderGuardPostRecovered,
                        "MaidnoidAdventures_LoreDocument_ChariotReport"
                    },
                    {
                        MaidnoidMilestone.MagellanReactivated,
                        "MaidnoidAdventures_LoreDocument_MagellanNameRegister"
                    },
                    {
                        MaidnoidMilestone.MarinaStormRecoverySiteCleared,
                        "MaidnoidAdventures_LoreDocument_MarinaEngravingRequest"
                    }
                };

        private List<string> grantedLoreDocuments = new List<string>();
        private List<string> pendingLoreDocuments = new List<string>();
        private int loreDocumentQualityVersion =
            CurrentLoreDocumentQualityVersion;

        internal bool RequestLoreDocument(ThingDef document)
        {
            if (document == null)
            {
                return false;
            }

            NormalizeLoreDocumentState();
            string defName = document.defName;
            if (grantedLoreDocuments.Contains(defName))
            {
                return true;
            }

            if (!pendingLoreDocuments.Contains(defName))
            {
                pendingLoreDocuments.Add(defName);
            }

            TryDeliverPendingLoreDocuments();
            return grantedLoreDocuments.Contains(defName)
                || pendingLoreDocuments.Contains(defName);
        }

        internal void NotifyLoreMilestoneCompleted(
            MaidnoidMilestone milestone)
        {
            if (!LoreDocumentByMilestone.TryGetValue(
                    milestone,
                    out string documentDefName))
            {
                return;
            }

            ThingDef document = DefDatabase<ThingDef>.GetNamedSilentFail(
                documentDefName);
            RequestLoreDocument(document);
        }

        private void ExposeLoreDocumentRewards()
        {
            Scribe_Collections.Look(
                ref grantedLoreDocuments,
                "maidnoidGrantedLoreDocuments",
                LookMode.Value);
            Scribe_Collections.Look(
                ref pendingLoreDocuments,
                "maidnoidPendingLoreDocuments",
                LookMode.Value);
            Scribe_Values.Look(
                ref loreDocumentQualityVersion,
                "maidnoidLoreDocumentQualityVersion",
                0);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                NormalizeLoreDocumentState();
            }
        }

        private void FinalizeLoreDocumentRewards()
        {
            NormalizeLoreDocumentState();
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (!ReferenceEquals(
                        MaidnoidCampaignUtility.Progress,
                        this))
                {
                    return;
                }

                ReconcileCompletedLoreDocumentRewards();
                UpgradeExistingLoreDocumentsToLegendary();
                TryDeliverPendingLoreDocuments();
            });
        }

        private void UpgradeExistingLoreDocumentsToLegendary()
        {
            if (loreDocumentQualityVersion
                >= CurrentLoreDocumentQualityVersion)
            {
                return;
            }

            int upgraded = 0;
            var things = new List<Thing>();
            var visited = new HashSet<Thing>();

            foreach (string documentDefName
                in LoreDocumentByMilestone.Values.Distinct())
            {
                ThingDef document = DefDatabase<ThingDef>.GetNamedSilentFail(
                    documentDefName);
                if (document == null)
                {
                    continue;
                }

                List<Map> maps = Find.Maps;
                for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
                {
                    Map map = maps[mapIndex];
                    if (map?.IsPlayerHome != true)
                    {
                        continue;
                    }

                    things.Clear();
                    ThingOwnerUtility.GetAllThingsRecursively(
                        map,
                        ThingRequest.ForDef(document),
                        things,
                        true,
                        null,
                        true);
                    for (int thingIndex = 0;
                        thingIndex < things.Count;
                        thingIndex++)
                    {
                        upgraded += TryUpgradeLoreDocumentQuality(
                            things[thingIndex],
                            visited);
                    }
                }
            }

            List<Caravan> caravans = Find.WorldObjects?.Caravans;
            if (caravans != null)
            {
                for (int caravanIndex = 0;
                    caravanIndex < caravans.Count;
                    caravanIndex++)
                {
                    Caravan caravan = caravans[caravanIndex];
                    if (caravan?.Faction != Faction.OfPlayer)
                    {
                        continue;
                    }

                    things.Clear();
                    ThingOwnerUtility.GetAllThingsRecursively(
                        caravan,
                        things);
                    for (int thingIndex = 0;
                        thingIndex < things.Count;
                        thingIndex++)
                    {
                        Thing thing = things[thingIndex];
                        if (thing?.def == null
                            || !LoreDocumentByMilestone.Values.Contains(
                                thing.def.defName))
                        {
                            continue;
                        }

                        upgraded += TryUpgradeLoreDocumentQuality(
                            thing,
                            visited);
                    }
                }
            }

            loreDocumentQualityVersion = CurrentLoreDocumentQualityVersion;
            if (upgraded > 0)
            {
                Log.Message(
                    "[MaidnoidAdventures] Upgraded "
                    + upgraded
                    + " existing lore document(s) from Excellent to "
                    + "Legendary quality.");
            }
        }

        private static int TryUpgradeLoreDocumentQuality(
            Thing thing,
            HashSet<Thing> visited)
        {
            if (thing == null || !visited.Add(thing))
            {
                return 0;
            }

            CompQuality quality = thing.TryGetComp<CompQuality>();
            if (quality == null
                || quality.Quality != QualityCategory.Excellent)
            {
                return 0;
            }

            // Book.PostQualitySet regenerates its fixed title, description,
            // and outcome values for the new quality. No art needs rerolling.
            quality.SetQuality(QualityCategory.Legendary, null);
            return 1;
        }

        private void ReconcileCompletedLoreDocumentRewards()
        {
            if (!IsScenario)
            {
                return;
            }

            foreach (KeyValuePair<MaidnoidMilestone, string> reward
                in LoreDocumentByMilestone)
            {
                if (!HasMilestone(reward.Key)
                    || grantedLoreDocuments.Contains(reward.Value)
                    || pendingLoreDocuments.Contains(reward.Value))
                {
                    continue;
                }

                ThingDef document = DefDatabase<ThingDef>.GetNamedSilentFail(
                    reward.Value);
                if (document == null)
                {
                    Log.ErrorOnce(
                        "[MaidnoidAdventures] Missing lore document def "
                        + reward.Value + ".",
                        Gen.HashCombineInt(
                            0x4D414C44,
                            reward.Value.GetHashCode()));
                    continue;
                }

                // 직전 배포본에서 이미 받은 문서가 현재 남아 있다면 새 수령
                // 키만 이관한다. 기록이 없고 문서도 없으면 이번 이관에서 한 번
                // 보충한 뒤 새 수령 키로 이후 중복을 막는다.
                if (PlayerHasLoreDocument(document))
                {
                    grantedLoreDocuments.Add(reward.Value);
                }
                else
                {
                    pendingLoreDocuments.Add(reward.Value);
                }
            }
        }

        private void TryDeliverPendingLoreDocuments()
        {
            NormalizeLoreDocumentState();
            if (pendingLoreDocuments.Count == 0)
            {
                return;
            }

            Map map = Find.CurrentMap != null && Find.CurrentMap.IsPlayerHome
                ? Find.CurrentMap
                : Find.AnyPlayerHomeMap;
            if (map == null)
            {
                return;
            }

            for (int index = pendingLoreDocuments.Count - 1;
                index >= 0;
                index--)
            {
                string documentDefName = pendingLoreDocuments[index];
                if (!TryDeliverLoreDocument(documentDefName, map))
                {
                    continue;
                }

                pendingLoreDocuments.RemoveAt(index);
                if (!grantedLoreDocuments.Contains(documentDefName))
                {
                    grantedLoreDocuments.Add(documentDefName);
                }
            }
        }

        private static bool TryDeliverLoreDocument(
            string documentDefName,
            Map map)
        {
            Thing book = null;
            try
            {
                ThingDef document = DefDatabase<ThingDef>.GetNamedSilentFail(
                    documentDefName);
                if (document == null)
                {
                    Log.ErrorOnce(
                        "[MaidnoidAdventures] Missing lore document def "
                        + documentDefName + ".",
                        Gen.HashCombineInt(
                            0x4D414C44,
                            documentDefName.GetHashCode()));
                    return false;
                }

                book = ThingMaker.MakeThing(document);
                CompQuality quality = book.TryGetComp<CompQuality>();
                if (quality == null)
                {
                    throw new InvalidOperationException(
                        documentDefName + " has no CompQuality.");
                }

                quality.SetQuality(
                    QualityCategory.Legendary,
                    ArtGenerationContext.Outsider);

                IntVec3 cell = DropCellFinder.TradeDropSpot(map);
                DropPodUtility.DropThingsNear(
                    cell,
                    map,
                    new List<Thing> { book },
                    110,
                    false,
                    false,
                    true,
                    false,
                    true);

                bool placed = book.SpawnedOrAnyParentSpawned
                    && book.MapHeld == map;
                if (!placed && !book.Destroyed)
                {
                    placed = GenPlace.TryPlaceThing(
                            book,
                            cell,
                            map,
                            ThingPlaceMode.Near)
                        && book.SpawnedOrAnyParentSpawned
                        && book.MapHeld == map;
                }

                if (!placed)
                {
                    if (!book.Destroyed)
                    {
                        book.Destroy(DestroyMode.Vanish);
                    }

                    Log.WarningOnce(
                        "[MaidnoidAdventures] Lore document "
                        + documentDefName
                        + " could not be placed; delivery will be retried.",
                        Gen.HashCombineInt(
                            0x4D414C50,
                            documentDefName.GetHashCode()));
                    return false;
                }

                Messages.Message(
                    "MaidnoidAdventures_LoreDocument_Arrived".Translate(
                        book.LabelNoCount),
                    new LookTargets(book),
                    MessageTypeDefOf.PositiveEvent);
                return true;
            }
            catch (Exception ex)
            {
                if (book != null
                    && book.SpawnedOrAnyParentSpawned
                    && book.MapHeld == map)
                {
                    Messages.Message(
                        "MaidnoidAdventures_LoreDocument_Arrived".Translate(
                            book.LabelNoCount),
                        new LookTargets(book),
                        MessageTypeDefOf.PositiveEvent);
                    return true;
                }

                if (book != null && !book.Destroyed)
                {
                    book.Destroy(DestroyMode.Vanish);
                }

                Log.ErrorOnce(
                    "[MaidnoidAdventures] Failed to deliver lore document "
                    + documentDefName + ": " + ex,
                    Gen.HashCombineInt(
                        0x4D414C45,
                        documentDefName.GetHashCode()));
                return false;
            }
        }

        private static bool PlayerHasLoreDocument(ThingDef document)
        {
            var things = new List<Thing>();
            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                ThingOwnerUtility.GetAllThingsRecursively(
                    maps[index],
                    ThingRequest.ForDef(document),
                    things,
                    true,
                    null,
                    true);
                if (things.Count > 0)
                {
                    return true;
                }
            }

            List<Caravan> caravans = Find.WorldObjects?.Caravans;
            if (caravans == null)
            {
                return false;
            }

            for (int index = 0; index < caravans.Count; index++)
            {
                Caravan caravan = caravans[index];
                if (caravan.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                ThingOwnerUtility.GetAllThingsRecursively(caravan, things);
                if (things.Any(thing => thing.def == document))
                {
                    return true;
                }
            }

            return false;
        }

        private void NormalizeLoreDocumentState()
        {
            grantedLoreDocuments ??= new List<string>();
            pendingLoreDocuments ??= new List<string>();

            NormalizeLoreDocumentList(grantedLoreDocuments);
            NormalizeLoreDocumentList(pendingLoreDocuments);
            pendingLoreDocuments.RemoveAll(
                defName => grantedLoreDocuments.Contains(defName));
        }

        private static void NormalizeLoreDocumentList(List<string> values)
        {
            var unique = new HashSet<string>(StringComparer.Ordinal);
            values.RemoveAll(
                value => value.NullOrEmpty() || !unique.Add(value));
        }

        private void TickLoreDocumentRewards()
        {
            if (Find.TickManager == null
                || Find.TickManager.TicksGame
                    % LoreDocumentRetryIntervalTicks != 0)
            {
                return;
            }

            ReconcileCompletedLoreDocumentRewards();
            TryDeliverPendingLoreDocuments();
        }
    }
}
