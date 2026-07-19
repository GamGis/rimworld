using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace GiverFarewellnReunion
{
    // ─────────────── 정체성 스냅샷 (genstep → 인형 전달용) ───────────────
    public class GiverIdentitySnapshot
    {
        public string name;
        public float ageBio = 20f, ageChrono = 20f;
        public int gender;
        public List<string> accDefs = new List<string>();
        public List<string> accStuffs = new List<string>();
        public List<float> accR = new List<float>(), accG = new List<float>(), accB = new List<float>(), accA = new List<float>();

        public static GiverIdentitySnapshot Capture(Pawn giver)
        {
            var s = new GiverIdentitySnapshot();
            if (giver == null) return s;
            NameSingle ns = giver.Name as NameSingle;
            s.name = (ns != null) ? ns.Name : giver.LabelShortCap;
            if (giver.ageTracker != null)
            {
                s.ageBio = giver.ageTracker.AgeBiologicalYearsFloat;
                s.ageChrono = giver.ageTracker.AgeChronologicalYearsFloat;
            }
            s.gender = (int)giver.gender;
            if (giver.apparel != null && giver.apparel.WornApparel != null)
            {
                foreach (Apparel ap in giver.apparel.WornApparel)
                {
                    s.accDefs.Add(ap.def.defName);
                    s.accStuffs.Add(ap.Stuff != null ? ap.Stuff.defName : "null");
                    Color col = ap.DrawColor;
                    s.accR.Add(col.r); s.accG.Add(col.g); s.accB.Add(col.b); s.accA.Add(col.a);
                }
            }
            return s;
        }
    }

    // ─────────────── 인형 정체성 comp (세이브 저장) ───────────────
    public class CompProperties_WornDollIdentity : CompProperties
    {
        public CompProperties_WornDollIdentity() { compClass = typeof(CompWornDollIdentity); }
    }

    public class CompWornDollIdentity : ThingComp
    {
        public bool hasIdentity;
        public string giverName;
        public float ageBio = 20f, ageChrono = 20f;
        public int gender;
        public List<string> accDefs = new List<string>();
        public List<string> accStuffs = new List<string>();
        public List<float> accR = new List<float>(), accG = new List<float>(), accB = new List<float>(), accA = new List<float>();

        public void Load(GiverIdentitySnapshot s)
        {
            if (s == null) return;
            hasIdentity = true;
            giverName = s.name; ageBio = s.ageBio; ageChrono = s.ageChrono; gender = s.gender;
            accDefs = s.accDefs; accStuffs = s.accStuffs;
            accR = s.accR; accG = s.accG; accB = s.accB; accA = s.accA;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref hasIdentity, "hasIdentity", false);
            Scribe_Values.Look(ref giverName, "giverName");
            Scribe_Values.Look(ref ageBio, "ageBio", 20f);
            Scribe_Values.Look(ref ageChrono, "ageChrono", 20f);
            Scribe_Values.Look(ref gender, "gender", 0);
            Scribe_Collections.Look(ref accDefs, "accDefs", LookMode.Value);
            Scribe_Collections.Look(ref accStuffs, "accStuffs", LookMode.Value);
            Scribe_Collections.Look(ref accR, "accR", LookMode.Value);
            Scribe_Collections.Look(ref accG, "accG", LookMode.Value);
            Scribe_Collections.Look(ref accB, "accB", LookMode.Value);
            Scribe_Collections.Look(ref accA, "accA", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (accDefs == null) accDefs = new List<string>();
                if (accStuffs == null) accStuffs = new List<string>();
                if (accR == null) accR = new List<float>();
                if (accG == null) accG = new List<float>();
                if (accB == null) accB = new List<float>();
                if (accA == null) accA = new List<float>();
            }
        }

        // 저장된 정체성으로 새 기버 생성 (정체성 없으면 랜덤)
        // 폴백용 하드코딩 이름 풀 — Keyed 'WB_FnR_GiverNames' 가 없을 때만 사용
        private static readonly string[] NewGiverNames = new string[]
        {
            "새벽", "봄", "별", "노을", "구름", "이슬", "바람", "하늘", "달빛",
            "꽃잎", "햇살", "안개", "서리", "물결", "가람", "다솜", "하람", "미르"
        };

        // Keyed 파일의 'WB_FnR_GiverNames'(쉼표 구분)에서 임의 이름을 뽑는다.
        // 키가 없거나 비면 하드코딩 폴백. → 이름 추가/번역이 XML만으로 가능.
        private static string PickRandomGiverName()
        {
            try
            {
                if ("WB_FnR_GiverNames".CanTranslate())
                {
                    string raw = "WB_FnR_GiverNames".Translate().ToString();
                    if (!raw.NullOrEmpty())
                    {
                        List<string> names = raw.Split(',')
                            .Select(s => s.Trim())
                            .Where(s => s.Length > 0)
                            .ToList();
                        if (names.Count > 0) return names.RandomElement();
                    }
                }
            }
            catch (Exception e) { Log.Warning("[GiverFnR] 이름 Keyed 파싱 실패, 폴백 사용: " + e.Message); }
            return NewGiverNames.RandomElement();
        }

        // 해진 인형으로 '새로운' 기버를 데려온다. 정체성 계승 없이 완전히 새 개체 —
        // 임의의 이름, 임의의 외모/나이, 각별(Bond) 없음. 새 인연은 플레이어가 직접 쌓아간다.
        public Pawn CreateInheritedGiver(Pawn userForLocation, Map map, IntVec3 near)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("WB_Giver");
            if (kind == null) { Log.Error("[GiverFnR] PawnKindDef 'WB_Giver' 없음."); return null; }

            bool hasGenders = kind.race != null && kind.race.race != null && kind.race.race.hasGenders;

            var req = new PawnGenerationRequest(kind, Faction.OfPlayer, PawnGenerationContext.NonPlayer, -1, true);
            if (!hasGenders) req.FixedGender = Gender.None;
            req.CanGeneratePawnRelations = false;
            req.ForceGenerateNewPawn = true;

            Pawn giver = PawnGenerator.GeneratePawn(req);
            if (giver == null) return null;

            // 임의의 이름 부여 (기버는 자동 이름이 없으므로 직접)
            giver.Name = new NameSingle(PickRandomGiverName());

            IntVec3 cell = (near.IsValid && near.InBounds(map))
                ? CellFinder.RandomClosewalkCellNear(near, map, 2, null)
                : CellFinder.RandomCell(map);
            GenSpawn.Spawn(giver, cell, map, WipeMode.VanishOrMoveAside);

            if (giver.Faction != Faction.OfPlayer) giver.SetFaction(Faction.OfPlayer);
            // 각별(Bond) 맺지 않음 — 의도적으로 새 인연으로 시작

            return giver;
        }

        private void RestoreAccessories(Pawn giver)
        {
            if (accDefs == null || accStuffs == null) return;
            if (giver.apparel == null) giver.apparel = new Pawn_ApparelTracker(giver);
            int n = Mathf.Min(accDefs.Count, accStuffs.Count);
            for (int i = 0; i < n; i++)
            {
                try
                {
                    ThingDef apparelDef = DefDatabase<ThingDef>.GetNamed(accDefs[i], false);
                    if (apparelDef == null || apparelDef.apparel == null) continue;
                    if (!giver.apparel.CanWearWithoutDroppingAnything(apparelDef)) continue;

                    ThingDef stuff = null;
                    if (apparelDef.stuffCategories != null && apparelDef.stuffCategories.Any())
                    {
                        if (accStuffs[i] != null && accStuffs[i] != "null")
                            stuff = DefDatabase<ThingDef>.GetNamed(accStuffs[i], false);
                        if (stuff == null) stuff = GenStuff.DefaultStuffFor(apparelDef);
                    }

                    Apparel apparel = ThingMaker.MakeThing(apparelDef, stuff) as Apparel;
                    if (apparel == null) continue;

                    CompQuality cq = apparel.AllComps != null ? apparel.AllComps.OfType<CompQuality>().FirstOrDefault() : null;
                    if (cq != null) cq.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);

                    if (i < accR.Count && i < accG.Count && i < accB.Count && i < accA.Count
                        && apparel.GetComp<CompColorable>() != null)
                        apparel.DrawColor = new Color(accR[i], accG[i], accB[i], accA[i]);

                    giver.apparel.Wear(apparel, true, false);
                }
                catch (Exception ex)
                {
                    Log.Warning("[GiverFnR] 인형 장신구 복원 예외(" + accDefs[i] + "): " + ex.Message);
                }
            }
        }
    }

    // ─────────────── 사용 효과: 새 기버 탄생 ───────────────
    public class CompProperties_UseEffectWornDoll : CompProperties_UseEffect
    {
        public CompProperties_UseEffectWornDoll() { compClass = typeof(CompUseEffect_WornDoll); }
    }

    public class CompUseEffect_WornDoll : CompUseEffect
    {
        public override void DoEffect(Pawn usedBy)
        {
            Map map = (usedBy != null && usedBy.Spawned) ? usedBy.Map : parent.MapHeld;
            if (map == null) return;
            IntVec3 near = (usedBy != null && usedBy.Spawned) ? usedBy.Position : parent.PositionHeld;

            CompWornDollIdentity idComp = parent.GetComp<CompWornDollIdentity>();
            Pawn giver = (idComp != null) ? idComp.CreateInheritedGiver(usedBy, map, near) : null;
            if (giver == null)
            {
                Messages.Message("WB_FnR_CreateGiverFailed".Translate(), usedBy, MessageTypeDefOf.RejectInput, false);
                return;
            }

            string userLabel = (usedBy != null) ? usedBy.LabelShort : "WB_FnR_Someone".Translate();
            Find.LetterStack.ReceiveLetter(
                "WB_FnR_NewBondLabel".Translate(),
                "WB_FnR_NewBondDescWithUser".Translate(userLabel, giver.LabelShort),
                LetterDefOf.PositiveEvent,
                new LookTargets(giver));

            for (int i = 0; i < 5; i++)
                FleckMaker.ThrowMetaIcon(giver.Position, map, FleckDefOf.Heart);
            CameraJumper.TryJump(giver);

            if (!parent.Destroyed) parent.Destroy(DestroyMode.Vanish);
        }

        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (DefDatabase<PawnKindDef>.GetNamedSilentFail("WB_Giver") == null)
                return "WB_FnR_GiverRaceNotFound".Translate();
            return true;
        }
    }

    // ─────────────── 근접 시 이야기 창 (1회) ───────────────
    public class CompProperties_ApproachDialog : CompProperties
    {
        public float radius = 3.5f;
        public string title = "잊혀진 안식처";
        public string text = "...";
        public CompProperties_ApproachDialog() { compClass = typeof(CompApproachDialog); }
    }

    public class CompApproachDialog : ThingComp
    {
        private bool shown;
        public CompProperties_ApproachDialog Props { get { return (CompProperties_ApproachDialog)props; } }

        public override void CompTickRare()
        {
            base.CompTickRare();
            if (shown || !parent.Spawned) return;
            Map map = parent.Map;
            if (map == null) return;

            float r2 = Props.radius * Props.radius;
            foreach (Pawn col in map.mapPawns.FreeColonistsSpawned)
            {
                if (col.Position.DistanceToSquared(parent.Position) <= r2)
                {
                    shown = true;
                    string body = Props.text != null ? Props.text.Replace("\\n", "\n") : "";
                    Find.WindowStack.Add(new Dialog_MessageBox(body, null, null, null, null, Props.title));
                    break;
                }
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref shown, "shown", false);
        }
    }
}
