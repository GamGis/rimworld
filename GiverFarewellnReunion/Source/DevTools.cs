using System;
using System.Collections;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 개발자 모드 전용 도구.
    /// "고요한 밤" 이벤트를 기다리지 않고, 선택한 정착민을 주인으로 하는
    /// 테스트용 유품 인형(WB_Giver_Doll = WB_Keepsake) + 유언장(WB_Testament)을 즉석 생성한다.
    /// 의식/혈청 부활을 반복 테스트하기 위한 용도.
    /// </summary>
    public static class DevTools
    {
        [DebugAction("GiverFnR", "테스트 유품 인형 생성 (주인 선택)",
            actionType = DebugActionType.ToolMapForPawns,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void MakeTestKeepsake(Pawn master)
        {
            if (master == null) return;

            Type inspector = GiverResurrect.InspectorType;
            if (inspector == null) { Log.Error("[GiverFnR] WB_Inspector 타입을 못 찾음."); return; }

            IList keepsakes  = Traverse.Create(inspector).Field("keepsakes").GetValue() as IList;
            IList testaments = Traverse.Create(inspector).Field("testaments").GetValue() as IList;
            if (keepsakes == null || testaments == null)
            {
                Log.Error("[GiverFnR] keepsakes/testaments 리스트를 못 찾음.");
                return;
            }

            // 충돌 안 나게 음수 ID 부여
            int giverId = -900000 - Rand.Range(0, 90000);
            string nickname = "차차";

            // 1) 유언장 생성
            Type testType = AccessTools.TypeByName("seekiworks_GiverTheColonyHelper.WB_Testament");
            if (testType == null) { Log.Error("[GiverFnR] WB_Testament 타입을 못 찾음."); return; }
            object testament = Activator.CreateInstance(testType);
            var tt = Traverse.Create(testament);
            tt.Field("tickOfDeath").SetValue(Find.TickManager.TicksGame);
            tt.Field("masterID").SetValue(master.thingIDNumber);
            tt.Field("giversID").SetValue(giverId);
            tt.Field("giversGender").SetValue(Gender.None);
            tt.Field("giversAgeBiologicalYearsFloat").SetValue(18f);
            tt.Field("giversAgeChronologicalYearsFloat").SetValue(18f);
            tt.Field("giversName").SetValue(new NameSingle(nickname));
            testaments.Add(testament);

            // 2) 유품 인형 생성
            ThingDef dollDef = ThingDef.Named("WB_Giver_Doll");
            Thing doll = ThingMaker.MakeThing(dollDef);
            var dt = Traverse.Create(doll);
            dt.Field("mastersID").SetValue(master.thingIDNumber);
            dt.Field("giversID").SetValue(giverId);
            dt.Field("giversNickname").SetValue(nickname);
            dt.Field("makedTick").SetValue(Find.TickManager.TicksGame);
            if (!keepsakes.Contains(doll)) keepsakes.Add(doll); // PostMake 중복 방지

            // 3) 주인 옆에 배치
            GenPlace.TryPlaceThing(doll, master.Position, master.Map, ThingPlaceMode.Near);

            Messages.Message($"{master.LabelShort}의 테스트 유품 인형 생성 완료. (의식/혈청으로 부활 테스트 가능)",
                new LookTargets(master), MessageTypeDefOf.NeutralEvent, false);
        }

        [DebugAction("GiverFnR", "진짜 유언장으로 유품 인형 생성 (주인 선택)",
            actionType = DebugActionType.ToolMapForPawns,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void MakeRealKeepsake(Pawn master)
        {
            if (master == null) return;

            Type inspector = GiverResurrect.InspectorType;
            if (inspector == null) { Log.Error("[GiverFnR] WB_Inspector 타입을 못 찾음."); return; }

            IList keepsakes  = Traverse.Create(inspector).Field("keepsakes").GetValue() as IList;
            IList testaments = Traverse.Create(inspector).Field("testaments").GetValue() as IList;
            if (keepsakes == null || testaments == null)
            {
                Log.Error("[GiverFnR] keepsakes/testaments 리스트를 못 찾음.");
                return;
            }

            // 이 주인(masterID)의 유언장 중 가장 오래된 것(=진짜 죽음 기록) 선택
            object chosen = null;
            int oldestTick = int.MaxValue;
            int total = 0;
            object anyOldest = null;
            int anyOldestTick = int.MaxValue;
            foreach (object t in testaments)
            {
                if (t == null) continue;
                total++;
                var tv = Traverse.Create(t);
                int tick = tv.Field("tickOfDeath").GetValue<int>();
                int mid = tv.Field("masterID").GetValue<int>();

                if (tick < anyOldestTick) { anyOldestTick = tick; anyOldest = t; }

                if (mid != master.thingIDNumber) continue;
                if (tick < oldestTick) { oldestTick = tick; chosen = t; }
            }

            Log.Message($"[GiverFnR] 세이브 내 유언장 총 {total}개. {master.LabelShort}(ID {master.thingIDNumber}) 매칭: {(chosen != null ? "있음" : "없음")}");

            // 주인 매칭이 없으면, 존재하는 아무 유언장(가장 오래된 것)으로 폴백
            bool fallback = false;
            if (chosen == null && anyOldest != null)
            {
                chosen = anyOldest; fallback = true;
            }

            if (chosen == null)
            {
                Messages.Message($"세이브에 유언장이 하나도 없습니다. (각별한 기버가 죽으면서 Bond 관계가 있어야 생성됨)",
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            var tt = Traverse.Create(chosen);
            int giverId = tt.Field("giversID").GetValue<int>();
            Name giverName = tt.Field("giversName").GetValue<Name>();
            string nickname = giverName != null ? giverName.ToStringShort : "기버";

            ThingDef dollDef = ThingDef.Named("WB_Giver_Doll");
            Thing doll = ThingMaker.MakeThing(dollDef);
            var dt = Traverse.Create(doll);
            dt.Field("mastersID").SetValue(master.thingIDNumber);
            dt.Field("giversID").SetValue(giverId);
            dt.Field("giversNickname").SetValue(nickname);
            dt.Field("makedTick").SetValue(Find.TickManager.TicksGame);
            if (!keepsakes.Contains(doll)) keepsakes.Add(doll); // PostMake 중복 방지

            GenPlace.TryPlaceThing(doll, master.Position, master.Map, ThingPlaceMode.Near);

            string note = fallback ? " (주인 매칭 유언장이 없어 가장 오래된 유언장 사용)" : "";
            Messages.Message($"{master.LabelShort}의 유품 인형({nickname}) 생성 완료.{note}",
                new LookTargets(master), MessageTypeDefOf.NeutralEvent, false);
        }

        [DebugAction("GiverFnR", "유언장 전체 목록 출력 (로그)",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DumpTestaments()
        {
            Type inspector = GiverResurrect.InspectorType;
            IList testaments = Traverse.Create(inspector).Field("testaments").GetValue() as IList;
            IList keepsakes  = Traverse.Create(inspector).Field("keepsakes").GetValue() as IList;

            int tc = testaments?.Count ?? -1;
            int kc = keepsakes?.Count ?? -1;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[GiverFnR] 유언장 {tc}개 / 인형 {kc}개");

            if (testaments != null)
            {
                int i = 0;
                foreach (object t in testaments)
                {
                    if (t == null) continue;
                    var tv = Traverse.Create(t);
                    int gid = tv.Field("giversID").GetValue<int>();
                    int mid = tv.Field("masterID").GetValue<int>();
                    int tick = tv.Field("tickOfDeath").GetValue<int>();
                    Name nm2 = tv.Field("giversName").GetValue<Name>();
                    Gender g = tv.Field("giversGender").GetValue<Gender>();
                    float age = tv.Field("giversAgeBiologicalYearsFloat").GetValue<float>();
                    sb.AppendLine($"  [{i++}] giverID={gid} masterID={mid} 이름={nm2?.ToStringShort} 성별={g} 나이={age:0.0} 죽은틱={tick}");
                }
            }
            Log.Message(sb.ToString());
            Messages.Message($"유언장 {tc}개 / 인형 {kc}개 — 자세한 건 개발자 로그(`) 확인", MessageTypeDefOf.NeutralEvent, false);
        }
    }
}
