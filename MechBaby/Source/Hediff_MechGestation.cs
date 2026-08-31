using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechBaby
{
    // 메카노이드의 인공 자궁 임신 상태.
    // 친부/친모 또는 바닐라 배아 유전자 묶음을 저장하는 메카노이드 임신 상태.
    public class Hediff_MechGestation : HediffWithComps
    {
        public Pawn father;          // 정자 제공자 (유전자 원천)
        public Pawn mother;          // ovum donor / biological mother
        public GeneSet embryoGeneSet; // vanilla embryo gene set

        // 친부 기반 제노타입/유전자 (출산 시 사용)
        public XenotypeDef xenotype;
        public string xenotypeName;
        public XenotypeIconDef iconDef;

        // 자궁 티어 (출산 시 신생아 효과 결정)
        public int wombTier = 1;
        public WombTierExtension wombTierExt;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref father, "father");
            Scribe_References.Look(ref mother, "mother");
            Scribe_Deep.Look(ref embryoGeneSet, "embryoGeneSet");
            Scribe_Defs.Look(ref xenotype, "xenotype");
            Scribe_Values.Look(ref xenotypeName, "xenotypeName");
            Scribe_Defs.Look(ref iconDef, "iconDef");
            Scribe_Values.Look(ref wombTier, "wombTier", 1);
        }

        private CompProperties_CanGestate GestationProps
            => pawn.def.GetModExtension<CompProperties_CanGestate>();

        private WombTierExtension WombExt
        {
            get
            {
                if (wombTierExt == null)
                {
                    wombTierExt = ResolveWombTierExtension(wombTier);
                }
                return wombTierExt;
            }
        }

        public static WombTierExtension ResolveWombTierExtension(int tier)
        {
            string defName;
            switch (tier)
            {
                case 2:
                    defName = "MechBaby_BionicWombItem";
                    break;
                case 3:
                    defName = "MechBaby_ArchotechWombItem";
                    break;
                default:
                    defName = "MechBaby_ArtificialWombItem";
                    break;
            }

            return DefDatabase<ThingDef>
                .GetNamedSilentFail(defName)
                ?.GetModExtension<WombTierExtension>();
        }

        private float GestationDays
            => WombExt?.gestationDays ?? GestationProps?.gestationDays ?? 18f;

        // 임신 총 tick 수
        private int GestationTicks => (int)(GestationDays * 60000f);

        // 진행도 (0.0 ~ 1.0) - severity를 직접 계산
        private float Progress
        {
            get
            {
                if (GestationTicks <= 0) return 0f;
                return Mathf.Clamp01((float)ageTicks / GestationTicks);
            }
        }

        public override void Tick()
        {
            base.Tick();
            float prog = Progress;

            // 외부(에디터 등)에서 Severity를 강제로 올렸다면 ageTicks 동기화
            // → 디버그 모드로 빨리 감기 가능
            if (Severity > prog + 0.01f)
            {
                ageTicks = (int)(Severity * GestationTicks);
                prog = Progress;
            }

            // 림월드는 severity=0인 hediff를 자동 제거하므로 최소 0.001 보장
            Severity = Mathf.Max(0.001f, prog);

            if (prog >= 1f && pawn.Spawned)
            {
                TransitionToReadyToBirth();
            }
        }

        // 임신 만료 → 출산 준비 상태로 전환
        private void TransitionToReadyToBirth()
        {
            HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
            if (readyDef == null)
            {
                // 안전 폴백: 정의 없으면 직접 출산
                GiveBirth();
                return;
            }

            // ReadyToBirth hediff 부착 + 정보 인계
            BodyPartRecord abdomen = JobDriver_InstallWomb.FindGestationSite(pawn);
            Hediff_ReadyToBirth readyHediff = (Hediff_ReadyToBirth)HediffMaker.MakeHediff(
                readyDef, pawn, abdomen);
            readyHediff.TransferFrom(this);
            pawn.health.AddHediff(readyHediff);

            // 알림
            Pawn overseer = pawn.GetOverseer();
            Messages.Message(
                "MechBaby_ReadyToBirthMessage".Translate(pawn.LabelShort),
                pawn, MessageTypeDefOf.PositiveEvent);

            // 임신 hediff 제거
            pawn.health.RemoveHediff(this);
        }

        // ============================================================
        //  부모 정보 설정 (수술 또는 Try for Baby에서 호출)
        // ============================================================
        public void SetFather(Pawn fatherPawn)
        {
            father = fatherPawn;
            CacheXenotypeFrom(fatherPawn);
        }

        public void SetParentsFromEmbryo(HumanEmbryo embryo)
        {
            if (embryo == null) return;
            mother = embryo.Mother;
            father = embryo.Father;
            embryoGeneSet = embryo.GeneSet;
            CacheXenotypeFrom(father ?? mother);
        }

        private void CacheXenotypeFrom(Pawn pawn)
        {
            if (pawn?.genes == null) return;
            xenotype = pawn.genes.Xenotype;
            xenotypeName = pawn.genes.xenotypeName;
            iconDef = pawn.genes.iconDef;
        }

        // 자궁 티어 설정 (이식된 자궁의 익스텐션 정보)
        public void SetWombTier(WombTierExtension ext)
        {
            wombTierExt = ext;
            wombTier = ext?.tier ?? 1;
        }

        // ============================================================
        //  출산 로직 — public static으로 분리 (ReadyToBirth에서도 호출)
        // ============================================================
        public static void DoBirth(Pawn mech, Pawn father,
            XenotypeDef xenotype, string xenotypeName, XenotypeIconDef iconDef,
            WombTierExtension wombTierExt, Hediff hediffToRemove)
        {
            DoBirth(mech, father, null, xenotype, xenotypeName, iconDef, null, wombTierExt, hediffToRemove);
        }

        public static void DoBirth(Pawn mech, Pawn father, Pawn mother,
            XenotypeDef xenotype, string xenotypeName, XenotypeIconDef iconDef,
            GeneSet embryoGeneSet, WombTierExtension wombTierExt, Hediff hediffToRemove)
        {
            // HumanEmbryo.GeneSet already contains the inherited germline genes.
            // Leaving the xenotype unset lets PawnGenerator roll an unrelated xenotype.
            bool hasEmbryoGenes = embryoGeneSet?.GenesListForReading?.Count > 0;
            XenotypeDef babyXenotype = hasEmbryoGenes ? XenotypeDefOf.Baseliner : xenotype;

            List<GeneDef> endogenes = null;
            if (hasEmbryoGenes)
            {
                endogenes = new List<GeneDef>(embryoGeneSet.GenesListForReading);
            }
            else if (father?.genes != null)
            {
                endogenes = new List<GeneDef>();
                foreach (Gene g in father.genes.Endogenes)
                {
                    endogenes.Add(g.def);
                }
            }

            Pawn geneticParent = GetBirthKindParent(mother, father);

            // 아기에게 쓸 kind.
            //
            // HAR 종족이 `reproduction.childKindDef` 로 아이 전용 kind 를 선언했다면 그것을 쓴다.
            // 부모가 습격자나 마을 주민 계열일 때 그 kind 로 신생아를 찍으면 생성이 실패하거나
            // 무기·의복이 붙은 아기가 나온다(커뮤니티 제보: 드라고니안 혼혈 배아 출산 불가).
            //
            // 바닐라 인간이면 부모 kind 를 물려주지 않고 정착민으로 고정한다.
            //
            // [왜 바닐라와 다르게 가는가] 바닐라 `PregnancyUtility.ApplyBirthOutcome` 은
            // `geneticMother?.kindDef ?? Colonist` 로 어머니 kind 를 그대로 물려준다. 그래서
            // 해적 어머니의 아기는 해적 kind 로 태어나고 그 라벨이 직업 자리에 뜬다.
            // 이 모드는 배아와 정자를 수감자에게서 얻는 흐름이 표준이라 그 경우가 바닐라보다
            // 훨씬 잦다. 정착지에서 태어나 정착지에서 자라는 아이가 해적으로 표시되는 쪽이
            // 더 어색하므로 여기서는 정착민으로 고정한다(사용자 제보).
            //
            // 모드 종족은 kind 가 종족 렌더링·백스토리와 묶여 있으므로 종전대로 부모 kind 를 쓴다.
            PawnKindDef babyKind =
                HarReproductionBridge.ChildKindFor(geneticParent)
                ?? (geneticParent != null && geneticParent.def != ThingDefOf.Human
                        ? geneticParent.kindDef
                        : PawnKindDefOf.Colonist);

            // 아이 생성 (신생아)
            PawnGenerationRequest request = new PawnGenerationRequest(
                kind: babyKind,  // biological parent race
                // 세력을 반드시 넘겨야 한다. 빠지면 faction 이 null 로 생성되고,
                // `Designator_Adopt` 가 `t.Faction != Faction.OfPlayer` 에서 통과해
                // 자기 아이를 입양해야 하는 상태가 된다(사용자 제보).
                faction: mech.Faction,
                context: PawnGenerationContext.NonPlayer,
                forceGenerateNewPawn: true,
                allowDowned: true,
                canGeneratePawnRelations: false,
                colonistRelationChanceFactor: 0f,
                fixedBirthName: null,
                fixedLastName: ((father ?? mother)?.Name as NameTriple)?.Last,
                developmentalStages: DevelopmentalStage.Newborn,
                forcedXenotype: babyXenotype,
                forcedEndogenes: endogenes,
                forcedXenogenes: null,
                allowFood: false,
                forceNoIdeo: false
            );

            // 아기가 스폰되기 전 구간.
            //
            // [왜 따로 감싸는가] 타 종족 모드의 혼혈 배아처럼 예상 밖 조합에서는
            // `GeneratePawn` 자체가 예외를 던질 수 있다(커뮤니티 제보: 드래고니안 혼혈).
            // 여기서 실패하면 아기는 만들어지지 않았으므로 **임신 상태를 지우면 안 된다.**
            // 지우면 임신이 조용히 사라져 플레이어가 무슨 일이 있었는지 알 수 없다.
            // 상태를 남기고 오류만 기록해, 자궁 적출(임신 중단)로 빠져나갈 수 있게 둔다.
            Pawn baby;
            try
            {
                baby = Verse.PawnGenerator.GeneratePawn(request);
            }
            catch (System.Exception exception)
            {
                Log.Error(
                    "[MechBaby] 아기 생성에 실패했다. 임신 상태는 그대로 두므로 "
                    + "자궁 적출로 중단할 수 있다: " + exception);
                Messages.Message(
                    "MechBaby_BirthFailed".Translate(mech.LabelShortCap),
                    mech,
                    MessageTypeDefOf.NegativeEvent,
                    false);
                return;
            }

            if (baby == null)
            {
                Log.Error(
                    "[MechBaby] 아기 생성이 null 을 돌려주었다. 임신 상태는 유지한다.");
                Messages.Message(
                    "MechBaby_BirthFailed".Translate(mech.LabelShortCap),
                    mech,
                    MessageTypeDefOf.NegativeEvent,
                    false);
                return;
            }

            // 스폰 전 준비 구간. 아직 아기는 맵에 없다.
            //
            // 여기서 예외가 나면 아기가 세상에 나오지 않은 것이므로, 위와 같은 이유로
            // 임신 상태를 지우지 않고 실패로 끝낸다. 만들다 만 폰은 정리한다.
            try
            {
                // 가족 관계 등록.
                //
                // `ParentRelationUtility.GetParent` 는 Parent 관계 중 성별이 정확히 일치하는
                // **첫 번째** 폰을 돌려준다. 메카노이드 종족은 hasGenders=false 라 성별이 None
                // 이므로 어머니 칸에도 아버지 칸에도 잡히지 않고 일반 부모로만 남는다. 따라서
                // 아래 순서는 어느 칸에도 영향을 주지 않으며, 유전 부모가 각자 제 칸을 가져간다.
                //
                // 캐릭터 에디터 같은 외부 도구가 성별 없는 부모를 아버지 칸에 밀어넣는 경우가
                // 있으나 그쪽 동작이며, 게임 내 표시는 정상이다.
                AddParentRelationSafe(baby, father);
                AddParentRelationSafe(baby, mech);
                AddParentRelationSafe(baby, mother);

                // ===== 양쪽에 표시용 Hediff 부여 (영구) =====
                HediffDef bornDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_BornFromMech");
                if (bornDef != null)
                {
                    Hediff_LinkedPawn bornHediff = (Hediff_LinkedPawn)HediffMaker.MakeHediff(bornDef, baby);
                    bornHediff.AddLinkedPawn(mech);
                    baby.health.AddHediff(bornHediff);
                }

                HediffDef parentDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_Parent");
                if (parentDef != null)
                {
                    Hediff_LinkedPawn existing = mech.health.hediffSet
                        .GetFirstHediffOfDef(parentDef) as Hediff_LinkedPawn;
                    if (existing != null)
                    {
                        existing.AddLinkedPawn(baby);
                    }
                    else
                    {
                        BodyPartRecord abdomen = JobDriver_InstallWomb.FindGestationSite(mech);
                        Hediff_LinkedPawn parentHediff = (Hediff_LinkedPawn)HediffMaker.MakeHediff(
                            parentDef, mech, abdomen);
                        parentHediff.AddLinkedPawn(baby);
                        mech.health.AddHediff(parentHediff);
                    }
                }

                // ===== 자궁 티어별 신생아 효과 적용 =====
                ApplyWombTierEffects(baby, wombTierExt);

                // 출산 위치에 스폰
                GenSpawn.Spawn(baby, mech.Position, mech.Map);
            }
            catch (System.Exception exception)
            {
                Log.Error(
                    "[MechBaby] 출산 준비 중 예외가 발생했다. 아기가 아직 나오지 않았으므로 "
                    + "임신 상태는 유지한다. 자궁 적출로 중단할 수 있다: " + exception);
                if (!baby.Spawned && !baby.Destroyed)
                {
                    baby.Destroy(DestroyMode.Vanish);
                }

                Messages.Message(
                    "MechBaby_BirthFailed".Translate(mech.LabelShortCap),
                    mech,
                    MessageTypeDefOf.NegativeEvent,
                    false);
                return;
            }

            // 여기서부터는 아기가 이미 존재한다.
            //
            // [왜 finally 로 감싸는가] 아래 단계(수유, 무드, 알림) 중 하나라도 예외를 던지면
            // 임신 hediff 가 남아 있는 채로 빠져나가고, 그 상태로 다시 출산을 시도하면
            // **아기가 한 번 더 생성된다.** 타 종족 모드가 얽히면 여기서 예외가 날 수 있다.
            // 아기가 나온 이상 임신은 끝난 것이므로 무슨 일이 있어도 hediff 는 지운다.
            try
            {

            // 수유. 바닐라는 `PregnancyUtility.ApplyBirthOutcome` 에서 산모에게
            // Lactating 을 붙이는데 이 경로에는 그 단계가 없어 아기가 이유식만 먹을 수 있었다.
            // Humanlike 게이트와 식량 소모 문제는 `Patch_MechLactation` 이 처리한다.
            if (mech.health?.hediffSet?.HasHediff(HediffDefOf.Lactating) != true)
            {
                mech.health.AddHediff(HediffDefOf.Lactating);
            }

            // 아기가 이 기체에게서 자동으로 젖을 찾게 한다. 바닐라도 출산 직후 같은 등록을 한다.
            baby.mindState?.SetAutofeeder(mech, AutofeedMode.Urgent);

            // 친부 무드 (+6)
            if (father?.needs?.mood != null)
            {
                father.needs.mood.thoughts.memories.TryGainMemory(
                    MechBabyDefOf.MechBaby_BirthedByMyMech_Mechanitor);
            }

            // 다른 정착민 무드 (+3)
            if (mech.Map != null)
            {
                foreach (Pawn p in mech.Map.mapPawns.FreeColonistsSpawned)
                {
                    if (p == father) continue;
                    if (p.needs?.mood == null) continue;
                    p.needs.mood.thoughts.memories.TryGainMemory(
                        MechBabyDefOf.MechBaby_BirthedByMech_Colonist);
                }
            }

            Messages.Message(
                "MechBaby_BirthMessage".Translate(mech.LabelShort, baby.LabelShort),
                baby, MessageTypeDefOf.PositiveEvent);

            }
            catch (System.Exception exception)
            {
                Log.Error(
                    "[MechBaby] 출산 후처리 중 예외가 발생했다. 아기는 이미 태어났으므로 "
                    + "임신 상태는 정리한다: " + exception);
            }
            finally
            {
                // 호출 측이 지정한 hediff 제거 (Gestation 또는 ReadyToBirth)
                if (hediffToRemove != null && mech.health != null)
                {
                    mech.health.RemoveHediff(hediffToRemove);
                }
            }

            // 배란 타이머 리셋 - 출산 직후 즉시 배란 방지
            // 다음 배란은 정상 주기(예: 24일) 이후 시작됨
            MapComponent_MechOvulationTracker tracker =
                mech.Map?.GetComponent<MapComponent_MechOvulationTracker>();
            tracker?.BeginNewCycle(mech);
        }

        // 내부에서 호출: 인스턴스 필드 → static 메서드로 전달
        private void GiveBirth()
        {
            DoBirth(pawn, father, mother, xenotype, xenotypeName, iconDef, embryoGeneSet, WombExt, this);
        }

        private static Pawn GetBirthKindParent(Pawn mother, Pawn father)
        {
            // HAR races use a custom ThingDef subclass. Keep their species maternal
            // without introducing a hard compile-time dependency on HAR.
            if (mother?.kindDef != null && mother.def?.GetType().FullName == "AlienRace.ThingDef_AlienRace")
            {
                return mother;
            }

            return father ?? mother;
        }

        // ============================================================
        //  자궁 티어별 신생아 효과
        // ============================================================
        private static void AddParentRelationSafe(Pawn baby, Pawn parent)
        {
            if (baby?.relations == null || parent == null || parent == baby) return;
            if (parent.relations == null) parent.relations = new Pawn_RelationsTracker(parent);
            if (baby.relations.DirectRelationExists(PawnRelationDefOf.Parent, parent)) return;
            baby.relations.AddDirectRelation(PawnRelationDefOf.Parent, parent);
        }
        public static void ApplyWombTierEffects(Pawn baby, WombTierExtension wombTierExt)
        {
            if (wombTierExt == null) return;

            // ===== 1. 메카나이트 강화 trait + backstory + hediff (T2 5%, T3 100%) =====
            if (wombTierExt.mechaniteEnhancementChance > 0
                && Rand.Chance(wombTierExt.mechaniteEnhancementChance))
            {
                // Trait — 정체성 표시
                TraitDef enhDef = DefDatabase<TraitDef>.GetNamedSilentFail("MechBaby_MechaniteEnhanced");
                if (enhDef != null && baby.story?.traits != null)
                {
                    baby.story.traits.GainTrait(new Trait(enhDef, 0, true));
                }

                // Backstory — 스킬 +2
                BackstoryDef bsDef = DefDatabase<BackstoryDef>.GetNamedSilentFail(
                    "MechBaby_Childhood_MechaniteEnhanced");
                if (bsDef != null && baby.story != null)
                {
                    baby.story.Childhood = bsDef;
                }

                // Hediff — 신체 능력 강화
                HediffDef enhHediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(
                    "MechBaby_MechaniteEnhancement");
                if (enhHediffDef != null)
                {
                    Hediff enhH = HediffMaker.MakeHediff(enhHediffDef, baby);
                    baby.health.AddHediff(enhH);
                }

                return; // 메카나이트 강화 받은 아이는 결함 없음
            }

            // ===== 2. 병약체질 trait (T1 20%, T2 5%, T3 0%) =====
            if (wombTierExt.frailtyChance > 0 && Rand.Chance(wombTierExt.frailtyChance))
            {
                TraitDef wimpDef = DefDatabase<TraitDef>.GetNamedSilentFail("Wimp");
                if (wimpDef != null && baby.story?.traits != null
                    && !baby.story.traits.HasTrait(wimpDef))
                {
                    baby.story.traits.GainTrait(new Trait(wimpDef, 0, true));
                }
            }

            // ===== 3. 신생아 질환 =====
            float totalIllness = wombTierExt.illnessMildChance
                + wombTierExt.illnessCommonChance
                + wombTierExt.illnessBadChance
                + wombTierExt.illnessSevereChance;

            if (totalIllness <= 0) return;

            // 발생 자체는 100% (총 확률 정규화하여 등급만 결정)
            float r = Rand.Value;
            float cumulative = 0f;
            string illnessTier;

            cumulative += wombTierExt.illnessMildChance / totalIllness;
            if (r < cumulative) illnessTier = "mild";
            else
            {
                cumulative += wombTierExt.illnessCommonChance / totalIllness;
                if (r < cumulative) illnessTier = "common";
                else
                {
                    cumulative += wombTierExt.illnessBadChance / totalIllness;
                    if (r < cumulative) illnessTier = "bad";
                    else illnessTier = "severe";
                }
            }

            // 등급별 hediff 후보 (없으면 skip)
            string[] candidates;
            switch (illnessTier)
            {
                case "mild":
                    candidates = new[] { "BadBack", "Cataract" };
                    break;
                case "common":
                    candidates = new[] { "BadBack", "Cataract", "Asthma", "Frail" };
                    break;
                case "bad":
                    candidates = new[] { "HeartArteryBlockage", "Asthma", "Carcinoma" };
                    break;
                case "severe":
                default:
                    candidates = new[] { "Carcinoma", "HeartArteryBlockage", "Dementia" };
                    break;
            }

            // 후보 중 실제로 존재하는 hediff에서 무작위
            List<HediffDef> validDefs = new List<HediffDef>();
            foreach (string name in candidates)
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(name);
                if (def != null) validDefs.Add(def);
            }
            if (validDefs.Count == 0) return;

            HediffDef chosen = validDefs.RandomElement();
            try
            {
                Hediff h = HediffMaker.MakeHediff(chosen, baby);
                baby.health.AddHediff(h);
            }
            catch (System.Exception e)
            {
                Log.Warning($"[MechBaby] 신생아 질환 적용 실패 ({chosen.defName}): {e.Message}");
            }
        }

        // ============================================================
        //  검사 탭 표시
        // ============================================================
        public override string LabelInBrackets
        {
            get
            {
                int daysLeft = Mathf.CeilToInt((1f - Severity) * GestationDays);
                return "MechBaby_DaysRemaining".Translate(daysLeft);
            }
        }

        public override string TipStringExtra
        {
            get
            {
                string result = base.TipStringExtra;
                if (father != null)
                {
                    result += "\n" + "MechBaby_BiologicalFather".Translate()
                        + ": " + father.LabelShort;
                }
                return result;
            }
        }
    }
}
