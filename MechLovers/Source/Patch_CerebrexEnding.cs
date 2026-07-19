using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    [DefOf]
    public static class MechLoversCerebrexDefOf
    {
        public static HediffDef MechLovers_CerebrexCommunion;
        public static ThoughtDef MechLovers_HiveFellLover;
        public static ThoughtDef MechLovers_LoverAscended;

        static MechLoversCerebrexDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoversCerebrexDefOf));
        }
    }

    [StaticConstructorOnStartup]
    public static class Patch_CerebrexEnding
    {
        static Patch_CerebrexEnding()
        {
            Type coreType = AccessTools.TypeByName("RimWorld.CompCerebrexCore");
            var deactivateCore = coreType == null
                ? null
                : AccessTools.Method(coreType, "DeactivateCore", new[] { typeof(bool) });

            if (deactivateCore == null)
            {
                return;
            }

            new Harmony("GG.mechLovers.cerebrexEnding").Patch(
                deactivateCore,
                postfix: new HarmonyMethod(typeof(Patch_CerebrexEnding), nameof(Postfix)));
        }

        // false: destroy the core, true: scavenge and repurpose it.
        public static void Postfix(bool scavenging)
        {
            try
            {
                CerebrexReaction.Apply(scavenging);
            }
            catch (Exception exception)
            {
                Log.Warning("[MechLovers] Cerebrex ending reaction failed: " + exception);
            }
        }
    }

    public static class CerebrexReaction
    {
        public static void Apply(bool scavenging)
        {
            List<Pawn> humansWithMechPartners = new List<Pawn>();
            HashSet<Pawn> mechPartners = new HashSet<Pawn>();

            foreach (Pawn human in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (!MechLoverRelationUtility.IsHumanlikePawn(human) || human.relations?.DirectRelations == null)
                {
                    continue;
                }

                bool foundPartner = false;
                List<DirectPawnRelation> relations = human.relations.DirectRelations;
                for (int i = 0; i < relations.Count; i++)
                {
                    DirectPawnRelation relation = relations[i];
                    if (relation == null || !IsEndingBond(relation.def))
                    {
                        continue;
                    }

                    Pawn mech = relation.otherPawn;
                    if (!MechLoverRelationUtility.IsPlayerMech(mech))
                    {
                        continue;
                    }

                    mechPartners.Add(mech);
                    foundPartner = true;
                }

                if (foundPartner)
                {
                    humansWithMechPartners.Add(human);
                }
            }

            if (mechPartners.Count == 0)
            {
                return;
            }

            if (scavenging)
            {
                Current.Game?.GetComponent<MechLovers_GameComponent>()?.EnableCerebrexCommunion();
                ApplyCommunion(mechPartners);
                GiveThought(humansWithMechPartners, MechLoversCerebrexDefOf.MechLovers_LoverAscended);
                Find.LetterStack.ReceiveLetter(
                    "MechLovers_Cerebrex_Scavenge_Label".Translate(),
                    "MechLovers_Cerebrex_Scavenge_Text".Translate(),
                    LetterDefOf.PositiveEvent);
                return;
            }

            GiveThought(humansWithMechPartners, MechLoversCerebrexDefOf.MechLovers_HiveFellLover);
            Find.LetterStack.ReceiveLetter(
                "MechLovers_Cerebrex_Destroy_Label".Translate(),
                "MechLovers_Cerebrex_Destroy_Text".Translate(),
                LetterDefOf.PositiveEvent);
        }

        public static void ApplyCommunionToCurrentPartners()
        {
            HashSet<Pawn> mechs = new HashSet<Pawn>();

            foreach (Pawn human in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (!MechLoverRelationUtility.IsHumanlikePawn(human) || human.relations?.DirectRelations == null)
                {
                    continue;
                }

                List<DirectPawnRelation> relations = human.relations.DirectRelations;
                for (int i = 0; i < relations.Count; i++)
                {
                    DirectPawnRelation relation = relations[i];
                    if (relation != null && MechLoverRelationUtility.IsPartnerRelation(relation.def) &&
                        MechLoverRelationUtility.IsPlayerMech(relation.otherPawn))
                    {
                        mechs.Add(relation.otherPawn);
                    }
                }
            }

            ApplyCommunion(mechs);
        }

        public static void ApplyCommunion(Pawn mech)
        {
            if (mech?.health?.hediffSet == null ||
                mech.health.hediffSet.HasHediff(MechLoversCerebrexDefOf.MechLovers_CerebrexCommunion))
            {
                return;
            }

            mech.health.AddHediff(MechLoversCerebrexDefOf.MechLovers_CerebrexCommunion);
        }

        private static void ApplyCommunion(IEnumerable<Pawn> mechs)
        {
            foreach (Pawn mech in mechs)
            {
                ApplyCommunion(mech);
            }
        }

        private static void GiveThought(IEnumerable<Pawn> humans, ThoughtDef thought)
        {
            if (thought == null)
            {
                return;
            }

            foreach (Pawn human in humans)
            {
                human?.needs?.mood?.thoughts?.memories?.TryGainMemory(thought);
            }
        }

        private static bool IsEndingBond(PawnRelationDef relation)
        {
            return MechLoverRelationUtility.IsPartnerRelation(relation);
        }
    }
}
