using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    [StaticConstructorOnStartup]
    public static class MGC_Harmony
    {
        static MGC_Harmony()
        {
            new Harmony("ameworm.MGConversion").PatchAll();
        }
    }

    // vanilla wipes skin/hair colour when hair or skin genes get added after the race, this puts the race colours back
    [HarmonyPatch(typeof(Pawn_GeneTracker), "Notify_GenesChanged")]
    public static class Patch_KeepRaceColors
    {
        static void Postfix(Pawn_GeneTracker __instance)
        {
            Pawn p = __instance.pawn;
            if (p?.story == null || p.health?.hediffSet == null)
                return;
            BigAndSmall.CompProperties_Race race = null;
            foreach (Hediff h in p.health.hediffSet.hediffs)
            {
                if (h is HediffWithComps hw && hw.comps != null)
                {
                    race = hw.comps.Select(c => c.props).OfType<BigAndSmall.CompProperties_Race>().FirstOrDefault();
                    if (race != null)
                        break;
                }
            }
            if (race == null)
                return;
            BigAndSmall.BSCache cache = BigAndSmall.FastAcccess.GetCache(p);

            List<Color> hair = race.HairColorOverride;
            if (hair != null && hair.Count > 0 && !hair.Contains(p.story.HairColor))
                p.story.HairColor = Keep(hair, cache?.overridenHairColor);

            if (race.skinIsHairColor)
                p.story.skinColorOverride = p.story.HairColor;
            else
            {
                List<Color> skin = race.SkinColorOverride;
                if (skin != null && skin.Count > 0 && !(p.story.skinColorOverride is Color cur && skin.Contains(cur)))
                    p.story.skinColorOverride = Keep(skin, cache?.overridenSkinColor);
            }
        }

        // b&s never picks the last one so we dont either
        static Color Keep(List<Color> list, Color? had)
        {
            if (had is Color c && list.Contains(c))
                return c;
            return list.Count <= 1 ? list[0] : list[Rand.Range(0, list.Count - 1)];
        }
    }

    // put on a xenotype: kids of these two parent xenotypes become it
    public class HybridExtension : DefModExtension
    {
        public List<XenotypeDef> parents = new List<XenotypeDef>();
        public float chance = 1f;
    }

    // a vampire parent always gives a dhampir, other special pairs come from HybridExtension
    [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome))]
    public static class Patch_HybridBirth
    {
        static void Postfix(Thing __result, Pawn geneticMother, Pawn father)
        {
            if (!(__result is Pawn baby) || baby.genes == null)
                return;
            XenotypeDef target = null;
            if (IsVampire(geneticMother) || IsVampire(father))
                target = DefDatabase<XenotypeDef>.GetNamedSilentFail("MGC_Dhampir");
            else
                target = FindHybrid(geneticMother?.genes?.Xenotype, father?.genes?.Xenotype);
            if (target != null)
                MakeInto(baby, target);
        }

        static XenotypeDef FindHybrid(XenotypeDef a, XenotypeDef b)
        {
            if (a == null || b == null)
                return null;
            foreach (XenotypeDef x in DefDatabase<XenotypeDef>.AllDefsListForReading)
            {
                HybridExtension ext = x.GetModExtension<HybridExtension>();
                if (ext == null || ext.parents.Count < 2)
                    continue;
                bool match = (a == ext.parents[0] && b == ext.parents[1]) || (a == ext.parents[1] && b == ext.parents[0]);
                if (match)
                    return Rand.Chance(ext.chance) ? x : null;
            }
            return null;
        }

        static void MakeInto(Pawn baby, XenotypeDef x)
        {
            foreach (Gene g in baby.genes.Endogenes.ToList())
            {
                if (g.def.endogeneCategory == EndogeneCategory.None && !x.genes.Contains(g.def))
                    baby.genes.RemoveGene(g);
            }
            baby.genes.SetXenotype(x);
            baby.genes.xenotypeName = null;
            baby.genes.iconDef = null;
        }

        static bool IsVampire(Pawn p)
        {
            GeneDef bloodfeeder = DefDatabase<GeneDef>.GetNamedSilentFail("Bloodfeeder");
            return p?.genes != null && bloodfeeder != null && p.genes.HasActiveGene(bloodfeeder);
        }
    }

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

    // put on a creature: after some days it turns into one of these pawnkinds (larvae into bug girls)
    public class CompProperties_GrowIntoPawn : CompProperties
    {
        public FloatRange days = new FloatRange(8f, 12f);
        public List<PawnKindDef> kinds = new List<PawnKindDef>();

        public CompProperties_GrowIntoPawn()
        {
            compClass = typeof(CompGrowIntoPawn);
        }
    }

    public class CompGrowIntoPawn : ThingComp
    {
        int ticksLeft = -1;

        CompProperties_GrowIntoPawn Props => (CompProperties_GrowIntoPawn)props;

        public override void CompTick()
        {
            Pawn larva = parent as Pawn;
            if (larva == null || !larva.Spawned || larva.Dead)
                return;
            if (ticksLeft < 0)
                ticksLeft = (int)(Props.days.RandomInRange * GenDate.TicksPerDay);
            ticksLeft--;
            if (ticksLeft <= 0)
                GrowUp(larva);
        }

        void GrowUp(Pawn larva)
        {
            if (Props.kinds.NullOrEmpty())
                return;
            Map map = larva.Map;
            IntVec3 pos = larva.Position;
            Faction faction = larva.Faction ?? Faction.OfInsects;
            Lord lord = larva.GetLord();

            PawnKindDef kind = Props.kinds.RandomElement();
            Pawn girl = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true));
            GenSpawn.Spawn(girl, pos, map);
            // join the larva's group before it goes so the group doesnt fall apart
            if (lord != null)
                lord.AddPawn(girl);

            bool ours = faction == Faction.OfPlayer;
            string name = larva.LabelShortCap;
            larva.Destroy(DestroyMode.Vanish);

            if (ours)
                Find.LetterStack.ReceiveLetter("MGC_LarvaGrewLabel".Translate(), "MGC_LarvaGrewText".Translate(name, girl.LabelShortCap, kind.label), LetterDefOf.PositiveEvent, girl);
        }

        public override string CompInspectStringExtra()
        {
            if (ticksLeft < 0)
                return null;
            return "MGC_GrowsUpIn".Translate(ticksLeft.ToStringTicksToPeriod());
        }

        public override void PostExposeData()
        {
            Scribe_Values.Look(ref ticksLeft, "MGC_ticksLeft", -1);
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
