using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    public enum MaidnoidOriginalState
    {
        Unregistered = 0,
        Active = 1,
        Dead = 2,
        Lost = 3
    }

    // 계보를 XML 데이터로 분리한다. 새 개인 외전이 늘어날 때 등록 로직을 복사하지 않고
    // forms 목록만 추가하면 기본형·개량형이 같은 오리지널 슬롯을 공유한다.
    public sealed class MaidnoidOriginalLineageDef : Def
    {
        public List<ThingDef> forms;
        // 다른 계보의 고급 차체와 통합된 뒤에도 이 계보의 인격 기록이
        // 그 폰을 계속 가리킬 수 있게 한다. 자동 원본 등록에는 쓰지 않는다.
        public List<ThingDef> integrationForms;
        public bool requiredForEnding = true;

        internal bool AcceptsForm(ThingDef form)
        {
            return form != null
                && (forms?.Contains(form) == true
                    || integrationForms?.Contains(form) == true);
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (forms == null || forms.Count == 0)
            {
                yield return defName + " has no maidnoid forms.";
                yield break;
            }

            var seen = new HashSet<ThingDef>();
            for (int index = 0; index < forms.Count; index++)
            {
                ThingDef form = forms[index];
                if (form == null)
                {
                    yield return defName + " contains a null form.";
                }
                else if (!seen.Add(form))
                {
                    yield return defName + " contains duplicate form "
                        + form.defName + ".";
                }
                else if (form.race?.IsMechanoid != true)
                {
                    yield return defName + " form " + form.defName
                        + " is not a mechanoid race.";
                }
            }

            if (integrationForms == null)
            {
                yield break;
            }

            for (int index = 0; index < integrationForms.Count; index++)
            {
                ThingDef form = integrationForms[index];
                if (form == null)
                {
                    yield return defName + " contains a null integration form.";
                }
                else if (!seen.Add(form))
                {
                    yield return defName + " contains duplicate form "
                        + form.defName + ".";
                }
                else if (form.race?.IsMechanoid != true)
                {
                    yield return defName + " integration form " + form.defName
                        + " is not a mechanoid race.";
                }
            }
        }
    }

    public sealed class MaidnoidOriginalRecord : IExposable
    {
        public MaidnoidOriginalLineageDef Lineage;
        public Pawn Pawn;
        public MaidnoidOriginalState State;
        public string LastKnownLabel;
        public string LastKnownDefName;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref Lineage, "lineage");
            Scribe_References.Look(ref Pawn, "pawn");
            Scribe_Values.Look(
                ref State,
                "state",
                MaidnoidOriginalState.Unregistered);
            Scribe_Values.Look(ref LastKnownLabel, "lastKnownLabel");
            Scribe_Values.Look(ref LastKnownDefName, "lastKnownDefName");
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private const string ShepherdiOriginalLineageDefName =
            "MaidnoidOriginal_Shepherdi";

        private List<MaidnoidOriginalRecord> originalRecords =
            new List<MaidnoidOriginalRecord>();
        private List<string> endingOriginalLineageDefNames =
            new List<string>();
        private bool endingOriginalRosterInitialized;
        private readonly List<PendingOriginalBackup> pendingOriginalBackups =
            new List<PendingOriginalBackup>();

        internal IReadOnlyList<MaidnoidOriginalRecord> OriginalRecords =>
            originalRecords;

        internal IReadOnlyList<string> EndingOriginalLineageDefNames =>
            endingOriginalLineageDefNames;

        internal bool HasAllEndingOriginals()
        {
            if (!IsScenario || !endingOriginalRosterInitialized)
            {
                return false;
            }

            for (int index = 0;
                index < endingOriginalLineageDefNames.Count;
                index++)
            {
                string defName = endingOriginalLineageDefNames[index];
                MaidnoidOriginalRecord record = originalRecords.Find(
                    candidate => candidate?.Lineage?.defName == defName);
                if (record?.Pawn == null
                    || record.State != MaidnoidOriginalState.Active
                    || record.Pawn.Dead
                    || record.Pawn.Faction != Faction.OfPlayer)
                {
                    return false;
                }
            }

            return true;
        }

        internal bool IsOriginal(Pawn pawn)
        {
            return pawn != null && originalRecords.Any(
                record => record?.Pawn == pawn
                    && record.State != MaidnoidOriginalState.Lost);
        }

        internal MaidnoidOriginalRecord FindOriginal(Pawn pawn)
        {
            return pawn == null
                ? null
                : originalRecords.Find(record => record?.Pawn == pawn);
        }

        internal bool HasActiveOriginal(
            Pawn pawn,
            MaidnoidOriginalLineageDef lineage)
        {
            MaidnoidOriginalRecord record = FindOriginal(pawn);
            return record?.Lineage == lineage
                && record.State == MaidnoidOriginalState.Active;
        }

        internal bool TryRegisterOriginal(Pawn pawn)
        {
            if (!IsScenario
                || pawn == null
                || pawn.Dead
                || pawn.Faction != Faction.OfPlayer)
            {
                return false;
            }

            // 통합 개조는 원본 기록을 새 기체로 먼저 옮긴 뒤 스폰한다.
            // 그 기체가 구버전의 별도 계보에도 등록돼 있더라도 같은 Pawn을
            // 두 번째 오리지널로 다시 등록하지 않는다.
            MaidnoidOriginalRecord pawnRecord = FindOriginal(pawn);
            if (pawnRecord != null)
            {
                pawnRecord.State = MaidnoidOriginalState.Active;
                UpdateLastKnown(pawnRecord, pawn);
                EnsureOriginalMarker(pawn);
                return false;
            }

            if (!TryFindLineage(
                    pawn.def,
                    out MaidnoidOriginalLineageDef lineage))
            {
                return false;
            }

            MaidnoidOriginalRecord existing = originalRecords.Find(
                record => record?.Lineage == lineage);
            if (existing != null)
            {
                if (existing.Pawn == pawn)
                {
                    existing.State = MaidnoidOriginalState.Active;
                    UpdateLastKnown(existing, pawn);
                    EnsureOriginalMarker(pawn);
                }

                // 한 번 등록된 계보는 소실돼도 다음 양산형에게 승계하지 않는다.
                return false;
            }

            // 5-6의 임시 생산 해금으로 먼저 만든 재현 모델은 원본 코어가
            // 아니다. 6장에서 물리적 원본 코어를 설치하기 전에는 이 계보의
            // 오리지널 슬롯을 자동 등록하지 않는다.
            if (lineage.defName == ShepherdiOriginalLineageDefName
                && !HasMilestone(
                    MaidnoidMilestone.ShepherdiOriginalRestored))
            {
                return false;
            }

            var record = new MaidnoidOriginalRecord
            {
                Lineage = lineage,
                Pawn = pawn,
                State = MaidnoidOriginalState.Active
            };
            UpdateLastKnown(record, pawn);
            originalRecords.Add(record);
            EnsureOriginalMarker(pawn);
            return true;
        }

        internal bool TransferOriginal(Pawn from, Pawn to)
        {
            if (from == null || to == null)
            {
                return false;
            }

            MaidnoidOriginalRecord record = FindOriginal(from);
            if (record == null
                || !TryFindLineage(to.def, out MaidnoidOriginalLineageDef target)
                || target != record.Lineage)
            {
                return false;
            }

            record.Pawn = to;
            record.State = to.Dead
                ? MaidnoidOriginalState.Dead
                : MaidnoidOriginalState.Active;
            UpdateLastKnown(record, to);
            EnsureOriginalMarker(to);
            return true;
        }

        internal bool TransferOriginalForIntegration(
            Pawn from,
            Pawn to,
            MaidnoidOriginalLineageDef lineage)
        {
            if (from == null
                || to == null
                || lineage == null
                || !lineage.AcceptsForm(to.def))
            {
                return false;
            }

            MaidnoidOriginalRecord record = originalRecords.Find(
                candidate => candidate?.Pawn == from
                    && candidate.Lineage == lineage);
            if (record == null)
            {
                return false;
            }

            record.Pawn = to;
            record.State = to.Dead
                ? MaidnoidOriginalState.Dead
                : MaidnoidOriginalState.Active;
            UpdateLastKnown(record, to);
            EnsureOriginalMarker(to);
            return true;
        }

        internal void NotifyOriginalResurrected(Pawn pawn)
        {
            MaidnoidOriginalRecord record = FindOriginal(pawn);
            if (record == null)
            {
                return;
            }

            record.State = pawn.Dead
                ? MaidnoidOriginalState.Dead
                : MaidnoidOriginalState.Active;
            UpdateLastKnown(record, pawn);
            EnsureOriginalMarker(pawn);
        }

        internal void NotifyOriginalCorpseDestroyed(
            Pawn pawn,
            Map preferredMap,
            IntVec3 preferredCell,
            bool notifyPlayer)
        {
            MaidnoidOriginalRecord record = FindOriginal(pawn);
            if (record == null || !pawn.Dead)
            {
                return;
            }

            UpdateLastKnown(record, pawn);
            record.State = MaidnoidOriginalState.Dead;

            // Corpse.Destroy는 내부 폰을 컨테이너에서 꺼낸 뒤 장비와 건강 상태를 정리한다.
            // 그 동일 폰을 월드 폰으로 먼저 보존하고 다음 틱에 백업 코어로 옮겨,
            // 폭발의 동일 피해 열거에 새 코어가 다시 휘말리는 일을 피한다.
            if (Find.WorldPawns != null
                && !Find.WorldPawns.Contains(pawn)
                && !pawn.Spawned)
            {
                Find.WorldPawns.PassToWorld(
                    pawn,
                    PawnDiscardDecideMode.KeepForever);
            }

            QueueOriginalBackup(
                pawn,
                preferredMap,
                preferredCell,
                notifyPlayer);
        }

        private void TickOriginalBackups()
        {
            if (pendingOriginalBackups.Count == 0)
            {
                return;
            }

            for (int index = pendingOriginalBackups.Count - 1;
                index >= 0;
                index--)
            {
                PendingOriginalBackup pending = pendingOriginalBackups[index];
                if (pending.Pawn == null
                    || !pending.Pawn.Dead
                    || pending.Pawn.Corpse != null)
                {
                    pendingOriginalBackups.RemoveAt(index);
                    continue;
                }

                Map map = ResolveBackupMap(pending.Map);
                if (map == null)
                {
                    continue;
                }

                IntVec3 cell = pending.Cell.IsValid
                    && pending.Cell.InBounds(map)
                    ? pending.Cell
                    : DropCellFinder.TradeDropSpot(map);
                if (TrySpawnOriginalBackup(pending.Pawn, map, cell))
                {
                    if (pending.NotifyPlayer)
                    {
                        Messages.Message(
                            "MaidnoidAdventures_OriginalBackup_Recovered"
                                .Translate(pending.Pawn.LabelShortCap),
                            pending.Pawn.Corpse,
                            MessageTypeDefOf.PositiveEvent);
                    }

                    pendingOriginalBackups.RemoveAt(index);
                }
            }
        }

        private void ExposeOriginalRegistry()
        {
            Scribe_Collections.Look(
                ref originalRecords,
                "maidnoidOriginalRecords",
                LookMode.Deep);
            Scribe_Collections.Look(
                ref endingOriginalLineageDefNames,
                "maidnoidEndingOriginalLineages",
                LookMode.Value);
            Scribe_Values.Look(
                ref endingOriginalRosterInitialized,
                "maidnoidEndingOriginalRosterInitialized",
                false);

            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            originalRecords ??= new List<MaidnoidOriginalRecord>();
            endingOriginalLineageDefNames ??= new List<string>();
            var uniqueEndingLineages = new HashSet<string>(
                StringComparer.Ordinal);
            endingOriginalLineageDefNames.RemoveAll(
                defName => defName.NullOrEmpty()
                    || !uniqueEndingLineages.Add(defName));
            originalRecords.RemoveAll(
                record => record?.Lineage == null
                    || record.State == MaidnoidOriginalState.Unregistered);

            var seen = new HashSet<MaidnoidOriginalLineageDef>();
            originalRecords.RemoveAll(record => !seen.Add(record.Lineage));
            for (int index = 0; index < originalRecords.Count; index++)
            {
                MaidnoidOriginalRecord record = originalRecords[index];
                if (record.Pawn == null)
                {
                    record.State = MaidnoidOriginalState.Lost;
                    continue;
                }

                record.State = record.Pawn.Dead
                    ? MaidnoidOriginalState.Dead
                    : MaidnoidOriginalState.Active;
                UpdateLastKnown(record, record.Pawn);
            }
        }

        private void FinalizeOriginalRegistry()
        {
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (!IsScenario || !ReferenceEquals(
                        MaidnoidCampaignUtility.Progress, this))
                {
                    return;
                }

                InitializeEndingOriginalRoster();
                if (!HasMilestone(
                        MaidnoidMilestone.ShepherdiOriginalRestored))
                {
                    ClearPrematureShepherdiOriginalSlot();
                }

                // 기존 저장 이관: 기록이 없는 계보만 현재 보유 개체 중 가장 오래된 ID를 등록한다.
                // 이미 소실 기록이 있는 계보는 절대로 다시 채우지 않는다.
                List<Pawn> candidates = PawnsFinder.All_AliveOrDead?
                    .Where(pawn => pawn != null
                        && !pawn.Dead
                        && pawn.Faction == Faction.OfPlayer)
                    .OrderBy(pawn => pawn.thingIDNumber)
                    .ToList();
                if (candidates == null)
                {
                    return;
                }

                for (int index = 0; index < candidates.Count; index++)
                {
                    TryRegisterOriginal(candidates[index]);
                }

                for (int index = 0; index < originalRecords.Count; index++)
                {
                    Pawn pawn = originalRecords[index]?.Pawn;
                    if (pawn != null)
                    {
                        EnsureOriginalMarker(pawn);
                        if (pawn.Dead && pawn.Corpse == null)
                        {
                            QueueOriginalBackup(
                                pawn,
                                ResolveBackupMap(null),
                                IntVec3.Invalid,
                                false);
                        }
                    }
                }

                // The original registry is now fully available. This repairs
                // saves that completed the recall with an early prototype but
                // did not receive the gated Buster milestone.
                if (MaidnoidSortieTraumaProgression.CanUnlockBuster(this))
                {
                    TryCompleteMilestone(
                        MaidnoidMilestone.SortieBusterUnlocked);
                }
            });
        }

        private void ClearPrematureShepherdiOriginalSlot()
        {
            if (originalRecords == null)
            {
                return;
            }

            for (int index = originalRecords.Count - 1;
                index >= 0;
                index--)
            {
                MaidnoidOriginalRecord record = originalRecords[index];
                if (record?.Lineage?.defName
                    != ShepherdiOriginalLineageDefName)
                {
                    continue;
                }

                Pawn pawn = record.Pawn;
                HediffDef marker = MaidnoidOriginalDefOf
                    .MaidnoidAdventures_OriginalMaidnoid;
                Hediff hediff = marker == null
                    ? null
                    : pawn?.health?.hediffSet
                        ?.GetFirstHediffOfDef(marker);
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }

                originalRecords.RemoveAt(index);
            }
        }

        private void QueueOriginalBackup(
            Pawn pawn,
            Map map,
            IntVec3 cell,
            bool notifyPlayer)
        {
            if (pawn == null
                || pendingOriginalBackups.Any(pending => pending.Pawn == pawn))
            {
                return;
            }

            pendingOriginalBackups.Add(new PendingOriginalBackup
            {
                Pawn = pawn,
                Map = map,
                Cell = cell,
                NotifyPlayer = notifyPlayer
            });
        }

        private static Map ResolveBackupMap(Map preferred)
        {
            if (preferred != null && Find.Maps.Contains(preferred))
            {
                return preferred;
            }

            return Find.Maps.FirstOrDefault(map => map.IsPlayerHome)
                ?? Find.Maps.FirstOrDefault();
        }

        private static bool TrySpawnOriginalBackup(
            Pawn pawn,
            Map map,
            IntVec3 cell)
        {
            ThingDef backupDef = MaidnoidOriginalDefOf
                .MaidnoidAdventures_OriginalIdentityBackup;
            if (pawn == null || map == null || backupDef == null)
            {
                return false;
            }

            if (pawn.IsWorldPawn())
            {
                Find.WorldPawns.RemovePawn(pawn);
            }

            var backup = ThingMaker.MakeThing(backupDef)
                as MaidnoidOriginalIdentityBackup;
            if (backup == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] Original identity backup def did "
                    + "not create MaidnoidOriginalIdentityBackup.");
                return false;
            }

            backup.InnerPawn = pawn;
            if (GenPlace.TryPlaceThing(
                backup,
                cell,
                map,
                ThingPlaceMode.Near))
            {
                return true;
            }

            // 배치에 실패했으면 폰을 다시 월드 레지스트리에 보존한다.
            backup.InnerPawn = null;
            backup.Destroy(DestroyMode.Vanish);
            if (!Find.WorldPawns.Contains(pawn))
            {
                Find.WorldPawns.PassToWorld(
                    pawn,
                    PawnDiscardDecideMode.KeepForever);
            }

            return false;
        }

        private void InitializeEndingOriginalRoster()
        {
            List<string> requiredLineages = DefDatabase<
                    MaidnoidOriginalLineageDef>
                .AllDefsListForReading
                .Where(lineage => lineage.requiredForEnding)
                .Select(lineage => lineage.defName)
                .OrderBy(defName => defName, StringComparer.Ordinal)
                .ToList();

            if (!endingOriginalRosterInitialized)
            {
                endingOriginalLineageDefNames = requiredLineages;
                endingOriginalRosterInitialized = true;
                return;
            }

            // 현재 Def에서 더는 엔딩 필수가 아닌 구형 계보를 기존 저장의
            // 귀환 명단에서도 제거한다. 레드나이트처럼 별도 기체 전제를
            // 철회한 계보가 소실 상태로 남아 엔딩을 영구 봉쇄하면 안 된다.
            var requiredSet = new HashSet<string>(
                requiredLineages,
                StringComparer.Ordinal);
            endingOriginalLineageDefNames.RemoveAll(
                defName => !requiredSet.Contains(defName));

            // 엔딩 구현 전 저장도 현재 로드된 전 외전을 완주할 수 있다.
            // 그 외전의 필수 참가자(프리메라·모르건)를 명단에서만 면제하면
            // "전 오리지널 귀환" 조건과 실제 진행표가 어긋나므로 누락된
            // requiredForEnding 계보만 멱등적으로 보충한다.
            var known = new HashSet<string>(
                endingOriginalLineageDefNames,
                StringComparer.Ordinal);
            for (int index = 0; index < requiredLineages.Count; index++)
            {
                string defName = requiredLineages[index];
                if (known.Add(defName))
                {
                    endingOriginalLineageDefNames.Add(defName);
                }
            }

            endingOriginalLineageDefNames.Sort(StringComparer.Ordinal);
            endingOriginalRosterInitialized = true;
        }

        private static bool TryFindLineage(
            ThingDef form,
            out MaidnoidOriginalLineageDef lineage)
        {
            lineage = null;
            if (form == null)
            {
                return false;
            }

            List<MaidnoidOriginalLineageDef> defs =
                DefDatabase<MaidnoidOriginalLineageDef>.AllDefsListForReading;
            for (int index = 0; index < defs.Count; index++)
            {
                MaidnoidOriginalLineageDef candidate = defs[index];
                if (candidate?.forms != null && candidate.forms.Contains(form))
                {
                    lineage = candidate;
                    return true;
                }
            }

            return false;
        }

        private static void EnsureOriginalMarker(Pawn pawn)
        {
            HediffDef marker = MaidnoidOriginalDefOf
                .MaidnoidAdventures_OriginalMaidnoid;
            if (pawn?.health?.hediffSet == null
                || marker == null
                || pawn.health.hediffSet.HasHediff(marker))
            {
                return;
            }

            pawn.health.AddHediff(marker);
        }

        private static void UpdateLastKnown(
            MaidnoidOriginalRecord record,
            Pawn pawn)
        {
            record.LastKnownLabel = pawn.LabelShortCap;
            record.LastKnownDefName = pawn.def?.defName;
        }
    }

    [DefOf]
    public static class MaidnoidOriginalDefOf
    {
        public static HediffDef MaidnoidAdventures_OriginalMaidnoid;
        public static ThingDef MaidnoidAdventures_OriginalIdentityBackup;

        static MaidnoidOriginalDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MaidnoidOriginalDefOf));
        }
    }

    internal sealed class PendingOriginalBackup
    {
        public Pawn Pawn;
        public Map Map;
        public IntVec3 Cell;
        public bool NotifyPlayer;
    }

    public sealed class MaidnoidOriginalIdentityBackup : Corpse
    {
        public override string LabelNoCount =>
            "MaidnoidAdventures_OriginalBackup_Label".Translate(
                InnerPawn?.LabelShortCap
                ?? "MaidnoidAdventures_OriginalBackup_Unknown".Translate());

        public override void DynamicDrawPhaseAt(
            DrawPhase phase,
            Vector3 drawLoc,
            bool flip = false)
        {
            if (phase == DrawPhase.Draw)
            {
                Graphic.Draw(
                    drawLoc,
                    flip ? Rotation.Opposite : Rotation,
                    this);
            }
        }

        public override string GetInspectString()
        {
            return "MaidnoidAdventures_OriginalBackup_Inspect".Translate(
                InnerPawn?.LabelShortCap
                ?? "MaidnoidAdventures_OriginalBackup_Unknown".Translate());
        }
    }

    public sealed class MaidnoidOriginalResurrectionExtension : DefModExtension
    {
        public MechWeightClassDef weightClass;
    }

    public sealed class Bill_ResurrectOriginalMaidnoid : Bill_ResurrectMech
    {
        public Bill_ResurrectOriginalMaidnoid()
        {
        }

        public Bill_ResurrectOriginalMaidnoid(
            RecipeDef recipe,
            Precept_ThingStyle precept = null)
            : base(recipe, precept)
        {
        }

        public override bool IsFixedOrAllowedIngredient(Thing thing)
        {
            if (!base.IsFixedOrAllowedIngredient(thing))
            {
                return false;
            }

            if (thing is not Corpse corpse)
            {
                return true;
            }

            MaidnoidOriginalResurrectionExtension extension =
                recipe.GetModExtension<MaidnoidOriginalResurrectionExtension>();
            Pawn pawn = corpse.InnerPawn;
            return pawn != null
                && pawn.RaceProps.mechWeightClass == extension?.weightClass
                && MaidnoidCampaignUtility.Progress?.IsOriginal(pawn) == true;
        }

        public override bool PawnAllowedToStartAnew(Pawn pawn)
        {
            if (!base.PawnAllowedToStartAnew(pawn))
            {
                return false;
            }

            if (State != FormingState.Gathering
                || Gestator.ResurrectingMechCorpse != null)
            {
                return true;
            }

            List<Thing> corpses = Map?.listerThings
                ?.ThingsInGroup(ThingRequestGroup.Corpse);
            bool foundOriginal = false;
            bool foundWithBandwidth = false;
            if (corpses != null)
            {
                for (int index = 0; index < corpses.Count; index++)
                {
                    if (corpses[index] is not Corpse corpse
                        || !IsFixedOrAllowedIngredient(corpse)
                        || corpse.IsForbidden(pawn)
                        || !pawn.CanReach(
                            corpse,
                            PathEndMode.Touch,
                            Danger.Deadly))
                    {
                        continue;
                    }

                    foundOriginal = true;
                    if (pawn.mechanitor?.HasBandwidthToResurrect(corpse) == true)
                    {
                        foundWithBandwidth = true;
                        break;
                    }
                }
            }

            if (!foundOriginal)
            {
                JobFailReason.Is(
                    "MaidnoidAdventures_OriginalResurrection_NoCorpse"
                        .Translate());
                return false;
            }

            if (!foundWithBandwidth)
            {
                JobFailReason.Is("NotEnoughBandwidth".Translate());
                return false;
            }

            return true;
        }

        public override Thing CreateProducts()
        {
            Thing product = base.CreateProducts();
            if (product is Pawn pawn)
            {
                MaidnoidCampaignUtility.Progress
                    ?.NotifyOriginalResurrected(pawn);
            }

            return product;
        }
    }

    internal static class MaidnoidOriginalPatches
    {
        public static void TryInstall(Harmony harmony)
        {
            MethodInfo makeBill = AccessTools.Method(
                typeof(BillUtility),
                nameof(BillUtility.MakeNewBill));
            MethodInfo setFaction = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.SetFaction),
                new[] { typeof(Faction), typeof(Pawn) });
            MethodInfo spawnSetup = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.SpawnSetup),
                new[] { typeof(Map), typeof(bool) });
            MethodInfo destroyCorpse = AccessTools.Method(
                typeof(Corpse),
                nameof(Corpse.Destroy),
                new[] { typeof(DestroyMode) });

            if (makeBill == null
                || setFaction == null
                || spawnSetup == null
                || destroyCorpse == null)
            {
                throw new MissingMethodException(
                    "An original-maidnoid registration hook was not found.");
            }

            harmony.Patch(
                makeBill,
                prefix: new HarmonyMethod(
                    typeof(MaidnoidOriginalPatches),
                    nameof(MakeNewBillPrefix)));
            harmony.Patch(
                setFaction,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidOriginalPatches),
                    nameof(PawnOwnershipPostfix)));
            harmony.Patch(
                spawnSetup,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidOriginalPatches),
                    nameof(PawnOwnershipPostfix)));
            harmony.Patch(
                destroyCorpse,
                prefix: new HarmonyMethod(
                    typeof(MaidnoidOriginalPatches),
                    nameof(CorpseDestroyPrefix)),
                postfix: new HarmonyMethod(
                    typeof(MaidnoidOriginalPatches),
                    nameof(CorpseDestroyPostfix)));
        }

        public static bool MakeNewBillPrefix(
            RecipeDef recipe,
            Precept_ThingStyle precept,
            ref Bill __result)
        {
            if (recipe?.GetModExtension<
                    MaidnoidOriginalResurrectionExtension>() == null)
            {
                return true;
            }

            __result = new Bill_ResurrectOriginalMaidnoid(recipe, precept);
            return false;
        }

        public static void PawnOwnershipPostfix(Pawn __instance)
        {
            if (__instance?.Faction == Faction.OfPlayer)
            {
                MaidnoidCampaignUtility.Progress
                    ?.TryRegisterOriginal(__instance);
            }
        }

        public static void CorpseDestroyPrefix(
            Corpse __instance,
            out OriginalCorpseDestroyState __state)
        {
            Pawn pawn = __instance?.InnerPawn;
            __state = new OriginalCorpseDestroyState
            {
                Pawn = pawn,
                Map = __instance?.MapHeld,
                Cell = __instance?.PositionHeld ?? IntVec3.Invalid,
                WasBackup = __instance is MaidnoidOriginalIdentityBackup,
                WasDeadOriginal = pawn?.Dead == true
                    && MaidnoidCampaignUtility.Progress?.IsOriginal(pawn) == true
            };
        }

        public static void CorpseDestroyPostfix(
            OriginalCorpseDestroyState __state)
        {
            if (__state?.WasDeadOriginal != true || !__state.Pawn.Dead)
            {
                return;
            }

            MaidnoidCampaignUtility.Progress?.NotifyOriginalCorpseDestroyed(
                __state.Pawn,
                __state.Map,
                __state.Cell,
                !__state.WasBackup);
        }
    }

    public sealed class OriginalCorpseDestroyState
    {
        public Pawn Pawn;
        public Map Map;
        public IntVec3 Cell;
        public bool WasBackup;
        public bool WasDeadOriginal;
    }

    [StaticConstructorOnStartup]
    internal static class MaidnoidOriginalResurrectionRecipes
    {
        static MaidnoidOriginalResurrectionRecipes()
        {
            List<RecipeDef> recipes = DefDatabase<RecipeDef>
                .AllDefsListForReading
                .Where(recipe => recipe.GetModExtension<
                    MaidnoidOriginalResurrectionExtension>() != null)
                .ToList();
            List<MaidnoidOriginalLineageDef> lineages =
                DefDatabase<MaidnoidOriginalLineageDef>.AllDefsListForReading;
            ThingDef backupDef = MaidnoidOriginalDefOf
                .MaidnoidAdventures_OriginalIdentityBackup;

            for (int recipeIndex = 0;
                recipeIndex < recipes.Count;
                recipeIndex++)
            {
                RecipeDef recipe = recipes[recipeIndex];
                if (backupDef != null)
                {
                    recipe.fixedIngredientFilter.SetAllow(backupDef, true);
                }

                MechWeightClassDef weight = recipe.GetModExtension<
                    MaidnoidOriginalResurrectionExtension>().weightClass;
                for (int lineageIndex = 0;
                    lineageIndex < lineages.Count;
                    lineageIndex++)
                {
                    List<ThingDef> forms = lineages[lineageIndex].forms;
                    for (int formIndex = 0;
                        formIndex < forms.Count;
                        formIndex++)
                    {
                        ThingDef form = forms[formIndex];
                        ThingDef corpse = form?.race?.corpseDef;
                        if (corpse != null
                            && form.race?.mechWeightClass == weight)
                        {
                            recipe.fixedIngredientFilter.SetAllow(
                                corpse,
                                true);
                        }
                    }
                }
            }
        }
    }
}
