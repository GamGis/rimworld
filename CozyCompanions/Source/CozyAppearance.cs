using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // CompProperties: XML에서 스킨 이름 리스트 정의
    // ========================================================================
    public class CompProperties_CozyAppearance : CompProperties
    {
        public List<string> skins = new List<string>();
        public float battleFormDrawSize = 3.0f; // 전투 폼 크기 (마스코트별 XML에서 개별 지정)

        public CompProperties_CozyAppearance()
        {
            compClass = typeof(CompCozyAppearance);
        }
    }

    // ========================================================================
    // ThingComp: 외형 인덱스 저장 + Gizmo 제공
    //
    // [리팩터] 더 이상 공유 def(lifeStage.bodyGraphicData / race.baseBodySize)를
    // 건드리지 않는다. 외형/크기는 아래 Patch_CozyAnimalGraphic 이
    // PawnRenderNode_AnimalPart.GraphicFor 결과를 "개체별로" 교체해서 처리한다.
    // → 같은 종 마스코트가 여럿이어도 각자의 일상 스킨/전투폼이 독립적으로 유지됨.
    // ========================================================================
    public class CompCozyAppearance : ThingComp
    {
        private int skinIndex = 0;

        public CompProperties_CozyAppearance Props => (CompProperties_CozyAppearance)props;

        public int SkinCount => Props.skins.Count;
        public int CurrentIndex => skinIndex;

        public string CurrentSkinName
        {
            get
            {
                if (skinIndex >= 0 && skinIndex < Props.skins.Count)
                    return Props.skins[skinIndex];
                return "???";
            }
        }

        /// <summary>
        /// 현재 상태(스킨 인덱스 + 전투폼 여부)에 맞는 texPath.
        /// index 0 → 기본, index N → _AltN, 전투폼 → _BattleformRW(설정 시) 또는 _Battleform.
        /// </summary>
        public string GetTexPath()
        {
            Pawn pawn = parent as Pawn;
            if (pawn == null) return null;

            string basePath = "Things/Pawn/Animal/Cozy/" + pawn.def.defName + "/" + pawn.def.defName;

            CompCozyBattleForm battleComp = pawn.TryGetComp<CompCozyBattleForm>();
            if (battleComp != null && battleComp.inBattleMode)
            {
                string battlePath = ResolveBattleformPath(basePath);
                if (battlePath != null)
                    return battlePath;
            }

            if (skinIndex <= 0) return basePath;
            return basePath + "_Alt" + skinIndex;
        }

        /// <summary>
        /// 전투폼 텍스처 경로 결정. 설정에서 "전투 각성 - 림월드풍"이 켜져 있고
        /// _BattleformRW 텍스처가 있으면 그것을, 아니면 기존 _Battleform을 쓴다.
        /// 둘 다 없으면 null (평상시 그래픽 유지).
        /// </summary>
        private static string ResolveBattleformPath(string basePath)
        {
            if (CozyCompanionsMod_Settings.Settings?.battleFormRimworldStyle == true)
            {
                string rwPath = basePath + "_BattleformRW";
                if (ContentFinder<Texture2D>.Get(rwPath + "_east", false) != null)
                    return rwPath;
            }

            string classicPath = basePath + "_Battleform";
            if (ContentFinder<Texture2D>.Get(classicPath + "_east", false) != null)
                return classicPath;

            return null;
        }

        // ── per-pawn 그래픽 빌드 (공유 def 미변형) ──
        // 바닐라 GraphicFor 결과(vanilla)의 shader/color를 그대로 물려받고
        // texPath 와 drawSize 만 이 개체 상태에 맞게 바꾼 그래픽을 반환.
        // GraphicDatabase 는 (path, shader, drawSize, color, colorTwo) 로 전역 캐시하므로
        // 매 렌더마다 호출해도 실질 비용은 딕셔너리 조회 1회.
        public Graphic BuildPerPawnGraphic(Graphic vanilla)
        {
            Pawn pawn = parent as Pawn;
            if (pawn == null || vanilla == null) return null;

            string texPath = GetTexPath();
            if (texPath == null) return null;

            float size = GetDrawSize(pawn);
            Vector2 ds = new Vector2(size, size);

            return GraphicDatabase.Get<Graphic_Multi>(
                texPath, vanilla.Shader, ds, vanilla.Color, vanilla.ColorTwo);
        }

        private float GetDrawSize(Pawn pawn)
        {
            // 전투폼 + 배틀 텍스처 존재 → 확대 크기(마스코트별 battleFormDrawSize)
            CompCozyBattleForm bf = pawn.TryGetComp<CompCozyBattleForm>();
            if (bf != null && bf.inBattleMode)
            {
                string basePath = "Things/Pawn/Animal/Cozy/" + pawn.def.defName + "/" + pawn.def.defName;
                if (ResolveBattleformPath(basePath) != null)
                    return Props.battleFormDrawSize;
            }

            // 평상시: 공유 def의 원본 drawSize.
            // (더 이상 def를 변형하지 않으므로 이 값은 항상 진짜 원본이다)
            PawnKindLifeStage ls = pawn.ageTracker?.CurKindLifeStage;
            if (ls?.bodyGraphicData != null) return ls.bodyGraphicData.drawSize.x;
            return 1f;
        }

        public void SetSkin(int index)
        {
            if (index < 0 || index >= SkinCount) return;
            skinIndex = index;
            RefreshAppearance();
        }

        /// <summary>전투 변신 ON/OFF 또는 스킨 변경 시 호출. 렌더 트리만 갱신(그래픽은 GraphicFor에서 개체별 해석).</summary>
        public void RefreshAppearance()
        {
            Pawn pawn = parent as Pawn;
            if (pawn?.Drawer?.renderer == null) return;
            pawn.Drawer.renderer.SetAllGraphicsDirty();
            pawn.Drawer.renderer.renderTree?.SetDirty();
        }

        // ── 세이브/로드 ──
        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref skinIndex, "cozySkinIndex", 0);
            if (skinIndex < 0 || skinIndex >= SkinCount)
                skinIndex = 0;
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            // 그래픽은 GraphicFor 후킹으로 매 렌더 개체별 해석되므로 강제 적용은 불필요.
            // 안전하게 한 번 dirty 처리만.
            if (respawningAfterLoad) RefreshAppearance();
        }

        // ── Gizmo ──
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (SkinCount <= 1) yield break;

            Pawn pawn = parent as Pawn;
            if (pawn == null) yield break;
            if (pawn.Faction == null || !pawn.Faction.IsPlayer) yield break;

            yield return new Command_Action
            {
                defaultLabel = "Cozy_Gizmo_Appearance".Translate(CurrentSkinName),
                defaultDesc = "Cozy_Gizmo_Appearance_Desc".Translate(),
                icon = TexCommand.GatherSpotActive,
                action = delegate
                {
                    List<FloatMenuOption> options = new List<FloatMenuOption>();
                    for (int i = 0; i < SkinCount; i++)
                    {
                        int idx = i;
                        string label = Props.skins[i];
                        if (idx == skinIndex) label = "✓ " + label;
                        options.Add(new FloatMenuOption(label, delegate { SetSkin(idx); }));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
            };
        }
    }

    // ========================================================================
    // Patch: 동물 바디 그래픽을 개체별로 교체
    //
    // PawnRenderNode_AnimalPart.GraphicFor 은 curKindLifeStage.bodyGraphicData.Graphic
    // (= 공유 그래픽)을 반환한다. 마스코트면 그 결과를 이 개체의 CompCozyAppearance
    // 상태(스킨/전투폼)에 맞는 개체별 그래픽으로 교체한다.
    // shader/color 는 바닐라 결과를 그대로 물려받으므로 헤디프 스킨컬러/셰이더도 보존.
    // 살아있는 Fresh 렌더만 교체 (시체/부패/건조는 바닐라 유지).
    // ========================================================================
    [HarmonyPatch(typeof(PawnRenderNode_AnimalPart), nameof(PawnRenderNode_AnimalPart.GraphicFor))]
    public static class Patch_CozyAnimalGraphic
    {
        public static void Postfix(Pawn pawn, ref Graphic __result)
        {
            if (__result == null || pawn == null) return;
            if (!CozyMascotRegistry.IsMascot(pawn.def)) return;
            if (pawn.Dead) return;

            PawnRenderer renderer = pawn.Drawer?.renderer;
            if (renderer != null && renderer.CurRotDrawMode != RotDrawMode.Fresh) return;

            CompCozyAppearance comp = pawn.TryGetComp<CompCozyAppearance>();
            if (comp == null) return;

            Graphic g = comp.BuildPerPawnGraphic(__result);
            if (g != null) __result = g;
        }
    }
}
