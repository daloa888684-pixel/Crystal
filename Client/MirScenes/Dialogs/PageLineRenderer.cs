using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Client.MirControls;
using static Client.MirScenes.ClientPageLayout;

namespace Client.MirScenes.Dialogs;

internal static class PageLineRenderer
{
    internal static void Apply(Page page, string title, int lineNumber, string source, MirLabel label,
        List<MirLabel> buttons, Action<Part, Point> add)
    {
        int first = buttons.Count;
        source ??= string.Empty;
        try
        {
            Line line = Compose(page, source, NPCDialog.GetDisplayNameForLink);
            foreach (var part in line.Parts)
            {
                string prefix = line.Text[..part.Start];
                Point offset;
                if (part.Kind is Kind.Monster or Kind.Item or Kind.Npc)
                    offset = NPCDialog.CalculateLinkOffset(prefix, label);
                else
                {
                    Size size = TextRenderer.MeasureText(CMain.Graphics, prefix + " ", label.Font,
                        label.Size, TextFormatFlags.TextBoxControl);
                    offset = new Point(size.Width - (page == Page.Notice ? 11 : 10), 0);
                }
                add(part, new Point(label.Location.X + offset.X, label.Location.Y + offset.Y));
            }
            label.Text = line.Text;
        }
        catch (Exception ex)
        {
            for (int j = buttons.Count - 1; j >= first; j--)
            {
                var button = buttons[j];
                buttons.RemoveAt(j);
                button.Dispose();
            }
            label.Text = source;
            string origin = page switch
            {
                Page.Npc => $"NPC {MapControl.GetObject(GameScene.NPCID)?.Name ?? title}（编号 {GameScene.NPCID}）",
                Page.Notice => $"登录公告 {title}",
                _ => $"任务 {title}"
            };
            CMain.SaveError($"文字显示异常｜{origin} 第 {lineNumber} 行，已显示原文。{ex.GetType().Name}：{ex.Message}");
        }
    }

    internal static void OpenWeb(string link)
    {
        if (!IsWebAddress(link)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = link, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            CMain.SaveError($"打开网页失败：{ex.Message}");
        }
    }
}
