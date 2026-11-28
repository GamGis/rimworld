using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    // ============================================================
    // 메카와의 사회적 상호작용 — 관계 발전의 토대
    //
    // [설계 의도]
    //   메카를 "일 시키는 도구"가 아니라 함께 지내는 인격체로 느끼게 하려면,
    //   특별한 이벤트가 아니라 일상 속에서 관계가 쌓여야 한다.
    //   림월드는 이미 그 시스템을 갖고 있다 — 잡담, 진지한 대화, 심층 대화가
    //   오가며 서로에 대한 의견(opinion)이 오르내린다.
    //
    //   그래서 새 시스템을 만들지 않고, 바닐라 상호작용의 문을 메카에게 열어준다.
    //   함께 지내는 것만으로 대화가 오가고 의견이 쌓이며,
    //   충분히 가까워진 뒤에야 고백이 의미를 갖는다.
    //
    // [바닐라 관문 — 디컴파일로 확인]
    //   static SocialInteractionUtility.CanInitiateRandomInteraction(Pawn) : bool
    //   static SocialInteractionUtility.CanReceiveRandomInteraction(Pawn)  : bool
    //     → 둘 다 RaceProps.Humanlike 를 요구하므로 메카는 여기서 탈락한다.
    //   이 둘만 열어주면 상대 선택, 의견 변동, 대화 버블, 사회 로그는
    //   전부 바닐라가 알아서 처리한다.
    //
    // [안전 범위]
    //   - 플레이어 소속 메카만 (적 메카가 잡담하면 곤란하다)
    //   - 깨어 있고 다운되지 않은 메카만
    //   - 사회 싸움은 차단 (메카는 주인과 주먹다짐하지 않는다)
    // ============================================================

    public static class MechSocialUtil
    {
        // 상호작용에 참여할 수 있는 메카인가
        public static bool IsSocialMech(Pawn p)
        {
            // 설정에서 껐다면 아무것도 하지 않는다 (성능 부담 0)
            if (!MechLoversMod.MechSocialOn) return false;

            if (p?.RaceProps == null) return false;
            if (!p.RaceProps.IsMechanoid) return false;
            if (p.Faction == null || !p.Faction.IsPlayer) return false;  // 아군 메카만
            if (p.Dead || p.Destroyed || p.Downed || !p.Spawned) return false;

            // 관계 추적기가 없으면 대화 후보로 내보내지 않는다.
            //
            // 바닐라는 Humanlike 게이트 덕분에 상호작용 상대에게 relations 가 반드시 있다.
            // 그래서 InteractionWorker 들은 `recipient.relations.OpinionOf(...)` 를 null 검사 없이 쓴다.
            // 바닐라뿐 아니라 다른 모드의 워커도 전부 그렇게 쓴다.
            //
            // 그런데 메카의 relations 는 `PawnComponentsUtility` 에서
            // `IsFlesh` 이거나 `MechanitorUtility.IsPlayerOverseerSubject(pawn)` 일 때만 생긴다.
            // 즉 감독관에 연결되지 않은 아군 메카는 추적기가 없다.
            // 그 폰을 후보로 내보내면 상대 모드의 워커가 매 틱 NullReferenceException 을 던진다.
            // 실제로 모노린 레이스(ASEL)의 InteractionWorker_Propagation 에서 그 사고가 났다.
            //
            // 우리가 추적기를 대신 만들어 주지는 않는다. 관계는 청혼과 결혼에서만 생기고
            // (MechLoversProposeUtil, MechWedding), 그 전에 만들어 두면 저장 데이터만 늘어난다.
            if (p.relations == null) return false;

            // 자체 종료(휴면) 중이면 대화 불가 — CompCanBeDormant.Awake (디컴파일 확인)
            CompCanBeDormant dorm = p.TryGetComp<CompCanBeDormant>();
            if (dorm != null && !dorm.Awake) return false;

            return true;
        }
    }

    // ---------- 메카가 먼저 말을 건다 ----------
    // 메카에게 `Pawn_InteractionsTracker` 를 만들어 주지 않고 이 경로로만 말을 건다.
    // `TryInteractWith` 는 `pawn.skills` 를, `TryInteractRandomly` 는 `pawn.story` 를 읽는데
    // 메카에는 둘 다 없다. 추적기가 생기면 다른 모드의 패치도 같은 전제로 메카를 다루게 된다.
    // 그래서 바닐라가 말을 걸 때 남기는 것 중 기억, 말풍선, 사회 로그만 직접 수행한다.
    public static class MechInitiatedSocial
    {
        // 바닐라 Pawn_InteractionsTracker 의 일반 모드 평균 간격과 같다.
        private const float InitiateMtbTicks = 6600f;

        // 근처에 연인이 있으면 다른 정착민보다 연인에게 먼저 말을 건다.
        private const float PartnerPickWeight = 4f;

        private static readonly List<Pawn> candidates = new List<Pawn>();

        public static void Tick(int checkIntervalTicks)
        {
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                List<Pawn> pawns = maps[m].mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn mech = pawns[i];
                    if (!CanInitiate(mech)) continue;
                    if (!Rand.MTBEventOccurs(InitiateMtbTicks, 1f, checkIntervalTicks)) continue;

                    TryGreet(mech);
                }
            }
        }

        private static bool CanInitiate(Pawn mech)
        {
            if (!MechSocialUtil.IsSocialMech(mech)) return false;

            // 추적기가 있는 기체는 바닐라가 말을 걸게 둔다.
            if (mech.interactions != null) return false;

            // 성격이 없는 기체는 관계 대상이 아니듯 먼저 말을 걸지도 않는다.
            if (!Comp_MechPersonality.AllowsRelationship(mech)) return false;

            // CanInitiateRandomInteraction 은 추적기에서 막히므로 나머지 조건을 다시 검사한다.
            if (mech.Drafted || mech.InAggroMentalState || mech.IsBurning() || !mech.Awake()) return false;
            if (!mech.health.capacities.CapableOf(PawnCapacityDefOf.Talking)) return false;
            if (mech.IsInteractionBlocked(MechLoversDefOf.MechLovers_MechGreeting, isInitiator: true, isRandom: true))
                return false;

            return mech.jobs?.curDriver == null
                || mech.jobs.curDriver.DesiredSocialMode() != RandomSocialMode.Off;
        }

        private static void TryGreet(Pawn mech)
        {
            candidates.Clear();
            List<Pawn> pawns = mech.Map.mapPawns.SpawnedPawnsInFaction(mech.Faction);
            for (int i = 0; i < pawns.Count; i++)
            {
                if (CanReceive(mech, pawns[i])) candidates.Add(pawns[i]);
            }

            Pawn recipient;
            if (candidates.TryRandomElementByWeight(
                    p => MechLoverRelationUtility.ArePartners(mech, p) ? PartnerPickWeight : 1f,
                    out recipient))
            {
                Greet(mech, recipient);
            }
            candidates.Clear();
        }

        private static bool CanReceive(Pawn mech, Pawn recipient)
        {
            return MechLoverRelationUtility.IsHumanlikePawn(recipient)
                && recipient.interactions != null
                && !recipient.interactions.InteractedTooRecentlyToInteract()
                && SocialInteractionUtility.CanReceiveRandomInteraction(recipient)
                && SocialInteractionUtility.IsGoodPositionForInteraction(mech, recipient)
                && !mech.HostileTo(recipient);
        }

        private static void Greet(Pawn mech, Pawn recipient)
        {
            bool partners = MechLoverRelationUtility.ArePartners(mech, recipient);
            InteractionDef def = partners
                ? MechLoversDefOf.MechLovers_MechLoverGreeting
                : MechLoversDefOf.MechLovers_MechGreeting;

            if (def.recipientThought != null && recipient.needs?.mood != null)
            {
                Pawn_InteractionsTracker.AddInteractionThought(recipient, mech, def.recipientThought);
            }

            MoteMaker.MakeInteractionBubble(
                mech,
                recipient,
                def.interactionMote,
                def.GetSymbol(mech.Faction, mech.Ideo),
                def.GetSymbolColor(mech.Faction));
            Find.PlayLog.Add(new PlayLogEntry_Interaction(def, mech, recipient, new List<RulePackDef>()));

            if (partners)
            {
                FleckMaker.ThrowMetaIcon(mech.Position, mech.Map, FleckDefOf.Heart);
                FleckMaker.ThrowMetaIcon(recipient.Position, recipient.Map, FleckDefOf.Heart);
            }

            // 바닐라 대화처럼 각성도 말을 나눈 순간에만 검사한다.
            Current.Game?.GetComponent<MechAwakeningTracker>()?.NotifyInteraction(mech, recipient);
        }
    }

    // ---------- 메카도 말을 걸 수 있게 ----------
    //   static bool CanInitiateRandomInteraction(Pawn p)
    public static class Patch_CanInitiateRandomInteraction
    {
        public static void Postfix(Pawn p, ref bool __result)
        {
            if (__result) return;                       // 이미 통과면 건드리지 않음
            if (!MechSocialUtil.IsSocialMech(p)) return; // 메카가 아니면 원본 유지

            // 결과가 false 인 이유는 Humanlike 게이트일 수도 있고 다른 조건일 수도 있다.
            // 이유를 보지 않고 true 로 덮으면 쓰러졌거나 세력이 없는 메카까지 통과한다.
            // 그래서 Humanlike 를 뺀 바닐라의 나머지 조건을 그대로 다시 검사한다.
            if (!SocialInteractionUtility.CanInitiateInteraction(p)) return;
            if (p.Downed || p.InAggroMentalState) return;
            if (p.IsInteractionBlocked(null, isInitiator: true, isRandom: true)) return;
            if (p.Faction == null) return;

            __result = true;                            // Humanlike 게이트만 풀어준다
        }
    }

    // ---------- 메카도 말을 받을 수 있게 ----------
    //   static bool CanReceiveRandomInteraction(Pawn p)
    public static class Patch_CanReceiveRandomInteraction
    {
        public static void Postfix(Pawn p, ref bool __result)
        {
            if (__result) return;
            if (!MechSocialUtil.IsSocialMech(p)) return;

            // 위와 같은 이유로 Humanlike 를 뺀 나머지 조건을 다시 확인한다.
            if (!SocialInteractionUtility.CanReceiveInteraction(p)) return;
            if (p.Downed || p.InAggroMentalState) return;

            __result = true;
        }
    }

    // ---------- 메카는 사회 싸움을 하지 않는다 ----------
    // 상호작용을 열면 사회 싸움(주먹다짐)까지 따라올 수 있는데,
    // 메카가 주인과 치고받는 것은 컨셉에 맞지 않는다.
    //   instance bool Pawn_InteractionsTracker.SocialFightPossible(Pawn otherPawn)
    //   → 인스턴스 메서드이므로 소유 폰은 private 필드 pawn 을 통해 얻는다.
    public static class Patch_SocialFightPossible
    {
        private static readonly AccessTools.FieldRef<Pawn_InteractionsTracker, Pawn> PawnRef =
            AccessTools.FieldRefAccess<Pawn_InteractionsTracker, Pawn>("pawn");

        public static void Postfix(Pawn_InteractionsTracker __instance, Pawn otherPawn, ref bool __result)
        {
            if (!__result) return;
            if (otherPawn == null) return;

            Pawn self = null;
            try { self = PawnRef(__instance); }
            catch { return; }

            if (self == null) return;

            if (self.RaceProps.IsMechanoid || otherPawn.RaceProps.IsMechanoid)
                __result = false;
        }
    }

    // ---------- 메카는 외모를 따지지 않는다 ----------
    // 로봇에게 사람 얼굴의 생김새는 아무 의미가 없다.
    // 바닐라 '다정다감' 특성이 추한 외모에 대한 반감을 무시하듯,
    // 메카도 상대의 외모로 사람을 평가하지 않는다.
    //   instance ThoughtState ThoughtWorker_Ugly.CurrentSocialStateInternal(Pawn pawn, Pawn other)
    //   pawn = 감정을 느끼는 쪽, other = 대상
    //   ※ Harmony 는 파라미터를 "이름"으로 매칭한다.
    //     이 메서드의 첫 인자 이름은 p 가 아니라 pawn 이므로 반드시 pawn 이어야 한다.
    public static class Patch_ThoughtWorker_Ugly
    {
        public static void Postfix(Pawn pawn, ref ThoughtState __result)
        {
            if (!__result.Active) return;
            if (pawn == null) return;

            if (pawn.RaceProps.IsMechanoid)
                __result = ThoughtState.Inactive;   // 메카는 외모 평가를 하지 않는다
        }
    }
}
