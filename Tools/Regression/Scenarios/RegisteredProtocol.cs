using System.Reflection;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(6, "注册协议的离线往返与帧边界")]
    public static Task<string> RegisteredProtocol(string root, string evidence, CancellationToken token)
    {
        var results = new List<ProtocolCase>();
        bool savedDirection = Packet.IsServer;
        try
        {
            var incoming = typeof(Packet).GetMethod("GetClientPacket", BindingFlags.NonPublic | BindingFlags.Static)!;
            CheckRegistry<ClientPacketIds>(true, id => (Packet?)incoming.Invoke(null, [id]));
            CheckRegistry<ServerPacketIds>(false, id => Packet.GetServerPacket(id));

            Packet.IsServer = false;
            var goods = MakeGoods();
            var decoded = (S.NPCGoods)RoundTrip(goods, new S.KeepAlive { Time = 199 }.GetPacketBytes().ToArray());
            Check.That(decoded.List.Count == 1 && decoded.List[0].UniqueID == 72 && decoded.Rate == 1.25f &&
                decoded.HideAddedStats, "压缩货单往返后货物、费率或权限标记改变");

            Packet.IsServer = true;
            byte[] header = new C.KeepAlive { Time = 200 }.GetPacketBytes().Take(4).ToArray();
            foreach (byte length in Enumerable.Range(0, header.Length).Select(size => (byte)size))
            {
                header[0] = length;
                ExpectInvalidData(() => Packet.ReceivePacket(header, out _), "接收端接受了短于帧头的长度");
            }
            var writerBoundary = new LargeFixture();
            Check.That(writerBoundary.GetPacketBytes().Count() == ushort.MaxValue, "写包端拒绝最大合法帧");
            writerBoundary.Size++;
            ExpectInvalidData(() => writerBoundary.GetPacketBytes(), "写包端接受了超过协议长度的帧");
        }
        finally
        {
            Packet.IsServer = savedDirection;
            File.WriteAllText(Path.Combine(evidence, "封包覆盖.json"),
                JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        }

        string Summary(string direction)
        {
            var entries = results.Where(row => row.Direction == direction).ToArray();
            return $"{direction} {entries.Count(row => row.Result == "通过")}/{entries.Count(row => row.Result != "无注册")}";
        }

        return Task.FromResult($"{Summary("客户端")}、{Summary("服务端")}；压缩货单及长度上限通过，逐包范围见封包覆盖.json");

        void CheckRegistry<T>(bool server, Func<short, Packet?> create) where T : struct, Enum
        {
            Packet.IsServer = server;
            string direction = server ? "客户端" : "服务端";
            Packet next = server ? new C.KeepAlive { Time = 91 } : new S.KeepAlive { Time = 91 };
            byte[] following = next.GetPacketBytes().ToArray();

            foreach (T registeredId in Enum.GetValues<T>().Distinct())
            {
                token.ThrowIfCancellationRequested();
                short id = Convert.ToInt16(registeredId);
                string name = registeredId.ToString();
                Packet? packet = create(id);
                if (packet == null)
                {
                    results.Add(new ProtocolCase(direction, id, name, "无注册", ""));
                    continue;
                }

                packet = packet is S.NPCGoods ? MakeGoods() : SupplyFixture(packet);
                Packet after = RoundTrip(packet, following);
                Check.That(after.Index == id, $"{direction} {name} 往返改变了编号");
                results.Add(new ProtocolCase(direction, id, name, "通过", ""));
            }
        }
    }

    private static Packet SupplyFixture(Packet packet)
    {
        switch (packet)
        {
            case C.UpdateIntelligentCreature message:
                message.Creature = TestCreature();
                break;
            case S.ListPart part:
                part.Kind = (short)ServerPacketIds.ReceiveMail;
                part.Total = S.ListPart.BlockSize + 8192;
                part.Block = new byte[S.ListPart.BlockSize];
                break;
            case S.NewIntelligentCreature message:
                message.Creature = TestCreature();
                break;
            case S.NewMapInfo message:
                message.Info = new ClientMapInfo { Title = "Fixture" };
                break;
            case S.NewHeroInfo message:
                message.Info = new ClientHeroInformation { Name = "Fixture" };
                break;
            case S.ManageHeroes message:
                message.CurrentHero = new ClientHeroInformation { Name = "Fixture" };
                message.Heroes = [message.CurrentHero];
                break;
            case S.NewMagic message:
                message.Magic = new ClientMagic { Name = "Fixture" };
                break;
            case S.NewQuestInfo message:
                message.Info = new ClientQuestInfo { Name = "Fixture", Group = "Fixture" };
                break;
            case S.AddBuff message:
                message.Buff = new ClientBuff { Values = [1] };
                break;
            case S.BaseStatsInfo message:
                message.Stats = new BaseStats(MirClass.Warrior);
                break;
            case S.HeroBaseStatsInfo message:
                message.Stats = new BaseStats(MirClass.Taoist);
                break;
            case S.GuildStorageItemChange message:
                message.Item = new GuildStorageItem { UserId = 1, Item = TestItem() };
                break;
            case S.GameShopInfo message:
                message.Item = new GameShopItem { Info = TestItem().Info };
                break;
            case S.NewRecipeInfo message:
                message.Info = new ClientRecipeInfo { Item = TestItem() };
                break;
            case S.CurrencyDisplay message:
                message.Entries = Enumerable.Range(1, S.CurrencyDisplay.Count).Select(index =>
                    new S.CurrencyDisplayEntry($"Fixture{index}", index, true, default, index * 10)).ToArray();
                break;
        }

        foreach (FieldInfo field in packet.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.IsInitOnly || field.FieldType.IsValueType || field.GetValue(packet) != null) continue;
            if (field.FieldType == typeof(string)) field.SetValue(packet, "Fixture");
            else if (field.FieldType.IsSZArray) field.SetValue(packet, Array.CreateInstance(field.FieldType.GetElementType()!, 0));
            else if (field.FieldType == typeof(ItemInfo)) field.SetValue(packet, TestItem().Info);
            else if (field.FieldType == typeof(UserItem)) field.SetValue(packet, TestItem());
            else if (field.FieldType.GetConstructor(Type.EmptyTypes) is { } ctor) field.SetValue(packet, ctor.Invoke([]));
        }

        return packet;
    }

    private static ClientIntelligentCreature TestCreature() =>
        new() { CustomName = "Fixture", CreatureRules = new(), Filter = new() };

    private static UserItem TestItem() =>
        new(new ItemInfo { Index = 1, Name = "FixtureSword", Type = ItemType.Weapon })
        {
            UniqueID = 72, Count = 1, CurrentDura = 1000, MaxDura = 1000
        };

    private static S.NPCGoods MakeGoods() => new() { List = [TestItem()], Rate = 1.25f, HideAddedStats = true };

    private static Packet RoundTrip(Packet message, byte[] next)
    {
        byte[] wire = message.GetPacketBytes().ToArray();
        Check.That(wire.Length >= 4, $"{message.GetType().Name} 没有写出合法帧");
        foreach (int n in new[] { 1, 3, wire.Length - 1 }.Distinct())
        {
            byte[] fragment = wire[..n];
            Check.That(Packet.ReceivePacket(fragment, out byte[] excess) == null && excess.SequenceEqual(fragment),
                $"{message.GetType().Name} 提前消费了半包");
        }

        Packet? after = Packet.ReceivePacket([..wire, ..next], out byte[] rest);
        Check.That(after?.GetType() == message.GetType() && rest.SequenceEqual(next),
            $"{message.GetType().Name} 改变了帧方向、类型或紧随帧");
        return after!;
    }

    private static void ExpectInvalidData(Action action, string error)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException(error);
    }

    private sealed class LargeFixture : Packet
    {
        public int Size = ushort.MaxValue - 4;
        public override short Index => (short)ClientPacketIds.KeepAlive;
        protected override void ReadPacket(BinaryReader reader) => throw new NotSupportedException();
        protected override void WritePacket(BinaryWriter writer) => writer.Write(new byte[Size]);
    }

    private sealed record ProtocolCase(string Direction, short Id, string Name, string Result, string Detail);
}

