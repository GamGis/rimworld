using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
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
}
