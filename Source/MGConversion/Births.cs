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

    public class HalfPartExtension : DefModExtension
    {
        public GeneDef raceGene;
    }

    // on a race gene: never gets a half tail on top (oceana tail is her whole lower half)
    public class NoHalfTailExtension : DefModExtension
    {
    }

    // race ears/horns hide when she has a half ears/horns gene
    public class PawnRenderNodeWorker_RaceEars : PawnRenderNodeWorker_FlipWhenCrawling
    {
        protected virtual string Tag => "MGC_HalfEars";
        protected virtual string VanillaTag => "Ears";

        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            return base.CanDrawNow(node, parms) && !HasHalf(parms.pawn, Tag) && (VanillaTag == null || !HasHalf(parms.pawn, VanillaTag));
        }

        public static bool HasHalf(Pawn pawn, string tag)
        {
            if (pawn?.genes == null)
                return false;
            List<Gene> genes = pawn.genes.GenesListForReading;
            for (int i = 0; i < genes.Count; i++)
            {
                // old goblin saves still carry pigskin ears, dont let those eat the goblin ones
                if (genes[i].def.defName == "Ears_Pig")
                    continue;
                if (genes[i].Active && genes[i].def.exclusionTags != null && genes[i].def.exclusionTags.Contains(tag))
                    return true;
            }
            return false;
        }
    }

    // ears that poke out of hats, only a full helmet squashes them
    public class PawnRenderNodeWorker_EarsOverHats : PawnRenderNodeWorker_RaceEars
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            if (!base.CanDrawNow(node, parms))
                return false;
            List<Apparel> worn = parms.pawn?.apparel?.WornApparel;
            if (worn == null)
                return true;
            for (int i = 0; i < worn.Count; i++)
            {
                if (worn[i].def.apparel.bodyPartGroups.Contains(BodyPartGroupDefOf.FullHead))
                    return false;
            }
            return true;
        }
    }

    public class PawnRenderNodeWorker_RaceHorns : PawnRenderNodeWorker_RaceEars
    {
        protected override string Tag => "MGC_HalfHorns";
        protected override string VanillaTag => null;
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
            else
                GiveHalfPart(baby, geneticMother ?? baby.GetMother(), father ?? baby.GetFather());
        }

        // kid looks like one parent, gets a random tail/ears/horns from the other
        static void GiveHalfPart(Pawn baby, Pawn mom, Pawn dad)
        {
            GeneDef kidRace = RaceGene(baby);
            if (kidRace == null)
                return;
            foreach (Gene g in baby.genes.GenesListForReading.ToList())
            {
                if (g.def.GetModExtension<HalfPartExtension>()?.raceGene == kidRace)
                    baby.genes.RemoveGene(g);
            }
            GeneDef momRace = RaceGene(mom);
            GeneDef dadRace = RaceGene(dad);
            if (momRace == null || dadRace == null || momRace == dadRace)
                return;
            GeneDef other = kidRace == momRace ? dadRace : kidRace == dadRace ? momRace : null;
            if (other == null)
                return;
            bool noTail = kidRace.HasModExtension<NoHalfTailExtension>();
            List<GeneDef> options = DefDatabase<GeneDef>.AllDefsListForReading.Where(d => d.GetModExtension<HalfPartExtension>()?.raceGene == other && !(noTail && d.exclusionTags.Contains("MGC_HalfTail"))).ToList();
            if (!options.TryRandomElement(out GeneDef half))
                return;
            foreach (Gene g in baby.genes.GenesListForReading.ToList())
            {
                if (g.def.HasModExtension<HalfPartExtension>() && g.def.ConflictsWith(half))
                    baby.genes.RemoveGene(g);
            }
            baby.genes.AddGene(half, false);
        }

        static GeneDef RaceGene(Pawn p)
        {
            return p?.genes?.GenesListForReading.FirstOrDefault(g => g.Active && g.def.defName.StartsWith("MGC_RaceGene_"))?.def;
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
