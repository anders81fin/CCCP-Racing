using System;
namespace CCCPRacing.Net;

// LAN world-tape fixtures (PhysicsTest.LanWorld.cs): the round and the phase of a fixture session, a forged packet, the test timeout.
public partial class LanSession
{
    internal void WorldFixture(int round, Phase state) { RoundNumber = round; State = state; }
    internal static void WorldFixtureTimeout(double seconds) => WorldTimeout = seconds;
    internal int WorldServing => _worldServe.Count;
    internal static bool IsWorldChunk(byte[] b) => b.Length > 0 && b[0] == (byte)Msg.WorldChunk;
    internal static bool IsWorldWant(byte[] b) => b.Length > 0 && b[0] == (byte)Msg.WorldWant;
    internal static byte[] WorldWantFixture(int round, int tid)
    {
        using var m = new System.IO.MemoryStream(); using (var w = new System.IO.BinaryWriter(m, System.Text.Encoding.UTF8, true)) { w.Write((byte)Msg.WorldWant); w.Write(round); w.Write(tid); }
        return m.ToArray();
    }
    internal static byte[] WorldInfoFixture(int round, int tid, int total, byte[] sha, float duration, string track)
    {
        using var m = new System.IO.MemoryStream(); using (var w = new System.IO.BinaryWriter(m, System.Text.Encoding.UTF8, true)) { w.Write((byte)Msg.WorldInfo); w.Write(round); w.Write(tid); w.Write(total); w.Write(sha); w.Write(duration); w.Write(track); }
        return m.ToArray();
    }
    internal int WorldTid => _world.Tid;
}
