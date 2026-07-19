using System.Collections.Generic;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버 재회 의식의 결과 처리기.
    /// [3a] 의식이 끝나면 주인(mourner 역할)과 제단을 찾아 부활을 실행한다.
    ///      부활 본체는 기존 GiverAltarRitual.Perform 재활용 (유언장 복원·재소환·재본드·인형소모·재회연출).
    /// [3b~ 예정] 본드 초기화 / 재결합 부스트 / 회복 헤디프 / D 소모 / 역할제한.
    /// </summary>
    public class RitualOutcomeEffectWorker_GiverReunion : RitualOutcomeEffectWorker_FromQuality
    {
        public RitualOutcomeEffectWorker_GiverReunion() { }
        public RitualOutcomeEffectWorker_GiverReunion(RitualOutcomeEffectDef def) : base(def) { }

        // 이데올로기 자동 부착 보상("같은 사상 50% 합류" 등)을 의식에서 완전히 차단
        public override bool SupportsAttachableOutcomeEffect => false;

        public override void Apply(float progress, Dictionary<Pawn, int> totalPresence, LordJob_Ritual jobRitual)
        {
            // 품질% 결과 편지(귀찮은 50% 등)는 띄우지 않는다 — '재회' 자체가 결과다.
            // (base.Apply 를 호출하지 않음 → 품질 편지/참여 기억 생략)

            // 1) 제단(의식 대상)과 주인(mourner 역할) 확보
            Building altar = jobRitual?.selectedTarget.Thing as Building;
            Pawn mourner = jobRitual?.assignments?.FirstAssignedPawn("mourner");

            if (altar == null)
            {
                Messages.Message("WB_FnR_AltarNotFound".Translate(), MessageTypeDefOf.NegativeEvent, false);
                return;
            }

            // 2) 부활 실행 (인형 기준 — mourner 자동배정이 틀려도 올바른 주인과 재결합)
            GiverAltarRitual.PerformForRitual(altar, mourner);
        }
    }
}
