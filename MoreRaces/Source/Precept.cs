using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    // ============================================================
    // 그루밍 카테고리 열거형
    // ============================================================
    public enum GroomType
    {
        Tail,       // 꼬리 빗질
        Ear,        // 귀 만져주기
        Wing,       // 날개 다듬기
        Scale,      // 비늘 닦기
        Mane,       // 갈기 빗질
        Surface,    // 표면 닦기
        Mechanical, // 부품 정비
        Web,        // 거미줄 정리
        Ritual,     // 정화 의식
        General     // 일반 손질
    }

    // ============================================================
    // DefModExtension — 종족 ThingDef에 붙여서 그루밍 대상 지정
    // XML에서 <modExtensions> 안에 추가하면 C# 수정 없이 종족 추가/삭제 가능
    //
    // 단일 타입: <groomType>Wing</groomType>
    // 복수 타입: <groomTypes><li>Wing</li><li>Mechanical</li></groomTypes>
    // 둘 다 지정 시 groomTypes 우선
    // ============================================================
    public class GroomableExtension : DefModExtension
    {
        public GroomType groomType = GroomType.General;
        public List<GroomType> groomTypes;

        public bool HasGroomType(GroomType type)
        {
            if (groomTypes != null && groomTypes.Count > 0)
                return groomTypes.Contains(type);
            return groomType == type;
        }
    }

    // ============================================================
    // 1. 이념에 따른 정착지 다양성 체크 (ThoughtWorker)
    //    규율 게이트는 바닐라 ThoughtWorker_Precept.CurrentStateInternal이
    //    수행하므로 여기서는 ShouldHaveThought만 구현한다.
    //    CurrentStateInternal을 오버라이드하면 규율 검사가 우회된다.
    // ============================================================
    public class ThoughtWorker_Precept_SpeciesUnity : ThoughtWorker_Precept
    {
        private struct SpeciesCountCache
        {
            public int tick;
            public int count;
        }

        // (Map, Ideo)별 종족 수 캐시 — 폰마다 정착민 전체를 재스캔하지 않는다
        private static readonly Dictionary<long, SpeciesCountCache> speciesCountCache
            = new Dictionary<long, SpeciesCountCache>();

        private const int CacheStaleTicks = 250;

        protected override ThoughtState ShouldHaveThought(Pawn p)
        {
            if (!p.IsColonist || p.IsSlave || p.IsPrisoner)
                return false;

            if (p.Map == null || !p.Spawned)
                return false;

            int count = GetSpeciesCount(p.Map, p.Ideo);
            if (count <= 1) return ThoughtState.ActiveAtStage(0);  // 1종: 단조로운 구성
            if (count <= 3) return ThoughtState.ActiveAtStage(1);  // 2~3종: 약간의 다양성
            if (count <= 6) return ThoughtState.ActiveAtStage(2);  // 4~6종: 적당한 다양성
            if (count <= 10) return ThoughtState.ActiveAtStage(3); // 7~10종: 풍부한 다양성
            return ThoughtState.ActiveAtStage(4);                  // 11종+: 은하계의 축소판
        }

        private static int GetSpeciesCount(Map map, Ideo ideo)
        {
            long key = ((long)map.uniqueID << 32) | (uint)ideo.id;
            int now = Find.TickManager.TicksGame;

            // now < entry.tick은 다른 세이브에서 남은 항목이므로 무효 처리
            if (speciesCountCache.TryGetValue(key, out SpeciesCountCache entry)
                && now >= entry.tick && now - entry.tick < CacheStaleTicks)
            {
                return entry.count;
            }

            HashSet<string> speciesKeys = new HashSet<string>();
            foreach (Pawn other in map.mapPawns.FreeColonistsSpawned)
            {
                if (!other.IsSlave && !other.IsPrisoner && other.Ideo == ideo)
                {
                    speciesKeys.Add(IdentifySpecies(other));
                }
            }

            speciesCountCache[key] = new SpeciesCountCache { tick = now, count = speciesKeys.Count };
            return speciesKeys.Count;
        }

        private static string IdentifySpecies(Pawn pawn)
        {
            string key = pawn.def.defName;
            if (ModsConfig.BiotechActive && pawn.genes?.Xenotype != null)
            {
                key += "_" + pawn.genes.Xenotype.defName;
            }
            return key;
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

        // 서브클래스에서 지정 — 부여할 HediffDef의 defName
        protected abstract string HediffDefName { get; }

        public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
        {
            // 이념 체크
            if (initiator.Ideo == null || recipient.Ideo == null)
                return 0f;

            PreceptDef precept = DefDatabase<PreceptDef>.GetNamedSilentFail("SpeciesDiversity_Precept_SpeciesUnity");
            if (precept == null)
                return 0f;

            if (!initiator.Ideo.HasPrecept(precept) || !recipient.Ideo.HasPrecept(precept))
                return 0f;

            // 같은 이념을 공유해야만 발동
            if (initiator.Ideo != recipient.Ideo)
                return 0f;

            // 자기 자신에게는 불가
            if (initiator == recipient)
                return 0f;

            // recipient의 GroomableExtension 체크
            GroomableExtension ext = recipient.def.GetModExtension<GroomableExtension>();
            if (ext == null || !ext.HasGroomType(TargetType))
                return 0f;

            return 0.5f;
        }

        public override void Interacted(Pawn initiator, Pawn recipient,
            List<RulePackDef> extraSentencePacks,
            out string letterText, out string letterLabel,
            out LetterDef letterDef, out LookTargets lookTargets)
        {
            base.Interacted(initiator, recipient, extraSentencePacks,
                out letterText, out letterLabel, out letterDef, out lookTargets);

            // Hediff 부여
            HediffDef groomBuff = DefDatabase<HediffDef>.GetNamedSilentFail(HediffDefName);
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
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Tail";
    }

    // 귀 만져주기
    public class InteractionWorker_GroomEar : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Ear;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Ear";
    }

    // 날개 다듬기: 밀리라, 비비
    public class InteractionWorker_GroomWing : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Wing;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Wing";
    }

    // 비늘 닦기: 드라고니안, 헤이라
    public class InteractionWorker_GroomScale : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Scale;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Scale";
    }

    // 갈기 빗질: 에포나
    public class InteractionWorker_GroomMane : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Mane;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Mane";
    }

    // 표면 닦기: 민초, 모요
    public class InteractionWorker_GroomSurface : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Surface;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Surface";
    }

    // 부품 정비: 레기온
    public class InteractionWorker_GroomMechanical : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Mechanical;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Mechanical";
    }

    // 거미줄 정리: 아라크네
    public class InteractionWorker_GroomWeb : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Web;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Web";
    }

    // 정화 의식: 모노린
    public class InteractionWorker_GroomRitual : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.Ritual;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_Ritual";
    }

    // 일반 손질: 고대종, 해양, 신더, 티니마, 청소악마, 눈소, 쉬폰
    public class InteractionWorker_GroomGeneral : InteractionWorker_Groom
    {
        protected override GroomType TargetType => GroomType.General;
        protected override string HediffDefName => "SpeciesDiversity_Groomed_General";
    }
}