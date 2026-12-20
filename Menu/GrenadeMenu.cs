using System;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Thin wrapper over EFT's native grenade selection UI (EFT.UI.GrenadeSelector) so
    /// we drive it with our tap/tap/hold scheme instead of vanilla hold+scroll:
    ///   - Open()       → GrenadeSelector.ShowGrenades (the real EFT menu, grouped by
    ///                    grenade type with counts, plus a trailing Cancel slot).
    ///   - CycleNext()  → method_4() (Int32_0 + 1, highlight moves left→right; the last
    ///                    index is the Cancel slot).
    ///   - PickAndClose() → GetGrenade() (null if on Cancel) then Close().
    ///
    /// The selector is a UIInputNode (MonoBehaviour) that's inactive when hidden, so we
    /// locate it with Resources.FindObjectsOfTypeAll and prefer the live scene instance.
    /// We poll the G key via Input.GetKey, which is independent of EFT's input tree, so
    /// driving the selector programmatically doesn't fight its own scroll/confirm input.
    /// </summary>
    public static class GrenadeMenu
    {
        private static GrenadeSelector _selector;
        private static CanvasGroup _fadeGroup;
        private static float _fadeStart = -1f;
        private static bool _warmed;

        private static GrenadeSelector Selector
        {
            get
            {
                if (_selector == null) _selector = FindSelector();
                return _selector;
            }
        }

        private static GrenadeSelector FindSelector()
        {
            var all = Resources.FindObjectsOfTypeAll<GrenadeSelector>();
            if (all == null || all.Length == 0) return null;
            foreach (var s in all)
                if (s != null && s.gameObject.scene.IsValid())  // a live scene instance, not a prefab asset
                    return s;
            return all[0];
        }

        public static bool IsShown
        {
            get
            {
                var s = Selector;
                return s != null && s.IsShown;
            }
        }

        /// <summary>
        /// Resolve + initialize the selector ahead of the first tap, once per raid. The
        /// first ShowGrenades otherwise pays two one-time costs on the first tap (the lag +
        /// no menu): finding the (inactive) selector, and GrenadeSelector building its
        /// static grenade-template list (method_0, scans every item template). Doing both
        /// at raid start makes the first real tap fast and reliable. Ticked from Plugin.Update.
        /// </summary>
        public static void Prewarm()
        {
            // Reset between raids so we re-resolve the fresh BattleUI instance.
            if (Singleton<GameWorld>.Instance?.MainPlayer == null)
            {
                _warmed = false;
                _selector = null;
                return;
            }
            if (_warmed) return;

            var sel = Selector;          // FindObjectsOfTypeAll (the heavy lookup), now off the hot path
            if (sel == null) return;     // BattleUI not up yet — retry next frame
            try
            {
                sel.GetSortedGrenadeTemplateIds();          // build the static grenade-template list ahead of time
                _warmed = true;
                Diagnostics.Verbose("Grenade menu pre-warmed.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Aero.Grenade] Menu prewarm deferred: {e.Message}");
            }
        }

        /// <summary>Open EFT's native grenade menu centered on screen. Returns false if unavailable.</summary>
        public static bool Open(Player player)
        {
            var sel = Selector;
            if (sel == null) { Plugin.Log.LogWarning("[Aero.Grenade] GrenadeSelector not found — cannot open menu."); return false; }

            var inv = player.InventoryController;
            if (inv == null) return false;

            // Center + configurable offset (Y inverted so +Y reads as "up").
            var pos = new Vector2(
                Screen.width * 0.5f + Plugin.Cfg.MenuOffsetX.Value,
                Screen.height * 0.5f - Plugin.Cfg.MenuOffsetY.Value);
            try
            {
                // priorityGrenade + insurance null: priority is only ordering; Create already takes nulls.
                sel.ShowGrenades(null, inv, pos, null);
                sel.transform.localScale = Vector3.one * Plugin.Cfg.MenuScale.Value;
                StartFadeIn(sel);
                Diagnostics.Verbose("Grenade menu opened.");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Aero.Grenade] ShowGrenades failed: {e}");
                return false;
            }
        }

        /// <summary>Move the highlight one to the right (wraps through the Cancel slot).</summary>
        public static void CycleNext()
        {
            var sel = Selector;
            if (sel != null && sel.IsShown) sel.SelectPrev(); // 4.0 method_4: index + 1, identical body
        }

        /// <summary>Take the highlighted grenade (null if Cancel) and close the menu.</summary>
        public static EFT.InventoryLogic.ThrowWeap PickAndClose()
        {
            var sel = Selector;
            if (sel == null || !sel.IsShown) return null;
            var g = sel.GetGrenade();
            sel.Close();
            return g;
        }

        /// <summary>Number of grenade entries shown (excludes the trailing Cancel slot).
        /// Only call while the menu is open (selector cached) — see input-manager flag note.</summary>
        public static int EntryCount
        {
            get
            {
                var sel = Selector;
                if (sel == null) return 0;
                var list = Traverse.Create(sel).Field("_grenadeViews").GetValue() as System.Collections.ICollection;
                return list?.Count ?? 0;
            }
        }

        /// <summary>Jump the highlight straight to entry <paramref name="index"/> (0-based, left→right),
        /// take that grenade, and close. Returns null if the index is out of range. Mirrors cycling
        /// to that entry + picking — used by the number-key shortcuts.</summary>
        public static EFT.InventoryLogic.ThrowWeap SelectIndexAndClose(int index)
        {
            var sel = Selector;
            if (sel == null || !sel.IsShown) return null;
            if (index < 0 || index >= EntryCount) return null;   // past the last grenade / Cancel → ignore

            sel.SelectedGrenadeIndex = index;          // public setter; moves the highlight and is what GetGrenade reads
            var g = sel.GetGrenade();
            sel.Close();
            return g;
        }

        public static void CloseIfShown()
        {
            var sel = Selector;
            if (sel != null && sel.IsShown) sel.Close();
        }

        // ── Fade-in (CanvasGroup alpha tween while shown) ─────────────────────────

        private static void StartFadeIn(GrenadeSelector sel)
        {
            
            _fadeGroup = sel.GetComponent<CanvasGroup>() ?? sel.gameObject.AddComponent<CanvasGroup>();
            _fadeGroup.alpha = 0f;
            _fadeStart = Time.unscaledTime;
        }

        /// <summary>Ticked from Plugin.Update — eases the menu's alpha in after Open.</summary>
        public static void TickFade()
        {
            if (_fadeStart < 0f || _fadeGroup == null) return;
            if (!IsShown) { _fadeStart = -1f; return; }

            float dur = GrenadeTuning.MenuFadeIn;
            float a = dur <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - _fadeStart) / dur);
            _fadeGroup.alpha = a;
            if (a >= 1f) _fadeStart = -1f;
        }
    }
}
