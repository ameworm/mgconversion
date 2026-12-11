using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MGConversion
{
    // races = who gets the thought, likes = who they get it about
    public class RaceOpinionExtension : DefModExtension
    {
        public List<ThingDef> races = new List<ThingDef>();
        public List<ThingDef> likes = new List<ThingDef>();
        public bool otherRaceOnly = true;
        // for the ideo ones. self = about being one, none = nobody like that around
        public bool self;
        public bool none;
    }

    // ideo opinion of anyone in likes
    public class ThoughtWorker_Precept_RaceSocial : ThoughtWorker_Precept_Social
    {
        protected override ThoughtState ShouldHaveThought(Pawn p, Pawn other)
        {
            RaceOpinionExtension ext = def.GetModExtension<RaceOpinionExtension>();
            if (ext == null || other == null || p == other || !other.RaceProps.Humanlike)
                return ThoughtState.Inactive;
            return ext.likes.Contains(other.def);
        }
    }

    // ideo mood about someone in likes being around (or being one yourself)
    public class ThoughtWorker_Precept_RaceAround : ThoughtWorker_Precept
    {
        protected override ThoughtState ShouldHaveThought(Pawn p)
        {
            RaceOpinionExtension ext = def.GetModExtension<RaceOpinionExtension>();
            if (ext == null)
                return ThoughtState.Inactive;
            if (ext.self)
                return ext.likes.Contains(p.def);
            if (p.Faction == null || p.MapHeld == null)
                return ThoughtState.Inactive;
            bool any = p.MapHeld.mapPawns.SpawnedPawnsInFaction(p.Faction).Any(o => o != p && o.RaceProps.Humanlike && ext.likes.Contains(o.def));
            return ext.none ? !any : any;
        }
    }

    public class ThoughtWorker_RaceOpinion : ThoughtWorker
    {
        protected override ThoughtState CurrentSocialStateInternal(Pawn p, Pawn other)
        {
            RaceOpinionExtension ext = def.GetModExtension<RaceOpinionExtension>();
            if (ext == null || other == null || p == other)
                return ThoughtState.Inactive;
            if (!other.RaceProps.Humanlike || !RelationsUtility.PawnsKnowEachOther(p, other))
                return ThoughtState.Inactive;
            if (ext.otherRaceOnly && p.def == other.def)
                return ThoughtState.Inactive;
            if (!ext.races.Contains(p.def) || !ext.likes.Contains(other.def))
                return ThoughtState.Inactive;
            return ThoughtState.ActiveAtStage(0);
        }
    }

    public class ThoughtWorker_PorcelainInChains : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p.def.defName != "MGC_Doll" || p.Faction != Faction.OfPlayer || p.Map == null)
                return ThoughtState.Inactive;
            int count = p.Map.mapPawns.SlavesOfColonySpawned.Count(o => o != p && o.def == p.def);
            if (count == 0)
                return ThoughtState.Inactive;
            return ThoughtState.ActiveAtStage(System.Math.Min(count, def.stages.Count) - 1);
        }
    }
}
