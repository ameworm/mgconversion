using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MGConversion
{
    // all this lives in the biotech folder, so look it up by name instead of defof
    public static class ThiefDefOf
    {
        public static MentalStateDef MGC_CatThief => DefDatabase<MentalStateDef>.GetNamed("MGC_CatThief");
        public static FactionDef MGC_FeralCats => DefDatabase<FactionDef>.GetNamed("MGC_FeralCats");
        public static PawnKindDef MGC_CatThief_Kind => DefDatabase<PawnKindDef>.GetNamed("MGC_CatThief");
    }

    public class IncidentWorker_CatThieves : IncidentWorker
    {
        Faction Cats => Find.FactionManager.FirstFactionOfDef(ThiefDefOf.MGC_FeralCats);

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Faction f = Cats;
            Map map = (Map)parms.target;
            return f != null && !f.defeated && !f.HostileTo(Faction.OfPlayer)
                && RCellFinder.TryFindRandomPawnEntryCell(out _, map, CellFinder.EdgeRoadChance_Neutral);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            Faction f = Cats;
            if (f == null || !RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Neutral))
                return false;
            if (!RCellFinder.TryFindRandomSpotJustOutsideColony(entry, map, out IntVec3 chill))
                chill = entry;

            List<Pawn> cats = new List<Pawn>();
            int count = Rand.RangeInclusive(2, 4);
            for (int i = 0; i < count; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(ThiefDefOf.MGC_CatThief_Kind, f, PawnGenerationContext.NonPlayer, tile: map.Tile));
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 4), map);
                cats.Add(p);
            }
            int turnAfter = Rand.RangeInclusive(2500, 7500);
            LordMaker.MakeNewLord(f, new LordJob_CatVisit(chill, turnAfter), map, cats);

            // same look as a normal visitor letter, thats the whole trick
            SendStandardLetter("MGC_CatVisitLabel".Translate(), "MGC_CatVisitText".Translate(f.NameColored), LetterDefOf.NeutralEvent, parms, cats[0]);
            return true;
        }
    }

    public class LordJob_CatVisit : LordJob
    {
        IntVec3 chill;
        int turnAfter;

        public LordJob_CatVisit() { }

        public LordJob_CatVisit(IntVec3 chill, int turnAfter)
        {
            this.chill = chill;
            this.turnAfter = turnAfter;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil visit = new LordToil_DefendPoint(chill, 6f, 10f);
            graph.AddToil(visit);
            LordToil leave = new LordToil_ExitMap(LocomotionUrgency.Jog, false, true);
            graph.AddToil(leave);

            Transition turn = new Transition(visit, leave);
            turn.AddTrigger(new Trigger_TicksPassed(turnAfter));
            turn.AddTrigger(new Trigger_PawnHarmed());
            turn.AddPreAction(new TransitionAction_Custom(() => Turn(lord)));
            graph.AddTransition(turn);
            return graph;
        }

        static void Turn(Lord lord)
        {
            List<Pawn> thieves = new List<Pawn>();
            foreach (Pawn p in lord.ownedPawns)
            {
                if (p.Spawned && !p.Downed && p.mindState.mentalStateHandler.TryStartMentalState(ThiefDefOf.MGC_CatThief, forced: true, forceWake: true, transitionSilently: true))
                    thieves.Add(p);
            }
            if (thieves.Count > 0)
                Find.LetterStack.ReceiveLetter("MGC_CatThievesLabel".Translate(), "MGC_CatThievesText".Translate(), LetterDefOf.ThreatSmall, thieves);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref chill, "chill");
            Scribe_Values.Look(ref turnAfter, "turnAfter");
        }
    }

    // hostile to the player only, so the cat tribe itself doesnt go to war over it
    public class MentalState_CatThief : MentalState
    {
        public bool spooked;

        public override bool ForceHostileTo(Thing t) => t.Faction == Faction.OfPlayer;

        public override bool ForceHostileTo(Faction f) => f == Faction.OfPlayer;

        public override void MentalStateTick(int delta)
        {
            base.MentalStateTick(delta);
            if (!spooked && pawn.health.hediffSet.hediffs.Any(h => h is Hediff_Injury && !h.IsPermanent()))
            {
                spooked = true;
                if (pawn.carryTracker.CarriedThing != null)
                    pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref spooked, "spooked");
        }
    }

    public class JobGiver_CatThief : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!(pawn.MentalState is MentalState_CatThief state))
                return null;
            if (!RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exit, TraverseMode.ByPawn))
                return null;

            Thing food = state.spooked ? null : BestFood(pawn);
            if (food == null)
            {
                Job run = JobMaker.MakeJob(JobDefOf.Goto, exit);
                run.exitMapOnArrival = true;
                run.locomotionUrgency = LocomotionUrgency.Sprint;
                return run;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Steal, food, exit);
            job.count = Mathf.Min(food.stackCount, (int)(pawn.GetStatValue(StatDefOf.CarryingCapacity) / food.def.VolumePerUnit));
            job.locomotionUrgency = LocomotionUrgency.Jog;
            return job;
        }

        // meals first, then raw meat, then whatever else is edible
        static Thing BestFood(Pawn pawn)
        {
            Map map = pawn.Map;
            Thing best = null;
            float bestScore = 0f;
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree))
            {
                if (!t.def.IsNutritionGivingIngestible || t.def.ingestible.preferability == FoodPreferability.NeverForNutrition)
                    continue;
                if (!map.areaManager.Home[t.Position] || !pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some))
                    continue;
                float tier = t.def.ingestible.preferability >= FoodPreferability.MealAwful ? 3f : t.def.IsMeat ? 2f : 1f;
                float score = tier * 1000f - pawn.Position.DistanceTo(t.Position);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }
            return best;
        }
    }
}
