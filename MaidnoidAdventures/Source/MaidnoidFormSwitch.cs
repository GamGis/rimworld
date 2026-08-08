using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    // 기본형과 결전형 사이를 오가는 전환.
    //
    // [왜 폰 교체인가]
    //   처음에는 한 폰이 두 형태의 능력을 모두 갖고 외형만 고르는 안을 검토했다.
    //   실측 결과 두 형태는 외형 차이가 아니라 차체 차이였다.
    //     Mech_Sortie 체력 배율 1.4 -> Mech_SortieBuster 4.0 (2.9배)
    //     Mech_Azurtrail 0.8 -> Mech_DARaven 4.5 (5.6배)
    //   `Pawn.HealthScale` 과 `BodySize` 는 `RaceProps` 의 공유 필드라 스탯이 아니다.
    //   hediff 로 옮길 수 없고, 개체별로 바꾸려면 프로퍼티 게터를 패치해야 하는데
    //   체력 배율은 신체 부위 최대 HP 계산에 쓰이고 그 값이 hediffSet 에 캐시된다.
    //   즉 통합 폰으로 가면 결전형 모습에 기본형 체력인 종잇장이 나온다.
    //   그래서 폰을 교체하되 정체성을 옮기는 쪽을 택했다.
    //
    // [대역폭]
    //   원작자가 지적한 문제다. 솔티 4 -> 버스터 10 이라 전환 순간 6이 더 필요하다.
    //   빈 대역폭이 순증분 이상일 때만 전환할 수 있게 막는다.
    //   새 비용 전체를 요구하지 않는 이유는 제자리 교체라 기존 기체 몫이 반납되기 때문이다.
    //
    // [쌍 목록을 C# 에 두는 이유]
    //   대상 ThingDef 가 전부 선택적 외부 모드 소유다. 그쪽 XML 을 패치하면
    //   원본을 건드리게 되고, 모드가 없을 때 패치가 실패한다.
    //   여기서 defName 문자열로 들고 있다가 런타임에 해석하면 없는 모드는 조용히 건너뛴다.
    internal sealed class MaidnoidFormPair
    {
        public readonly string BaseDefName;
        public readonly string DecisiveDefName;
        public readonly MaidnoidMilestone UnlockMilestone;

        public MaidnoidFormPair(
            string baseDefName,
            string decisiveDefName,
            MaidnoidMilestone unlockMilestone)
        {
            BaseDefName = baseDefName;
            DecisiveDefName = decisiveDefName;
            UnlockMilestone = unlockMilestone;
        }
    }

    internal static class MaidnoidFormSwitchUtility
    {
        private static readonly List<MaidnoidFormPair> Pairs =
            new List<MaidnoidFormPair>
            {
                new MaidnoidFormPair(
                    "Mech_Sortie",
                    "Mech_SortieBuster",
                    MaidnoidMilestone.SortieBusterUnlocked),
                // 대거레이븐(ST-02X)은 아주르트레일(ST-02)의 결전 사양이다.
                // 해금 근거는 5장 6편 셰퍼디 구출이다. 그 장면에서 함께 부여된다.
                new MaidnoidFormPair(
                    "Mech_Azurtrail",
                    "Mech_DARaven",
                    MaidnoidMilestone.DaggerRavenUnlocked),
            };

        // 이 폰이 전환 대상인가. 반환값은 (짝, 지금이 결전형인가).
        public static MaidnoidFormPair FindPair(Pawn pawn, out bool isDecisive)
        {
            isDecisive = false;
            string defName = pawn?.def?.defName;
            if (defName.NullOrEmpty())
            {
                return null;
            }

            for (int index = 0; index < Pairs.Count; index++)
            {
                MaidnoidFormPair pair = Pairs[index];
                if (defName == pair.BaseDefName)
                {
                    return pair;
                }

                if (defName == pair.DecisiveDefName)
                {
                    isDecisive = true;
                    return pair;
                }
            }

            return null;
        }

        public static ThingDef ResolveTarget(MaidnoidFormPair pair, bool isDecisive)
        {
            string wanted = isDecisive ? pair.BaseDefName : pair.DecisiveDefName;
            return DefDatabase<ThingDef>.GetNamedSilentFail(wanted);
        }

        // 전환할 수 있는가. 막히면 사유를 돌려준다.
        // 기즈모를 숨기지 않고 사유를 붙여 비활성으로 보여 주기 위한 형태다.
        public static AcceptanceReport CanSwitch(Pawn pawn, ThingDef targetDef)
        {
            if (pawn == null || targetDef == null || !pawn.Spawned)
            {
                return false;
            }

            if (pawn.Faction != Faction.OfPlayer || pawn.Dead || pawn.Downed)
            {
                return false;
            }

            Pawn overseer = pawn.GetOverseer();
            if (overseer == null)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_FormSwitch_NoOverseer".Translate());
            }

            Pawn_MechanitorTracker tracker = overseer.mechanitor;
            if (tracker == null)
            {
                return false;
            }

            // 제자리 교체라 기존 기체 몫은 반납된다. 순증분만 요구한다.
            int current = Mathf.RoundToInt(
                pawn.GetStatValue(StatDefOf.BandwidthCost));
            int wanted = Mathf.RoundToInt(
                targetDef.GetStatValueAbstract(StatDefOf.BandwidthCost));
            int delta = wanted - current;
            int free = tracker.TotalBandwidth - tracker.UsedBandwidth;

            if (delta > free)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_FormSwitch_NoBandwidth".Translate(
                        delta, free));
            }

            return true;
        }

        // 실제 전환. 새 폰을 만들고 정체성을 옮긴 뒤 이전 폰을 제거한다.
        public static Pawn Switch(Pawn pawn, ThingDef targetDef)
        {
            if (!CanSwitch(pawn, targetDef).Accepted)
            {
                return null;
            }

            PawnKindDef targetKind = FindKindFor(targetDef);
            if (targetKind == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] No PawnKindDef produces "
                    + targetDef.defName + "; form switch aborted.");
                return null;
            }

            Pawn overseer = pawn.GetOverseer();
            MechanitorControlGroup group = pawn.GetMechControlGroup();
            IntVec3 position = pawn.Position;
            Map map = pawn.Map;
            Rot4 rotation = pawn.Rotation;

            Pawn replacement = PawnGenerator.GeneratePawn(
                new PawnGenerationRequest(
                    targetKind,
                    pawn.Faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    canGeneratePawnRelations: false,
                    colonistRelationChanceFactor: 0f));
            if (replacement == null)
            {
                return null;
            }

            MaidnoidFormIdentity.Transfer(pawn, replacement);

            // 이전 폰을 먼저 떼어 낸다. 그래야 새 폰을 붙일 때 대역폭이 이중으로 잡히지 않는다.
            MechanitorUtility.ForceDisconnectMechFromOverseer(pawn);
            pawn.Destroy();

            GenSpawn.Spawn(replacement, position, map, rotation);

            if (overseer?.relations != null)
            {
                overseer.relations.AddDirectRelation(
                    PawnRelationDefOf.Overseer, replacement);
            }

            group?.Assign(replacement);

            return replacement;
        }

        // 이 ThingDef 를 만들어 내는 PawnKindDef. 보통 이름이 같지만 보장은 없다.
        private static PawnKindDef FindKindFor(ThingDef raceDef)
        {
            List<PawnKindDef> all =
                DefDatabase<PawnKindDef>.AllDefsListForReading;
            for (int index = 0; index < all.Count; index++)
            {
                if (all[index]?.race == raceDef)
                {
                    return all[index];
                }
            }

            return null;
        }
    }
}
