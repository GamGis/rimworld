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
        // 유대 기념일: 관계 시작으로부터 1년(=60일)마다, 하루에 한 번 검사한다.
        private const int CheckIntervalTicks = 60000;
        private const long PeriodTicks = 3600000L;

        public GameComponent_MechLoverAnniversary(Game game) { }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % CheckIntervalTicks != 0)
            {
                return;
            }

            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                List<Pawn> colonists = maps[i].mapPawns.FreeColonistsSpawned;
                for (int j = 0; j < colonists.Count; j++)
                {
                    CheckAnniversaries(colonists[j], now);
                }
            }
        }

        // 파트너(메카) 단위로 중복 없이 검사한다. 같은 메카에 연인·약혼·배우자 관계가
        // 겹쳐 있어도 기념일은 한 번만 나며, 시작 시각은 가장 이른 관계(=처음 맺어진 시점)를 쓴다.
        private static readonly Dictionary<Pawn, int> _partnerStartTicks = new Dictionary<Pawn, int>();

        private static void CheckAnniversaries(Pawn human, int now)
        {
            if (human?.needs?.mood == null || human.relations?.DirectRelations == null)
            {
                return;
            }

            _partnerStartTicks.Clear();
            List<DirectPawnRelation> relations = human.relations.DirectRelations;
            for (int i = 0; i < relations.Count; i++)
            {
                DirectPawnRelation rel = relations[i];
                Pawn mech = rel.otherPawn;
                if (!MechLoverRelationUtility.IsPartnerRelation(rel.def) || mech == null || mech.Dead ||
                    mech.RaceProps == null || !mech.RaceProps.IsMechanoid || rel.startTicks <= 0)
                {
                    continue;
                }

                // 같은 파트너의 여러 관계 중 가장 이른 시작 시각만 남긴다.
                if (!_partnerStartTicks.TryGetValue(mech, out int existing) || rel.startTicks < existing)
                {
                    _partnerStartTicks[mech] = rel.startTicks;
                }
            }

            foreach (KeyValuePair<Pawn, int> kv in _partnerStartTicks)
            {
                long elapsedTicks = now - kv.Value;
                if (elapsedTicks < PeriodTicks)
                {
                    continue;
                }

                long currentPeriods = elapsedTicks / PeriodTicks;
                long previousPeriods = (elapsedTicks - CheckIntervalTicks) / PeriodTicks;
                if (currentPeriods <= previousPeriods)
                {
                    continue;
                }

                human.needs.mood.thoughts.memories.TryGainMemory(MechLoverBondDefOf.MechLovers_Anniversary);
                Find.LetterStack.ReceiveLetter(
                    "MechLovers_AnniversaryLetterLabel".Translate(),
                    "MechLovers_AnniversaryLetterText".Translate(human.LabelShort, kv.Key.LabelShort, currentPeriods),
                    LetterDefOf.PositiveEvent,
                    new LookTargets(human, kv.Key));
            }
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
