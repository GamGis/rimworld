using System.Collections.Generic;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버 전용 침대.
    /// - 기버가 충분히 자면(누적 수면) 침대당 1회 '흔적을 남겼다' 메시지 + 각인.
    /// - 각인된 뒤로는, 기버가 이 침대에서 잘 때마다 침대 옆에 딸기가 천천히 모인다
    ///   (하루 3개씩, 최대 5개까지. 먹어서 줄면 다시 채워짐).
    /// 모든 상태는 세이브에 저장된다.
    /// </summary>
    public class Building_GiverBed : Building_Bed
    {
        private bool imprinted = false;
        private int sleptTicks = 0;
        private float berryProgress = 0f;

        // 이 침대에서 실제 수면이 약 4시간(게임내) 누적되면 각인
        private const int ImprintThreshold = 10000;

        // 딸기: 각인된 침대에서 기버가 자는 시간이 누적되면, 한 번에 모아서 내놓는다 (곤충소녀식)
        private const int BerryIntervalTicks = 180000; // 누적 수면 약 3일마다
        private const int BerryBatch = 15;             // 한 번에 15개

        private static ThingDef berryDefCached;
        private static ThingDef BerryDef => berryDefCached ?? (berryDefCached = ThingDef.Named("RawBerries"));

        public bool Imprinted => imprinted;

        /// <summary>기버가 이 침대에서 자는 동안 호출(수면 틱 누적).</summary>
        public void NotifyGiverSleeping(Pawn giver, int ticks)
        {
            if (!imprinted)
            {
                sleptTicks += ticks;
                if (sleptTicks >= ImprintThreshold)
                    DoImprint();
                return; // 각인 전엔 딸기 없음
            }

            // 각인 후: 딸기 누적 → 일정량 모이면 한 번에 방출
            AccumulateBerries(ticks);
        }

        private void DoImprint()
        {
            imprinted = true;
            Messages.Message(
                "WB_FnR_GiverBedImprinted".Translate(),
                new LookTargets(this),
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        private void AccumulateBerries(int ticks)
        {
            if (Map == null) return;

            berryProgress += ticks;
            if (berryProgress < BerryIntervalTicks) return;

            berryProgress -= BerryIntervalTicks;
            DumpBerries(BerryBatch);
        }

        private void DumpBerries(int count)
        {
            Thing berry = ThingMaker.MakeThing(BerryDef);
            berry.stackCount = count;
            GenPlace.TryPlaceThing(berry, Position, Map, ThingPlaceMode.Near);

            Messages.Message(
                "WB_FnR_GiverBedBerries".Translate(count),
                new LookTargets(this),
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref imprinted, "WB_giverBedImprinted", false);
            Scribe_Values.Look(ref sleptTicks, "WB_giverBedSleptTicks", 0);
            Scribe_Values.Look(ref berryProgress, "WB_giverBedBerryProgress", 0f);
        }
    }
}
