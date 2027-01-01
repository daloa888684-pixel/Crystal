using Client.MirControls;
using Client.MirSounds;
using Font = System.Drawing.Font;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// NPC 对话框排版标签（feature: claude/npc-text-layout），写法照 996：
    ///   &lt;Text|x=20|y=40|color=251|size=14|text=文字|link=@页面&gt;
    ///   &lt;Img|x=0|y=0|img=Prguse2/361&gt;（img 也可以是 Data\NpcUI\ 下的 png 文件；bg=1 当整个面板的底图，面板跟着图的大小变）
    ///   &lt;Button|x=..|y=..|nimg=..|pimg=..|mimg=..|text=..|color=..|size=..|link=@页面&gt;（不写 nimg 就画一个深色金边按钮）
    ///   &lt;Layout|x=..|y=..|width=..|height=..|link=@页面&gt; 透明点击区
    ///   &lt;Panel|width=600|height=400|color=..|bcolor=..&gt; 把对话框改成自定大小（雄哥引擎加的）
    /// 补充属性（提示、物品、窗口位置、动画、滚动区、进度条、九宫格）在 NPCDialog.LayoutExtras.cs。
    /// 坐标都是相对对话框左上角。标签拿掉后剩下的文字照原来的方式一行行显示，原来的 &lt;文字/@页面&gt; 等写法不受影响。
    /// </summary>
    public sealed partial class NPCDialog
    {
        private const int DefaultMaximumLines = 8;
        private static readonly Point DefaultClosePos = new Point(413, 3);

        private readonly List<NpcLayoutTag> _layoutTags = new List<NpcLayoutTag>();
        private readonly List<MirControl> _layoutControls = new List<MirControl>();
        private Size _layoutPanelSize = Size.Empty;

        /// <summary>当前页面有排版标签（只有标签、没有普通文字的页面也要显示对话框）。</summary>
        public bool HasLayout => _layoutTags.Count > 0;

        /// <summary>当前页面用了自定面板大小（Panel 或 Img bg=1）。</summary>
        public bool HasCustomPanel => !_layoutPanelSize.IsEmpty;

        private void LayoutClear()
        {
            LayoutWindowReset();
            for (int i = 0; i < _layoutControls.Count; i++)
                if (_layoutControls[i] != null && !_layoutControls[i].IsDisposed)
                    _layoutControls[i].Dispose();

            _layoutControls.Clear();
            _layoutTags.Clear();
            ClearAdvancedControls();
            _layoutPanelSize = Size.Empty;

            DrawImage = true;
            MaximumLines = DefaultMaximumLines;
            CloseButton.Location = DefaultClosePos;
            HelpButton.Visible = true;
            NameLabel.Visible = true;
        }

        /// <summary>新页面进来时调用：把排版标签从文字里拿出来，建好控件。只剩标签的行直接去掉，不占文字行。</summary>
        private void LayoutBegin(List<string> lines)
        {
            LayoutClear();
            if (lines == null || lines.Count == 0)
            {
                LayoutWindowBegin(true);
                return;
            }

            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (!NpcLayout.HasTag(lines[i]) && !NpcAdvancedLayout.HasWidgets(lines[i])) continue;

                List<NpcLayoutTag> tags = new List<NpcLayoutTag>();
                string rest = NpcLayout.Extract(lines[i], tags);
                rest = NpcAdvancedLayout.ExtractWidgets(rest, tags);
                _layoutTags.InsertRange(0, tags);

                if (string.IsNullOrWhiteSpace(rest))
                    lines.RemoveAt(i);
                else
                    lines[i] = rest;
            }

            LayoutWindowBegin(false);
            if (_layoutTags.Count == 0) return;

            //先定面板大小：Panel 或 Img bg=1，后写的算数
            foreach (NpcLayoutTag tag in _layoutTags)
            {
                if (tag.Type == "PANEL")
                {
                    _layoutPanelSize = ClampPanel(new Size(tag.GetInt("width", 440), tag.GetInt("height", 220)));
                }
                else if (tag.Type == "IMG" && tag.GetBool("bg"))
                {
                    Size s = NpcLayoutAssets.GetSize(LayoutImage(tag.Get("img")));
                    int w = tag.GetInt("width", s.Width), h = tag.GetInt("height", s.Height);
                    if (w > 0 && h > 0) _layoutPanelSize = ClampPanel(new Size(w, h));
                }
            }

            if (HasCustomPanel)
            {
                DrawImage = false;
                NameLabel.Visible = false; //自己画的窗口自己写标题，不再叠一个 NPC 名字
                MaximumLines = Math.Max(1, (_layoutPanelSize.Height - 34 - 10) / 18);
            }

            int backIndex = 0;
            LayoutListsBegin();
            foreach (NpcLayoutTag tag in _layoutTags)
            {
                try
                {
                    MirControl control = CreateLayoutControl(tag, ref backIndex);
                    if (control == null) continue;
                    if (!LayoutHook(control, tag)) control.MouseWheel += NPCDialog_MouseWheel;
                    _layoutControls.Add(control);
                }
                catch
                {
                    //写错的标签直接跳过，不让整页出不来
                }
            }
            LayoutListsEnd();
        }

        /// <summary>每次 NewText 最后调用（翻页、滚动也调），把自定面板的大小和按钮位置摆好。</summary>
        private void LayoutApply()
        {
            if (!HasCustomPanel) return;

            int w = _layoutPanelSize.Width, h = _layoutPanelSize.Height;

            UpButton.Visible = false;
            DownButton.Visible = false;
            PositionBar.Visible = false;
            HelpButton.Visible = false;
            CloseButton.Location = new Point(w - 27, 3);
            QuestButton.Location = new Point(w / 2 - 48, h - 30);

            for (int i = 0; i < TextLabel.Length; i++)
                if (TextLabel[i] != null && !TextLabel[i].IsDisposed)
                    TextLabel[i].Size = new Size(w - 16, 20);

            if (BigButtons.Count > 0)
            {
                BigButtonDialog.Location = new Point(1, h);
                Size = new Size(w, h + BigButtonDialog.Size.Height);
            }
            else
                Size = _layoutPanelSize;

            LayoutWindowApply();
        }

        private Size ClampPanel(Size s)
        {
            if (_panel != null) // 挂在屏幕上的常是一个小图标，多大就是多大，不然空白处会挡住地图
                return new Size(Math.Clamp(s.Width, 1, NpcLayout.MaxPanelWidth), Math.Clamp(s.Height, 1, NpcLayout.MaxPanelHeight));
            int w = Math.Min(NpcLayout.MaxPanelWidth, Math.Max(NpcLayout.MinPanelWidth, s.Width));
            int h = Math.Min(NpcLayout.MaxPanelHeight, Math.Max(NpcLayout.MinPanelHeight, s.Height));
            return new Size(w, h);
        }

        private Font LayoutFont(NpcLayoutTag tag, float defaultPoints = 9F)
        {
            FontStyle style = FontStyle.Regular;
            if (tag.GetBool("bold")) style |= FontStyle.Bold;
            if (tag.GetBool("underline")) style |= FontStyle.Underline;
            return new Font(Settings.FontName, NpcLayout.FontPoints(tag.Get("size"), defaultPoints), style);
        }

        private void HookLink(MirControl control, string link)
        {
            if (link == null)
            {
                control.NotControl = true;
                return;
            }

            control.Sound = SoundList.ButtonA;
            //link=@exit 不分大小写，直接关对话框（老写法只认 @Exit）
            if (string.Equals(link, "@exit", StringComparison.OrdinalIgnoreCase) && _panel == null)
                control.Click += (o, e) => Hide();
            else
                control.Click += (o, e) => ButtonClicked(link);
        }

        private MirControl CreateLayoutControl(NpcLayoutTag tag, ref int backIndex)
        {
            int x = tag.GetInt("x"), y = tag.GetInt("y");
            string link = tag.Link;

            switch (tag.Type)
            {
                case "PANEL":
                    {
                        MirControl back = new MirControl
                        {
                            BackColour = NpcLayout.ParseColour(tag.Get("color")) ?? Color.FromArgb(235, 22, 16, 10),
                            DrawControlTexture = true,
                            Border = true,
                            BorderColour = NpcLayout.ParseColour(tag.Get("bcolor")) ?? Color.FromArgb(200, 160, 100),
                            Location = Point.Empty,
                            Size = _layoutPanelSize,
                            NotControl = true,
                        };
                        InsertControl(backIndex++, back);
                        return back;
                    }

                case "IMG":
                    {
                        NpcImageRef image = LayoutImage(tag.Get("img")) ?? LayoutItemImage(tag);
                        if (image == null) return null;

                        bool bg = tag.GetBool("bg");
                        Size size = NpcLayoutAssets.GetSize(image);
                        NpcLayoutImage control = new NpcLayoutImage
                        {
                            Normal = image,
                            Location = bg ? Point.Empty : new Point(x, y),
                            Size = new Size(tag.GetInt("width", size.Width), tag.GetInt("height", size.Height)),
                            Extra = tag,
                        };

                        if (bg)
                        {
                            control.NotControl = true;
                            InsertControl(backIndex++, control);
                        }
                        else
                        {
                            control.Parent = this;
                            HookLink(control, link);
                        }
                        return control;
                    }

                case "TEXT":
                    {
                        string text = tag.Get("text");
                        if (string.IsNullOrEmpty(text)) return null;

                        Color normal = NpcLayout.ParseColour(tag.Get("color")) ?? (link != null ? Color.Yellow : Color.White);
                        Color hover = NpcLayout.ParseColour(tag.Get("hcolor")) ?? Color.Red;
                        Font f = LayoutFont(tag);
                        int width = tag.GetInt("width");

                        MirLabel label = new MirLabel
                        {
                            Parent = this,
                            Location = new Point(x, y),
                            Text = text,
                            Font = f,
                            ForeColour = normal,
                            OutLine = tag.GetBool("outline", true),
                        };

                        if (width > 0)
                        {
                            //写了 width = 超过这个宽度自动换行
                            Size measured = TextRenderer.MeasureText(CMain.Graphics, text, label.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak);
                            label.AutoSize = false;
                            label.DrawFormat = TextFormatFlags.WordBreak;
                            label.Size = new Size(width, tag.GetInt("height", measured.Height + 2));
                        }
                        else
                            label.AutoSize = true;

                        HookLink(label, link);
                        if (link != null)
                        {
                            label.MouseEnter += (o, e) => label.ForeColour = hover;
                            label.MouseLeave += (o, e) => label.ForeColour = normal;
                        }
                        return label;
                    }

                case "BUTTON":
                    {
                        string text = tag.Get("text") ?? string.Empty;
                        NpcImageRef nimg = LayoutImage(tag.Get("nimg") ?? tag.Get("img"));
                        Font f = LayoutFont(tag);
                        MirControl button;

                        if (nimg != null && NpcLayoutAssets.Exists(nimg))
                        {
                            Size size = NpcLayoutAssets.GetSize(nimg);
                            button = new NpcLayoutImage
                            {
                                Normal = nimg,
                                Hover = LayoutImage(tag.Get("mimg")),
                                Pressed = LayoutImage(tag.Get("pimg")),
                                Size = new Size(tag.GetInt("width", size.Width), tag.GetInt("height", size.Height)),
                                Extra = tag,
                            };
                        }
                        else
                        {
                            //没图（或图找不到）：程序画一个按钮，大小按文字算
                            Size measured = string.IsNullOrEmpty(text) ? new Size(40, 14) : TextRenderer.MeasureText(CMain.Graphics, text, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine);
                            button = new NpcLayoutBoxButton
                            {
                                Size = new Size(tag.GetInt("width", Math.Max(60, measured.Width + 16)), tag.GetInt("height", Math.Max(22, measured.Height + 8))),
                            };
                        }

                        button.Location = new Point(x, y);
                        button.Parent = this;
                        if (tag.GetBool("submit"))
                            button.Click += (_, _) => SubmitAdvanced(link);
                        else
                            HookLink(button, link);

                        if (text.Length > 0)
                        {
                            Color normal = NpcLayout.ParseColour(tag.Get("color")) ?? Color.White;
                            Color hover = NpcLayout.ParseColour(tag.Get("hcolor")) ?? normal;
                            MirLabel caption = new MirLabel
                            {
                                Parent = button,
                                AutoSize = false,
                                Location = Point.Empty,
                                Size = button.Size,
                                Text = text,
                                Font = f,
                                ForeColour = normal,
                                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine,
                                NotControl = true,
                            };

                            if (hover != normal)
                            {
                                button.MouseEnter += (o, e) => caption.ForeColour = hover;
                                button.MouseLeave += (o, e) => caption.ForeColour = normal;
                            }
                        }
                        return button;
                    }

                case "LAYOUT":
                    {
                        if (tag.ListName() != null) return CreateLayoutList(tag);
                        if (link == null && tag.Tip() == null && tag.ItemIndex() == 0) return null;
                        MirControl area = new MirControl
                        {
                            Parent = this,
                            Location = new Point(x, y),
                            Size = new Size(Math.Max(1, tag.GetInt("width", 50)), Math.Max(1, tag.GetInt("height", 20))),
                        };
                        HookLink(area, link);
                        return area;
                    }
            }

            return CreateAdvancedControl(tag);
        }
    }
}
