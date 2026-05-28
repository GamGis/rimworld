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
    //
    // <comps>
    //   <li Class="CozyCompanions.CompProperties_CozyAppearance">
    //     <skins>
    //       <li>지에엥</li>
    //       <li>버섯 지에엥</li>
    //     </skins>
    //   </li>
    // </comps>
    //
    // 텍스처 경로 규칙:
    //   index 0 → 기본 texPath (PawnKindDef의 bodyGraphicData)
    //   index 1 → texPath + "_Alt1"
    //   index 2 → texPath + "_Alt2"  ...
    // ========================================================================
    public class CompProperties_CozyAppearance : CompProperties
    {
        public List<string> skins = new List<string>();

        public CompProperties_CozyAppearance()
        {
            compClass = typeof(CompCozyAppearance);
        }
    }

    // ========================================================================
    // ThingComp: 외형 인덱스 저장 + Gizmo 제공
    // ========================================================================
    public class CompCozyAppearance : ThingComp
    {
        private int skinIndex = 0;

        public CompProperties_CozyAppearance Props
        {
            get { return (CompProperties_CozyAppearance)props; }
        }

        public int SkinCount
        {
            get { return Props.skins.Count; }
        }

        public int CurrentIndex
        {
            get { return skinIndex; }
        }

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
        /// 기본 texPath에서 현재 인덱스에 맞는 texPath 반환.
        /// index 0 → 기본, index 1 → _Alt1, index 2 → _Alt2 ...
        /// </summary>
        /// <summary>
        /// 기본 texPath는 항상 defName 기준으로 고정 계산.
        /// lifeStage.bodyGraphicData.texPath를 참조하면 _Alt가 누적되는 버그 발생.
        /// </summary>
        public string GetTexPath()
        {
            Pawn pawn = parent as Pawn;
            if (pawn == null) return null;

            // 항상 원본 경로 기준
            string basePath = "Things/Pawn/Animal/Cozy/" + pawn.def.defName + "/" + pawn.def.defName;

            if (skinIndex <= 0) return basePath;
            return basePath + "_Alt" + skinIndex;
        }

        public void SetSkin(int index)
        {
            if (index < 0 || index >= SkinCount) return;
            skinIndex = index;
            ApplyGraphic();
        }

        private void ApplyGraphic()
        {
            Pawn pawn = parent as Pawn;
            if (pawn == null) return;

            string texPath = GetTexPath();
            if (texPath == null) return;

            PawnKindLifeStage lifeStage = pawn.ageTracker.CurKindLifeStage;
            if (lifeStage?.bodyGraphicData == null) return;

            GraphicData gd = lifeStage.bodyGraphicData;

            // texPath 교체
            gd.texPath = texPath;

            // GraphicData의 내부 캐시(cachedGraphic)를 강제 무효화
            // → 다음 Graphic 요청 시 새 texPath로 다시 생성됨
            Traverse.Create(gd).Field("cachedGraphic").SetValue(null);

            // dessicatedBodyGraphicData도 동일 처리
            if (lifeStage.dessicatedBodyGraphicData != null)
            {
                lifeStage.dessicatedBodyGraphicData.texPath = texPath;
                Traverse.Create(lifeStage.dessicatedBodyGraphicData)
                    .Field("cachedGraphic").SetValue(null);
            }

            // renderTree 갱신
            if (pawn.Drawer?.renderer != null)
            {
                pawn.Drawer.renderer.SetAllGraphicsDirty();
                if (pawn.Drawer.renderer.renderTree != null)
                {
                    pawn.Drawer.renderer.renderTree.SetDirty();
                }
            }
        }

        // ── 세이브/로드 ──
        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref skinIndex, "cozySkinIndex", 0);

            // 범위 체크
            if (skinIndex < 0 || skinIndex >= SkinCount)
                skinIndex = 0;
        }

        // ── 스폰 시 외형 복원 ──
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (respawningAfterLoad && skinIndex > 0)
            {
                ApplyGraphic();
            }
        }

        // ── Gizmo ──
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            // 스킨이 2개 이상일 때만 표시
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
                    // FloatMenu 생성
                    List<FloatMenuOption> options = new List<FloatMenuOption>();
                    for (int i = 0; i < SkinCount; i++)
                    {
                        int idx = i; // 클로저용 캡처
                        string label = Props.skins[i];

                        // 현재 선택된 스킨에 체크 표시
                        if (idx == skinIndex)
                            label = "✓ " + label;

                        options.Add(new FloatMenuOption(label, delegate
                        {
                            SetSkin(idx);
                        }));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
            };
        }
    }

}
