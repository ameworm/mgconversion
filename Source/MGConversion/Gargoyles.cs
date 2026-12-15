using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MGConversion
{
    public class WardenExtension : DefModExtension
    {
        public List<ThingDef> sacred = new List<ThingDef>();
        public int goodwillPerPiece = -1;
        public int maxGoodwillHit = -15;
        public float artPriceFactor = 1.5f;
        public float crewChance = 0.5f;
        public IntRange crewDelayTicks = new IntRange(30000, 90000);
        public IncidentDef crewIncident;
        public HistoryEventDef desecrationEvent;
        public string firstLetterLabel;
        [MustTranslate]
        public string firstLetterText;
    }

    public static class Wardens
    {
        static List<Faction> cache = new List<Faction>();
        static int cacheTick = -99999;

        public static List<Faction> All()
        {
            if (Find.TickManager.TicksGame - cacheTick > 2500)
            {
                cacheTick = Find.TickManager.TicksGame;
                cache.Clear();
                foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
                    if (!f.defeated && !f.IsPlayer && f.def.HasModExtension<WardenExtension>())
                        cache.Add(f);
            }
            return cache;
        }

        public static bool IsSacred(Thing t)
        {
            foreach (Faction f in All())
                if (f.def.GetModExtension<WardenExtension>().sacred.Contains(t.def))
                    return true;
            return false;
        }
    }

    // only unowned stuff counts, thats how we know its ruins and not something the player built
    [HarmonyPatch(typeof(Building), nameof(Building.Destroy))]
    public static class Patch_RuinDeconstructed
    {
        static void Prefix(Building __instance, DestroyMode mode)
        {
            if (mode != DestroyMode.Deconstruct || __instance.Faction != null || !__instance.Spawned)
                return;
            if (Current.Game == null || !Wardens.IsSacred(__instance))
                return;
            Current.Game.GetComponent<GameComponent_Desecration>()?.Note(__instance.Map);
        }
    }

    public class GameComponent_Desecration : GameComponent
    {
        int pending;
        int lastTick;
        Map map;
        bool warned;

        public GameComponent_Desecration(Game game) { }

        public void Note(Map m)
        {
            pending++;
            lastTick = Find.TickManager.TicksGame;
            map = m;
        }

        public override void GameComponentTick()
        {
            if (pending == 0 || Find.TickManager.TicksGame % 250 != 0)
                return;
            // wait till they stop tearing stuff down so its one hit not twenty
            if (Find.TickManager.TicksGame - lastTick < 2500)
                return;
            Resolve();
            pending = 0;
            map = null;
        }

        void Resolve()
        {
            bool crewSent = false;
            foreach (Faction f in Wardens.All())
            {
                WardenExtension ext = f.def.GetModExtension<WardenExtension>();
                int change = Mathf.Max(ext.maxGoodwillHit, pending * ext.goodwillPerPiece);
                if (!warned && !ext.firstLetterText.NullOrEmpty())
                {
                    warned = true;
                    Find.LetterStack.ReceiveLetter(ext.firstLetterLabel, ext.firstLetterText.Formatted(f.NameColored), LetterDefOf.NegativeEvent, null, f);
                }
                f.TryAffectGoodwillWith(Faction.OfPlayer, change, true, true, ext.desecrationEvent);

                if (crewSent || ext.crewIncident == null || map == null || !f.HostileTo(Faction.OfPlayer) || !Rand.Chance(ext.crewChance))
                    continue;
                IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
                parms.faction = f;
                parms.forced = true;
                Find.Storyteller.incidentQueue.Add(ext.crewIncident, Find.TickManager.TicksGame + ext.crewDelayTicks.RandomInRange, parms);
                crewSent = true;
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref pending, "pending");
            Scribe_Values.Look(ref lastTick, "lastTick");
            Scribe_Values.Look(ref warned, "warned");
            Scribe_References.Look(ref map, "map");
        }
    }

    public class IncidentWorker_RestorationCrew : IncidentWorker_RaidEnemy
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

    [HarmonyPatch(typeof(Tradeable), nameof(Tradeable.GetPriceFor))]
    public static class Patch_WardensLikeArt
    {
        static AccessTools.FieldRef<Tradeable, float> buyPrice = AccessTools.FieldRefAccess<Tradeable, float>("pricePlayerBuy");

        static void Postfix(Tradeable __instance, TradeAction action, ref float __result)
        {
            if (action != TradeAction.PlayerSells || TradeSession.trader?.Faction == null)
                return;
            WardenExtension ext = TradeSession.trader.Faction.def.GetModExtension<WardenExtension>();
            Thing t = __instance.AnyThing?.GetInnerIfMinified();
            if (ext == null || t == null || t.def.tradeTags == null || !t.def.tradeTags.Contains("Art"))
                return;
            // dont let selling it back be worth more than buying it
            __result = Mathf.Min(__result * ext.artPriceFactor, buyPrice(__instance) * 0.95f);
        }
    }
}
