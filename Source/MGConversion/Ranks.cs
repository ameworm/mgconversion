using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MGConversion
{
    // put on a faction: these pawnkinds always come out as this xenotype (lamia chiefs in the dune tribe)
    public class RankXenotypeExtension : DefModExtension
    {
        public XenotypeDef xenotype;
        public List<PawnKindDef> kinds = new List<PawnKindDef>();
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), typeof(PawnGenerationRequest))]
    public static class Patch_RankXenotype
    {
        static void Prefix(ref PawnGenerationRequest request)
        {
            RankXenotypeExtension ext = request.Faction?.def?.GetModExtension<RankXenotypeExtension>();
            if (ext?.xenotype == null || request.ForcedXenotype != null || request.ForcedCustomXenotype != null || !ext.kinds.Contains(request.KindDef))
                return;
            request.ForcedXenotype = ext.xenotype;
        }
    }
}
