using EFT;
using EFT.Animations;
using EFT.Communications;
using HarmonyLib;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Cooking: press the Cook button while holding a ready enhanced grenade to
    /// start the fuse early. The fuse can't actually tick in-hand (EFT only starts
    /// it when the grenade spawns), so we run a logical timer and inject the elapsed
    /// time as the grenade's prewarm at throw (CookPrewarmPatch on vmethod_1) — the
    /// grenade then explodes (fuse − cooked) after it leaves the hand.
    ///
    /// Over-cook past the fuse → force a throw so it detonates effectively in-hand.
    /// </summary>
    public static class GrenadeCook
    {
        public static bool Cooking { get; private set; }
        private static float _startTime;
        private static int _lastCountdown = -1;
        private static bool _detonating;   // guards the over-cook throw so it fires once, not every frame

        public static float Elapsed => Cooking ? Time.unscaledTime - _startTime : 0f;

        public static void Start(Player.GrenadeHandsController ctrl)
        {
            if (Cooking || !Plugin.Cfg.CookingEnabled.Value) return;
            if (GrenadeAnim.NoPin(ctrl))   // paper-strip/friction grenade (RDG) — can't cook
            {
                Diagnostics.Verbose("Cook skipped — no-pin grenade (can't reinsert/hold a strip igniter).");
                return;
            }
            Cooking = true;
            _startTime = Time.unscaledTime;
            _lastCountdown = -1;
            Diagnostics.Verbose($"Cooking started. Fuse (GetExplDelay) = {SafeFuse(ctrl):F3}s.");
            CookCue.Play(ctrl);
            CookTwitch.Trigger(GetPwa(ctrl));
            if (Plugin.Cfg.Indicator.Value == CookIndicator.Text) Notify("Grenade cooked", Color.white);
        }

        public static void Reset() { Cooking = false; _lastCountdown = -1; _detonating = false; CookFlash.Reset(); }

        /// <summary>Per-frame while a grenade is out: fuse countdown notifier + over-cook detonation.</summary>
        public static void Tick(Player.GrenadeHandsController ctrl)
        {
            if (!Cooking) return;
            if (ctrl == null) { Reset(); return; }

            float fuse = SafeFuse(ctrl);
            if (fuse <= 0f) return;

            float remaining = fuse - Elapsed;

            // Countdown notifications, counting from the grenade's actual fuse down to 1
            // (e.g. M67 5s → "5..4..3..2..1.."). ceil(remaining) fires "N..." exactly when
            // remaining crosses N going down, so each number = that many seconds to detonation.
            // Top is floored to the fuse so a fractional fuse (F1 3.5s) shows 3,2,1 with the
            // 0.5s as a natural lead-in (not a misleading "4").
            int top = Mathf.FloorToInt(fuse);
            int c = Mathf.CeilToInt(remaining);
            if (c != _lastCountdown)
            {
                if (c >= 1 && c <= top)
                {
                    if (Plugin.Cfg.Indicator.Value == CookIndicator.Text)
                    {
                        Color col = (remaining <= fuse * 0.5f) ? Color.red : Color.white;
                        Notify($"{c}...", col);
                    }
                    // Timer flash mode = one flash per countdown second.
                    if (Plugin.Cfg.Indicator.Value == CookIndicator.Flash)
                        CookFlash.Flash();
                }
                _lastCountdown = c;
            }

            if (Plugin.Cfg.OverCookDetonates.Value && remaining <= 0f && !_detonating)
            {
                // ForceDetonate may not throw on this exact frame (mid pin-pull transition);
                // only latch + log once it actually fires, otherwise retry next frame.
                if (ForceDetonate(ctrl))
                {
                    _detonating = true;
                    Diagnostics.Verbose($"Over-cook (fuse {fuse:F2}s elapsed) — detonating.");
                }
            }
        }

        private static void Notify(string msg, Color color)
        {
            try
            {
                EFT.Communications.NotificationManager.DisplayMessageNotification(
                    msg, ENotificationDurationType.Default, ENotificationIconType.Alert, color);
            }
            catch (System.Exception e) { Diagnostics.Verbose($"Notify failed: {e.Message}"); }
        }

        /// <summary>Drive a throw so the (over-)cooked grenade detonates in hand. Returns true
        /// once it actually fires a throw. Works from any state without wrong-state no-ops.</summary>
        private static bool ForceDetonate(Player.GrenadeHandsController ctrl)
        {
            if (ctrl.IsInventoryOpen())
            {
                if (!(ctrl.CurrentOperation is Player.GrenadeHandsController.Idling)) return false;
                // Vanilla CancelInventoryAnimation pattern: the screen stays open, only the hands pose is cancelled.
                ctrl.SetInventoryOpened(false);
                Diagnostics.Verbose("Over-cook with inventory open: hands inventory pose cancelled, detonating.");
            }
            if (ctrl.WaitingForHighThrow) { ctrl.HighThrow(); return true; }
            if (ctrl.WaitingForLowThrow)  { ctrl.LowThrow();  return true; }
            // At the selectable ready → pull (next frame WaitingForHighThrow → HighThrow).
            if (ctrl.CurrentOperation is Player.GrenadeHandsController.Idling)
            {
                ctrl.PullRingForHighThrow();
                return false;   // not thrown yet — retry next frame
            }
            return false;       // mid pin-pull transition — wait for WaitingFor*
        }

        private static float SafeFuse(Player.GrenadeHandsController ctrl)
        {
            try { return ctrl.Item?.GetExplDelay ?? 0f; }
            catch { return 0f; }
        }

        /// <summary>The local player's weapon-animation instance (for the visual twitch).</summary>
        private static ProceduralWeaponAnimation GetPwa(Player.GrenadeHandsController ctrl)
        {
            try
            {
                var player = Traverse.Create(ctrl).Field("_player").GetValue<Player>();
                return player?.ProceduralWeaponAnimation;
            }
            catch { return null; }
        }
    }
}
