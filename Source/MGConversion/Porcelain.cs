using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    // hollow porcelain: cant be recruited while the strings are in, cutting them out frees her
    public class HediffCompProperties_HiveStrings : HediffCompProperties
    {
        public ThoughtDef freedThought;

        public HediffCompProperties_HiveStrings()
        {
            compClass = typeof(HediffComp_HiveStrings);
        }
    }

    public class HediffComp_HiveStrings : HediffComp
    {
        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            if (Pawn.guest != null && Pawn.guest.Recruitable)
                Pawn.guest.Recruitable = false;
        }

        public override void CompPostPostRemoved()
        {
            Pawn p = Pawn;
            if (p == null || p.Dead || p.Destroyed)
                return;
            if (p.guest != null)
            {
                p.guest.Recruitable = true;
                p.guest.resistance = Rand.Range(3f, 8f);
            }
            p.needs?.AddOrRemoveNeedsAsAppropriate();
            var props = (HediffCompProperties_HiveStrings)this.props;
            if (props.freedThought != null)
                p.needs?.mood?.thoughts?.memories?.TryGainMemory(props.freedThought);
            if (p.Faction == Faction.OfPlayer || p.HostFaction == Faction.OfPlayer)
                Find.LetterStack.ReceiveLetter("MGC_CutFreeLabel".Translate(), "MGC_CutFreeText".Translate(p.LabelShortCap), LetterDefOf.PositiveEvent, p);
        }
    }
}
