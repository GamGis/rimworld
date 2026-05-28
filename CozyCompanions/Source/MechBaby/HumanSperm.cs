using RimWorld;
using Verse;

namespace MechBaby
{
    // 바이오텍의 HumanOvum과 페어를 이루는 정자 아이템.
    // 추출 시 source 폰의 정보를 저장해뒀다가, 배아 생성 때 부계 유전자로 사용.
    public class HumanSperm : ThingWithComps
    {
        public Pawn sourcePawn;
        public GeneSet geneSet;

        public override string LabelNoCount
        {
            get
            {
                if (sourcePawn != null)
                {
                    // 예: "인간 정자 (밥)"
                    return def.label + " (" + sourcePawn.LabelShort + ")";
                }
                return base.LabelNoCount;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref sourcePawn, "sourcePawn");
            Scribe_Deep.Look(ref geneSet, "geneSet");
        }
    }
}
