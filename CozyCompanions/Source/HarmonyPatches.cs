using System;
using System.Collections.Generic;
using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // 패치 1: (삭제됨 — wildBiomes → Incident 전환으로 BiomeDef 패치 불필요)
    // ========================================================================

    // ========================================================================
    // 패치 2: 트레이더 짐꾼 동물에서 마스코트 제외
    // ========================================================================
    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GeneratePawns))]
    public static class Patch_PawnGroupMakerUtility_GeneratePawns
    {
        public static IEnumerable<Pawn> Postfix(IEnumerable<Pawn> __result, PawnGroupMakerParms parms)
        {
            if (__result == null) yield break;

            CozyTameHistory history = Current.Game?.GetComponent<CozyTameHistory>();

            foreach (Pawn p in __result)
            {
                if (p?.def != null && CozyMascotRegistry.IsMascot(p.def))
                {
                    bool block = false;

                    // 영구 기록 확인
                    if (history != null && history.ShouldBlockSpawn(p.def.defName))
                    {
                        block = true;
                    }
                    // 현재 맵에 있는지 확인
                    else if (p.kindDef != null && CozyMascotRegistry.ShouldBlockForAnyPlayerMap(p.kindDef))
                    {
                        block = true;
                    }

                    if (block)
                    {
                        try
                        {
                            p.Discard(true);
                        }
                        catch (Exception e)
                        {
                            Log.Warning($"[CozyCompanions] Failed to discard blocked mascot pawn: {e.Message}");
                        }
                        continue;
                    }
                }
                yield return p;
            }
        }
    }

    // ========================================================================
    // 패치 3: 마스코트의 성별·나이 고정
    // ========================================================================
    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn),
        new Type[] { typeof(PawnGenerationRequest) })]
    public static class Patch_PawnGenerator_GeneratePawn_FixMascot
    {
        public static void Postfix(Pawn __result)
        {
            if (__result == null || __result.def == null) return;

            CozyMascotRegistry.MascotInfo info = CozyMascotRegistry.GetInfo(__result.def.defName);
            if (info == null) return;

            try
            {
                // 성별을 Female로 강제
                if (__result.gender != Gender.Female)
                {
                    __result.gender = Gender.Female;
                }

                // 나이를 출시일 기준으로 설정
                if (__result.ageTracker != null)
                {
                    long ageTicks = info.GetAgeTicks();
                    if (ageTicks < 0) ageTicks = 0;

                    __result.ageTracker.AgeBiologicalTicks = ageTicks;
                    __result.ageTracker.AgeChronologicalTicks = ageTicks;
                }

                // 모든 hediff 제거 — 요통, 치매, 상처 등 없이 깨끗하게 등장
                if (__result.health?.hediffSet != null)
                {
                    __result.health.hediffSet.Clear();
                }
            }
            catch (Exception e)
            {
                Log.Warning($"[CozyCompanions] Failed to fix mascot {__result.def.defName}: {e.Message}");
            }
        }
    }

    // ========================================================================
    // 패치 4: 길들이기 완료 감지 → 영구 기록
    // ========================================================================
    //
    // Pawn이 플레이어 파벌로 편입되는 순간을 잡아서
    // 마스코트이면 CozyTameHistory에 기록.
    //
    // SetFaction은 길들이기, 자가 길들이기, 구매 등 모든 경로의 종착지.
    // ========================================================================
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SetFaction))]
    public static class Patch_Pawn_SetFaction_RecordTame
    {
        public static void Postfix(Pawn __instance, Faction newFaction)
        {
            if (__instance == null || newFaction == null) return;
            if (!newFaction.IsPlayer) return;
            if (__instance.def == null) return;
            if (!CozyMascotRegistry.IsMascot(__instance.def)) return;

            CozyTameHistory history = Current.Game?.GetComponent<CozyTameHistory>();
            if (history != null)
            {
                history.RecordTamed(__instance.def.defName);
            }
        }
    }

    // ========================================================================
    // 패치 10: 동물 무리 이주(HerdMigration) + 무리 도착에서 마스코트 제외
    // ========================================================================
    //
    // IncidentWorker_HerdMigration / IncidentWorker_Alphabeavers 등은
    // PawnKindDef를 선택할 때 BiomeDef의 동물 목록을 참조함.
    // wildBiomes를 이미 제거했으므로 정상적으로는 안 뜨지만,
    // 혹시라도 다른 경로로 마스코트가 무리 이벤트에 선택되는 걸 방지.
    //
    // 가장 확실한 방법: WildAnimalSpawner.SpawnRandomWildAnimalAt 차단 +
    // IncidentWorker_HerdMigration의 TryFindAnimalKind 차단
    // ========================================================================
    [HarmonyPatch(typeof(IncidentWorker_HerdMigration), "TryFindAnimalKind")]
    public static class Patch_HerdMigration_BlockMascots
    {
        /// <summary>
        /// TryFindAnimalKind(int tile, out PawnKindDef animalKind) → bool
        /// 마스코트가 선택되면 결과를 false로 바꿔서 이벤트 자체를 무산시킴.
        /// </summary>
        public static void Postfix(ref bool __result, ref PawnKindDef animalKind)
        {
            if (!__result || animalKind == null) return;

            if (CozyMascotRegistry.IsMascot(animalKind))
            {
                __result = false;
                animalKind = null;
            }
        }
    }

    // ========================================================================
    // 패치 11: 퀘스트/이벤트에서 마스코트 동물 제외 (범용)
    // ========================================================================
    //
    // 바닐라 퀘스트(동물 돌봐주기, 농장동물 방문 등)와 각종 Incident에서
    // PawnKindDef를 랜덤 선택할 때 공통적으로 거치는 경로를 차단.
    //
    // 1) IncidentWorker_FarmAnimalsWanderIn (농장동물 방문)
    // 2) ThingSetMaker_RandomGeneralGoods (랜덤 보상/무역에 동물 포함 방지)
    // 3) QuestGen 계열 — PawnKindDef.GetKindByTag 등
    //
    // 가장 범용적: PawnKindDef를 선택하는 거의 모든 경로가 결국
    // AnimalPenBalanceCalculator 또는 직접 DefDatabase를 순회함.
    // → wildBiomes 제거 + combatPower 0 으로 대부분 걸러지지만,
    //   "돌봐주기" 퀘스트는 플레이어 소유 동물 중에서 고르므로 해당 없음.
    //   외부에서 동물을 "보내주는" 퀘스트는 아래 패치로 차단.
    // ========================================================================

    /// <summary>
    /// FarmAnimalsWanderIn — 농장동물 방문 이벤트에서 마스코트 제외
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker_FarmAnimalsWanderIn), "TryFindRandomPawnKind")]
    public static class Patch_FarmAnimalsWanderIn_BlockMascots
    {
        public static void Postfix(ref bool __result, ref PawnKindDef kind)
        {
            if (!__result || kind == null) return;

            if (CozyMascotRegistry.IsMascot(kind))
            {
                __result = false;
                kind = null;
            }
        }
    }

    // 참고(2026-07-21): 과거 이 자리에 있던 PawnGenerator.GeneratePawn 전역 차단
    // Prefix는 제거됐다. __result를 지정하지 않고 false를 반환해 호출자가 null을
    // 받을 수 있었기 때문이다(코덱스 리뷰 REL-001 항목 3). 마스코트는 어떤 바이옴
    // 야생 목록에도 없고, 무리 이주·농장 동물·트레이더 짐꾼 경로는 위의 개별
    // 패치가 안전하게 막고 있으므로 전역 차단 없이도 자연 스폰은 발생하지 않는다.

    // ========================================================================
    // 붉은 약 투여 수술 제한
    //
    // "Administer_CC_Drug_RedPill"은 바닐라 RecipeDefGenerator가 약물마다
    // 자동 생성하는 투여 레시피라 기본으로 모든 폰의 수술 탭에 나타난다.
    // 시작 시 workerClass를 아래 서브클래스로 바꿔, 전투 각성이 가능한
    // (CompCozyBattleForm이 부착된) 종에게만 표시되게 한다.
    // ========================================================================
    [StaticConstructorOnStartup]
    public static class RedPillAdministerRestriction
    {
        static RedPillAdministerRestriction()
        {
            RecipeDef recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("Administer_CC_Drug_RedPill");
            if (recipe != null)
            {
                recipe.workerClass = typeof(Recipe_AdministerRedPill);
            }
        }
    }

    public class Recipe_AdministerRedPill : Recipe_AdministerIngestible
    {
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            Pawn pawn = thing as Pawn;
            if (pawn?.def == null || !pawn.def.HasComp(typeof(CompCozyBattleForm)))
            {
                return false;
            }

            return base.AvailableOnNow(thing, part);
        }
    }
}
