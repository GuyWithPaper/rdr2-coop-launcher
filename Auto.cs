// The one blank the launcher fills in by itself instead of asking: for a guest, the co-op game already
// running on the home network. (The name and the password are the player's to type.)
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CoopLauncher
{
    static class Auto
    {
        public sealed class LanGame { public string Address, Name; public int Players, Most; }

        /// <summary>A co-op game on this network, or null: the same question the in-game browser broadcasts
        /// (src/Net/Relay.cs: "RDCQ" padded to 160 bytes; servers answer "RDCA", version, players, most, name). Blocks for 'waitMs'.</summary>
        public static LanGame FindLanGame(int port, int waitMs = 700)
        {
            try
            {
                using (var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true })
                {
                    var query = new byte[160];
                    Encoding.ASCII.GetBytes("RDCQ").CopyTo(query, 0);
                    udp.Send(query, query.Length, new IPEndPoint(IPAddress.Broadcast, port));
                    udp.Client.ReceiveTimeout = waitMs;
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] d = udp.Receive(ref from);
                    if (d.Length < 11 || d[0] != 'R' || d[1] != 'D' || d[2] != 'C' || d[3] != 'A' || 11 + d[10] > d.Length) return null;
                    return new LanGame { Address = from.Address.ToString(), Players = d[8], Most = d[9], Name = Encoding.UTF8.GetString(d, 11, d[10]) };
                }
            }
            catch (Exception) { return null; }   // nobody answered
        }
    }
}
