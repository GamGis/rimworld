using System.Collections.Generic;
using Verse;

namespace SpeciesDiversity
{
    /// <summary>
    /// Patches.xml 대체 — 런타임에서 DefDatabase를 돌며 GroomableExtension을 직접 주입.
    ///
    /// XML 패치는 해당 종족 모드가 없으면 xpath 실패 에러를 뱉고,
    /// success="Always"로도 XML Extensions 모드가 가로채서 에러를 찍음.
    /// C#에서 직접 하면 DefDatabase에 없는 defName은 그냥 건너뛰니까
    /// 에러가 원천 차단됨.
    ///
    /// 종족 추가/제거 시 groomMappings 딕셔너리만 수정하면 됨.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class GroomableInjector
    {
        /// <summary>
        /// 종족 defName → 그루밍 타입 매핑.
        /// 새 종족 추가 시 여기에 한 줄만 추가.
        /// </summary>
        private static readonly Dictionary<string, GroomType[]> groomMappings = new Dictionary<string, GroomType[]>
        {
            // ===== 꼬리 빗질 + 귀 만져주기 (Tail + Ear) =====
            { "Alien_Miho",    new[] { GroomType.Tail, GroomType.Ear } },   // 미호 — 여우
            { "Horan",         new[] { GroomType.Tail, GroomType.Ear } },   // 호란 — 호랑이
            { "MeowKurin",     new[] { GroomType.Tail, GroomType.Ear } },   // 쿠린 — 여우
            { "Kiiro_Race",    new[] { GroomType.Tail, GroomType.Ear } },   // 키이로 — 고양이
            { "Alien_Nyaron",  new[] { GroomType.Tail, GroomType.Ear } },   // 냐론 — 고양이
            { "Alien_Bori",    new[] { GroomType.Tail, GroomType.Ear } },   // 보리 — 개
            { "Wolfein_Race",  new[] { GroomType.Tail, GroomType.Ear } },   // 울페인 — 늑대
            { "Korossa",       new[] { GroomType.Tail, GroomType.Ear } },   // 코로사 — 개
            { "Yuran_Race",    new[] { GroomType.Tail, GroomType.Ear } },   // 유란 — 토끼
            { "Maru",          new[] { GroomType.Tail, GroomType.Ear } },   // 마루 — 설표
            { "Ratkin",        new[] { GroomType.Tail, GroomType.Ear } },   // 랫킨 — 쥐
            { "Rabbie",        new[] { GroomType.Tail, GroomType.Ear } },   // 래비 — 토끼
            { "SR_BasePawn",   new[] { GroomType.Tail, GroomType.Ear } },   // 스노우래빗 — 토끼
            { "Lapin",         new[] { GroomType.Tail, GroomType.Ear } },   // 라핀 — 토끼

            // ===== 날개 다듬기 (Wing) =====
            { "Milira_Race",   new[] { GroomType.Wing } },                  // 밀리라 — 엘프
            { "VV_Vivi",       new[] { GroomType.Wing } },                  // 비비 — 꿀벌

            // ===== 비늘 닦기 + 꼬리 빗질 (Scale + Tail) =====
            { "Alien_Heyra",      new[] { GroomType.Scale, GroomType.Tail } },  // 헤이라 — 용인
            { "Alien_Heyra_Rong", new[] { GroomType.Scale, GroomType.Tail } },  // 헤이라 용
            { "Dragonian_Race",   new[] { GroomType.Scale, GroomType.Tail } },  // 드라고니안

            // ===== 갈기 빗질 + 귀 만져주기 (Mane + Ear) =====
            { "Alien_Epona",   new[] { GroomType.Mane, GroomType.Ear } },   // 에포나 — 말

            // ===== 표면 닦기 (Surface) =====
            { "MimicSlimeRace", new[] { GroomType.Surface } },              // 민초 — 슬라임
            { "MinchoWitch",    new[] { GroomType.Surface } },              // 민초마녀
            { "Alien_Moyo",     new[] { GroomType.Surface } },              // 모요 — 달팽이

            // ===== 부품 정비 (Mechanical) =====
            { "LG_Legion",    new[] { GroomType.Mechanical } },             // 레기온 — 인조인간
            { "Paniel_Race",   new[] { GroomType.Mechanical } },            // 파니엘 — 오토마타

            // ===== 정화 의식 (Ritual) =====
            { "MNRace",        new[] { GroomType.Ritual } },                // 모노린

            // ===== 일반 손질 (General) =====
            { "AS_WAE_Race",       new[] { GroomType.General } },           // 고대종 AE — 엘프
            { "AS_WHE_Race",       new[] { GroomType.General } },           // 고대종 HE — 엘프
            { "HY_Fresh_Race",     new[] { GroomType.General } },           // 해양 담수
            { "HY_Saline_Race",    new[] { GroomType.General } },           // 해양 염수
            { "Alien_Cinder",      new[] { GroomType.General } },           // 신더 — 무정형
            { "Tinimar_Race",      new[] { GroomType.General } },           // 티니마 — 하플링
            { "Tinimar_Race_grey", new[] { GroomType.General } },           // 티니마 그레이
            { "AOC",               new[] { GroomType.General } },           // 청소악마 — 악마
            { "Alien_Roren",       new[] { GroomType.General } },           // 로렌 — 개조인간

            // ===== 일반 손질 + 귀 만져주기 (General + Ear) =====
            { "MooGirl",       new[] { GroomType.General, GroomType.Ear } },    // 눈소 — 소
            { "Alien_SP",      new[] { GroomType.General, GroomType.Ear } },    // 쉬폰 — 양

            // ===== 날개 다듬기 + 부품 정비 (Wing + Mechanical) =====
            { "MP_Mariponica", new[] { GroomType.Wing, GroomType.Mechanical } }, // 마리포니카 — 기계 요정
        };

        static GroomableInjector()
        {
            int injected = 0;
            int skipped = 0;

            foreach (var kvp in groomMappings)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(kvp.Key);
                if (def == null)
                {
                    skipped++;
                    continue;
                }

                // 이미 GroomableExtension이 있으면 건너뜀
                if (def.GetModExtension<GroomableExtension>() != null)
                {
                    continue;
                }

                // modExtensions 리스트가 null이면 생성
                if (def.modExtensions == null)
                {
                    def.modExtensions = new List<DefModExtension>();
                }

                // GroomableExtension 생성 및 추가
                GroomableExtension ext = new GroomableExtension();
                if (kvp.Value.Length == 1)
                {
                    ext.groomType = kvp.Value[0];
                }
                else
                {
                    ext.groomTypes = new List<GroomType>(kvp.Value);
                }

                def.modExtensions.Add(ext);
                injected++;
            }

            Log.Message($"[Species Diversity] GroomableExtension 주입 완료: {injected}개 성공, {skipped}개 건너뜀 (모드 미설치)");
        }
    }
}
