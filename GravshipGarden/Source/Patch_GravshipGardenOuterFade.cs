using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace GravshipGarden
{
    // Only the terrain mesh sees this adjustment. The real Substructure and the
    // soil/water Defs retain their edge type and render precedence everywhere else.
    [HarmonyPatch(typeof(SectionLayer_Terrain), nameof(SectionLayer_Terrain.Regenerate))]
    public static class Patch_GravshipGardenOuterFade
    {
        private static readonly MethodInfo FoundationAt = AccessTools.Method(
            typeof(TerrainGrid), nameof(TerrainGrid.FoundationAt), new[] { typeof(IntVec3) });
        private static readonly FieldInfo EdgeType = AccessTools.Field(typeof(TerrainDef), nameof(TerrainDef.edgeType));
        private static readonly FieldInfo Precedence = AccessTools.Field(typeof(TerrainDef), nameof(TerrainDef.renderPrecedence));
        private static readonly FieldInfo CellDef = AccessTools.Field(typeof(CellTerrain), nameof(CellTerrain.def));
        private static readonly FieldInfo MapField = AccessTools.Field(typeof(MapDrawLayer), "map");
        private static readonly MethodInfo GetFoundation = AccessTools.Method(
            typeof(Patch_GravshipGardenOuterFade), nameof(FoundationForRendering));
        private static readonly MethodInfo GetPrecedence = AccessTools.Method(
            typeof(Patch_GravshipGardenOuterFade), nameof(PrecedenceForRendering));
        private static readonly MethodInfo GetMaterialFor = AccessTools.Method(
            typeof(SectionLayer_Terrain), nameof(SectionLayer_Terrain.GetMaterialFor),
            new[] { typeof(CellTerrain) });
        private static readonly MethodInfo GetEdgeMaterial = AccessTools.Method(
            typeof(Patch_GravshipGardenOuterFade), nameof(MaterialForRendering));
        private static readonly Dictionary<Material, Material> EdgeMaterials = new Dictionary<Material, Material>();

        private static CodeInstruction CopyLoad(CodeInstruction instruction)
            => new CodeInstruction(instruction.opcode, instruction.operand);

        private static bool LoadsLocalValue(CodeInstruction instruction)
        {
            OpCode opcode = instruction.opcode;
            return opcode == OpCodes.Ldloc || opcode == OpCodes.Ldloc_S
                || opcode == OpCodes.Ldloc_0 || opcode == OpCodes.Ldloc_1
                || opcode == OpCodes.Ldloc_2 || opcode == OpCodes.Ldloc_3;
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codes = instructions.ToList();
            if (FoundationAt == null || EdgeType == null || Precedence == null || CellDef == null || MapField == null
                || GetFoundation == null || GetPrecedence == null || GetMaterialFor == null || GetEdgeMaterial == null)
            {
                foreach (CodeInstruction code in codes) yield return code;
                yield break;
            }

            // Vanilla's neighbour test has exactly two FoundationAt calls and
            // compares the neighbour's precedence against the current cell's.
            // If a game update or another transpiler changes that shape, keep
            // vanilla rendering instead of guessing at local variable slots.
            List<int> foundationCalls = Enumerable.Range(0, codes.Count)
                .Where(i => codes[i].Calls(FoundationAt)).ToList();
            List<int> precedenceLoads = Enumerable.Range(0, codes.Count)
                .Where(i => codes[i].LoadsField(Precedence)).ToList();
            List<int> materialCalls = Enumerable.Range(0, codes.Count)
                .Where(i => codes[i].Calls(GetMaterialFor)).ToList();
            if (foundationCalls.Count != 2 || precedenceLoads.Count != 2 || materialCalls.Count != 2)
            {
                Log.Warning("[GravshipGarden] Outer terrain fade skipped: terrain renderer layout changed.");
                foreach (CodeInstruction code in codes) yield return code;
                yield break;
            }

            int firstCall = foundationCalls[0];
            int secondCall = foundationCalls[1];
            int edgeLoad = codes.FindIndex(i => i.LoadsField(EdgeType));
            int candidatePrecedence = precedenceLoads[0];
            int edgeMaterialCall = materialCalls[1];
            if (edgeLoad < 2 || firstCall < 2 || secondCall < 1
                || !(edgeLoad < firstCall && firstCall < secondCall
                    && secondCall < candidatePrecedence && candidatePrecedence < edgeMaterialCall)
                || !codes[edgeLoad - 1].LoadsField(CellDef)
                || !codes[candidatePrecedence - 1].LoadsField(CellDef)
                || !LoadsLocalValue(codes[firstCall - 2])
                || !LoadsLocalValue(codes[firstCall - 1])
                || !LoadsLocalValue(codes[secondCall - 1])
                || !LoadsLocalValue(codes[edgeLoad - 2])
                || codes[firstCall].labels.Count != 0 || codes[candidatePrecedence].labels.Count != 0
                || codes[edgeMaterialCall].labels.Count != 0)
            {
                Log.Warning("[GravshipGarden] Outer terrain fade skipped: neighbour test layout changed.");
                foreach (CodeInstruction code in codes) yield return code;
                yield break;
            }

            CodeInstruction gridLoad = CopyLoad(codes[firstCall - 2]);
            CodeInstruction currentCellLoad = CopyLoad(codes[firstCall - 1]);
            CodeInstruction neighborCellLoad = CopyLoad(codes[secondCall - 1]);
            CodeInstruction candidateCellLoad = CopyLoad(codes[edgeLoad - 2]);

            for (int i = 0; i < codes.Count; i++)
            {
                if (i == firstCall)
                {
                    // Stack already has (terrainGrid, currentCell).
                    yield return CopyLoad(neighborCellLoad);
                    yield return CopyLoad(candidateCellLoad);
                    yield return new CodeInstruction(OpCodes.Ldfld, CellDef);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    codes[i].opcode = OpCodes.Call;
                    codes[i].operand = GetFoundation;
                }
                else if (i == candidatePrecedence)
                {
                    // Stack already has the neighbouring TerrainDef.
                    yield return CopyLoad(gridLoad);
                    yield return CopyLoad(currentCellLoad);
                    yield return CopyLoad(neighborCellLoad);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    codes[i].opcode = OpCodes.Call;
                    codes[i].operand = GetPrecedence;
                }
                else if (i == edgeMaterialCall)
                {
                    // The fade mesh is created above, but Soil's normal material
                    // queue (2340) would still draw beneath Substructure (2399).
                    // Only this edge overlay gets a material queued after it.
                    yield return CopyLoad(gridLoad);
                    yield return CopyLoad(currentCellLoad);
                    codes[i].opcode = OpCodes.Call;
                    codes[i].operand = GetEdgeMaterial;
                }
                yield return codes[i];
            }
        }

        private static bool IsGardenEdge(TerrainGrid grid, IntVec3 current, IntVec3 neighbor,
            TerrainDef candidate, SectionLayer_Terrain layer)
        {
            if (candidate == null || layer == null || grid == null
                || !Patch_GravshipSoilUnderGrid.OurTerrains.Contains(candidate.defName))
            {
                return false;
            }

            Map map = MapField.GetValue(layer) as Map;
            if (map == null || !current.InBounds(map) || !neighbor.InBounds(map)
                || !grid.TerrainAt(current).IsSubstructure || grid.TerrainAt(neighbor) != candidate)
            {
                return false;
            }

            // Natural soil outside the ship uses the same Def. Restrict this to
            // garden terrain actually placed over a preserved substructure.
            int currentIndex = map.cellIndices.CellToIndex(current);
            int neighborIndex = map.cellIndices.CellToIndex(neighbor);
            TerrainDef currentFoundation = grid.foundationGrid[currentIndex];
            TerrainDef foundation = grid.foundationGrid[neighborIndex];
            return currentFoundation != null && currentFoundation.IsSubstructure
                && foundation != null && foundation.IsSubstructure;
        }

        public static TerrainDef FoundationForRendering(TerrainGrid grid, IntVec3 current,
            IntVec3 neighbor, TerrainDef candidate, SectionLayer_Terrain layer)
        {
            return IsGardenEdge(grid, current, neighbor, candidate, layer)
                ? null : grid.FoundationAt(current);
        }

        public static int PrecedenceForRendering(TerrainDef candidate, TerrainGrid grid,
            IntVec3 current, IntVec3 neighbor, SectionLayer_Terrain layer)
        {
            return IsGardenEdge(grid, current, neighbor, candidate, layer)
                ? 400 : candidate.renderPrecedence;
        }

        public static Material MaterialForRendering(SectionLayer_Terrain layer, CellTerrain candidate,
            TerrainGrid grid, IntVec3 current)
        {
            Material material = layer.GetMaterialFor(candidate);
            if (material == null || grid == null || candidate.def == null
                || !Patch_GravshipSoilUnderGrid.OurTerrains.Contains(candidate.def.defName))
            {
                return material;
            }

            Map map = MapField.GetValue(layer) as Map;
            if (map == null || !current.InBounds(map)
                || !grid.TerrainAt(current).IsSubstructure
                || !(grid.foundationGrid[map.cellIndices.CellToIndex(current)]?.IsSubstructure ?? false)
                || material.renderQueue >= 2400)
            {
                return material;
            }

            Material edgeMaterial;
            if (!EdgeMaterials.TryGetValue(material, out edgeMaterial) || edgeMaterial == null)
            {
                edgeMaterial = new Material(material);
                edgeMaterial.name = "GG garden edge over substructure";
                edgeMaterial.renderQueue = 2400;
                EdgeMaterials[material] = edgeMaterial;
            }
            return edgeMaterial;
        }
    }
}
