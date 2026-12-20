using System.Linq;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Audible cook cue. The grenade's weapon prefab carries a <see cref="BaseSoundPlayer"/>
    /// whose <c>AdditionalSounds</c> list holds the real anim-event clips (Pin, Lever, Safety,
    /// Fuse, Throw, …). We read those clips directly and play them through <c>BetterAudio</c>
    /// so they (a) LAYER — each <c>PlayAtPoint</c> gets its own pooled source, unlike
    /// <c>SoundEventHandler</c> which reuses one source and would cut earlier clips off — and
    /// (b) route through the game mixer (respect the SFX volume slider).
    ///
    /// Reachable with zero reflection: <c>controller.ControllerGameObject</c> is public.
    /// Names not present on a given grenade are simply skipped (no crash).
    /// </summary>
    public static class CookCue
    {
        private const int ROLLOFF = 30;
        private static GameObject _loggedFor;   // log available names once per grenade prefab (Verbose only)

        /// <summary>Play the configured layered cook cue sound(s). Safe from any cook state.</summary>
        public static void Play(Player.GrenadeHandsController ctrl)
        {
            if (ctrl == null) return;

            string raw = GrenadeTuning.CookCueSounds;
            if (string.IsNullOrEmpty(raw)) return;

            var names = raw.Split(',')
                .Select(s => s.Trim())
                .Where(s => s.Length > 0 && !s.Equals("None", System.StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (names.Length == 0) return;

            var sp = GetSoundPlayer(ctrl);
            if (sp == null) { Diagnostics.Verbose("Cook cue: no BaseSoundPlayer on grenade prefab."); return; }

            MaybeLogAvailable(ctrl, sp);

            if (!Singleton<BetterAudio>.Instantiated)
            {
                Diagnostics.Verbose("Cook cue: BetterAudio not instantiated.");
                return;
            }

            Vector3 pos = ctrl.ControllerGameObject != null
                ? ctrl.ControllerGameObject.transform.position
                : Vector3.zero;
            float volMult = Plugin.Cfg.CookCueVolume.Value;

            int played = 0;
            foreach (var name in names)
            {
                var elem = FindElement(sp, name);
                var clip = elem?.RandomSoundClip;
                if (clip == null) { Diagnostics.Verbose($"Cook cue: '{name}' not found / no clip."); continue; }

                try
                {
                    // spatialize:false → 2D first-person cue; autoReleaseSource:true → fire-and-forget.
                    Singleton<BetterAudio>.Instance.PlayAtPoint(
                        pos, clip, BetterAudio.AudioSourceGroupType.Grenades, ROLLOFF,
                        elem.Volume * volMult, EOcclusionTest.None, null,
                        spatialize: false, oneShot: true, autoReleaseSource: true);
                    played++;
                }
                catch (System.Exception e) { Diagnostics.Verbose($"Cook cue play '{name}' failed: {e.Message}"); }
            }

            if (played > 0) Diagnostics.Verbose($"Cook cue: played {played} sound(s) [{string.Join(", ", names)}].");
        }

        private static BaseSoundPlayer.SoundElement FindElement(BaseSoundPlayer sp, string name)
        {
            return sp.AdditionalSounds?.Find(e =>
                e != null && (e.EventName == name || e.EventName == "Snd" + name));
        }

        private static BaseSoundPlayer GetSoundPlayer(Player.GrenadeHandsController ctrl)
        {
            var go = ctrl.ControllerGameObject;
            return go != null ? go.GetComponent<BaseSoundPlayer>() : null;
        }

        /// <summary>Verbose-only: dump the grenade's available sound event names once per prefab,
        /// to confirm the names hold on SPT 4.x (and surface any new ones).</summary>
        private static void MaybeLogAvailable(Player.GrenadeHandsController ctrl, BaseSoundPlayer sp)
        {
            if (!Diagnostics.VerboseOn) return;
            var go = ctrl.ControllerGameObject;
            if (go == _loggedFor) return;
            _loggedFor = go;

            try
            {
                var available = sp.AdditionalSounds?
                    .Where(e => e != null && !string.IsNullOrEmpty(e.EventName))
                    .Select(e => e.EventName);
                Diagnostics.Verbose($"Grenade sound events: {(available != null ? string.Join(", ", available) : "(none)")}");
            }
            catch (System.Exception e) { Diagnostics.Verbose($"Cook cue enumerate failed: {e.Message}"); }
        }
    }
}
