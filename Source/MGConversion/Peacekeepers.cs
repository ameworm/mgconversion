using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MGConversion
{
    public class PeacekeeperExtension : DefModExtension
    {
        public FactionDef faction;
        public int minGoodwill = 40;
        public float chance = 0.35f;
        public IntRange delayTicks = new IntRange(1500, 3500);
        public float pointsFactor = 0.4f;
        public FloatRange pointsRange = new FloatRange(300f, 2000f);
        public float watchRadius = 7f;
        public int maxStayTicks = 30000;
        public string reviewLabel;
        [MustTranslate]
        public string reviewText;

        public Faction FindFaction()
        {
            if (faction == null)
                return null;
            Faction f = Find.FactionManager.FirstFactionOfDef(faction);
            if (f == null || f.defeated || f.HostileTo(Faction.OfPlayer))
                return null;
            return f;
        }
    }

    // after a raid lands, the court might send a squad to "observe"
    [HarmonyPatch(typeof(IncidentWorker_RaidEnemy), "TryExecuteWorker")]
    public static class Patch_PeacekeepersOnRaid
    {
        static List<IncidentDef> defs;

        static void Postfix(IncidentParms parms, bool __result)
        {
            if (!__result || !(parms.target is Map map) || !map.IsPlayerHome)
                return;
            if (defs == null)
                defs = DefDatabase<IncidentDef>.AllDefs.Where(d => d.HasModExtension<PeacekeeperExtension>()).ToList();
            foreach (IncidentDef def in defs)
            {
                PeacekeeperExtension ext = def.GetModExtension<PeacekeeperExtension>();
                Faction court = ext.FindFaction();
                if (court == null || parms.faction == court || court.PlayerGoodwill < ext.minGoodwill || !Rand.Chance(ext.chance))
                    continue;
                IncidentParms next = new IncidentParms { target = map, forced = true };
                Find.Storyteller.incidentQueue.Add(def, Find.TickManager.TicksGame + ext.delayTicks.RandomInRange, next);
            }
        }
    }

    public class IncidentWorker_Peacekeepers : IncidentWorker
    {
        PeacekeeperExtension Ext => def.GetModExtension<PeacekeeperExtension>();

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return Ext?.FindFaction() != null;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            Faction court = Ext?.FindFaction();
            if (court == null)
                return false;

            float points = Mathf.Clamp(StorytellerUtility.DefaultThreatPointsNow(map) * Ext.pointsFactor, Ext.pointsRange.min, Ext.pointsRange.max);
            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = court,
                points = points
            }).ToList();
            if (pawns.Count == 0)
                return false;

            parms.faction = court;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeDrop;
            if (!parms.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(parms))
                return false;
            parms.raidArrivalMode.Worker.Arrive(pawns, parms);
            LordMaker.MakeNewLord(court, new LordJob_Observe(parms.spawnCenter, def), map, pawns);

            SendStandardLetter(def.letterLabel, def.letterText.Formatted(court.Named("FACTION")), def.letterDef, parms, pawns);
            return true;
        }
    }

    // hang around one spot, only fight what comes close, leave once its quiet
    public class LordJob_Observe : LordJob
    {
        IntVec3 point;
        IncidentDef def;
        bool reported;

        public LordJob_Observe()
        {
        }

        public LordJob_Observe(IntVec3 point, IncidentDef def)
        {
            this.point = point;
            this.def = def;
        }

        PeacekeeperExtension Ext => def?.GetModExtension<PeacekeeperExtension>();

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            float radius = Ext?.watchRadius ?? 7f;
            int maxStay = Ext?.maxStayTicks ?? 30000;

            LordToil_DefendPoint watch = new LordToil_DefendPoint(point, radius, radius);
            graph.StartingToil = watch;
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Walk);
            graph.AddToil(leave);
            LordToil_AssaultColony fight = new LordToil_AssaultColony();
            graph.AddToil(fight);

            Transition done = new Transition(watch, leave);
            done.AddTrigger(new Trigger_TicksPassed(maxStay));
            done.AddTrigger(new Trigger_TickCondition(() => lord.ticksInToil > 2500 && !GenHostility.AnyHostileActiveThreatToPlayer(Map, true), 250));
            done.AddPreAction(new TransitionAction_Custom(Report));
            graph.AddTransition(done);

            Transition betrayed = new Transition(watch, fight);
            betrayed.AddTrigger(new Trigger_BecamePlayerEnemy());
            graph.AddTransition(betrayed);

            return graph;
        }

        void Report()
        {
            if (reported || Ext?.reviewText == null)
                return;
            reported = true;
            Find.LetterStack.ReceiveLetter(Ext.reviewLabel, Ext.reviewText.Formatted(lord.faction.Named("FACTION")), LetterDefOf.NeutralEvent);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref point, "point");
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref reported, "reported");
        }
    }

    // finds the shady stuff an inspector would write up. no findings, no quest
    public class QuestNode_InspectColony : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> storeFindingsAs;
        [NoTranslate]
        public SlateRef<string> storeBribeAs;
        public float bribeWealthFraction = 0.01f;
        public FloatRange bribeRange = new FloatRange(200f, 2000f);
        public int lookbackDays = 30;

        static readonly string[] organEvents = { "HarvestedOrgan", "HarvestedOrganFromGuest", "HarvestedOrganFromColonist" };
        static readonly string[] executionEvents = { "ExecutedPrisoner", "ExecutedPrisonerGuilty", "ExecutedPrisonerInnocent", "ExecutedGuest" };

        List<string> Findings(Map map)
        {
            List<string> found = new List<string>();
            if (map == null)
                return found;
            if (ModsConfig.IdeologyActive)
            {
                int slaves = map.mapPawns.SlavesOfColonySpawned.Count;
                if (slaves > 0)
                    found.Add(slaves == 1 ? "a slave" : slaves + " slaves");
            }
            int organs = Recent(organEvents, true);
            if (organs > 0)
                found.Add(organs == 1 ? "a harvested organ" : organs + " harvested organs");
            int executions = Recent(executionEvents, false);
            if (executions > 0)
                found.Add(executions == 1 ? "an execution" : executions + " executions");
            return found;
        }

        // organ events add up, execution events overlap so take the biggest
        int Recent(string[] names, bool sum)
        {
            int total = 0;
            foreach (string n in names)
            {
                HistoryEventDef def = DefDatabase<HistoryEventDef>.GetNamedSilentFail(n);
                if (def == null)
                    continue;
                int c = Find.HistoryEventsManager.GetRecentCountWithinTicks(def, lookbackDays * 60000);
                total = sum ? total + c : Mathf.Max(total, c);
            }
            return total;
        }

        protected override bool TestRunInt(Slate slate)
        {
            Map map = slate.Get<Map>("map");
            List<string> found = Findings(map);
            if (found.Count == 0)
                return false;
            Store(slate, map, found);
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Map map = slate.Get<Map>("map");
            Store(slate, map, Findings(map));
        }

        void Store(Slate slate, Map map, List<string> found)
        {
            slate.Set(storeFindingsAs.GetValue(slate), found.ToCommaList(true));
            float bribe = Mathf.Clamp(map.wealthWatcher.WealthTotal * bribeWealthFraction, bribeRange.min, bribeRange.max);
            slate.Set(storeBribeAs.GetValue(slate), Mathf.RoundToInt(bribe / 10f) * 10);
        }
    }

    public class QuestNode_Bribe : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignal;
        [NoTranslate]
        public SlateRef<string> outSignalPaid;
        [NoTranslate]
        public SlateRef<string> outSignalFailed;
        public SlateRef<Map> map;
        public SlateRef<int> value;

        protected override bool TestRunInt(Slate slate)
        {
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestGen.quest.AddPart(new QuestPart_Bribe
            {
                inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)),
                outSignalPaid = QuestGenUtility.HardcodedSignalWithQuestID(outSignalPaid.GetValue(slate)),
                outSignalFailed = QuestGenUtility.HardcodedSignalWithQuestID(outSignalFailed.GetValue(slate)),
                mapParent = map.GetValue(slate)?.Parent,
                value = value.GetValue(slate)
            });
        }
    }

    // takes art, gold, jade or beer out of storage until its worth enough
    public class QuestPart_Bribe : QuestPart
    {
        public string inSignal;
        public string outSignalPaid;
        public string outSignalFailed;
        public MapParent mapParent;
        public int value;

        static bool IsArt(Thing t)
        {
            Thing inner = (t as MinifiedThing)?.InnerThing ?? t;
            return inner.TryGetComp<CompArt>() != null;
        }

        static bool IsBooty(Thing t)
        {
            string n = t.def.defName;
            return n == "Gold" || n == "Jade" || n == "Beer";
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal)
                return;
            Map map = mapParent?.Map;
            List<Thing> stuff = map == null ? new List<Thing>() : map.listerThings.AllThings
                .Where(t => t.Spawned && !t.IsForbidden(Faction.OfPlayer) && t.IsInAnyStorage() && (IsBooty(t) || IsArt(t)))
                .ToList();
            if (stuff.Sum(t => t.MarketValue * t.stackCount) < value)
            {
                Find.SignalManager.SendSignal(new Signal(outSignalFailed));
                return;
            }

            float left = value;
            foreach (Thing t in stuff.Where(IsBooty).OrderBy(t => t.MarketValue).ToList())
            {
                if (left <= 0)
                    break;
                int n = Mathf.Min(t.stackCount, Mathf.CeilToInt(left / t.MarketValue));
                left -= n * t.MarketValue;
                t.SplitOff(n).Destroy();
            }
            foreach (Thing t in stuff.Where(IsArt).OrderBy(t => t.MarketValue).ToList())
            {
                if (left <= 0)
                    break;
                left -= t.MarketValue;
                t.Destroy();
            }
            Find.SignalManager.SendSignal(new Signal(outSignalPaid));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Values.Look(ref outSignalPaid, "outSignalPaid");
            Scribe_Values.Look(ref outSignalFailed, "outSignalFailed");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref value, "value");
        }
    }

    public class QuestNode_GoodwillEveryone : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignal;
        public SlateRef<Faction> except;
        public SlateRef<int> change;

        protected override bool TestRunInt(Slate slate)
        {
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestGen.quest.AddPart(new QuestPart_GoodwillEveryone
            {
                inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)),
                except = except.GetValue(slate),
                change = change.GetValue(slate)
            });
        }
    }

    // word gets around, every faction that still talks to you likes you a bit less
    public class QuestPart_GoodwillEveryone : QuestPart
    {
        public string inSignal;
        public Faction except;
        public int change;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal)
                return;
            foreach (Faction f in Find.FactionManager.AllFactionsVisible)
            {
                if (f.IsPlayer || f == except || f.defeated || f.HostileTo(Faction.OfPlayer) || f.def.PermanentlyHostileTo(FactionDefOf.PlayerColony))
                    continue;
                f.TryAffectGoodwillWith(Faction.OfPlayer, change, false, true);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_References.Look(ref except, "except");
            Scribe_Values.Look(ref change, "change");
        }
    }
}
