using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    // put on an officer pawnkind. when she goes down her squad around her might break
    public class OfficerExtension : DefModExtension
    {
        public float radius = 12f;
        public float fleeChance = 0.4f;
        public HediffDef shakenHediff;
    }

    public static class Morale
    {
        public static void OfficerDown(Pawn officer)
        {
            OfficerExtension ext = officer?.kindDef?.GetModExtension<OfficerExtension>();
            if (ext == null || !officer.Spawned || officer.Faction == null || officer.Faction.IsPlayer)
                return;

            // lord first bc downed raiders get kicked out of it
            Lord lord = officer.GetLord();
            IEnumerable<Pawn> pool = lord != null ? lord.ownedPawns : officer.Map.mapPawns.SpawnedPawnsInFaction(officer.Faction);
            List<Pawn> squad = pool.Where(p => p != officer && p.Spawned && !p.Downed && !p.Dead && p.RaceProps.Humanlike
                && p.kindDef.GetModExtension<OfficerExtension>() == null
                && p.Position.InHorDistOf(officer.Position, ext.radius)).ToList();
            if (squad.Count == 0)
                return;

            int fled = 0;
            foreach (Pawn p in squad)
            {
                if (p.InMentalState)
                    continue;
                if (Rand.Chance(ext.fleeChance) && p.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.PanicFlee, null, true))
                    fled++;
                else if (ext.shakenHediff != null)
                    p.health.AddHediff(ext.shakenHediff);
            }

            MessageTypeDef type = officer.HostileTo(Faction.OfPlayer) ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NegativeEvent;
            string key = fled > 0 ? "MGC_SquadBreaking" : "MGC_SquadShaken";
            Messages.Message(key.Translate(officer.kindDef.label, officer.LabelShort), new LookTargets(squad), type);
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), "MakeDowned")]
    public static class Patch_OfficerDowned
    {
        static void Prefix(Pawn ___pawn)
        {
            if (!___pawn.Downed)
                Morale.OfficerDown(___pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_OfficerKilled
    {
        // only if she skipped being downed, headshots and stuff
        static void Prefix(Pawn __instance)
        {
            if (!__instance.Dead && !__instance.Downed)
                Morale.OfficerDown(__instance);
        }
    }
}
