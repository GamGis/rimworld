using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    public class CompProperties_MechPersonality : CompProperties
    {
        public CompProperties_MechPersonality()
        {
            compClass = typeof(Comp_MechPersonality);
        }
    }

    public class Comp_MechPersonality : ThingComp
    {
        private PersonalityDef personality;

        public PersonalityDef Personality => personality;
        public bool HasPersonality => personality != null;

        // 인격은 자동으로 붙지 않는다. 플레이어가 인격 주입기로 부여해야 생긴다.
        // (적대 세력이 굴리는 양산형 기체에까지 성격이 붙어 어색하다는 피드백 반영)
        // 주입기의 "무작위 부여" 경로는 SetPersonality(null) → RerollPersonality 가 담당한다.
        public void EnsureRolled()
        {
            if (personality != null) return;
            var all = DefDatabase<PersonalityDef>.AllDefsListForReading;
            if (all.Count > 0) personality = all.RandomElement();
        }

        // 관계(고백·연인·약혼) 대상이 될 수 있는지. 인격 시스템을 켠 저장에서는 인격이 부여된 기체만 해당한다.
        // 시스템을 끈 저장에서는 인격 개념 자체가 없으므로 종전처럼 제한하지 않는다.
        public static bool AllowsRelationship(Pawn mech)
        {
            if (!MechLoversMod.PersonalitiesOn) return true;
            Comp_MechPersonality comp = mech?.TryGetComp<Comp_MechPersonality>();
            return comp != null && comp.HasPersonality;
        }

        public void RerollPersonality()
        {
            RemoveAllPassives();
            var all = DefDatabase<PersonalityDef>.AllDefsListForReading;
            if (all.Count > 0)
            {
                List<PersonalityDef> candidates = new List<PersonalityDef>();
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] != personality) candidates.Add(all[i]);
                }
                personality = candidates.Count > 0 ? candidates.RandomElement() : all.RandomElement();
            }
            SyncPassive();
            PushRimTalk();
        }

        public void SetPersonality(PersonalityDef pd)
        {
            if (pd == null) { RerollPersonality(); return; }
            RemoveAllPassives();
            personality = pd;
            SyncPassive();
            PushRimTalk();
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!(parent is Pawn p) || !p.RaceProps.IsMechanoid) return;
            // 여기서 EnsureRolled 를 부르지 않는다. 인격은 주입기로 부여될 때만 생긴다.
            // 이미 인격이 저장돼 있던 기존 기체는 아래 두 호출로 그대로 복원된다.
            SyncPassive();
            PushRimTalk();
        }

        public override void CompTickRare()
        {
            base.CompTickRare();
            SyncPassive();
            PushRimTalk();
        }

        // RimTalk 페르소나 동기화 (촉매 사용된 메카에만, 기본/우리 텍스트일 때만)
        private void PushRimTalk()
        {
            if (!MechLoversMod.PersonalitiesOn || personality == null) return;
            RimTalkBridge.TryApply(parent as Pawn, personality.rimTalkPersona);
        }

        private void SyncPassive()
        {
            if (!(parent is Pawn p) || p.health == null || personality == null) return;
            HediffDef def = personality.passiveHediff;
            if (def == null) return;

            bool want = MechLoversMod.PersonalitiesOn;
            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (want && h == null) p.health.AddHediff(def);
            else if (!want && h != null) p.health.RemoveHediff(h);
        }

        private void RemoveAllPassives()
        {
            if (!(parent is Pawn p) || p.health == null) return;
            foreach (PersonalityDef pd in DefDatabase<PersonalityDef>.AllDefsListForReading)
            {
                if (pd.passiveHediff == null) continue;
                Hediff h = p.health.hediffSet.GetFirstHediffOfDef(pd.passiveHediff);
                if (h != null) p.health.RemoveHediff(h);
            }
        }

        public override string CompInspectStringExtra()
        {
            string result = null;
            if (MechLoversMod.PersonalitiesOn && personality != null)
                result = "MechLovers_PersonalityLabel".Translate() + ": " + personality.LabelCap;

            string wedding = WeddingInspectLine(parent as Pawn);
            if (!wedding.NullOrEmpty())
                result = result.NullOrEmpty() ? wedding : result + "\n" + wedding;

            return result;
        }

        // 우리가 만드는 결혼식 표시 라인. 바닐라 Lord 접두어(LordReportAttendingMarriageCeremony)를
        // 그대로 써서 어떤 언어에서도 바닐라 라인과 스타일이 맞고, 중복 제거도 언어 독립적으로 된다.
        // HarmonyPatches의 중복 제거 패치가 이 값을 그대로 비교하므로 internal 로 노출한다.
        internal static string WeddingInspectLine(Pawn mech)
        {
            if (!MechWeddingUtil.IsMech(mech) || mech.Map?.lordManager == null) return null;

            Pawn partner = null;
            Pawn celebrant = null;
            if (!TryFindMarriageContext(mech, out partner, out celebrant)) return null;

            string prefix = MechLoversI18n.MarriageLordPrefix;

            if (partner != null)
                return prefix + ": " + "MechLovers_Wedding_Inspect_Marrying".Translate(partner.LabelShort);

            if (celebrant != null)
                return prefix + ": " + "MechLovers_Wedding_Inspect_Guarding".Translate(celebrant.LabelShort);

            return prefix.EndWithPeriod();
        }

        private static bool TryFindMarriageContext(Pawn mech, out Pawn partner, out Pawn celebrant)
        {
            partner = null;
            celebrant = null;

            List<object> lords = GetMarriageLords(mech.Map);
            for (int i = 0; i < lords.Count; i++)
            {
                object lord = lords[i];
                List<Pawn> owned = GetOwnedPawns(lord);
                if (!ContainsPawn(owned, mech)) continue;

                List<DirectPawnRelation> rels = mech.relations?.DirectRelations;
                if (rels == null) return true;

                for (int r = 0; r < rels.Count; r++)
                {
                    DirectPawnRelation rel = rels[r];
                    Pawn other = rel?.otherPawn;
                    if (!IsHuman(other) || !ContainsPawn(owned, other)) continue;

                    if (rel.def == PawnRelationDefOf.Fiance)
                    {
                        if (IsActualWeddingPair(lord, other, mech))
                        {
                            partner = other;
                            return true;
                        }

                        if (celebrant == null)
                            celebrant = other;
                        continue;
                    }

                    if (celebrant == null &&
                        (rel.def == MechLoversDefOf.MechLovers_MechLover || rel.def == MechLoversDefOf.MechLovers_MechSpouse))
                    {
                        celebrant = other;
                    }
                }

                return true;
            }

            return false;
        }


        private static bool IsActualWeddingPair(object lord, Pawn human, Pawn mech)
        {
            if (lord == null || human == null || mech == null) return false;

            object lordJob = GetLordJob(lord);
            if (ObjectHasDirectPawnPair(lordJob, human, mech)) return true;

            object toil = GetCurrentLordToil(lord);
            if (ObjectHasDirectPawnPair(toil, human, mech)) return true;

            return HumanInspectMentionsMechMarriage(human, mech);
        }

        private static bool ObjectHasDirectPawnPair(object obj, Pawn human, Pawn mech)
        {
            if (obj == null) return false;

            bool sawHuman = false;
            bool sawMech = false;
            Type type = obj.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            FieldInfo[] fields = type.GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].FieldType != typeof(Pawn)) continue;
                Pawn value = null;
                try { value = fields[i].GetValue(obj) as Pawn; } catch { }
                if (value == human) sawHuman = true;
                if (value == mech) sawMech = true;
            }

            PropertyInfo[] props = type.GetProperties(flags);
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i].PropertyType != typeof(Pawn)) continue;
                if (props[i].GetIndexParameters().Length != 0) continue;
                Pawn value = null;
                try { value = props[i].GetValue(obj, null) as Pawn; } catch { }
                if (value == human) sawHuman = true;
                if (value == mech) sawMech = true;
            }

            return sawHuman && sawMech;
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

        private static bool HumanInspectMentionsMechMarriage(Pawn human, Pawn mech)
        {
            string inspect = null;
            try { inspect = human.GetInspectString(); } catch { }
            if (inspect.NullOrEmpty()) return false;
            if (!ContainsAnyPawnLabel(inspect, mech)) return false;

            // 결혼식 진행 중인 폰의 인스펙트 라인은 바닐라 Lord 접두어를 포함한다(언어 독립).
            string prefix = MechLoversI18n.MarriageLordPrefix;
            if (!prefix.NullOrEmpty() && inspect.Contains(prefix)) return true;

            // 구버전/영어권 폴백
            return inspect.Contains("결혼") ||
                   inspect.IndexOf("marry", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   inspect.IndexOf("marriage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   inspect.IndexOf("wedding", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsAnyPawnLabel(string text, Pawn pawn)
        {
            if (text.NullOrEmpty() || pawn == null) return false;

            try
            {
                string label = pawn.LabelShort;
                if (!label.NullOrEmpty() && text.Contains(label)) return true;
            }
            catch { }

            try
            {
                string cap = pawn.LabelShortCap.ToString();
                if (!cap.NullOrEmpty() && text.Contains(cap)) return true;
            }
            catch { }

            try
            {
                string name = pawn.Name?.ToStringShort;
                if (!name.NullOrEmpty() && text.Contains(name)) return true;
            }
            catch { }

            return false;
        }        private static bool IsHuman(Pawn pawn)
        {
            return pawn?.RaceProps != null && pawn.RaceProps.Humanlike && !pawn.RaceProps.IsMechanoid;
        }

        private static List<object> GetMarriageLords(Map map)
        {
            List<object> result = new List<object>();
            object manager = map?.lordManager;
            if (manager == null) return result;

            object raw = null;
            try
            {
                FieldInfo field = AccessTools.Field(manager.GetType(), "lords");
                if (field != null) raw = field.GetValue(manager);
                if (raw == null)
                {
                    PropertyInfo prop = AccessTools.Property(manager.GetType(), "Lords");
                    if (prop != null) raw = prop.GetValue(manager, null);
                }
            }
            catch { }

            IEnumerable enumerable = raw as IEnumerable;
            if (enumerable == null) return result;

            foreach (object lord in enumerable)
            {
                object job = GetLordJob(lord);
                string name = job?.GetType().FullName ?? job?.GetType().Name;
                if (!name.NullOrEmpty() && name.IndexOf("Marriage", StringComparison.OrdinalIgnoreCase) >= 0)
                    result.Add(lord);
            }

            return result;
        }

        private static object GetLordJob(object lord)
        {
            if (lord == null) return null;
            try
            {
                PropertyInfo prop = AccessTools.Property(lord.GetType(), "LordJob");
                if (prop != null) return prop.GetValue(lord, null);

                FieldInfo field = AccessTools.Field(lord.GetType(), "lordJob") ?? AccessTools.Field(lord.GetType(), "LordJob");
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

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Defs.Look(ref personality, "mechPersonality");
        }
    }
}
