using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    // put on a xenotype: never spawns as a kid, the kid comes out baseliner instead (gargoyles)
    public class NoKidsExtension : DefModExtension
    {
    }

    [HarmonyPatch(typeof(PawnGenerator), "GetXenotypeForGeneratedPawn")]
    public static class Patch_NoKidXenotypes
    {
        static void Postfix(object[] __args, ref XenotypeDef __result)
        {
            if (__args.Length > 0 && __args[0] is PawnGenerationRequest request && __result != null && __result.HasModExtension<NoKidsExtension>() && !request.AllowedDevelopmentalStages.Has(DevelopmentalStage.Adult))
                __result = XenotypeDefOf.Baseliner;
        }
    }

    // put on a xenotype: kids of these two parent xenotypes become it
    public class HybridExtension : DefModExtension
    {
        public List<XenotypeDef> parents = new List<XenotypeDef>();
        public float chance = 1f;
    }

    // a vampire parent always gives a dhampir, other special pairs come from HybridExtension
    [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome))]
    public static class Patch_HybridBirth
    {
        static void Postfix(Thing __result, Pawn geneticMother, Pawn father)
        {
            if (!(__result is Pawn baby) || baby.genes == null)
                return;
            XenotypeDef target = null;
            if (IsVampire(geneticMother) || IsVampire(father))
                target = DefDatabase<XenotypeDef>.GetNamedSilentFail("MGC_Dhampir");
            else
                target = FindHybrid(geneticMother?.genes?.Xenotype, father?.genes?.Xenotype);
            if (target != null)
                MakeInto(baby, target);
        }

        static XenotypeDef FindHybrid(XenotypeDef a, XenotypeDef b)
        {
            if (a == null || b == null)
                return null;
            foreach (XenotypeDef x in DefDatabase<XenotypeDef>.AllDefsListForReading)
            {
                HybridExtension ext = x.GetModExtension<HybridExtension>();
                if (ext == null || ext.parents.Count < 2)
                    continue;
                bool match = (a == ext.parents[0] && b == ext.parents[1]) || (a == ext.parents[1] && b == ext.parents[0]);
                if (match)
                    return Rand.Chance(ext.chance) ? x : null;
            }
            return null;
        }

        static void MakeInto(Pawn baby, XenotypeDef x)
        {
            foreach (Gene g in baby.genes.Endogenes.ToList())
            {
                if (g.def.endogeneCategory == EndogeneCategory.None && !x.genes.Contains(g.def))
                    baby.genes.RemoveGene(g);
            }
            baby.genes.SetXenotype(x);
            baby.genes.xenotypeName = null;
            baby.genes.iconDef = null;
        }

        static bool IsVampire(Pawn p)
        {
            GeneDef bloodfeeder = DefDatabase<GeneDef>.GetNamedSilentFail("Bloodfeeder");
            return p?.genes != null && bloodfeeder != null && p.genes.HasActiveGene(bloodfeeder);
        }
    }
}
