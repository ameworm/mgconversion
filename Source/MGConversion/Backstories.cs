using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MGConversion
{
    // put on a xenotype: she rolls these backstory filters instead of her factions. for races sharing a faction
    public class XenotypeBackstoryExtension : DefModExtension
    {
        public List<BackstoryCategoryFilter> filters;
    }

    [HarmonyPatch(typeof(PawnBioAndNameGenerator), "GiveAppropriateBioAndNameTo")]
    public static class Patch_XenotypeBackstories_Stash
    {
        // genes arent on the pawn yet when the bio gets picked, so remember the xenotype here
        public static XenotypeDef current;

        static void Prefix(XenotypeDef xenotype)
        {
            current = xenotype;
        }

        static void Finalizer()
        {
            current = null;
        }
    }

    [HarmonyPatch(typeof(PawnBioAndNameGenerator), "GetBackstoryCategoryFiltersFor")]
    public static class Patch_XenotypeBackstories
    {
        static void Postfix(Pawn pawn, ref List<BackstoryCategoryFilter> __result)
        {
            // pawnkind picked its own backstories (hive bugs), let that win
            if (pawn?.kindDef?.backstoryFiltersOverride != null)
                return;
            XenotypeDef x = Patch_XenotypeBackstories_Stash.current ?? pawn?.genes?.Xenotype;
            XenotypeBackstoryExtension ext = x?.GetModExtension<XenotypeBackstoryExtension>();
            if (ext?.filters != null && ext.filters.Count > 0)
                __result = ext.filters;
        }
    }
}
