using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    public sealed class MaidnoidCampaignThreatReservation : IExposable
    {
        public Map map;
        public int ownerQuestId = -1;
        public int quietUntilTick = -1;
        public bool active;

        public void ExposeData()
        {
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref ownerQuestId, "ownerQuestId", -1);
            Scribe_Values.Look(ref quietUntilTick, "quietUntilTick", -1);
            Scribe_Values.Look(ref active, "active", false);
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private const int ThreatQuietPeriodTicks = 60000;
        private List<MaidnoidCampaignThreatReservation>
            campaignThreatReservations =
                new List<MaidnoidCampaignThreatReservation>();

        internal bool ReserveCampaignThreat(Map map, int ownerQuestId)
        {
            if (!IsScenario || map == null || ownerQuestId < 0)
            {
                return false;
            }

            MaidnoidCampaignThreatReservation reservation =
                FindThreatReservation(map, true);
            if (reservation.active
                && reservation.ownerQuestId != ownerQuestId)
            {
                return false;
            }

            reservation.active = true;
            reservation.ownerQuestId = ownerQuestId;
            ObserveCurrentThreatState(reservation);
            return true;
        }

        internal bool CanLaunchCampaignThreat(
            Map map,
            int ownerQuestId)
        {
            if (!ReserveCampaignThreat(map, ownerQuestId))
            {
                return false;
            }

            MaidnoidCampaignThreatReservation reservation =
                FindThreatReservation(map, false);
            int now = Find.TickManager?.TicksGame ?? 0;
            return reservation != null
                && now >= reservation.quietUntilTick;
        }

        internal void NotifyCampaignWaveEnded(
            Map map,
            int ownerQuestId)
        {
            MaidnoidCampaignThreatReservation reservation =
                FindOwnedThreatReservation(map, ownerQuestId);
            if (reservation == null)
            {
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            reservation.quietUntilTick =
                System.Math.Max(
                    reservation.quietUntilTick,
                    now + ThreatQuietPeriodTicks);
        }

        internal void ReleaseCampaignThreat(
            Map map,
            int ownerQuestId)
        {
            MaidnoidCampaignThreatReservation reservation =
                FindOwnedThreatReservation(map, ownerQuestId);
            if (reservation == null)
            {
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            reservation.active = false;
            reservation.ownerQuestId = -1;
            reservation.quietUntilTick =
                System.Math.Max(
                    reservation.quietUntilTick,
                    now + ThreatQuietPeriodTicks);
        }

        internal bool BlocksRandomMajorThreat(Map map)
        {
            if (!IsScenario || map == null)
            {
                return false;
            }

            MaidnoidCampaignThreatReservation reservation =
                FindThreatReservation(map, false);
            if (reservation == null)
            {
                return false;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            return reservation.active || now < reservation.quietUntilTick;
        }

        private MaidnoidCampaignThreatReservation
            FindOwnedThreatReservation(Map map, int ownerQuestId)
        {
            MaidnoidCampaignThreatReservation reservation =
                FindThreatReservation(map, false);
            return reservation != null
                && reservation.ownerQuestId == ownerQuestId
                    ? reservation
                    : null;
        }

        private MaidnoidCampaignThreatReservation FindThreatReservation(
            Map map,
            bool create)
        {
            campaignThreatReservations ??=
                new List<MaidnoidCampaignThreatReservation>();
            for (int index = campaignThreatReservations.Count - 1;
                 index >= 0;
                 index--)
            {
                MaidnoidCampaignThreatReservation reservation =
                    campaignThreatReservations[index];
                if (reservation?.map == null)
                {
                    campaignThreatReservations.RemoveAt(index);
                    continue;
                }

                if (reservation.map == map)
                {
                    return reservation;
                }
            }

            if (!create)
            {
                return null;
            }

            var created = new MaidnoidCampaignThreatReservation
            {
                map = map
            };
            campaignThreatReservations.Add(created);
            return created;
        }

        private static void ObserveCurrentThreatState(
            MaidnoidCampaignThreatReservation reservation)
        {
            if (reservation?.map == null)
            {
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            int lastThreatTick =
                reservation.map.StoryState?.LastThreatBigTick ?? -1;
            if (lastThreatTick >= 0)
            {
                reservation.quietUntilTick =
                    System.Math.Max(
                        reservation.quietUntilTick,
                        lastThreatTick + ThreatQuietPeriodTicks);
            }

            if (GenHostility.AnyHostileActiveThreatToPlayer(
                reservation.map))
            {
                reservation.quietUntilTick =
                    System.Math.Max(
                        reservation.quietUntilTick,
                        now + ThreatQuietPeriodTicks);
            }
        }

        private void ExposeCampaignThreatCoordinator()
        {
            Scribe_Collections.Look(
                ref campaignThreatReservations,
                "maidnoidCampaignThreatReservations",
                LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                campaignThreatReservations ??=
                    new List<MaidnoidCampaignThreatReservation>();
            }
        }
    }

    internal static class MaidnoidCampaignThreatPatches
    {
        public static void TryInstall(Harmony harmony)
        {
            var target = AccessTools.Method(
                typeof(IncidentWorker),
                nameof(IncidentWorker.CanFireNow));
            if (target == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] Incident threat-spacing "
                    + "entry point was not found.");
                return;
            }

            harmony.Patch(
                target,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidCampaignThreatPatches),
                    nameof(CanFireNowPostfix)));
        }

        private static void CanFireNowPostfix(
            IncidentWorker __instance,
            IncidentParms parms,
            ref bool __result)
        {
            if (!__result
                || parms == null
                || parms.forced
                || __instance?.def?.category
                    != IncidentCategoryDefOf.ThreatBig
                || !(parms.target is Map map))
            {
                return;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.BlocksRandomMajorThreat(map) == true)
            {
                __result = false;
            }
        }
    }

    internal static class MaidnoidCampaignThreatUtility
    {
        // currentPoints에는 이미 현재 이야기꾼 난이도의 threatScale이 반영되어 있다.
        // 최저·상한만 같은 배율로 한 번 조정해 이중 배율을 피한다.
        public static float ApplyChapterBudget(
            float currentPoints,
            float factor,
            float standardMinimum,
            float standardCap)
        {
            float difficultyScale =
                Find.Storyteller?.difficulty?.threatScale ?? 1f;
            difficultyScale = Mathf.Clamp(difficultyScale, 0.1f, 5f);
            float minimum = Mathf.Max(35f,
                standardMinimum * difficultyScale);
            float cap = Mathf.Max(minimum,
                standardCap * difficultyScale);
            cap = Mathf.Min(cap, 10000f);
            return Mathf.Clamp(currentPoints * factor, minimum, cap);
        }

        public static bool Reserve(Map map, int ownerQuestId)
        {
            return MaidnoidCampaignUtility.Progress
                ?.ReserveCampaignThreat(map, ownerQuestId) == true;
        }

        public static bool CanLaunch(Map map, int ownerQuestId)
        {
            return MaidnoidCampaignUtility.Progress
                ?.CanLaunchCampaignThreat(map, ownerQuestId) == true;
        }

        public static void NotifyWaveEnded(Map map, int ownerQuestId)
        {
            MaidnoidCampaignUtility.Progress
                ?.NotifyCampaignWaveEnded(map, ownerQuestId);
        }

        public static void Release(Map map, int ownerQuestId)
        {
            MaidnoidCampaignUtility.Progress
                ?.ReleaseCampaignThreat(map, ownerQuestId);
        }
    }

    public sealed class QuestNode_MaidnoidApplyThreatBudget
        : QuestNode
    {
        public SlateRef<float> points;
        public float factor = 1f;
        public float standardMinimum = 300f;
        public float standardCap = 1000f;
        public string storeAs = "points";

        protected override bool TestRunInt(Slate slate)
        {
            return !storeAs.NullOrEmpty()
                && factor > 0f
                && standardMinimum >= 0f
                && standardCap >= standardMinimum;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            slate.Set(
                storeAs,
                MaidnoidCampaignThreatUtility.ApplyChapterBudget(
                    points.GetValue(slate),
                    factor,
                    standardMinimum,
                    standardCap));
        }
    }

    public static class MaidnoidCampaignCombatAuditDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "현재 전장 병력 실측 복사",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CopyCurrentMapAudit()
        {
            Map map = Find.CurrentMap;
            if (map == null
                || MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                Messages.Message(
                    "MA 시나리오 전장에서만 병력을 실측할 수 있습니다.",
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            List<Pawn> enemies = pawns
                .Where(pawn => pawn != null
                    && !pawn.Dead
                    && pawn.HostileTo(Faction.OfPlayer))
                .ToList();
            List<Pawn> players = pawns
                .Where(pawn => pawn?.Faction == Faction.OfPlayer
                    && !pawn.Dead)
                .ToList();

            float enemyCombatPower = enemies.Sum(
                pawn => pawn.kindDef?.combatPower ?? 0f);
            float threatScale =
                Find.Storyteller?.difficulty?.threatScale ?? 1f;
            float currentThreatPoints =
                StorytellerUtility.DefaultThreatPointsNow(map);
            int playerDowned = players.Count(pawn => pawn.Downed);
            int playerInjured = players.Count(HasInjury);

            var report = new StringBuilder();
            report.AppendLine("[MaidnoidAdventures campaign combat audit]");
            report.Append("tick=").AppendLine(
                (Find.TickManager?.TicksGame ?? 0).ToString());
            report.Append("map=")
                .Append(map.Parent?.LabelCap ?? map.ToString())
                .Append(" tile=")
                .AppendLine(map.Tile.ToString());
            report.Append("threatScale=")
                .Append(threatScale.ToString("0.###"))
                .Append(" storytellerPointsNow=")
                .AppendLine(currentThreatPoints.ToString("0.##"));
            report.Append("enemies=")
                .Append(enemies.Count)
                .Append(" combatPower=")
                .AppendLine(enemyCombatPower.ToString("0.##"));

            foreach (IGrouping<PawnKindDef, Pawn> group in enemies
                         .GroupBy(pawn => pawn.kindDef)
                         .OrderBy(group => group.Key?.defName))
            {
                report.Append("  ")
                    .Append(group.Key?.defName ?? "<unknown>")
                    .Append(" x")
                    .Append(group.Count())
                    .Append(" (CP ")
                    .Append(group.Sum(
                        pawn => pawn.kindDef?.combatPower ?? 0f)
                        .ToString("0.##"))
                    .AppendLine(")");
            }

            report.Append("playerPawns=")
                .Append(players.Count)
                .Append(" downed=")
                .Append(playerDowned)
                .Append(" injured=")
                .AppendLine(playerInjured.ToString());

            string text = report.ToString().TrimEnd();
            GUIUtility.systemCopyBuffer = text;
            Log.Message(text);
            Messages.Message(
                "현재 전장 병력 실측값을 클립보드와 로그에 복사했습니다.",
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        private static bool HasInjury(Pawn pawn)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return false;
            }

            for (int index = 0; index < hediffs.Count; index++)
            {
                if (hediffs[index] is Hediff_Injury
                    && hediffs[index].Severity > 0f)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
