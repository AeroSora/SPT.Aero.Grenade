using EFT;
using HarmonyLib;
using UnityEngine;

namespace Aero.Grenade.Patches
{
    /// <summary>
    /// Global fuse-time multiplier on EFT.InventoryLogic.ThrowWeap.GetExplDelay (the template
    /// ExplDelay). Affects the real fuse, the cook countdown, and the inventory stat.
    /// </summary>
    [HarmonyPatch(typeof(EFT.InventoryLogic.ThrowWeap), nameof(EFT.InventoryLogic.ThrowWeap.GetExplDelay), MethodType.Getter)]
    public static class FuseTimePatch
    {
        [HarmonyPostfix]
        public static void Postfix(ref float __result)
        {
            float mult = Plugin.Cfg.FuseTimeMult.Value;
            if (mult != 1f)
                __result *= mult;
        }
    }
}
