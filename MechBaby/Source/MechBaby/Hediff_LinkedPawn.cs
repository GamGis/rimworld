using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;

namespace MechBaby
{
    // ============================================================
    //  Hediff_LinkedPawn
    //  하나 이상의 상대 폰과 연결된 Hediff.
    //  - 아이의 "메카 출생" → 어머니 메카 이름 표시
    //  - 메카의 "모성 기록" → 자식들 이름 목록 표시
    // ============================================================
    public class Hediff_LinkedPawn : HediffWithComps
    {
        public List<Pawn> linkedPawns = new List<Pawn>();

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref linkedPawns, "linkedPawns", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && linkedPawns == null)
            {
                linkedPawns = new List<Pawn>();
            }
        }

        public void AddLinkedPawn(Pawn pawn)
        {
            if (pawn != null && !linkedPawns.Contains(pawn))
            {
                linkedPawns.Add(pawn);
            }
        }

        public override string LabelInBrackets
        {
            get
            {
                if (linkedPawns == null || linkedPawns.Count == 0)
                {
                    return base.LabelInBrackets;
                }

                // 살아있는/유효한 폰만 필터링
                var validPawns = linkedPawns.Where(p => p != null && !p.Destroyed).ToList();
                if (validPawns.Count == 0) return base.LabelInBrackets;

                if (validPawns.Count == 1)
                {
                    return validPawns[0].LabelShort;
                }

                // 여러 명이면 이름들 콤마로 연결
                return string.Join(", ", validPawns.Select(p => p.LabelShort));
            }
        }

        public override string Description
        {
            get
            {
                StringBuilder sb = new StringBuilder(base.Description);
                if (linkedPawns != null && linkedPawns.Any())
                {
                    sb.AppendLine();
                    sb.AppendLine();
                    foreach (Pawn p in linkedPawns.Where(p => p != null))
                    {
                        sb.AppendLine($"• {p.LabelCap}");
                    }
                }
                return sb.ToString();
            }
        }
    }
}
