using System;
using EFT;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    using Ctrl  = Player.GrenadeHandsController;

    /// <summary>
    /// Deploy (pull-out) speed. Prefix the grenade controller's Spawn — EFT's own
    /// `animationSpeed` param scales the draw and propagates to both animators.
    /// Also resets the (pooled) weapon animator's speed to baseline so leftover
    /// scaling from a previous grenade doesn't bleed into this deploy.
    /// </summary>
    [HarmonyPatch(typeof(Ctrl), nameof(Ctrl.Spawn), new[] { typeof(float), typeof(Action) })]
    public static class DeploySpeedPatch
    {
        [HarmonyPrefix]
        public static void Prefix(Ctrl __instance, ref float animationSpeed)
        {
            if (!GrenadeAnim.IsLocal(__instance)) return;

            GrenadeAnim.ResetWeaponSpeed(__instance);

            float mult = Plugin.Cfg.Speed(AnimPart.Deploy);
            animationSpeed *= mult;
            GrenadeAnim.LastPhase = $"Deploy ×{mult:F2}";
            Diagnostics.Verbose($"Deploy animationSpeed ×{mult:F2} ({(GrenadeInputManager.EnhancedArmed ? "enhanced" : "vanilla")}).");
        }
    }

    /// <summary>
    /// Pin-pull speed (covers both high and low — LowThrowOperation inherits HighThrowOperation.Start).
    /// Low (LowThrowOperation) is the underhand re-pin after switching off the auto-held
    /// overhead pose — make that near-instant via its own speed.
    /// </summary>
    [HarmonyPatch(typeof(Ctrl.HighThrowOperation), "Start", new Type[0])]
    public static class PinPullSpeedPatch
    {
        [HarmonyPostfix]
        public static void Postfix(object __instance)
        {
            var controller = GrenadeAnim.GetController(__instance);
            if (controller == null || !GrenadeAnim.IsLocal(controller)) return;

            // LowThrowOperation : HighThrowOperation, so check the low subclass first.
            var part = (__instance is Ctrl.LowThrowOperation) ? AnimPart.UnderhandRepin : AnimPart.PinPull;
            GrenadeAnim.ApplyWeaponSpeed(controller, part);
        }
    }

    /// <summary>High (overhead) throw speed. LowThrowOperation overrides HighThrow to a no-op, so this fires only for high.</summary>
    [HarmonyPatch(typeof(Ctrl.HighThrowOperation), nameof(Ctrl.HighThrowOperation.HighThrow))]
    public static class HighThrowSpeedPatch
    {
        [HarmonyPostfix]
        public static void Postfix(object __instance)
        {
            var controller = GrenadeAnim.GetController(__instance);
            if (controller == null || !GrenadeAnim.IsLocal(controller)) return;
            GrenadeAnim.ApplyWeaponSpeed(controller, AnimPart.HighThrow);
        }
    }

    /// <summary>Low (underhand) throw speed.</summary>
    [HarmonyPatch(typeof(Ctrl.LowThrowOperation), nameof(Ctrl.LowThrowOperation.LowThrow))]
    public static class LowThrowSpeedPatch
    {
        [HarmonyPostfix]
        public static void Postfix(object __instance)
        {
            var controller = GrenadeAnim.GetController(__instance);
            if (controller == null || !GrenadeAnim.IsLocal(controller)) return;
            GrenadeAnim.ApplyWeaponSpeed(controller, AnimPart.LowThrow);
        }
    }

    /// <summary>Holster (put-away) speed. Remove.Start(Action) is the hide-grenade operation.</summary>
    [HarmonyPatch(typeof(Ctrl.Remove), "Start", new[] { typeof(Action) })]
    public static class HolsterSpeedPatch
    {
        [HarmonyPostfix]
        public static void Postfix(object __instance)
        {
            var controller = GrenadeAnim.GetController(__instance);
            if (controller == null || !GrenadeAnim.IsLocal(controller)) return;
            GrenadeAnim.ApplyWeaponSpeed(controller, AnimPart.Holster);
        }
    }
}
