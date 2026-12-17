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
            if (GirlsOnly.Race(race))
                pawn.gender = Gender.Female;
        }
    }

    // vanilla siblings need a dad, girls only races cant have one so the game nulls out and kills the whole pawn gen
    [HarmonyPatch(typeof(PawnRelationWorker_Sibling), nameof(PawnRelationWorker_Sibling.GenerationChance))]
    public static class Patch_NoSiblingsWithoutDads
    {
        static bool Prefix(Pawn generated, Pawn other, ref float __result)
        {
            if (!GirlsOnly.Pawn(generated) && !GirlsOnly.Pawn(other))
                return true;
            __result = 0f;
            return false;
        }
    }

    // the made up dad can still roll a girls only xenotype and turn female, then vanilla crashes on the missing dad. just skip the sibling
    [HarmonyPatch(typeof(PawnRelationWorker_Sibling), nameof(PawnRelationWorker_Sibling.CreateRelation))]
    public static class Patch_SiblingNoDadCrash
    {
        static System.Exception Finalizer(System.Exception __exception)
        {
            return __exception is System.NullReferenceException ? null : __exception;
        }
    }

    public static class GirlsOnly
    {
        public static bool Race(ThingDef race)
        {
            BigAndSmall.RaceExtension ext = race?.GetModExtension<BigAndSmall.RaceExtension>();
            return ext != null && ext.femaleGenderChance >= 1f;
        }

        public static bool Pawn(Pawn pawn)
        {
            if (pawn == null)
                return false;
            if (Race(pawn.def))
                return true;
            return Race(pawn.genes?.Xenotype?.GetModExtension<BigAndSmall.XenotypeExtension>()?.setRace);
        }
    }
}
