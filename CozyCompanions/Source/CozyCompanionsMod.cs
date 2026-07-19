using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    [StaticConstructorOnStartup]
    public static class CozyCompanionsMod
    {
        static CozyCompanionsMod()
        {
            // 마스코트별 전투 폼 drawSize (기본 3.0 기준 배율 적용)
                        var battleFormDrawSizes = new System.Collections.Generic.Dictionary<string, float>
            {
                { "Giengi",   8.0f },   // 가장 큼 — 거대 역병 괴물
                { "Anima",    3.5f },   // 2번째 — 인공신
                { "Dororong", 3.5f },   // 2번째 — 니케 도로시
                { "Irem",     3.0f },   // 중간 — 냥냥 수호자
                { "Ggugga",   3.0f },   // 3번째 — 관리자
                { "Yuridori", 3.5f },   // 3번째 — 심검
                { "Beumdori", 2.0f },   // 가장 작음 — 치비
            };

            Harmony harmony = new Harmony("gamgi.cozycompanions");
            harmony.PatchAll();

            // FloatMenuMakerMap 수동 패치 (버전 호환성)
            Patch_HideBattleFormGrazeMenu.TryApplyPatch(harmony);

            // StaticConstructorOnStartup 시점 = 모든 Def 로드 완료
            // 마스코트 Def 속성을 런타임에 강제 설정
            for (int i = 0; i < CozyMascotRegistry.Mascots.Count; i++)
            {
                CozyMascotRegistry.MascotInfo info = CozyMascotRegistry.Mascots[i];
                ThingDef raceDef = DefDatabase<ThingDef>.GetNamedSilentFail(info.defName);
                if (raceDef?.race == null) continue;

                // ── 고기/가죽 트레이딩 차단 ──
                if (raceDef.race.meatDef != null)
                    raceDef.race.meatDef.tradeability = Tradeability.None;
                if (raceDef.race.leatherDef != null)
                    raceDef.race.leatherDef.tradeability = Tradeability.None;

                // ── 특이한 애완동물 속성 ──
                raceDef.race.petness = 0f;                      // 시작 애완동물 후보 제외
                raceDef.race.nuzzleMtbHours = 5f;               // 5시간마다 애교 (바닐라 고양이 ~12h)
                raceDef.race.nameOnTameChance = 1.0f;           // 길들이면 100% 이름 부여
                raceDef.race.manhunterOnTameFailChance = 0f;    // 길들이기 실패해도 절대 폭주 안 함
                raceDef.race.manhunterOnDamageChance = 0f;      // 피격 시에도 폭주 안 함
                raceDef.SetStatBaseValue(StatDefOf.Wildness, 0.15f); // 매우 순함 (1.6: StatDef로 이동됨)
                raceDef.race.trainability = TrainabilityDefOf.Advanced; // 모든 훈련 가능

                // ── 우주 생존: 극한 온도 내성 ──
                raceDef.SetStatBaseValue(StatDefOf.ComfyTemperatureMin, -270f);
                raceDef.SetStatBaseValue(StatDefOf.ComfyTemperatureMax, 1000f);

                // ── 전투 변신 가능한 마스코트에 CompCozyBattleForm 주입 (VEF 필수) ──
                bool vefLoaded = ModsConfig.IsActive("OskarPotocki.VanillaFactionsExpanded.Core");
                if (vefLoaded && BattleFormDefs.HasBattleForm(info.defName))
                {
                    if (raceDef.comps == null)
                        raceDef.comps = new System.Collections.Generic.List<CompProperties>();

                    bool alreadyHas = false;
                    for (int c = 0; c < raceDef.comps.Count; c++)
                    {
                        if (raceDef.comps[c] is CompProperties_CozyBattleForm)
                        {
                            alreadyHas = true;
                            break;
                        }
                    }
                    if (!alreadyHas)
                        raceDef.comps.Add(new CompProperties_CozyBattleForm());
                }

                // ── 모든 마스코트에 CompCozyAppearance 주입 (없으면) ──
                {
                    if (raceDef.comps == null)
                        raceDef.comps = new System.Collections.Generic.List<CompProperties>();

                    bool hasAppearance = false;
                    CompProperties_CozyAppearance existingAppearance = null;
                    for (int c = 0; c < raceDef.comps.Count; c++)
                    {
                        if (raceDef.comps[c] is CompProperties_CozyAppearance app)
                        {
                            hasAppearance = true;
                            existingAppearance = app;
                            break;
                        }
                    }
                    if (!hasAppearance)
                    {
                        var appearanceProps = new CompProperties_CozyAppearance();
                        appearanceProps.skins.Add(info.DisplayName);
                        raceDef.comps.Add(appearanceProps);
                        existingAppearance = appearanceProps;
                    }

                    // ── 마스코트별 전투 폼 drawSize 설정 ──
                    if (existingAppearance != null && battleFormDrawSizes.TryGetValue(info.defName, out float drawSize))
                    {
                        existingAppearance.battleFormDrawSize = drawSize;
                    }
                }
            }

            // ── 이벤트 등장 확률 설정 반영 ──
            if (CozyCompanionsMod_Settings.Settings != null)
                CozyCompanionsMod_Settings.Settings.ApplyIncidentSettings();

            Log.Message("[CozyCompanions] Harmony patches applied.");
        }
    }
}
