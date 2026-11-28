using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidCampaignMusicUtility
    {
        private static readonly HashSet<string> WarnedSongs = new HashSet<string>();
        // AudioClip moved between Unity assemblies in 1.7. Inspect the native
        // field without adding a hard reference to the old AudioModule assembly.
        private static readonly FieldInfo SongClipField = typeof(SongDef).GetField("clip");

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
            // Music is cosmetic: a failed clip or another mod's playback patch
            // must not abort the briefing, negotiations or ending that called us.
            // Native PlaySong assumes MusicUpdate has created its audio source.
            try
            {
                MusicManagerPlay manager = Find.MusicManagerPlay;
                SongDef song = DefDatabase<SongDef>.GetNamedSilentFail(defName);
                if (manager == null || song == null) return;
                if (SongClipField == null || SongClipField.GetValue(song) == null)
                {
                    WarnOnce(defName, "Audio clip is not available.");
                    return;
                }

                manager.MusicUpdate();
                manager.ForcePlaySong(song, false);
            }
            catch (Exception exception)
            {
                WarnOnce(defName, exception.ToString());
            }
        }

        private static void WarnOnce(string defName, string reason)
        {
            if (WarnedSongs.Add(defName))
                Log.Warning("[MaidnoidAdventures] Campaign music '" + defName
                    + "' could not play; continuing the story without music. " + reason);
        }
    }
}
