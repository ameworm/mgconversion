using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    public class CompProperties_UseEffectGiveGene : CompProperties_UseEffect
    {
        public GeneDef gene;

        public CompProperties_UseEffectGiveGene()
        {
            compClass = typeof(CompUseEffect_GiveGene);
        }
    }

    public class CompUseEffect_GiveGene : CompUseEffect
    {
        GeneDef Gene => ((CompProperties_UseEffectGiveGene)props).gene;

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            if (usedBy.genes != null && !usedBy.genes.HasActiveGene(Gene))
                usedBy.genes.AddGene(Gene, true);
        }
    }

    // on a usable item: opening it drops whatever the thing set maker rolls (parcels)
    public class CompProperties_UseEffectOpenBox : CompProperties_UseEffect
    {
        public ThingSetMakerDef contents;

        public CompProperties_UseEffectOpenBox()
        {
            compClass = typeof(CompUseEffect_OpenBox);
        }
    }

    public class CompUseEffect_OpenBox : CompUseEffect
    {
        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            ThingSetMakerDef maker = ((CompProperties_UseEffectOpenBox)props).contents;
            Map map = parent.MapHeld;
            if (maker == null || map == null)
                return;
            List<Thing> things = maker.root.Generate();
            foreach (Thing t in things)
                GenPlace.TryPlaceThing(t, parent.PositionHeld, map, ThingPlaceMode.Near);
            if (things.Count > 0)
                Messages.Message("MGC_ParcelOpened".Translate(usedBy.LabelShort, things[0].LabelCap), new LookTargets(things), MessageTypeDefOf.PositiveEvent);
        }
    }

    // drops stuff next to the pawn every so often. cow girl milk
    public class HediffCompProperties_Produce : HediffCompProperties
    {
        public ThingDef thing;
        public int count = 1;
        public float intervalDays = 1f;

        public HediffCompProperties_Produce()
        {
            compClass = typeof(HediffComp_Produce);
        }
    }

    public class HediffComp_Produce : HediffComp
    {
        int ticksLeft = -1;

        HediffCompProperties_Produce Props => (HediffCompProperties_Produce)props;
        int Interval => Mathf.Max(1, (int)(Props.intervalDays * GenDate.TicksPerDay));

        // adults only, and not while starving
        bool CanProduce => Pawn.Spawned && !Pawn.Dead && Pawn.DevelopmentalStage.Adult() && !(Pawn.needs?.food?.Starving ?? false);

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            if (ticksLeft < 0)
                ticksLeft = Interval;
            if (!CanProduce)
                return;
            ticksLeft -= delta;
            if (ticksLeft > 0)
                return;
            ticksLeft = Interval;
            Thing t = ThingMaker.MakeThing(Props.thing);
            t.stackCount = Props.count;
            GenPlace.TryPlaceThing(t, Pawn.Position, Pawn.Map, ThingPlaceMode.Near);
        }

        public override string CompTipStringExtra => ticksLeft > 0 ? "MGC_ProduceNext".Translate(Props.thing.label, ticksLeft.ToStringTicksToPeriod()) : null;

        public override void CompExposeData()
        {
            Scribe_Values.Look(ref ticksLeft, "MGC_produceTicks", -1);
        }
    }

    // drops stuff where they die, like slime gel. scales with body size
    public class HediffCompProperties_DropOnDeath : HediffCompProperties
    {
        public ThingDef thing;
        public IntRange count = new IntRange(10, 20);

        public HediffCompProperties_DropOnDeath()
        {
            compClass = typeof(HediffComp_DropOnDeath);
        }
    }

    public class HediffComp_DropOnDeath : HediffComp
    {
        public HediffCompProperties_DropOnDeath Props => (HediffCompProperties_DropOnDeath)props;

        public override void Notify_PawnKilled()
        {
            base.Notify_PawnKilled();
            Pawn p = Pawn;
            if (Props.thing == null || !p.Spawned)
                return;
            int n = Mathf.RoundToInt(Props.count.RandomInRange * p.BodySize);
            while (n > 0)
            {
                Thing t = ThingMaker.MakeThing(Props.thing);
                t.stackCount = Mathf.Min(n, Props.thing.stackLimit);
                n -= t.stackCount;
                GenPlace.TryPlaceThing(t, p.Position, p.Map, ThingPlaceMode.Near);
            }
        }
    }
}
