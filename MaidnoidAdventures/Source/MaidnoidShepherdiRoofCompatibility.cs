using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 셰퍼디의 원본 비행 능력은 모든 두꺼운 지붕을 일괄 차단한다. 선택 지붕
    /// 모드가 비행 통과를 명시한 경우에만 그 차단을 풀어, 단순한 투명 지붕과
    /// 실제 비행 통과 지붕을 구분한다.
    /// </summary>
    internal static class MaidnoidShepherdiRoofCompatibility
    {
        private const string PhoenixiaEffectTypeName =
            "Azurtrail.CompAbilityEffect_Phoenixia";
        private const string ThickRoofBlockTypeName =
            "Azurtrail.CompAbilityEffect_BlockUnderThickRoof";
        private static readonly Dictionary<RoofDef, bool> FlyThroughCache =
            new Dictionary<RoofDef, bool>();

        internal static void TryInstall(Harmony harmony)
        {
            Type phoenixiaType = AccessTools.TypeByName(
                PhoenixiaEffectTypeName);
            Type blockType = AccessTools.TypeByName(
                ThickRoofBlockTypeName);
            if (phoenixiaType == null || blockType == null)
            {
                return;
            }

            MethodInfo targetRoofCheck = AccessTools.Method(
                phoenixiaType,
                "Valid",
                new[] { typeof(LocalTargetInfo), typeof(bool) });
            MethodInfo casterRoofCheck = AccessTools.Method(
                blockType,
                "UnderThickRoof",
                new[] { typeof(Pawn) });
            if (targetRoofCheck == null || casterRoofCheck == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 셰퍼디 비행 지붕 호환을 설치하지 "
                    + "못했습니다. 아주르트레일의 지붕 검사 메서드가 "
                    + "변경되었을 수 있습니다.");
                return;
            }

            var transpiler = new HarmonyMethod(
                typeof(MaidnoidShepherdiRoofCompatibility),
                nameof(ReplaceThickRoofCheck));
            harmony.Patch(targetRoofCheck, transpiler: transpiler);
            harmony.Patch(casterRoofCheck, transpiler: transpiler);
        }

        public static IEnumerable<CodeInstruction> ReplaceThickRoofCheck(
            IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            FieldInfo thickRoofField = AccessTools.Field(
                typeof(RoofDef),
                nameof(RoofDef.isThickRoof));
            MethodInfo replacement = AccessTools.Method(
                typeof(MaidnoidShepherdiRoofCompatibility),
                nameof(IsFlightBlockingRoof));
            int replaced = 0;

            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldfld
                    && Equals(instruction.operand, thickRoofField))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                    replaced++;
                }

                yield return instruction;
            }

            if (replaced != 1)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 셰퍼디 비행 지붕 호환이 "
                    + (__originalMethod?.DeclaringType?.FullName ?? "unknown")
                    + "."
                    + (__originalMethod?.Name ?? "unknown")
                    + "에서 두꺼운 지붕 검사 1개 대신 "
                    + replaced
                    + "개를 찾았습니다. 아주르트레일이 변경되었을 수 "
                    + "있습니다.");
            }
        }

        public static bool IsFlightBlockingRoof(RoofDef roof)
        {
            return roof != null
                && roof.isThickRoof
                && !AllowsFlightThrough(roof);
        }

        private static bool AllowsFlightThrough(RoofDef roof)
        {
            if (roof == null)
            {
                return false;
            }

            if (FlyThroughCache.TryGetValue(roof, out bool cached))
            {
                return cached;
            }

            bool allowed = false;
            List<DefModExtension> extensions = roof.modExtensions;
            if (extensions != null)
            {
                for (int index = 0; index < extensions.Count; index++)
                {
                    DefModExtension extension = extensions[index];
                    if (extension == null)
                    {
                        continue;
                    }

                    try
                    {
                        FieldInfo field = AccessTools.Field(
                            extension.GetType(),
                            "allowFlyThrough");
                        if (field?.FieldType == typeof(bool)
                            && field.GetValue(extension) is bool value
                            && value)
                        {
                            allowed = true;
                            break;
                        }
                    }
                    catch
                    {
                        // 선택 모드의 확장 형식이 달라도 다른 지붕 검사는 계속한다.
                    }
                }
            }

            FlyThroughCache[roof] = allowed;
            return allowed;
        }
    }
}
