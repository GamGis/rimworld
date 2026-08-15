using RimWorld;
using UnityEngine;
using Verse;

namespace MechLovers
{
    // 충전 침대에 누운 메카만을 위한 파란 충전 실루엣.
    //
    // 바닐라 Graphic_PawnBodySilhouette는 침대 위에서 story와 사람형 머리 오프셋을 요구한다.
    // 이 그래픽은 전용 Mote Def에서만 비인간형 몸체 경로를 사용한다. Pawn.DrawPos를 그대로 쓰고,
    // 침대의 bed_showSleeperBody는 무시한다. 그 값은 본체를 침구 아래 숨길지 정하는 설정이지,
    // 몸 위에 얹는 충전 에너지 오버레이를 숨길 이유는 아니기 때문이다.
    public class Graphic_MechBedChargingSilhouette : Graphic_Mote
    {
        private GraphicRequest request;

        private Pawn lastPawn;

        private Rot4 lastFacing;

        private Material bodyMaterial;

        protected override bool ForcePropertyBlock => true;

        public override void Init(GraphicRequest req)
        {
            data = req.graphicData;
            path = req.path;
            maskPath = req.maskPath;
            color = req.color;
            colorTwo = req.colorTwo;
            drawSize = req.drawSize;
            request = req;
        }

        public override void DrawWorker(
            Vector3 loc,
            Rot4 rot,
            ThingDef thingDef,
            Thing thing,
            float extraRotation)
        {
            Mote mote = thing as Mote;
            if (mote == null)
            {
                return;
            }

            Corpse corpse = mote.link1.Target.Thing as Corpse;
            Pawn pawn = corpse?.InnerPawn ?? mote.link1.Target.Thing as Pawn ?? lastPawn;
            if (pawn?.RaceProps?.IsMechanoid != true)
            {
                return;
            }

            PawnRenderer renderer = pawn.Drawer?.renderer;
            if (renderer?.renderTree == null || !renderer.renderTree.Resolved)
            {
                return;
            }

            Rot4 facing = pawn.GetPosture() == PawnPosture.Standing
                ? pawn.Rotation
                : renderer.LayingFacing();
            Vector3 drawPos = pawn.DrawPos;
            drawPos.y = mote.def.Altitude;

            Graphic bodyGraphic = renderer.BodyGraphic;
            if (bodyGraphic == null)
            {
                return;
            }

            if (lastPawn != pawn || lastFacing != facing || bodyMaterial == null)
            {
                bodyMaterial = MakeMaterial(request, bodyGraphic.MatAt(facing).mainTexture);
            }

            Mesh mesh = bodyGraphic.MeshAt(facing);
            bodyMaterial.SetVector(
                ShaderPropertyIDs.PawnCenterWorld,
                new Vector4(drawPos.x, drawPos.z, 0f, 0f));
            bodyMaterial.SetVector(
                ShaderPropertyIDs.PawnDrawSizeWorld,
                new Vector4(mesh.bounds.size.x, mesh.bounds.size.z, 0f, 0f));
            bodyMaterial.SetFloat(ShaderPropertyIDs.AgeSecs, mote.AgeSecs);

            Color drawColor = color;
            drawColor.a *= mote.Alpha;
            bodyMaterial.SetColor(ShaderPropertyIDs.Color, drawColor);

            Quaternion rotation = Quaternion.AngleAxis(
                pawn.GetPosture() == PawnPosture.Standing
                    ? 0f
                    : renderer.BodyAngle(PawnRenderFlags.None),
                Vector3.up);

            // BasicBedBase는 bed_showSleeperBody=false다. 바닐라 몸 실루엣의 조건을 복제하면
            // 충전 오버레이까지 통째로 건너뛰므로, 전용 모트는 항상 몸체 Mesh를 그린다.
            GenDraw.DrawMeshNowOrLater(
                mesh, drawPos, rotation, bodyMaterial, drawNow: false);

            lastPawn = pawn;
            lastFacing = facing;
        }

        private Material MakeMaterial(GraphicRequest req, Texture mainTexture)
        {
            return MaterialPool.MatFrom(new MaterialRequest
            {
                mainTex = mainTexture,
                shader = req.shader,
                color = color,
                colorTwo = colorTwo,
                renderQueue = req.renderQueue,
                shaderParameters = req.shaderParameters
            });
        }
    }
}
