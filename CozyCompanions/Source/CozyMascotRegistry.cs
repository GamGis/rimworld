using System.Collections.Generic;
using System.Linq;
using System.Text;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    public static class CozyMascotRegistry
    {
        public class MascotInfo
        {
            public string defName;
            public int bit;
            public string nameKey;
            public string arrivalLabelKey;
            public string arrivalMsgKey;
            public int releaseYear;
            public int releaseMonth;

            public MascotInfo(string defName, int bit, string nameKey,
                int releaseYear, int releaseMonth,
                string arrivalLabelKey, string arrivalMsgKey)
            {
                this.defName = defName;
                this.bit = bit;
                this.nameKey = nameKey;
                this.releaseYear = releaseYear;
                this.releaseMonth = releaseMonth;
                this.arrivalLabelKey = arrivalLabelKey;
                this.arrivalMsgKey = arrivalMsgKey;
            }

            public string DisplayName => nameKey.Translate().RawText;
            public string ArrivalLabel => arrivalLabelKey.Translate();
            public string ArrivalMessage => arrivalMsgKey.Translate();

            public long GetAgeTicks()
            {
                System.DateTime now = System.DateTime.Now;
                System.DateTime releaseDate = new System.DateTime(releaseYear, releaseMonth, 1);
                System.TimeSpan elapsed = now - releaseDate;
                double realAgeYears = elapsed.TotalDays / 365.25;
                return (long)(realAgeYears * GenDate.TicksPerYear);
            }
        }

        public static readonly List<MascotInfo> Mascots = new List<MascotInfo>
        {
            new MascotInfo("Dororong", 1 << 0, "Cozy_Name_Dororong", 2022, 11,
                "Cozy_Arrival_Label_Dororong", "Cozy_Arrival_Msg_Dororong"),
            new MascotInfo("Speaki",   1 << 1, "Cozy_Name_Speaki",   2023, 9,
                "Cozy_Arrival_Label_Speaki",   "Cozy_Arrival_Msg_Speaki"),
            new MascotInfo("Giengi",   1 << 2, "Cozy_Name_Giengi",   2025, 12,
                "Cozy_Arrival_Label_Giengi",   "Cozy_Arrival_Msg_Giengi"),
            new MascotInfo("Anima",    1 << 3, "Cozy_Name_Anima",    2025, 4,
                "Cozy_Arrival_Label_Anima",    "Cozy_Arrival_Msg_Anima"),
            new MascotInfo("Irem",     1 << 4, "Cozy_Name_Irem",     2022, 12,
                "Cozy_Arrival_Label_Irem",     "Cozy_Arrival_Msg_Irem"),
            new MascotInfo("Yuridori", 1 << 5, "Cozy_Name_Yuridori", 2017, 4,
                "Cozy_Arrival_Label_Yuridori", "Cozy_Arrival_Msg_Yuridori"),
            new MascotInfo("Beumdori", 1 << 6, "Cozy_Name_Beumdori", 2025, 6,
                "Cozy_Arrival_Label_Beumdori", "Cozy_Arrival_Msg_Beumdori"),
            new MascotInfo("Karyl",    1 << 7, "Cozy_Name_Karyl",    2018, 2,
                "Cozy_Arrival_Label_Karyl",    "Cozy_Arrival_Msg_Karyl"),
            new MascotInfo("Crepe",    1 << 8, "Cozy_Name_Crepe",    2024, 5,
                "Cozy_Arrival_Label_Crepe",    "Cozy_Arrival_Msg_Crepe"),
            new MascotInfo("Butter",   1 << 9, "Cozy_Name_Butter",   2021, 9,
                "Cozy_Arrival_Label_Butter",   "Cozy_Arrival_Msg_Butter"),
            new MascotInfo("Ggugga",   1 << 10, "Cozy_Name_Ggugga",  2026, 1,
                "Cozy_Arrival_Label_Ggugga",   "Cozy_Arrival_Msg_Ggugga"),
            new MascotInfo("Bangboo",  1 << 11, "Cozy_Name_Bangboo", 2024, 7,
                "Cozy_Arrival_Label_Bangboo",  "Cozy_Arrival_Msg_Bangboo"),
            new MascotInfo("Phoebechubby", 1 << 12, "Cozy_Name_Phoebechubby", 2024, 5,
                "Cozy_Arrival_Label_Phoebechubby", "Cozy_Arrival_Msg_Phoebechubby"),
            new MascotInfo("Nonno", 1 << 13, "Cozy_Name_Nonno", 2024, 5,
                "Cozy_Arrival_Label_Nonno", "Cozy_Arrival_Msg_Nonno"),
        };

        private static readonly Dictionary<string, MascotInfo> byDefName
            = Mascots.ToDictionary(m => m.defName);

        public static MascotInfo GetInfo(string defName)
        {
            if (defName == null) return null;
            MascotInfo info;
            byDefName.TryGetValue(defName, out info);
            return info;
        }

        private static readonly HashSet<string> MascotDefNames
            = new HashSet<string>(Mascots.Select(m => m.defName));

        public static bool IsMascot(PawnKindDef kind)
        {
            if (kind == null || kind.race == null) return false;
            return MascotDefNames.Contains(kind.race.defName);
        }

        public static bool IsMascot(ThingDef race)
        {
            if (race == null) return false;
            return MascotDefNames.Contains(race.defName);
        }

        public static bool MascotExistsOnMap(Map map, string raceDefName)
        {
            if (map == null) return false;
            // Incident arrivals are wild until tamed, so SpawnedColonyAnimals
            // would miss them and allow the same mascot to arrive repeatedly.
            IReadOnlyList<Pawn> spawnedPawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < spawnedPawns.Count; i++)
            {
                Pawn animal = spawnedPawns[i];
                if (animal != null && !animal.Dead && animal.def.defName == raceDefName)
                    return true;
            }
            return false;
        }

        private struct MaskCacheEntry
        {
            public int tick;
            public int mask;
        }

        // 맵별 마스코트 마스크 캐시 — 정착민마다 동물 목록을 재스캔하지 않는다.
        // SpawnedColonyAnimals는 접근할 때마다 목록을 새로 만들기 때문에 짧은 캐시로 충분한 이득이 있다.
        private static readonly Dictionary<int, MaskCacheEntry> maskCache
            = new Dictionary<int, MaskCacheEntry>();

        private const int MaskCacheStaleTicks = 250;

        public static int GetMascotMaskOnMap(Map map)
        {
            if (map == null) return 0;

            int now = Find.TickManager.TicksGame;
            MaskCacheEntry entry;
            // now < entry.tick은 다른 세이브에서 남은 항목이므로 무효 처리
            if (maskCache.TryGetValue(map.uniqueID, out entry)
                && now >= entry.tick && now - entry.tick < MaskCacheStaleTicks)
            {
                return entry.mask;
            }

            int mask = 0;
            List<Pawn> colonyAnimals = map.mapPawns.SpawnedColonyAnimals;
            for (int i = 0; i < colonyAnimals.Count; i++)
            {
                Pawn animal = colonyAnimals[i];
                if (animal == null || animal.Dead || animal.Downed) continue;
                MascotInfo info;
                if (byDefName.TryGetValue(animal.def.defName, out info))
                {
                    mask |= info.bit;
                }
            }

            maskCache[map.uniqueID] = new MaskCacheEntry { tick = now, mask = mask };
            return mask;
        }

        public static int CountInMask(int mask)
        {
            int count = 0;
            while (mask != 0)
            {
                count += mask & 1;
                mask >>= 1;
            }
            return count;
        }

        public static string FormatMascotNames(int mask)
        {
            StringBuilder sb = new StringBuilder();
            bool first = true;
            for (int i = 0; i < Mascots.Count; i++)
            {
                MascotInfo m = Mascots[i];
                if ((mask & m.bit) == 0) continue;
                if (!first) sb.Append(", ");
                sb.Append(m.DisplayName);
                first = false;
            }
            return sb.ToString();
        }

        public static bool ShouldBlockSpawnOnMap(PawnKindDef kind, Map map)
        {
            if (!IsMascot(kind)) return false;
            return MascotExistsOnMap(map, kind.race.defName);
        }

        public static bool ShouldBlockForAnyPlayerMap(PawnKindDef kind)
        {
            if (!IsMascot(kind)) return false;
            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                Map m = maps[i];
                if (m != null && m.IsPlayerHome && MascotExistsOnMap(m, kind.race.defName))
                    return true;
            }
            return false;
        }
    }
}
