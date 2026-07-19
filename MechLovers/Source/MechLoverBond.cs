using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    [DefOf]
    public static class MechLoverBondDefOf
    {
        public static ThoughtDef MechLovers_Anniversary;
        public static ThoughtDef MechLovers_AffectionMoment;

        static MechLoverBondDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoverBondDefOf));
        }
    }

    // 연인과 함께한 시간은 관계가 지속되는 동안 사람 쪽에만 남는 상황 무드다.
    public class ThoughtWorker_MechLoverBond : ThoughtWorker
    {
        private const long DayTicks = 60000L;
        private const long YearTicks = 3600000L;

        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            Pawn mech;
            int startTicks;
            if (!MechLoverRelationUtility.TryGetOldestLivingMechPartner(pawn, out mech, out startTicks))
            {
                return ThoughtState.Inactive;
            }

            if (startTicks <= 0)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            long elapsedTicks = Find.TickManager.TicksGame - startTicks;
            if (elapsedTicks < 15L * DayTicks)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return elapsedTicks < YearTicks ? ThoughtState.ActiveAtStage(1) : ThoughtState.ActiveAtStage(2);
        }
    }

    // 하루에 한 번만 관계 기념일을 검사한다. 같은 쌍의 연인/약혼/배우자 중복은 가장 이른 관계만 쓴다.
    public class GameComponent_MechLoverAnniversary : GameComponent
    {
        private const int DayTicks = 60000;
        private const long YearTicks = 3600000L;

        public GameComponent_MechLoverAnniversary(Game game) { }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % DayTicks != 0)
            {
                return;
            }

            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                List<Pawn> colonists = maps[i].mapPawns.FreeColonistsSpawned;
                for (int j = 0; j < colonists.Count; j++)
                {
                    CheckAnniversary(colonists[j], now);
                }
            }
        }

        private static void CheckAnniversary(Pawn human, int now)
        {
            Pawn mech;
            int startTicks;
            if (human?.needs?.mood == null ||
                !MechLoverRelationUtility.TryGetOldestLivingMechPartner(human, out mech, out startTicks) ||
                startTicks <= 0)
            {
                return;
            }

            long elapsedTicks = now - startTicks;
            if (elapsedTicks < YearTicks)
            {
                return;
            }

            long currentYears = elapsedTicks / YearTicks;
            long previousYears = (elapsedTicks - DayTicks) / YearTicks;
            if (currentYears <= previousYears)
            {
                return;
            }

            human.needs.mood.thoughts.memories.TryGainMemory(MechLoverBondDefOf.MechLovers_Anniversary);
            Find.LetterStack.ReceiveLetter(
                "MechLovers_AnniversaryLetterLabel".Translate(),
                "MechLovers_AnniversaryLetterText".Translate(human.LabelShort, mech.LabelShort, currentYears),
                LetterDefOf.PositiveEvent,
                new LookTargets(human, mech));
        }
    }

    // 기존의 "스쳐 지나가며 하트"와 별도로, 실제 사회 상호작용이 성사됐을 때의 다정한 장면.
    public class InteractionWorker_MechAffection : InteractionWorker
    {
        public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
        {
            if (!MechLoverRelationUtility.IsHumanlikePawn(initiator) || initiator.Faction != Faction.OfPlayer ||
                !MechLoverRelationUtility.IsPlayerMech(recipient) ||
                !MechLoverRelationUtility.ArePartners(initiator, recipient))
            {
                return 0f;
            }

            return 0.12f;
        }

        public override void Interacted(Pawn initiator, Pawn recipient, List<RulePackDef> extraSentencePacks,
            out string letterText, out string letterLabel, out LetterDef letterDef, out LookTargets lookTargets)
        {
            letterText = null;
            letterLabel = null;
            letterDef = null;
            lookTargets = null;

            if (initiator.Spawned)
            {
                FleckMaker.ThrowMetaIcon(initiator.Position, initiator.Map, FleckDefOf.Heart);
            }

            if (recipient.Spawned)
            {
                FleckMaker.ThrowMetaIcon(recipient.Position, recipient.Map, FleckDefOf.Heart);
            }

            initiator.needs?.mood?.thoughts?.memories?.TryGainMemory(MechLoverBondDefOf.MechLovers_AffectionMoment);
        }
    }
}
