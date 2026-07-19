using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 재회 의식 진행 워커.
    /// 의식 시작 시 추억의 음악(WB_SepiaTonedMemories)을 깔고, 유품 인형이 의식 내내 천천히 떠오른다.
    /// 의식이 끝나면 떠오르던 인형을 거두고(소멸), 부활은 RitualOutcomeEffectWorker가 처리한다.
    /// </summary>
    public class RitualBehaviorWorker_GiverReunion : RitualBehaviorWorker
    {
        private Mote risingMote;
        private bool effectsStarted;

        public RitualBehaviorWorker_GiverReunion() { }
        public RitualBehaviorWorker_GiverReunion(RitualBehaviorDef def) : base(def) { }

        // 의식 시작 게이트 — 유품 인형 + '사랑이라 부르던 것'이 둘 다 있어야만 시작 가능
        // 의식 시작 게이트 — 유품 인형 + '사랑이라 부르던 것'이 둘 다 있어야만 시작 가능.
        // null 반환 = 시작 가능 / 문자열 반환 = 막힌 이유(플레이어에게 표시됨).
        public override string CanStartRitualNow(TargetInfo target, Precept_Ritual ritual,
                                                 Pawn selectedPawn = null,
                                                 Dictionary<string, Pawn> forcedForRole = null)
        {
            string baseReason = base.CanStartRitualNow(target, ritual, selectedPawn, forcedForRole);
            if (baseReason != null) return baseReason;
            return GetGateReason(target.Map, selectedPawn);
        }

        // 의식별 시작 조건. null = 시작 가능 / 문자열 = 막힌 이유.
        // 재회 의식: 유품 인형 + '사랑이라 부르던 것'. (서브클래스에서 교체)
        protected virtual string GetGateReason(Map map, Pawn selectedPawn)
        {
            string reason;
            if (!GiverAltarRitual.CanResurrectNow(map, selectedPawn, out reason))
                return reason;
            return null;
        }

        protected override void PostExecute(TargetInfo target, Pawn organizer, Precept_Ritual ritual,
                                            RitualObligation obligation, RitualRoleAssignments assignments)
        {
            Log.Message("[GiverFnR] PostExecute 진입 (worker=" + GetType().Name + ")");
            base.PostExecute(target, organizer, ritual, obligation, assignments);
            // 연출(음악·인형)은 주인이 제단에 도착했을 때 Tick에서 시작한다.
            effectsStarted = false;
        }

        public override void Tick(LordJob_Ritual ritual)
        {
            base.Tick(ritual);
            if (ritual == null) return;

            TargetInfo target = ritual.selectedTarget;
            if (!target.IsValid) return;

            // 주인(mourner)이 제단 앞 자리에 도착했는지 — 듀티의 'Arrived' 태그(폴백: 제단 인접)
            Pawn master = ritual.PawnWithRole("mourner");
            if (master == null || !master.Spawned) return;
            if (master.Map != target.Map) return;

            bool arrived = ritual.PawnTagSet(master, "Arrived");
            if (!arrived)
            {
                arrived = (target.HasThing && target.Thing != null)
                    ? master.Position.AdjacentTo8WayOrInside(target.Thing)
                    : master.Position.AdjacentTo8WayOrInside(target.Cell);
            }
            if (!arrived) return;

            // 주인이 제단을 바라보도록 강제 (매 틱 유지, 제단 방향 동적 계산 → 회전에도 강건)
            var duty = master.mindState?.duty;
            if (duty != null)
            {
                Vector3 dir = target.CenterVector3 - master.DrawPos;
                duty.overrideFacing = (dir.sqrMagnitude > 0.001f)
                    ? Rot4.FromAngleFlat(dir.AngleFlat())
                    : Rot4.North;
            }

            // 최초 1회 — 추억의 음악 + 인형 상승 시작
            if (!effectsStarted)
            {
                effectsStarted = true;
                Log.Message("[GiverFnR] 주인 도착 — 연출 시작");
                try { StartReunionMusic(); }
                catch (Exception e) { Log.Warning("[GiverFnR] 의식 음악 시작 실패: " + e.Message); }
                try { SpawnRisingDoll(target); }
                catch (Exception e) { Log.Warning("[GiverFnR] 인형 상승 연출 실패: " + e.Message); }
            }
        }

        public override void Cleanup(LordJob_Ritual ritual)
        {
            base.Cleanup(ritual);
            // 강제 재생된 추억 음악 정지 (연출이 시작됐던 경우만)
            if (effectsStarted)
                StopReunionMusic();
            // 의식 종료 — 떠오르던 인형을 거두고(소멸), 그 사라지는 자리에 하트를 띄운다
            if (risingMote != null)
            {
                Map map = risingMote.Map;
                Vector3 pos = risingMote.exactPosition;

                if (!risingMote.Destroyed)
                    risingMote.Destroy(DestroyMode.Vanish);

                // 인형이 사라진 바로 그 위치(떠오른 자리)에 하트
                if (map != null)
                {
                    IntVec3 cell = pos.ToIntVec3();
                    if (cell.InBounds(map))
                    {
                        for (int i = 0; i < 5; i++)
                            FleckMaker.ThrowMetaIcon(cell, map, FleckDefOf.Heart);
                    }
                }
            }
            risingMote = null;
            effectsStarted = false;
        }

        private void StartReunionMusic()
        {
            // 기버 모드의 추억 씬 음악을 그대로 빌려 쓴다 (수미상관)
            SongDef song = DefDatabase<SongDef>.GetNamedSilentFail("WB_SepiaTonedMemories");
            if (song == null)
            {
                Log.Warning("[GiverFnR] WB_SepiaTonedMemories 노래를 못 찾음 (기버 모드 필요)");
                return;
            }
            var mm = Find.MusicManagerPlay;
            if (mm == null) return;

            // 기존 배경음악을 즉시 페이드아웃시켜 겹침 방지 → 곧바로 우리 음악 강제 재생
            mm.ForceFadeoutAndSilenceFor(0.1f, 1.5f, true);
            mm.ForcePlaySong(song, false);
        }

        // 의식 종료 시 강제 재생된 음악을 정상적으로 멈춘다.
        // ForcePlaySong 이 songWasForced=true 로 잠가버려 일반 페이드아웃이 안 먹으므로 먼저 해제.
        private void StopReunionMusic()
        {
            var mm = Find.MusicManagerPlay;
            if (mm == null) return;
            try { HarmonyLib.Traverse.Create(mm).Field("songWasForced").SetValue(false); }
            catch (Exception e) { Log.Warning("[GiverFnR] songWasForced 해제 실패: " + e.Message); }
            mm.ForceFadeoutAndSilenceFor(2f, 3f, true);
        }

        private void SpawnRisingDoll(TargetInfo target)
        {
            if (!target.IsValid || target.Map == null || !target.Cell.IsValid) return;

            ThingDef moteDef = DefDatabase<ThingDef>.GetNamedSilentFail("WB_FnR_RisingDollMote");
            if (moteDef == null) { Log.Warning("[GiverFnR] WB_FnR_RisingDollMote def 없음"); return; }

            MoteThrown mote = (MoteThrown)ThingMaker.MakeThing(moteDef);
            mote.exactPosition = target.Cell.ToVector3Shifted();
            mote.Scale = 1.1f;
            mote.rotationRate = 0f;
            mote.SetVelocity(0f, 0.06f); // 아주 천천히 위로 — 의식 내내
            GenSpawn.Spawn(mote, target.Cell, target.Map);
            risingMote = mote;

            Log.Message("[GiverFnR] 의식 시작 — 추억의 음악 + 인형 상승");
        }
    }
}
