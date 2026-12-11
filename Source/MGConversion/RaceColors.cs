using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    // vanilla wipes skin/hair colour when hair or skin genes get added after the race, this puts the race colours back
    [HarmonyPatch(typeof(Pawn_GeneTracker), "Notify_GenesChanged")]
    public static class Patch_KeepRaceColors
    {
        static void Postfix(Pawn_GeneTracker __instance)
        {
            Pawn p = __instance.pawn;
            if (p?.story == null || p.health?.hediffSet == null)
                return;
            BigAndSmall.CompProperties_Race race = null;
            foreach (Hediff h in p.health.hediffSet.hediffs)
            {
                if (h is HediffWithComps hw && hw.comps != null)
                {
                    race = hw.comps.Select(c => c.props).OfType<BigAndSmall.CompProperties_Race>().FirstOrDefault();
                    if (race != null)
                        break;
                }
            }
            if (race == null)
                return;
            BigAndSmall.BSCache cache = BigAndSmall.FastAcccess.GetCache(p);

            List<Color> hair = race.HairColorOverride;
            if (hair != null && hair.Count > 0 && !hair.Contains(p.story.HairColor))
                p.story.HairColor = Keep(hair, cache?.overridenHairColor);

            if (race.skinIsHairColor)
                p.story.skinColorOverride = p.story.HairColor;
            else
            {
                List<Color> skin = race.SkinColorOverride;
                if (skin != null && skin.Count > 0 && !(p.story.skinColorOverride is Color cur && skin.Contains(cur)))
                    p.story.skinColorOverride = Keep(skin, cache?.overridenSkinColor);
            }
        }

        // b&s never picks the last one so we dont either
        static Color Keep(List<Color> list, Color? had)
        {
            if (had is Color c && list.Contains(c))
                return c;
            return list.Count <= 1 ? list[0] : list[Rand.Range(0, list.Count - 1)];
        }
    }
}
