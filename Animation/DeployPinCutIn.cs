using Comfort.Common;
using EFT;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Deploy→Pull-Pin cut-in. ONE crossfade: from a point near the end of the pull-out
    /// (Deploy End Point) straight into the pin-pull at a chosen start offset (Pull-Pin
    /// Start Point). This skips the brief ready-idle AND the pin-pull's "hands reach onto
    /// the grenade" intro, in a single smooth transition
    /// (Animator.CrossFade(targetHash, blend, layer, normalizedOffset)).
    ///
    /// Why fire it DURING the pull-out (not after ready): the blend source is then the
    /// pull-out pose, so the ready-idle never gets a rendered frame (that was the
    /// one-frame-of-idle glitch) and the hand is still moving. The draw cannot get stuck by
    /// this: once a state is blended away, the game fires all of its remaining animation
    /// events at once, the one that completes the draw included.
    ///
    /// State hashes are the grenade Hands-layer states, read from the animator in raid
    /// (shared across grenade types — same controller, different clips). If they
    /// ever drift, CrossFade simply no-ops and the grenade plays vanilla — safe.
    /// </summary>
    public static class DeployPinCutIn
    {
        private const int HandsLayer = 1;

        // Animator state hashes of the last pull-out clip and the pin-pull clip.
        private const int DeployLastHash = -965243548;
        private const int PinPullHash    = 220670101;

        private static bool _done;
        private static Player.GrenadeHandsController _ctrl;

        /// <summary>True once the cut-in fired for the current controller instance.</summary>
        internal static bool Fired => _done;

        public static void Tick()
        {
            if (Plugin.Cfg == null) { _done = false; _ctrl = null; return; }
            if (!GrenadeInputManager.EnhancedArmed) { _done = false; _ctrl = null; return; }

            var player = Singleton<GameWorld>.Instance?.MainPlayer;
            var ctrl = player?.HandsController as Player.GrenadeHandsController;
            var anim = ctrl?.FirearmsAnimator?.Animator;
            if (anim == null) { _done = false; _ctrl = null; return; }
            if (!ReferenceEquals(ctrl, _ctrl)) { _ctrl = ctrl; _done = false; }

            // No-pin grenades (RDG): the cut-in crossfades into the pin-pull = the strip-pull, which
            // pre-activates the grenade with no held pose to land in → loops. Skip it for these.
            if (GrenadeAnim.NoPin(ctrl)) { _done = false; return; }

            // Once per controller instance, near the end of the pull-out and before the grenade is ready.
            if (_done) return;
            if (ctrl.CurrentOperation is Player.GrenadeHandsController.Idling) return;

            var info = anim.GetCurrentAnimatorStateInfo(HandsLayer);
            if (info.fullPathHash != DeployLastHash) return;
            if (info.normalizedTime < GrenadeTuning.DeployEndPoint) return;
            if (ctrl.IsInventoryOpen()) { _done = true; Diagnostics.Verbose("Pin cut-in skipped: inventory open."); return; }

            float start = GrenadeTuning.PinPullStartPoint;
            float blend = GrenadeTuning.CutInBlend;
            var unity = GrenadeAnim.GetUnityAnimator(ctrl);
            if (unity != null && blend > 0f)
            {
                unity.CrossFade(PinPullHash, blend, HandsLayer, start);
                Diagnostics.Verbose($"Deploy→pin cut-in: crossfade pull-out (t={info.normalizedTime:F2}) → pin-pull@{start:F2}, blend {blend:F2}.");
            }
            else
            {
                anim.Play(PinPullHash, HandsLayer, start);
                Diagnostics.Verbose($"Deploy→pin cut-in: snap pull-out (t={info.normalizedTime:F2}) → pin-pull@{start:F2}.");
            }
            _done = true;
        }
    }
}
