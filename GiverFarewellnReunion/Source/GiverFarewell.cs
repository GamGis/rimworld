using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 작별(Farewell) 시스템.
    /// 기버 모드의 유언장/유품 인형 생성이 1.6에서 동작하지 않아, 우리가 직접 구현한다.
    /// 각별(Bond)했던 기버가 죽으면 — 죽기 직전 그 아이의 데이터를 포착해
    /// 유언장(WB_Testament)과 유품 인형(WB_Keepsake)을 만들어 주인에게 남긴다.
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "Kill")]
    public static class Patch_GiverFarewell
    {
        private static void Prefix(Pawn __instance)
        {
            try { GiverFarewell.OnGiverDying(__instance); }
            catch (Exception e) { Log.Warning("[GiverFnR] 작별 처리 중 예외: " + e); }
        }
    }

    public static class GiverFarewell
    {
        public static void OnGiverDying(Pawn giver)
        {
            if (giver == null || giver.Dead) return;
            if (giver.def == null || giver.def.defName != "WB_Giver") return;       // 기버만
            if (giver.relations == null) return;

            // 각별(Bond)한 살아있는 주인 찾기
            Pawn master = null;
            foreach (DirectPawnRelation rel in giver.relations.DirectRelations)
            {
                if (rel?.def == PawnRelationDefOf.Bond && rel.otherPawn != null
                    && rel.otherPawn.IsColonist && !rel.otherPawn.Dead)
                {
                    master = rel.otherPawn;
                    break;
                }
            }
            if (master == null) return; // 각별이 아니면 작별 없음 (유품 안 남김)

            Type inspector = GiverResurrect.InspectorType;
            if (inspector == null) return;
            IList keepsakes  = Traverse.Create(inspector).Field("keepsakes").GetValue() as IList;
            IList testaments = Traverse.Create(inspector).Field("testaments").GetValue() as IList;
            if (keepsakes == null || testaments == null) return;

            int giverId = giver.thingIDNumber;

            // 이미 이 기버의 유언장이 있으면 중복 생성 방지
            foreach (object t in testaments)
            {
                if (t == null) continue;
                if (Traverse.Create(t).Field("giversID").GetValue<int>() == giverId) return;
            }

            // 장신구(마지막 모습) 포착
            var defs   = new List<string>();
            var stuffs = new List<string>();
            var cR = new List<float>(); var cG = new List<float>();
            var cB = new List<float>(); var cA = new List<float>();
            if (giver.apparel?.WornApparel != null)
            {
                foreach (Apparel ap in giver.apparel.WornApparel)
                {
                    if (ap?.def == null) continue;
                    defs.Add(ap.def.defName);
                    stuffs.Add(ap.Stuff?.defName ?? "null");
                    Color c = ap.DrawColor;
                    cR.Add(c.r); cG.Add(c.g); cB.Add(c.b); cA.Add(c.a);
                }
            }

            // 1) 유언장 생성
            Type testType = AccessTools.TypeByName("seekiworks_GiverTheColonyHelper.WB_Testament");
            if (testType == null) return;
            object testament = Activator.CreateInstance(testType);
            var tt = Traverse.Create(testament);
            tt.Field("tickOfDeath").SetValue(Find.TickManager.TicksGame);
            tt.Field("masterID").SetValue(master.thingIDNumber);
            tt.Field("giversID").SetValue(giverId);
            tt.Field("giversName").SetValue(giver.Name);
            tt.Field("giversGender").SetValue(giver.gender);
            tt.Field("giversAgeBiologicalYearsFloat").SetValue(giver.ageTracker?.AgeBiologicalYearsFloat ?? 20f);
            tt.Field("giversAgeChronologicalYearsFloat").SetValue(giver.ageTracker?.AgeChronologicalYearsFloat ?? 20f);
            tt.Field("lastAccessories").SetValue(defs);
            tt.Field("lastAccessoriesStuff").SetValue(stuffs);
            tt.Field("lastAccessoriesColorR").SetValue(cR);
            tt.Field("lastAccessoriesColorG").SetValue(cG);
            tt.Field("lastAccessoriesColorB").SetValue(cB);
            tt.Field("lastAccessoriesColorA").SetValue(cA);
            testaments.Add(testament);

            // 2) 유품 인형 생성
            string nickname = giver.Name?.ToStringShort ?? "기버";
            ThingDef dollDef = DefDatabase<ThingDef>.GetNamedSilentFail("WB_Giver_Doll");
            if (dollDef != null)
            {
                Thing doll = ThingMaker.MakeThing(dollDef);
                var dt = Traverse.Create(doll);
                dt.Field("mastersID").SetValue(master.thingIDNumber);
                dt.Field("giversID").SetValue(giverId);
                dt.Field("giversNickname").SetValue(nickname);
                dt.Field("makedTick").SetValue(Find.TickManager.TicksGame);
                // WB_Keepsake.PostMake 가 자기를 keepsakes 에 이미 등록하므로 중복 방지
                if (!keepsakes.Contains(doll)) keepsakes.Add(doll);

                // 죽는 자리 근처에 인형을 남긴다
                Map map = giver.MapHeld;
                IntVec3 pos = giver.PositionHeld;
                if (map != null && pos.IsValid)
                    GenPlace.TryPlaceThing(doll, pos, map, ThingPlaceMode.Near);
                else if (master.Spawned)
                    GenPlace.TryPlaceThing(doll, master.Position, master.Map, ThingPlaceMode.Near);
            }

            // 작별 알림
            Messages.Message(
                "WB_FnR_FarewellKeepsake".Translate(master.LabelShort, nickname),
                master.Spawned ? new LookTargets(master) : null,
                MessageTypeDefOf.PawnDeath,
                false);
        }
    }
}
