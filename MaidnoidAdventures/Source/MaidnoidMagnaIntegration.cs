using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace MaidnoidAdventures
{
    public sealed class QuestPart_MaidnoidMagnaDebrief : QuestPart
    {
        private const string MagnaThingDefName = "Mech_Magna";

        public string inSignal;

        private bool sent;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);

            if (sent || signal.tag != inSignal)
            {
                return;
            }

            sent = true;
            bool hasMagna = HasPlayerMagna();
            Find.LetterStack?.ReceiveLetter(
                "MaidnoidAdventures_MagnaDebrief_Label".Translate(),
                (hasMagna
                    ? "MaidnoidAdventures_MagnaDebrief_WithMagna"
                    : "MaidnoidAdventures_MagnaDebrief_Default")
                .Translate(),
                LetterDefOf.PositiveEvent);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Values.Look(ref sent, "sent", false);
        }

        private static bool HasPlayerMagna()
        {
            foreach (Pawn pawn
                in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == MagnaThingDefName)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public sealed class QuestNode_MaidnoidMagnaDebrief : QuestNode
    {
        public SlateRef<string> inSignal;

        protected override bool TestRunInt(Slate slate)
        {
            return !inSignal.GetValue(slate).NullOrEmpty();
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_MaidnoidMagnaDebrief
            {
                inSignal = QuestGenUtility.HardcodedSignalWithQuestID(
                    inSignal.GetValue(slate))
            };
            QuestGen.quest.AddPart(part);
        }
    }
}
