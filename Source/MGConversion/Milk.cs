using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace MGConversion
{
    // makes cow girl milk act like vanilla milk everywhere, other mods included.
    // copies milks stats over, then goes through every def and anywhere milk is allowed, cow girl milk is too
    [StaticConstructorOnStartup]
    public static class MilkCompat
    {
        static ThingDef milk;
        static ThingDef ours;
        static readonly HashSet<object> seen = new HashSet<object>(new RefEq());

        static MilkCompat()
        {
            milk = DefDatabase<ThingDef>.GetNamedSilentFail("Milk");
            ours = DefDatabase<ThingDef>.GetNamedSilentFail("MGC_CowgirlMilk");
            if (milk == null || ours == null)
                return;
            CopyFromMilk();
            foreach (Def d in AllDefs())
            {
                // categories are caches, cow girl milk is already in the same one as milk
                if (d != milk && d != ours && !(d is ThingCategoryDef))
                    Walk(d, 0);
            }
            seen.Clear();
        }

        static void CopyFromMilk()
        {
            ours.statBases = milk.statBases?.Select(s => new StatModifier { stat = s.stat, value = s.value }).ToList();
            if (milk.comps != null)
                ours.comps = new List<CompProperties>(milk.comps);
            if (milk.tradeTags != null)
                ours.tradeTags = new List<string>(milk.tradeTags);
            // same food settings, except its not an animal product
            if (milk.ingestible != null && ours.ingestible != null)
            {
                FoodTypeFlags type = ours.ingestible.foodType;
                foreach (FieldInfo f in typeof(IngestibleProperties).GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (f.Name != "parent" && !f.IsInitOnly)
                        f.SetValue(ours.ingestible, f.GetValue(milk.ingestible));
                }
                ours.ingestible.foodType = (milk.ingestible.foodType & ~FoodTypeFlags.AnimalProduct) | type;
            }
        }

        static IEnumerable<Def> AllDefs()
        {
            foreach (System.Type t in GenDefDatabase.AllDefTypesWithDatabases())
            {
                foreach (Def d in GenDefDatabase.GetAllDefsInDatabaseForDef(t))
                    yield return d;
            }
        }

        static void Walk(object o, int depth)
        {
            if (o == null || depth > 6 || (depth > 0 && o is Def) || !seen.Add(o))
                return;
            if (o is ThingFilter filter)
            {
                if (filter.Allows(milk) && !filter.Allows(ours))
                    filter.SetAllow(ours, true);
                return;
            }
            if (o is List<ThingDef> defs)
            {
                if (defs.Contains(milk) && !defs.Contains(ours))
                    defs.Add(ours);
                return;
            }
            if (o is IList list)
            {
                foreach (object x in list)
                    Walk(x, depth + 1);
                return;
            }
            System.Type type = o.GetType();
            if (o is string || type.IsPrimitive || type.IsEnum || o is IDictionary || o is System.Delegate || (type.Namespace != null && type.Namespace.StartsWith("UnityEngine")))
                return;
            foreach (FieldInfo f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (f.FieldType.IsValueType || f.FieldType == typeof(string))
                    continue;
                object v;
                try { v = f.GetValue(o); }
                catch { continue; }
                Walk(v, depth + 1);
            }
        }

        class RefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }
    }
}
