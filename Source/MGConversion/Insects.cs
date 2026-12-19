using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    // put on a creature: after some days it turns into one of these pawnkinds (larvae into bug girls)
    public class CompProperties_GrowIntoPawn : CompProperties
    {
        public FloatRange days = new FloatRange(8f, 12f);
        public List<PawnKindDef> kinds = new List<PawnKindDef>();

        public CompProperties_GrowIntoPawn()
        {
            compClass = typeof(CompGrowIntoPawn);
        }
    }

    // makes the game shut up about insect faction error logs
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_PawnJoined))]
    public static class Patch_QuietInsectJoin
    {
        static bool Prefix(Faction __instance, Pawn p)
        {
            if (__instance.def != FactionDefOf.Insect || !p.RaceProps.Humanlike)
                return true;
            __instance.ideos?.Notify_MemberGainedOrLost();
            return false;
        }
    }

    // vanilla hides needs on any non player insect, bug girls arent bugs bugs
    [HarmonyPatch(typeof(ITab_Pawn_Needs), "IsVisible", MethodType.Getter)]
    public static class Patch_BugGirlNeedsTab
    {
        static void Postfix(ITab_Pawn_Needs __instance, ref bool __result)
        {
            if (__result)
                return;
            Pawn p = Traverse.Create(__instance).Property("SelPawn").GetValue<Pawn>();
            if (p == null || !p.RaceProps.Humanlike || !p.RaceProps.Insect || p.needs == null)
                return;
            CompHoldingPlatformTarget held = p.TryGetComp<CompHoldingPlatformTarget>();
            if (held != null && held.CurrentlyHeldOnPlatform)
                return;
            __result = p.needs.AllNeeds.Count > 0;
        }
    }

    public class CompGrowIntoPawn : ThingComp
    {
        int ticksLeft = -1;

        CompProperties_GrowIntoPawn Props => (CompProperties_GrowIntoPawn)props;

        public override void CompTick()
        {
            Pawn larva = parent as Pawn;
            if (larva == null || !larva.Spawned || larva.Dead)
                return;
            if (ticksLeft < 0)
                ticksLeft = (int)(Props.days.RandomInRange * GenDate.TicksPerDay);
            ticksLeft--;
            if (ticksLeft <= 0)
                GrowUp(larva);
        }

        void GrowUp(Pawn larva)
        {
            if (Props.kinds.NullOrEmpty())
                return;
            Map map = larva.Map;
            IntVec3 pos = larva.Position;
            Faction faction = larva.Faction ?? Faction.OfInsects;
            Lord lord = larva.GetLord();

            PawnKindDef kind = Props.kinds.RandomElement();
            Pawn girl = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true));
            GenSpawn.Spawn(girl, pos, map);
            // join the larva's group before it goes so the group doesnt fall apart
            if (lord != null)
                lord.AddPawn(girl);

            bool ours = faction == Faction.OfPlayer;
            string name = larva.LabelShortCap;
            larva.Destroy(DestroyMode.Vanish);

            if (ours)
                Find.LetterStack.ReceiveLetter("MGC_LarvaGrewLabel".Translate(), "MGC_LarvaGrewText".Translate(name, girl.LabelShortCap, kind.label), LetterDefOf.PositiveEvent, girl);
        }

        public override string CompInspectStringExtra()
        {
            if (ticksLeft < 0)
                return null;
            return "MGC_GrowsUpIn".Translate(ticksLeft.ToStringTicksToPeriod());
        }

        public override void PostExposeData()
        {
            Scribe_Values.Look(ref ticksLeft, "MGC_ticksLeft", -1);
        }
    }
}
