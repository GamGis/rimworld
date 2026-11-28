namespace GGLoadDiagnostics.FloorTrace
{
    // Pure diagnostic policy: no engine references, retained paths or gameplay writes.
    internal sealed class WallStallWindow
    {
        internal const int SampleTicks = 120, StableTicks = 240, CooldownTicks = 1800;
        private int map, job, position, cell, wall, first, last;
        private int lastReport = -CooldownTicks;
        private bool active;

        internal void Clear() { active = false; }
        internal bool Observe(int tick, int mapId, int jobId, int pawnCell, int nextCell, int wallId)
        {
            if (tick < last) { active = false; lastReport = -CooldownTicks; }
            bool same = active && map == mapId && job == jobId && position == pawnCell
                && cell == nextCell && wall == wallId && tick - last <= SampleTicks * 3;
            if (!same) first = tick;
            map = mapId; job = jobId; position = pawnCell; cell = nextCell; wall = wallId;
            active = true; last = tick;
            if (tick - first < StableTicks || tick - lastReport < CooldownTicks) return false;
            lastReport = tick;
            return true;
        }
    }
}
