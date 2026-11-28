using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace SpeciesDiversity
{
    /// <summary>
    /// Adaptive Storage의 ThingClass.HasCapacityForThing은 창고가 가득 찼을 때 물건 좌표가
    /// 창고 범위 안이면 이미 보관 중인 물건으로 보고 ContainsAndAllows 결과를 돌려준다.
    /// Logical Floors에서는 위층 물건도 같은 좌표를 쓰므로, 창고 바로 위층에 놓인 물건은
    /// 보관 중이 아닌데도 거절된다.
    ///
    /// 묶어 둔 창고(StorageGroup)는 작업을 만들 때 이 검사를 거치지 않는다. 그래서 운반
    /// 작업은 계속 만들어지고, 이동 시작 단계의 IsValidStorageFor가 Accepts에서 실패해
    /// 같은 틱에 작업을 10번 다시 받는 오류가 난다. 폰이 어느 층에 있어도 결과는 같다.
    ///
    /// 층이 다른 물건만 좌표 판정을 건너뛰고, 원본이 범위 밖 물건에 쓰는 묶음 합치기
    /// 판정으로 되돌린다. 같은 층 물건의 동작은 바꾸지 않는다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class AdaptiveStorageFloorCapacityCompatibility
    {
        private const string HarmonyId =
            "GG.LoadDiagnostics.AdaptiveStorageFloorCapacityCompatibility";
        private const string AdaptiveStoragePackageId = "adaptive.storage.framework";
        private const string LogicalFloorsPackageId = "moont.dd.logicalfloors";

        private static Func<Thing, int> floorOf;
        private static MethodInfo storedThings;
        private static MethodInfo acceptsForStacking;
        private static bool performanceFishActive;

        static AdaptiveStorageFloorCapacityCompatibility()
        {
            if (!ModsConfig.IsActive(AdaptiveStoragePackageId)
                || !ModsConfig.IsActive(LogicalFloorsPackageId))
            {
                return;
            }

            try
            {
                Type storage = AccessTools.TypeByName("AdaptiveStorage.ThingClass");
                Type collection = AccessTools.TypeByName("AdaptiveStorage.ThingCollection");
                Type floors = AccessTools.TypeByName("LogicalFloors.Floors");
                MethodInfo target = storage == null
                    ? null
                    : AccessTools.DeclaredMethod(
                        storage,
                        "HasCapacityForThing",
                        new[] { typeof(Thing) });
                MethodInfo floorMethod = floors == null
                    ? null
                    : AccessTools.DeclaredMethod(floors, "Of", new[] { typeof(Thing) });
                storedThings = storage == null
                    ? null
                    : AccessTools.PropertyGetter(storage, "StoredThings");
                acceptsForStacking = collection == null
                    ? null
                    : AccessTools.DeclaredMethod(
                        collection,
                        "AcceptsForStacking",
                        new[] { typeof(Thing) });

                if (target == null
                    || floorMethod == null
                    || storedThings == null
                    || acceptsForStacking == null)
                {
                    Log.Warning(
                        "[GGLoadDiagnostics] 층별 창고 용량 호환 대상을 찾지 "
                        + "못했습니다. 원본 동작을 유지합니다.");
                    return;
                }

                floorOf = (Func<Thing, int>)Delegate.CreateDelegate(
                    typeof(Func<Thing, int>),
                    floorMethod);

                Type performanceFish = AccessTools.TypeByName(
                    "AdaptiveStorage.ModCompatibility.PerformanceFish");
                MethodInfo fishActive = performanceFish == null
                    ? null
                    : AccessTools.PropertyGetter(performanceFish, "Active");
                performanceFishActive =
                    fishActive != null && (bool)fishActive.Invoke(null, null);

                new Harmony(HarmonyId).Patch(
                    target,
                    postfix: new HarmonyMethod(
                        typeof(AdaptiveStorageFloorCapacityCompatibility),
                        nameof(AllowStackingFromOtherFloor)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[GGLoadDiagnostics] 층별 창고 용량 호환 패치를 설치하지 "
                    + "못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static void AllowStackingFromOtherFloor(
            Thing __instance,
            Thing item,
            ref bool __result)
        {
            if (__result || item == null || !item.Spawned)
            {
                return;
            }

            if (floorOf(item) == floorOf(__instance))
            {
                return;
            }

            __result = performanceFishActive
                || (bool)acceptsForStacking.Invoke(
                    storedThings.Invoke(__instance, null),
                    new object[] { item });
        }
    }
}
