using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    /// <summary>
    /// Vanilla marriage ceremonies are driven by a joinable Lord.
    /// Normal colonists join through their humanlike ThinkTree, but mechanoids use a different
    /// ThinkTree and may never run ThinkNode_JoinVoluntarilyJoinableLord. When the human fiance
    /// has already joined a marriage Lord, this helper enrolls related mech lovers/fiances/spouses into the same Lord
    /// and asks the current LordToil to refresh duties.
    /// </summary>
    public static class MechWeddingLordJoiner
    {
        private const int CheckIntervalTicks = 120;
        private static readonly HashSet<string> joinedOnce = new HashSet<string>();

        public static void Tick()
        {
            if (Find.TickManager == null || Find.Maps == null) return;
            if (Find.TickManager.TicksGame % CheckIntervalTicks != 0) return;

            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                TickMap(maps[i]);
            }
        }

        private static void TickMap(Map map)
        {
            if (map?.lordManager == null || map.mapPawns == null) return;

            List<object> marriageLords = GetMarriageLords(map);
            if (marriageLords.Count == 0) return;

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            if (pawns == null) return;

            for (int l = 0; l < marriageLords.Count; l++)
            {
                object lord = marriageLords[l];
                List<Pawn> owned = GetOwnedPawns(lord);
                if (owned == null || owned.Count == 0) continue;

                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn human = pawns[i];
                    if (!IsValidHuman(human)) continue;
                    if (!ContainsPawn(owned, human)) continue; // this marriage Lord is currently handling this human

                    List<Pawn> weddingMechs = GetMechWeddingMechs(human, map);
                    for (int m = 0; m < weddingMechs.Count; m++)
                    {
                        Pawn mech = weddingMechs[m];
                        if (!CanJoinWeddingLord(mech)) continue;

                        if (!ContainsPawn(owned, mech))
                        {
                            bool added = TryAddPawnToLord(lord, mech);
                            ForceUpdateDuties(lord);

                            string key = human.thingIDNumber + "_" + mech.thingIDNumber;
                            if (added) joinedOnce.Add(key);
                        }
                        else
                        {
                            // If the mech is already owned by the Lord but still looks idle, make sure duties are refreshed.
                            ForceUpdateDuties(lord);
                        }
                    }
                }
            }
        }

        private static bool IsValidHuman(Pawn p)
        {
            return p != null && p.RaceProps != null && p.RaceProps.Humanlike && !p.RaceProps.IsMechanoid &&
                   p.Spawned && !p.Dead && !p.Downed && p.Map != null;
        }

        private static bool CanJoinWeddingLord(Pawn mech)
        {
            return mech != null && MechWeddingUtil.IsMech(mech) && mech.Spawned && !mech.Dead && !mech.Downed &&
                   mech.Faction != null && mech.Faction.IsPlayer && mech.Map != null;
        }

        private static List<Pawn> GetMechWeddingMechs(Pawn human, Map map)
        {
            List<Pawn> result = new List<Pawn>();
            List<DirectPawnRelation> rels = human?.relations?.DirectRelations;
            if (rels == null) return result;

            for (int i = 0; i < rels.Count; i++)
            {
                DirectPawnRelation rel = rels[i];
                if (rel == null || !IsMechWeddingRelation(rel.def)) continue;

                Pawn other = rel.otherPawn;
                if (!CanJoinWeddingLord(other)) continue;
                if (other.Map != map) continue;
                if (ContainsPawn(result, other)) continue;
                result.Add(other);
            }
            return result;
        }

        private static bool IsMechWeddingRelation(PawnRelationDef def)
        {
            return def != null &&
                   (def == PawnRelationDefOf.Fiance ||
                    def == MechLoversDefOf.MechLovers_MechLover ||
                    def == MechLoversDefOf.MechLovers_MechSpouse);
        }

        private static List<object> GetMarriageLords(Map map)
        {
            List<object> result = new List<object>();
            object manager = map?.lordManager;
            if (manager == null) return result;

            object rawLords = null;
            try
            {
                FieldInfo field = AccessTools.Field(manager.GetType(), "lords");
                if (field != null) rawLords = field.GetValue(manager);
                if (rawLords == null)
                {
                    PropertyInfo prop = AccessTools.Property(manager.GetType(), "Lords");
                    if (prop != null) rawLords = prop.GetValue(manager, null);
                }
            }
            catch { }

            IEnumerable enumerable = rawLords as IEnumerable;
            if (enumerable == null) return result;

            foreach (object lord in enumerable)
            {
                if (IsMarriageLord(lord)) result.Add(lord);
            }
            return result;
        }

        private static bool IsMarriageLord(object lord)
        {
            object lordJob = GetLordJob(lord);
            if (lordJob == null) return false;

            string typeName = lordJob.GetType().FullName ?? lordJob.GetType().Name;
            if (!typeName.NullOrEmpty() && typeName.IndexOf("Marriage", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            string text = lordJob.ToString();
            return !text.NullOrEmpty() && text.IndexOf("Marriage", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static object GetLordJob(object lord)
        {
            if (lord == null) return null;
            Type type = lord.GetType();
            try
            {
                PropertyInfo prop = AccessTools.Property(type, "LordJob");
                if (prop != null) return prop.GetValue(lord, null);

                FieldInfo field = AccessTools.Field(type, "lordJob") ?? AccessTools.Field(type, "LordJob");
                if (field != null) return field.GetValue(lord);
            }
            catch { }
            return null;
        }

        private static List<Pawn> GetOwnedPawns(object lord)
        {
            List<Pawn> result = new List<Pawn>();
            if (lord == null) return result;

            object raw = null;
            try
            {
                FieldInfo field = AccessTools.Field(lord.GetType(), "ownedPawns") ?? AccessTools.Field(lord.GetType(), "OwnedPawns");
                if (field != null) raw = field.GetValue(lord);
                if (raw == null)
                {
                    PropertyInfo prop = AccessTools.Property(lord.GetType(), "OwnedPawns");
                    if (prop != null) raw = prop.GetValue(lord, null);
                }
            }
            catch { }

            IEnumerable enumerable = raw as IEnumerable;
            if (enumerable == null) return result;

            foreach (object obj in enumerable)
            {
                Pawn pawn = obj as Pawn;
                if (pawn != null) result.Add(pawn);
            }
            return result;
        }

        private static bool ContainsPawn(List<Pawn> pawns, Pawn pawn)
        {
            if (pawns == null || pawn == null) return false;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i] == pawn) return true;
            }
            return false;
        }

        private static bool TryAddPawnToLord(object lord, Pawn pawn)
        {
            if (lord == null || pawn == null) return false;
            try
            {
                MethodInfo add = AccessTools.Method(lord.GetType(), "AddPawn", new[] { typeof(Pawn) })
                                 ?? FindMethodByName(lord.GetType(), "AddPawn");
                if (add != null)
                {
                    add.Invoke(lord, new object[] { pawn });
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (Prefs.DevMode)
                    Log.Warning("[MechLovers WeddingLordJoiner] AddPawn failed for " + SafeLabel(pawn) + ": " + ex.GetType().Name + " " + ex.Message);
            }
            return false;
        }

        private static void ForceUpdateDuties(object lord)
        {
            object toil = GetCurrentLordToil(lord);
            if (toil == null) return;

            try
            {
                MethodInfo update = AccessTools.Method(toil.GetType(), "UpdateAllDuties")
                                    ?? FindMethodByName(toil.GetType(), "UpdateAllDuties");
                update?.Invoke(toil, null);
            }
            catch (Exception ex)
            {
                if (Prefs.DevMode)
                    Log.Warning("[MechLovers WeddingLordJoiner] UpdateAllDuties failed: " + ex.GetType().Name + " " + ex.Message);
            }
        }

        private static object GetCurrentLordToil(object lord)
        {
            if (lord == null) return null;
            Type type = lord.GetType();
            try
            {
                PropertyInfo prop = AccessTools.Property(type, "CurLordToil") ?? AccessTools.Property(type, "curLordToil");
                if (prop != null) return prop.GetValue(lord, null);

                FieldInfo field = AccessTools.Field(type, "curLordToil") ?? AccessTools.Field(type, "CurLordToil");
                if (field != null) return field.GetValue(lord);
            }
            catch { }
            return null;
        }

        private static MethodInfo FindMethodByName(Type type, string name)
        {
            if (type == null) return null;
            MethodInfo[] methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name == name) return methods[i];
            }
            return null;
        }

        private static string SafeLabel(Pawn p)
        {
            try { return p?.LabelShortCap ?? "null"; }
            catch { return p?.ToString() ?? "null"; }
        }

        private static string SafeJobDef(Pawn p)
        {
            try { return p?.CurJobDef?.defName ?? "null"; }
            catch { return "err"; }
        }

        private static string SafeLordSummary(object lord)
        {
            object job = GetLordJob(lord);
            if (job == null) return "lordJob=null";
            return job.GetType().Name;
        }
    }
}
