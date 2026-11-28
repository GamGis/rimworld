using System.Collections.Generic;

namespace GGLoadDiagnostics.FloorTrace
{
    internal sealed class PathGridWriteBudget
    {
        internal const int Limit = 24;
        private readonly HashSet<string> recorded = new HashSet<string>();
        internal int Count { get { lock (recorded) return recorded.Count; } }
        internal bool Full => Count >= Limit;
        internal bool Take(string key) { lock (recorded) return recorded.Count < Limit && recorded.Add(key); }
        internal static string Classify(int before, int after, bool calculated, bool ownWall)
        {
            if (!ownWall || after < 0 || after >= 10000 || (before == after && !calculated)) return null;
            return before >= 10000 ? "BECAME_PASSABLE" : before == after ? "BAD_COST_RECALCULATED" : "BAD_COST_WRITTEN";
        }
    }
}
