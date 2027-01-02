using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

// GOM 搬入的自检也单独引用本文件。没有隔离宿主分配端口时沿用它自己的端口。
internal static partial class LabPorts
{
    private static readonly int[] ports = Enumerable.Range(Lab.FirstPort, Lab.LastPort - Lab.FirstPort + 1).ToArray();

    public static int Current(int node) => ports[node - Lab.FirstPort];

    public static int FromListener(int value)
    {
        int index = Array.IndexOf(ports, value);
        if (index < 0) throw new InvalidOperationException("端口不属于本轮隔离节点。");
        return Lab.FirstPort + index;
    }
}

internal sealed class Bot : IDisposable
{
    private readonly TcpClient socket = new();
    private readonly List<Packet> inbox = [];
    private readonly ServerListReader lists = new();
    private NetworkStream Stream => socket.GetStream();
    public string Name { get; private set; } = "";
    public uint ObjectId { get; private set; }
    public Point Location { get; private set; }
    public string MapTitle { get; private set; } = "";
    public byte? ClosedReason { get; private set; }
    public string MapFile { get; private set; } = "";
    public string Guild { get; private set; } = "";
    public uint Gold { get; private set; }
    public uint Credit { get; private set; }
    public ushort EnteredLevel { get; private set; }
    public long EnteredExperience { get; private set; }
    public int Health { get; private set; }
    public int Mana { get; private set; }
    public int LowestHealth { get; private set; }
    public UserItem?[] InitialInventory { get; private set; } = [];
    public UserItem?[] InitialEquipment { get; private set; } = [];
    public Dictionary<ulong, UserItem> Bag { get; } = [];
    public Dictionary<int, ItemInfo> Items { get; } = [];
    public Dictionary<uint, S.ObjectNPC> Npcs { get; } = [];
    public Dictionary<uint, S.ObjectMonster> Monsters { get; } = [];
    public Dictionary<uint, S.ObjectItem> Drops { get; } = [];
    private long ping;

    public async Task Open(int port, CancellationToken token, byte uiVersion = 0, bool customTooltip = false,
        bool multiItemBox = false, IPAddress? localAddress = null, bool scriptVisuals = false, bool scriptNotices = false,
        bool mapWeather = false)
    {
        if (port is < Lab.FirstPort or > Lab.LastPort)
            throw new InvalidOperationException("仅连接本轮启动的隔离服端口。");
        if (localAddress != null)
        {
            if (!IPAddress.IsLoopback(localAddress)) throw new InvalidOperationException("测试角色仅能绑定环回地址。");
            socket.Client.Bind(new IPEndPoint(localAddress, 0));
        }
        await socket.ConnectAsync(Lab.Address(port), LabPorts.Current(port), token);
        socket.NoDelay = true;
        await Expect<S.Connected>(token);
        await Send(new C.ClientVersion
        {
            VersionHash = [], SupportsCurrencyDisplay = true, SupportsCrossSiege = true, SupportsListParts = true,
            SupportsItemInstanceDetails = true, SupportsClientConvenience = true, ScriptUiVersion = uiVersion,
            SupportsNpcAdvancedLayout = uiVersion >= C.ClientVersion.EtNpcFieldsVersion,
            SupportsScriptVisuals = scriptVisuals, SupportsScriptRunTrail = scriptVisuals,
            SupportsHeadIcons = scriptVisuals,
            SupportsScriptMapWeather = mapWeather, SupportsScriptNotices = scriptNotices, SupportsCustomItemTooltip = customTooltip, SupportsMultiItemBox = multiItemBox
        }, token);
        var response = await Expect<S.ClientVersion>(token);
        Check.That(response.Result == 1, "客户端协商被拒绝");
    }

