using System.Globalization;

// 此编号只给 ETOpenClientDlg 使用，不能转成已有的 GomClientWindow。
public enum EtDialogId : byte
{
    Shop = 1, Stall = 2, Quests = 3, Diary = 4, MiniMap = 5, Trade = 6,
    Guild = 7, Group = 8, Relationship = 9, Help = 10, Ranking = 11,
    Whispers = 13, Inventory = 15, Equipment = 16, Fashion = 17, Status = 18,
    Attributes = 19, Title = 20, Skills = 21, GeneralChat = 23, ShoutChat = 24,
    WhisperChat = 25, GuildChat = 26, Logout = 29, Quit = 30, Sound = 31
}

public enum EtDialogMode : byte { Show, Position, Hide }

public readonly record struct EtDialogRequest(EtDialogId Id, EtDialogMode Mode, short X, short Y)
{
    public bool Valid => Enum.IsDefined(Id) && Enum.IsDefined(Mode) &&
        (Mode == EtDialogMode.Position ? X >= 0 && Y >= 0 : X == 0 && Y == 0);

    public static bool TryParse(IReadOnlyList<string> args, out EtDialogRequest request)
    {
        request = default;
        if (args.Count is not (3 or 5) ||
            !byte.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out byte id) ||
            !byte.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out byte mode)) return false;
        short x = 0, y = 0;
        if (mode == (byte)EtDialogMode.Position && (args.Count != 5 ||
            !short.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out x) ||
            !short.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out y))) return false;
        request = new((EtDialogId)id, (EtDialogMode)mode, x, y);
        return request.Valid;
    }
}
