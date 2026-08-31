using LudeonTK;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidAffinityDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "호감도 30 설정",
            actionType = DebugActionType.ToolMapForPawns,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SetAffinity30(Pawn pawn)
        {
            SetAffinity(pawn, 30);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "호감도 70 설정",
            actionType = DebugActionType.ToolMapForPawns,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SetAffinity70(Pawn pawn)
        {
            SetAffinity(pawn, 70);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "호감도 100 설정",
            actionType = DebugActionType.ToolMapForPawns,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SetAffinity100(Pawn pawn)
        {
            SetAffinity(pawn, 100);
        }

        private static void SetAffinity(Pawn namedMaidnoid, int affinity)
        {
            if (namedMaidnoid?.Faction != Faction.OfPlayer
                || !MaidnoidAffinityProfiles.TryGet(
                    namedMaidnoid,
                    out MaidnoidAffinityProfile profile))
            {
                Messages.Message(
                    "MaidnoidAdventures_Affinity_Debug_NotSupported"
                        .Translate(),
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            Pawn controller = MechanitorUtility.GetOverseer(
                namedMaidnoid);
            if (controller?.Faction != Faction.OfPlayer)
            {
                Messages.Message(
                    "MaidnoidAdventures_Affinity_Debug_NoController"
                        .Translate(namedMaidnoid.LabelShortCap),
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            MaidnoidAffinityWorldComponent progress =
                MaidnoidAffinityUtility.Progress;
            if (progress == null
                || !progress.SetAffinityForDebug(
                    profile,
                    namedMaidnoid,
                    controller,
                    affinity))
            {
                Messages.Message(
                    "MaidnoidAdventures_Affinity_Debug_Failed"
                        .Translate(),
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            Messages.Message(
                "MaidnoidAdventures_Affinity_Debug_Set".Translate(
                    namedMaidnoid.LabelShortCap,
                    controller.LabelShortCap,
                    affinity),
                namedMaidnoid,
                MessageTypeDefOf.PositiveEvent,
                historical: false);
        }
    }
}