    public async Task Enter(string account, string password, string name, bool create, CancellationToken token,
        MirClass roleClass = MirClass.Warrior, bool createCharacter = false)
    {
        if (create)
        {
            await Send(new C.NewAccount { AccountID = account, Password = password, UserName = "Regression",
                SecretQuestion = "Fixture", SecretAnswer = "Fixture", BirthDate = new DateTime(2000, 1, 1),
                EMailAddress = "regression@example.invalid" }, token);
            var reply = await Expect<S.NewAccount>(token);
            Check.That(reply.Result == 8, $"建账号失败 {reply.Result}");
        }

        await Send(new C.Login { AccountID = account, Password = password }, token);
        var login = await Expect<S.LoginSuccess>(token);
        var character = login.Characters.SingleOrDefault(entry => entry.Name == name);
        if (character == null && (create || createCharacter))
        {
            await Send(new C.NewCharacter { Name = name, Class = roleClass }, token);
            character = (await Expect<S.NewCharacterSuccess>(token)).CharInfo;
        }
        if (character == null)
            throw new InvalidOperationException("角色不在账号列表 " + name);

        await Send(new C.StartGame { CharacterIndex = character.Index }, token);
        await Expect<S.UserInformation>(token);
        await Until(() => MapTitle.Length != 0, token);
        Check.That(Name == name, "登录角色名不一致");
    }

    public async Task Follow(S.CrossSiegeTravel route, int originalPort, CancellationToken token)
    {
        int port = route.Returning ? originalPort : LabPorts.FromListener(route.Port);
        Check.That(port is >= Lab.FirstPort and <= Lab.LastPort &&
            (route.Returning || route.Address == Lab.Address(port).ToString()), "跨服地址不属于隔离测试区");
        await Open(port, token);
        await Send(new C.CrossSiegePassport { Ticket = route.Ticket }, token);
        var characters = await Expect<S.LoginSuccess>(token);
        await Send(new C.StartGame { CharacterIndex = characters.Characters.Single().Index }, token);
        await Expect<S.UserInformation>(token);
        await Until(() => MapTitle.Length != 0, token);
    }

    public async Task Send(Packet packet, CancellationToken token) =>
        await Stream.WriteAsync(packet.GetPacketBytes().ToArray(), token);

    public Task Chat(string message, CancellationToken token) =>
        Send(new C.Chat { Message = message }, token);
    public Task Walk(MirDirection direction, CancellationToken token) =>
        Send(new C.Walk { Direction = direction }, token);
    public Task Attack(MirDirection direction, CancellationToken token) =>
        Send(new C.Attack { Direction = direction }, token);
    public Task PickUp(CancellationToken token) => Send(new C.PickUp(), token);
    public Task Use(ulong id, CancellationToken token) =>
        Send(new C.UseItem { UniqueID = id, Grid = MirGridType.Inventory }, token);
    public Task Call(uint id, CancellationToken token) =>
        Send(new C.CallNPC { ObjectID = id, Key = "[@Main]" }, token);
    public Task Select(uint id, string key, CancellationToken token) =>
        Send(new C.CallNPC { ObjectID = id, Key = $"[{key}]" }, token);

    public async Task<double> Ping(CancellationToken token)
    {
        long value = ++ping;
        long started = Stopwatch.GetTimestamp();
        await Send(new C.KeepAlive { Time = value }, token);
        await Expect<S.KeepAlive>(token, packet => packet.Time == value, 10);
        return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    public bool HasBuffered<T>(Func<T, bool> match) where T : Packet => inbox.OfType<T>().Any(match);

    public async Task<T> Expect<T>(CancellationToken token, Func<T, bool>? match = null, int seconds = 12)
        where T : Packet
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            while (true)
            {
                int index = inbox.FindIndex(packet => packet is T typed && (match == null || match(typed)));
                if (index >= 0)
                {
                    var found = (T)inbox[index];
                    inbox.RemoveAt(index);
                    return found;
                }
                await Receive(deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"{Name} 等待 {typeof(T).Name} 超时");
        }
    }

