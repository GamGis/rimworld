using HarmonyLib;
using MaidnoidAdventures;
using ReBuildDoorsAndCorners;
using RimWorld;
using SpeciesDiversity;
using Verse;

int assertions = 0;
void Check(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
var callback = AccessTools.DeclaredMethod(typeof(RoofGrid_SetRoof_Patch), "Postfix");
ModsConfig.RebuildActive = false;
RebuildRoofLoadingCompatibility.Install();
Check(Harmony.GetPatchInfo(callback) == null, "Optional absent mod was patched");
Scribe.mode = LoadSaveMode.LoadingVars;
var map = new Map();
bool reproduced = false;
try { RoofGrid_SetRoof_Patch.Postfix(new RoofGrid(), default, new RoofDef(), map); }
catch (NullReferenceException) { reproduced = true; }
Check(reproduced, "Original deserialization callback failure was not reproduced");
ModsConfig.RebuildActive = true;
RebuildRoofLoadingCompatibility.Install();
RebuildRoofLoadingCompatibility.Install();
Check(Harmony.GetPatchInfo(callback).Owners.Count(x => x == "GG.SpeciesDiversity.RebuildRoofLoading") == 1,
    "Patch installed more than once");
for (int i = 0; i < 2000; i++)
{
    RoofGrid_SetRoof_Patch.Postfix(new RoofGrid(), default, new RoofDef(), map);
    Check(map.Component == null, "Deserialization created a second cache owner");
}
var grid = new RoofGrid { LoadedCells = 2000 };
map.roofGrid = grid;
map.Component = new MapComponent_Rebuild { Map = map };
Scribe.mode = LoadSaveMode.PostLoadInit;
new CompGlassWall { Component = map.Component }.PostSpawnSetup();
Check(map.Component.CacheBuilds == 1 && map.Component.CachedCells == 2000, "Native late cache build was lost");
foreach (LoadSaveMode mode in Enum.GetValues<LoadSaveMode>().Where(x => x != LoadSaveMode.LoadingVars))
{
    Scribe.mode = mode;
    int before = map.Component.CacheBuilds;
    grid.LoadedCells++;
    RoofGrid_SetRoof_Patch.Postfix(grid, default, new RoofDef(), map);
    Check(map.Component.CacheBuilds == before + 1 && map.Component.CachedCells == grid.LoadedCells,
        "Original non-loading behavior changed: " + mode);
}
Check(Log.Warnings.Count == 0, "Valid optional installation emitted a warning");

string[] names = ["MaidnoidAdventures_Music_Discovery", "MaidnoidAdventures_Music_OriginalEnding", "MaidnoidAdventures_Music_Geography"];
Action[] play = [MaidnoidCampaignMusicUtility.PlayDiscovery, MaidnoidCampaignMusicUtility.PlayOriginalEnding,
    MaidnoidCampaignMusicUtility.PlayGeography];
Find.MusicManagerPlay = null;
foreach (var action in play) action();
Check(Log.Warnings.Count == 0, "Missing music manager must be harmless");
Find.MusicManagerPlay = new MusicManagerPlay();
foreach (var action in play) action();
Check(Find.MusicManagerPlay.Updates == 0 && Find.MusicManagerPlay.Plays == 0, "Missing defs attempted playback");
for (int i = 0; i < names.Length; i++)
    DefDatabase<SongDef>.Defs[names[i]] = new SongDef { defName = names[i] };
for (int i = 0; i < play.Length; i++)
{
    var manager = new MusicManagerPlay(); Find.MusicManagerPlay = manager;
    play[i]();
    Check(manager.Initialized && manager.Plays == 1 && manager.CurrentSong.defName == names[i], "First-call initialization failed");
    Check(manager.Calls.SequenceEqual(new[] { "update", "play" }), "Wrong initialization/play ordering");
}
int continued = 0;
void ContinueAfterMusic(Action action) { action(); continued++; }
for (int i = 0; i < play.Length; i++)
{
    Find.MusicManagerPlay = new MusicManagerPlay { FailPlay = true };
    int warningsBefore = Log.Warnings.Count;
    for (int repeat = 0; repeat < 100; repeat++) ContinueAfterMusic(play[i]);
    Check(Log.Warnings.Count == warningsBefore + 1, "Playback errors must warn once per song, not disappear/flood");
    Check(Find.MusicManagerPlay.Plays == 0, "Failed playback falsely counted as successful");
}
Check(continued == 300, "Cosmetic playback failure aborted caller continuation");
Find.MusicManagerPlay = new MusicManagerPlay { FailUpdate = true };
ContinueAfterMusic(play[0]);
Check(Find.MusicManagerPlay.Calls.SequenceEqual(new[] { "update" }), "Playback ran after failed initialization");
DefDatabase<SongDef>.Defs[names[0]].clip = null;
Find.MusicManagerPlay = new MusicManagerPlay();
ContinueAfterMusic(play[0]);
Check(Find.MusicManagerPlay.Updates == 0, "Null audio clip reached playback");
DefDatabase<SongDef>.Defs[names[0]].clip = new();
ContinueAfterMusic(play[0]);
Check(Find.MusicManagerPlay.Plays == 1, "A past failure disabled later healthy playback");
Console.WriteLine($"PASS {assertions} assertions: actual RN/MA source, real Harmony, fixture roof-load and native late rebuild; all non-loading phases unchanged; cosmetic music failures cannot abort caller.");
Console.WriteLine("Fixture engine/audio only. No real game, save, briefing UI or actual sound playback invoked.");
