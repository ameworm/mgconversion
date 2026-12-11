using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MGConversion
{
    // put on a gene: she loses it when she dies, so a resurrected pawn comes back without it
    public class LoseOnDeathExtension : DefModExtension
    {
        public HediffDef hediff;
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_LoseGenesOnDeath
    {
        // postfix so the explosion and stuff from the gene already happened
        static void Postfix(Pawn __instance)
        {
            if (!__instance.Dead || __instance.genes == null)
                return;
            bool changed = false;
            foreach (Gene g in __instance.genes.GenesListForReading.ToList())
            {
                LoseOnDeathExtension ext = g.def.GetModExtension<LoseOnDeathExtension>();
                if (ext == null)
                    continue;
                __instance.genes.RemoveGene(g);
                if (ext.hediff != null)
                {
                    Hediff h = __instance.health.hediffSet.GetFirstHediffOfDef(ext.hediff);
                    if (h != null)
                        __instance.health.RemoveHediff(h);
                }
                changed = true;
            }
            if (changed)
                __instance.Drawer?.renderer?.SetAllGraphicsDirty();
        }
    }
}
