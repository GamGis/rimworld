using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidCampaignMusicUtility
    {
        private const string DiscoveryDefName =
            "MaidnoidAdventures_Music_Discovery";
        private const string OriginalEndingDefName =
            "MaidnoidAdventures_Music_OriginalEnding";
        private const string GeographyDefName =
            "MaidnoidAdventures_Music_Geography";

        internal static void PlayDiscovery()
        {
            TryPlay(DiscoveryDefName);
        }

        internal static void PlayOriginalEnding()
        {
            TryPlay(OriginalEndingDefName);
        }

        internal static void PlayGeography()
        {
            TryPlay(GeographyDefName);
        }

        private static void TryPlay(string defName)
        {
            MusicManagerPlay manager = Find.MusicManagerPlay;
            SongDef song = DefDatabase<SongDef>.GetNamedSilentFail(defName);
            if (manager == null || song == null)
            {
                return;
            }

            manager.ForcePlaySong(song, false);
        }
    }
}
