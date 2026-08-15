using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    // Giver 본체와 Vanilla Events Expanded 의 버전 불일치를 여기서 고친다.
    //
    // [왜 남의 버그를 우리가 고치는가]
    //   원칙적으로 애드온의 책임 범위가 아니다. 원작자에게 제보하는 것이 맞다.
    //   그런데 Giver 는 팀 불화로 창작마당에서 내려갔고 원작자가 고칠 가능성이 없다.
    //   우리가 Giver 애드온을 유지하는 한 이 조합은 계속 쓰이므로 여기서 떠안는다.
    //   Giver 원본 파일은 건드리지 않는다. 전부 런타임 패치로 처리한다.
    //
    // [무엇이 어긋났나]
    //   Giver 안의 `Patch_VanillaEventsExpanded` 가 VEE 의 옛 시그니처를 기준으로 쓰였다.
    //
    //     VEE 1.6 실제:  private List<Pawn> FindHuntPrey(Map map, Faction faction, IntVec3 entryCell)
    //     Giver 의 패치:  FindHuntPrey_Postfix(ref bool __result, List<Pawn> huntTargets)
    //
    //   옛 VEE 는 bool 을 반환하고 목록을 인자로 넘겼는데, 1.6 에서 목록을 직접 반환하도록 바뀌었다.
    //   하모니는 `List<Pawn>` 을 `bool` 인 `__result` 에 대입할 수 없어 패치 생성을 거부하고 예외를 던진다.
    //
    //     Cannot assign method return type List`1[Verse.Pawn] to __result type Boolean
    //
    // [왜 오류가 반복되는가]
    //   그 예외가 `[StaticConstructorOnStartup]` 정적 생성자 안에서 터진다.
    //   정적 생성자가 실패하면 .NET 은 그 실패를 캐시하고, 이후 그 타입에 접근할 때마다
    //   같은 `TypeInitializationException` 을 다시 던진다. 재시도가 없다.
    //
    //   그 생성자는 패치를 둘 등록하는데 순서가 이렇다.
    //     1) CaravanAnimalWI.PickPawnKindDef  <- 성공해서 실제로 등록됨
    //     2) HuntingParty.FindHuntPrey        <- 여기서 예외
    //   그래서 1번은 등록은 됐는데 그 postfix 를 부르는 순간 죽은 타입을 건드려 터진다.
    //   스토리텔러가 대상 동물 이벤트를 후보로 검토할 때마다 오류가 나던 이유다.
    //
    //   `PickPawnKindDef` 쪽 시그니처는 지금도 정확하다. 죄 없이 형제 패치에 묶여 죽었을 뿐이다.
    //
    // [무엇을 하는가]
    //   1) 죽은 `PickPawnKindDef` postfix 를 언패치한다.
    //   2) 같은 일을 하는 정상 postfix 를 우리 이름으로 다시 등록한다.
    //   3) `FindHuntPrey` 에 올바른 시그니처의 postfix 를 새로 붙인다.
    //      2번은 등록 자체가 실패했으므로 우리가 붙여도 충돌하지 않는다.
    //
    //   결과적으로 오류가 사라질 뿐 아니라, Giver 가 원래 하려던 보호(기버가 사냥감이나
    //   대상 동물로 뽑히지 않게 하는 것)도 되살아난다. 지금은 그 보호가 통째로 꺼져 있다.
    //
    // [시점]
    //   `LongEventHandler.ExecuteWhenFinished` 로 미룬다.
    //   Giver 의 정적 생성자보다 먼저 돌면 언패치할 대상이 아직 없다.
    //   About.xml 의 loadAfter 가 순서를 보장하지만, 그것에만 기대지 않는다.
    [StaticConstructorOnStartup]
    public static class Patch_GiverVEECompatRepair
    {
        private const string GiverHarmonyId =
            "GiverTheColonyHelperForVanillaEventsExpanded_Patch.HarmonyPatch";

        private const string OurHarmonyId = "gamgis.giverfarewellnreunion.veerepair";

        private static ThingDef cachedGiverRace;

        private static PawnKindDef cachedGiverKind;

        static Patch_GiverVEECompatRepair()
        {
            LongEventHandler.ExecuteWhenFinished(Repair);
        }

        private static void Repair()
        {
            // VEE 가 없으면 Giver 도 이 패치를 걸지 않았다. 할 일이 없다.
            if (ModLister.GetActiveModWithIdentifier("VanillaExpanded.VEE", true) == null)
            {
                return;
            }

            cachedGiverRace = DefDatabase<ThingDef>.GetNamedSilentFail("WB_Giver");
            cachedGiverKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("WB_Giver");
            if (cachedGiverRace == null && cachedGiverKind == null)
            {
                return;
            }

            var harmony = new Harmony(OurHarmonyId);

            TryRepairPickPawnKindDef(harmony);
            TryAddFindHuntPrey(harmony);
        }

        private static void TryRepairPickPawnKindDef(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                AccessTools.TypeByName("VEE.RegularEvents.CaravanAnimalWI"), "PickPawnKindDef");
            if (target == null)
            {
                return;
            }

            try
            {
                // 죽은 타입을 부르는 postfix 를 떼어 낸다. 없으면 조용히 지나간다.
                harmony.Unpatch(target, HarmonyPatchType.Postfix, GiverHarmonyId);

                harmony.Patch(target, postfix: new HarmonyMethod(
                    typeof(Patch_GiverVEECompatRepair), nameof(PickPawnKindDef_Postfix)));
            }
            catch (Exception e)
            {
                Log.Warning(
                    "[GiverFarewellnReunion] VEE 대상 동물 패치 복구 실패: " + e.Message);
            }
        }

        private static void TryAddFindHuntPrey(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                AccessTools.TypeByName("VEE.HuntingParty"), "FindHuntPrey");
            if (target == null)
            {
                return;
            }

            // 시그니처를 확인하고 붙인다. VEE 가 또 바뀌면 조용히 건너뛴다.
            // 여기서 억지로 붙이면 우리가 Giver 와 똑같은 사고를 낸다.
            if (target.ReturnType != typeof(List<Pawn>))
            {
                Log.Warning(
                    "[GiverFarewellnReunion] VEE.HuntingParty.FindHuntPrey 의 반환형이 "
                    + target.ReturnType?.Name + " 이라 사냥 대상 보호를 건너뛴다.");
                return;
            }

            try
            {
                harmony.Patch(target, postfix: new HarmonyMethod(
                    typeof(Patch_GiverVEECompatRepair), nameof(FindHuntPrey_Postfix)));
            }
            catch (Exception e)
            {
                Log.Warning(
                    "[GiverFarewellnReunion] VEE 사냥 대상 패치 추가 실패: " + e.Message);
            }
        }

        // 대상 상단의 동물 후보에서 기버를 뺀다. Giver 원본과 같은 동작이다.
        public static void PickPawnKindDef_Postfix(ref List<PawnKindDef> __result)
        {
            if (__result == null || cachedGiverKind == null)
            {
                return;
            }

            __result.RemoveAll(x => x == cachedGiverKind);
        }

        // 사냥 대상에서 기버를 뺀다.
        // 원본은 bool 을 받았지만 지금 VEE 는 목록을 직접 돌려주므로 목록에서 제거한다.
        public static void FindHuntPrey_Postfix(ref List<Pawn> __result)
        {
            if (__result == null || cachedGiverRace == null)
            {
                return;
            }

            __result.RemoveAll(p => p?.def == cachedGiverRace);
        }
    }
}
