using System.Drawing;
using System.Globalization;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

public static class ChatColours
{
    public sealed record Channel(string Caption, string Key,
        (ChatType Type, Color Text, Color Background)[] Defaults, bool TuningPending = false);
    public readonly record struct Pair(string Text, string Background);

    private static readonly Channel DropNotice = new("物品掉落提示", "DropNotice", [], TuningPending: true);
    internal static readonly Channel GmWhisper = new("GM 私聊", "GmWhisper", [], TuningPending: true);
    internal static readonly Channel MapHorn = new("传音筒", "MapHorn", [], TuningPending: true);
    internal static readonly Channel ServerHorn = new("千里传音", "ServerHorn", [], TuningPending: true);
    internal static readonly Channel Nation = new("国家聊天", "Nation", [], TuningPending: true);
    internal static readonly Channel Blessing = new("祝福语", "Blessing", [], TuningPending: true);
    public const string DefaultTuningLabel = "默认值待调";

    public static IReadOnlyList<Channel> Channels { get; } =
    [
        new("喊话", "Shout", [(ChatType.Shout, Color.Black, Color.Yellow)]),
        new("普通聊天", "Normal", [(ChatType.Normal, Color.Black, Color.White)]),
        new("私聊", "Whisper", [(ChatType.WhisperIn, Color.DarkBlue, Color.White),
            (ChatType.WhisperOut, Color.CornflowerBlue, Color.White)]),
        new("组队聊天", "Group", [(ChatType.Group, Color.Brown, Color.White)]),
        new("行会聊天", "Guild", [(ChatType.Guild, Color.Green, Color.White)]),
        new("红色提示", "RedNotice", [(ChatType.System, Color.White, Color.Red),
            (ChatType.System2, Color.White, Color.DarkRed)], TuningPending: true),
        new("绿色提示", "GreenNotice", [(ChatType.Hint, Color.DarkGreen, Color.White)], TuningPending: true),
        new("蓝色提示", "BlueNotice", [(ChatType.LineMessage, Color.White, Color.Blue),
            (ChatType.Announcement, Color.White, Color.Blue)], TuningPending: true),
        DropNotice, GmWhisper, MapHorn, ServerHorn, Nation, Blessing,
    ];

    private const string Section = "ChatColours";
    private static volatile IReadOnlyDictionary<string, Pair> current = new Dictionary<string, Pair>();

    public static Pair Get(Channel channel) => current.TryGetValue(channel.Key, out Pair pair)
        ? pair : new Pair(string.Empty, string.Empty);

    internal static void Load(InIReader reader)
    {
        current = Channels.ToDictionary(channel => channel.Key, channel => new Pair(
            ReadColour(reader, channel.Key + "Text"), ReadColour(reader, channel.Key + "Background")));
    }

    internal static void Save(InIReader reader)
    {
        foreach (Channel channel in Channels)
        {
            Pair pair = Get(channel);
            reader.Write(Section, channel.Key + "Text", pair.Text);
            reader.Write(Section, channel.Key + "Background", pair.Background);
            if (channel.TuningPending)
                reader.Write(Section, channel.Key + "Tuning", DefaultTuningLabel);
        }
    }

    public static void Update(IEnumerable<(Channel Channel, string Text, string Background)> edits)
    {
        var updated = new Dictionary<string, Pair>(current);
        foreach (var edit in edits)
        {
            string text = edit.Text.Trim(), back = edit.Background.Trim();
            if (!Valid(text) || !Valid(back))
                throw new InvalidOperationException($"{edit.Channel.Caption}的颜色请填 #RRGGBB，或留空使用原色。");
            updated[edit.Channel.Key] = new Pair(text.ToUpperInvariant(), back.ToUpperInvariant());
        }
        Settings.ApplySetup(() => current = updated);
    }

    internal static void Send(PlayerObject player)
    {
        if (!player.Connection.SupportsGomMessages) return;
        foreach (Channel channel in Channels)
        {
            Pair pair = Get(channel);
            if (pair.Text.Length == 0 && pair.Background.Length == 0) continue;
            foreach (var defaults in channel.Defaults)
                player.Enqueue(new S.GomClientAction
                {
                    Kind = GomClientActionKind.ChatColour,
                    ChatType = defaults.Type,
                    Foreground = ToArgb(pair.Text, defaults.Text),
                    Background = ToArgb(pair.Background, defaults.Background),
                });
        }
    }

    internal static void SendDropNotice(PlayerObject player, string text, ChatType type) =>
        player.Enqueue(Message(DropNotice, text, type));

    // 每条消息只覆盖明确填写的分量，未填项继续使用原频道和客户端原色。
    internal static S.Chat Message(Channel channel, string text, ChatType type)
    {
        var message = new S.Chat { Message = text, Type = type };
        if (channel == null) return message;
        Pair pair = Get(channel);
        if (pair.Text.Length != 0) message.ForegroundArgb = ToArgb(pair.Text, Color.Empty);
        if (pair.Background.Length != 0) message.BackgroundArgb = ToArgb(pair.Background, Color.Empty);
        return message;
    }

    private static string ReadColour(InIReader reader, string key)
    {
        string text = reader.ReadString(Section, key, "", false).Trim();
        return Valid(text) ? text.ToUpperInvariant() : string.Empty;
    }

    private static bool Valid(string text) =>
        text.Length == 0 || (text.Length == 7 && text[0] == '#' && text.Skip(1).All(Uri.IsHexDigit));

    private static int ToArgb(string text, Color fallback) => text.Length == 0
        ? fallback.ToArgb()
        : int.Parse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture) | unchecked((int)0xFF000000);
}
