using RimWorld;
using Verse;

namespace MGConversion
{
    public class ScenPart_StartHostile : ScenPart
    {
        public FactionDef faction;

        public override string Summary(Scenario scen) => "MGC_StartHostile".Translate(faction.label);

        public override void PostGameStart()
        {
            Faction f = Find.FactionManager.FirstFactionOfDef(faction);
            if (f != null && !f.HostileTo(Faction.OfPlayer))
                f.TryAffectGoodwillWith(Faction.OfPlayer, -200, false, false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref faction, "faction");
        }
    }
}
