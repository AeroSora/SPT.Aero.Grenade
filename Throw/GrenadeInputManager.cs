using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Aero.Grenade
{
    /// <summary>
    /// Hold-to-enhance trigger.
    ///
    /// EFT equips a grenade on the grenade key's UP event (tap semantics) and
    /// runs the press/hold through its input state machine. Dispatching
    /// ECommand.ThrowGrenade at the hold threshold is not enough: the equip still
    /// didn't fire until the key was released — the command sat in EFT's input
    /// pipeline waiting for the key-up.
    ///
    /// Fix: when the key is held past the threshold we call Player.SetInHands
    /// (EFT.InventoryLogic.ThrowWeap, callback) DIRECTLY, which goes straight to Proceed and
    /// equips the grenade immediately — no release needed. The grenade to equip is
    /// the one EFT last selected (captured by SetInHandsCapturePatch), or the first
    /// throwable in the inventory on the very first throw of a session.
    /// </summary>
    public static class GrenadeInputManager
    {
        // ── Trigger state ────────────────────────────────────────────────────────
        public static bool  KeyIsHeld     { get; private set; }
        public static float PressTime     { get; private set; } = -1f;
        public static bool  EnhancedArmed { get; private set; }

        // ── Equip plumbing ───────────────────────────────────────────────────────
        private static EFT.InventoryLogic.ThrowWeap _lastSelected;       // captured from EFT's own equips
        private static float _blockVanillaEquipUntil = -1f;    // suppress EFT's tap/release equip (grenades)
        private static float _blockAllEquipUntil = -1f;        // one-shot: swallow the hotbar equip a number-pick keypress also fires

        // True only between OUR successful GrenadeMenu.Open and its close. This flag — never
        // GrenadeMenu.IsShown — gates the per-frame number-key poll. IsShown resolves the selector
        // via Resources.FindObjectsOfTypeAll when uncached, and at the main menu the cache is
        // re-nulled every frame (Prewarm), so polling IsShown per-frame ran a full object scan
        // every frame during menu/loading.
        private static bool _menuOpenedByUs;

        /// <summary>True while the grenade menu on screen was opened by our tap (read by SelectorInputPatch).</summary>
        internal static bool MenuOpenedByUs => _menuOpenedByUs;

        // Sticky-arm safety timeout — only used if a grenade controller never
        // appears (equip failed). Once the grenade IS out, we clear on holster/throw
        // instead, so the speed mode can't flip mid-hold.
        private const float ARMED_TIMEOUT = 5f;
        private static float _armedAt = -1f;
        private static bool  _sawGrenade;   // a grenade controller has been in hands this arm

        // True once the current press has fired its hold-action (enhanced / menu-pick), so
        // the release isn't also treated as a tap. Cleared on each new press.
        private static bool _holdConsumed;

        // ── Frame tick ─────────────────────────────────────────────────────────────

        public static void Tick()
        {
            // Main toggle: when the enhanced system is off, don't touch the grenade key
            // at all — EFT handles it 100% vanilla. (The arc is independent.)
            if (!Plugin.Cfg.EnhancedEnabled.Value)
            {
                if (KeyIsHeld) KeyIsHeld = false;
                if (EnhancedArmed) ClearArm();
                return;
            }

            // Number-key pick — gated on OUR menu-open flag, so this whole branch is dead code
            // at the main menu / hideout / loading (no per-frame selector resolution; see field note).
            if (_menuOpenedByUs)
            {
                if (!GrenadeMenu.IsShown)        // selector is cached while our flag is set → cheap
                {
                    _menuOpenedByUs = false;     // closed by pick/cancel/EFT — stop polling
                }
                else
                {
                    // Rolling equip-block while OUR menu is open: a number keypress also fires
                    // EFT's quick-slot equip via TryProceed, and EFT's update can run BEFORE ours
                    // in the frame — a window set only at pick time misses that ordering, letting
                    // a grenade-bound slot equip (and RememberSelected overwrite _lastSelected
                    // with) the WRONG grenade. Refreshing here is in-raid + menu-open only (this
                    // branch is flag-gated), so it never runs at menus or loading.
                    _blockAllEquipUntil = Time.unscaledTime + 0.25f;

                    if (Plugin.Cfg.NumberKeysPick.Value && !EnhancedArmed)
                    {
                        int idx = ReadNumberKey();
                        if (idx >= 0) PickIndexAndArm(idx);
                    }
                }
            }

            var key = Plugin.Cfg.GrenadeKey.Value;
            bool down = key.MainKey != KeyCode.None && Input.GetKey(key.MainKey);

            // Press edge.
            if (down && !KeyIsHeld)
            {
                KeyIsHeld = true;
                PressTime = Time.unscaledTime;
                _holdConsumed = false;

                // In menu mode we own the key: suppress EFT's vanilla grenade equip for the
                // whole press window so a tap shows our menu instead of equipping. (Our own
                // enhanced equip is self-invoking and bypasses this block.)
                if (Plugin.Cfg.TapOpensMenu.Value)
                    _blockVanillaEquipUntil = Time.unscaledTime + (Plugin.Cfg.HoldThresholdMs.Value / 1000f) + 0.3f;

                Diagnostics.Verbose("Grenade key pressed.");
            }

            // Hold threshold reached (fires once during the hold). Hold = enhanced; if the
            // menu is open, hold instead picks the highlighted grenade and goes enhanced.
            if (down && KeyIsHeld && !_holdConsumed)
            {
                float heldMs = (Time.unscaledTime - PressTime) * 1000f;
                if (heldMs >= Plugin.Cfg.HoldThresholdMs.Value)
                {
                    _holdConsumed = true;
                    if (GrenadeMenu.IsShown)
                        PickFromMenuAndArm(heldMs);
                    else if (!EnhancedArmed)
                        TryArmEnhanced(heldMs);
                }
            }

            // Release edge. A tap (released before the threshold, no hold-action) opens the
            // menu from idle, or cycles it if already open.
            if (!down && KeyIsHeld)
            {
                KeyIsHeld = false;
                bool wasTap = !_holdConsumed;
                _holdConsumed = false;
                Diagnostics.Verbose("Grenade key released.");

                // Tap action only when configured to own the tap. Otherwise we did NOT
                // block EFT's equip (see press edge), so the game equips vanilla as normal.
                if (wasTap && !EnhancedArmed && Plugin.Cfg.TapOpensMenu.Value)
                {
                    if (GrenadeMenu.IsShown)
                    {
                        GrenadeMenu.CycleNext();
                        Diagnostics.Verbose("Tap → cycle grenade menu.");
                    }
                    else
                    {
                        OpenMenu();
                    }
                }
            }

            ExpireStaleArm();
        }

        /// <summary>Tap from idle: open EFT's native grenade selection menu (if alive + no grenade out).</summary>
        private static void OpenMenu()
        {
            var player = Singleton<GameWorld>.Instance?.MainPlayer;
            if (player == null)
            {
                return;
            }
            if (!player.HealthController.IsAlive)
            {
                return;
            }
            if (player.HandsController is Player.BaseGrenadeHandsController)
            {
                return; // grenade already out
            }

            if (GrenadeMenu.Open(player))
            {
                _menuOpenedByUs = true;
                Diagnostics.Verbose("Tap → opened grenade selection menu.");
            }
            else
            {
            }
        }

        /// <summary>Number key while our menu is open: jump to entry N (left→right) and go enhanced.
        /// The slot AFTER the last grenade is the menu's Cancel entry → its number closes the menu.
        /// Numbers beyond that are ignored (menu stays open, our flag stays set — pressing them must
        /// not strand the menu with dead keys).</summary>
        private static void PickIndexAndArm(int index)
        {
            int count = GrenadeMenu.EntryCount;
            if (index > count) return;               // beyond the Cancel slot — ignore, keep polling

            if (index == count)                      // the Cancel slot → close, no throw
            {
                GrenadeMenu.CloseIfShown();
                _menuOpenedByUs = false;
                Diagnostics.Verbose($"Number {index + 1} → Cancel slot, menu closed.");
                return;
            }

            var picked = GrenadeMenu.SelectIndexAndClose(index);
            _menuOpenedByUs = false;                 // valid pick — menu is closed now
            if (picked == null)
            {
                Diagnostics.Verbose($"Number {index + 1}: no grenade at that position.");
                return;
            }

            // Extend the rolling menu-open block past the close, so the tail of this same
            // keypress (EFT may process it next frame) can't quick-slot-equip anything.
            _blockAllEquipUntil = Time.unscaledTime + 0.3f;

            _lastSelected = picked;     // ResolveThrowable prefers this, so the enhanced equip uses it
            _holdConsumed = true;       // if the grenade key is also held, don't double-fire on release
            Diagnostics.Verbose($"Number {index + 1} → '{picked.ShortName}' → enhanced sequence.");
            TryArmEnhanced(Plugin.Cfg.HoldThresholdMs.Value);
        }

        /// <summary>First pressed number 1-9 this frame (0-based), or -1. Alpha row + keypad.</summary>
        private static int ReadNumberKey()
        {
            for (int i = 0; i < 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                    return i;
            return -1;
        }

        /// <summary>Hold while the menu is open: take the highlighted grenade and go enhanced with it.</summary>
        private static void PickFromMenuAndArm(float heldMs)
        {
            var picked = GrenadeMenu.PickAndClose();   // null = Cancel slot
            _menuOpenedByUs = false;
            if (picked == null)
            {
                Diagnostics.Verbose("Menu hold on Cancel → closed, no throw.");
                return;
            }

            _lastSelected = picked;   // ResolveThrowable prefers this, so the enhanced equip uses it
            Diagnostics.Verbose($"Menu pick '{picked.ShortName}' → enhanced sequence.");
            TryArmEnhanced(heldMs);
        }

        private static void TryArmEnhanced(float heldMs)
        {
            var player = Singleton<GameWorld>.Instance?.MainPlayer;
            if (player == null || !player.HealthController.IsAlive)
                return;

            // Already in a grenade controller? Nothing to do.
            if (player.HandsController is Player.BaseGrenadeHandsController)
            {
                EnhancedArmed = true;     // mark so we don't keep re-checking this hold
                _armedAt = Time.unscaledTime;
                _sawGrenade = true;
                Diagnostics.Verbose("Hold threshold met but grenade already in hands.");
                return;
            }

            var grenade = ResolveThrowable(player);
            if (grenade == null)
            {
                Diagnostics.Verbose("Hold threshold met but no throwable resolved — skipping.");
                return;
            }

            EnhancedArmed = true;
            _armedAt = Time.unscaledTime;
            _sawGrenade = false;
            Diagnostics.Verbose($"Enhanced ARMED at {heldMs:F0}ms — equipping '{grenade.ShortName}' directly (no release).");

            EquipDirect(player, grenade);
        }

        private static void EquipDirect(Player player, EFT.InventoryLogic.ThrowWeap grenade)
        {
            // Window to swallow EFT's tap/release dup equip via the TryProceed patch. Our own
            // equip below goes SetInHands→Proceed (not TryProceed), so it is never blocked.
            _blockVanillaEquipUntil = Time.unscaledTime + 0.6f;
            try
            {
                player.SetInHands(grenade, new Callback<EFT.IGrenadeController>(OnEquipResult));
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"[Aero.Grenade] Direct SetInHands threw: {e}");
                ClearArm();
                _blockVanillaEquipUntil = -1f;
            }
        }

        private static void OnEquipResult(Result<EFT.IGrenadeController> result)
        {
            if (string.IsNullOrEmpty(result.Error))
                Diagnostics.Verbose("Direct equip succeeded — grenade in hands while key still held.");
            else
            {
                Plugin.Log.LogWarning($"[Aero.Grenade] Direct equip failed: {result.Error}");
                ClearArm();
                _blockVanillaEquipUntil = -1f;
            }
        }

        // ── Throwable resolution ───────────────────────────────────────────────────

        private static EFT.InventoryLogic.ThrowWeap ResolveThrowable(Player player)
        {
            var invController = player.InventoryController;
            var equipment = invController?.Inventory?.Equipment;
            if (equipment == null) return null;

            // Recursively enumerate throwables STILL IN the inventory tree (grenades nest
            // inside pocket/rig sub-slots). Items from here always have a parent, so
            // CanThrow is safe — unlike a stale _lastSelected pointing at a thrown grenade
            // (its get_Parent throws "item doesn't have a parent" and aborts re-arming).
            var throwables = EFT.InventoryLogic.ItemExtensions.GetAllItems(equipment).OfType<EFT.InventoryLogic.ThrowWeap>().ToList();

            // Drop a stale cache (e.g. the grenade we just threw is no longer in inventory).
            if (_lastSelected != null && !throwables.Contains(_lastSelected))
                _lastSelected = null;

            // Prefer the last selected if it's still here and throwable.
            if (_lastSelected != null && SafeCanThrow(player, _lastSelected))
                return _lastSelected;

            return throwables.FirstOrDefault(g => SafeCanThrow(player, g))
                ?? throwables.FirstOrDefault();
        }

        private static bool SafeCanThrow(Player player, EFT.InventoryLogic.ThrowWeap item)
        {
            try { return player.InventoryController.CanThrow(item); }
            catch { return false; }
        }

        // ── Called by SetInHandsCapturePatch ─────────────────────────────────────

        /// <summary>Remember the grenade EFT just equipped so the next hold can re-equip it instantly.</summary>
        public static void RememberSelected(EFT.InventoryLogic.ThrowWeap throwWeap)
        {
            if (throwWeap != null) _lastSelected = throwWeap;
        }


        /// <summary>
        /// Should a non-self grenade equip (EFT's) be swallowed? Two cases:
        ///  - Within the block window (set by our enhanced equip to kill EFT's dup, and on
        ///    a menu-mode key press to kill the vanilla tap-equip across the whole press).
        ///  - Menu mode AND the grenade key is physically down right now — catches an
        ///    equip EFT fires on the same key-down frame before our Tick set the window.
        /// (Our own enhanced equip is self-invoking and is allowed before this is checked.)
        /// </summary>
        /// <summary>Is the configured grenade key physically down right now (raw Unity input)?</summary>
        public static bool GrenadeKeyDownNow()
        {
            var key = Plugin.Cfg.GrenadeKey.Value;
            return key.MainKey != KeyCode.None && Input.GetKey(key.MainKey);
        }

        /// <summary>One-shot window opened ONLY by an in-raid number-key pick: swallow EFT's
        /// quick-slot equip the same keypress fires, so it doesn't also switch to a weapon.</summary>
        public static bool ShouldBlockAllEquip() => Time.unscaledTime < _blockAllEquipUntil;

        public static bool ShouldBlockGrenadeEquip()
        {
            if (Time.unscaledTime < _blockVanillaEquipUntil) return true;
            if (Plugin.Cfg.TapOpensMenu.Value)
            {
                var key = Plugin.Cfg.GrenadeKey.Value;
                if (key.MainKey != KeyCode.None && Input.GetKey(key.MainKey)) return true;
            }
            return false;
        }

        // ── Cleanup ────────────────────────────────────────────────────────────────

        public static void ClearArm()
        {
            EnhancedArmed = false;
            _armedAt = -1f;
            _sawGrenade = false;
        }

        private static void ExpireStaleArm()
        {
            if (!EnhancedArmed) return;

            var player = Singleton<GameWorld>.Instance?.MainPlayer;
            bool grenadeOut = player?.HandsController is Player.BaseGrenadeHandsController;

            // Keep armed for the whole time the grenade is being handled.
            if (grenadeOut) { _sawGrenade = true; return; }

            // Grenade left hands after being out → throw/holster done, clear now.
            if (_sawGrenade)
            {
                Diagnostics.Verbose("Grenade left hands — clearing enhanced arm.");
                ClearArm();
                return;
            }

            // Equip never produced a grenade controller → safety timeout.
            if (!KeyIsHeld && Time.unscaledTime - _armedAt > ARMED_TIMEOUT)
            {
                Diagnostics.Verbose("Enhanced arm expired (no grenade appeared).");
                ClearArm();
            }
        }
    }
}
