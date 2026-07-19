using UnityEngine;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 스택 수에 따라 텍스처를 바꾼다. 스택 절반 미만이면 '더미(Pile)', 절반 이상이면 '병(Bottle)'.
    /// 폴더 안 텍스처는 알파벳 순으로 subGraphics에 담기므로 _a = 더미(적을 때), _b = 병(많을 때).
    /// (바닐라 Graphic_StackCount는 stackCount==1에서만 첫 텍스처라 전환이 너무 이름 → 50% 임계값으로 교체)
    /// </summary>
    public class Graphic_PileToBottle : Graphic_StackCount
    {
        private Graphic PickFor(Thing thing)
        {
            if (subGraphics == null || subGraphics.Length == 0) return this;
            if (subGraphics.Length == 1 || thing == null) return subGraphics[0];
            int limit = (thing.def != null && thing.def.stackLimit > 1) ? thing.def.stackLimit : 75;
            return (thing.stackCount * 2 < limit)
                ? subGraphics[0]
                : subGraphics[subGraphics.Length - 1];
        }

        public override Material MatSingle
            => (subGraphics != null && subGraphics.Length > 0) ? subGraphics[0].MatSingle : base.MatSingle;

        public override Material MatSingleFor(Thing thing)
            => PickFor(thing).MatSingle;

        public override Material MatAt(Rot4 rot, Thing thing = null)
            => PickFor(thing).MatAt(rot, thing);

        public override void DrawWorker(Vector3 loc, Rot4 rot, ThingDef thingDef, Thing thing, float extraRotation)
            => PickFor(thing).DrawWorker(loc, rot, thingDef, thing, extraRotation);
    }
}
