using System.Collections.Generic;
using EFT;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using HarmonyLib;
using UnityEngine;

namespace Aero.Grenade.Fika
{
    /// <summary>
    /// Fixes cooking on a HEADLESS (or any non-host) Fika setup. Fika's grenade throw is
    /// host-authoritative: the client's thrown grenade only follows the host's packets, and the
    /// host spawns the authoritative grenade via <c>ObservedGrenadeController.SpawnGrenade(0f, …)</c>
    /// — prewarm hardcoded to 0, and the cook time is never in Fika's GrenadePacket. So a client's
    /// cooked grenade always reverts to default fuse.
    ///
    /// Fix: the throwing client sends a tiny <see cref="CookPrewarmPacket"/> (NetId + cook time)
    /// just before the throw; the host stores it by NetId and our prefix on SpawnGrenade injects it
    /// as the prewarm (then consumes it). Sent ReliableOrdered from our vmethod_1 prefix, which runs
    /// before Fika's vmethod_2 grenade packet, so the cook time arrives first.
    ///
    /// This file builds into Aero.Grenade.Fika.dll, which Aero.Grenade loads only when Fika is installed.
    /// </summary>
    public static class FikaCookNetwork
    {
        // ObservedGrenadeController is internal sealed in Fika.Core → reach it by name; its public
        // base Player.GrenadeHandsController is enough for the prefix __instance.
        private const string OBSERVED_CTRL = "Fika.Core.Main.ObservedClasses.HandsControllers.ObservedGrenadeController";
        private const float COOK_TTL = 10f;   // discard a stored cook time older than this

        private static IFikaNetworkManager _net;
        private static readonly Dictionary<int, float> _cook  = new Dictionary<int, float>();  // netId → elapsed cook
        private static readonly Dictionary<int, float> _stamp = new Dictionary<int, float>();  // netId → realtime received

        public static void Init()
        {
            FikaCompat.SendCook = SendCook;
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnNetCreated);
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(OnNetDestroyed);

            var harmony = new Harmony("aero.grenade.fika");
            var target = AccessTools.Method(AccessTools.TypeByName(OBSERVED_CTRL), "SpawnGrenade");
            if (target != null)
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(FikaCookNetwork), nameof(SpawnGrenadePrefix)));
            else
                Plugin.Log.LogWarning("[Aero.Grenade] Fika: ObservedGrenadeController.SpawnGrenade not found — headless cook sync inactive.");

            Diagnostics.Verbose("Fika cook-sync initialized.");
        }

        private static void OnNetCreated(FikaNetworkManagerCreatedEvent e)
        {
            _net = e.Manager;
            e.Manager.RegisterPacket<CookPrewarmPacket, NetPeer>(CookPrewarmPacket.OnReceived);
            _cook.Clear();
            _stamp.Clear();
            Diagnostics.Verbose($"Fika cook-sync: network up (isServer={FikaBackendUtils.IsServer}, isHeadless={FikaBackendUtils.IsHeadless}).");
        }

        private static void OnNetDestroyed(FikaNetworkManagerDestroyedEvent e)
        {
            _net = null;
            _cook.Clear();
            _stamp.Clear();
        }

        /// <summary>Client-side: tell the host how long THIS throw was cooked. Host applies it locally.</summary>
        public static void SendCook(Player.BaseGrenadeHandsController ctrl, float elapsed)
        {
            // The host is authoritative locally (CookPrewarmPatch handles its own throws) and has no
            // server to send to — only pure clients need to transmit.
            if (_net == null || FikaBackendUtils.IsServer) return;

            var fp = Traverse.Create(ctrl).Field("_player").GetValue<Player>() as FikaPlayer;
            if (fp == null) return;

            var pkt = new CookPrewarmPacket { NetId = fp.NetId, CookTime = elapsed };
            _net.SendData(ref pkt, DeliveryMethod.ReliableOrdered, true);
            Diagnostics.Verbose($"Fika cook-sync: sent {elapsed:F2}s for netId {fp.NetId}.");
        }

        public static void StoreRemoteCook(int netId, float time)
        {
            _cook[netId] = time;
            _stamp[netId] = Time.realtimeSinceStartup;
        }

        /// <summary>Host-side: inject the transmitted cook time into the authoritative grenade spawn.</summary>
        private static void SpawnGrenadePrefix(Player.GrenadeHandsController __instance, ref float timeSinceSafetyLevelRemoved)
        {
            var fp = Traverse.Create(__instance).Field("_player").GetValue<Player>() as FikaPlayer;
            if (fp == null) return;

            if (!_cook.TryGetValue(fp.NetId, out float t)) return;
            _cook.Remove(fp.NetId);
            float stamp = _stamp.TryGetValue(fp.NetId, out var s) ? s : 0f;
            _stamp.Remove(fp.NetId);

            if (Time.realtimeSinceStartup - stamp > COOK_TTL) return;   // stale — ignore

            timeSinceSafetyLevelRemoved = t;
            Diagnostics.Verbose($"Fika cook-sync: applied {t:F2}s prewarm to netId {fp.NetId}'s grenade.");
        }
    }
}
