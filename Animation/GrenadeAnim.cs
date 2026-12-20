using EFT;
using HarmonyLib;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Animation-speed plumbing for the grenade-handling phases.
    ///
    /// Lever choice:
    ///   - Deploy uses EFT's own `animationSpeed` param (propagates to both the
    ///     FirearmsAnimator and BodyAnimatorCommon; EFT manages/resets it).
    ///   - Pin-pull / throw / holster have NO native speed param, so we set
    ///     `FirearmsAnimator.Animator.speed` directly. We scale ONLY the weapon
    ///     animator (the first-person-visible grenade viewmodel), NOT the body
    ///     animator — because in our freeze-at-ready model the player can stand
    ///     and move while holding the pulled grenade, and scaling the body
    ///     animator would speed up their whole body during that wait.
    ///
    /// The weapon animator is per-grenade and pooled, so we reset its speed to 1
    /// at deploy to clear any leftover from a previous (pooled) grenade. No
    /// completion polling or restore loop needed.
    /// </summary>
    public static class GrenadeAnim
    {
        public static string LastPhase = "—";

        /// <summary>Resolve the parent controller from an inner operation instance (Gparam_0).</summary>
        public static Player.GrenadeHandsController GetController(object opInstance)
        {
            if (opInstance == null) return null;
            return Traverse.Create(opInstance).Field("Controller") /* 4.0 Gparam_0; GrenadeOperation<T>.Controller */.GetValue<Player.GrenadeHandsController>();
        }

        /// <summary>
        /// True for grenades with no pin to reinsert — paper-strip / friction-igniter smoke
        /// grenades (RDG etc.). EFT marks these <c>CanBeHiddenDuringThrow = false</c> (you can't
        /// put them away once the strip is pulled), and vanilla itself gates "put grenade back"
        /// on that flag. For these we must NOT cook or do the underhand re-pin — both reinsert the
        /// pin, which the grenade physically can't do, and it breaks the handling.
        /// </summary>
        public static bool NoPin(Player.GrenadeHandsController ctrl)
        {
            try { return ctrl?.Item != null && !ctrl.Item.CanBeHiddenDuringThrow; }
            catch { return false; }
        }

        /// <summary>True only for the local player's grenade controller (skip bots).</summary>
        public static bool IsLocal(Player.BaseGrenadeHandsController controller)
        {
            var player = Traverse.Create(controller).Field("_player").GetValue<Player>();
            return player != null && player.IsYourPlayer;
        }

        /// <summary>
        /// The underlying UnityEngine.Animator, or null. EFT's IAnimator has two
        /// implementations: the real-Animator wrapper (GClass1446 / "AnimatorWrapper",
        /// which exposes an `Animator` property + `Animator_0` field) and the managed
        /// FastAnimatorProcessorClass (no real Animator). Only the former supports
        /// CrossFade. Reflected by member name so it survives obfuscated-name churn.
        /// </summary>
        public static Animator GetUnityAnimator(Player.BaseGrenadeHandsController controller)
        {
            var anim = controller?.FirearmsAnimator?.Animator;
            if (anim == null) return null;
            try
            {
                var t = Traverse.Create(anim);
                var ua = t.Property("Animator").GetValue<Animator>();
                if (ua == null) ua = t.Field("Animator_0").GetValue<Animator>();
                return ua;
            }
            catch { return null; }
        }

        /// <summary>Reset the (pooled) weapon animator to baseline speed. Called at deploy.</summary>
        public static void ResetWeaponSpeed(Player.BaseGrenadeHandsController controller)
        {
            var anim = controller?.FirearmsAnimator?.Animator;
            if (anim != null) anim.speed = 1f;
        }

        /// <summary>Scale the weapon animator for a phase. Logs the applied multiplier.</summary>
        public static void ApplyWeaponSpeed(Player.BaseGrenadeHandsController controller, AnimPart part)
        {
            var anim = controller?.FirearmsAnimator?.Animator;
            if (anim == null) return;

            float mult = Plugin.Cfg.Speed(part);
            anim.speed = mult;
            LastPhase = $"{part} ×{mult:F2}";
            Diagnostics.Verbose($"Anim speed: {LastPhase} ({(GrenadeInputManager.EnhancedArmed ? "enhanced" : "vanilla")}).");
        }
    }
}
