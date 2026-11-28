using UnityEngine;
using Verse;
using RimWorld;
using HarmonyLib;
using System.Linq;
using System.Collections.Generic;
using System;
using System.Reflection;

namespace ProductionAdjuster
{
    public class ProductionSettings : ModSettings
    {
        public Dictionary<string, float> multiDict = new Dictionary<string, float>();

        // 설정이 바뀔 때마다 올라가는 카운터.
        // 매 틱 도는 패치가 배율을 def 단위로 캐시하는데, 그 캐시를 언제 버려야 하는지 판단하는 기준이다.
        // GetVal 자체가 호출마다 "defName_type" 문자열을 새로 만들기 때문에 틱 단위로 부르면 GC 압력이 된다.
        public static int Version { get; private set; }

        public static void BumpVersion() => Version++;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref multiDict, "multiDict", LookMode.Value, LookMode.Value);
            if (multiDict == null) multiDict = new Dictionary<string, float>();
            // 불러오기로 값이 통째로 갈리므로 캐시를 무효화한다.
            BumpVersion();
        }

        public float GetVal(string defName, string type)
        {
            return multiDict.TryGetValue($"{defName}_{type}", out float v) ? v : 1.0f;
        }

        public void SetVal(string defName, string type, float val)
        {
            BumpVersion();
            multiDict[$"{defName}_{type}"] = val;
        }

        public float GetValDef(string defName, string type, float defaultVal)
        {
            string key = $"{defName}_{type}";
            return multiDict.TryGetValue(key, out float v) ? v : defaultVal;
        }

        public bool GetBiomeOn(string animalDef, string biomeDef)
        {
            return multiDict.TryGetValue($"{animalDef}_biomeOn_{biomeDef}", out float v) && v > 0.5f;
        }

        public void SetBiomeOn(string animalDef, string biomeDef, bool on)
        {
            BumpVersion();
            multiDict[$"{animalDef}_biomeOn_{biomeDef}"] = on ? 1f : 0f;
        }
    }

    public class ProductionMod : Mod
    {
        public static ProductionSettings settings;
        private string searchTerm = "";
        private string selectedDef = "";
        private Vector2 scrollPos = Vector2.zero;
        private Vector2 editorScrollPos = Vector2.zero;
        private bool biomeEditMode = false;
        private static List<BiomeDef> cachedBiomeList;
        private static List<BiomeDef> BiomeList
        {
            get
            {
                if (cachedBiomeList == null)
                    cachedBiomeList = DefDatabase<BiomeDef>.AllDefs
                        .Where(b => b.implemented && b.canBuildBase && !b.isWaterBiome)
                        .OrderBy(b => b.label).ToList();
                return cachedBiomeList;
            }
        }

        private static bool IsSelectablePawnDef(ThingDef def)
        {
            if (def?.race == null) return false;
            if (def.category != ThingCategory.Pawn) return false;
            if (def.thingClass != null && typeof(Corpse).IsAssignableFrom(def.thingClass)) return false;
            if (def.defName != null && def.defName.StartsWith("Corpse_", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        // 기버 타입 캐싱 (없으면 null)
        private static readonly Type giverCompType = AccessTools.TypeByName("seekiworks_GiverTheColonyHelper.ThingComp_GiverMedicationBag");
        // 눈소 우유 타입 캐싱 (없으면 null)
        private static readonly Type mooMilkPropsType = AccessTools.TypeByName("MooGirl.CompProperties_MooMilkable");

        public ProductionMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<ProductionSettings>();
        }

        public override string SettingsCategory() => "PA_SettingsCategory".Translate().ToString();

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            Rect searchRect = listing.GetRect(30f);
            searchTerm = Widgets.TextField(searchRect.LeftPart(0.7f), searchTerm);
            if (Widgets.ButtonText(searchRect.RightPart(0.25f), "PA_Reset".Translate())) searchTerm = "";

            Rect modeRow = listing.GetRect(28f);
            Widgets.CheckboxLabeled(modeRow.LeftPart(0.6f), "PA_ShowAllAnimals".Translate(), ref biomeEditMode);

            listing.Gap(10f);
            Rect mainRect = listing.GetRect(inRect.height - 132f);

            DrawSpeciesList(mainRect.LeftPart(0.45f));
            DrawEditor(mainRect.RightPart(0.53f));

            listing.End();
        }

        /// <summary>
        /// 맵 위의 플레이어 소속 폰 중:
        /// 1) 인간형 종족 → 생산 Comp가 있으면 표시
        /// 2) 유대 관계를 맺은 동물 → 해당 종족 전체 표시
        /// 두 경우 모두 종족(ThingDef) 단위로 중복 제거하여 목록화
        /// </summary>
        private void DrawSpeciesList(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            List<ThingDef> qualifiedDefs;

            if (biomeEditMode)
            {
                // 바이옴 편집: 바닐라+모드 동물 전체 (맵·유대·생산Comp 무관)
                qualifiedDefs = DefDatabase<ThingDef>.AllDefs
                    .Where(t => IsSelectablePawnDef(t) && t.race.Animal && !t.race.Humanlike)
                    .Where(t => searchTerm.NullOrEmpty()
                        || (t.label != null && t.label.Contains(searchTerm))
                        || t.defName.Contains(searchTerm))
                    .OrderBy(t => t.label)
                    .ToList();
            }
            else
            {
                if (Current.Game == null || Find.CurrentMap == null)
                {
                    Widgets.Label(rect.ContractedBy(10f), "PA_ConfigureInMap".Translate());
                    return;
                }

                var mapPawns = Find.CurrentMap.mapPawns.PawnsInFaction(Faction.OfPlayer);
                HashSet<string> presentSpecies = new HashSet<string>();
                HashSet<string> bondedSpecies = new HashSet<string>();
                foreach (var p in mapPawns)
                {
                    presentSpecies.Add(p.def.defName);
                    if (p.RaceProps.Animal && p.relations != null
                        && p.relations.DirectRelations.Any(r => r.def == PawnRelationDefOf.Bond))
                    {
                        bondedSpecies.Add(p.def.defName);
                    }
                }

                qualifiedDefs = DefDatabase<ThingDef>.AllDefs
                    .Where(t => IsSelectablePawnDef(t))
                    .Where(t => (t.race.Humanlike && presentSpecies.Contains(t.defName))
                             || bondedSpecies.Contains(t.defName))
                    .Where(t => HasAnyProductionComp(t))
                    .Where(t => searchTerm.NullOrEmpty()
                        || (t.label != null && t.label.Contains(searchTerm))
                        || t.defName.Contains(searchTerm))
                    .OrderBy(t => t.race.Humanlike ? 0 : 1)
                    .ThenBy(t => t.label)
                    .ToList();
            }

            Rect viewRect = new Rect(0, 0, rect.width - 25f, qualifiedDefs.Count * 32f);
            Widgets.BeginScrollView(rect, ref scrollPos, viewRect);
            float curY = 0;

            foreach (var def in qualifiedDefs)
            {
                Rect btnRect = new Rect(0, curY, viewRect.width, 30f);
                string tag = def.race.Humanlike ? "PA_Tag_Human".Translate().ToString() : "PA_Tag_Special".Translate().ToString();
                string label = $"[{tag}] {def.LabelCap}";
                if (Widgets.ButtonText(btnRect, label))
                {
                    selectedDef = def.defName;
                    editorScrollPos = Vector2.zero;
                }
                curY += 32f;
            }
            Widgets.EndScrollView();
        }

        /// <summary>
        /// 해당 ThingDef에 생산 관련 Comp가 하나라도 있는지 확인
        /// </summary>
        private bool HasAnyProductionComp(ThingDef def)
        {
            if (def.HasComp(typeof(CompMilkable))) return true;
            if (def.HasComp(typeof(CompShearable))) return true;
            if (def.HasComp(typeof(CompEggLayer))) return true;
            if (giverCompType != null && def.HasComp(giverCompType)) return true;
            // MooGirl 우유 (CompProperties_MooMilkable 기반)
            if (mooMilkPropsType != null && def.comps != null && def.comps.Any(c => mooMilkPropsType.IsInstanceOfType(c))) return true;
            // CompProperties_Spawner 기반 생산 (눈소 털, 밀리라 깃털 등)
            if (def.comps != null && def.comps.Any(c => c is CompProperties_Spawner)) return true;
            return false;
        }

        private void DrawEditor(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            if (selectedDef.NullOrEmpty()) return;

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(selectedDef);
            if (def == null) return;

            Rect outRect = rect.ContractedBy(10f);
            float viewHeight = Mathf.Max(outRect.height, EstimateEditorHeight(def));
            Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, viewHeight);

            Widgets.BeginScrollView(outRect, ref editorScrollPos, viewRect);

            Listing_Standard editor = new Listing_Standard();
            editor.Begin(viewRect);

            editor.Label("PA_Editing".Translate(def.LabelCap));
            editor.GapLine();

            if (def.race != null && def.race.Animal && !def.race.Humanlike)
            {
                DrawBiomeBlock(editor, selectedDef);
                editor.GapLine();
            }

            if (def.HasComp(typeof(CompMilkable)))
            {
                var milk = def.comps.OfType<CompProperties_Milkable>().FirstOrDefault();
                editor.Label("PA_MilkLabel".Translate(milk?.milkDef?.LabelCap ?? "PA_Fallback_MilkFuel".Translate().ToString()));
                DrawProductSliders(editor, selectedDef, "Milk");
            }

            if (def.HasComp(typeof(CompShearable)))
            {
                var shear = def.comps.OfType<CompProperties_Shearable>().FirstOrDefault();
                editor.Label("PA_WoolLabel".Translate(shear?.woolDef?.LabelCap ?? "PA_Fallback_WoolHarvest".Translate().ToString()));
                DrawProductSliders(editor, selectedDef, "Shear");
            }

            if (def.HasComp(typeof(CompEggLayer)))
            {
                var egg = def.comps.OfType<CompProperties_EggLayer>().FirstOrDefault();
                ThingDef eggDef = egg?.eggFertilizedDef ?? egg?.eggUnfertilizedDef;
                editor.Label("PA_EggLabel".Translate(eggDef?.LabelCap ?? "PA_Fallback_Egg".Translate().ToString()));
                DrawProductSliders(editor, selectedDef, "Egg");
            }

            // MooGirl 커스텀 우유
            if (mooMilkPropsType != null && def.comps != null)
            {
                var mooMilkComp = def.comps.FirstOrDefault(c => mooMilkPropsType.IsInstanceOfType(c));
                if (mooMilkComp != null)
                {
                    // milkDef 필드에서 생산물 이름 가져오기
                    var milkDefField = AccessTools.Field(mooMilkPropsType, "milkDef");
                    var milkDef = milkDefField?.GetValue(mooMilkComp) as ThingDef;
                    editor.Label("PA_MilkLabel".Translate(milkDef?.LabelCap ?? "PA_Fallback_Milk".Translate().ToString()));
                    DrawProductSliders(editor, selectedDef, "MooMilk");
                }
            }

            if (giverCompType != null && def.HasComp(giverCompType))
            {
                editor.Label("PA_GiverHerbalTea".Translate());
                // 허브티는 Job 기반 생산이라 생산량 조절 불가, 속도만 조절
                float speed = settings.GetVal(selectedDef, "GiverTeaSpeed");
                editor.Label("PA_GatherSpeed".Translate(speed.ToString("F1")));
                settings.SetVal(selectedDef, "GiverTeaSpeed", editor.Slider(speed, 1.0f, 10.0f));
                editor.Gap(10f);
            }

            // CompProperties_Spawner 기반 생산 (눈소 털/우유, 밀리라 깃털 등)
            if (def.comps != null)
            {
                int spawnerIdx = 0;
                foreach (var comp in def.comps.OfType<CompProperties_Spawner>())
                {
                    string productLabel = comp.thingToSpawn?.LabelCap ?? "PA_Fallback_Product".Translate().ToString();
                    editor.Label("PA_ProductLabel".Translate(productLabel));
                    DrawProductSliders(editor, selectedDef, $"Spawner{spawnerIdx}");
                    spawnerIdx++;
                }
            }

            editor.End();
            Widgets.EndScrollView();
        }

        private float EstimateEditorHeight(ThingDef def)
        {
            float height = 70f;

            if (def.race != null && def.race.Animal && !def.race.Humanlike)
            {
                height += 120f;
                int mode = Mathf.RoundToInt(settings.GetValDef(def.defName, "biomeMode", 0f));
                if (mode == 2) height += BiomeList.Count * 28f;
                if (mode != 0) height += 50f;
            }

            if (def.HasComp(typeof(CompMilkable))) height += 95f;
            if (def.HasComp(typeof(CompShearable))) height += 95f;
            if (def.HasComp(typeof(CompEggLayer))) height += 95f;

            if (mooMilkPropsType != null && def.comps != null && def.comps.Any(c => mooMilkPropsType.IsInstanceOfType(c)))
                height += 95f;

            if (giverCompType != null && def.HasComp(giverCompType))
                height += 75f;

            if (def.comps != null)
                height += def.comps.OfType<CompProperties_Spawner>().Count() * 95f;

            return height + 40f;
        }

        private void DrawBiomeBlock(Listing_Standard l, string defName)
        {
            l.Label("PA_SpawnBiomeHeader".Translate());
            int mode = Mathf.RoundToInt(settings.GetValDef(defName, "biomeMode", 0f));

            if (l.RadioButton("PA_Biome_Default".Translate(), mode == 0)) settings.SetVal(defName, "biomeMode", 0f);
            if (l.RadioButton("PA_Biome_All".Translate(), mode == 1)) settings.SetVal(defName, "biomeMode", 1f);
            if (l.RadioButton("PA_Biome_Specific".Translate(), mode == 2)) settings.SetVal(defName, "biomeMode", 2f);

            if (mode == 2)
            {
                foreach (var biome in BiomeList)
                {
                    bool on = settings.GetBiomeOn(defName, biome.defName);
                    bool cur = on;
                    l.CheckboxLabeled("    " + biome.LabelCap, ref cur);
                    if (cur != on) settings.SetBiomeOn(defName, biome.defName, cur);
                }
            }

            if (mode != 0)
            {
                float common = settings.GetValDef(defName, "biomeCommon", 1f);
                l.Label("PA_SpawnFreq".Translate(common.ToString("F2")));
                settings.SetVal(defName, "biomeCommon", l.Slider(common, 0.1f, 2.0f));
            }
            l.Gap(6f);
        }

        private void DrawProductSliders(Listing_Standard l, string defName, string type)
        {
            float amount = settings.GetVal(defName, type + "Amount");
            l.Label("PA_Yield".Translate(amount.ToString("F1")));
            settings.SetVal(defName, type + "Amount", l.Slider(amount, 1.0f, 10.0f));

            float speed = settings.GetVal(defName, type + "Speed");
            l.Label("PA_ProdSpeed".Translate(speed.ToString("F1")));
            settings.SetVal(defName, type + "Speed", l.Slider(speed, 1.0f, 10.0f));
            l.Gap(10f);
        }
    }

    [StaticConstructorOnStartup]
    public static class ProductionHarmonyInit
    {
        private static void TryPatch(
            Harmony harmony,
            MethodBase target,
            HarmonyMethod prefix = null,
            HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null,
            string label = null)
        {
            if (target == null)
            {
                Log.Warning($"[ProductionAdjuster] Patch target not found: {label ?? "unknown"}");
                return;
            }

            try
            {
                harmony.Patch(target, prefix, postfix, transpiler);
            }
            catch (Exception e)
            {
                string targetName = label ?? $"{target.DeclaringType?.FullName}.{target.Name}";
                Log.Warning($"[ProductionAdjuster] Failed to patch {targetName}: {e}");
            }
        }

        static ProductionHarmonyInit()
        {
            var harmony = new Harmony("GG.ProductionAdjuster.FinalFix");

            // 바이옴 무관 등장 패치 (BiomeDef.CommonalityOfAnimal Postfix)
            var biomePostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.BiomeCommonalityPostfix));
            TryPatch(harmony, AccessTools.Method(typeof(BiomeDef), "CommonalityOfAnimal"), postfix: biomePostfix,
                label: "BiomeDef.CommonalityOfAnimal");

            var amountPostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.AmountPostfix));
            TryPatch(harmony, AccessTools.PropertyGetter(typeof(CompMilkable), "ResourceAmount"), postfix: amountPostfix,
                label: "CompMilkable.ResourceAmount getter");
            TryPatch(harmony, AccessTools.PropertyGetter(typeof(CompShearable), "ResourceAmount"), postfix: amountPostfix,
                label: "CompShearable.ResourceAmount getter");

            var speedPostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.UniversalSpeedPostfix));
            TryPatch(harmony, AccessTools.Method(typeof(CompHasGatherableBodyResource), "CompTick"), postfix: speedPostfix,
                label: "CompHasGatherableBodyResource.CompTick");

            var eggProduceMethod = AccessTools.Method(typeof(CompEggLayer), "ProduceEgg")
                                ?? AccessTools.Method(typeof(CompEggLayer), "TryProduceEgg");
            if (eggProduceMethod != null)
            {
                var eggAmountPrefix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.EggProducePrefix));
                var eggAmountPostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.EggProducePostfix));
                TryPatch(harmony, eggProduceMethod, prefix: eggAmountPrefix, postfix: eggAmountPostfix,
                    label: "CompEggLayer.ProduceEgg/TryProduceEgg");
            }

            TryPatch(harmony, AccessTools.Method(typeof(CompEggLayer), "CompTick"),
                postfix: new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.EggSpeedPostfix)),
                label: "CompEggLayer.CompTick");

            Type giverCompType = AccessTools.TypeByName("seekiworks_GiverTheColonyHelper.ThingComp_GiverMedicationBag");
            if (giverCompType != null)
            {
                // 기버는 ResourceAmount 속성이 없으므로 생산량 패치 불가 (Job 기반 생산)

                // pickedHerbs 필드를 캐싱
                SharedPatchLogic.giverPickedHerbsField = AccessTools.Field(giverCompType, "pickedHerbs");

                if (SharedPatchLogic.giverPickedHerbsField != null)
                {
                    var giverPrefix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.GiverSpeedPrefix));
                    var giverPostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.GiverSpeedPostfix));
                    TryPatch(harmony, AccessTools.Method(giverCompType, "CompTick"), prefix: giverPrefix, postfix: giverPostfix,
                        label: "GiverMedicationBag.CompTick");
                }
            }

            // CompSpawner 패치 — 생산량과 속도 조절
            var spawnerTickMethod = AccessTools.Method(typeof(CompSpawner), "TryDoSpawn");
            if (spawnerTickMethod != null)
            {
                var spawnerPrefix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.SpawnerTryDoSpawnPrefix));
                var spawnerPostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.SpawnerTryDoSpawnPostfix));
                TryPatch(harmony, spawnerTickMethod, prefix: spawnerPrefix, postfix: spawnerPostfix,
                    label: "CompSpawner.TryDoSpawn");
            }

            // CompSpawner 속도 조절 — ticksUntilSpawn 가속
            var spawnerCompTickMethod = AccessTools.Method(typeof(CompSpawner), "CompTick");
            if (spawnerCompTickMethod != null)
            {
                var spawnerSpeedPostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.SpawnerSpeedPostfix));
                TryPatch(harmony, spawnerCompTickMethod, postfix: spawnerSpeedPostfix,
                    label: "CompSpawner.CompTick");
            }

            // MooGirl 우유 패치 — CompHasGatherableBodyResource를 상속하는 경우 처리
            Type mooMilkCompType = AccessTools.TypeByName("MooGirl.CompMooMilkable");
            if (mooMilkCompType != null)
            {
                // ResourceAmount 패치 (생산량) — MooGirl은 float 반환이므로 별도 Postfix 사용
                var mooAmountGetter = AccessTools.PropertyGetter(mooMilkCompType, "ResourceAmount");
                if (mooAmountGetter != null)
                {
                    var mooAmountPostfix = new HarmonyMethod(typeof(SharedPatchLogic), nameof(SharedPatchLogic.MooAmountPostfix));
                    TryPatch(harmony, mooAmountGetter, postfix: mooAmountPostfix,
                        label: "MooGirl.CompMooMilkable.ResourceAmount getter");
                }

                // CompTick 패치 (속도) — CompHasGatherableBodyResource 상속 시 기존 패치로 커버
                // 별도로 fullness 기반 속도 조절
                SharedPatchLogic.mooMilkCompType = mooMilkCompType;
                var mooCompTickMethod = AccessTools.Method(mooMilkCompType, "CompTick");
                if (mooCompTickMethod != null)
                {
                    // 상속받은 메서드면 실제 선언된 타입의 메서드로 교체
                    if (mooCompTickMethod.DeclaringType != mooMilkCompType)
                    {
                        mooCompTickMethod = AccessTools.DeclaredMethod(
                            mooCompTickMethod.DeclaringType, "CompTick");
                    }
    
                    var mooSpeedPostfix = new HarmonyMethod(typeof(SharedPatchLogic), 
                        nameof(SharedPatchLogic.MooMilkSpeedPostfix));
                    TryPatch(harmony, mooCompTickMethod, postfix: mooSpeedPostfix,
                        label: "MooGirl.CompMooMilkable.CompTick");
                }
            }
        }
    }

    public static class SharedPatchLogic
    {
        private const int CheckInterval = 2500; // 1시간 주기

        // MooGirl 우유 Comp 타입 캐시
        public static Type mooMilkCompType;

        /// <summary>
        /// 패치 적용 대상 판별:
        /// - 인간형 종족 → 항상 적용
        /// - 동물 → 유대 관계가 있는 경우만 적용
        /// </summary>
        private static bool IsValid(Pawn p)
        {
            if (p == null) return false;
            if (p.RaceProps.Humanlike) return true;
            return p.relations?.DirectRelations.Any(r => r.def == PawnRelationDefOf.Bond) ?? false;
        }

        /// <summary>
        /// 바이옴 무관 등장: 원래 그 바이옴에 안 사는 동물(__result==0)이고
        /// 설정에서 켜져 있으면 등장 빈도를 부여. 원래 서식지 분포는 안 건드림.
        /// </summary>
        public static void BiomeCommonalityPostfix(BiomeDef __instance, PawnKindDef animalDef, ref float __result)
        {
            if (__result > 0f) return;
            if (animalDef?.race == null) return;
            var s = ProductionMod.settings;
            if (s == null) return;
            int mode = Mathf.RoundToInt(s.GetValDef(animalDef.race.defName, "biomeMode", 0f));
            if (mode == 0) return;
            bool allow = mode == 1
                || (mode == 2 && s.GetBiomeOn(animalDef.race.defName, __instance.defName));
            if (!allow) return;
            __result = s.GetValDef(animalDef.race.defName, "biomeCommon", 1f);
        }

        public static void AmountPostfix(ThingComp __instance, ref int __result)
        {
            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            string key = "";
            if (__instance is CompMilkable) key = "MilkAmount";
            else if (__instance is CompShearable) key = "ShearAmount";

            if (string.IsNullOrEmpty(key)) return;

            float mul = ProductionMod.settings.GetVal(p.def.defName, key);
            __result = Mathf.RoundToInt(__result * mul);
        }

        /// <summary>
        /// MooGirl의 CompMooMilkable.ResourceAmount는 float 반환이므로
        /// AmountPostfix(int)와 별도로 분리. ref float __result 사용.
        /// </summary>
        public static void MooAmountPostfix(ThingComp __instance, ref float __result)
        {
            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            if (mooMilkCompType == null || !mooMilkCompType.IsInstanceOfType(__instance))
                return;

            float mul = ProductionMod.settings.GetVal(p.def.defName, "MooMilkAmount");
            __result = __result * mul;
        }

        public static void UniversalSpeedPostfix(CompHasGatherableBodyResource __instance)
        {
            if (!__instance.parent.IsHashIntervalTick(CheckInterval)) return;
            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            string key = "";
            float intervalDays = 0;

            if (__instance is CompMilkable milk) { key = "MilkSpeed"; intervalDays = milk.Props.milkIntervalDays; }
            else if (__instance is CompShearable shear) { key = "ShearSpeed"; intervalDays = shear.Props.shearIntervalDays; }

            if (key != "" && intervalDays > 0 && IsCompActive(gatherActiveGetter, __instance))
                ApplySpeedLogic(__instance, p, key, intervalDays);
        }


        // ============================================================
        // CompEggLayer 패치 — 알 생산량/속도 조절
        // ============================================================

        private static readonly FieldInfo eggProgressField = AccessTools.Field(typeof(CompEggLayer), "eggProgress");
        private static readonly PropertyInfo eggPropsProperty = AccessTools.Property(typeof(CompEggLayer), "Props");
        private static readonly FieldInfo eggCountRangeField = AccessTools.Field(typeof(CompProperties_EggLayer), "eggCountRange")
            ?? typeof(CompProperties_EggLayer).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(f => f.FieldType == typeof(IntRange) && f.Name.ToLowerInvariant().Contains("count"));
        private static readonly FieldInfo eggIntervalDaysField = AccessTools.Field(typeof(CompProperties_EggLayer), "eggLayIntervalDays")
            ?? typeof(CompProperties_EggLayer).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(f => f.FieldType == typeof(float) && f.Name.ToLowerInvariant().Contains("interval"));

        [ThreadStatic] private static bool _eggRangeChanged;

        // 바닐라는 comp가 Active일 때만 진행도를 올리고, 굶주림 등 성장 속도 배율을 곱한다.
        // 추가분도 같은 조건을 따라야 수컷·새끼·불임 개체나 굶는 개체에 진행도가 쌓이지 않는다.
        private static readonly MethodInfo eggActiveGetter =
            AccessTools.PropertyGetter(typeof(CompEggLayer), "Active");
        private static readonly MethodInfo gatherActiveGetter =
            AccessTools.PropertyGetter(typeof(CompHasGatherableBodyResource), "Active");

        private static bool IsCompActive(MethodInfo getter, ThingComp comp)
        {
            if (getter == null) return true; // 대상을 못 찾으면 종전 동작 유지
            try
            {
                return (bool)getter.Invoke(comp, null);
            }
            catch
            {
                return true;
            }
        }

        private static CompProperties_EggLayer GetEggProps(CompEggLayer comp)
        {
            return (eggPropsProperty?.GetValue(comp, null) as CompProperties_EggLayer)
                ?? (comp.props as CompProperties_EggLayer);
        }

        private static float GetEggIntervalDays(CompProperties_EggLayer props)
        {
            if (props == null || eggIntervalDaysField == null) return 1f;
            try
            {
                float days = (float)eggIntervalDaysField.GetValue(props);
                return days > 0f ? days : 1f;
            }
            catch
            {
                return 1f;
            }
        }

        private static IntRange MultiplyIntRange(IntRange range, float mul)
        {
            int min = Mathf.Max(1, Mathf.RoundToInt(range.min * mul));
            int max = Mathf.Max(min, Mathf.RoundToInt(range.max * mul));
            return new IntRange(min, max);
        }

        public static void EggProducePrefix(CompEggLayer __instance, out IntRange __state)
        {
            __state = default(IntRange);
            _eggRangeChanged = false;

            if (eggCountRangeField == null) return;
            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            float mul = ProductionMod.settings.GetVal(p.def.defName, "EggAmount");
            if (Mathf.Abs(mul - 1.0f) < 0.01f) return;

            var props = GetEggProps(__instance);
            if (props == null) return;

            __state = (IntRange)eggCountRangeField.GetValue(props);
            eggCountRangeField.SetValue(props, MultiplyIntRange(__state, mul));
            _eggRangeChanged = true;
        }

        public static void EggProducePostfix(CompEggLayer __instance, IntRange __state)
        {
            if (!_eggRangeChanged || eggCountRangeField == null) return;
            var props = GetEggProps(__instance);
            if (props != null)
            {
                eggCountRangeField.SetValue(props, __state);
            }
            _eggRangeChanged = false;
        }

        public static void EggSpeedPostfix(CompEggLayer __instance)
        {
            if (eggProgressField == null) return;
            if (!__instance.parent.IsHashIntervalTick(CheckInterval)) return;

            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            float mul = ProductionMod.settings.GetVal(p.def.defName, "EggSpeed");
            if (Mathf.Abs(mul - 1.0f) < 0.01f) return;
            if (!IsCompActive(eggActiveGetter, __instance)) return;

            var props = GetEggProps(__instance);
            float intervalDays = GetEggIntervalDays(props);
            float extra = ((1f / (intervalDays * 60000f)) * (float)CheckInterval) * (mul - 1f)
                * PawnUtility.BodyResourceGrowthSpeed(p);

            float current = (float)eggProgressField.GetValue(__instance);
            float next = Mathf.Clamp(current + extra, 0f, 1f);
            eggProgressField.SetValue(__instance, next);
        }

        // 기버 허브티 속도 조절용 필드 캐시
        public static FieldInfo giverPickedHerbsField;

        // 매 틱 도는 패치 전용 배율 캐시.
        // GetVal은 호출마다 "defName_type" 문자열을 새로 만들어 딕셔너리를 찾는다. 틱 단위로 부르면
        // 그 문자열이 그대로 GC 압력이 되므로, ThingDef를 키로 배율만 들고 있다가 설정이 바뀌면 버린다.
        private sealed class DefMultiplierCache
        {
            private readonly Dictionary<ThingDef, float> map = new Dictionary<ThingDef, float>();
            private readonly string suffix;
            private int version = -1;

            public DefMultiplierCache(string suffix) { this.suffix = suffix; }

            public float Get(ThingDef def)
            {
                if (version != ProductionSettings.Version)
                {
                    map.Clear();
                    version = ProductionSettings.Version;
                }
                if (!map.TryGetValue(def, out float v))
                {
                    v = ProductionMod.settings.GetVal(def.defName, suffix);
                    map[def] = v;
                }
                return v;
            }
        }

        private static readonly DefMultiplierCache giverSpeedCache =
            new DefMultiplierCache("GiverTeaSpeed");

        // Prefix: 배율을 실제로 적용할 틱에서만 pickedHerbs 값을 읽어 둔다.
        //   종전에는 조건 검사가 전부 Postfix에 있어서, 배율이 기본값 1.0이라 아무 일도 하지 않을 때조차
        //   매 틱 리플렉션으로 필드를 읽고 float을 박싱했다. 검사를 앞으로 올리면 그 비용이 사라진다.
        //   저장은 [ThreadStatic] 대신 Harmony의 __state를 쓴다. 호출 단위로 분리되므로 재진입에도 안전하다.
        //   pickedHerbs는 0~1 범위라 음수를 "이번 틱은 건너뜀" 표시로 쓸 수 있다.
        public static void GiverSpeedPrefix(ThingComp __instance, out float __state)
        {
            __state = -1f;
            if (giverPickedHerbsField == null) return;

            // 원본 CompTick은 이 해시 틱에서만 약초를 갱신한다.
            // 다른 틱은 유대/배율 조회와 전후 필드 읽기까지 모두 생략한다.
            // 원본 메서드 자체를 막거나 250틱분 생산을 따로 보상하지 않는다.
            if (__instance.parent == null || !__instance.parent.IsHashIntervalTick(250)) return;

            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            if (Mathf.Abs(giverSpeedCache.Get(p.def) - 1.0f) < 0.01f) return;

            __state = (float)giverPickedHerbsField.GetValue(__instance);
        }

        // Postfix: CompTick 실행 후 delta를 계산하여 배율 적용
        public static void GiverSpeedPostfix(ThingComp __instance, float __state)
        {
            if (__state < 0f) return;

            float after = (float)giverPickedHerbsField.GetValue(__instance);
            float delta = after - __state;

            // delta가 양수일 때만 (허브가 실제로 축적된 틱에서만) 배율 적용
            if (delta <= 0f) return;

            float mul = giverSpeedCache.Get(((Pawn)__instance.parent).def);
            float boosted = after + delta * (mul - 1f);
            giverPickedHerbsField.SetValue(__instance, Mathf.Min(boosted, 1f));
        }

        private static void ApplySpeedLogic(ThingComp __instance, Pawn pawn, string key, float intervalDays)
        {
            float mul = ProductionMod.settings.GetVal(pawn.def.defName, key);
            if (Mathf.Abs(mul - 1.0f) < 0.01f) return;

            float extra = ((1f / (intervalDays * 60000f)) * (float)CheckInterval) * (mul - 1f)
                * PawnUtility.BodyResourceGrowthSpeed(pawn);
            var field = AccessTools.Field(__instance.GetType(), "fullness");
            if (field == null) field = AccessTools.Field(typeof(CompHasGatherableBodyResource), "fullness");

            if (field != null)
            {
                float current = (float)field.GetValue(__instance);
                float next = Mathf.Clamp(current + extra, 0f, 1f);
                field.SetValue(__instance, next);
            }
        }

        // ============================================================
        // CompSpawner 패치 — 생산량 조절
        // ============================================================

        /// <summary>
        /// 폰에 붙은 CompSpawner의 인덱스(몇 번째 Spawner인지)를 구합니다.
        /// DrawEditor에서 Spawner0, Spawner1... 으로 키를 만들기 때문에 인덱스를 맞춰야 합니다.
        /// </summary>
        private static int GetSpawnerIndex(CompSpawner comp)
        {
            if (comp.parent is Pawn pawn)
            {
                int idx = 0;
                foreach (var c in pawn.AllComps)
                {
                    if (c == comp) return idx;
                    if (c is CompSpawner) idx++;
                }
            }
            return 0;
        }

        /// <summary>
        /// TryDoSpawn Prefix — 생산량 배율을 적용하기 위해 spawnCount를 임시 변경
        /// </summary>
        [ThreadStatic] private static int _originalSpawnCount;

        public static void SpawnerTryDoSpawnPrefix(CompSpawner __instance)
        {
            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            int idx = GetSpawnerIndex(__instance);
            float mul = ProductionMod.settings.GetVal(p.def.defName, $"Spawner{idx}Amount");
            if (Mathf.Abs(mul - 1.0f) < 0.01f) return;

            _originalSpawnCount = __instance.PropsSpawner.spawnCount;
            __instance.PropsSpawner.spawnCount = Mathf.RoundToInt(_originalSpawnCount * mul);
        }

        /// <summary>
        /// TryDoSpawn Postfix — spawnCount를 원래 값으로 복원
        /// </summary>
        public static void SpawnerTryDoSpawnPostfix(CompSpawner __instance)
        {
            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            int idx = GetSpawnerIndex(__instance);
            float mul = ProductionMod.settings.GetVal(p.def.defName, $"Spawner{idx}Amount");
            if (Mathf.Abs(mul - 1.0f) < 0.01f) return;

            // 원래 값 복원 (CompProperties는 DefDatabase에서 공유되므로 반드시 복원)
            __instance.PropsSpawner.spawnCount = _originalSpawnCount;
        }

        /// <summary>
        /// CompSpawner.CompTick Postfix — ticksUntilSpawn을 추가로 감소시켜 속도 배율 적용
        /// </summary>
        private static readonly FieldInfo spawnerTicksField = AccessTools.Field(typeof(CompSpawner), "ticksUntilSpawn");

        public static void SpawnerSpeedPostfix(CompSpawner __instance)
        {
            if (spawnerTicksField == null) return;

            // 알·우유 속도 패치와 같은 주기로 맞춘다.
            //   종전에는 매 틱 돌면서 GetSpawnerIndex로 AllComps를 훑고 "Spawner{idx}Speed"와
            //   GetVal 내부 키까지 문자열 두 개를 새로 만들었다. 이 검사를 맨 앞에 두면 대부분의 틱에서
            //   해시 비교 한 번으로 끝난다.
            if (!__instance.parent.IsHashIntervalTick(CheckInterval)) return;

            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            int idx = GetSpawnerIndex(__instance);
            float mul = ProductionMod.settings.GetVal(p.def.defName, $"Spawner{idx}Speed");
            if (mul <= 1.0f + 0.01f) return;

            // 주기 한 번당 CheckInterval * (mul-1) 틱을 앞당긴다. 매 틱 (mul-1)틱씩 당기던 것과 총량이 같다.
            //   종전 코드는 Mathf.RoundToInt(mul - 1f)를 매 틱 적용했는데, 이 값은 배율이 2.0 미만이면
            //   항상 0으로 반올림된다(1.5배는 RoundToInt(0.5)가 0). 그래서 2배 미만 설정이 아무 효과도
            //   없었다. 주기로 모아서 계산하면 소수 배율이 의도대로 반영된다.
            int extraTicks = Mathf.RoundToInt(CheckInterval * (mul - 1f));
            if (extraTicks <= 0) return;

            int current = (int)spawnerTicksField.GetValue(__instance);
            spawnerTicksField.SetValue(__instance, Mathf.Max(0, current - extraTicks));
        }

        // ============================================================
        // MooGirl 우유 속도 패치
        // ============================================================

        public static void MooMilkSpeedPostfix(ThingComp __instance)
        {
            if (!__instance.parent.IsHashIntervalTick(CheckInterval)) return;
            Pawn p = __instance.parent as Pawn;
            if (!IsValid(p)) return;

            float mul = ProductionMod.settings.GetVal(p.def.defName, "MooMilkSpeed");
            if (Mathf.Abs(mul - 1.0f) < 0.01f) return;

            // fullness 기반 속도 조절 (CompHasGatherableBodyResource 상속 시)
            var fullnessField = AccessTools.Field(__instance.GetType(), "fullness")
                             ?? AccessTools.Field(typeof(CompHasGatherableBodyResource), "fullness");
            if (fullnessField == null) return;

            // milkIntervalDays 가져오기
            float intervalDays = 1f;
            var propsProperty = AccessTools.Property(__instance.GetType(), "Props");
            if (propsProperty != null)
            {
                var props = propsProperty.GetValue(__instance);
                var intervalField = AccessTools.Field(props.GetType(), "milkIntervalDays");
                if (intervalField != null)
                    intervalDays = (float)intervalField.GetValue(props);
            }

            float extra = ((1f / (intervalDays * 60000f)) * (float)CheckInterval) * (mul - 1f);
            float current = (float)fullnessField.GetValue(__instance);
            float next = Mathf.Clamp(current + extra, 0f, 1f);
            fullnessField.SetValue(__instance, next);
        }
    }
}
