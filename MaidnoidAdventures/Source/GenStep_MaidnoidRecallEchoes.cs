using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>Places the echoes for a recall mission.</summary>
    ///
    /// 배치 규칙이 곧 서사다. 환영은 흩어져 대기하지 않고 진입 지점을 향해 반원으로 선다.
    /// 1막에서 이들이 솔티를 지나쳐 통제관에게 걸어가는 것이 이 임무의 첫 장면이기 때문이다.
    public class GenStep_MaidnoidRecallEchoes : GenStep
    {
        // 과거 셴롱 전열. 잡졸부터 지휘 계열까지 한 줄로 세운다.
        private static readonly string[] EchoKindNames =
        {
            "MaidnoidAdventures_ShenlongRouteGuard",
            "MaidnoidAdventures_ShenlongDeckBoarder",
            "MaidnoidAdventures_ShenlongHeavyGunner",
        };

        // 마지막 한 기. 솔티를 꺾은 것이 무엇이었는지 보여 주는 자리다.
        //
        // 마그나는 셴롱 중공이 건조한 요새병기이므로(원작 설정) 솔티가 과거에
        // 이것을 마주했다는 것은 창작이 아니라 설정의 귀결이다.
        // 원작자 사용 허가 확인 완료(2026-08-18).
        private const string CoreEchoDefName = "Mech_Zerosix";

        private const int EchoCount = 7;

        public override int SeedPart => 1806471;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (map == null)
            {
                return;
            }

            MaidnoidRecallFormation.PrepareArena(map);

            Faction faction = FindEchoFaction();
            if (faction == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 회상 환영에 쓸 적대 세력을 찾지 못했다. "
                    + "빈 회상 맵이 생성된다.");
                return;
            }

            SpawnCoreEcho(map, faction);
            SpawnLineEchoes(map, faction);
        }

        private static Faction FindEchoFaction()
        {
            return Find.FactionManager?.FirstFactionOfDef(
                       DefDatabase<FactionDef>.GetNamedSilentFail(
                           "MaidnoidAdventures_NeoShenlong"))
                   ?? Find.FactionManager?.RandomEnemyFaction();
        }

        private void SpawnCoreEcho(Map map, Faction faction)
        {
            PawnKindDef kind = FindKindProducing(CoreEchoDefName);
            if (kind == null)
            {
                // 마그나 포트리스를 안 쓰는 사용자다. 나머지 환영만으로 진행된다.
                return;
            }

            SpawnEcho(
                map,
                faction,
                kind,
                MaidnoidRecallFormation.CoreCell(map),
                true);
        }

        private void SpawnLineEchoes(Map map, Faction faction)
        {
            var kinds = new List<PawnKindDef>();
            for (int index = 0; index < EchoKindNames.Length; index++)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    EchoKindNames[index]);
                if (kind != null)
                {
                    kinds.Add(kind);
                }
            }

            if (kinds.Count == 0)
            {
                return;
            }

            for (int index = 0; index < EchoCount; index++)
            {
                PawnKindDef kind = kinds[index % kinds.Count];
                int spread = (index - EchoCount / 2) * 5;
                SpawnEcho(
                    map,
                    faction,
                    kind,
                    MaidnoidRecallFormation.LineCell(map, spread));
            }
        }

        private static void SpawnEcho(
            Map map,
            Faction faction,
            PawnKindDef kind,
            IntVec3 cell,
            bool core = false)
        {
            Pawn echo = PawnGenerator.GeneratePawn(
                new PawnGenerationRequest(
                    kind,
                    faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    canGeneratePawnRelations: false,
                    colonistRelationChanceFactor: 0f));
            if (echo == null)
            {
                return;
            }

            // 표식과 감산을 먼저 붙인다. 스폰 뒤에 붙이면 한 틱 동안
            // 원본 성능으로 존재하는 창이 생긴다.
            if (core)
            {
                MaidnoidRecallEcho.ApplyCore(echo);
            }
            else
            {
                MaidnoidRecallEcho.Apply(echo);
            }
            GenSpawn.Spawn(echo, cell, map);
        }

        private static PawnKindDef FindKindProducing(string thingDefName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(thingDefName);
            if (def == null)
            {
                return null;
            }

            foreach (PawnKindDef kind in DefDatabase<PawnKindDef>.AllDefsListForReading)
            {
                if (kind?.race == def)
                {
                    return kind;
                }
            }

            return null;
        }
    }

    /// <summary>Owns the deterministic staging ground for the recall battle.</summary>
    internal static class MaidnoidRecallFormation
    {
        private const int CoreNorth = 24;
        private const int LineNorth = 14;
        private const int SortieNorth = 2;
        private const int OverseerNorth = -5;

        public static IntVec3 CoreCell(Map map) => Offset(map, 0, CoreNorth);
        public static IntVec3 LineCell(Map map, int spread) =>
            Offset(map, spread, LineNorth);
        public static IntVec3 SortieCell(Map map) =>
            Offset(map, 0, SortieNorth);
        public static IntVec3 OverseerCell(Map map) =>
            Offset(map, 0, OverseerNorth);

        public static void PrepareArena(Map map)
        {
            if (map == null)
            {
                return;
            }

            // 산악도 같은 전열을 보장해야 한다. 회상 중심부만 평탄화하고
            // 가장자리의 산과 폐허는 남겨 기억 속 전장 분위기는 유지한다.
            IntVec3 center = map.Center;
            for (int dx = -21; dx <= 21; dx++)
            {
                for (int dz = -9; dz <= 28; dz++)
                {
                    var cell = new IntVec3(center.x + dx, 0, center.z + dz);
                    if (!cell.InBounds(map))
                    {
                        continue;
                    }

                    List<Thing> things = cell.GetThingList(map).ToList();
                    for (int index = things.Count - 1; index >= 0; index--)
                    {
                        Thing thing = things[index];
                        if (thing != null
                            && !(thing is Pawn)
                            && !thing.Destroyed)
                        {
                            thing.Destroy(DestroyMode.Vanish);
                        }
                    }

                    map.roofGrid.SetRoof(cell, null);
                    map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
                }
            }
        }

        private static IntVec3 Offset(Map map, int dx, int dz)
        {
            IntVec3 center = map.Center;
            return new IntVec3(center.x + dx, 0, center.z + dz);
        }
    }
}
