using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace MGConversion
{
    public class QuestNode_GetFactionOfDef : QuestNode
    {
        public List<FactionDef> factionDefs = new List<FactionDef>();
        [NoTranslate]
        public SlateRef<string> storeAs;
        [NoTranslate]
        public SlateRef<string> storeLeaderAs;
        public bool mustBeHostile;
        public bool mustNotBeHostile;
        public bool required;
        // old saves dont have hidden factions added later, so make it on the spot
        public bool createIfMissing;

        protected override bool TestRunInt(Slate slate)
        {
            return Store(slate) || !required;
        }

        protected override void RunInt()
        {
            Store(QuestGen.slate);
        }

        private bool Store(Slate slate)
        {
            Faction faction = Find.FactionManager.AllFactions
                .Where(f => factionDefs.Contains(f.def) && !f.IsPlayer && !f.defeated
                    && (!mustBeHostile || f.HostileTo(Faction.OfPlayer))
                    && (!mustNotBeHostile || !f.HostileTo(Faction.OfPlayer))
                    && (storeLeaderAs.GetValue(slate) == null || f.leader != null))
                .RandomElementWithFallback();
            if (faction == null && createIfMissing && !Find.FactionManager.AllFactions.Any(f => factionDefs.Contains(f.def)))
            {
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(factionDefs[0]));
                Find.FactionManager.Add(faction);
            }
            if (faction == null)
                return false;
            slate.Set(storeAs.GetValue(slate), faction);
            if (storeLeaderAs.GetValue(slate) != null)
                slate.Set(storeLeaderAs.GetValue(slate), faction.leader);
            return true;
        }
    }

    public class QuestNode_StoreSitePartDefs : QuestNode
    {
        public List<SitePartDef> sitePartDefs = new List<SitePartDef>();
        [NoTranslate]
        public SlateRef<string> storeAs;

        protected override bool TestRunInt(Slate slate)
        {
            slate.Set(storeAs.GetValue(slate), sitePartDefs);
            return true;
        }

        protected override void RunInt()
        {
            QuestGen.slate.Set(storeAs.GetValue(QuestGen.slate), sitePartDefs);
        }
    }

    public class QuestNode_GetColonistWithGene : QuestNode
    {
        public List<GeneDef> genes = new List<GeneDef>();
        [NoTranslate]
        public SlateRef<string> storeAs;

        protected override bool TestRunInt(Slate slate)
        {
            return Store(slate);
        }

        protected override void RunInt()
        {
            Store(QuestGen.slate);
        }

        private bool Store(Slate slate)
        {
            Map map = slate.Get<Map>("map");
            if (map == null)
                return false;
            Pawn found = map.mapPawns.FreeColonistsSpawned
                .Where(p => p.genes != null && genes.Any(g => p.genes.HasActiveGene(g)))
                .RandomElementWithFallback();
            if (found == null)
                return false;
            slate.Set(storeAs.GetValue(slate), found);
            return true;
        }
    }

    public class QuestNode_Banish : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignal;
        public SlateRef<Pawn> pawn;

        protected override bool TestRunInt(Slate slate)
        {
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestPart_Banish part = new QuestPart_Banish();
            part.pawn = pawn.GetValue(slate);
            part.inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)) ?? slate.Get<string>("inSignal");
            QuestGen.quest.AddPart(part);
        }
    }

    public class QuestPart_Banish : QuestPart
    {
        public Pawn pawn;
        public string inSignal;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == inSignal && pawn != null && !pawn.Dead && pawn.Faction == Faction.OfPlayer)
                PawnBanishUtility.Banish(pawn, true);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref inSignal, "inSignal");
        }
    }

    public class QuestNode_GetSparkColonist : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> storeAs;
        public ThingDef excludeRace;
        public HediffDef excludeHediff;

        protected override bool TestRunInt(Slate slate)
        {
            return Store(slate);
        }

        protected override void RunInt()
        {
            Store(QuestGen.slate);
        }

        private bool Store(Slate slate)
        {
            Map map = slate.Get<Map>("map");
            if (map == null)
                return false;
            List<Pawn> options = map.mapPawns.FreeColonistsSpawned
                .Where(p => p.gender == Gender.Female && p.ageTracker.Adult && !p.IsQuestLodger()
                    && (excludeRace == null || p.def != excludeRace)
                    && (excludeHediff == null || !p.health.hediffSet.HasHediff(excludeHediff))
                    && p.GetStatValue(StatDefOf.PsychicSensitivity) > 0f)
                .ToList();
            // need someone left at home after she goes
            if (options.Count == 0 || map.mapPawns.FreeColonistsSpawnedCount < 2)
                return false;
            Pawn found = options.RandomElementByWeight(p => p.GetStatValue(StatDefOf.PsychicSensitivity));
            slate.Set(storeAs.GetValue(slate), found);
            return true;
        }
    }

    public class QuestNode_JoinFaction : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignal;
        public SlateRef<Pawn> pawn;
        public SlateRef<Faction> faction;

        protected override bool TestRunInt(Slate slate)
        {
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestPart_JoinFaction part = new QuestPart_JoinFaction();
            part.pawn = pawn.GetValue(slate);
            part.faction = faction.GetValue(slate);
            part.inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)) ?? slate.Get<string>("inSignal");
            QuestGen.quest.AddPart(part);
        }
    }

    public class QuestPart_JoinFaction : QuestPart
    {
        public Pawn pawn;
        public Faction faction;
        public string inSignal;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == inSignal && pawn != null && !pawn.Dead && faction != null && pawn.Faction != faction)
                pawn.SetFaction(faction);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref inSignal, "inSignal");
        }
    }
}
