using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using LudeonTK;

namespace MGConversion
{
    public class DuneClaimExtension : DefModExtension
    {
        public List<BiomeDef> biomes = new List<BiomeDef>();
        public float maxDistance = 25f;
        public FloatRange firstNoticeDays = new FloatRange(10f, 20f);
        public FloatRange noticeIntervalDays = new FloatRange(20f, 40f);
        public int answerTicks = 60000;
        public float wealthFraction = 0.005f;
        public FloatRange amountRange = new FloatRange(150f, 1000f);
        public int payGoodwill = 15;
        public int recognizeGoodwill = 5;
        public int refuseGoodwill = -25;
        public HistoryEventDef payEvent;
        public HistoryEventDef recognizeEvent;
        public HistoryEventDef refuseEvent;
        public IncidentDef raidIncident;
        public IntRange raidDelayTicks = new IntRange(30000, 90000);
        public FloatRange huntIntervalDays = new FloatRange(15f, 30f);
        public FloatRange huntPoints = new FloatRange(250f, 600f);
        public int huntStayTicks = 15000;
        public string noticeLabel;
        [MustTranslate]
        public string noticeText;
        public string huntLabel;
        [MustTranslate]
        public string huntText;
        [MustTranslate]
        public string paidText;
        [MustTranslate]
        public string recognizedText;
        [MustTranslate]
        public string refusedText;

        public static Faction Find(out DuneClaimExtension ext)
        {
            foreach (Faction f in Verse.Find.FactionManager.AllFactionsListForReading)
            {
                ext = f.def.GetModExtension<DuneClaimExtension>();
                if (ext != null && !f.defeated)
                    return f;
            }
            ext = null;
            return null;
        }
    }

    // goods only, never silver, the war tax already eats that
    public static class DuneGoods
    {
        static bool Counts(Thing t)
        {
            if (t is Corpse || t.def.IsDrug)
                return t.def.IsWithinCategory(ThingCategoryDefOf.Textiles);
            return t.def.IsNutritionGivingIngestible || t.def.IsWithinCategory(ThingCategoryDefOf.Textiles);
        }

        static List<Thing> Stock(Map map)
        {
            return map.listerThings.AllThings
                .Where(t => t.Spawned && t.def.category == ThingCategory.Item && !t.IsForbidden(Faction.OfPlayer) && t.IsInAnyStorage() && Counts(t))
                .ToList();
        }

        public static float Available(Map map)
        {
            return Stock(map).Sum(t => t.MarketValue * t.stackCount);
        }

        public static void Take(Map map, float value)
        {
            foreach (Thing t in Stock(map).OrderByDescending(t => t.MarketValue * t.stackCount))
            {
                if (value <= 0f)
                    break;
                int n = Mathf.Min(t.stackCount, Mathf.CeilToInt(value / Mathf.Max(t.MarketValue, 0.01f)));
                value -= n * t.MarketValue;
                if (n >= t.stackCount)
                    t.Destroy();
                else
                    t.SplitOff(n).Destroy();
            }
        }
    }

    public class MapComponent_DuneClaim : MapComponent
    {
        int nextNotice = -1;
        int nextHunt = -1;
        int deadline = -1;
        float amount;
        public bool recognized;

        public MapComponent_DuneClaim(Map map) : base(map) { }

        public bool Pending => deadline > 0;
        public float Amount => amount;

        bool InTheirDesert(Faction f, DuneClaimExtension ext)
        {
            if (!map.IsPlayerHome || !ext.biomes.Contains(map.Biome))
                return false;
            foreach (Settlement s in Find.WorldObjects.Settlements)
                if (s.Faction == f && Find.WorldGrid.ApproxDistanceInTiles(map.Tile, s.Tile) <= ext.maxDistance)
                    return true;
            return false;
        }

        public override void MapComponentTick()
        {
            if ((Find.TickManager.TicksGame + map.uniqueID) % 2500 != 0)
                return;
            int now = Find.TickManager.TicksGame;
            if (Pending)
            {
                if (now >= deadline)
                    Answer(Choice.Refuse);
                return;
            }
            Faction f = DuneClaimExtension.Find(out DuneClaimExtension ext);
            if (f == null || !InTheirDesert(f, ext))
                return;

            if (recognized)
            {
                if (nextHunt < 0)
                    nextHunt = now + (int)(ext.huntIntervalDays.RandomInRange * GenDate.TicksPerDay);
                else if (now >= nextHunt)
                {
                    nextHunt = now + (int)(ext.huntIntervalDays.RandomInRange * GenDate.TicksPerDay);
                    SendHunters(f, ext);
                }
                return;
            }

            if (nextNotice < 0)
                nextNotice = now + (int)(ext.firstNoticeDays.RandomInRange * GenDate.TicksPerDay);
            else if (now >= nextNotice)
                SendNotice(f, ext);
        }

