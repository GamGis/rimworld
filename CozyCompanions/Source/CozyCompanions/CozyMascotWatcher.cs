using System.Collections.Generic;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    /// <summary>
    /// 야생 마스코트가 맵에 나타나면 Letter를 띄워주는 MapComponent.
    /// </summary>
    public class CozyMascotWatcher : MapComponent
    {
        private HashSet<string> notifiedOnThisMap = new HashSet<string>();

        public CozyMascotWatcher(Map map) : base(map) { }

        public override void MapComponentTick()
        {
            base.MapComponentTick();

            if (Find.TickManager.TicksGame % 250 != 0) return;

            IReadOnlyList<Pawn> allAnimals = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < allAnimals.Count; i++)
            {
                Pawn animal = allAnimals[i];
                if (animal == null || animal.Dead || animal.def == null) continue;
                if (animal.Faction != null) continue;

                CozyMascotRegistry.MascotInfo info = CozyMascotRegistry.GetInfo(animal.def.defName);
                if (info == null) continue;

                if (notifiedOnThisMap.Contains(info.defName)) continue;

                notifiedOnThisMap.Add(info.defName);

                // 번역된 Letter 발송
                Find.LetterStack.ReceiveLetter(
                    info.ArrivalLabel,
                    info.ArrivalMessage,
                    LetterDefOf.PositiveEvent,
                    new LookTargets(animal)
                );

                Log.Message($"[CozyCompanions] Wild mascot '{info.defName}' arrival notification sent. Map: {map.uniqueID}");
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();

            List<string> notifiedList = null;
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                notifiedList = new List<string>(notifiedOnThisMap);
            }

            Scribe_Collections.Look(ref notifiedList, "notifiedMascots", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars && notifiedList != null)
            {
                notifiedOnThisMap = new HashSet<string>(notifiedList);
            }
        }
    }
}
