using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechBaby
{
    // 남성 폰에게서 정자를 추출하는 수술 워커.
    // 바이오텍의 Recipe_ExtractOvum 구조를 미러링.
    public class Recipe_ExtractSperm : Recipe_Surgery
    {
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            if (!(thing is Pawn pawn)) return false;
            if (!pawn.RaceProps.Humanlike) return false;
            // 남성이 기본이지만, HAR 종족 설정이 여성도 수정 가능하다고 선언하면 그쪽도 추출 대상이다.
            if (!HarReproductionBridge.CanSire(pawn)) return false;
            if (pawn.ageTracker.AgeBiologicalYears < 14) return false;
            if (pawn.Sterile()) return false;
            return base.AvailableOnNow(thing, part);
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part,
            Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            // 수술 성공 처리
            if (billDoer != null)
            {
                if (CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
                {
                    return;
                }
                TaleRecorder.RecordTale(TaleDefOf.DidSurgery, billDoer, pawn);
            }

            // 정자 아이템 생성
            HumanSperm sperm = (HumanSperm)ThingMaker.MakeThing(MechBabyDefOf.MechBaby_HumanSperm);
            sperm.sourcePawn = pawn;
            sperm.geneSet = GeneSetUtility.GetGenesFromPawn(pawn);

            // 폰 위치에 떨어뜨림
            GenPlace.TryPlaceThing(sperm, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);

            Messages.Message(
                "MechBaby_SpermExtracted".Translate(pawn.LabelShort).CapitalizeFirst(),
                sperm, MessageTypeDefOf.PositiveEvent);
        }
    }

    // 폰의 유전자 추출 유틸.
    public static class GeneSetUtility
    {
        public static GeneSet GetGenesFromPawn(Pawn pawn)
        {
            GeneSet set = new GeneSet();
            if (pawn.genes != null)
            {
                foreach (Gene gene in pawn.genes.Endogenes)
                {
                    set.AddGene(gene.def);
                }
            }
            return set;
        }
    }
}
