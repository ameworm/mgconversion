using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    // on the witch race: with royalty she always has at least this psylink level
    public class HediffCompProperties_WitchPsylink : HediffCompProperties
    {
        public int level = 1;

        public HediffCompProperties_WitchPsylink()
        {
            compClass = typeof(HediffComp_WitchPsylink);
        }
    }

    public class HediffComp_WitchPsylink : HediffComp
    {
        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            if (!ModsConfig.RoyaltyActive || Find.TickManager.TicksGame % 2500 >= delta)
                return;
            Pawn p = Pawn;
            if (p.Dead || !p.RaceProps.Humanlike || p.health.hediffSet.GetBrain() == null)
                return;
            int want = ((HediffCompProperties_WitchPsylink)props).level;
            int have = p.GetPsylinkLevel();
            if (have < want)
                p.ChangePsylinkLevel(want - have, p.Faction == Faction.OfPlayer);
        }
    }

    // on a spell: tells the game someone cast it, so ideos can have feelings about it
    public class CompProperties_AbilityRecordEvent : CompProperties_AbilityEffect
    {
        public HistoryEventDef eventDef;

        public CompProperties_AbilityRecordEvent()
        {
            compClass = typeof(CompAbilityEffect_RecordEvent);
        }
    }

    public class CompAbilityEffect_RecordEvent : CompAbilityEffect
    {
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            HistoryEventDef ev = ((CompProperties_AbilityRecordEvent)props).eventDef;
            if (ev != null && parent.pawn != null)
                Find.HistoryEventsManager.RecordEvent(new HistoryEvent(ev, parent.pawn.Named(HistoryEventArgsNames.Doer)));
        }
    }
}
