using System.Collections.Generic;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    public class CozyTameHistory : GameComponent
    {
        private HashSet<string> tamedSpecies = new HashSet<string>();

        public CozyTameHistory(Game game) : base() { }

        public bool EverTamed(string raceDefName)
        {
            return tamedSpecies.Contains(raceDefName);
        }

        public void RecordTamed(string raceDefName)
        {
            if (tamedSpecies.Add(raceDefName))
            {
                Log.Message($"[CozyCompanions] Mascot '{raceDefName}' first tame recorded. Wild spawns permanently blocked.");
            }
        }

        public bool ShouldBlockSpawn(string raceDefName)
        {
            return tamedSpecies.Contains(raceDefName);
        }

        public override void ExposeData()
        {
            base.ExposeData();

            List<string> tamedList = null;
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                tamedList = new List<string>(tamedSpecies);
            }

            Scribe_Collections.Look(ref tamedList, "tamedMascotSpecies", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars && tamedList != null)
            {
                tamedSpecies = new HashSet<string>(tamedList);
            }
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();

            if (Find.Maps == null) return;

            foreach (Map map in Find.Maps)
            {
                if (map == null || !map.IsPlayerHome) continue;

                foreach (Pawn animal in map.mapPawns.SpawnedColonyAnimals)
                {
                    if (animal == null || animal.Dead) continue;
                    if (CozyMascotRegistry.IsMascot(animal.def))
                    {
                        tamedSpecies.Add(animal.def.defName);
                    }
                }
            }
        }
    }
}