        public void SendNotice(Faction f, DuneClaimExtension ext)
        {
            amount = Mathf.Round(Mathf.Clamp(map.wealthWatcher.WealthTotal * ext.wealthFraction, ext.amountRange.min, ext.amountRange.max) / 10f) * 10f;
            deadline = Find.TickManager.TicksGame + ext.answerTicks;
            ChoiceLetter_DuneClaim letter = (ChoiceLetter_DuneClaim)LetterMaker.MakeLetter(DefDatabase<LetterDef>.GetNamed("MGC_DuneClaimLetter"));
            letter.Label = ext.noticeLabel;
            letter.Text = ext.noticeText.Formatted(f.NameColored, amount.ToStringMoney(), (ext.answerTicks / GenDate.TicksPerDay).ToString());
            letter.relatedFaction = f;
            letter.map = map;
            letter.StartTimeout(ext.answerTicks);
            Find.LetterStack.ReceiveLetter(letter);
        }

        public enum Choice { Pay, Recognize, Refuse }

        public void Answer(Choice choice)
        {
            Faction f = DuneClaimExtension.Find(out DuneClaimExtension ext);
            deadline = -1;
            foreach (Letter l in Find.LetterStack.LettersListForReading.ToList())
                if (l is ChoiceLetter_DuneClaim d && d.map == map)
                    Find.LetterStack.RemoveLetter(l);
            if (f == null)
                return;
            nextNotice = Find.TickManager.TicksGame + (int)(ext.noticeIntervalDays.RandomInRange * GenDate.TicksPerDay);

            switch (choice)
            {
                case Choice.Pay:
                    DuneGoods.Take(map, amount);
                    f.TryAffectGoodwillWith(Faction.OfPlayer, ext.payGoodwill, true, true, ext.payEvent);
                    Messages.Message(ext.paidText.Formatted(f.NameColored), MessageTypeDefOf.NeutralEvent);
                    break;
                case Choice.Recognize:
                    recognized = true;
                    f.TryAffectGoodwillWith(Faction.OfPlayer, ext.recognizeGoodwill, true, true, ext.recognizeEvent);
                    Messages.Message(ext.recognizedText.Formatted(f.NameColored), MessageTypeDefOf.NeutralEvent);
                    break;
                case Choice.Refuse:
                    f.TryAffectGoodwillWith(Faction.OfPlayer, ext.refuseGoodwill, true, true, ext.refuseEvent);
                    Messages.Message(ext.refusedText.Formatted(f.NameColored), MessageTypeDefOf.NegativeEvent);
                    if (ext.raidIncident != null && f.HostileTo(Faction.OfPlayer))
                    {
                        IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
                        parms.faction = f;
                        parms.forced = true;
                        Find.Storyteller.incidentQueue.Add(ext.raidIncident, Find.TickManager.TicksGame + ext.raidDelayTicks.RandomInRange, parms);
                    }
                    break;
            }
        }

