using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MGConversion
{
    public class WarTaxExtension : DefModExtension
    {
        public FactionDef faction;
        public float wealthFraction = 0.02f;
        public IntRange amountRange = new IntRange(200, 3000);
        public float daysToAnswer = 3f;
        public int refusalsForWar = 3;
        public int refuseGoodwill = -15;
        public int payGoodwill = 3;
    }

    public class IncidentWorker_WarTax : IncidentWorker
    {
        WarTaxExtension Ext => def.GetModExtension<WarTaxExtension>();

        Faction FindFaction()
        {
            if (Ext?.faction == null)
                return null;
            return Find.FactionManager.AllFactions.FirstOrDefault(f => f.def == Ext.faction && !f.defeated && !f.HostileTo(Faction.OfPlayer));
        }

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return FindFaction() != null && WarTax.Tracker.pending == null;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            Faction faction = FindFaction();
            if (faction == null)
                return false;

            int amount = Mathf.RoundToInt(Mathf.Clamp(map.wealthWatcher.WealthTotal * Ext.wealthFraction, Ext.amountRange.min, Ext.amountRange.max) / 10f) * 10;
            int refused = WarTax.Tracker.RefusalsOf(faction);
            string text = def.letterText.Formatted(faction.Named("FACTION"), amount.Named("AMOUNT"), Ext.daysToAnswer.ToString("0").Named("DAYS"));
            if (refused > 0)
                text += "\n\n" + "MGC_WarTaxWarning".Translate(refused, Ext.refusalsForWar);

            ChoiceLetter_WarTax letter = (ChoiceLetter_WarTax)LetterMaker.MakeLetter(def.letterLabel, text, def.letterDef);
            letter.faction = faction;
            letter.map = map;
            letter.amount = amount;
            letter.ext = def;
            Find.LetterStack.ReceiveLetter(letter);

            WarTax.Tracker.pending = letter;
            WarTax.Tracker.deadline = Find.TickManager.TicksGame + Mathf.RoundToInt(Ext.daysToAnswer * GenDate.TicksPerDay);
            return true;
        }
    }

    public class ChoiceLetter_WarTax : ChoiceLetter
    {
        public Faction faction;
        public Map map;
        public int amount;
        public IncidentDef ext;

        public WarTaxExtension Ext => ext?.GetModExtension<WarTaxExtension>();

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
                DiaOption pay = new DiaOption("MGC_WarTaxPay".Translate(amount));
                if (map == null || map.resourceCounter.Silver < amount)
                    pay.Disable("MGC_WarTaxNotEnough".Translate());
                pay.action = () => WarTax.Pay(this);
                pay.resolveTree = true;
                yield return pay;

                DiaOption refuse = new DiaOption("MGC_WarTaxRefuse".Translate());
                refuse.action = () => WarTax.Refuse(this, false);
                refuse.resolveTree = true;
                yield return refuse;

                yield return Option_Postpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref amount, "amount");
            Scribe_Defs.Look(ref ext, "ext");
        }
    }

    public static class WarTax
    {
        public static WarTaxTracker Tracker => Current.Game.GetComponent<WarTaxTracker>();

        public static void Pay(ChoiceLetter_WarTax letter)
        {
            int left = letter.amount;
            foreach (Thing t in letter.map.listerThings.ThingsOfDef(ThingDefOf.Silver).Where(t => t.IsInAnyStorage()).ToList())
            {
                int n = Mathf.Min(left, t.stackCount);
                t.SplitOff(n).Destroy();
                left -= n;
                if (left <= 0)
                    break;
            }
            Tracker.SetRefusals(letter.faction, 0);
            letter.faction.TryAffectGoodwillWith(Faction.OfPlayer, letter.Ext?.payGoodwill ?? 3, false, false);
            Messages.Message("MGC_WarTaxPaid".Translate(letter.amount, letter.faction.Name), MessageTypeDefOf.NeutralEvent);
            Close(letter);
        }

        public static void Refuse(ChoiceLetter_WarTax letter, bool timedOut)
        {
            WarTaxExtension ext = letter.Ext ?? new WarTaxExtension();
            int refused = Tracker.RefusalsOf(letter.faction) + 1;
            if (refused >= ext.refusalsForWar)
            {
                Tracker.SetRefusals(letter.faction, 0);
                letter.faction.TryAffectGoodwillWith(Faction.OfPlayer, -200, true, true);
                Find.LetterStack.ReceiveLetter("MGC_WarTaxWarLabel".Translate(), "MGC_WarTaxWarText".Translate(letter.faction.Name), LetterDefOf.ThreatBig);
            }
            else
            {
                Tracker.SetRefusals(letter.faction, refused);
                letter.faction.TryAffectGoodwillWith(Faction.OfPlayer, ext.refuseGoodwill, true, true);
                string key = timedOut ? "MGC_WarTaxIgnored" : "MGC_WarTaxRefused";
                Messages.Message(key.Translate(letter.faction.Name, ext.refusalsForWar - refused), MessageTypeDefOf.NegativeEvent);
            }
            Close(letter);
        }

        static void Close(ChoiceLetter_WarTax letter)
        {
            if (Find.LetterStack.LettersListForReading.Contains(letter))
                Find.LetterStack.RemoveLetter(letter);
            if (Tracker.pending == letter)
                Tracker.pending = null;
        }
    }

    public class WarTaxTracker : GameComponent
    {
        public ChoiceLetter_WarTax pending;
        public int deadline;
        Dictionary<Faction, int> refusals = new Dictionary<Faction, int>();
        List<Faction> tmpKeys;
        List<int> tmpVals;

        public WarTaxTracker(Game game)
        {
        }

        public int RefusalsOf(Faction f) => f != null && refusals.TryGetValue(f, out int n) ? n : 0;

        public void SetRefusals(Faction f, int n)
        {
            if (f != null)
                refusals[f] = n;
        }

        public override void GameComponentTick()
        {
            if (pending == null || Find.TickManager.TicksGame % 250 != 0)
                return;
            if (pending.faction == null || pending.map == null || pending.faction.HostileTo(Faction.OfPlayer))
            {
                if (Find.LetterStack.LettersListForReading.Contains(pending))
                    Find.LetterStack.RemoveLetter(pending);
                pending = null;
                return;
            }
            if (Find.TickManager.TicksGame > deadline)
                WarTax.Refuse(pending, true);
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref pending, "pending");
            Scribe_Values.Look(ref deadline, "deadline");
            Scribe_Collections.Look(ref refusals, "refusals", LookMode.Reference, LookMode.Value, ref tmpKeys, ref tmpVals);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && refusals == null)
                refusals = new Dictionary<Faction, int>();
        }
    }
}
