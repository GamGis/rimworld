using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 메카 연인의 엔딩 동반 탑승.
    // 우주선은 저온수면관, 황실 등 셔틀 엔딩은 CompShuttle의 탑승 게이트만 보정한다.
    [StaticConstructorOnStartup]
    public static class Patch_MechLoverEndings
    {
        private static List<ThingDef> casketDefs;
        private static List<ThingDef> shuttleDefs;

        private static readonly Texture2D EnterCasketTex =
            ContentFinder<Texture2D>.Get("UI/Commands/PodEject", true);
        private static readonly Texture2D BoardShuttleTex =
            ContentFinder<Texture2D>.Get("UI/Commands/LaunchShip", true);

        static Patch_MechLoverEndings()
        {
            Harmony harmony = new Harmony("GG.mechLovers.endings");

            MethodInfoExtensions.PatchPostfix(
                harmony,
                AccessTools.Method(typeof(CompShuttle), nameof(CompShuttle.IsAllowed), new[] { typeof(Thing) }),
                typeof(Patch_MechLoverEndings),
                nameof(IsAllowedPostfix),
                "CompShuttle.IsAllowed");

            MethodInfoExtensions.PatchPostfix(
                harmony,
                AccessTools.Method(typeof(Pawn), nameof(Pawn.GetGizmos)),
                typeof(Patch_MechLoverEndings),
                nameof(GetGizmosPostfix),
                "Pawn.GetGizmos");
        }

        public static void IsAllowedPostfix(CompShuttle __instance, Thing t, ref bool __result)
        {
            if (__result || __instance == null || !__instance.acceptColonists || __instance.onlyAcceptColonists)
            {
                return;
            }

            if (MechLoverRelationUtility.IsPlayerMechPartner(t as Pawn))
            {
                __result = true;
            }
        }

        public static void GetGizmosPostfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (!MechLoverRelationUtility.IsPlayerMechPartner(__instance) || !__instance.Spawned ||
                __instance.Downed || __instance.jobs == null)
            {
                return;
            }

            List<Gizmo> commands = null;
            if (HasEmptyPlayerCasket(__instance.Map))
            {
                Command_Action enterCasket = new Command_Action
                {
                    defaultLabel = "MechLovers_EnterCasketLabel".Translate(),
                    defaultDesc = "MechLovers_EnterCasketDesc".Translate(),
                    icon = EnterCasketTex,
                    action = delegate { OrderEnterCasket(__instance); }
                };
                (commands ?? (commands = new List<Gizmo>())).Add(enterCasket);
            }

            if (HasBoardableShuttle(__instance.Map))
            {
                Command_Action boardShuttle = new Command_Action
                {
                    defaultLabel = "MechLovers_BoardShuttleLabel".Translate(),
                    defaultDesc = "MechLovers_BoardShuttleDesc".Translate(),
                    icon = BoardShuttleTex,
                    action = delegate { OrderBoardShuttle(__instance); }
                };
                (commands ?? (commands = new List<Gizmo>())).Add(boardShuttle);
            }

            if (commands != null)
            {
                __result = __result.Concat(commands);
            }
        }

        private static void OrderEnterCasket(Pawn mech)
        {
            Building_CryptosleepCasket casket =
                Building_CryptosleepCasket.FindCryptosleepCasketFor(mech, mech, false);
            if (casket == null)
            {
                Messages.Message("MechLovers_NoCasketAvailable".Translate(), mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            mech.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterCryptosleepCasket, casket), JobTag.Misc, false);
        }

        private static void OrderBoardShuttle(Pawn mech)
        {
            CompShuttle shuttle = FindBoardableShuttle(mech);
            if (shuttle == null)
            {
                Messages.Message("MechLovers_NoShuttleAvailable".Translate(), mech, MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (!shuttle.Transporter.LoadingInProgressOrReadyToLaunch)
            {
                TransporterUtility.InitiateLoading(Gen.YieldSingle(shuttle.Transporter));
            }

            mech.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterTransporter, shuttle.parent), JobTag.Misc, false);
        }

        private static bool HasEmptyPlayerCasket(Map map)
        {
            if (map == null)
            {
                return false;
            }

            if (casketDefs == null)
            {
                casketDefs = DefDatabase<ThingDef>.AllDefs.Where(def => def.IsCryptosleepCasket).ToList();
            }

            for (int i = 0; i < casketDefs.Count; i++)
            {
                List<Thing> things = map.listerThings.ThingsOfDef(casketDefs[i]);
                for (int j = 0; j < things.Count; j++)
                {
                    Building_CryptosleepCasket casket = things[j] as Building_CryptosleepCasket;
                    if (casket != null && casket.Faction == Faction.OfPlayer && !casket.HasAnyContents)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool HasBoardableShuttle(Map map)
        {
            if (map == null)
            {
                return false;
            }

            EnsureShuttleDefs();
            for (int i = 0; i < shuttleDefs.Count; i++)
            {
                List<Thing> things = map.listerThings.ThingsOfDef(shuttleDefs[i]);
                for (int j = 0; j < things.Count; j++)
                {
                    CompShuttle shuttle = (things[j] as ThingWithComps)?.TryGetComp<CompShuttle>();
                    if (shuttle != null && things[j].Spawned && shuttle.acceptColonists && !shuttle.onlyAcceptColonists)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static CompShuttle FindBoardableShuttle(Pawn mech)
        {
            if (mech?.Map == null)
            {
                return null;
            }

            EnsureShuttleDefs();
            CompShuttle closest = null;
            float shortestDistance = float.MaxValue;

            for (int i = 0; i < shuttleDefs.Count; i++)
            {
                List<Thing> things = mech.Map.listerThings.ThingsOfDef(shuttleDefs[i]);
                for (int j = 0; j < things.Count; j++)
                {
                    Thing shuttleThing = things[j];
                    CompShuttle shuttle = (shuttleThing as ThingWithComps)?.TryGetComp<CompShuttle>();
                    if (shuttle == null || !shuttleThing.Spawned || !shuttle.IsAllowedNow(mech) ||
                        !mech.CanReach(shuttleThing, PathEndMode.Touch, Danger.Deadly, false, false, TraverseMode.ByPawn))
                    {
                        continue;
                    }

                    float distance = shuttleThing.Position.DistanceToSquared(mech.Position);
                    if (distance < shortestDistance)
                    {
                        shortestDistance = distance;
                        closest = shuttle;
                    }
                }
            }

            return closest;
        }

        private static void EnsureShuttleDefs()
        {
            if (shuttleDefs == null)
            {
                shuttleDefs = DefDatabase<ThingDef>.AllDefs.Where(def => def.HasComp(typeof(CompShuttle))).ToList();
            }
        }
    }

    internal static class MethodInfoExtensions
    {
        public static void PatchPostfix(Harmony harmony, System.Reflection.MethodInfo target, System.Type patchType,
            string postfixName, string label)
        {
            if (target == null)
            {
                Log.Warning("[MechLovers] Ending patch target not found: " + label);
                return;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(patchType, postfixName));
        }
    }
}
