using Comfort.Common;
using EFT;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Drives the throw manually for enhanced (force-equipped) grenades.
    ///
    /// Why: equipping via direct SetInHands bypasses EFT's input pipeline, so the
    /// game's own LMB/RMB → grenade fire routing never engages (the grenade just
    /// sits there, unthrowable). The workaround is to poll the mouse
    /// and call the controller's throw methods.
    ///
    /// Flow (auto-pin model): the grenade is pinned & held overhead (visual set by
    /// AutoPinPatch) while the operation stays in the selectable ready state.
    ///   LMB → PullRingForHighThrow → (ready) → HighThrow   (overhead)
    ///   RMB → PullRingForLowThrow  → (ready) → LowThrow    (underhand)
    /// </summary>
    public static class GrenadeThrowDriver
    {
        private enum Phase { Idle, PinningHigh, PinningLow }
        private static Phase _phase = Phase.Idle;
        private static float _phaseSince;
        private static Player.GrenadeHandsController _ctrl;   // controller instance last seen

        internal static string PhaseName => _phase.ToString();
        internal static bool Pinning => _phase != Phase.Idle;
        internal static float PhaseSince => _phaseSince;

        private static void SetPhase(Phase p)
        {
            _phase = p;
            _phaseSince = Time.unscaledTime;
        }
        private static bool _prevLmb, _prevRmb;
        private static float _lowPinTime;   // when the underhand re-pin started

        /// <summary>Read-only mirror: the controller's operation is Idling (ready; set up by AutoPinPatch).</summary>
        public static bool ReadyToThrow =>
            _ctrl != null && GrenadeInputManager.EnhancedArmed && _ctrl.CurrentOperation is Player.GrenadeHandsController.Idling;
        /// <summary>Set by AutoPinPatch (QuickThrow / Hybrid-held) to auto-fire an overhead throw at ready.</summary>
        public static bool AutoThrowPending;
        public static string Status = "—";

        public static void Tick()
        {
            bool lmb = Input.GetMouseButton(0);
            bool rmb = Input.GetMouseButton(1);
            bool lmbDown = lmb && !_prevLmb;
            bool rmbDown = rmb && !_prevRmb;
            _prevLmb = lmb;
            _prevRmb = rmb;

            var player = Singleton<GameWorld>.Instance?.MainPlayer;
            var ctrl = player?.HandsController as Player.GrenadeHandsController;

            if (ctrl == null || !GrenadeInputManager.EnhancedArmed)
            {
                SetPhase(Phase.Idle);
                _ctrl = null;
                AutoThrowPending = false;
                Status = "—";
                GrenadeCook.Reset();
                return;
            }

            var op = ctrl.CurrentOperation;
            bool idling = op is Player.GrenadeHandsController.Idling;
            bool invOpen = ctrl.IsInventoryOpen();

            // A different controller instance: drop everything latched from the previous one.
            if (!ReferenceEquals(ctrl, _ctrl))
            {
                _ctrl = ctrl;
                SetPhase(Phase.Idle);
                if (!idling) AutoThrowPending = false;   // keep a flag AutoPinPatch just set at Idling.Start
                GrenadeCook.Reset();
            }

            // Over-cook detonation check (runs whenever a grenade is out + cooking).
            GrenadeCook.Tick(ctrl);

            // Finish an in-progress throw: once the pin is pulled (ready), throw.
            if (_phase == Phase.PinningHigh)
            {
                if (ctrl.WaitingForHighThrow && !invOpen)
                {
                    ctrl.HighThrow();
                    SetPhase(Phase.Idle); Status = "threw high"; Diagnostics.Verbose("Manual HighThrow.");
                }
                else if (idling)
                {
                    // Put back (Tab etc.): the operation returned to Idling, no throw state will come.
                    SetPhase(Phase.Idle); Status = "ready"; Diagnostics.Verbose("PinningHigh: operation back to Idling, reset.");
                }
                return;
            }
            if (_phase == Phase.PinningLow)
            {
                // Re-assert the fast re-pin speed EVERY frame. Setting it once at
                // LowThrowOperation.Start raced with something that reset Animator.speed mid-clip
                // (~20% of throws the pull-pin portion played at 1×). Enforcing it each
                // frame until the throw fires guarantees the whole re-pin+pull is fast.
                var lowAnim = ctrl.FirearmsAnimator?.Animator;
                if (lowAnim != null) lowAnim.speed = GrenadeTuning.UnderhandRepinSpeed;

                // Let the fast re-pin play for the configured hold window before throwing —
                // otherwise LowThrow fires the same frame and the re-pin only shows a frame.
                bool repinDone = Time.unscaledTime - _lowPinTime >= GrenadeTuning.UnderhandRepinHold;
                if (repinDone && ctrl.WaitingForLowThrow && !invOpen)
                {
                    ctrl.LowThrow(); SetPhase(Phase.Idle); Status = "threw low"; Diagnostics.Verbose("Manual LowThrow.");
                }
                else if (idling)
                {
                    SetPhase(Phase.Idle); Status = "ready"; Diagnostics.Verbose("PinningLow: operation back to Idling, reset.");
                }
                return;
            }

            if (!idling)
            {
                // The game's own input pulled the ring: it owns that throw, we issue no calls.
                Status = op is Player.GrenadeHandsController.HighThrowOperation ? "vanilla throw" : "deploying";
                return;
            }

            // Inventory open: a ring pulled now can never leave the Hands layer's inventory loop.
            if (invOpen)
            {
                AutoThrowPending = false;
                Status = "inventory open";
                return;
            }

            // QuickThrow / Hybrid-held: auto overhead-throw the moment we're ready.
            if (AutoThrowPending)
            {
                AutoThrowPending = false;
                ctrl.PullRingForHighThrow();
                SetPhase(Phase.PinningHigh);
                Status = "auto-throw";
                Diagnostics.Verbose("Auto-throw → PullRingForHighThrow.");
                return;
            }

            Status = GrenadeCook.Cooking ? $"cooking {GrenadeCook.Elapsed:F1}s" : "ready";

            bool interactiveMode = Plugin.Cfg.Mode.Value != ThrowMode.QuickThrow;

            // Cook button (Normal/Hybrid only) — press once to start cooking; throw still via LMB/RMB.
            // No-pin grenades (RDG paper-strip etc.) can't be cooked — they have no pin to hold/reinsert.
            if (interactiveMode && Plugin.Cfg.CookingEnabled.Value && !GrenadeAnim.NoPin(ctrl)
                && CookButtonPressed() && !GrenadeCook.Cooking)
            {
                GrenadeCook.Start(ctrl);
                return;
            }

            if (lmbDown)
            {
                ctrl.PullRingForHighThrow();
                SetPhase(Phase.PinningHigh);
                Status = "pinning high";
                Diagnostics.Verbose("LMB → PullRingForHighThrow.");
            }
            else if (rmbDown && interactiveMode && Plugin.Cfg.EnhancedUnderhandThrow.Value)
            {
                if (GrenadeAnim.NoPin(ctrl))
                {
                    // Paper-strip grenade (RDG etc.): no pin to reinsert, so the underhand re-pin
                    // is impossible. Fall back to a normal overhand throw so RMB still throws.
                    ctrl.PullRingForHighThrow();
                    SetPhase(Phase.PinningHigh);
                    Status = "no-pin → high";
                    Diagnostics.Verbose("RMB on no-pin grenade → overhand (re-pin disabled).");
                }
                else
                {
                    ctrl.PullRingForLowThrow();
                    SetPhase(Phase.PinningLow);
                    _lowPinTime = Time.unscaledTime;
                    Status = "pinning low";
                    Diagnostics.Verbose("RMB → PullRingForLowThrow.");
                }
            }
        }

        /// <summary>
        /// Cook-button edge. With "Cook On Any Key Combo" on, we use a raw key-down on the
        /// main key so it fires even while other keys are held (cooking while walking).
        /// Off = strict KeyboardShortcut (must be pressed alone).
        /// </summary>
        private static bool CookButtonPressed()
        {
            var sc = Plugin.Cfg.CookButton.Value;
            if (sc.MainKey != KeyCode.None)
                return Input.GetKeyDown(sc.MainKey);
            return sc.IsDown();
        }
    }
}
