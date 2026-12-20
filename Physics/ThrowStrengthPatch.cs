using EFT;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    /// <summary>
    /// Throw strength: scales the local player's throw force in BaseGrenadeHandsController.ThrowGrenadeInner (4.0
    /// method_9), the single call every overhand and underhand throw goes through. Bots and other players throw as in
    /// the game.
    /// </summary>
    [HarmonyPatch(typeof(Player.BaseGrenadeHandsController), "ThrowGrenadeInner")]
    public static class ThrowStrengthPatch
    {
        [HarmonyPrefix]
        public static void Prefix(Player ____player, bool lowThrow, float timeSinceSafetyLevelRemoved, ref float forcePower)
        {
            if (____player == null || !____player.IsYourPlayer) return;
            float multiplier = Plugin.Cfg.ThrowForceMult.Value;
            if (multiplier != 1f) forcePower *= multiplier;
            Diagnostics.Verbose($"Throw ({(lowThrow ? "low" : "high")}): force {forcePower:F2}, fuse elapsed {timeSinceSafetyLevelRemoved:F2} s.");
        }
    }
}
