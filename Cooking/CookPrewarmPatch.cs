using EFT;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    /// <summary>
    /// Injects the cook time into the thrown grenade's fuse. `vmethod_1`'s first
    /// arg is `timeSinceSafetyLevelRemoved`, which flows to GrenadeFactory.Create
    /// as the prewarm (pre-elapsed fuse). Vanilla passes 0; while cooking we replace
    /// it with the elapsed cook time, so the grenade explodes (fuse − cooked) later.
    /// </summary>
    [HarmonyPatch(typeof(Player.BaseGrenadeHandsController), "Throw")] // 4.0 vmethod_1
    public static class CookPrewarmPatch
    {
        [HarmonyPrefix]
        public static void Prefix(Player.BaseGrenadeHandsController __instance, ref float timeSinceSafetyLevelRemoved)
        {
            if (!GrenadeCook.Cooking) return;
            if (!GrenadeAnim.IsLocal(__instance)) return;

            timeSinceSafetyLevelRemoved = GrenadeCook.Elapsed;
            Diagnostics.Verbose($"Cook prewarm injected: {timeSinceSafetyLevelRemoved:F2}s.");

            // Fika headless: the local prewarm above only touches the (non-authoritative) client
            // grenade. Send the cook time to the host so its authoritative grenade gets it too.
            // SendCook is set by Aero.Grenade.Fika.dll and is null without Fika.
            FikaCompat.SendCook?.Invoke(__instance, GrenadeCook.Elapsed);

            GrenadeCook.Reset();
        }
    }
}
