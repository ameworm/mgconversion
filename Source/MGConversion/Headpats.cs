using RimWorld;
using Verse;

namespace MGConversion
{
    // only dog girls get headpats, and only from someone who likes them
    public class InteractionWorker_Headpat : InteractionWorker
    {
        public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
        {
            if (recipient.def.defName != "MGC_Doggirl" || initiator.relations == null)
                return 0f;
            if (initiator.relations.OpinionOf(recipient) < 0)
                return 0f;
            return 0.3f;
        }
    }
}
