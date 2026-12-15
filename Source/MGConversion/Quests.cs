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

    public class QuestNode_TourOfDuty : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignalLeave;
        [NoTranslate]
        public SlateRef<string> inSignalReturn;
        [NoTranslate]
        public SlateRef<string> outSignalReturned;
        [NoTranslate]
        public SlateRef<string> outSignalDied;
        public SlateRef<Pawn> pawn;
        public SlateRef<Map> map;
        public SlateRef<PawnKindDef> uniformKind;
        public SlateRef<XenotypeDef> xenotype;
        public SlateRef<HediffDef> swapHediff;
        public SlateRef<float> deathChance;

        protected override bool TestRunInt(Slate slate)
        {
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestPart_TourOfDuty part = new QuestPart_TourOfDuty();
            part.inSignalLeave = QuestGenUtility.HardcodedSignalWithQuestID(inSignalLeave.GetValue(slate));
            part.inSignalReturn = QuestGenUtility.HardcodedSignalWithQuestID(inSignalReturn.GetValue(slate));
            part.outSignalReturned = QuestGenUtility.HardcodedSignalWithQuestID(outSignalReturned.GetValue(slate));
            part.outSignalDied = QuestGenUtility.HardcodedSignalWithQuestID(outSignalDied.GetValue(slate));
            part.pawn = pawn.GetValue(slate);
            part.mapParent = map.GetValue(slate)?.Parent;
            part.uniformKind = uniformKind.GetValue(slate);
            part.xenotype = xenotype.GetValue(slate);
            part.swapHediff = swapHediff.GetValue(slate);
            part.deathChance = deathChance.GetValue(slate);
            QuestGen.quest.AddPart(part);
        }
    }

    public class QuestPart_TourOfDuty : QuestPart
    {
        public string inSignalLeave;
        public string inSignalReturn;
        public string outSignalReturned;
        public string outSignalDied;
        public Pawn pawn;
        public MapParent mapParent;
        public PawnKindDef uniformKind;
        public XenotypeDef xenotype;
        public HediffDef swapHediff;
        public float deathChance;
        public bool away;

        public override bool QuestPartReserves(Pawn p)
        {
            return away && p == pawn;
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == inSignalLeave)
                away = true;
            else if (signal.tag == inSignalReturn && away)
            {
                away = false;
                if (pawn == null || pawn.Destroyed || pawn.Dead || pawn.Discarded || Rand.Chance(deathChance))
                {
                    if (pawn != null && !pawn.Dead && !pawn.Discarded)
                        pawn.Kill(null);
                    Find.SignalManager.SendSignal(new Signal(outSignalDied));
                    return;
                }
                Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;
                if (map == null || !Return(map))
                    Find.SignalManager.SendSignal(new Signal(outSignalDied));
                else
                    Find.SignalManager.SendSignal(new Signal(outSignalReturned, pawn.Named("SUBJECT")));
            }
        }

        bool Return(Map map)
        {
            if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && map.reachability.CanReachColony(c), map, CellFinder.EdgeRoadChance_Neutral, out IntVec3 cell))
                return false;
            if (pawn.IsWorldPawn())
                Find.WorldPawns.RemovePawn(pawn);
            pawn.SetFaction(Faction.OfPlayer);

            // she comes back in coven kit, so redo her gear like a fresh coven pawn
            if (uniformKind != null)
            {
                pawn.apparel?.DestroyAll();
                pawn.equipment?.DestroyAllEquipment();
                PawnKindDef old = pawn.kindDef;
                pawn.kindDef = uniformKind;
                PawnGenerationRequest req = new PawnGenerationRequest(uniformKind, Faction.OfPlayer);
                PawnApparelGenerator.GenerateStartingApparelFor(pawn, req);
                PawnWeaponGenerator.TryGenerateWeaponFor(pawn, req);
                pawn.kindDef = old;
            }
            pawn.skills?.Learn(SkillDefOf.Shooting, 25000, true);
            pawn.skills?.Learn(SkillDefOf.Melee, 8000, true);

            GenSpawn.Spawn(pawn, cell, map);

            // add and remove so b&s does the race swap same as a normal initiation
            if (swapHediff != null && xenotype != null && pawn.genes?.Xenotype != xenotype)
            {
                Hediff h = pawn.health.AddHediff(swapHediff);
                pawn.health.RemoveHediff(h);
            }
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignalLeave, "inSignalLeave");
            Scribe_Values.Look(ref inSignalReturn, "inSignalReturn");
            Scribe_Values.Look(ref outSignalReturned, "outSignalReturned");
            Scribe_Values.Look(ref outSignalDied, "outSignalDied");
            Scribe_References.Look(ref pawn, "pawn", true);
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Defs.Look(ref uniformKind, "uniformKind");
            Scribe_Defs.Look(ref xenotype, "xenotype");
            Scribe_Defs.Look(ref swapHediff, "swapHediff");
            Scribe_Values.Look(ref deathChance, "deathChance");
            Scribe_Values.Look(ref away, "away");
        }
    }
}
