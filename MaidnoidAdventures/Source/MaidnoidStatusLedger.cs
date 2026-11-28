using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    public enum MaidnoidStatusLedgerSection
    {
        Connection
    }

    /// <summary>
    /// 통제관의 이식형 지휘 중계기에서 전달되는 수신 회선만 한 줄에 모아 표시한다.
    /// 외전 보상과 장기 운용 기록은 각 설명을 읽을 수 있도록 개별 표시한다.
    /// </summary>
    public sealed class MaidnoidStatusLedgerEntryExtension : DefModExtension
    {
        public MaidnoidStatusLedgerSection section;
    }

    public sealed class Hediff_MaidnoidConnectionLedger : Hediff
    {
        public override string LabelInBrackets
        {
            get
            {
                MaidnoidStatusLedgerSnapshot snapshot =
                    MaidnoidStatusLedger.BuildSnapshot(pawn);
                return "MaidnoidAdventures_StatusLedger_ConnectionCount"
                    .Translate(snapshot.Connections.Count);
            }
        }

        public override string Description
        {
            get
            {
                MaidnoidStatusLedgerSnapshot snapshot =
                    MaidnoidStatusLedger.BuildSnapshot(pawn);
                var result = new StringBuilder(def.Description);
                Pawn overseer = pawn?.GetOverseer();
                if (overseer != null)
                {
                    result.AppendLine();
                    result.AppendLine();
                    result.Append(
                        "MaidnoidAdventures_StatusLedger_Controller"
                            .Translate(overseer.LabelShortCap));
                }

                AppendSection(
                    result,
                    "MaidnoidAdventures_StatusLedger_Connections".Translate(),
                    snapshot.Connections);
                return result.ToString().TrimEndNewlines();
            }
        }

        private static void AppendSection(
            StringBuilder result,
            TaggedString heading,
            List<string> entries)
        {
            MaidnoidStatusLedger.AppendSection(result, heading, entries);
        }
    }

    // 구세이브가 기존 Def와 클래스를 계속 해석할 수 있도록 남겨 둔다.
    // Reconcile에서 제거하고 Visible 패치에서도 숨기므로 새 UI에는 나타나지 않는다.
    public sealed class Hediff_MaidnoidStoryLedger : Hediff
    {
    }

    internal sealed class MaidnoidStatusLedgerSnapshot
    {
        internal readonly List<string> Connections = new List<string>();
    }

    internal static class MaidnoidStatusLedger
    {
        private const string ConnectionLedgerDefName =
            "MaidnoidAdventures_MaidnoidConnectionLedger";
        private const string StoryLedgerDefName =
            "MaidnoidAdventures_MaidnoidStoryLedger";

        internal static void Reconcile(Pawn pawn)
        {
            if (pawn?.RaceProps?.IsMechanoid != true
                || pawn.health?.hediffSet == null)
            {
                return;
            }

            ReconcileLedger(
                pawn,
                ConnectionLedgerDefName,
                HasConnectionEntries(pawn));
            // 2026-09-04 통합판에서 저장된 외전 기록은 제거한다. 실제 외전·
            // 보상 Hediff는 손대지 않아 각 설명과 대사가 다시 개별 표시된다.
            ReconcileLedger(
                pawn,
                StoryLedgerDefName,
                false);
        }

        internal static MaidnoidStatusLedgerSnapshot BuildSnapshot(Pawn pawn)
        {
            var snapshot = new MaidnoidStatusLedgerSnapshot();
            if (pawn?.health?.hediffSet == null)
            {
                return snapshot;
            }

            var seenConnections = new HashSet<string>(StringComparer.Ordinal);
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int index = 0; index < hediffs.Count; index++)
            {
                Hediff hediff = hediffs[index];
                if (hediff?.def == null || IsLedgerDef(hediff.def))
                {
                    continue;
                }

                MaidnoidStatusLedgerEntryExtension extension = hediff.def
                    .GetModExtension<MaidnoidStatusLedgerEntryExtension>();
                if (extension?.section == MaidnoidStatusLedgerSection.Connection)
                {
                    AddEntry(snapshot.Connections, seenConnections, hediff);
                }
            }

            return snapshot;
        }

        internal static bool ShouldHide(Hediff hediff)
        {
            Pawn pawn = hediff?.pawn;
            if (hediff?.def == null
                || pawn?.RaceProps?.IsMechanoid != true)
            {
                return false;
            }

            if (hediff.def.defName == StoryLedgerDefName)
            {
                return true;
            }

            if (IsLedgerDef(hediff.def))
            {
                return false;
            }

            MaidnoidStatusLedgerEntryExtension extension = hediff.def
                .GetModExtension<MaidnoidStatusLedgerEntryExtension>();
            if (extension?.section == MaidnoidStatusLedgerSection.Connection)
            {
                return HasLedger(pawn, ConnectionLedgerDefName);
            }

            return false;
        }

        private static void AddEntry(
            List<string> destination,
            HashSet<string> seen,
            Hediff hediff)
        {
            if (seen.Add(hediff.def.defName))
            {
                // Hediff.Label은 이미 `기본 이름 (단계)` 형태다. 단계를 한 번 더 붙이면
                // "(10초 주기) (10초 주기)"처럼 두 번 나온다.
                destination.Add(hediff.Label);
            }
        }

        private static bool HasConnectionEntries(Pawn pawn)
        {
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int index = 0; index < hediffs.Count; index++)
            {
                MaidnoidStatusLedgerEntryExtension extension = hediffs[index]
                    ?.def?.GetModExtension<MaidnoidStatusLedgerEntryExtension>();
                if (extension?.section == MaidnoidStatusLedgerSection.Connection)
                {
                    return true;
                }
            }

            return false;
        }

        internal static void AppendSection(
            StringBuilder result,
            TaggedString heading,
            List<string> entries)
        {
            if (entries.Count == 0)
            {
                return;
            }

            result.AppendLine();
            result.AppendLine();
            result.AppendLine(heading);
            for (int index = 0; index < entries.Count; index++)
            {
                result.Append("• ");
                result.Append(entries[index]);
                if (index + 1 < entries.Count)
                {
                    result.AppendLine();
                }
            }
        }

        private static void ReconcileLedger(
            Pawn pawn,
            string defName,
            bool shouldHave)
        {
            HediffDef ledgerDef = DefDatabase<HediffDef>
                .GetNamedSilentFail(defName);
            if (ledgerDef == null)
            {
                return;
            }

            Hediff current = pawn.health.hediffSet
                .GetFirstHediffOfDef(ledgerDef);
            if (shouldHave && current == null)
            {
                pawn.health.AddHediff(
                    HediffMaker.MakeHediff(ledgerDef, pawn));
            }
            else if (!shouldHave && current != null)
            {
                pawn.health.RemoveHediff(current);
            }
        }

        private static bool IsLedgerDef(HediffDef def)
        {
            return def.defName == ConnectionLedgerDefName
                || def.defName == StoryLedgerDefName;
        }

        private static bool HasLedger(Pawn pawn, string defName)
        {
            HediffDef ledgerDef = DefDatabase<HediffDef>
                .GetNamedSilentFail(defName);
            return ledgerDef != null
                && pawn.health?.hediffSet?.HasHediff(ledgerDef) == true;
        }

    }

    internal static class MaidnoidStatusLedgerPatches
    {
        internal static void TryInstall(Harmony harmony)
        {
            var target = AccessTools.PropertyGetter(
                typeof(Hediff),
                nameof(Hediff.Visible));
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 메이드노이드 기록의 건강 탭 "
                    + "통합 대상을 찾지 못했습니다. 실제 효과는 유지됩니다.");
                return;
            }

            harmony.Patch(
                target,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidStatusLedgerPatches),
                    nameof(VisiblePostfix)));
        }

        private static void VisiblePostfix(Hediff __instance, ref bool __result)
        {
            if (__result && MaidnoidStatusLedger.ShouldHide(__instance))
            {
                __result = false;
            }
        }
    }
}
