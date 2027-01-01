/// <summary>脚本面板能挂在哪些窗口上，编号照 GOM 的 AddDlg（claude/script-panels）。</summary>
public static class ScriptPanelPlace
{
    public const byte Screen = 0, Character = 1, Equipment = 2, State = 4, Attributes = 5, Skills = 7, Bag = 9,
        ChatLeft = 10, ChatRight = 11, Shop = 12, Inspect = 13, BigMap = 17;

    public const string Names = "0 屏幕、1 人物框、2 装备、4 状态、5 属性、7 技能、9 包裹、10 聊天框左边、11 聊天框右边、12 商铺、13 查看别人的人物框、17 大地图";

    public static bool Supported(byte place) => place is Screen or Character or Equipment or State or Attributes or Skills or Bag or
        ChatLeft or ChatRight or Shop or Inspect or BigMap;
}
