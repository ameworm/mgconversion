using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using LudeonTK;

namespace MGConversion
{
    public class SalvageExtension : DefModExtension
    {
        public IncidentDef incident;
        public PawnGroupKindDef groupKind;
        public float chance = 0.4f;
        public IntRange delayTicks = new IntRange(2500, 7500);
        public float pointsFactor = 0.35f;
        public FloatRange pointsRange = new FloatRange(150f, 1500f);
        public int maxStayTicks = 20000;
        public int maxStored = 8;
        public string returnLetterLabel;
        [MustTranslate]
        public string returnLetterText;
        [MustTranslate]
        public string returnLetterLine;

        public static Faction FindFaction(out SalvageExtension ext)
        {
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                ext = f.def.GetModExtension<SalvageExtension>();
                if (ext != null && !f.defeated && f.HostileTo(Faction.OfPlayer))
                    return f;
            }
            ext = null;
            return null;
        }
    }

    // raids get watched till theyre over, then the slimes might come pick through whats left
    [HarmonyPatch(typeof(IncidentWorker_RaidEnemy), "TryExecuteWorker")]
    public static class Patch_SalvageAfterRaid
    {
        static void Postfix(IncidentParms parms, bool __result)
        {
            if (!__result || !(parms.target is Map map) || !map.IsPlayerHome || parms.faction == null)
                return;
            Faction slimes = SalvageExtension.FindFaction(out SalvageExtension ext);
            if (slimes == null || parms.faction == slimes || !Rand.Chance(ext.chance))
                return;
            Current.Game.GetComponent<GameComponent_Salvage>()?.Watch(map, parms.faction);
        }
    }

    public class GameComponent_Salvage : GameComponent
    {
        List<Lord> watched = new List<Lord>();
        List<Map> watchedMaps = new List<Map>();
        public List<Thing> stored = new List<Thing>();
        public List<string> owners = new List<string>();

        static ConditionalWeakTable<Thing, string> lastHolder = new ConditionalWeakTable<Thing, string>();

        public GameComponent_Salvage(Game game) { }

        public static void NoteHolder(Thing t, Pawn p)
        {
            lastHolder.Remove(t);
            lastHolder.Add(t, p.LabelShort);
        }

        public void Watch(Map map, Faction raiders)
        {
            foreach (Lord l in map.lordManager.lords)
            {
                if (l.faction == raiders && !watched.Contains(l))
                {
                    watched.Add(l);
                    watchedMaps.Add(map);
                }
            }
        }

        public override void GameComponentTick()
        {
            if (watched.Count == 0 || Find.TickManager.TicksGame % 250 != 0)
                return;
            for (int i = watched.Count - 1; i >= 0; i--)
            {
                Lord l = watched[i];
                Map map = watchedMaps[i];
                if (l != null && map != null && map.lordManager.lords.Contains(l))
                    continue;
                watched.RemoveAt(i);
                watchedMaps.RemoveAt(i);
                if (map == null || !Find.Maps.Contains(map) || watched.Any(w => w != null && w.Map == map))
                    continue;
                Faction slimes = SalvageExtension.FindFaction(out SalvageExtension ext);
                if (slimes == null || ext.incident == null)
                    continue;
                IncidentParms parms = new IncidentParms { target = map, faction = slimes, forced = true };
                Find.Storyteller.incidentQueue.Add(ext.incident, Find.TickManager.TicksGame + ext.delayTicks.RandomInRange, parms);
            }
        }

        public void Store(ThingWithComps weapon, SalvageExtension ext)
        {
            weapon.TryGetComp<CompBiocodable>()?.UnCode();
            lastHolder.TryGetValue(weapon, out string owner);
            stored.Add(weapon);
            owners.Add(owner ?? "");
            while (stored.Count > ext.maxStored)
            {
                stored[0].Destroy();
                stored.RemoveAt(0);
                owners.RemoveAt(0);
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref watched, "watched", LookMode.Reference);
            Scribe_Collections.Look(ref watchedMaps, "watchedMaps", LookMode.Reference);
            Scribe_Collections.Look(ref stored, "stored", LookMode.Deep);
            Scribe_Collections.Look(ref owners, "owners", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                watched = watched ?? new List<Lord>();
                watchedMaps = watchedMaps ?? new List<Map>();
                stored = stored ?? new List<Thing>();
                owners = owners ?? new List<string>();
                if (watched.Count != watchedMaps.Count)
                {
                    watched.Clear();
                    watchedMaps.Clear();
                }
                while (owners.Count < stored.Count)
                    owners.Add("");
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.TryDropEquipment))]
    public static class Patch_RememberHolder
    {
        static void Prefix(Pawn_EquipmentTracker __instance, ThingWithComps __0)
        {
            Pawn p = __instance.pawn;
            if (__0 != null && p != null && p.Faction == Faction.OfPlayer && p.RaceProps.Humanlike)
                GameComponent_Salvage.NoteHolder(__0, p);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    public static class Patch_SalvagerLeaves
    {
        static void Prefix(Pawn __instance)
        {
            SalvageExtension ext = __instance.Faction?.def.GetModExtension<SalvageExtension>();
            if (ext == null || !(__instance.carryTracker?.CarriedThing is ThingWithComps w) || !w.def.IsWeapon)
                return;
            if (!__instance.carryTracker.innerContainer.Remove(w))
                return;
            Current.Game.GetComponent<GameComponent_Salvage>()?.Store(w, ext);
        }
    }

    // next time they raid, they bring the stuff back
    [HarmonyPatch(typeof(IncidentWorker_Raid), "TryGenerateRaidInfo")]
    public static class Patch_SalvagedGunsReturn
    {
        static void Postfix(IncidentParms parms, ref List<Pawn> __1, bool __result)
        {
            SalvageExtension ext = parms.faction?.def.GetModExtension<SalvageExtension>();
            GameComponent_Salvage comp = Current.Game.GetComponent<GameComponent_Salvage>();
            if (!__result || ext == null || __1 == null || comp == null || comp.stored.Count == 0)
                return;

            List<string> lines = new List<string>();
            List<Pawn> free = __1.Where(p => p.equipment != null && !p.WorkTagIsDisabled(WorkTags.Violent)).ToList();
            for (int i = comp.stored.Count - 1; i >= 0 && free.Count > 0; i--)
            {
                ThingWithComps w = comp.stored[i] as ThingWithComps;
                Pawn p = free.FirstOrDefault(x => x.equipment.Primary == null || x.equipment.Primary.def.IsRangedWeapon == w?.def.IsRangedWeapon);
                if (w == null || p == null)
                    continue;
                if (p.equipment.Primary != null)
                    p.equipment.DestroyEquipment(p.equipment.Primary);
                p.equipment.AddEquipment(w);
                free.Remove(p);
                if (!comp.owners[i].NullOrEmpty() && !ext.returnLetterLine.NullOrEmpty())
                    lines.Add(ext.returnLetterLine.Formatted(p.LabelShort, w.LabelNoParenthesisCap, comp.owners[i]));
                comp.stored.RemoveAt(i);
                comp.owners.RemoveAt(i);
            }
            if (lines.Count > 0 && !ext.returnLetterText.NullOrEmpty())
                Find.LetterStack.ReceiveLetter(ext.returnLetterLabel, ext.returnLetterText.Formatted(parms.faction.NameColored) + "\n\n" + lines.ToLineList("  - "), LetterDefOf.NegativeEvent, __1.FirstOrDefault(), parms.faction);
        }
    }

    public class IncidentWorker_Salvagers : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return SalvageExtension.FindFaction(out _) != null;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            Faction slimes = SalvageExtension.FindFaction(out SalvageExtension ext);
            if (slimes == null || ext.groupKind == null)
                return false;

            float points = Mathf.Clamp(StorytellerUtility.DefaultThreatPointsNow(map) * ext.pointsFactor, ext.pointsRange.min, ext.pointsRange.max);
            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = ext.groupKind,
                tile = map.Tile,
                faction = slimes,
                points = points
            }).ToList();
            if (pawns.Count == 0)
                return false;

            parms.faction = slimes;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            if (!parms.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(parms))
                return false;
            parms.raidArrivalMode.Worker.Arrive(pawns, parms);
            LordMaker.MakeNewLord(slimes, new LordJob_Salvage(ext.maxStayTicks), map, pawns);

            SendStandardLetter(def.letterLabel, def.letterText.Formatted(slimes.Named("FACTION")), def.letterDef, parms, pawns);
            return true;
        }
    }

    // pick the place clean, only fight back if someone starts something
    public class LordJob_Salvage : LordJob
    {
        int maxStay = 20000;

        public LordJob_Salvage()
        {
        }

        public LordJob_Salvage(int maxStay)
        {
            this.maxStay = maxStay;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_Salvage salvage = new LordToil_Salvage();
            graph.StartingToil = salvage;
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Jog);
            graph.AddToil(leave);
            LordToil_AssaultColony fight = new LordToil_AssaultColony();
            graph.AddToil(fight);

            Transition done = new Transition(salvage, leave);
            done.AddTrigger(new Trigger_TicksPassed(maxStay));
            graph.AddTransition(done);

            Transition jumped = new Transition(salvage, fight);
            jumped.AddTrigger(new Trigger_PawnHarmed());
            graph.AddTransition(jumped);

            return graph;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref maxStay, "maxStay", 20000);
        }
    }

    public class LordToil_Salvage : LordToil
    {
        static DutyDef duty;

        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            if (duty == null)
                duty = DefDatabase<DutyDef>.GetNamed("MGC_Salvage");
            foreach (Pawn p in lord.ownedPawns)
                p.mindState.duty = new PawnDuty(duty);
        }
    }

    public class JobGiver_Salvage : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn.carryTracker.CarriedThing != null || !RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exit))
                return null;
            TraverseParms tp = TraverseParms.For(pawn, Danger.Some);

            Thing corpse = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForGroup(ThingRequestGroup.Corpse), PathEndMode.ClosestTouch, tp, 9999f,
                t => t is Corpse c && c.InnerPawn.RaceProps.Humanlike && c.AnythingToStrip() && !c.IsInAnyStorage() && pawn.CanReserve(c));
            if (corpse != null)
                return JobMaker.MakeJob(JobDefOf.Strip, corpse);

            Thing loot = Loot(pawn, tp, ThingRequestGroup.Weapon) ?? Loot(pawn, tp, ThingRequestGroup.Apparel);
            if (loot == null)
                return null;
            Job job = JobMaker.MakeJob(JobDefOf.Steal, loot, exit);
            job.count = 1;
            return job;
        }

        static Thing Loot(Pawn pawn, TraverseParms tp, ThingRequestGroup group)
        {
            return GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForGroup(group), PathEndMode.ClosestTouch, tp, 9999f,
                t => t.Spawned && !t.IsInAnyStorage() && pawn.CanReserve(t));
        }
    }

    public static class SalvageDebug
    {
        [DebugAction("MGC", "Slimes take this gun", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void TakeGun(Pawn p)
        {
            ThingWithComps w = p.equipment?.Primary;
            Faction slimes = SalvageExtension.FindFaction(out SalvageExtension ext);
            if (w == null || slimes == null)
                return;
            GameComponent_Salvage.NoteHolder(w, p);
            p.equipment.Remove(w);
            Current.Game.GetComponent<GameComponent_Salvage>()?.Store(w, ext);
            Messages.Message("stored " + w.LabelCap, MessageTypeDefOf.NeutralEvent, false);
        }
    }
}
