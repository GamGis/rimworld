using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechBaby
{
    // ============================================================
    //  HAR(Humanoid Alien Races)의 종족별 생식 설정을 읽어, 이 폰이 아이의 아버지가 될 수 있는지 판단한다.
    //
    //  MechBaby는 종전에 gender == Male 을 세 곳에 하드코딩했다(임신 시도 메뉴, 임신 판정, 정자 추출).
    //  그런데 HAR 종족 중에는 구성원이 사실상 전부 여성이면서 여성끼리도 임신이 성립하는 종족이 있다.
    //  그런 종족은 ThingDef_AlienRace 에
    //      alienRace.generalSettings.reproduction.fertilizingGender
    //  를 "Either" 처럼 선언한다. 로렌(Po210.RorenRaceModOfficial)이 그 사례다.
    //
    //  fertilizingGender 의 타입은 HAR 고유 타입이 아니라 바닐라 RimWorld.GenderPossibility 다
    //  (Male / Female / Either). 그래서 값 비교는 리플렉션 없이 직접 할 수 있고, 필드를 찾는 경로만
    //  HAR 타입이라 리플렉션이 필요하다.
    //
    //  판단은 보수적으로 한다. HAR 미설치, 바닐라 인간, 체인 해석 실패는 모두 종전과 같은 남성 전용
    //  판정으로 떨어진다. 확실히 허용된 경우에만 넓힌다.
    // ============================================================
    public static class HarReproductionBridge
    {
        private static bool resolved;
        private static Type alienDefType;
        private static FieldInfo alienRaceField;
        private static FieldInfo generalSettingsField;
        private static FieldInfo reproductionField;
        private static FieldInfo fertilizingGenderField;
        private static FieldInfo childKindDefField;

        // 종족 단위 값이라 def 하나당 한 번만 읽으면 된다. 없으면 null 을 기억한다.
        private static readonly Dictionary<ThingDef, PawnKindDef> childKindCache =
            new Dictionary<ThingDef, PawnKindDef>();

        // 종족 단위 판정이라 def 하나당 한 번만 계산하면 된다.
        private static readonly Dictionary<ThingDef, bool> femaleCanSireCache =
            new Dictionary<ThingDef, bool>();

        private static void Resolve()
        {
            if (resolved) return;
            resolved = true;

            try
            {
                alienDefType = AccessTools.TypeByName("AlienRace.ThingDef_AlienRace");
                if (alienDefType == null) return;   // HAR 미설치 → 무동작

                alienRaceField = AccessTools.Field(alienDefType, "alienRace");
                if (alienRaceField == null) return;

                generalSettingsField = AccessTools.Field(alienRaceField.FieldType, "generalSettings");
                if (generalSettingsField == null) return;

                reproductionField = AccessTools.Field(generalSettingsField.FieldType, "reproduction");
                if (reproductionField == null) return;

                fertilizingGenderField =
                    AccessTools.Field(reproductionField.FieldType, "fertilizingGender");
                childKindDefField =
                    AccessTools.Field(reproductionField.FieldType, "childKindDef");

                if (fertilizingGenderField != null)
                {
                    Log.Message("[MechBaby] HAR detected. Race reproduction settings will be honoured.");
                }
            }
            catch (Exception e)
            {
                Log.Warning("[MechBaby] HAR reproduction bridge init failed: " + e.Message);
                fertilizingGenderField = null;
            }
        }

        /// <summary>이 폰이 메카노이드 임신의 아버지가 될 수 있는가.</summary>
        public static bool CanSire(Pawn pawn)
        {
            if (pawn == null) return false;
            if (pawn.gender == Gender.Male) return true;
            if (pawn.gender != Gender.Female) return false;

            Resolve();
            if (fertilizingGenderField == null) return false;

            ThingDef def = pawn.def;
            if (def == null) return false;

            if (femaleCanSireCache.TryGetValue(def, out bool cached)) return cached;

            bool allowed = ReadFemaleCanSire(def);
            femaleCanSireCache[def] = allowed;
            return allowed;
        }

        /// <summary>The pawn kind this race declares for its own children.</summary>
        ///
        /// [왜 필요한가]
        ///   출산 시 아기를 만들 때 지금까지 유전적 부모의 `kindDef` 를 그대로 썼다.
        ///   그런데 그 부모가 습격자나 마을 주민 계열이면, 그 kind 로 **신생아**를 만들게 된다.
        ///   HAR 종족은 그런 사고를 막으려고 아래 필드에 아이 전용 kind 를 따로 선언한다.
        ///
        ///     alienRace.generalSettings.reproduction.childKindDef
        ///
        ///   예: 드라고니안은 `Dragonian_Colonist` 를 선언한다.
        ///   선언된 값을 무시하고 부모 kind 로 신생아를 찍으면 생성이 실패하거나
        ///   무기·의복·배경이 붙은 이상한 아기가 나온다(커뮤니티 제보: 혼혈 배아 출산 불가).
        ///
        /// [한계]
        ///   HAR 의 `hybridSpecific`(상대 종족별 아이 kind)은 아직 읽지 않는다.
        ///   드라고니안은 그 목록을 주석 처리해 두어 이번 사례에는 영향이 없다.
        ///   다른 종족에서 필요해지면 그때 확장한다.
        public static PawnKindDef ChildKindFor(Pawn parent)
        {
            ThingDef def = parent?.def;
            if (def == null)
            {
                return null;
            }

            Resolve();
            if (childKindDefField == null)
            {
                return null;
            }

            if (childKindCache.TryGetValue(def, out PawnKindDef cached))
            {
                return cached;
            }

            PawnKindDef kind = ReadChildKind(def);
            childKindCache[def] = kind;
            return kind;
        }

        private static PawnKindDef ReadChildKind(ThingDef def)
        {
            try
            {
                if (!alienDefType.IsInstanceOfType(def))
                {
                    return null;
                }

                object settings = alienRaceField.GetValue(def);
                object general = settings == null
                    ? null
                    : generalSettingsField.GetValue(settings);
                object reproduction = general == null
                    ? null
                    : reproductionField.GetValue(general);
                if (reproduction == null)
                {
                    return null;
                }

                return childKindDefField.GetValue(reproduction) as PawnKindDef;
            }
            catch (Exception e)
            {
                Log.Warning("[MechBaby] Reading HAR child kind for "
                    + def.defName + " failed: " + e.Message);
                return null;
            }
        }

        private static bool ReadFemaleCanSire(ThingDef def)
        {
            try
            {
                if (!alienDefType.IsInstanceOfType(def)) return false;   // HAR 종족이 아님

                object settings = alienRaceField.GetValue(def);
                if (settings == null) return false;

                object general = generalSettingsField.GetValue(settings);
                if (general == null) return false;

                object reproduction = reproductionField.GetValue(general);
                if (reproduction == null) return false;

                object value = fertilizingGenderField.GetValue(reproduction);
                if (!(value is GenderPossibility possibility)) return false;

                // Male은 종전 동작 그대로 남성 전용.
                return possibility == GenderPossibility.Female
                    || possibility == GenderPossibility.Either;
            }
            catch (Exception e)
            {
                Log.Warning("[MechBaby] Reading HAR reproduction settings for "
                    + def.defName + " failed: " + e.Message);
                return false;
            }
        }
    }
}
