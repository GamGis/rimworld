using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// "잊혀진 안식처" — 버려진 나무집을 짓는다.
    /// 나무 벽/바닥/문, 식탁과 의자, 침대와 기버 침대, 그리고 관(Sarcophagus) 속에 잠든 기버.
    /// 한 켠에 해진 인형이 남아, 사용자가 회수한다. 무슨 일이 있었는지는 상상에 맡긴다.
    /// </summary>
    public class GenStep_WornDollHouse : GenStep
    {
        public override int SeedPart => 7613_2049;

        private const int InnerW = 11;  // 내부 가로
        private const int InnerH = 9;   // 내부 세로
        private int innerMinX, innerMinZ;
        private GiverIdentitySnapshot capturedIdentity;

        private IntVec3 P(int dx, int dz) => new IntVec3(innerMinX + dx, 0, innerMinZ + dz);

        public override void Generate(Map map, GenStepParams parms)
        {
            IntVec3 center = map.Center;
            // 내부 영역(벽 안쪽) — 전체 치수(width, height)를 넘겨야 한다
            CellRect inner = CellRect.CenteredOn(center, InnerW, InnerH);
            CellRect outer = inner.ExpandedBy(1); // 벽 포함

            ThingDef wood = ThingDefOf.WoodLog;
            TerrainDef woodFloor = DefDatabase<TerrainDef>.GetNamedSilentFail("WoodPlankFloor");
            RoofDef roof = RoofDefOf.RoofConstructed;

            // 문 위치: 남쪽 벽 가운데
            IntVec3 doorCell = new IntVec3(center.x, 0, outer.minZ);

            // 1) 영역 정리 + 바닥 + 지붕
            foreach (IntVec3 c in outer.Cells)
            {
                if (!c.InBounds(map)) continue;
                ClearCell(c, map);
            }
            foreach (IntVec3 c in inner.Cells)
            {
                if (!c.InBounds(map)) continue;
                if (woodFloor != null) map.terrainGrid.SetTerrain(c, woodFloor);
                map.roofGrid.SetRoof(c, roof);
            }

            // 2) 벽 두르기 (문 칸 제외)
            foreach (IntVec3 c in outer.EdgeCells)
            {
                if (!c.InBounds(map)) continue;
                if (c == doorCell) continue;
                SpawnBuilding(map, "Wall", wood, c, Rot4.North, fromThingDefOf: true);
            }
            // 문
            SpawnBuilding(map, "Door", wood, doorCell, Rot4.North);

            // 내부 기준 좌표 헬퍼 (inner를 필드로 저장 후 P 사용)
            this.innerMinX = inner.minX;
            this.innerMinZ = inner.minZ;

            // 3) 가구 배치 (내부 11x9: dx 0~10, dz 0~8)
            // 침대 (좌상단, 세로 1x2) — 그 머리맡에 해진 인형
            SpawnBuilding(map, "Bed", wood, P(1, 6), Rot4.North);
            // 기버 침대 (옆)
            SpawnBuilding(map, "WB_GiverBed", wood, P(4, 7), Rot4.North);

            // 식탁 + 의자 (우측, 세로 식탁 + 위아래 의자)
            SpawnBuilding(map, "Table1x2c", wood, P(9, 4), Rot4.North);
            SpawnBuilding(map, "DiningChair", wood, P(9, 3), Rot4.North);
            SpawnBuilding(map, "DiningChair", wood, P(9, 6), Rot4.South);

            // 관 (좌하단, 세로 1x2) — 그 안에 잠든 기버
            IntVec3 caskCell = P(1, 1);
            Thing sarc = SpawnBuilding(map, "Sarcophagus", wood, caskCell, Rot4.North);
            TryPlaceSleepingGiver(map, sarc);

            // 조명 (우측 모서리 2곳)
            SpawnBuilding(map, "TorchLamp", wood, P(10, 0), Rot4.North);
            SpawnBuilding(map, "TorchLamp", wood, P(10, 8), Rot4.North);

            // 4) 해진 인형 — 침대 머리맡 (사용자가 회수)
            PlaceWornDoll(map, P(2, 7));
        }

        // ── 헬퍼들 ──────────────────────────────────────────────

        private static void ClearCell(IntVec3 c, Map map)
        {
            foreach (Thing t in c.GetThingList(map).ToList())
            {
                if (t.def.category == ThingCategory.Building
                    || t.def.category == ThingCategory.Item
                    || t.def.category == ThingCategory.Plant
                    || t.def.category == ThingCategory.Filth)
                {
                    t.Destroy(DestroyMode.Vanish);
                }
            }
        }

        private static Thing SpawnBuilding(Map map, string defName, ThingDef stuff, IntVec3 cell, Rot4 rot, bool fromThingDefOf = false)
        {
            ThingDef def = (defName == "Wall") ? ThingDefOf.Wall : DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null || !cell.InBounds(map)) return null;
            try
            {
                ThingDef useStuff = (def.MadeFromStuff ? (stuff ?? GenStuff.DefaultStuffFor(def)) : null);
                Thing t = ThingMaker.MakeThing(def, useStuff);
                if (t.def.CanHaveFaction) t.SetFactionDirect(null); // 무방비/중립
                return GenSpawn.Spawn(t, cell, map, rot);
            }
            catch (System.Exception e)
            {
                Log.Warning("[GiverFnR] 집 건물 배치 실패(" + defName + "): " + e.Message);
                return null;
            }
        }

        private void TryPlaceSleepingGiver(Map map, Thing sarcophagus)
        {
            try
            {
                PawnKindDef giverKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("WB_Giver");
                if (giverKind == null) return;

                Pawn giver = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    giverKind, null, PawnGenerationContext.NonPlayer, -1,
                    forceGenerateNewPawn: true));

                // 죽기 전에 정체성을 포착 → 인형이 물려받는다 ("이어받아")
                capturedIdentity = GiverIdentitySnapshot.Capture(giver);

                giver.Kill(null);           // 시신 생성 (잠든 듯 안치)
                Corpse corpse = giver.Corpse;
                if (corpse == null) return;

                if (sarcophagus is Building_Grave grave)
                {
                    grave.GetDirectlyHeldThings().TryAddOrTransfer(corpse, false);
                }
                else
                {
                    GenSpawn.Spawn(corpse, sarcophagus.Position, map);
                }
            }
            catch (System.Exception e)
            {
                Log.Warning("[GiverFnR] 관 속 기버 배치 실패(분위기용, 무시 가능): " + e.Message);
            }
        }

        private void PlaceWornDoll(Map map, IntVec3 cell)
        {
            Thing doll = null;
            Site site = map.Parent as Site;
            SitePart part = site != null && site.parts != null
                ? site.parts.FirstOrDefault(p => p.def.defName == "WB_FnR_WornDollStash") : null;
            if (part != null && part.things != null && part.things.Count > 0)
            {
                doll = part.things[0];
                part.things.Remove(doll);
            }
            if (doll == null)
            {
                ThingDef dollDef = DefDatabase<ThingDef>.GetNamedSilentFail("WB_FnR_WornDoll");
                if (dollDef != null) doll = ThingMaker.MakeThing(dollDef);
            }
            if (doll == null) return;

            // 관 속 기버의 정체성을 인형에 심는다
            CompWornDollIdentity idc = doll.TryGetComp<CompWornDollIdentity>();
            if (idc != null && capturedIdentity != null) idc.Load(capturedIdentity);

            // 지정 칸이 비어있고 설 수 있으면 그 자리에 정확히, 아니면 주변 빈 칸 탐색
            IntVec3 target = cell;
            if (!IsGoodDollCell(target, map))
            {
                target = IntVec3.Invalid;
                foreach (IntVec3 c in GenRadial.RadialCellsAround(cell, 4f, true))
                {
                    if (IsGoodDollCell(c, map)) { target = c; break; }
                }
                if (!target.IsValid) target = cell.InBounds(map) ? cell : map.Center;
            }
            GenPlace.TryPlaceThing(doll, target, map, ThingPlaceMode.Direct);
        }

        private static bool IsGoodDollCell(IntVec3 c, Map map)
        {
            if (!c.InBounds(map)) return false;
            if (c.Filled(map)) return false;                 // 벽/가구 점유 X
            if (!c.Standable(map)) return false;             // 설 수 있는 바닥
            if (c.GetFirstItem(map) != null) return false;   // 다른 아이템 X
            if (c.GetEdifice(map) != null) return false;     // 침대/식탁 등 건물 위 X
            return true;
        }
    }
}
