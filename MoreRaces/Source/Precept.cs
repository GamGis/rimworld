using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    // ============================================================
    // 1. 이념에 따른 정착지 다양성 체크 (ThoughtWorker)
    //    규율 게이트는 바닐라 ThoughtWorker_Precept.CurrentStateInternal이
    //    수행하므로 여기서는 ShouldHaveThought만 구현한다.
    //    CurrentStateInternal을 오버라이드하면 규율 검사가 우회된다.
    // ============================================================
    public class ThoughtWorker_Precept_SpeciesUnity : ThoughtWorker_Precept
    {
        protected override ThoughtState ShouldHaveThought(Pawn p)
        {
            if (!p.IsColonist || p.IsSlave || p.IsPrisoner)
                return false;

            if (p.Map == null || !p.Spawned)
                return false;

            int count = SpeciesDiversityUtility.GetSpeciesCount(p.Map, p.Ideo);
            return ThoughtState.ActiveAtStage(
                SpeciesDiversityUtility.GetStageIndex(count));
        }
    }

    // ============================================================
    // 2. 범용 그루밍 InteractionWorker
    //    recipient의 ThingDef에 GroomableExtension이 있고,
    //    groomType이 이 Worker의 targetType과 일치하면 발동
    // ============================================================
    public abstract class InteractionWorker_Groom : InteractionWorker
    {
        // 서브클래스에서 지정
        protected abstract GroomType TargetType { get; }

        public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
        {
            GroomableExtension ext = recipient.def.GetModExtension<GroomableExtension>();
            if (ext == null
                || !GroomingUtility.CanGroom(initiator, recipient, TargetType))
                return 0f;

            // 복수 손질 유형을 가진 종족도 전체 등장 빈도는 단일 유형과 같다.
            return 0.5f / ext.TypeCount;
        }

        public override void Interacted(Pawn initiator, Pawn recipient,
            List<RulePackDef> extraSentencePacks,
            out string letterText, out string letterLabel,
            out LetterDef letterDef, out LookTargets lookTargets)
        {
            base.Interacted(initiator, recipient, extraSentencePacks,
                out letterText, out letterLabel, out letterDef, out lookTargets);

            // Hediff 부여
            HediffDef groomBuff = GroomingUtility.GetHediffDef(TargetType);
            if (groomBuff == null)
                return;

            Hediff existing = recipient.health.hediffSet.GetFirstHediffOfDef(groomBuff);
            if (existing == null)
            {
                recipient.health.AddHediff(groomBuff);
            }
            else
            {
                // 지속시간 리셋 — HediffComp_Disappears의 타이머를 직접 리셋
                HediffComp_Disappears comp = existing.TryGetComp<HediffComp_Disappears>();
                if (comp != null)
                {
                    comp.ticksToDisappear = groomBuff.comps
                        .OfType<HediffCompProperties_Disappears>()
                        .FirstOrDefault()?.disappearsAfterTicks.RandomInRange ?? 30000;
                }
                recipient.health.Notify_HediffChanged(existing);
            }
        }
    }

    // ============================================================
    // 3. 카테고리별 서브클래스
    //    각각 TargetType과 HediffDefName만 지정하면 끝
    // ============================================================

    // 꼬리 빗질
    public class InteractionWorker_GroomTail : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Tail;
    }

    // 귀 만져주기
    public class InteractionWorker_GroomEar : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Ear;
    }

    // 날개 다듬기: 밀리라, 비비
    public class InteractionWorker_GroomWing : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Wing;
    }

    // 비늘 닦기: 드라고니안, 헤이라
    public class InteractionWorker_GroomScale : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Scale;
    }

    // 갈기 빗질: 에포나
    public class InteractionWorker_GroomMane : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Mane;
    }

    // 표면 닦기: 민초, 모요
    public class InteractionWorker_GroomSurface : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Surface;
    }

    // 부품 정비: 레기온
    public class InteractionWorker_GroomMechanical : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Mechanical;
    }

    // 거미줄 정리: 아라크네
    public class InteractionWorker_GroomWeb : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Web;
    }

    // 정화 의식: 모노린
    public class InteractionWorker_GroomRitual : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Ritual;
    }

    // 일반 손질: 고대종, 해양, 신더, 티니마, 청소악마, 눈소, 쉬폰
    public class InteractionWorker_GroomGeneral : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.General;
    }
}