        public void SendHunters(Faction f, DuneClaimExtension ext)
        {
            if (f.HostileTo(Faction.OfPlayer) || !map.mapPawns.AllPawnsSpawned.Any(p => p.Faction == null && p.RaceProps.Animal))
                return;
            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = f,
                points = ext.huntPoints.RandomInRange
            }).ToList();
            if (pawns.Count == 0)
                return;
            IncidentParms parms = new IncidentParms { target = map, faction = f, raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn };
            if (!parms.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(parms))
                return;
            parms.raidArrivalMode.Worker.Arrive(pawns, parms);
            LordMaker.MakeNewLord(f, new LordJob_DuneHunt(ext.huntStayTicks), map, pawns);
            Find.LetterStack.ReceiveLetter(ext.huntLabel, ext.huntText.Formatted(f.NameColored), LetterDefOf.NeutralEvent, pawns, f);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref nextNotice, "nextNotice", -1);
            Scribe_Values.Look(ref nextHunt, "nextHunt", -1);
            Scribe_Values.Look(ref deadline, "deadline", -1);
            Scribe_Values.Look(ref amount, "amount");
            Scribe_Values.Look(ref recognized, "recognized");
        }
    }

    public class ChoiceLetter_DuneClaim : ChoiceLetter
    {
        public Map map;

        MapComponent_DuneClaim Comp => map?.GetComponent<MapComponent_DuneClaim>();

        public override bool CanDismissWithRightClick => false;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }
                MapComponent_DuneClaim comp = Comp;
                if (comp == null || !comp.Pending)
                {
                    yield return Option_Close;
                    yield break;
                }

                DiaOption pay = new DiaOption("Pay what's owed (" + comp.Amount.ToStringMoney() + " in food or textiles)");
                pay.action = () => comp.Answer(MapComponent_DuneClaim.Choice.Pay);
                pay.resolveTree = true;
                if (DuneGoods.Available(map) < comp.Amount)
                    pay.Disable("not enough food or textiles in storage");
                yield return pay;

                DiaOption recognize = new DiaOption("Recognize their claim");
                recognize.action = () => comp.Answer(MapComponent_DuneClaim.Choice.Recognize);
                recognize.resolveTree = true;
                yield return recognize;

                DiaOption refuse = new DiaOption("Tell them to leave");
                refuse.action = () => comp.Answer(MapComponent_DuneClaim.Choice.Refuse);
                refuse.resolveTree = true;
                yield return refuse;

                yield return Option_Postpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref map, "map");
        }
    }

    public class LordJob_DuneHunt : LordJob
    {
        int maxStay = 15000;
        public int startTick;

        public LordJob_DuneHunt()
        {
        }

        public LordJob_DuneHunt(int maxStay)
        {
            this.maxStay = maxStay;
            startTick = Find.TickManager.TicksGame;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_DuneHunt hunt = new LordToil_DuneHunt();
            graph.StartingToil = hunt;
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Walk);
            graph.AddToil(leave);
            LordToil_AssaultColony fight = new LordToil_AssaultColony();
            graph.AddToil(fight);

            Transition done = new Transition(hunt, leave);
            done.AddTrigger(new Trigger_TicksPassed(maxStay));
            graph.AddTransition(done);

            Transition betrayed = new Transition(hunt, fight);
            betrayed.AddTrigger(new Trigger_BecamePlayerEnemy());
            graph.AddTransition(betrayed);

            return graph;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref maxStay, "maxStay", 15000);
            Scribe_Values.Look(ref startTick, "startTick");
        }
    }

    public class LordToil_DuneHunt : LordToil
    {
        static DutyDef duty;

        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            if (duty == null)
                duty = DefDatabase<DutyDef>.GetNamed("MGC_DuneHunt");
            foreach (Pawn p in lord.ownedPawns)
                p.mindState.duty = new PawnDuty(duty);
        }
    }

    // kill something wild, carry it off, repeat
    public class JobGiver_DuneHunt : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn.carryTracker.CarriedThing != null || !(pawn.GetLord()?.LordJob is LordJob_DuneHunt hunt))
                return null;
            if (!RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exit))
                return null;
            TraverseParms tp = TraverseParms.For(pawn, Danger.Some);

            Thing kill = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForGroup(ThingRequestGroup.Corpse), PathEndMode.ClosestTouch, tp, 9999f,
                t => t is Corpse c && c.InnerPawn.RaceProps.Animal && c.InnerPawn.Faction == null && c.timeOfDeath >= hunt.startTick && !c.IsInAnyStorage() && pawn.CanReserve(c));
            if (kill != null)
            {
                Job carry = JobMaker.MakeJob(JobDefOf.Steal, kill, exit);
                carry.count = 1;
                return carry;
            }

            Pawn prey = (Pawn)GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForGroup(ThingRequestGroup.Pawn), PathEndMode.Touch, tp, 9999f,
                t => t is Pawn a && a.RaceProps.Animal && a.Faction == null && !a.Dead && !a.InAggroMentalState && pawn.CanReserve(a));
            if (prey == null)
                return null;
            Verb verb = pawn.TryGetAttackVerb(prey);
            if (verb == null || verb.IsMeleeAttack)
            {
                Job melee = JobMaker.MakeJob(JobDefOf.AttackMelee, prey);
                melee.killIncappedTarget = true;
                melee.expiryInterval = 2000;
                return melee;
            }

            // attackstatic doesnt walk anywhere, so get in range first
            CastPositionRequest req = new CastPositionRequest
            {
                caster = pawn,
                target = prey,
                verb = verb,
                maxRangeFromTarget = verb.verbProps.range,
                wantCoverFromTarget = false
            };
            if (!CastPositionFinder.TryFindCastPosition(req, out IntVec3 spot))
                return null;
            if (spot != pawn.Position)
            {
                Job walk = JobMaker.MakeJob(JobDefOf.Goto, spot);
                walk.expiryInterval = 600;
                walk.checkOverrideOnExpire = true;
                return walk;
            }
            Job shoot = JobMaker.MakeJob(JobDefOf.AttackStatic, prey);
            shoot.killIncappedTarget = true;
            shoot.expiryInterval = 2000;
            shoot.endIfCantShootTargetFromCurPos = true;
            return shoot;
        }
    }

    public class IncidentWorker_GrudgeRaid : IncidentWorker_RaidEnemy
    {
        protected override bool TryResolveRaidFaction(IncidentParms parms)
        {
            return parms.faction != null && !parms.faction.defeated && parms.faction.HostileTo(Faction.OfPlayer);
        }

        protected override string GetLetterLabel(IncidentParms parms)
        {
            return def.letterLabel;
        }

        protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
        {
            return def.letterText.Formatted(parms.faction.NameColored) + "\n\n" + base.GetLetterText(parms, pawns);
        }
    }

    public static class DuneDebug
    {
        [DebugAction("MGC", "Dune claim notice now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Notice()
        {
            Faction f = DuneClaimExtension.Find(out DuneClaimExtension ext);
            if (f != null)
                Find.CurrentMap.GetComponent<MapComponent_DuneClaim>()?.SendNotice(f, ext);
        }

        [DebugAction("MGC", "Dune hunters now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Hunters()
        {
            Faction f = DuneClaimExtension.Find(out DuneClaimExtension ext);
            if (f != null)
                Find.CurrentMap.GetComponent<MapComponent_DuneClaim>()?.SendHunters(f, ext);
        }
    }
}
