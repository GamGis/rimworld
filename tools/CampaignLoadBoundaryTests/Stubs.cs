using System.Runtime.CompilerServices;

namespace Verse
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class StaticConstructorOnStartup : Attribute { }
    public enum LoadSaveMode { Inactive, Saving, LoadingVars, ResolvingCrossRefs, PostLoadInit }
    public static class Scribe { public static LoadSaveMode mode; }
    public static class ModsConfig
    {
        public static bool RebuildActive;
        public static bool IsActive(string id) => RebuildActive && id == "ReBuild.COTR.DoorsAndCorners";
    }
    public static class Log
    {
        public static readonly List<string> Warnings = new();
        public static void Warning(string message) => Warnings.Add(message);
    }
    public struct IntVec3 { }
    public class RoofDef { }
    public class RoofGrid { public int LoadedCells; }
    public class Map
    {
        public RoofGrid roofGrid;
        public ReBuildDoorsAndCorners.MapComponent_Rebuild Component;
        public T GetComponent<T>() where T : class => Component as T;
    }
    public class SongDef { public string defName; public object clip = new(); }
    public static class DefDatabase<T> where T : class
    {
        public static readonly Dictionary<string, T> Defs = new();
        public static T GetNamedSilentFail(string name) => Defs.GetValueOrDefault(name);
    }
    public static class Find { public static RimWorld.MusicManagerPlay MusicManagerPlay; }
}
namespace RimWorld
{
    public class MusicManagerPlay
    {
        public bool Initialized;
        public bool FailUpdate;
        public bool FailPlay;
        public int Updates;
        public int Plays;
        public Verse.SongDef CurrentSong;
        public readonly List<string> Calls = new();
        public void MusicUpdate()
        {
            Calls.Add("update"); Updates++;
            if (FailUpdate) throw new InvalidOperationException("fixture music update failure");
            Initialized = true;
        }
        public void ForcePlaySong(Verse.SongDef song, bool ignorePrefsVolume)
        {
            Calls.Add("play");
            if (!Initialized || song.clip == null) throw new NullReferenceException("fixture missing audio source/clip");
            if (FailPlay) throw new InvalidOperationException("fixture external playback patch failure");
            if (ignorePrefsVolume) throw new Exception("Volume preference changed");
            Plays++; CurrentSong = song;
        }
    }
}
namespace ReBuildDoorsAndCorners
{
    // Mirrors the actual unguarded callback and native late cache-owner entry.
    public class MapComponent_Rebuild
    {
        public Verse.Map Map;
        public int CacheBuilds;
        public int CachedCells;
        public void BuildCellsCache() { CachedCells = Map.roofGrid.LoadedCells; CacheBuilds++; }
    }
    public static class RoofGrid_SetRoof_Patch
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Postfix(Verse.RoofGrid __instance, Verse.IntVec3 c, Verse.RoofDef def, Verse.Map ___map)
            => ___map.GetComponent<MapComponent_Rebuild>().BuildCellsCache();
    }
    public class CompGlassWall
    {
        public MapComponent_Rebuild Component;
        public void PostSpawnSetup() => Component.BuildCellsCache();
    }
}
