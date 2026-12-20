using EFT.Animations;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    /// <summary>
    /// Applies the cook twitch additively to the weapon root, mirroring FPTweak's strategy:
    /// postfix PWA.CalculateCameraPosition (which runs right after EFT recomputes WeaponRootAnim
    /// each frame) and ADD our offset. Additive position offsets commute, so it doesn't matter
    /// whether this postfix runs before or after FPTweak's — they sum cleanly.
    ///
    /// Gated to the exact PWA instance cached at cook time, so only the local player's grenade
    /// twitches (observed Fika players have their own PWA).
    /// </summary>
    [HarmonyPatch(typeof(ProceduralWeaponAnimation), "CalculateCameraPosition")]
    internal static class CookTwitchPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ProceduralWeaponAnimation __instance)
        {
            if (!CookTwitch.Active || __instance == null || __instance != CookTwitch.Pwa) return;

            var hc = __instance.HandsContainer;
            var wra = hc != null ? hc.WeaponRootAnim : null;
            if (wra == null) return;

            wra.localPosition += CookTwitch.PosOffset;
            wra.localRotation *= CookTwitch.RotOffset;
        }
    }
}
