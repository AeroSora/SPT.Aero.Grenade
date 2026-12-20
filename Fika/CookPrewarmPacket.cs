using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;

namespace Aero.Grenade.Fika
{
    /// <summary>
    /// Carries one player's cook time to the authoritative host so the grenade it spawns gets the
    /// right prewarm. Sent by the throwing client just before the throw; consumed on the host in
    /// <see cref="FikaCookNetwork"/>'s SpawnGrenade prefix.
    /// </summary>
    public struct CookPrewarmPacket : INetSerializable
    {
        public int NetId;
        public float CookTime;

        public void Serialize(NetDataWriter writer)
        {
            writer.Put(NetId);
            writer.Put(CookTime);
        }

        public void Deserialize(NetDataReader reader)
        {
            NetId = reader.GetInt();
            CookTime = reader.GetFloat();
        }

        public static void OnReceived(CookPrewarmPacket packet, NetPeer peer)
        {
            FikaCookNetwork.StoreRemoteCook(packet.NetId, packet.CookTime);
        }
    }
}
