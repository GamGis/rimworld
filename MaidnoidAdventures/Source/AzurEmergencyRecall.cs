using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    // 파견 중인 아주르트레일을 전투 때문에 조기 귀환시킨다.
    //
    // 원작은 파견 폰을 월드 폰으로 옮기고 FlyAwayReturnWorldManager의
    // private ReturnTicket에 귀환 시각과 착륙 정보를 저장한다. 임의로 새 폰을
    // 만들거나 모든 월드 폰을 훑어 소환하면 동일 개체 보존과 다중 정착지 경계가
    // 깨지므로, 이 기능은 실제 티켓의 dueTick만 앞당긴다.
    //
    // 조기 귀환으로 짧은 파견을 반복해 보상을 얻지 못하도록 화물·상단·임무
    // payload는 귀환 신호를 보낼 때 제거한다. 다음 정상 파견 때 원작 AbilityComp가
    // 세 값을 다시 채우므로 이후 파견에는 영향이 없다.
    internal static class AzurEmergencyRecallUtility
    {
        public const string AzurDefName = "Mech_Azurtrail";
        public const string AnchorDefName = "AT_RecallStation";
        public const string ControlStationDefName = "AT_FlagStation";

        private const BindingFlags AnyField =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static bool reflectionResolved;
        private static bool reflectionAvailable;

        private static MethodInfo ensureManagerMethod;
        private static FieldInfo ticketsField;
        private static FieldInfo ticketPawnField;
        private static FieldInfo ticketMapIdField;
        private static FieldInfo ticketLandingCellField;
        private static FieldInfo ticketDueTickField;

        private static Type payloadCompType;
        private static FieldInfo payloadOptionsField;
        private static FieldInfo payloadItemDefNameField;
        private static FieldInfo payloadItemCountField;
        private static Type traderCompType;
        private static FieldInfo traderEnabledField;
        private static Type questCompType;
        private static FieldInfo questEnabledField;

        public static bool IsRecallStation(Thing thing)
        {
            string defName = thing?.def?.defName;
            return defName == AnchorDefName
                || defName == ControlStationDefName;
        }

        public static int CountActiveDispatches(Map map)
        {
            if (!TryGetTickets(out IList tickets) || map == null)
            {
                return 0;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            int count = 0;
            for (int index = 0; index < tickets.Count; index++)
            {
                if (IsEligibleTicket(tickets[index], map, now, out _))
                {
                    count++;
                }
            }

            return count;
        }

        public static int Recall(Map map, IntVec3 landingCell)
        {
            if (!TryGetTickets(out IList tickets) || map == null)
            {
                return 0;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            int recalled = 0;
            for (int index = 0; index < tickets.Count; index++)
            {
                object ticket = tickets[index];
                if (!IsEligibleTicket(ticket, map, now, out Pawn pawn)
                    || !ClearDispatchRewards(pawn))
                {
                    continue;
                }

                try
                {
                    ticketMapIdField.SetValue(ticket, map.uniqueID);
                    ticketLandingCellField.SetValue(ticket, landingCell);
                    ticketDueTickField.SetValue(ticket, now);
                    recalled++;
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        "[MaidnoidAdventures] Azur emergency recall ticket "
                        + "could not be updated: "
                        + exception.GetBaseException().Message);
                }
            }

            return recalled;
        }

        public static bool TryFindLandingCell(
            Thing station,
            out IntVec3 landingCell)
        {
            landingCell = IntVec3.Invalid;
            Map map = station?.Map;
            if (map == null)
            {
                return false;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(
                         station.Position, 12f, true))
            {
                if (cell.InBounds(map)
                    && cell.Standable(map)
                    && !cell.Roofed(map))
                {
                    landingCell = cell;
                    return true;
                }
            }

            return false;
        }

        private static bool IsEligibleTicket(
            object ticket,
            Map map,
            int now,
            out Pawn pawn)
        {
            pawn = null;
            if (ticket == null)
            {
                return false;
            }

            try
            {
                pawn = ticketPawnField.GetValue(ticket) as Pawn;
                int targetMapId = (int)ticketMapIdField.GetValue(ticket);
                int dueTick = (int)ticketDueTickField.GetValue(ticket);
                return pawn != null
                    && MaidnoidFormSwitchUtility.MatchesFamily(
                        pawn, AzurDefName)
                    && pawn.Faction == Faction.OfPlayer
                    && !pawn.Spawned
                    && !pawn.Dead
                    && !pawn.Destroyed
                    && Find.WorldPawns != null
                    && Find.WorldPawns.Contains(pawn)
                    && targetMapId == map.uniqueID
                    && dueTick > now;
            }
            catch
            {
                pawn = null;
                return false;
            }
        }

        private static bool ClearDispatchRewards(Pawn pawn)
        {
            List<ThingComp> comps = (pawn as ThingWithComps)?.AllComps;
            if (comps == null)
            {
                return false;
            }

            object payload = null;
            object trader = null;
            object quest = null;
            for (int index = 0; index < comps.Count; index++)
            {
                ThingComp comp = comps[index];
                if (comp == null)
                {
                    continue;
                }

                if (payloadCompType.IsInstanceOfType(comp))
                {
                    payload = comp;
                }
                else if (traderCompType.IsInstanceOfType(comp))
                {
                    trader = comp;
                }
                else if (questCompType.IsInstanceOfType(comp))
                {
                    quest = comp;
                }
            }

            if (payload == null || trader == null || quest == null)
            {
                return false;
            }

            try
            {
                payloadOptionsField.SetValue(payload, null);
                payloadItemDefNameField.SetValue(payload, null);
                payloadItemCountField.SetValue(payload, 0);
                traderEnabledField.SetValue(trader, false);
                questEnabledField.SetValue(quest, false);
                return true;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Azur emergency recall rewards "
                    + "could not be cleared; recall was aborted: "
                    + exception.GetBaseException().Message);
                return false;
            }
        }

        private static bool TryGetTickets(out IList tickets)
        {
            tickets = null;
            if (!ResolveReflection())
            {
                return false;
            }

            try
            {
                object manager = ensureManagerMethod.Invoke(null, null);
                tickets = ticketsField.GetValue(manager) as IList;
                return tickets != null;
            }
            catch
            {
                tickets = null;
                return false;
            }
        }

        private static bool ResolveReflection()
        {
            if (reflectionResolved)
            {
                return reflectionAvailable;
            }

            reflectionResolved = true;

            Type managerType =
                AccessTools.TypeByName("Azurtrail.FlyAwayReturnWorldManager");
            Type ticketType = managerType?.GetNestedType(
                "ReturnTicket",
                BindingFlags.Public | BindingFlags.NonPublic);
            payloadCompType =
                AccessTools.TypeByName("Azurtrail.CompFlyReturnPayload");
            traderCompType =
                AccessTools.TypeByName("Azurtrail.CompFlyReturnCallTrader");
            questCompType =
                AccessTools.TypeByName("Azurtrail.CompFlyReturnCallQuest");

            ensureManagerMethod = managerType?.GetMethod(
                "Ensure",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            ticketsField = managerType?.GetField("tickets", AnyField);
            ticketPawnField = ticketType?.GetField("pawn", AnyField);
            ticketMapIdField = ticketType?.GetField("targetMapId", AnyField);
            ticketLandingCellField =
                ticketType?.GetField("plannedLandingCell", AnyField);
            ticketDueTickField = ticketType?.GetField("dueTick", AnyField);

            payloadOptionsField = payloadCompType?.GetField("options", AnyField);
            payloadItemDefNameField =
                payloadCompType?.GetField("itemDefName", AnyField);
            payloadItemCountField =
                payloadCompType?.GetField("itemCount", AnyField);
            traderEnabledField = traderCompType?.GetField("enabled", AnyField);
            questEnabledField = questCompType?.GetField("enabled", AnyField);

            reflectionAvailable = managerType != null
                && ticketType != null
                && ensureManagerMethod != null
                && ticketsField != null
                && ticketPawnField != null
                && ticketMapIdField != null
                && ticketLandingCellField != null
                && ticketDueTickField != null
                && payloadCompType != null
                && payloadOptionsField != null
                && payloadItemDefNameField != null
                && payloadItemCountField != null
                && traderCompType != null
                && traderEnabledField != null
                && questCompType != null
                && questEnabledField != null;

            if (managerType != null && !reflectionAvailable)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Azur emergency recall is inactive "
                    + "because the original dispatch contract changed.");
            }

            return reflectionAvailable;
        }
    }

    public static class Patch_ThingWithComps_GetGizmos_AzurEmergencyRecall
    {
        public static void TryInstall(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(ThingWithComps),
                nameof(ThingWithComps.GetGizmos));
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] ThingWithComps.GetGizmos was not "
                    + "found; Azur emergency recall is inactive.");
                return;
            }

            harmony.Patch(
                target,
                postfix: new HarmonyMethod(
                    typeof(Patch_ThingWithComps_GetGizmos_AzurEmergencyRecall),
                    nameof(Postfix)));
        }

        public static IEnumerable<Gizmo> Postfix(
            IEnumerable<Gizmo> values,
            ThingWithComps __instance)
        {
            foreach (Gizmo gizmo in values)
            {
                yield return gizmo;
            }

            Gizmo recall = BuildRecallGizmo(__instance);
            if (recall != null)
            {
                yield return recall;
            }
        }

        private static Gizmo BuildRecallGizmo(ThingWithComps station)
        {
            if (!AzurEmergencyRecallUtility.IsRecallStation(station)
                || !station.Spawned
                || station.Faction != Faction.OfPlayer
                || station.Map == null
                || !GenHostility.AnyHostileActiveThreatToPlayer(station.Map))
            {
                return null;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign == null
                || !campaign.HasMilestone(
                    MaidnoidMilestone.DaggerRavenUnlocked))
            {
                return null;
            }

            int count = AzurEmergencyRecallUtility.CountActiveDispatches(
                station.Map);
            if (count <= 0)
            {
                return null;
            }

            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_AzurEmergencyRecall_Label".Translate(),
                defaultDesc =
                    "MaidnoidAdventures_AzurEmergencyRecall_Desc".Translate(
                        count),
                icon = ContentFinder<Texture2D>.Get(
                    "UI/Abilities/ATReturn",
                    false),
                action = delegate { ConfirmRecall(station, count); }
            };

            if (station.def.defName
                    == AzurEmergencyRecallUtility.ControlStationDefName)
            {
                CompPowerTrader power = station.GetComp<CompPowerTrader>();
                if (power != null && !power.PowerOn)
                {
                    command.Disable(
                        "MaidnoidAdventures_AzurEmergencyRecall_NoPower"
                            .Translate());
                }
            }

            if (!AzurEmergencyRecallUtility.TryFindLandingCell(
                    station,
                    out _))
            {
                command.Disable(
                    "MaidnoidAdventures_AzurEmergencyRecall_NoLanding"
                        .Translate());
            }

            return command;
        }

        private static void ConfirmRecall(
            ThingWithComps station,
            int displayedCount)
        {
            Find.WindowStack.Add(
                Dialog_MessageBox.CreateConfirmation(
                    "MaidnoidAdventures_AzurEmergencyRecall_Confirm"
                        .Translate(displayedCount),
                    delegate { RecallNow(station); },
                    destructive: false));
        }

        private static void RecallNow(ThingWithComps station)
        {
            if (station == null
                || !station.Spawned
                || station.Map == null
                || !AzurEmergencyRecallUtility.TryFindLandingCell(
                    station,
                    out IntVec3 landingCell))
            {
                Messages.Message(
                    "MaidnoidAdventures_AzurEmergencyRecall_Failed"
                        .Translate(),
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            int recalled = AzurEmergencyRecallUtility.Recall(
                station.Map,
                landingCell);
            if (recalled <= 0)
            {
                Messages.Message(
                    "MaidnoidAdventures_AzurEmergencyRecall_Failed"
                        .Translate(),
                    station,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Messages.Message(
                "MaidnoidAdventures_AzurEmergencyRecall_Sent".Translate(
                    recalled),
                station,
                MessageTypeDefOf.NeutralEvent,
                false);
        }
    }
}
