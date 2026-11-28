using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MechBaby
{
    // 메카별 배란 주기 시작 시각의 정본. 게임 전체에 하나만 둔다.
    //
    // 예전에는 지도 컴포넌트가 지도별로 들고 있었다. 메카가 다른 지도로 가면(중력선 착륙,
    // 원정, 임무 현장) 그 지도에는 기록이 없어 "지금 주기가 시작됐다"로 처리됐고, 그 즉시
    // 배란 구간에 들어갔다. 파괴된 메카의 기록도 지워지지 않아 저장 뒤 불러올 때
    // null 키 오류가 날 수 있었다.
    public class GameComponent_MechOvulationCycles : GameComponent
    {
        private Dictionary<Pawn, int> startTicks = new Dictionary<Pawn, int>();
        private List<Pawn> scribePawns;
        private List<int> scribeTicks;

        public GameComponent_MechOvulationCycles(Game game) { }

        public static GameComponent_MechOvulationCycles Get =>
            Current.Game?.GetComponent<GameComponent_MechOvulationCycles>();

        public bool TryGet(Pawn mech, out int startTick)
        {
            startTick = 0;
            return mech != null && startTicks.TryGetValue(mech, out startTick);
        }

        public void Set(Pawn mech, int startTick)
        {
            if (mech != null) startTicks[mech] = startTick;
        }

        public void Remove(Pawn mech)
        {
            if (mech != null) startTicks.Remove(mech);
        }

        // 옛 지도별 기록을 받아들인다. 같은 메카가 여러 지도에 남아 있었다면 가장 최근 것을 쓴다.
        public void Adopt(Pawn mech, int startTick)
        {
            if (mech == null) return;
            if (!startTicks.TryGetValue(mech, out int existing) || startTick > existing)
                startTicks[mech] = startTick;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 파괴된 폰은 참조가 null로 저장되고, 불러올 때 null 키 오류가 난다.
                // 시체 안의 죽은 메카는 소생할 수 있으므로 남긴다.
                List<Pawn> gone = null;
                foreach (Pawn mech in startTicks.Keys)
                {
                    if (mech == null || mech.Destroyed)
                        (gone ?? (gone = new List<Pawn>())).Add(mech);
                }
                if (gone != null)
                {
                    for (int i = 0; i < gone.Count; i++) startTicks.Remove(gone[i]);
                }
            }

            Scribe_Collections.Look(ref startTicks, "ovulationStartTicks",
                LookMode.Reference, LookMode.Value, ref scribePawns, ref scribeTicks);

            if (Scribe.mode == LoadSaveMode.PostLoadInit && startTicks == null)
            {
                startTicks = new Dictionary<Pawn, int>();
            }
        }
    }

    // 지도의 호환 메카를 5초(300틱)마다 훑어 배란 상태를 맞춘다. 주기 시각은
    // GameComponent_MechOvulationCycles가 들고, 이 컴포넌트는 검사와 Hediff 반영만 한다.
    public class MapComponent_MechOvulationTracker : MapComponent
    {
        private const int CheckInterval = 300;

        // 옛 세이브의 지도별 기록. 불러온 뒤 한 번 게임 컴포넌트로 옮기고 다시 저장하지 않는다.
        private Dictionary<Pawn, int> legacyStartTicks;
        private List<Pawn> scribePawns;
        private List<int> scribeTicks;

        private static GameComponent_MechOvulationCycles Cycles => GameComponent_MechOvulationCycles.Get;

        private void MigrateLegacy()
        {
            if (legacyStartTicks == null) return;
            GameComponent_MechOvulationCycles cycles = Cycles;
            if (cycles == null) return;

            foreach (KeyValuePair<Pawn, int> pair in legacyStartTicks)
            {
                cycles.Adopt(pair.Key, pair.Value);
            }
            legacyStartTicks = null;
        }

        public MapComponent_MechOvulationTracker(Map map) : base(map) { }

        // 자궁 적출 시 호출 — 추적 정보 삭제
        public void BeginNewCycle(Pawn mech)
        {
            if (mech != null)
            {
                MigrateLegacy();
                Cycles?.Set(mech, Find.TickManager.TicksGame + GetCycleTicks(mech));
            }
        }

        public void ForgetMech(Pawn mech)
        {
            MigrateLegacy();
            Cycles?.Remove(mech);
        }

        // 자궁 이식 시 호출 — 지금부터 한 주기 시작 (즉시 배란 X)
        public void RegisterFreshInstall(Pawn mech)
        {
            BeginNewCycle(mech);
        }

        // 개발자 기즈모에서 호출 — 주기를 지금으로 당겨 배란 창을 연다.
        //
        // Hediff 를 직접 붙이지 않는 이유: 이 추적기가 배란 상태의 정본이고, 자기 주기와
        // 어긋나는 Hediff 는 다음 검사(5초)에서 걷어낸다. 시작 시각만 옮기면 추적기가
        // 스스로 Hediff 를 붙이므로 정본이 한 군데로 유지된다.
        public void ForceOvulationNow(Pawn mech)
        {
            if (mech == null) return;
            MigrateLegacy();
            Cycles?.Set(mech, Find.TickManager.TicksGame);
        }

        private static int GetCycleTicks(Pawn mech)
        {
            CompProperties_CanGestate ext = mech?.def?.GetModExtension<CompProperties_CanGestate>();
            WombTierExtension wombExt = MechBabyJobUtility.GetWombTierExtension(mech);
            float cycleDays = wombExt?.ovulationCycleDays ?? ext?.ovulationCycleDays ?? 24f;
            return (int)(cycleDays * 60000f);
        }

        public override void MapComponentTick()
        {
            if (Find.TickManager.TicksGame % CheckInterval != 0) return;

            MigrateLegacy();
            GameComponent_MechOvulationCycles cycles = Cycles;
            if (cycles == null) return;

            int now = Find.TickManager.TicksGame;
            HediffDef ovulationDef = MechBabyDefOf.MechBaby_Ovulation;

            // 배란 주기를 껐다면 주기를 돌리지 않는다.
            // 이미 붙어 있던 배란 hediff 는 아래 정리 구간이 자연히 걷어내도록 두지 않고
            // 여기서 직접 제거한다. 켜고 끄기를 오가도 상태가 남지 않아야 한다.
            if (!MechBabyMod.OvulationCycleOn)
            {
                RemoveAllOvulation(ovulationDef);
                return;
            }
            HediffDef pregnantDef = MechBabyDefOf.MechBaby_Gestation;

            foreach (Pawn mech in map.mapPawns.AllPawnsSpawned)
            {
                CompProperties_CanGestate ext = mech.def.GetModExtension<CompProperties_CanGestate>();
                if (ext == null) continue;
                if (mech.Dead || mech.health == null) continue;

                // 인공 자궁이 이식돼 있어야만 배란 진행 (3종 중 하나라도)
                if (!MechBabyValidator.HasWomb(mech))
                {
                    // 자궁 없는데 배란 hediff 남아있으면 제거
                    Hediff stale = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (stale != null) mech.health.RemoveHediff(stale);
                    continue;
                }

                // 자궁 티어별 주기/윈도우 우선 적용
                WombTierExtension wombExt = MechBabyJobUtility.GetWombTierExtension(mech);
                float cycleDays = wombExt?.ovulationCycleDays ?? ext.ovulationCycleDays;
                float windowDays = wombExt?.ovulationWindowDays ?? ext.ovulationWindowDays;

                // 임신 중 또는 출산 준비 중이면 배란 무시
                HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
                bool isPregnant = mech.health.hediffSet.HasHediff(pregnantDef)
                    || (readyDef != null && mech.health.hediffSet.HasHediff(readyDef));
                if (isPregnant)
                {
                    Hediff ovu = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (ovu != null) mech.health.RemoveHediff(ovu);
                    continue;
                }

                // 마지막 배란 정보
                if (!cycles.TryGet(mech, out int lastTick))
                {
                    lastTick = now;
                    cycles.Set(mech, lastTick);
                }

                int cycleTicks = (int)(cycleDays * 60000f);
                int windowTicks = (int)(windowDays * 60000f);
                int elapsed = now - lastTick;

                if (elapsed < 0)
                {
                    Hediff pendingOvulation = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (pendingOvulation != null) mech.health.RemoveHediff(pendingOvulation);
                    continue;
                }

                // 주기 완료 → 새 배란 시작
                if (elapsed >= cycleTicks)
                {
                    cycles.Set(mech, now);
                    elapsed = 0;
                }

                bool isOvulating = elapsed < windowTicks;
                bool hasOvulationHediff = mech.health.hediffSet.HasHediff(ovulationDef);

                if (isOvulating && !hasOvulationHediff)
                {
                    // 복부에 부착 (자궁과 같은 위치)
                    BodyPartRecord abdomen = MechBaby.JobDriver_InstallWomb.FindGestationSite(mech);
                    Hediff h = HediffMaker.MakeHediff(ovulationDef, mech, abdomen);
                    mech.health.AddHediff(h);

                    // 메카나이터에게 알림
                    Pawn overseer = mech.GetOverseer();
                    if (overseer != null && overseer.IsColonistPlayerControlled)
                    {
                        Messages.Message(
                            "MechBaby_OvulationStarted".Translate(mech.LabelShort),
                            mech, MessageTypeDefOf.NeutralEvent);
                    }
                }
                else if (!isOvulating && hasOvulationHediff)
                {
                    // 추적기상 윈도우 밖이면 hediff 제거 (외부 부여라도 추적기 우선)
                    Hediff h = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (h != null) mech.health.RemoveHediff(h);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            // 옛 세이브에서만 읽는다. 저장할 때는 쓰지 않으므로 다음 저장부터 이 키는 사라진다.
            if (Scribe.mode != LoadSaveMode.Saving)
            {
                Scribe_Collections.Look(ref legacyStartTicks, "lastOvulationStartTick",
                    LookMode.Reference, LookMode.Value, ref scribePawns, ref scribeTicks);
            }
        }

        // 설정을 끈 뒤 남아 있는 배란 hediff 를 전부 제거한다.
        private void RemoveAllOvulation(HediffDef ovulationDef)
        {
            if (ovulationDef == null || map?.mapPawns == null)
            {
                return;
            }

            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToList())
            {
                Hediff hediff =
                    pawn?.health?.hediffSet?.GetFirstHediffOfDef(ovulationDef);
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
