using HarmonyLib;
using RimWorld;
using Verse;

namespace MGConversion
{
    // gender gets rolled before the xenotype, so b&s cant make them girls in time. this runs right after the xenotype pick
    [HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.GiveAppropriateBioAndNameTo))]
    public static class Patch_GirlsOnly
    {
        static void Prefix(Pawn pawn, XenotypeDef xenotype)
        {
            if (pawn == null || pawn.gender != Gender.Male)
                return;
            ThingDef race = xenotype?.GetModExtension<BigAndSmall.XenotypeExtension>()?.setRace ?? pawn.def;
            if (race == null || !race.defName.StartsWith("MGC_"))
                return;
            BigAndSmall.RaceExtension ext = race.GetModExtension<BigAndSmall.RaceExtension>();
            if (ext != null && ext.femaleGenderChance >= 1f)
                pawn.gender = Gender.Female;
        }
    }
}
