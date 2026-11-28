using System;
using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace SpeciesDiversity
{
    /// <summary>
    /// Intimacy - Socio Butterfly의 LordJob_Birthday.ExposeData는 Thing 참조 세 개를
    /// Scribe_Values로 저장한다. 바닐라는 이 경우 오류만 남기고 값을 쓰지 않으므로,
    /// 파티 중 저장한 세이브를 불러오면 생일 주인공과 파티 장소가 null이 된다.
    ///
    /// 그러면 LordToil_Birthday.LordToilTick이 7500틱에서 LabelShort를 읽다가 예외를 내고,
    /// 뒤의 종료 메모에 닿지 못해 매 틱 같은 오류와 파티 기분 지급을 반복한다.
    ///
    /// ExposeData를 올바른 참조 저장으로 바꾸고, 이미 주인공을 잃은 파티는 첫 틱에 원래
    /// 종료 메모로 끝낸다. 주인공이 정상인 파티의 진행은 바꾸지 않는다.
    ///
    /// 주인공 자리는 파티 시작 때 정해지지만 예약되지 않아서 손님이 먼저 차지할 수 있다.
    /// 그러면 JobGiver_BirthdayCakeDayHaver가 같은 자리를 계속 주어 예약 오류가 반복된다.
    /// 작업을 주기 직전에 자리를 쓸 수 없으면 원본의 자리 찾기를 다시 실행한다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class SocioButterflyBirthdayCompatibility
    {
        private const string HarmonyId =
            "GG.LoadDiagnostics.SocioButterflyBirthdayCompatibility";
        private const string PackageId = "LovelyDovey.Recreation.WithEuterpe";
        private const string EndMemo = "SEX_EndSocialActivity";

        private static AccessTools.FieldRef<object, Thing> partySpot;
        private static AccessTools.FieldRef<object, Pawn> cakeDayHaver;
        private static AccessTools.FieldRef<object, IntVec3> cakeDayHaverSpot;
        private static AccessTools.FieldRef<object, Thing> cakeDayHaverSeat;
        private static AccessTools.FieldRef<object, int> tickCounter;
        private static AccessTools.FieldRef<object, int> conversationTickCounter;
        private static Type birthdayJob;
        private static Type birthdayToil;
        private static MethodInfo findHostSpot;

        static SocioButterflyBirthdayCompatibility()
        {
            if (!ModsConfig.IsActive(PackageId))
            {
                return;
            }

            try
            {
                Type job = AccessTools.TypeByName(
                    "RecreationalSexWithEuterpe.LordJob_Birthday");
                Type toil = AccessTools.TypeByName(
                    "RecreationalSexWithEuterpe.LordToil_Birthday");
                MethodInfo exposeData = job == null
                    ? null
                    : AccessTools.DeclaredMethod(job, "ExposeData", Type.EmptyTypes);
                MethodInfo jobReport = job == null
                    ? null
                    : AccessTools.DeclaredMethod(job, "GetJobReport", new[] { typeof(Pawn) });
                MethodInfo toilTick = toil == null
                    ? null
                    : AccessTools.DeclaredMethod(toil, "LordToilTick", Type.EmptyTypes);
                Type hostGiver = AccessTools.TypeByName(
                    "RecreationalSexWithEuterpe.JobGiver_BirthdayCakeDayHaver");
                MethodInfo hostJob = hostGiver == null
                    ? null
                    : AccessTools.DeclaredMethod(hostGiver, "GiveJob", new[] { typeof(Pawn) });
                findHostSpot = toil == null
                    ? null
                    : AccessTools.DeclaredMethod(toil, "FindCakeDayHaverSpot", Type.EmptyTypes);

                if (exposeData == null
                    || jobReport == null
                    || toilTick == null
                    || hostJob == null
                    || findHostSpot == null)
                {
                    Log.Warning(
                        "[GGLoadDiagnostics] 생일 파티 저장 호환 대상을 찾지 "
                        + "못했습니다. 원본 동작을 유지합니다.");
                    return;
                }

                partySpot = AccessTools.FieldRefAccess<Thing>(job, "partySpot");
                cakeDayHaver = AccessTools.FieldRefAccess<Pawn>(job, "cakeDayHaver");
                cakeDayHaverSpot = AccessTools.FieldRefAccess<IntVec3>(job, "cakeDayHaverSpot");
                cakeDayHaverSeat = AccessTools.FieldRefAccess<Thing>(job, "cakeDayHaverSeat");
                tickCounter = AccessTools.FieldRefAccess<int>(job, "tickCounter");
                conversationTickCounter =
                    AccessTools.FieldRefAccess<int>(job, "conversationTickCounter");
                birthdayJob = job;
                birthdayToil = toil;

                Harmony harmony = new Harmony(HarmonyId);
                harmony.Patch(exposeData, prefix: Method(nameof(ExposeBirthday)));
                harmony.Patch(jobReport, prefix: Method(nameof(SkipReportWithoutHost)));
                harmony.Patch(toilTick, prefix: Method(nameof(EndPartyWithoutHost)));
                harmony.Patch(hostJob, prefix: Method(nameof(RefreshTakenHostSpot)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[GGLoadDiagnostics] 생일 파티 저장 호환 패치를 설치하지 "
                    + "못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static HarmonyMethod Method(string name)
        {
            return new HarmonyMethod(typeof(SocioButterflyBirthdayCompatibility), name);
        }

        // 부모 LordJob.ExposeData는 비어 있어 원본을 건너뛰어도 빠지는 저장이 없다.
        private static bool ExposeBirthday(object __instance)
        {
            Scribe_References.Look(ref partySpot(__instance), "partySpot");
            Scribe_References.Look(ref cakeDayHaver(__instance), "cakeDayHaver");
            Scribe_Values.Look(ref cakeDayHaverSpot(__instance), "cakeDayHaverSpot");
            Scribe_References.Look(ref cakeDayHaverSeat(__instance), "cakeDayHaverSeat");
            Scribe_Values.Look(ref tickCounter(__instance), "tickCounter", 0);
            Scribe_Values.Look(
                ref conversationTickCounter(__instance),
                "conversationTickCounter",
                0);
            return false;
        }

        private static bool SkipReportWithoutHost(object __instance, ref string __result)
        {
            if (cakeDayHaver(__instance) != null)
            {
                return true;
            }

            __result = null;
            return false;
        }

        private static bool EndPartyWithoutHost(LordToil __instance)
        {
            if (cakeDayHaver(__instance.lord.LordJob) != null)
            {
                return true;
            }

            Log.Warning(
                "[GGLoadDiagnostics] 주인공 정보를 잃은 생일 파티를 종료합니다.");
            __instance.lord.ReceiveMemo(EndMemo);
            return false;
        }

        private static void RefreshTakenHostSpot(Pawn pawn)
        {
            Lord lord = pawn.GetLord();
            LordJob job = lord?.LordJob;
            if (!birthdayJob.IsInstanceOfType(job)
                || !birthdayToil.IsInstanceOfType(lord.CurLordToil)
                || partySpot(job) == null)
            {
                return;
            }

            Thing seat = cakeDayHaverSeat(job);
            LocalTargetInfo target = seat != null ? seat : cakeDayHaverSpot(job);
            if (pawn.CanReserve(target))
            {
                return;
            }

            // 원본은 앉을 곳을 못 찾으면 옛 의자를 지우지 않으므로 먼저 비운다.
            cakeDayHaverSeat(job) = null;
            findHostSpot.Invoke(lord.CurLordToil, null);
        }
    }
}
