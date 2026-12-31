using System.Drawing;

/// <summary>提示框、游戏鼠标和选中圈共用的画布，客户端与做图工具读取同一份。</summary>
public static class ItemHintImages
{
    public static readonly InterfaceImageId Background = new(51000, new Size(32, 32));
    public static readonly InterfaceImageId Frame = new(51001, new Size(32, 32));
    public static readonly InterfaceImageId Title = new(51002, new Size(96, 24));
    public static readonly InterfaceImageId Divider = new(51003, new Size(64, 1));
    public static readonly InterfaceImageId Normal = new(51100, new Size(32, 32));
    public static readonly InterfaceImageId Attack = new(51101, new Size(32, 32));
    public static readonly InterfaceImageId Talk = new(51102, new Size(32, 32));
    public static readonly InterfaceImageId PickUp = new(51103, new Size(32, 32));
    public static readonly InterfaceImageId Target = new(51200, new Size(64, 40));

    internal static IEnumerable<InterfaceImageId> All =>
        [Background, Frame, Title, Divider, Normal, Attack, Talk, PickUp, Target];
}
