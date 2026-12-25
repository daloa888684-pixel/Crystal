using C = ClientPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(5, "正常协议往返与分帧")]
    public static Task<string> WireCompatibility(string root, string evidence, CancellationToken token)
    {
        Packet[] messages = [
            new C.ClientVersion { VersionHash = [], SupportsCrossSiege = true },
            new C.NewAccount { AccountID = "Fixture", Password = Lab.Password },
            new C.Login { AccountID = "Fixture", Password = Lab.Password },
            new C.NewCharacter { Name = "FixtureRole" },
            new C.StartGame { CharacterIndex = 1 },
            new C.KeepAlive { Time = 72 },
            new C.Walk { Direction = MirDirection.Right },
            new C.Attack { Direction = MirDirection.Right },
            new C.PickUp(),
            new C.UseItem { UniqueID = 1, Grid = MirGridType.Inventory },
            new C.CallNPC { ObjectID = 1, Key = "@Main" },
            new C.SwitchGroup { AllowGroup = true },
            new C.AddMember { Name = "FixtureRole" },
            new C.GroupInvite { AcceptInvite = true },
            new C.TradeRequest(),
            new C.TradeGold { Amount = 10 },
            new C.TradeConfirm { Locked = true },
            new C.TradeCancel(),
            new C.ChangeAMode { Mode = AttackMode.Peace },
            new C.ItemBoxPut { UniqueID = 1 }
        ];
        bool wasServer = Packet.IsServer;
        try
        {
            Packet.IsServer = true;
            byte[] following = new C.KeepAlive { Time = 99 }.GetPacketBytes().ToArray();
            foreach (Packet message in messages)
            {
                token.ThrowIfCancellationRequested();
                byte[] wire = message.GetPacketBytes().ToArray();
                foreach (int size in new[] { 0, 1, 3, wire.Length - 1 }.Distinct())
                {
                    byte[] chunk = wire.AsSpan(0, size).ToArray();
                    Check.That(Packet.ReceivePacket(chunk, out byte[] left) == null && left.SequenceEqual(chunk),
                        $"{message.GetType().Name} 在未完整收包前被消耗");
                }
                Packet received = Packet.ReceivePacket([.. wire, .. following], out byte[] rest);
                Check.That(received.GetType() == message.GetType() && received.GetPacketBytes().SequenceEqual(wire) &&
                    rest.SequenceEqual(following), $"{message.GetType().Name} 往返数据或紧随封包不一致");
            }
        }
        finally { Packet.IsServer = wasServer; }
        return Task.FromResult($"{messages.Length} 种已用客户端封包的正常往返、分段和相邻帧均通过");
    }
}
