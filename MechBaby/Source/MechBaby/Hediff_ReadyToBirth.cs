using RimWorld;
using Verse;

namespace MechBaby
{
    // 임신 만료 후 추출 대기 상태.
    // 친부 + 자궁 티어 정보를 보관해서 추출 시 사용.
    public class Hediff_ReadyToBirth : HediffWithComps
    {
        public Pawn father;
        public XenotypeDef xenotype;
        public string xenotypeName;
        public XenotypeIconDef iconDef;
        public int wombTier = 1;
        // wombTierExt는 메모리에만 (출산 시 wombTier로 재조회)

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref father, "father");
            Scribe_Defs.Look(ref xenotype, "xenotype");
            Scribe_Values.Look(ref xenotypeName, "xenotypeName");
            Scribe_Defs.Look(ref iconDef, "iconDef");
            Scribe_Values.Look(ref wombTier, "wombTier", 1);
        }

        // 임신 hediff에서 정보 받아오기
        public void TransferFrom(Hediff_MechGestation src)
        {
            if (src == null) return;
            father = src.father;
            xenotype = src.xenotype;
            xenotypeName = src.xenotypeName;
            iconDef = src.iconDef;
            wombTier = src.wombTier;
        }

        // 현재 wombTier로 익스텐션 재조회
        public WombTierExtension GetWombTierExtension()
        {
            string defName;
            switch (wombTier)
            {
                case 2: defName = "MechBaby_BionicWombItem"; break;
                case 3: defName = "MechBaby_ArchotechWombItem"; break;
                default: defName = "MechBaby_ArtificialWombItem"; break;
            }
            ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            return td?.GetModExtension<WombTierExtension>();
        }
    }
}
