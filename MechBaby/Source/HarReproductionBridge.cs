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
