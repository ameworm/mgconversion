using HarmonyLib;
using RimWorld;
using Verse;

namespace MGConversion
{
    // b&s bug sometimes gives pawns its animal body type and they render as a red x. swap ours back
    [HarmonyPatch(typeof(PawnRenderTree), "TrySetupGraphIfNeeded")]
    public static class Patch_FixAnimalBody
    {
        static BodyTypeDef animalBody;

        static void Prefix(PawnRenderTree __instance)
        {
            Pawn pawn = __instance.pawn;
            if (pawn?.story?.bodyType == null || !pawn.def.defName.StartsWith("MGC_"))
                return;
            if (animalBody == null)
                animalBody = DefDatabase<BodyTypeDef>.GetNamedSilentFail("BS_AnimalBodyType");
            if (animalBody == null || pawn.story.bodyType != animalBody)
                return;
            if (pawn.DevelopmentalStage.Baby())
                pawn.story.bodyType = BodyTypeDefOf.Baby;
            else if (pawn.DevelopmentalStage.Child())
                pawn.story.bodyType = BodyTypeDefOf.Child;
            else
                pawn.story.bodyType = pawn.gender == Gender.Male ? BodyTypeDefOf.Male : BodyTypeDefOf.Female;
        }
    }

    // gene-less girls (bugs) under 20 have no adult backstory, vanilla then rolls thin. standard body only
    [HarmonyPatch(typeof(PawnGenerator), "GetBodyTypeFor")]
    public static class Patch_GirlsStandardBody
    {
        static void Postfix(Pawn pawn, ref BodyTypeDef __result)
        {
            if (pawn.DevelopmentalStage.Adult() && GirlsOnly.Race(pawn.def))
                __result = BodyTypeDefOf.Female;
        }
    }
}
