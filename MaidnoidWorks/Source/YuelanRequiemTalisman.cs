using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MaidnoidWorks
{
    // Yuelan's requiem talisman: stop one corpse from rotting for a few days.
    // Vanilla CompRottable already has a saved "disabled" switch, so the talisman only flips it and
    // remembers when to flip it back. One game component owns every sealed corpse; it checks expiry
    // on the rare-tick cadence and draws the talisman over sealed corpses on the current map.
    public sealed class CompProperties_AbilityRequiemTalisman : CompProperties_AbilityEffect
    {
        public int durationTicks = 300000;

        public CompProperties_AbilityRequiemTalisman() { compClass = typeof(CompAbilityEffect_RequiemTalisman); }
    }

    public sealed class CompAbilityEffect_RequiemTalisman : CompAbilityEffect
    {
        private new CompProperties_AbilityRequiemTalisman Props => (CompProperties_AbilityRequiemTalisman)props;

        private static CompRottable RottableOf(LocalTargetInfo target)
        {
            Corpse corpse = target.Thing as Corpse;
            if (corpse == null || !corpse.Spawned) return null;
            CompRottable rot = corpse.GetComp<CompRottable>();
            if (rot == null || rot.Stage == RotStage.Dessicated) return null;
            return rot;
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest) => RottableOf(target) != null;

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (RottableOf(target) == null)
            {
                if (throwMessages)
                    Messages.Message("MW_RequiemTalisman_Invalid".Translate(), target.ToTargetInfo(parent.pawn.Map),
                        MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            if (!(target.Thing is Corpse corpse) || RottableOf(target) == null) return;
            GameComponent_RequiemTalisman.Instance?.Seal(corpse, Props.durationTicks);
            FleckMaker.Static(corpse.Position, corpse.Map, FleckDefOf.PsycastAreaEffect, 1.5f);
        }
    }

    public sealed class RequiemTalismanEntry : IExposable
    {
        public Corpse corpse;
        public int expireTick;
        public bool wasDisabled;

        public void ExposeData()
        {
            Scribe_References.Look(ref corpse, "corpse");
            Scribe_Values.Look(ref expireTick, "expireTick");
            Scribe_Values.Look(ref wasDisabled, "wasDisabled");
        }
    }

    [StaticConstructorOnStartup]
    internal static class RequiemTalismanGraphics
    {
        public static readonly Material Talisman =
            MaterialPool.MatFrom("UI/MaidnoidWorks/Talents/RequiemTalisman", ShaderDatabase.Transparent);
    }

    public sealed class GameComponent_RequiemTalisman : GameComponent
    {
        private const float DrawSize = 0.6f;
        private List<RequiemTalismanEntry> entries = new List<RequiemTalismanEntry>();

        public GameComponent_RequiemTalisman(Game game) { }

        public static GameComponent_RequiemTalisman Instance => Current.Game?.GetComponent<GameComponent_RequiemTalisman>();

        public void Seal(Corpse corpse, int durationTicks)
        {
            CompRottable rot = corpse.GetComp<CompRottable>();
            if (rot == null) return;
            int until = Find.TickManager.TicksGame + durationTicks;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].corpse != corpse) continue;
                entries[i].expireTick = until;
                rot.disabled = true;
                return;
            }
            entries.Add(new RequiemTalismanEntry { corpse = corpse, expireTick = until, wasDisabled = rot.disabled });
            rot.disabled = true;
        }

        private static bool Gone(Corpse corpse) => corpse == null || corpse.Destroyed || corpse.Discarded;

        public override void GameComponentTick()
        {
            if (entries.Count == 0 || Find.TickManager.TicksGame % 250 != 0) return;
            int now = Find.TickManager.TicksGame;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                RequiemTalismanEntry entry = entries[i];
                if (Gone(entry.corpse))
                {
                    entries.RemoveAt(i);
                    continue;
                }
                if (now < entry.expireTick) continue;
                CompRottable rot = entry.corpse.GetComp<CompRottable>();
                if (rot != null) rot.disabled = entry.wasDisabled;
                Pawn inner = entry.corpse.InnerPawn;
                if (inner != null && entry.corpse.SpawnedOrAnyParentSpawned)
                    Messages.Message("MW_RequiemTalisman_Expired".Translate(inner.LabelShort, inner),
                        new LookTargets(entry.corpse), MessageTypeDefOf.NeutralEvent, false);
                entries.RemoveAt(i);
            }
        }

        public override void GameComponentUpdate()
        {
            if (entries.Count == 0) return;
            Map map = Find.CurrentMap;
            if (map == null || WorldRendererUtility.WorldSelected) return;
            float altitude = AltitudeLayer.MetaOverlays.AltitudeFor();
            for (int i = 0; i < entries.Count; i++)
            {
                Corpse corpse = entries[i].corpse;
                if (Gone(corpse) || !corpse.Spawned || corpse.Map != map) continue;
                Vector3 pos = corpse.DrawPos;
                pos.y = altitude;
                pos.z += 0.2f;
                Matrix4x4 matrix = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(DrawSize, 1f, DrawSize));
                Graphics.DrawMesh(MeshPool.plane10, matrix, RequiemTalismanGraphics.Talisman, 0);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving) entries.RemoveAll(e => Gone(e?.corpse));
            Scribe_Collections.Look(ref entries, "entries", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                entries ??= new List<RequiemTalismanEntry>();
                entries.RemoveAll(e => e?.corpse == null);
            }
        }
    }
}
