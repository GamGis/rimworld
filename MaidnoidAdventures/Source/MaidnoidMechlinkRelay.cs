using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // A relay is only an MA campaign command endpoint. It deliberately never
    // creates a mechanitor tracker, bandwidth, control groups, or mech jobs.
    internal static class MaidnoidMechlinkRelayUtility
    {
        public const string RelayDefName =
            "MaidnoidAdventures_MechlinkRelay";

        private static ThingDef relayDef;

        public static bool HasCommandEndpoint(Map map)
        {
            return HasRealMechanitor(map) || HasPoweredRelay(map);
        }

        public static bool HasAnyCommandEndpoint()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return false;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map?.IsPlayerHome == true && HasCommandEndpoint(map))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasRealMechanitor(Map map)
        {
            List<Pawn> colonists = map?.mapPawns?.FreeColonistsSpawned;
            if (colonists == null)
            {
                return false;
            }

            for (int index = 0; index < colonists.Count; index++)
            {
                if (colonists[index]?.health?.hediffSet?.HasHediff(
                        HediffDefOf.MechlinkImplant) == true)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasPoweredRelay(Map map)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked)
                || map?.IsPlayerHome != true
                || RelayDef == null)
            {
                return false;
            }

            List<Thing> relays = map.listerThings?.ThingsOfDef(RelayDef);
            if (relays == null)
            {
                return false;
            }

            for (int index = 0; index < relays.Count; index++)
            {
                if (IsOperational(relays[index]))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsOperational(Thing relay)
        {
            return relay?.Spawned == true
                && relay.Faction == Faction.OfPlayer
                && relay.Map?.IsPlayerHome == true
                && relay.TryGetComp<CompPowerTrader>()?.PowerOn == true;
        }

        private static ThingDef RelayDef =>
            relayDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(RelayDefName);
    }

    public sealed class PlaceWorker_MaidnoidMechlinkRelay : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(
            BuildableDef checkingDef,
            IntVec3 loc,
            Rot4 rot,
            Map map,
            Thing thingToIgnore = null,
            Thing thing = null)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked))
            {
                return "MaidnoidAdventures_MechlinkRelay_NotUnlocked"
                    .Translate();
            }

            return true;
        }
    }

    public sealed class Building_MaidnoidMechlinkRelay : Building
    {
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked)
                || Map?.IsPlayerHome != true)
            {
                yield break;
            }

            QuestPart_MaidnoidSortieFrontReport sortie =
                MaidnoidSortieChapterQuestUtility.FindActivePart<
                    QuestPart_MaidnoidSortieFrontReport>(
                    MaidnoidSortieChapterQuestUtility
                        .FrontReportQuestDefName);
            if (sortie?.State == QuestPartState.Enabled)
            {
                yield return CreateCommand(
                    "MaidnoidAdventures_SortieFrontReport_ViaRelay"
                        .Translate(),
                    () => sortie.TryMarkReady(Map));
            }

            QuestPart_MaidnoidAzurAirspaceReport azur =
                MaidnoidSortieChapterQuestUtility.FindActivePart<
                    QuestPart_MaidnoidAzurAirspaceReport>(
                    MaidnoidAzurChapterTwoUtility.ReportQuestDefName);
            if (azur?.State == QuestPartState.Enabled)
            {
                yield return CreateCommand(
                    "MaidnoidAdventures_AzurReport_ViaRelay".Translate(),
                    () => azur.TryMarkReady(Map));
            }

            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                yield break;
            }

            for (int questIndex = 0; questIndex < quests.Count; questIndex++)
            {
                Quest quest = quests[questIndex];
                if (quest?.State != QuestState.Ongoing)
                {
                    continue;
                }

                IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    if (parts[partIndex]
                            is QuestPart_MaidnoidChapterReport report
                        && report.State == QuestPartState.Enabled)
                    {
                        QuestPart_MaidnoidChapterReport captured = report;
                        yield return CreateCommand(
                            captured.optionLabelKey.Translate(),
                            delegate
                            {
                                if (captured.TryMarkReady(
                                    Map,
                                    out TaggedString rejection))
                                {
                                    Messages.Message(
                                        "MaidnoidAdventures_ChapterReport_Ready"
                                            .Translate(),
                                        MessageTypeDefOf.PositiveEvent,
                                        false);
                                }
                                else if (!rejection.NullOrEmpty())
                                {
                                    Messages.Message(
                                        rejection,
                                        MessageTypeDefOf.RejectInput,
                                        false);
                                }
                            },
                            captured);
                    }
                }
            }
        }

        private Command_Action CreateCommand(
            string label,
            System.Action action,
            QuestPart_MaidnoidChapterReport report = null)
        {
            var command = new Command_Action
            {
                defaultLabel = label,
                defaultDesc =
                    "MaidnoidAdventures_MechlinkRelay_ReportDesc"
                        .Translate(),
                icon = def.uiIcon,
                action = delegate
                {
                    if (!MaidnoidMechlinkRelayUtility
                        .IsOperational(this))
                    {
                        Messages.Message(
                            "MaidnoidAdventures_MechlinkRelay_NoPower"
                                .Translate(),
                            MessageTypeDefOf.RejectInput,
                            false);
                        return;
                    }

                    action();
                }
            };

            if (!MaidnoidMechlinkRelayUtility.IsOperational(this))
            {
                command.Disable(
                    "MaidnoidAdventures_MechlinkRelay_NoPower".Translate());
            }
            else if (report != null
                && !report.TryMarkReadyPreview(
                    out TaggedString rejection))
            {
                command.Disable(rejection);
            }

            return command;
        }
    }
}
