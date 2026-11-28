using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GravshipGarden
{
    /// <summary>
    /// 선택적으로 설치된 지붕 모드들의 "하늘을 볼 수 있는 지붕" 표기를 한곳에서 해석한다.
    /// 외부 어셈블리를 직접 참조하지 않으므로 어느 모드가 없어도 GG는 그대로 로드된다.
    /// </summary>
    public static class TransparentRoofRecreationUtility
    {
        private const float MinimumTransparency = 0.5f;

        // Raise The Roof는 RoofDef에 투명도 확장을 붙이지 않으므로 확인된 Def만 좁게 인정한다.
        private static readonly HashSet<string> KnownTransparentRoofs = new HashSet<string>
        {
            "SMR_TransparentRoof",
            "SMR_VacBarrierRoof",
            "SMR_AdvancedVacBarrierRoof",
            "RoofTransparent",
            "RTR_RoofTransparent",
            "RTR_RoofTransparentSolar"
        };

        private static readonly Dictionary<RoofDef, bool> transparentCache = new Dictionary<RoofDef, bool>();
        private static readonly Func<GameConditionManager, Map, float> skyGazeChanceFactor =
            CreateSkyGazeFactor("AggregateSkyGazeChanceFactor");
        private static readonly Func<GameConditionManager, Map, float> skyGazeJoyFactor =
            CreateSkyGazeFactor("AggregateSkyGazeJoyGainFactor");

        public static bool CanSeeSkyAt(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map))
            {
                return false;
            }

            RoofDef roof = map.roofGrid.RoofAt(cell);
            return roof == null || IsTransparent(roof);
        }

        public static bool IsTransparent(RoofDef roof)
        {
            if (roof == null)
            {
                return true;
            }

            bool result;
            if (transparentCache.TryGetValue(roof, out result))
            {
                return result;
            }

            result = KnownTransparentRoofs.Contains(roof.defName) || HasTransparentExtension(roof);
            transparentCache[roof] = result;
            return result;
        }

        // Dubs Skylights는 RoofDef가 아니라 별도 건물로 빛을 들이며 자체 실내 하늘 보기 잡을 갖는다.
        // Stratum도 자체 GreenhouseGaze를 제공한다. GG의 추가 잡은 그 둘을 중복하지 않고,
        // 자체 하늘 보기 잡이 없는 투명 RoofDef 모드만 보완한다.
        public static bool NeedsGGSkygazeAt(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map))
            {
                return false;
            }

            RoofDef roof = map.roofGrid.RoofAt(cell);
            return roof != null && IsTransparent(roof) && !IsStratumSkylight(roof);
        }

        public static float SkyGazeChanceFactor(Map map)
        {
            return InvokeSkyGazeFactor(skyGazeChanceFactor, map);
        }

        public static float SkyGazeJoyFactor(Map map)
        {
            return InvokeSkyGazeFactor(skyGazeJoyFactor, map);
        }

        private static Func<GameConditionManager, Map, float> CreateSkyGazeFactor(string methodName)
        {
            try
            {
                MethodInfo method = AccessTools.Method(typeof(GameConditionManager), methodName, new[] { typeof(Map) });
                return method == null
                    ? null
                    : (Func<GameConditionManager, Map, float>)Delegate.CreateDelegate(
                        typeof(Func<GameConditionManager, Map, float>),
                        method);
            }
            catch
            {
                return null;
            }
        }

        private static float InvokeSkyGazeFactor(Func<GameConditionManager, Map, float> factor, Map map)
        {
            if (factor == null || map == null)
            {
                return 1f;
            }

            try
            {
                return factor(map.gameConditionManager, map);
            }
            catch
            {
                return 1f;
            }
        }

        private static bool HasTransparentExtension(RoofDef roof)
        {
            List<DefModExtension> extensions = roof.modExtensions;
            if (extensions == null)
            {
                return false;
            }

            for (int i = 0; i < extensions.Count; i++)
            {
                DefModExtension extension = extensions[i];
                if (extension == null)
                {
                    continue;
                }

                string typeName = extension.GetType().FullName;
                if (typeName == "SimplyMoreRoofs.DefModExtensions.CustomRoof")
                {
                    if (ReadBool(extension, "isTransparent"))
                    {
                        return true;
                    }
                }
                else if (typeName == "ExpandedRoofing.RoofExtension")
                {
                    if (ReadFloat(extension, "transparency") > MinimumTransparency)
                    {
                        return true;
                    }
                }
                else if (typeName == "SolarWeb.Stratum.DefModExtensions.BuildableRoofExtension")
                {
                    // Stratum의 자체 망원경 규칙도 isSkylight를 기준으로 삼는다.
                    if (ReadBool(extension, "isSkylight"))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsStratumSkylight(RoofDef roof)
        {
            List<DefModExtension> extensions = roof?.modExtensions;
            if (extensions == null)
            {
                return false;
            }

            for (int i = 0; i < extensions.Count; i++)
            {
                DefModExtension extension = extensions[i];
                if (extension != null
                    && extension.GetType().FullName == "SolarWeb.Stratum.DefModExtensions.BuildableRoofExtension"
                    && ReadBool(extension, "isSkylight"))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ReadBool(object instance, string fieldName)
        {
            try
            {
                FieldInfo field = AccessTools.Field(instance.GetType(), fieldName);
                return field != null && field.GetValue(instance) is bool && (bool)field.GetValue(instance);
            }
            catch
            {
                return false;
            }
        }

        private static float ReadFloat(object instance, string fieldName)
        {
            try
            {
                FieldInfo field = AccessTools.Field(instance.GetType(), fieldName);
                object value = field?.GetValue(instance);
                return value == null ? 0f : Convert.ToSingle(value);
            }
            catch
            {
                return 0f;
            }
        }
    }

    /// <summary>
    /// 자체 하늘 보기 잡이 없는 투명 RoofDef 아래에서 별 보기·구름 보기를 제공한다.
    /// 바닐라 야외 하늘 보기, Dubs Skylights, Stratum의 전용 잡과 후보 칸이 겹치지 않는다.
    /// </summary>
    public class JoyGiver_TransparentRoofSkygaze : JoyGiver
    {
        public override float GetChance(Pawn pawn)
        {
            if (pawn?.Map == null)
            {
                return 0f;
            }

            return base.GetChance(pawn) * TransparentRoofRecreationUtility.SkyGazeChanceFactor(pawn.Map);
        }

        public override Job TryGiveJob(Pawn pawn)
        {
            Map map = pawn?.Map;
            if (map == null
                || map.weatherManager.curWeather.rainRate > 0.1f
                || map.weatherManager.curWeather.preventSkygaze
                || (ModsConfig.AnomalyActive
                    && map.gameConditionManager.ConditionIsActive(GameConditionDefOf.UnnaturalDarkness)))
            {
                return null;
            }

            FloatRange comfortable = GenTemperature.ComfortableTemperatureRange(pawn);
            IntVec3 result;
            bool found = CellFinder.TryFindRandomCellNear(
                pawn.Position,
                map,
                30,
                delegate(IntVec3 cell)
                {
                    TerrainDef terrain = cell.GetTerrain(map);
                    return TransparentRoofRecreationUtility.NeedsGGSkygazeAt(cell, map)
                        && cell.Standable(map)
                        && !cell.IsForbidden(pawn)
                        && terrain != null
                        && !terrain.avoidWander
                        && comfortable.Includes(cell.GetTemperature(map))
                        && pawn.CanReach(cell, PathEndMode.OnCell, Danger.None);
                },
                out result,
                600);

            return found ? JobMaker.MakeJob(def.jobDef, result) : null;
        }
    }

    public class JobDriver_TransparentRoofSkygaze : JobDriver_Skygaze
    {
        protected override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);

            Toil gaze = ToilMaker.MakeToil("TransparentRoofSkygaze");
            gaze.initAction = delegate
            {
                pawn.jobs.posture = PawnPosture.LayingOnGroundFaceUp;
            };
            gaze.tickIntervalAction = delegate(int delta)
            {
                float factor = TransparentRoofRecreationUtility.SkyGazeJoyFactor(pawn.Map);
                JoyUtility.JoyTickCheckEnd(pawn, delta, JoyTickFullJoyAction.EndJob, factor);
            };
            gaze.defaultCompleteMode = ToilCompleteMode.Delay;
            gaze.defaultDuration = job.def.joyDuration;
            gaze.FailOn(() => !TransparentRoofRecreationUtility.NeedsGGSkygazeAt(pawn.Position, pawn.Map));
            gaze.FailOn(() => pawn.Map.weatherManager.curWeather.preventSkygaze);
            gaze.FailOn(() => !GenTemperature.ComfortableTemperatureRange(pawn).Includes(pawn.AmbientTemperature));
            yield return gaze;
        }
    }

    /// <summary>
    /// 지붕 없음이 필수인 오락 건물은 투명 지붕 아래에도 배치할 수 있다.
    /// 일반 건축물에는 적용하지 않아 궤도 표지기나 태양광 발전기의 규칙을 바꾸지 않는다.
    /// Stratum이 바닐라 PlaceWorker를 교체하는 경우 그 선택적 메서드도 함께 패치한다.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_RecreationPlaceWorker_TransparentRoof
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo vanilla = AccessTools.Method(typeof(PlaceWorker_NotUnderRoof), nameof(PlaceWorker_NotUnderRoof.AllowsPlacing));
            if (vanilla != null)
            {
                yield return vanilla;
            }

            Type stratumWorker = AccessTools.TypeByName("SolarWeb.Stratum.PlaceWorkers.NotUnderRoofExceptSkylight");
            MethodInfo stratum = stratumWorker == null ? null : AccessTools.DeclaredMethod(stratumWorker, "AllowsPlacing");
            if (stratum != null)
            {
                yield return stratum;
            }
        }

        [HarmonyPostfix]
        public static void Postfix(
            BuildableDef checkingDef,
            IntVec3 loc,
            Rot4 rot,
            Map map,
            ref AcceptanceReport __result)
        {
            if (__result.Accepted || map == null)
            {
                return;
            }

            ThingDef thingDef = checkingDef as ThingDef;
            if (thingDef?.building?.joyKind == null)
            {
                return;
            }

            foreach (IntVec3 cell in GenAdj.OccupiedRect(loc, rot, checkingDef.Size))
            {
                if (!TransparentRoofRecreationUtility.CanSeeSkyAt(cell, map))
                {
                    return;
                }
            }

            __result = true;
        }
    }

    /// <summary>
    /// 배치는 되었지만 JoyGiver가 roofed 상태를 다시 거부하는 두 번째 관문을 연다.
    /// 원본의 나머지 예약·금지·전력·진공 조건을 모두 다시 확인해, 지붕 이외의 실패를 덮지 않는다.
    /// </summary>
    [HarmonyPatch(typeof(JoyGiver_InteractBuilding), "CanInteractWith")]
    public static class Patch_JoyGiverInteractBuilding_TransparentRoof
    {
        [HarmonyPostfix]
        public static void Postfix(
            JoyGiver_InteractBuilding __instance,
            Pawn pawn,
            Thing t,
            ref bool __result)
        {
            if (__result || pawn == null || t?.Map == null || __instance?.def == null)
            {
                return;
            }

            JoyGiverDef joyDef = __instance.def;
            if (!joyDef.unroofedOnly || !t.Position.Roofed(t.Map)
                || !TransparentRoofRecreationUtility.CanSeeSkyAt(t.Position, t.Map))
            {
                return;
            }

            if (!pawn.CanReserve(t, joyDef.jobDef.joyMaxParticipants)
                || t.IsForbidden(pawn)
                || t.Fogged()
                || !t.IsSociallyProper(pawn)
                || !t.IsPoliticallyProper(pawn)
                || t.VacuumConcernTo(pawn))
            {
                return;
            }

            CompPowerTrader power = t.TryGetComp<CompPowerTrader>();
            if (power != null && !power.PowerOn)
            {
                return;
            }

            __result = true;
        }
    }
}
