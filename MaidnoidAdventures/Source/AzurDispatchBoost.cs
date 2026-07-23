using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    // MA-002 Phase 2: 아주르 파견 보상 부스트.
    //
    // 아주르 계열 기체(원작 Azurtrail 애드온)는 비행 파견을 나갔다가 귀환하며 보상을 가져온다.
    // 실제 보상 지급은 귀환 투사체 Azurtrail.Projectile_FlyVisual_Return 이 착지 시 아래 세 private
    // static 헬퍼를 "직접" 호출하며 이뤄진다(디컴파일 line 2805-2807 확인):
    //   전리품:  TryDropConfiguredItem(Map, IntVec3, Pawn)
    //   상단:    TryCallRandomTrader_Safe(Map, Pawn)
    //   임무:    TryGiveRandomQuest_Safe(Map, Pawn)      ← Phase 2b
    //
    // (주의) 컴포넌트의 CompFlyReturnPayload.OnLanded / CompFlyReturnCallTrader.OnLanded 는 원작
    //  어셈블리 내부 호출처가 0개인 미사용 구현이다. 이 경로를 패치하면 컴파일은 되지만 실효가 없다.
    //
    // 아주르 프로토콜 단계(0~4)에 비례해 보상을 키운다. 단계당 +5%, 최대 +20%.
    //   전리품: 지급 수량 × (1 + 0.05×단계). 원작이 stackLimit 로 클램프하므로, 그 클램프 "안에서"
    //           확률적 반올림으로 증폭한다(초과 단일 스택을 만들지 않는 제한 정책).
    //   상단:   원작이 이미 faction/traderKind 를 검증해 만든 IncidentParms(val6)를 그대로 재사용해,
    //           원본 성공 후 0.05×단계 확률로 1회 더 실행한다.
    //   임무:   이 파견에 임무 보상이 걸려 있었을 때만(comp.enabled 리플렉션 확인), 원본 발주 후
    //           0.05×단계 확률로 GiveQuest_Random 인시던트를 1회 더 발주한다.
    //
    // 원작 어셈블리에 소프트 의존 — Azurtrail 이 로드됐을 때만, 해당 메서드에만 패치한다.
    // 플레이어 소유 파견에만 적용되도록 각 메서드 진입 시 pawn 소속을 thread-static 스코프에 기록한다.
    // (Phase 2a: 전리품 + 상단 = 트랜스파일러. Phase 2b: 임무 = Prefix/Postfix + comp 리플렉션 게이트.)

    public static class AzurDispatchBoostUtil
    {
        private const float PerTier = 0.05f;

        [System.ThreadStatic] private static bool _playerDispatch;
        [System.ThreadStatic] private static bool _questActive;

        // 임무 comp(CompFlyReturnCallQuest)과 그 enabled 필드 — 소프트 의존이라 리플렉션으로 해석해 캐시.
        private static System.Type _questCompType;
        private static FieldInfo _questEnabledField;

        private static float BonusRate
        {
            get
            {
                int tier = MaidCorpsProtocolUtility.Progress?.AzurProtocolTier ?? 0;
                return tier * PerTier;
            }
        }

        // 현재 파견이 플레이어 소유일 때만 실질 보너스율. 그 외에는 0(부스트 없음).
        private static float EffectiveRate => _playerDispatch ? BonusRate : 0f;

        // 원작 귀환 헬퍼 진입/이탈 시 파견 폰의 소속을 스코프에 기록/해제한다.
        // Harmony 가 파라미터명(pawn)으로 주입한다.
        public static void ScopePrefix(Pawn pawn)
        {
            _playerDispatch = pawn?.Faction != null && pawn.Faction.IsPlayer;
        }

        public static void ScopeFinalizer()
        {
            _playerDispatch = false;
            _questActive = false;
        }

        // 임무: 원작이 comp.enabled 를 false 로 지우기 전에, 플레이어 소유 + 임무 보상 설정 여부를 스코프에 기록.
        public static void QuestScopePrefix(Pawn pawn)
        {
            ScopePrefix(pawn); // _playerDispatch 설정
            _questActive = false;

            if (!_playerDispatch || _questEnabledField == null || _questCompType == null)
            {
                return;
            }

            object comp = FindComp(pawn, _questCompType);
            if (comp != null && _questEnabledField.GetValue(comp) is bool enabled && enabled)
            {
                _questActive = true; // 이 파견은 임무 보상이 걸려 있었다
            }
        }

        // 임무: 원작이 임무를 발주한 뒤, 확률로 GiveQuest 인시던트를 한 번 더 발주한다.
        public static void QuestBonusPostfix(Map map)
        {
            if (!_questActive || map == null || !RollExtra())
            {
                return;
            }

            IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail("GiveQuest_Random");
            if (def?.Worker == null)
            {
                return;
            }

            // 원작 TryGiveRandomQuest_Safe 와 동일하게 맵 → 월드 순으로 강제 발주 시도.
            if (!TryFireQuest(def, map))
            {
                TryFireQuest(def, Find.World);
            }
        }

        private static bool TryFireQuest(IncidentDef def, IIncidentTarget target)
        {
            if (def == null || target == null)
            {
                return false;
            }

            IncidentParms parms;
            try
            {
                parms = StorytellerUtility.DefaultParmsNow(def.category, target);
            }
            catch
            {
                return false;
            }

            parms.target = target;
            parms.forced = true;
            return def.Worker.CanFireNow(parms) && def.Worker.TryExecute(parms);
        }

        private static object FindComp(Pawn pawn, System.Type compType)
        {
            var comps = (pawn as ThingWithComps)?.AllComps;
            if (comps == null)
            {
                return null;
            }

            for (int i = 0; i < comps.Count; i++)
            {
                if (comps[i] != null && compType.IsInstanceOfType(comps[i]))
                {
                    return comps[i];
                }
            }

            return null;
        }

        // 전리품 수량 스케일. count × (1+rate) 의 정수부 + 소수부는 확률로 +1.
        // 작은 수량에서도 +5~20%가 기댓값으로 정확히 반영되도록 확률적 반올림. (단조 증가)
        public static int ScaleCount(int count)
        {
            float rate = EffectiveRate;
            if (rate <= 0f || count <= 0)
            {
                return count;
            }

            float boosted = count * (1f + rate);
            int floored = Mathf.FloorToInt(boosted);
            if (Rand.Value < boosted - floored)
            {
                floored++;
            }

            return Mathf.Max(count, floored);
        }

        // 원작 stackCount = Math.Min(num, stackLimit) 를 대체한다.
        // 증폭은 하되 stackLimit 를 넘지 않게 클램프 — 75제한 아이템이 90짜리 비정상 단일 스택이 되는 걸 막는다.
        public static int ScaleAndClamp(int count, int stackLimit)
        {
            return Mathf.Min(ScaleCount(count), stackLimit);
        }

        // 상단/임무를 한 번 더 발생시킬지.
        public static bool RollExtra()
        {
            float rate = EffectiveRate;
            return rate > 0f && Rand.Value < rate;
        }

        // 원작이 검증한 파라미터(parms)로 상단을 실행하고, 성공 시 확률로 같은 파라미터로 1회 더 실행한다.
        public static bool TraderExecuteWithBonus(IncidentWorker worker, IncidentParms parms)
        {
            bool ok = worker.TryExecute(parms);
            if (ok && RollExtra())
            {
                worker.TryExecute(parms); // 원작이 고른 동일 faction/traderKind 로 재실행
            }

            return ok;
        }

        public static void TryInstall(Harmony harmony)
        {
            System.Type projectile = AccessTools.TypeByName("Azurtrail.Projectile_FlyVisual_Return");
            if (projectile == null)
            {
                return; // Azurtrail 미로드 — 조용히 스킵
            }

            var scopePrefix = new HarmonyMethod(typeof(AzurDispatchBoostUtil), nameof(ScopePrefix));
            var scopeFinalizer = new HarmonyMethod(typeof(AzurDispatchBoostUtil), nameof(ScopeFinalizer));

            // 전리품: TryDropConfiguredItem(Map, IntVec3, Pawn)
            MethodBase dropItem = AccessTools.Method(projectile, "TryDropConfiguredItem",
                new[] { typeof(Map), typeof(IntVec3), typeof(Pawn) });
            if (dropItem != null)
            {
                try
                {
                    harmony.Patch(dropItem,
                        prefix: scopePrefix,
                        finalizer: scopeFinalizer,
                        transpiler: new HarmonyMethod(typeof(AzurLootBoostPatch), nameof(AzurLootBoostPatch.Transpiler)));
                }
                catch (System.Exception e)
                {
                    Log.Warning("[MaidnoidAdventures] Azur loot boost patch failed: " + e.Message);
                }
            }
            else
            {
                Log.Warning("[MaidnoidAdventures] Azur loot boost: TryDropConfiguredItem not found — loot boost inactive (Azurtrail may have changed).");
            }

            // 상단: TryCallRandomTrader_Safe(Map, Pawn)
            MethodBase callTrader = AccessTools.Method(projectile, "TryCallRandomTrader_Safe",
                new[] { typeof(Map), typeof(Pawn) });
            if (callTrader != null)
            {
                try
                {
                    harmony.Patch(callTrader,
                        prefix: scopePrefix,
                        finalizer: scopeFinalizer,
                        transpiler: new HarmonyMethod(typeof(AzurTraderBoostPatch), nameof(AzurTraderBoostPatch.Transpiler)));
                }
                catch (System.Exception e)
                {
                    Log.Warning("[MaidnoidAdventures] Azur trader boost patch failed: " + e.Message);
                }
            }
            else
            {
                Log.Warning("[MaidnoidAdventures] Azur trader boost: TryCallRandomTrader_Safe not found — trader boost inactive (Azurtrail may have changed).");
            }

            // 임무(Phase 2b): TryGiveRandomQuest_Safe(Map, Pawn)
            _questCompType = AccessTools.TypeByName("Azurtrail.CompFlyReturnCallQuest");
            _questEnabledField = _questCompType != null ? AccessTools.Field(_questCompType, "enabled") : null;
            MethodBase giveQuest = AccessTools.Method(projectile, "TryGiveRandomQuest_Safe",
                new[] { typeof(Map), typeof(Pawn) });
            if (giveQuest != null && _questCompType != null && _questEnabledField != null)
            {
                try
                {
                    harmony.Patch(giveQuest,
                        prefix: new HarmonyMethod(typeof(AzurDispatchBoostUtil), nameof(QuestScopePrefix)),
                        postfix: new HarmonyMethod(typeof(AzurDispatchBoostUtil), nameof(QuestBonusPostfix)),
                        finalizer: scopeFinalizer);
                }
                catch (System.Exception e)
                {
                    Log.Warning("[MaidnoidAdventures] Azur quest boost patch failed: " + e.Message);
                }
            }
            else
            {
                Log.Warning("[MaidnoidAdventures] Azur quest boost: TryGiveRandomQuest_Safe / CompFlyReturnCallQuest.enabled not found — quest boost inactive (Azurtrail may have changed).");
            }
        }
    }

    // 전리품: 원작의 val2.stackCount = Math.Min(num, stackLimit) 에서 Math.Min(int,int) 호출을
    // ScaleAndClamp(int,int) 로 교체한다. 증폭 후에도 stackLimit 로 클램프되므로 초과 스택이 없다.
    public static class AzurLootBoostPatch
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo min = AccessTools.Method(typeof(System.Math), nameof(System.Math.Min),
                new[] { typeof(int), typeof(int) });
            MethodInfo scaleClamp = AccessTools.Method(typeof(AzurDispatchBoostUtil),
                nameof(AzurDispatchBoostUtil.ScaleAndClamp));
            bool patched = false;

            foreach (CodeInstruction ci in instructions)
            {
                if (!patched && ci.Calls(min))
                {
                    ci.opcode = OpCodes.Call;
                    ci.operand = scaleClamp; // Math.Min(int,int) → ScaleAndClamp(int,int)
                    patched = true;
                }

                yield return ci;
            }

            if (!patched)
            {
                Log.Warning("[MaidnoidAdventures] Azur loot boost: Math.Min(int,int) not found in TryDropConfiguredItem — loot boost inactive (Azurtrail may have changed).");
            }
        }
    }

    // 상단: 원작의 worker.TryExecute(val6) 호출을 TraderExecuteWithBonus(worker, val6) 로 교체한다.
    // 검증된 파라미터를 그대로 재사용하며, 원본 성공 후 확률로 한 번 더 실행한다.
    public static class AzurTraderBoostPatch
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo tryExecute = AccessTools.Method(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute),
                new[] { typeof(IncidentParms) });
            MethodInfo wrapper = AccessTools.Method(typeof(AzurDispatchBoostUtil),
                nameof(AzurDispatchBoostUtil.TraderExecuteWithBonus));
            bool patched = false;

            foreach (CodeInstruction ci in instructions)
            {
                if (!patched && ci.Calls(tryExecute))
                {
                    ci.opcode = OpCodes.Call; // 정적 래퍼 호출
                    ci.operand = wrapper;      // worker.TryExecute(val6) → TraderExecuteWithBonus(worker, val6)
                    patched = true;
                }

                yield return ci;
            }

            if (!patched)
            {
                Log.Warning("[MaidnoidAdventures] Azur trader boost: IncidentWorker.TryExecute not found in TryCallRandomTrader_Safe — trader boost inactive (Azurtrail may have changed).");
            }
        }
    }
}
