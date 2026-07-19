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
    /// 제단 루트 — '부활'이 아니라 '유언장 기반 재소환(클론)'.
    /// 시체가 없어도, 간직한 인형(WB_Keepsake)과 유언장(WB_Testament)으로 그 아이를 다시 빚어낸다.
    /// </summary>
    public static class GiverAltarRitual
    {
        // 제단에서 바칠 수 있는 인형이 있는지 + 그 주인을 찾는다.
        public static bool TryGetOfferable(Map map, out Pawn master, out Thing keepsake)
        {
            master = null; keepsake = null;
            IList keepsakes = Traverse.Create(GiverResurrect.InspectorType).Field("keepsakes").GetValue() as IList;
            if (keepsakes == null) return false;

            foreach (object k in keepsakes)
            {
                if (k == null) continue;
                int masterId = Traverse.Create(k).Field("mastersID").GetValue<int>();
                Pawn m = FindPawn(masterId);
                if (m == null || m.Dead || !m.Spawned || m.Map != map) continue;
                if (m.health != null && m.Downed) continue;

                master = m;
                keepsake = k as Thing;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 역할 검증용 — 이 제단(타겟)에 대응하는 인형의 '살아있는 주인'을 찾는다.
        /// 인형이 있고 주인이 살아있으면 그 주인 반환, 아니면 null(=아무나 허용).
        /// </summary>
        public static Pawn ResolveBondedMaster(Map map)
        {
            IList keepsakes = Traverse.Create(GiverResurrect.InspectorType).Field("keepsakes").GetValue() as IList;
            if (keepsakes == null) return null;
            foreach (object k in keepsakes)
            {
                if (k == null) continue;
                int masterId = Traverse.Create(k).Field("mastersID").GetValue<int>();
                Pawn m = FindPawn(masterId);
                if (m != null && !m.Dead && m.Spawned && (map == null || m.Map == map) && m.IsColonist)
                    return m;
            }
            return null;
        }

        /// <summary>[기존 호환] 주인의 thingID로 인형을 찾아 재소환.</summary>
        public static void Perform(Building altar, Pawn master)
        {
            if (altar == null || master == null) return;

            IList keepsakes = Traverse.Create(GiverResurrect.InspectorType).Field("keepsakes").GetValue() as IList;
            object keepsakeObj = null;
            if (keepsakes != null)
            {
                foreach (object k in keepsakes)
                {
                    if (k == null) continue;
                    if (Traverse.Create(k).Field("mastersID").GetValue<int>() == master.thingIDNumber)
                    { keepsakeObj = k; break; }
                }
            }
            if (keepsakeObj == null) { Log.Warning("[GiverResurrection] 제단: 바칠 인형을 못 찾음."); return; }

            ResurrectFromKeepsake(altar, keepsakeObj, keepsakes, master);
        }

        /// <summary>
        /// [의식용] 인형을 먼저 찾고, 그 인형의 진짜 주인(mastersID)에게 재본드한다.
        /// mourner 가 누구든(자동배정이 틀려도) 올바른 주인과 다시 이어진다.
        /// 진짜 주인을 못 찾으면(최후수단/해진인형 등) mourner 에게 본드.
        /// </summary>
        // 맵에서 'LoveCalled(사랑이라 부르던 것)' 1개 찾기 — 없으면 null
        public static Thing FindLoveCalled(Map map)
        {
            if (map == null) return null;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("WB_FnR_LoveCalled");
            if (def == null) return null;
            List<Thing> list = map.listerThings.ThingsOfDef(def);
            return (list != null && list.Count > 0) ? list[0] : null;
        }

        // 의식 시작 가능 조건: 유효한 유품 인형 + LoveCalled 제물이 맵에 존재
        public static bool CanResurrectNow(Map map, Pawn mourner, out string reason)
        {
            reason = null;
            if (map == null) { reason = "WB_FnR_NoMap".Translate(); return false; }

            IList keepsakes = Traverse.Create(GiverResurrect.InspectorType).Field("keepsakes").GetValue() as IList;
            object ko; Pawn tm;
            if (!FindBestKeepsake(keepsakes, map, mourner, out ko, out tm))
            {
                reason = "WB_FnR_NoKeepsake".Translate();
                return false;
            }
            if (FindLoveCalled(map) == null)
            {
                reason = "WB_FnR_NeedLoveCalled".Translate();
                return false;
            }
            return true;
        }

        // ─────────────── 새로운 인연 (해진 인형) ───────────────

        // 맵에서 '해진 인형' 1개 찾기 — 없으면 null
        public static Thing FindWornDoll(Map map)
        {
            if (map == null) return null;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("WB_FnR_WornDoll");
            if (def == null) return null;
            List<Thing> list = map.listerThings.ThingsOfDef(def);
            return (list != null && list.Count > 0) ? list[0] : null;
        }

        // 새로운 인연 의식 시작 조건: 해진 인형이 맵에 존재
        public static bool CanNewBondNow(Map map, out string reason)
        {
            reason = null;
            if (map == null) { reason = "WB_FnR_NoMap".Translate(); return false; }
            if (FindWornDoll(map) == null) { reason = "WB_FnR_NoWornDoll".Translate(); return false; }
            return true;
        }

        // 새로운 인연 실행: 해진 인형을 소모해 임의 이름의 새 기버를 데려온다 (각별 없음)
        public static void PerformNewBondForRitual(Building altar, Pawn mourner)
        {
            if (altar == null) return;
            Map map = altar.Map;

            Thing dollThing = FindWornDoll(map);
            if (dollThing == null)
            {
                Messages.Message("WB_FnR_NoWornDoll".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            IntVec3 near = altar.Position;
            CompWornDollIdentity idComp = dollThing.TryGetComp<CompWornDollIdentity>();
            Pawn giver = (idComp != null) ? idComp.CreateInheritedGiver(mourner, map, near) : null;
            if (giver == null)
            {
                Messages.Message("WB_FnR_CreateGiverFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.LetterStack.ReceiveLetter(
                "WB_FnR_NewBondLabel".Translate(),
                "WB_FnR_NewBondDesc".Translate(giver.LabelShort),
                LetterDefOf.PositiveEvent,
                new LookTargets(giver));

            for (int i = 0; i < 5; i++)
                FleckMaker.ThrowMetaIcon(giver.Position, map, FleckDefOf.Heart);
            CameraJumper.TryJump(giver);

            if (!dollThing.Destroyed) dollThing.Destroy(DestroyMode.Vanish);
        }

        public static void PerformForRitual(Building altar, Pawn mourner)
        {
            if (altar == null) return;

            IList keepsakes = Traverse.Create(GiverResurrect.InspectorType).Field("keepsakes").GetValue() as IList;
            if (!FindBestKeepsake(keepsakes, altar.Map, mourner, out object keepsakeObj, out Pawn trueMaster))
            {
                Log.Warning("[GiverResurrection] 제단: 바칠 인형을 못 찾음.");
                Messages.Message("WB_FnR_NoKeepsake".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Pawn bondTarget = trueMaster ?? mourner;
            ResurrectFromKeepsake(altar, keepsakeObj, keepsakes, bondTarget);

            // 의식 제물 소비: '사랑이라 부르던 것' 1개 (의식 경로 전용)
            Thing love = FindLoveCalled(altar.Map);
            if (love != null)
            {
                if (love.stackCount > 1) love.SplitOff(1).Destroy(DestroyMode.Vanish);
                else love.Destroy(DestroyMode.Vanish);
            }
        }

        // 인형 기준 부활 핵심부 (Perform / PerformForRitual 공통)
        private static void ResurrectFromKeepsake(Building altar, object keepsakeObj, IList keepsakes, Pawn bondTarget)
        {
            int oldGiverId = Traverse.Create(keepsakeObj).Field("giversID").GetValue<int>();
            string nickname = Traverse.Create(keepsakeObj).Field("giversNickname").GetValue<string>();

            // 1) 유언장에서 복원 데이터
            Gender gender = Gender.Female;
            float age = 20f;
            Name giverName = null;
            object testament = FindTestament(oldGiverId);
            if (testament != null)
            {
                gender = Traverse.Create(testament).Field("giversGender").GetValue<Gender>();
                age = Traverse.Create(testament).Field("giversAgeBiologicalYearsFloat").GetValue<float>();
                giverName = Traverse.Create(testament).Field("giversName").GetValue<Name>();
            }

            // 2) 기버 재생성
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("WB_Giver");
            if (kind == null) { Log.Error("[GiverResurrection] PawnKindDef 'WB_Giver' 없음."); return; }

            // 기버는 무성(無性) 종족 — 잘못된 유언장 데이터가 와도 성별 강제 None
            if (kind.race?.race != null && !kind.race.race.hasGenders)
                gender = Gender.None;

            PawnGenerationRequest req = new PawnGenerationRequest(
                kind, Faction.OfPlayer, PawnGenerationContext.NonPlayer, -1, true)
            {
                FixedGender = gender,
                FixedBiologicalAge = age,
                FixedChronologicalAge = age,
                CanGeneratePawnRelations = false,
                ForceGenerateNewPawn = true
            };
            Pawn giver = PawnGenerator.GeneratePawn(req);
            if (giver == null) return;

            if (giverName != null) giver.Name = giverName;
            else if (!nickname.NullOrEmpty()) giver.Name = new NameSingle(nickname);

            // 2.5) 장신구 복원
            if (testament != null) TryRestoreAccessories(giver, testament);

            // 3) 소환 위치 — 시신이 제단 근처에 있으면 그 자리에서(시신이 되살아난 것처럼)
            IntVec3 corpsePos;
            bool hadCorpse = TryConsumeOldCorpse(altar.Map, oldGiverId, altar, out corpsePos);
            IntVec3 cell = (hadCorpse && corpsePos.IsValid && corpsePos.InBounds(altar.Map))
                ? corpsePos
                : CellFinder.RandomClosewalkCellNear(altar.Position, altar.Map, 2, null);
            GenSpawn.Spawn(giver, cell, altar.Map, WipeMode.VanishOrMoveAside);

            // 플레이어 콜로니 소속으로 (각별한 동물)
            if (giver.Faction != Faction.OfPlayer)
                giver.SetFaction(Faction.OfPlayer);

            // 4) 유대 재결성
            if (bondTarget != null && bondTarget.relations != null)
                bondTarget.relations.AddDirectRelation(PawnRelationDefOf.Bond, giver);

            // 5) 인형 소비 (떠오름 연출 + 하트는 behavior worker가 종료 시점에 떠오른 위치에서 처리)

            if (keepsakes != null) keepsakes.Remove(keepsakeObj);
            if (keepsakeObj is Thing kThing)
            {
                if (kThing.Spawned && kThing.Map != null)
                    FilthMaker.TryMakeFilth(kThing.PositionHeld, kThing.MapHeld, ThingDefOf.Filth_Ash, 1);
                if (!kThing.Destroyed) kThing.Destroy(DestroyMode.Vanish);
            }

            // 5.5) 옛 시체는 위 3)에서 이미 소모됨 (시신 자리에서 부활)

            // 6) 옛 죽음 기록 청소 + 재회 무드 + 컷신
            GiverResurrect.CleanupTestaments(oldGiverId);
            GiverResurrect.CleanupForceDownedIDs(oldGiverId);
            GiverResurrect.CleanupScheduledKillNotes(oldGiverId);
            GiverResurrect.GiveReunion(bondTarget, giver);
            GiverResurrect.PlayReunion(giver, bondTarget);
        }

        // ---- helpers ----

        // 제단의 맵에서 '바칠 인형'을 고른다.
        // 우선순위: mourner가 곧 그 인형의 주인 > 살아있는 콜로니스트가 주인 > 아무 인형.
        private static bool FindBestKeepsake(IList keepsakes, Map map, Pawn mourner,
                                             out object keepsakeObj, out Pawn trueMaster)
        {
            keepsakeObj = null; trueMaster = null;
            if (keepsakes == null || keepsakes.Count == 0) return false;

            object firstAny = null;
            object firstValidMaster = null;
            Pawn firstValidMasterPawn = null;

            foreach (object k in keepsakes)
            {
                if (k == null) continue;
                if (firstAny == null) firstAny = k;

                int masterId = Traverse.Create(k).Field("mastersID").GetValue<int>();
                Pawn m = FindPawn(masterId);

                // mourner 가 곧 주인이면 최우선
                if (mourner != null && masterId == mourner.thingIDNumber)
                {
                    keepsakeObj = k; trueMaster = mourner; return true;
                }
                // 살아있는 콜로니스트 주인 후보 기억
                if (firstValidMaster == null && m != null && !m.Dead && m.Spawned
                    && (map == null || m.Map == map) && m.IsColonist)
                {
                    firstValidMaster = k; firstValidMasterPawn = m;
                }
            }

            if (firstValidMaster != null)
            {
                keepsakeObj = firstValidMaster; trueMaster = firstValidMasterPawn; return true;
            }
            if (firstAny != null)
            {
                keepsakeObj = firstAny; trueMaster = null; return true; // 주인 불명 → 호출측에서 mourner로 본드
            }
            return false;
        }

        private static void TryRestoreAccessories(Pawn giver, object testament)
        {
            var t = Traverse.Create(testament);
            List<string> defs   = t.Field("lastAccessories").GetValue<List<string>>();
            List<string> stuffs = t.Field("lastAccessoriesStuff").GetValue<List<string>>();
            if (defs == null || stuffs == null) return;

            List<float> cR = t.Field("lastAccessoriesColorR").GetValue<List<float>>();
            List<float> cG = t.Field("lastAccessoriesColorG").GetValue<List<float>>();
            List<float> cB = t.Field("lastAccessoriesColorB").GetValue<List<float>>();
            List<float> cA = t.Field("lastAccessoriesColorA").GetValue<List<float>>();

            if (giver.apparel == null) giver.apparel = new Pawn_ApparelTracker(giver);

            int n = Mathf.Min(defs.Count - 1, stuffs.Count - 1);
            for (int i = 0; i <= n; i++)
            {
                try
                {
                    ThingDef apparelDef = DefDatabase<ThingDef>.GetNamed(defs[i], false);
                    if (apparelDef?.apparel == null) continue;
                    if (!giver.apparel.CanWearWithoutDroppingAnything(apparelDef)) continue;

                    ThingDef stuff = null;
                    if (apparelDef.stuffCategories != null && apparelDef.stuffCategories.Any())
                    {
                        if (stuffs[i] != null && stuffs[i] != "null")
                            stuff = DefDatabase<ThingDef>.GetNamed(stuffs[i], false);
                        if (stuff == null)
                            stuff = DefDatabase<ThingDef>.AllDefs
                                .FirstOrDefault(x => x.stuffCategories != null
                                    && x.stuffCategories.Any(y => y == apparelDef.stuffCategories[0]));
                    }

                    Apparel apparel = ThingMaker.MakeThing(apparelDef, stuff) as Apparel;
                    if (apparel == null) continue;

                    apparel.AllComps?.OfType<CompQuality>().FirstOrDefault()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);

                    if (cR != null && cG != null && cB != null && cA != null
                        && i < cR.Count && i < cG.Count && i < cB.Count && i < cA.Count
                        && apparel.GetComp<CompColorable>() != null)
                    {
                        apparel.DrawColor = new Color(cR[i], cG[i], cB[i], cA[i]);
                    }

                    giver.apparel.Wear(apparel, true, false);
                }
                catch (System.Exception ex)
                {
                    Log.Warning("[GiverResurrection] 장신구 복원 중 예외 (" + defs[i] + "): " + ex);
                }
            }
        }

        private static object FindTestament(int giverId)
        {
            IList testaments = Traverse.Create(GiverResurrect.InspectorType).Field("testaments").GetValue() as IList;
            if (testaments == null) return null;
            foreach (object t in testaments)
            {
                if (t == null) continue;
                if (Traverse.Create(t).Field("giversID").GetValue<int>() == giverId) return t;
            }
            return null;
        }

        private static Pawn FindPawn(int id)
        {
            foreach (Pawn p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)
                if (p != null && p.thingIDNumber == id) return p;
            return null;
        }

        /// <summary>
        /// 제단 재소환 시, 그 기버의 옛 시체(맵에 놓인 것 또는 무덤 안의 것)를 제거한다.
        /// 같은 기버가 '시체 + 살아있는 새 개체'로 둘이 되는 것을 막는다.
        /// </summary>
        private static bool TryConsumeOldCorpse(Map map, int giverId, Building altar, out IntVec3 pos)
        {
            pos = IntVec3.Invalid;
            if (map == null) return false;
            try
            {
                // 1) 맵에 놓인 시체 — 제단 근처 우선
                Corpse nearAltar = null, anywhere = null;
                foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).ToList())
                {
                    if (t is Corpse c && c.InnerPawn != null && c.InnerPawn.thingIDNumber == giverId)
                    {
                        anywhere = c;
                        if (altar != null && c.Position.InHorDistOf(altar.Position, 6f)) { nearAltar = c; break; }
                    }
                }
                Corpse best = nearAltar ?? anywhere;
                if (best != null)
                {
                    pos = best.Position;
                    if (!best.Destroyed) best.Destroy(DestroyMode.Vanish);
                    return true;
                }

                // 2) 무덤(관/묘) 안의 시체
                foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial).ToList())
                {
                    if (t is Building_Grave grave && grave.Corpse is Corpse gc
                        && gc.InnerPawn != null && gc.InnerPawn.thingIDNumber == giverId)
                    {
                        pos = grave.Position;
                        if (!gc.Destroyed) gc.Destroy(DestroyMode.Vanish);
                        return true;
                    }
                }
            }
            catch (System.Exception e)
            {
                Log.Warning("[GiverResurrection] 옛 시체 정리 중 예외: " + e.Message);
            }
            return false;
        }

        // 재회의 순간 — 하트 연출 (떠오름 모트는 의식 시작 때 worker가 담당)
        private static void SpawnReunionHearts(Map map, IntVec3 pos)
        {
            if (map == null || !pos.IsValid || !pos.InBounds(map)) return;
            try
            {
                for (int i = 0; i < 5; i++)
                    FleckMaker.ThrowMetaIcon(pos, map, FleckDefOf.Heart);
            }
            catch (System.Exception e)
            {
                Log.Warning("[GiverFnR] 하트 연출 실패: " + e.Message);
            }
        }
    }
}