    public async Task Until(Func<bool> condition, CancellationToken token, int seconds = 12)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            while (!condition()) await Receive(deadline.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"{Name} 等待游戏状态超时");
        }
    }

    private async Task Receive(CancellationToken token)
    {
        var header = new byte[4];
        await Stream.ReadExactlyAsync(header, token);
        int length = BinaryPrimitives.ReadUInt16LittleEndian(header);
        if (length < header.Length) throw new InvalidDataException("隔离服返回了无效帧长");
        var frame = new byte[length];
        header.CopyTo(frame, 0);
        await Stream.ReadExactlyAsync(frame.AsMemory(header.Length), token);
        int kind = BinaryPrimitives.ReadInt16LittleEndian(header.AsSpan(2));
        Packet packet;
        try
        {
            packet = Packet.ReceivePacket(frame, out _) ??
                throw new InvalidDataException("无法读取产品协议数据");
        }
        catch (Exception error)
        {
            throw new InvalidDataException($"隔离服应答 {((ServerPacketIds)kind)} ({kind}) 无法读取", error);
        }
        packet = lists.Accept(packet);
        if (packet == null) return;
        Apply(packet);
        inbox.Add(packet);
        if (inbox.Count > 256) inbox.RemoveAt(0);
    }

    private void Apply(Packet packet)
    {
        switch (packet)
        {
            case S.Disconnect end:
                ClosedReason = end.Reason;
                throw new EndOfStreamException("隔离服主动断开");
            case S.MapInformation map: MapTitle = map.Title; MapFile = map.FileName; ClearObjects(); break;
            case S.MapChanged map: MapTitle = map.Title; MapFile = map.FileName; Location = map.Location; ClearObjects(); break;
            case S.UserInformation user:
                Name = user.Name;
                ObjectId = user.ObjectID;
                Location = user.Location;
                Gold = user.Gold;
                Credit = user.Credit;
                EnteredLevel = user.Level;
                EnteredExperience = user.Experience;
                Health = LowestHealth = user.HP;
                Mana = user.MP;
                Guild = user.GuildName;
                InitialInventory = user.Inventory;
                InitialEquipment = user.Equipment;
                Bag.Clear();
                foreach (var item in user.Inventory.Where(item => item != null)) Bag[item.UniqueID] = item;
                break;
            case S.UserLocation place: Location = place.Location; break;
            case S.HealthChanged health:
                Health = health.HP;
                Mana = health.MP;
                LowestHealth = Math.Min(LowestHealth, Health);
                break;
            case S.ObjectWalk actor when actor.ObjectID == ObjectId: Location = actor.Location; break;
            case S.ObjectRun actor when actor.ObjectID == ObjectId: Location = actor.Location; break;
            case S.ObjectWalk actor when Monsters.TryGetValue(actor.ObjectID, out var monster):
                monster.Location = actor.Location;
                break;
            case S.ObjectNPC npc: Npcs[npc.ObjectID] = npc; break;
            case S.ObjectMonster monster: Monsters[monster.ObjectID] = monster; break;
            case S.ObjectItem drop: Drops[drop.ObjectID] = drop; break;
            case S.ObjectRemove actor: Npcs.Remove(actor.ObjectID); Monsters.Remove(actor.ObjectID);
                Drops.Remove(actor.ObjectID); break;
            case S.NewItemInfo item: Items[item.Info.Index] = item.Info; break;
            case S.GainedItem item: Bag[item.Item.UniqueID] = item.Item; break;
            case S.RefreshItem item when Bag.ContainsKey(item.Item.UniqueID): Bag[item.Item.UniqueID] = item.Item; break;
            case S.UseItem used when used.Success && Bag.TryGetValue(used.UniqueID, out var consumed) &&
                Items.TryGetValue(consumed.ItemIndex, out var itemInfo) && itemInfo.IsConsumable:
                if (consumed.Count <= 1) Bag.Remove(used.UniqueID);
                else consumed.Count--;
                break;
            case S.DeleteItem item when Bag.TryGetValue(item.UniqueID, out var stack):
                if (item.Count >= stack.Count) Bag.Remove(item.UniqueID);
                else stack.Count -= item.Count;
                break;
            case S.GainedGold gained: Gold += gained.Gold; break;
            case S.LoseGold lost: Gold -= lost.Gold; break;
            case S.GainedCredit gained: Credit += gained.Credit; break;
            case S.LoseCredit lost: Credit -= lost.Credit; break;
        }
    }

    private void ClearObjects()
    {
        Npcs.Clear();
        Monsters.Clear();
        Drops.Clear();
    }

    internal void CloseConnection(bool reset)
    {
        if (reset) socket.LingerState = new LingerOption(true, 0);
        socket.Dispose();
    }

    public void Dispose() => socket.Dispose();
}
