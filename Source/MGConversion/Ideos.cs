using HarmonyLib;
using RimWorld;
using Verse;

namespace MGConversion
{
    // put on a pawnkind: she always follows this factions ideo, even as a wanderer joiner
    public class FactionIdeoExtension : DefModExtension
    {
        public FactionDef faction;
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), typeof(PawnGenerationRequest))]
    public static class Patch_FactionIdeo
    {
        static void Postfix(Pawn __result)
        {
            FactionIdeoExtension ext = __result?.kindDef?.GetModExtension<FactionIdeoExtension>();
            if (ext?.faction == null || __result.ideo == null || !ModsConfig.IdeologyActive)
                return;
            Ideo ideo = Find.FactionManager?.FirstFactionOfDef(ext.faction)?.ideos?.PrimaryIdeo;
            if (ideo != null && __result.Ideo != ideo)
                __result.ideo.SetIdeo(ideo);
        }
    }
}
