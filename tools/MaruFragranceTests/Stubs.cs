using System.Runtime.CompilerServices;

namespace Verse
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class StaticConstructorOnStartup : Attribute { }
    public static class ModsConfig
    {
        public static bool BiotechActive = true;
        public static bool MaruActive = true;
        public static bool IsActive(string id) => MaruActive && id == "vamv.maruracemod";
    }
    public static class Log
    {
        public static readonly List<string> Warnings = new();
        public static void Warning(string message) => Warnings.Add(message);
    }
    public static class GenTicks { public static int TicksGame { get; set; } }
    public class Thing { public Map Map { get; set; } }
    public class Pawn : Thing { public RimWorld.Pawn_GeneTracker genes; }
    public class Map { public MapPawns mapPawns = new(); }
    public class MapPawns { public List<Pawn> FreeColonistsAndPrisonersSpawned { get; set; } = new(); }
    public class GeneDef { }
}
namespace RimWorld
{
    public class Thought { public Verse.Pawn pawn; }
    public class Pawn_GeneTracker
    {
        public bool Active;
        public int Reads;
        public bool HasActiveGene(Verse.GeneDef gene) { Reads++; return Active; }
    }
}
namespace MaruFragrance
{
    public static class FragranceDefOf { public static Verse.GeneDef MR_bodyodor_fragrance = new(); }
    // Reproduce the inspected getter's cache, candidate list, loop and stage selection.
    public class Thought_Situational_fragranceMaru : RimWorld.Thought
    {
        private int _lastCachedTick = -1;
        private int _lastCachedStageIndex;
        public int CurStageIndex
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get
            {
                if (_lastCachedTick >= 0 && Verse.GenTicks.TicksGame < _lastCachedTick + 2000)
                    return _lastCachedStageIndex;
                int count = 0;
                var candidates = pawn.Map.mapPawns.FreeColonistsAndPrisonersSpawned;
                foreach (var candidate in candidates)
                    if (candidate.genes.HasActiveGene(FragranceDefOf.MR_bodyodor_fragrance)) count++;
                int result = count > 0 ? 1 : 0;
                _lastCachedStageIndex = result;
                _lastCachedTick = Verse.GenTicks.TicksGame;
                return result;
            }
        }
    }
}
