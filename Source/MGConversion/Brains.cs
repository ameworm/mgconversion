using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MGConversion
{
    // everything that makes a pawn who they are. looks, race and genes stay with the body
    public class BrainData : IExposable
    {
        public Name name;
        public BackstoryDef childhood;
        public BackstoryDef adulthood;
        public List<TraitDef> traitDefs = new List<TraitDef>();
        public List<int> traitDegrees = new List<int>();
        public List<SkillDef> skillDefs = new List<SkillDef>();
        public List<int> skillLevels = new List<int>();
        public List<float> skillXp = new List<float>();
        public List<Passion> passions = new List<Passion>();
        public Ideo ideo;
        public int psylink;
        public Faction faction;
        public bool wasColonist;

        // relations they have, and relations others have pointing at them (like a kid's parent link)
        public List<PawnRelationDef> relDefs = new List<PawnRelationDef>();
        public List<Pawn> relPawns = new List<Pawn>();
        public List<PawnRelationDef> inRelDefs = new List<PawnRelationDef>();
        public List<Pawn> inRelPawns = new List<Pawn>();
        // their own memories, and what other people remember about them
        public List<Thought_Memory> memories = new List<Thought_Memory>();
        public List<Pawn> heldBy = new List<Pawn>();
        public List<Thought_Memory> heldMemories = new List<Thought_Memory>();
        public float mood = -1f;
        public List<Faction> titleFactions = new List<Faction>();
        public List<RoyalTitleDef> titleDefs = new List<RoyalTitleDef>();
        public List<Faction> favorFactions = new List<Faction>();
        public List<int> favorAmounts = new List<int>();

        public string Label => name?.ToStringShort ?? "someone";

        // takes the mind out of the pawn. relations, memories and titles get pulled off them so nobody mourns or inherits
        public static BrainData Capture(Pawn p)
        {
            BrainData d = new BrainData
            {
                name = CopyName(p.Name),
                childhood = p.story?.Childhood,
                adulthood = p.story?.Adulthood,
                ideo = p.Ideo,
                psylink = ModsConfig.RoyaltyActive ? p.GetPsylinkLevel() : 0,
                faction = p.Faction,
                wasColonist = p.IsFreeColonist
            };
            if (p.story != null)
            {
                // gene traits belong to the body
                foreach (Trait t in p.story.traits.allTraits)
                {
                    if (t.sourceGene != null)
                        continue;
                    d.traitDefs.Add(t.def);
                    d.traitDegrees.Add(t.Degree);
                }
            }
            if (p.skills != null)
            {
                foreach (SkillRecord s in p.skills.skills)
                {
                    d.skillDefs.Add(s.def);
                    d.skillLevels.Add(s.levelInt);
                    d.skillXp.Add(s.xpSinceLastLevel);
                    d.passions.Add(s.passion);
                }
            }

            if (p.relations != null)
            {
                foreach (DirectPawnRelation r in p.relations.DirectRelations)
                {
                    d.relDefs.Add(r.def);
                    d.relPawns.Add(r.otherPawn);
                }
                foreach (Pawn other in p.relations.PotentiallyRelatedPawns.ToList())
                {
                    foreach (DirectPawnRelation r in other.relations.DirectRelations)
                    {
                        if (r.otherPawn == p && !r.def.reflexive)
                        {
                            d.inRelDefs.Add(r.def);
                            d.inRelPawns.Add(other);
                        }
                    }
                }
                p.relations.ClearAllRelations();
            }

            if (p.needs?.mood != null)
            {
                d.mood = p.needs.mood.CurLevel;
                List<Thought_Memory> mine = p.needs.mood.thoughts.memories.Memories;
                foreach (Thought_Memory m in mine.ToList())
                {
                    if (m.permanent || !m.Save || m.otherPawn == p)
                        continue;
                    mine.Remove(m);
                    m.pawn = null;
                    d.memories.Add(m);
                }
            }
            foreach (Pawn other in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (other == p || other.needs?.mood == null)
                    continue;
                List<Thought_Memory> theirs = other.needs.mood.thoughts.memories.Memories;
                foreach (Thought_Memory m in theirs.ToList())
                {
                    if (m.otherPawn != p)
                        continue;
                    theirs.Remove(m);
                    m.pawn = null;
                    m.otherPawn = null;
                    d.heldBy.Add(other);
                    d.heldMemories.Add(m);
                }
            }

            if (p.royalty != null)
            {
                foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
                {
                    int fav = p.royalty.GetFavor(f);
                    if (fav > 0)
                    {
                        d.favorFactions.Add(f);
                        d.favorAmounts.Add(fav);
                    }
                }
                foreach (RoyalTitle t in p.royalty.AllTitlesForReading.ToList())
                {
                    d.titleFactions.Add(t.faction);
                    d.titleDefs.Add(t.def);
                }
                StripTitles(p);
            }
            return d;
        }

        static void StripTitles(Pawn p)
        {
            if (p.royalty == null)
                return;
            foreach (RoyalTitle t in p.royalty.AllTitlesForReading.ToList())
                p.royalty.SetTitle(t.faction, null, false, false, false);
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (p.royalty.GetFavor(f) != 0)
                    p.royalty.SetFavor(f, 0, false);
            }
        }

        static bool FactionAlive(Faction f)
        {
            return f != null && !f.defeated && Find.FactionManager.AllFactionsListForReading.Contains(f);
        }

        // wipes whoever used to be in this body (for corpses, their mind is just gone)
        static void ClearMind(Pawn p)
        {
            p.relations?.ClearAllRelations();
            foreach (Pawn other in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (other != p && other.needs?.mood != null)
                    other.needs.mood.thoughts.memories.RemoveMemoriesWhereOtherPawnIs(p);
            }
            if (p.needs?.mood != null)
                p.needs.mood.thoughts.memories.Memories.RemoveAll(m => !m.permanent);
            StripTitles(p);
        }

        void ApplySocial(Pawn p)
        {
            ClearMind(p);

            if (p.relations != null)
            {
                for (int i = 0; i < relDefs.Count && i < relPawns.Count; i++)
                {
                    Pawn o = relPawns[i];
                    if (relDefs[i] == null || o == null || o == p || o.relations == null || p.relations.DirectRelationExists(relDefs[i], o))
                        continue;
                    p.relations.AddDirectRelation(relDefs[i], o);
                }
                for (int i = 0; i < inRelDefs.Count && i < inRelPawns.Count; i++)
                {
                    Pawn o = inRelPawns[i];
                    if (inRelDefs[i] == null || o == null || o == p || o.relations == null || o.relations.DirectRelationExists(inRelDefs[i], p))
                        continue;
                    o.relations.AddDirectRelation(inRelDefs[i], p);
                }
            }

            if (p.needs?.mood != null)
            {
                foreach (Thought_Memory m in memories)
                {
                    if (m?.def == null || m.otherPawn == p || (m is Thought_MemorySocial && m.otherPawn == null))
                        continue;
                    m.pawn = p;
                    p.needs.mood.thoughts.memories.Memories.Add(m);
                }
                if (mood >= 0f)
                    p.needs.mood.CurLevel = mood;
            }
            for (int i = 0; i < heldMemories.Count && i < heldBy.Count; i++)
            {
                Pawn o = heldBy[i];
                Thought_Memory m = heldMemories[i];
                if (o == null || o == p || o.Dead || o.needs?.mood == null || m?.def == null)
                    continue;
                m.pawn = o;
                m.otherPawn = p;
                o.needs.mood.thoughts.memories.Memories.Add(m);
            }
            memories.Clear();
            heldMemories.Clear();
            heldBy.Clear();

            if (p.royalty != null)
            {
                for (int i = 0; i < titleDefs.Count && i < titleFactions.Count; i++)
                {
                    if (titleDefs[i] != null && FactionAlive(titleFactions[i]))
                        p.royalty.SetTitle(titleFactions[i], titleDefs[i], false, false, false);
                }
                for (int i = 0; i < favorFactions.Count && i < favorAmounts.Count; i++)
                {
                    if (FactionAlive(favorFactions[i]))
                        p.royalty.SetFavor(favorFactions[i], favorAmounts[i], false);
                }
            }
        }

        public void ApplyTo(Pawn p)
        {
            if (name != null)
                p.Name = CopyName(name);
            if (p.story != null)
            {
                if (childhood != null)
                    p.story.Childhood = childhood;
                p.story.Adulthood = adulthood;
                foreach (Trait t in p.story.traits.allTraits.ToList())
                {
                    if (t.sourceGene == null)
                        p.story.traits.RemoveTrait(t);
                }
                for (int i = 0; i < traitDefs.Count; i++)
                {
                    if (traitDefs[i] != null && !p.story.traits.HasTrait(traitDefs[i]))
                        p.story.traits.GainTrait(new Trait(traitDefs[i], traitDegrees[i], true));
                }
            }
            if (p.skills != null)
            {
                for (int i = 0; i < skillDefs.Count; i++)
                {
                    SkillRecord r = skillDefs[i] == null ? null : p.skills.GetSkill(skillDefs[i]);
                    if (r == null)
                        continue;
                    r.Level = skillLevels[i];
                    r.xpSinceLastLevel = skillXp[i];
                    r.passion = passions[i];
                }
            }
            if (ideo != null && p.ideo != null && Find.IdeoManager.IdeosListForReading.Contains(ideo))
                p.ideo.SetIdeo(ideo);
            if (ModsConfig.RoyaltyActive && p.health.hediffSet.GetBrain() != null)
            {
                Hediff old = p.GetMainPsylinkSource();
                if (old != null)
                    p.health.RemoveHediff(old);
                if (psylink > 0)
                    p.ChangePsylinkLevel(psylink, false);
            }
            ApplySocial(p);
            p.Notify_DisabledWorkTypesChanged();
            p.skills?.Notify_SkillDisablesChanged();
        }

        public static Name CopyName(Name n)
        {
            if (n is NameTriple t)
                return new NameTriple(t.First, t.Nick, t.Last);
            if (n is NameSingle s)
                return new NameSingle(s.Name);
            return n;
        }

        public void ExposeData()
        {
            Scribe_Deep.Look(ref name, "name");
            Scribe_Defs.Look(ref childhood, "childhood");
            Scribe_Defs.Look(ref adulthood, "adulthood");
            Scribe_Collections.Look(ref traitDefs, "traitDefs", LookMode.Def);
            Scribe_Collections.Look(ref traitDegrees, "traitDegrees", LookMode.Value);
            Scribe_Collections.Look(ref skillDefs, "skillDefs", LookMode.Def);
            Scribe_Collections.Look(ref skillLevels, "skillLevels", LookMode.Value);
            Scribe_Collections.Look(ref skillXp, "skillXp", LookMode.Value);
            Scribe_Collections.Look(ref passions, "passions", LookMode.Value);
            Scribe_References.Look(ref ideo, "ideo");
            Scribe_Values.Look(ref psylink, "psylink");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref wasColonist, "wasColonist");
            Scribe_Collections.Look(ref relDefs, "relDefs", LookMode.Def);
            Scribe_Collections.Look(ref relPawns, "relPawns", LookMode.Reference);
            Scribe_Collections.Look(ref inRelDefs, "inRelDefs", LookMode.Def);
            Scribe_Collections.Look(ref inRelPawns, "inRelPawns", LookMode.Reference);
            Scribe_Collections.Look(ref memories, "memories", LookMode.Deep);
            Scribe_Collections.Look(ref heldBy, "heldBy", LookMode.Reference);
            Scribe_Collections.Look(ref heldMemories, "heldMemories", LookMode.Deep);
            Scribe_Values.Look(ref mood, "mood", -1f);
            Scribe_Collections.Look(ref titleFactions, "titleFactions", LookMode.Reference);
            Scribe_Collections.Look(ref titleDefs, "titleDefs", LookMode.Def);
            Scribe_Collections.Look(ref favorFactions, "favorFactions", LookMode.Reference);
            Scribe_Collections.Look(ref favorAmounts, "favorAmounts", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                relDefs = relDefs ?? new List<PawnRelationDef>();
                relPawns = relPawns ?? new List<Pawn>();
                inRelDefs = inRelDefs ?? new List<PawnRelationDef>();
                inRelPawns = inRelPawns ?? new List<Pawn>();
                memories = memories ?? new List<Thought_Memory>();
                heldBy = heldBy ?? new List<Pawn>();
                heldMemories = heldMemories ?? new List<Thought_Memory>();
                titleFactions = titleFactions ?? new List<Faction>();
                titleDefs = titleDefs ?? new List<RoyalTitleDef>();
                favorFactions = favorFactions ?? new List<Faction>();
                favorAmounts = favorAmounts ?? new List<int>();
                traitDefs = traitDefs ?? new List<TraitDef>();
                traitDegrees = traitDegrees ?? new List<int>();
                skillDefs = skillDefs ?? new List<SkillDef>();
                skillLevels = skillLevels ?? new List<int>();
                skillXp = skillXp ?? new List<float>();
                passions = passions ?? new List<Passion>();
            }
        }
    }

    // goes on a shell item, says what kind of doll comes out
    public class DollShellExtension : DefModExtension
    {
        public XenotypeDef xenotype;
    }

    // on the brain item, holds whoever is in it
    public class CompBrain : ThingComp
    {
        public BrainData data;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Deep.Look(ref data, "MGC_brain");
        }

        public override string TransformLabel(string label)
        {
            return data == null ? label : (string)"MGC_BrainOf".Translate(data.Label);
        }

        public override bool AllowStackWith(Thing other)
        {
            return false;
        }

        public override string CompInspectStringExtra()
        {
            if (data == null)
                return null;
            List<string> traits = new List<string>();
            for (int i = 0; i < data.traitDefs.Count; i++)
            {
                if (data.traitDefs[i] != null)
                    traits.Add(data.traitDefs[i].DataAtDegree(data.traitDegrees[i]).label);
            }
            List<string> best = new List<string>();
            foreach (int i in Enumerable.Range(0, data.skillDefs.Count).OrderByDescending(i => data.skillLevels[i]).Take(3))
            {
                if (data.skillDefs[i] != null)
                    best.Add(data.skillDefs[i].LabelCap + " " + data.skillLevels[i]);
            }
            string s = "MGC_BrainTraits".Translate() + ": " + (traits.Count > 0 ? string.Join(", ", traits) : "-");
            return s + "\n" + "MGC_BrainBestAt".Translate() + ": " + string.Join(", ", best);
        }
    }

    public static class BrainUtility
    {
        public static Thing MakeBrain(Pawn p)
        {
            Thing t = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("MGC_Brain"));
            t.TryGetComp<CompBrain>().data = BrainData.Capture(p);
            return t;
        }

        // altered carbon compat. with a stack in, the mind lives in the stack not the brain
        public static bool HasStack(Pawn p)
        {
            return p?.health?.hediffSet != null && p.health.hediffSet.hediffs.Any(h => h.def.defName == "AC_NeuralStack" || h.def.defName == "AC_ArchotechStack" || h.GetType().Name == "Hediff_NeuralStack");
        }

        public static Hediff EmptySleeve(Pawn p)
        {
            return p?.health?.hediffSet?.hediffs.FirstOrDefault(h => h.def.defName == "AC_EmptySleeve");
        }

        public static DollShellExtension Shell(Thing t)
        {
            return t?.def.GetModExtension<DollShellExtension>();
        }

        // a doll body off the bench. nobody in it yet so it stays an item till a brain goes in
        static Pawn MakeShellPawn(Thing shell)
        {
            PawnGenerationRequest req = new PawnGenerationRequest(PawnKindDefOf.Colonist, null, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, colonistRelationChanceFactor: 0f, allowFood: false, allowAddictions: false,
                fixedGender: Gender.Female, forcedXenotype: Shell(shell).xenotype, developmentalStages: DevelopmentalStage.Adult,
                forceNoGear: true);
            return PawnGenerator.GeneratePawn(req);
        }

        // fresh corpse with a head, a living pawn whos knocked out, or an empty doll shell
        public static bool CanHost(Thing t, out string reason)
        {
            reason = null;
            if (Shell(t) != null)
                return true;
            Pawn who = t is Corpse cc ? cc.InnerPawn : t as Pawn;
            if (HasStack(who))
            {
                reason = "MGC_BrainHasStack".Translate();
                return false;
            }
            reason = null;
            if (t is Corpse c)
            {
                Pawn inner = c.InnerPawn;
                if (inner == null || !inner.RaceProps.Humanlike)
                    return false;
                CompRottable rot = c.TryGetComp<CompRottable>();
                if (rot != null && rot.Stage != RotStage.Fresh)
                {
                    reason = "MGC_BrainTooRotten".Translate();
                    return false;
                }
                if (!inner.health.hediffSet.GetNotMissingParts().Any(x => x.def == BodyPartDefOf.Head))
                {
                    reason = "MGC_BrainNoHead".Translate();
                    return false;
                }
                return true;
            }
            if (t is Pawn p)
            {
                if (p.Dead || !p.RaceProps.Humanlike)
                    return false;
                if (!p.Downed)
                {
                    reason = "MGC_BrainNotDowned".Translate();
                    return false;
                }
                return true;
            }
            return false;
        }

        public static void Transplant(Pawn doctor, Thing host, Thing brainThing)
        {
            BrainData data = brainThing?.TryGetComp<CompBrain>()?.data;
            if (data == null || host == null || !CanHost(host, out _))
                return;
            Pawn body = host is Corpse c ? c.InnerPawn : host as Pawn;
            Map map = host.MapHeld;
            IntVec3 pos = host.PositionHeld;
            brainThing.Destroy();

            float chance = Mathf.Clamp(doctor.GetStatValue(StatDefOf.MedicalSurgerySuccessChance), 0.05f, 0.98f);
            if (!Rand.Chance(chance))
            {
                Messages.Message("MGC_BrainFailed".Translate(doctor.LabelShort, data.Label), new LookTargets(host), MessageTypeDefOf.NegativeEvent);
                return;
            }

            if (Shell(host) != null)
            {
                // the shell turns into a real doll right here
                body = MakeShellPawn(host);
                host.Destroy();
                GenSpawn.Spawn(body, pos, map);
            }
            else if (body.Dead)
            {
                if (!ResurrectionUtility.TryResurrect(body, new ResurrectionParams { noLord = true }))
                {
                    Messages.Message("MGC_BrainFailed".Translate(doctor.LabelShort, data.Label), new LookTargets(host), MessageTypeDefOf.NegativeEvent);
                    return;
                }
            }
            else if (EmptySleeve(body) is Hediff sleeve)
            {
                // altered carbon empty sleeve, nobody home so nothing comes out
                body.health.RemoveHediff(sleeve);
            }
            else
            {
                // swap: whoever was in there comes out as a brain
                GenPlace.TryPlaceThing(MakeBrain(body), pos, map, ThingPlaceMode.Near);
            }

            data.ApplyTo(body);

            HediffDef shock = DefDatabase<HediffDef>.GetNamedSilentFail("AC_SleeveShock");
            if (shock != null)
                body.health.AddHediff(shock);

            // colonist brains come back as colonists, anyone else wakes up as your prisoner
            if (data.wasColonist)
            {
                if (body.Faction != Faction.OfPlayer)
                    body.SetFaction(Faction.OfPlayer);
                if (body.guest != null && (body.IsPrisoner || body.IsSlave))
                    body.guest.SetGuestStatus(null);
            }
            else
            {
                Faction f = data.faction != null && data.faction != Faction.OfPlayer && Find.FactionManager.AllFactionsListForReading.Contains(data.faction) ? data.faction : null;
                if (body.Faction != f)
                    body.SetFaction(f);
                body.guest?.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            }

            Messages.Message("MGC_BrainDone".Translate(data.Label), body, MessageTypeDefOf.PositiveEvent);
        }
    }

    // the surgery. kills the pawn and drops their brain
    public class Recipe_ExtractBrain : Recipe_Surgery
    {
        // stacked pawns keep their mind in the stack, pull that instead
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            return base.AvailableOnNow(thing, part) && !BrainUtility.HasStack(thing as Pawn);
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            bool violation = IsViolationOnPawn(pawn, part, Faction.OfPlayer);
            if (billDoer != null)
            {
                if (CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
                    return;
                TaleRecorder.RecordTale(TaleDefOf.DidSurgery, billDoer, pawn);
            }
            Map map = pawn.MapHeld;
            IntVec3 pos = billDoer?.Position ?? pawn.PositionHeld;
            Thing brain = BrainUtility.MakeBrain(pawn);

            BodyPartRecord b = pawn.health.hediffSet.GetBrain();
            if (b != null)
                pawn.TakeDamage(new DamageInfo(DamageDefOf.SurgicalCut, 99999f, 999f, -1f, null, b));
            if (!pawn.Dead)
                pawn.Kill(null);

            GenPlace.TryPlaceThing(brain, pos, map, ThingPlaceMode.Near);
            ThoughtUtility.GiveThoughtsForPawnExecuted(pawn, billDoer, PawnExecutionKind.OrganHarvesting);
            if (violation)
                ReportViolation(pawn, billDoer, pawn.HomeFaction, -70);
        }
    }

    // pick a body for the brain, then a colonist carries it over (like the resurrector serum)
    public class CompTargetable_BrainHost : CompTargetable
    {
        protected override bool PlayerChoosesTarget => true;

        protected override TargetingParameters GetTargetingParameters()
        {
            return new TargetingParameters
            {
                canTargetPawns = true,
                canTargetCorpses = true,
                canTargetItems = true,
                canTargetBuildings = false,
                mapObjectTargetsMustBeAutoAttackable = false,
                validator = x => BrainUtility.CanHost(x.Thing, out _)
            };
        }

        public override IEnumerable<Thing> GetTargets(Thing targetChosenByPlayer = null)
        {
            yield return targetChosenByPlayer;
        }

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
        {
            if (!BrainUtility.CanHost(target.Thing, out string reason))
            {
                if (showMessages && reason != null)
                    Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.ValidateTarget(target, showMessages);
        }
    }

    public class CompTargetEffect_TransplantBrain : CompTargetEffect
    {
        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (!user.IsColonistPlayerControlled)
                return;
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("MGC_TransplantBrain"), target, parent);
            job.count = 1;
            job.playerForced = true;
            user.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    public class JobDriver_TransplantBrain : JobDriver
    {
        private Thing Host => job.GetTarget(TargetIndex.A).Thing;
        private Thing Brain => job.GetTarget(TargetIndex.B).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Host, job, 1, -1, null, errorOnFailed) && pawn.Reserve(Brain, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.B).FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.A);
            Toil wait = Toils_General.Wait(1500);
            wait.WithProgressBarToilDelay(TargetIndex.A);
            wait.FailOnDespawnedOrNull(TargetIndex.A);
            wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            yield return wait;
            yield return Toils_General.Do(() => BrainUtility.Transplant(pawn, Host, Brain));
        }
    }
}
