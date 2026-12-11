using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    public class PatrolExtension : DefModExtension
    {
        public FactionDef faction;
        public float pointsFactor = 0.4f;
        public FloatRange pointsRange = new FloatRange(250f, 1500f);
        public IntRange stayTicks = new IntRange(30000, 60000);
    }

    // allied squad walks in, hangs around the colony fighting anything hostile, then leaves
    public class IncidentWorker_Patrol : IncidentWorker
    {
        PatrolExtension Ext => def.GetModExtension<PatrolExtension>();

        Faction FindFaction()
        {
            if (Ext?.faction == null)
                return null;
            return Find.FactionManager.AllFactions.FirstOrDefault(f => f.def == Ext.faction && !f.defeated && f.PlayerRelationKind == FactionRelationKind.Ally);
        }

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            return FindFaction() != null && RCellFinder.TryFindRandomPawnEntryCell(out _, map, CellFinder.EdgeRoadChance_Friendly);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            Faction faction = FindFaction();
            if (faction == null || !RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Friendly))
                return false;

            float points = Mathf.Clamp(StorytellerUtility.DefaultThreatPointsNow(map) * Ext.pointsFactor, Ext.pointsRange.min, Ext.pointsRange.max);
            PawnGroupMakerParms groupParms = new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = faction,
                points = points
            };
            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(groupParms).ToList();
            if (pawns.Count == 0)
                return false;

            foreach (Pawn p in pawns)
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 5), map);

            if (!RCellFinder.TryFindRandomSpotJustOutsideColony(pawns[0], out IntVec3 spot))
                spot = entry;
            LordMaker.MakeNewLord(faction, new LordJob_VisitColony(faction, spot, Ext.stayTicks.RandomInRange), map, pawns);

            SendStandardLetter(def.letterLabel, def.letterText.Formatted(faction.Named("FACTION")), def.letterDef, parms, pawns);
            return true;
        }
    }
}
