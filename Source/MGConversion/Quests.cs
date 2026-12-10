using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace MGConversion
{
    public class QuestNode_GetFactionOfDef : QuestNode
    {
        public List<FactionDef> factionDefs = new List<FactionDef>();
        [NoTranslate]
        public SlateRef<string> storeAs;
        [NoTranslate]
        public SlateRef<string> storeLeaderAs;
        public bool mustBeHostile;
        public bool mustNotBeHostile;
        public bool required;

        protected override bool TestRunInt(Slate slate)
        {
            return Store(slate) || !required;
        }

        protected override void RunInt()
        {
            Store(QuestGen.slate);
        }

        private bool Store(Slate slate)
        {
            Faction faction = Find.FactionManager.AllFactions
                .Where(f => factionDefs.Contains(f.def) && !f.IsPlayer && !f.defeated
                    && (!mustBeHostile || f.HostileTo(Faction.OfPlayer))
                    && (!mustNotBeHostile || !f.HostileTo(Faction.OfPlayer))
                    && (storeLeaderAs.GetValue(slate) == null || f.leader != null))
                .RandomElementWithFallback();
            if (faction == null)
                return false;
            slate.Set(storeAs.GetValue(slate), faction);
            if (storeLeaderAs.GetValue(slate) != null)
                slate.Set(storeLeaderAs.GetValue(slate), faction.leader);
            return true;
        }
    }

    // right click the quest pawn with a colonist to hear her out, then outSignal fires
    // with text + options it opens a conversation, each option sends its own signal
    public class HearOutOption : IExposable
    {
        [MustTranslate]
        public string label;
        [NoTranslate]
        public string outSignal;
        // optional: the colonist who did the talking gets this hediff (coven initiation)
        public HediffDef hearerHediff;
        // optional: option is greyed out if the talker is already this race
        public ThingDef notForRace;

        public void ExposeData()
        {
            Scribe_Values.Look(ref label, "label");
            Scribe_Values.Look(ref outSignal, "outSignal");
            Scribe_Defs.Look(ref hearerHediff, "hearerHediff");
            Scribe_Defs.Look(ref notForRace, "notForRace");
        }
    }

    public class QuestNode_HearOut : QuestNode
    {
        public SlateRef<Pawn> pawn;
        [NoTranslate]
        public SlateRef<string> outSignal;
        [MustTranslate]
        public string text;
        public List<HearOutOption> options = new List<HearOutOption>();

        protected override bool TestRunInt(Slate slate)
        {
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestPart_HearOut part = new QuestPart_HearOut();
            part.pawn = pawn.GetValue(slate);
            if (outSignal.GetValue(slate) != null)
                part.outSignal = QuestGenUtility.HardcodedSignalWithQuestID(outSignal.GetValue(slate));
            if (!text.NullOrEmpty())
                QuestGen.AddTextRequest("root", x => part.text = x, QuestGenUtility.MergeRules(null, text, "root"));
            foreach (HearOutOption o in options)
            {
                HearOutOption copy = new HearOutOption();
                copy.outSignal = QuestGenUtility.HardcodedSignalWithQuestID(o.outSignal);
                copy.hearerHediff = o.hearerHediff;
                copy.notForRace = o.notForRace;
                QuestGen.AddTextRequest("root", x => copy.label = x, QuestGenUtility.MergeRules(null, o.label, "root"));
                part.options.Add(copy);
            }
            QuestGen.quest.AddPart(part);
        }
    }

    public class QuestPart_HearOut : QuestPart
    {
        public Pawn pawn;
        public string outSignal;
        public string text;
        public List<HearOutOption> options = new List<HearOutOption>();
        public bool heard;

        public bool CanHear => !heard && quest.State == QuestState.Ongoing && pawn != null && pawn.Spawned && !pawn.Downed && !pawn.HostileTo(Faction.OfPlayer);

        public void Heard(Pawn hearer = null)
        {
            if (!CanHear)
                return;
            if (options.NullOrEmpty())
            {
                heard = true;
                Find.SignalManager.SendSignal(new Signal(outSignal));
                return;
            }
            DiaNode node = new DiaNode(text);
            foreach (HearOutOption o in options)
            {
                string signal = o.outSignal;
                HediffDef hediff = o.hearerHediff;
                DiaOption option = new DiaOption(o.label);
                option.resolveTree = true;
                if (hediff != null && hearer != null && ((o.notForRace != null && hearer.def == o.notForRace) || hearer.health.hediffSet.HasHediff(hediff)))
                    option.Disable("MGC_AlreadyHasIt".Translate(hearer.LabelShort));
                option.action = delegate
                {
                    if (!CanHear)
                        return;
                    heard = true;
                    if (hediff != null && hearer != null && !hearer.Dead)
                        hearer.health.AddHediff(hediff);
                    Find.SignalManager.SendSignal(new Signal(signal));
                    if (outSignal != null)
                        Find.SignalManager.SendSignal(new Signal(outSignal));
                };
                node.options.Add(option);
            }
            Find.WindowStack.Add(new Dialog_NodeTree(node, true, false, pawn.LabelShortCap));
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (pawn != null)
                    yield return pawn;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref outSignal, "outSignal");
            Scribe_Values.Look(ref text, "text");
            Scribe_Collections.Look(ref options, "options", LookMode.Deep);
            Scribe_Values.Look(ref heard, "heard");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && options == null)
                options = new List<HearOutOption>();
        }

        public static QuestPart_HearOut For(Pawn p)
        {
            return Find.QuestManager.QuestsListForReading
                .SelectMany(q => q.PartsListForReading)
                .OfType<QuestPart_HearOut>()
                .FirstOrDefault(x => x.pawn == p && x.CanHear);
        }
    }

    public class FloatMenuOptionProvider_HearOut : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            if (QuestPart_HearOut.For(clickedPawn) == null)
                return null;
            Pawn talker = context.FirstSelectedPawn;
            string label = "MGC_HearOut".Translate(clickedPawn.LabelShort);
            if (!talker.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, delegate
            {
                talker.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("MGC_HearOut"), clickedPawn), JobTag.Misc);
            }), talker, clickedPawn);
        }
    }

    public class JobDriver_HearOut : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil talk = Toils_General.Wait(300, TargetIndex.A);
            talk.WithProgressBarToilDelay(TargetIndex.A);
            yield return talk;
            yield return Toils_General.Do(delegate
            {
                QuestPart_HearOut.For(job.GetTarget(TargetIndex.A).Pawn)?.Heard(pawn);
            });
        }
    }

    public class QuestNode_GetColonistWithGene : QuestNode
    {
        public List<GeneDef> genes = new List<GeneDef>();
        [NoTranslate]
        public SlateRef<string> storeAs;

        protected override bool TestRunInt(Slate slate)
        {
            return Store(slate);
        }

        protected override void RunInt()
        {
            Store(QuestGen.slate);
        }

        private bool Store(Slate slate)
        {
            Map map = slate.Get<Map>("map");
            if (map == null)
                return false;
            Pawn found = map.mapPawns.FreeColonistsSpawned
                .Where(p => p.genes != null && genes.Any(g => p.genes.HasActiveGene(g)))
                .RandomElementWithFallback();
            if (found == null)
                return false;
            slate.Set(storeAs.GetValue(slate), found);
            return true;
        }
    }

    public class QuestNode_Banish : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignal;
        public SlateRef<Pawn> pawn;

        protected override bool TestRunInt(Slate slate)
        {
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestPart_Banish part = new QuestPart_Banish();
            part.pawn = pawn.GetValue(slate);
            part.inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)) ?? slate.Get<string>("inSignal");
            QuestGen.quest.AddPart(part);
        }
    }

    public class QuestPart_Banish : QuestPart
    {
        public Pawn pawn;
        public string inSignal;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == inSignal && pawn != null && !pawn.Dead && pawn.Faction == Faction.OfPlayer)
                PawnBanishUtility.Banish(pawn, true);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref inSignal, "inSignal");
        }
    }
}
