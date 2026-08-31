using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Owns the transient, choice-driven conversation used to establish an
    /// exclusive vow. Only the completed bond is saved; closing this flow
    /// before the final answer leaves gameplay state untouched.
    /// </summary>
    internal sealed class MaidnoidExclusiveVowFlow
    {
        private readonly MaidnoidAffinityProfile profile;
        private readonly Pawn colonist;
        private int step;

        internal string CurrentText { get; private set; }

        internal bool ReadyToConfirm => step >= 2;

        internal MaidnoidExclusiveVowFlow(
            MaidnoidAffinityProfile profile,
            Pawn colonist)
        {
            this.profile = profile;
            this.colonist = colonist;
            CurrentText = TranslatePersonaLine(
                "MaidnoidAdventures_Exclusive_Prompt_");
        }

        internal string ChoiceLabel(int choiceIndex)
        {
            string key;
            if (step == 0)
            {
                key = choiceIndex == 0
                    ? "MaidnoidAdventures_Exclusive_Choice_Listen"
                    : "MaidnoidAdventures_Exclusive_Choice_Heart";
            }
            else if (step == 1)
            {
                key = choiceIndex == 0
                    ? "MaidnoidAdventures_Exclusive_Choice_Return"
                    : "MaidnoidAdventures_Exclusive_Choice_Place";
            }
            else
            {
                key = choiceIndex == 0
                    ? "MaidnoidAdventures_Exclusive_Choice_Commit"
                    : "MaidnoidAdventures_Exclusive_Choice_Postpone";
            }

            return key.Translate();
        }

        internal void Choose(int choiceIndex)
        {
            if (ReadyToConfirm)
            {
                return;
            }

            string branch = choiceIndex == 0 ? "A" : "B";
            string prefix = step == 0
                ? "MaidnoidAdventures_Exclusive_Answer1"
                : "MaidnoidAdventures_Exclusive_Answer2";
            CurrentText = TranslatePersonaLine(prefix + branch + "_");
            step++;
        }

        private string TranslatePersonaLine(string prefix)
        {
            return (prefix + profile.DialogueKey).Translate(
                colonist.LabelShortCap,
                MaidnoidAffinityWorldComponent.PhantomOlderSisterTerm(
                    profile,
                    colonist));
        }
    }
}
