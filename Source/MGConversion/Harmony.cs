using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MGConversion
{
    [StaticConstructorOnStartup]
    public static class MGC_Harmony
    {
        static MGC_Harmony()
        {
            new Harmony("ameworm.MGConversion").PatchAll();
        }
    }
}
