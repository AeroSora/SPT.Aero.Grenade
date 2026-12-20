using EFT.Animations;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Visual cook cue: a brief eased nudge of the viewmodel to a configurable end-point and
    /// back. Driven by a 0→1→0 envelope (rise at "Twitch Speed", fall at "Twitch Damping"),
    /// smoothstepped for ease. The resulting pos/rot offset is applied additively to the weapon
    /// root by <see cref="Patches.CookTwitchPatch"/> — the same hook + additive strategy FPTweak
    /// uses, so the two layer instead of fight.
    ///
    /// We cache the local player's ProceduralWeaponAnimation at trigger so the patch only nudges
    /// THAT instance (observed players on Fika have their own PWA and must not twitch).
    /// </summary>
    public static class CookTwitch
    {
        public static bool Active { get; private set; }
        public static ProceduralWeaponAnimation Pwa { get; private set; }
        public static Vector3 PosOffset { get; private set; }
        public static Quaternion RotOffset { get; private set; } = Quaternion.identity;

        private static float _d;       // 0..1 envelope position
        private static bool _rising;

        /// <summary>Start the twitch on the given (local player's) weapon-animation instance.</summary>
        public static void Trigger(ProceduralWeaponAnimation pwa)
        {
            if (!Plugin.Cfg.CookTwitchEnabled.Value || pwa == null) return;
            Pwa = pwa;
            _d = 0f;
            _rising = true;
            Active = true;
        }

        public static void Reset()
        {
            Active = false;
            Pwa = null;
            _d = 0f;
            PosOffset = Vector3.zero;
            RotOffset = Quaternion.identity;
        }

        /// <summary>Advance the envelope. Called every frame from Plugin.Update.</summary>
        public static void Tick()
        {
            if (!Active) return;

            float dt = Time.unscaledDeltaTime;
            if (_rising)
            {
                _d = Mathf.MoveTowards(_d, 1f, GrenadeTuning.TwitchSpeed * dt);
                if (_d >= 1f) _rising = false;
            }
            else
            {
                _d = Mathf.MoveTowards(_d, 0f, GrenadeTuning.TwitchDamping * dt);
                if (_d <= 0f) { Reset(); return; }
            }

            float e = Mathf.SmoothStep(0f, 1f, _d);
            var c = Plugin.Cfg;
            PosOffset = GrenadeTuning.TwitchPosition * e;
            RotOffset = Quaternion.Euler(
                GrenadeTuning.TwitchRotation.x * e, GrenadeTuning.TwitchRotation.y * e, GrenadeTuning.TwitchRotation.z * e);
        }
    }
}
