using RimWorld;
using Verse;

namespace MechLovers
{
    [DefOf]
    public static class MechLoversDefOf
    {
        public static PawnRelationDef MechLovers_MechLover;
        public static PawnRelationDef MechLovers_MechSpouse;
        public static PawnRelationDef MechLovers_MechBirthParent;
        public static PawnRelationDef MechLovers_MechBirthChild;

        // 메카가 먼저 거는 말
        public static InteractionDef MechLovers_MechGreeting;
        public static InteractionDef MechLovers_MechLoverGreeting;

        // 사람 쪽 기분
        public static ThoughtDef MechLovers_BecameMechLover;
        public static ThoughtDef MechLovers_LostMechLover;
        public static ThoughtDef MechLovers_MarriedMech;
        public static ThoughtDef MechLovers_HasMechLover;
        public static ThoughtDef MechLovers_LoverMechDestroyed;
        public static ThoughtDef MechLovers_LoverMechRevived;
        public static ThoughtDef MechLovers_ConfessionRejected;

        // 격노/활력 (이벤트 기반)
        public static HediffDef MechLovers_ProtectiveFury;
        public static HediffDef MechLovers_AvengingFury;
        public static HediffDef MechLovers_GriefRage;
        public static HediffDef MechLovers_RevivedVigor;
        public static HediffDef MechLovers_LoverReturned;
        public static HediffDef MechLovers_CombatSynergy;

        // 연인 유대 상시 버프
        public static HediffDef MechLovers_LoverBond_Mech;
        public static HediffDef MechLovers_LoverBond_Mechanitor;

        // 결혼반지 (반지함 청혼 성공 시)
        public static HediffDef MechLovers_WeddingRing;        // 사람
        public static HediffDef MechLovers_WeddingRing_Mech;   // 메카

        static MechLoversDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoversDefOf));
        }
    }
}
