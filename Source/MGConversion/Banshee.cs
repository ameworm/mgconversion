using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Sound;

namespace MGConversion
{
    public static class BansheeWail
    {
        const float Radius = 12f;
        const float FleeChance = 0.35f;

        public static void Wail(Pawn banshee, DamageInfo? dinfo)
        {
            if (banshee.def.defName != "MGC_Banshee" || !banshee.Spawned)
                return;
            Map map = banshee.Map;
            IntVec3 pos = banshee.Position;
            DefDatabase<SoundDef>.GetNamedSilentFail("PsychicAnimalPulserCast")?.PlayOneShot(new TargetInfo(pos, map));
            FleckMaker.Static(pos, map, FleckDefOf.PsycastAreaEffect, Radius);

            HediffDef ringing = DefDatabase<HediffDef>.GetNamed("MGC_RingingEars");
            ThoughtDef heard = DefDatabase<ThoughtDef>.GetNamed("MGC_HeardBansheeWail");
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList())
            {
                if (p == banshee || p.Dead || !p.RaceProps.Humanlike || !p.Position.InHorDistOf(pos, Radius))
                    continue;
                if (p.HostileTo(banshee))
                {
                    // panic flee walks raiders off the map, never do that to the players own pawns
                    bool canFlee = !p.IsColonist && !p.Downed && !p.InMentalState;
                    if (!(canFlee && Rand.Chance(FleeChance) && p.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.PanicFlee, null, true)))
                        p.health.AddHediff(ringing);
                }
                else
                {
                    p.needs?.mood?.thoughts?.memories?.TryGainMemory(heard);
                }
            }

            if (dinfo?.Instigator is Pawn killer && killer.RaceProps.Humanlike)
                killer.needs?.mood?.thoughts?.memories?.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed("MGC_KilledBanshee"));

            Messages.Message("MGC_BansheeWail".Translate(banshee.LabelShort), new LookTargets(pos, map), MessageTypeDefOf.NeutralEvent);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_BansheeKilled
    {
        static void Prefix(Pawn __instance, object[] __args)
        {
            if (!__instance.Dead)
                BansheeWail.Wail(__instance, __args.Length > 0 ? __args[0] as DamageInfo? : null);
        }
    }
}
