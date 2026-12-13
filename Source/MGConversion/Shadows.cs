using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MGConversion
{
    public static class Shadows
    {
        public static readonly Color Black = new Color(0.07f, 0.07f, 0.09f);

        static bool looked;
        static MutantDef mutant;
        static PawnKindDef joiner;
        static HediffDef skin;

        public static MutantDef Mutant { get { Look(); return mutant; } }

        static void Look()
        {
            if (looked)
                return;
            looked = true;
            mutant = DefDatabase<MutantDef>.GetNamedSilentFail("MGC_Shadow");
            joiner = DefDatabase<PawnKindDef>.GetNamedSilentFail("MGC_ShadowGirl");
            skin = DefDatabase<HediffDef>.GetNamedSilentFail("MGC_ShadowSkin");
        }

        public static bool IsShadow(Pawn p)
        {
            if (p == null)
                return false;
            Look();
            if (mutant == null)
                return false;
            // joining swaps her kind to colonist, the skin hediff stays
            return p.kindDef == joiner || (p.mutant != null && p.mutant.Def == mutant) || (skin != null && p.health?.hediffSet != null && p.health.hediffSet.HasHediff(skin));
        }

        public static HediffComp_Shadow CompOf(Pawn p)
        {
            if (p?.mutant == null || p.mutant.Def != Mutant)
                return null;
            return p.health.hediffSet.GetFirstHediffOfDef(Mutant.hediff)?.TryGetComp<HediffComp_Shadow>();
        }

        public static IEnumerable<Pawn> Copyable(Map map)
        {
            return map.mapPawns.FreeColonistsSpawned.Where(p => p.RaceProps.Humanlike && p.ageTracker.Adult && !p.IsMutant && !IsShadow(p));
        }
    }

    // b&s repaints skin and hair, so this goes last and wins
    [HarmonyPatch(typeof(Pawn_StoryTracker), nameof(Pawn_StoryTracker.SkinColor), MethodType.Getter)]
    public static class Patch_ShadowSkin
    {
        [HarmonyPriority(Priority.Last)]
        static void Postfix(Pawn ___pawn, ref Color __result)
        {
            if (Shadows.IsShadow(___pawn))
                __result = Shadows.Black;
        }
    }

    [HarmonyPatch(typeof(Pawn_StoryTracker), nameof(Pawn_StoryTracker.HairColor), MethodType.Getter)]
    public static class Patch_ShadowHair
    {
        [HarmonyPriority(Priority.Last)]
        static void Postfix(Pawn ___pawn, ref Color __result)
        {
            if (Shadows.IsShadow(___pawn))
                __result = Shadows.Black;
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), typeof(PawnGenerationRequest))]
    public static class Patch_ShadowGirlLooks
    {
        static void Postfix(Pawn __result)
        {
            if (__result?.story == null || !Shadows.IsShadow(__result) || Current.ProgramState != ProgramState.Playing)
                return;
            Pawn model = Find.Maps.Where(m => m.IsPlayerHome).SelectMany(Shadows.Copyable).RandomElementWithFallback();
            if (model?.story == null)
                return;

            if (__result.genes != null && model.genes?.Xenotype != null && model.genes.CustomXenotype == null)
                __result.genes.SetXenotype(model.genes.Xenotype);
            __result.story.hairDef = model.story.hairDef;
            if (model.gender == __result.gender)
            {
                __result.story.headType = model.story.headType;
                __result.story.bodyType = model.story.bodyType;
            }
            HediffDef skin = DefDatabase<HediffDef>.GetNamedSilentFail("MGC_ShadowSkin");
            if (skin != null && !__result.health.hediffSet.HasHediff(skin))
                __result.health.AddHediff(skin);
            __result.Drawer.renderer.SetAllGraphicsDirty();
        }
    }

    public class HediffCompProperties_Shadow : HediffCompProperties
    {
        public IntRange lifespanTicks = new IntRange(60000, 120000);

        public HediffCompProperties_Shadow()
        {
            compClass = typeof(HediffComp_Shadow);
        }
    }

    public class HediffComp_Shadow : HediffComp
    {
        public Pawn target;
        public int lifespan = -1;

        HediffCompProperties_Shadow Props => (HediffCompProperties_Shadow)props;

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            lifespan = Props.lifespanTicks.RandomInRange;
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            Pawn p = Pawn;
            // not spawned = on a holding platform, those stay
            if (!p.Spawned || p.Downed || !p.IsHashIntervalTick(250))
                return;
            bool lost = target == null || target.Dead || target.MapHeld != p.Map;
            if (!lost && parent.ageTicks < lifespan)
                return;
            FleckMaker.ThrowSmoke(p.DrawPos, p.Map, 2f);
            Messages.Message("MGC_ShadowGone".Translate(target?.LabelShort ?? p.LabelShort), new TargetInfo(p.Position, p.Map), MessageTypeDefOf.NeutralEvent);
            p.Destroy();
        }

        public override void CompExposeData()
        {
            Scribe_References.Look(ref target, "target");
            Scribe_Values.Look(ref lifespan, "lifespan", -1);
        }
    }

    public class IncidentWorker_ShadowMimic : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            return Shadows.Mutant != null && Faction.OfEntities != null && Shadows.Copyable(map).Any()
                && RCellFinder.TryFindRandomPawnEntryCell(out _, map, CellFinder.EdgeRoadChance_Hostile);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            if (!Shadows.Copyable(map).TryRandomElement(out Pawn victim)
                || !RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 cell, map, CellFinder.EdgeRoadChance_Hostile))
                return false;

            Pawn shadow = Current.Game.GetComponent<GameComponent_PawnDuplicator>().Duplicate(victim);
            shadow.apparel?.DestroyAll();
            shadow.equipment?.DestroyAllEquipment();
            shadow.inventory?.DestroyAll();
            MutantUtility.SetPawnAsMutantInstantly(shadow, Shadows.Mutant, RotStage.Fresh);
            if (shadow.Faction != Faction.OfEntities)
                shadow.SetFaction(Faction.OfEntities);
            HediffComp_Shadow comp = Shadows.CompOf(shadow);
            if (comp != null)
                comp.target = victim;

            GenSpawn.Spawn(shadow, cell, map);
            shadow.Drawer.renderer.SetAllGraphicsDirty();
            SendStandardLetter(def.letterLabel, def.letterText.Formatted(victim.Named("PAWN")), def.letterDef, parms, shadow);
            return true;
        }
    }

    public class ThoughtWorker_ShadowWatched : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!p.Spawned || Faction.OfEntities == null)
                return false;
            foreach (Pawn s in p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfEntities))
            {
                if (Shadows.CompOf(s)?.target == p)
                    return true;
            }
            return false;
        }
    }

    public class JobGiver_ShadowFlee : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            bool hurt = pawn.mindState.lastHarmTick > 0 && Find.TickManager.TicksGame - pawn.mindState.lastHarmTick < 600;
            float range = hurt ? 30f : 6f;
            List<Thing> threats = new List<Thing>();
            foreach (Pawn other in pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (other != pawn && !other.Downed && other.HostileTo(pawn) && other.Position.InHorDistOf(pawn.Position, range))
                    threats.Add(other);
            }
            if (threats.Count == 0)
                return null;
            IntVec3 dest = CellFinderLoose.GetFleeDest(pawn, threats, 20f);
            if (dest == pawn.Position)
                return null;
            Job job = JobMaker.MakeJob(JobDefOf.Flee, dest, threats[0]);
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            return job;
        }
    }

    public class JobGiver_ShadowStalk : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            Pawn t = Shadows.CompOf(pawn)?.target;
            if (t == null || !t.Spawned || t.Map != pawn.Map)
                return null;
            Map map = pawn.Map;
            float d = pawn.Position.DistanceTo(t.Position);
            if (d >= 7f && d <= 13f && GenSight.LineOfSight(pawn.Position, t.Position, map))
            {
                Job stare = JobMaker.MakeJob(JobDefOf.Wait, t);
                stare.expiryInterval = 120;
                stare.overrideFacing = Rot4.FromAngleFlat((t.Position - pawn.Position).AngleFlat);
                return stare;
            }
            if (!CellFinder.TryFindRandomCellNear(t.Position, map, 11, c => c.Standable(map) && c.DistanceTo(t.Position) >= 7f
                && GenSight.LineOfSight(c, t.Position, map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out IntVec3 spot))
                return null;
            Job go = JobMaker.MakeJob(JobDefOf.Goto, spot);
            go.locomotionUrgency = LocomotionUrgency.Walk;
            go.expiryInterval = 300;
            go.checkOverrideOnExpire = true;
            return go;
        }
    }
}
