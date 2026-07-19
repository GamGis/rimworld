using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 부활 핵심부. Giver 모드의 내부(internal) 멤버들은 전부 리플렉션(Harmony Traverse/AccessTools)으로 접근한다.
    /// → 원본 DLL을 참조하거나 수정할 필요가 없다.
    /// </summary>
    public static class GiverResurrect
    {
        // 이 플래그가 켜져 있는 동안에만 모드의 부활 차단(Patch_ResurrectionUtility.TryResurrect_Prefix)이 무력화된다.
        public static bool BypassActive;

        private static ThingDef _giverDef;
        public static ThingDef GiverDef =>
            _giverDef ?? (_giverDef = DefDatabase<ThingDef>.GetNamedSilentFail("WB_Giver"));

        public static bool IsGiverCorpse(Thing t)
        {
            return t is Corpse c && c.InnerPawn != null && c.InnerPawn.def == GiverDef;
        }

        /// <summary>
        /// 시체 속 기버를 되살리고, 죽음 기록(유언장 / 강제다운ID / config 예약처형 노트)을 청소한다.
        /// </summary>
        public static bool Revive(Corpse corpse, Pawn user)
        {
            if (corpse == null || corpse.InnerPawn == null) return false;
            Pawn giver = corpse.InnerPawn;
            int id = giver.thingIDNumber;

            // 부활 전에 주인 ID를 유언장에서 미리 확보 (부활 후 재회 무드용)
            int masterId = FindMasterIdFromTestament(id);

            // 1) 모드의 부활 차단을 우회하고 실제 부활
            try
            {
                BypassActive = true;
                ResurrectionUtility.TryResurrect(giver);
            }
            catch (Exception ex)
            {
                Log.Error("[GiverResurrection] TryResurrect 중 예외: " + ex);
            }
            finally
            {
                BypassActive = false;
            }

            if (giver.Dead)
            {
                Log.Warning("[GiverResurrection] 부활 실패 (여전히 사망 상태).");
                return false;
            }

            // 2~4) 죽음 기록 청소
            try { CleanupTestaments(id); }            catch (Exception ex) { Log.Warning("[GiverResurrection] testaments 청소 실패: " + ex); }
            try { CleanupForceDownedIDs(id); }         catch (Exception ex) { Log.Warning("[GiverResurrection] forceDowned 청소 실패: " + ex); }
            try { CleanupScheduledKillNotes(id); }     catch (Exception ex) { Log.Warning("[GiverResurrection] notes 청소 실패: " + ex); }

            // 5) 재회 무드 + 사별 슬픔 제거
            Pawn master = null;
            try { master = ApplyReunion(masterId, giver); } catch (Exception ex) { Log.Warning("[GiverResurrection] 재회 무드 적용 실패: " + ex); }

            // 6) 재회 컷신 — '고요한 밤'의 거울상 (떠나는 작별 → 돌아온 포옹)
            try { PlayReunion(giver, master); }        catch (Exception ex) { Log.Warning("[GiverResurrection] 재회 연출 실패: " + ex); }

            return true;
        }

        // ---- 내부 접근 헬퍼 --------------------------------------------------

        internal static Type InspectorType => AccessTools.TypeByName("seekiworks_GiverTheColonyHelper.WB_Inspector");
        private static Type ModOptionType => AccessTools.TypeByName("seekiworks_GiverTheColonyHelper.ModOption");

        private static int FindMasterIdFromTestament(int giverId)
        {
            IList testaments = Traverse.Create(InspectorType).Field("testaments").GetValue() as IList;
            if (testaments == null) return -1;
            foreach (object t in testaments)
            {
                if (t == null) continue;
                int gid = Traverse.Create(t).Field("giversID").GetValue<int>();
                if (gid == giverId)
                    return Traverse.Create(t).Field("masterID").GetValue<int>();
            }
            return -1;
        }

        // 2) 유언장 제거 → '고요한 밤' 천사 작별 이벤트가 다시 안 뜨게
        internal static void CleanupTestaments(int giverId)
        {
            IList testaments = Traverse.Create(InspectorType).Field("testaments").GetValue() as IList;
            if (testaments == null) return;
            for (int i = testaments.Count - 1; i >= 0; i--)
            {
                object t = testaments[i];
                if (t == null) { testaments.RemoveAt(i); continue; }
                int gid = Traverse.Create(t).Field("giversID").GetValue<int>();
                if (gid == giverId) testaments.RemoveAt(i);
            }
        }

        // 3) 강제 다운 ID 집합에서 제거
        internal static void CleanupForceDownedIDs(int giverId)
        {
            List<int> ids = Traverse.Create(InspectorType).Property("AlreadyForceDownedPawnIDs").GetValue() as List<int>;
            ids?.RemoveAll(x => x == giverId);
        }

        // 4) ★핵심★ config의 예약 처형 노트 제거 + WriteSettings()
        internal static void CleanupScheduledKillNotes(int giverId)
        {
            object settings = AccessTools.Method(ModOptionType, "GetSettings").Invoke(null, null);
            if (settings == null) return;

            IList notes = Traverse.Create(settings).Field("notes").GetValue() as IList;
            if (notes != null)
            {
                for (int i = notes.Count - 1; i >= 0; i--)
                {
                    object n = notes[i];
                    if (n == null) { notes.RemoveAt(i); continue; }
                    int nid = Traverse.Create(n).Field("id").GetValue<int>();
                    if (nid == giverId) notes.RemoveAt(i);
                }
            }

            // config 파일에 즉시 반영 (Verse.ModSettings.Mod.WriteSettings())
            Mod mod = Traverse.Create(settings).Property("Mod").GetValue<Mod>();
            mod?.WriteSettings();
        }

        // 5) 주인에게서 사별 기억 제거 + 재회 버프 부여. 찾은 주인을 반환(컷신용).
        private static Pawn ApplyReunion(int masterId, Pawn giver)
        {
            if (masterId < 0) return null;
            Pawn master = null;
            foreach (Pawn p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)
            {
                if (p != null && p.thingIDNumber == masterId) { master = p; break; }
            }
            GiveReunion(master, giver);
            return master;
        }

        // 주인에게서 사별 슬픔 제거 + 재회 무드 부여 (주인 폰을 직접 아는 경우 — 제단 루트가 사용)
        internal static void GiveReunion(Pawn master, Pawn giver)
        {
            if (master?.needs?.mood?.thoughts?.memories == null) return;

            // 사별 슬픔(WB_BondedGiverDied) 제거 → 기념품(인형)도 모드 로직에 의해 재가 되어 사라짐
            ThoughtDef died = DefDatabase<ThoughtDef>.GetNamedSilentFail("WB_BondedGiverDied");
            if (died != null) master.needs.mood.thoughts.memories.RemoveMemoriesOfDef(died);

            // 재회 무드 부여
            ThoughtDef returned = DefDatabase<ThoughtDef>.GetNamedSilentFail("WB_GiverReturned");
            if (returned != null) master.needs.mood.thoughts.memories.TryGainMemory(returned, giver);
        }

        // 6) 재회 컷신 — 살아 돌아온 기버가 주인에게 달려가 안긴다. (사라지지 않고 곁에 남음)
        internal static void PlayReunion(Pawn giver, Pawn master)
        {
            // 알림 레터 (죽음 레터의 거울상)
            Find.LetterStack.ReceiveLetter(
                "WB_FnR_ReturnedLabel".Translate(),
                (master != null
                    ? "WB_FnR_ReturnedDescWithMaster".Translate(master.LabelShortCap)
                    : "WB_FnR_ReturnedDesc".Translate()),
                LetterDefOf.PositiveEvent, giver, null, null);

            // 하트 연출 + 카메라
            if (giver.Spawned && giver.Map != null)
            {
                FleckMaker.ThrowMetaIcon(giver.Position, giver.Map, FleckDefOf.Heart);
                CameraJumper.TryJumpAndSelect(giver);
            }

            // 주인이 멀쩡히 살아있고 같은 맵이면 → 기버가 달려가 안긴다 (WB_Snuggle, 사라짐 없음)
            if (master != null && !master.Dead && master.Spawned && giver.Spawned
                && master.Map == giver.Map && giver.jobs != null)
            {
                JobDef snuggle = DefDatabase<JobDef>.GetNamedSilentFail("WB_Snuggle");
                if (snuggle != null)
                {
                    Job job = JobMaker.MakeJob(snuggle, master);
                    job.locomotionUrgency = LocomotionUrgency.Walk;
                    job.expiryInterval = 4500;
                    giver.jobs.StartJob(job, JobCondition.InterruptForced, null, false, true, null, null, false, false);
                }
            }
        }
    }
}
