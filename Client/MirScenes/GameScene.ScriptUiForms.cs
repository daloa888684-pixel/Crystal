using Client.MirControls;
using Client.MirGraphics;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    private sealed partial class ScriptUiWindow
    {
        private MirControl CreateFormWidget(ScriptUiWidget definition)
        {
            string[] parts = definition.Text.Split('|',2);
            switch (definition.Kind)
            {
                case ScriptUiForm.Item:
                    if (parts.Length != 2 || !ushort.TryParse(parts[0],out ushort image)) return null;
                    return new ItemPreview(image) { Parent = this, Hint = parts[1] };
                case ScriptUiForm.Progress:
                    var progress = new ProgressWidget { Parent = this };
                    progress.SetProgress(definition.Text);
                    return progress;
                case ScriptUiForm.Input:
                    if (parts.Length != 2 || !int.TryParse(parts[0],out int limit) ||
                        limit is < 1 or > ScriptUiForm.MaxFieldLength) return null;
                    var input = new MirTextBox
                    {
                        Parent = this, Border = true, BorderColour = Color.FromArgb(173,146,105),
                        ForeColour = Color.White, BackColour = Color.FromArgb(26,23,25),
                        Text = ScriptUiForm.CleanInput(parts[1]), CanLoseFocus = true
                    };
                    var native = input.TextBox;
                    native.MaxLength = limit;
                    native.TextChanged += (_,_) =>
                    {
                        string cleaned = ScriptUiForm.CleanInput(native.Text);
                        if (cleaned == native.Text) return;
                        int selectionStart = native.SelectionStart;
                        int selectionLength = native.SelectionLength;
                        native.Text = cleaned;
                        native.Select(selectionStart, selectionLength);
                    };
                    return input;
                case ScriptUiForm.Check:
                    if (parts.Length != 2 || parts[0] is not ("0" or "1")) return null;
                    return new CheckWidget(parts[1],parts[0] == "1") { Parent = this };
                case ScriptUiForm.List:
                    return new ListWidget(definition.Text.Split('|')) { Parent = this };
                default: return null;
            }
        }

        private Dictionary<ushort,string> ReadFormFields()
        {
            var result = new Dictionary<ushort,string>();
            foreach (var pair in widgets)
            {
                if (pair.Value is MirTextBox input) result[pair.Key] = input.Text ?? "";
                else if (pair.Value is CheckWidget check) result[pair.Key] = check.Checked ? "1" : "0";
            }
            return result;
        }

        private sealed class ItemPreview : MirControl
        {
            private readonly ushort image;

            internal ItemPreview(ushort image)
            {
                this.image = image;
                BackColour = Color.FromArgb(44,35,28);
                BorderColour = Color.FromArgb(185,145,85);
                DrawControlTexture = true;
                Border = true;
            }

            protected internal override void DrawControl()
            {
                base.DrawControl();
                if (Size.Width > 8 && Size.Height > 8)
                    Libraries.Items?.Draw(image,DisplayLocation + new Size(4,4),
                        new Size(Size.Width-8,Size.Height-8),Color.White);
            }
        }

        private sealed class ProgressWidget : MirControl
        {
            private readonly MirControl bar;
            private readonly MirLabel caption;
            private int value, maximum = 1;

            internal ProgressWidget()
            {
                DrawControlTexture = true;
                BackColour = Color.FromArgb(25,29,32);
                Border = true;
                BorderColour = Color.FromArgb(107,139,119);
                bar = new MirControl
                {
                    Parent = this, DrawControlTexture = true, NotControl = true,
                    BackColour = Color.FromArgb(31,102,79)
                };
                caption = Text(this,"",true);
                SizeChanged += (_,_) => ArrangeProgress();
            }

            internal void SetProgress(string text)
            {
                var terms = text.Split('/');
                if (terms.Length != 2 || !int.TryParse(terms[0],out value) ||
                    !int.TryParse(terms[1],out maximum) || maximum < 1 || value < 0 || value > maximum)
                {
                    value = 0;
                    maximum = 1;
                }
                caption.Text = $"{value} / {maximum}";
                ArrangeProgress();
            }

            private void ArrangeProgress()
            {
                bar.Size = new Size((int)((long)Size.Width * value / maximum),Size.Height);
                bar.Visible = bar.Size.Width > 0;
                caption.Size = Size;
            }
        }

        private sealed class CheckWidget : MirControl
        {
            private readonly MirLabel label;
            private readonly string caption;
            internal bool Checked { get; private set; }

            internal CheckWidget(string caption,bool initial)
            {
                this.caption = caption;
                Checked = initial;
                BackColour = Color.FromArgb(60,48,38);
                Border = true;
                BorderColour = Color.FromArgb(140,113,76);
                DrawControlTexture = true;
                label = Text(this,"",false);
                label.Location = new Point(5,4);
                SizeChanged += (_,_) => label.Size = new Size(Math.Max(1,Size.Width-8),Math.Max(1,Size.Height-5));
                Click += (_,_) => { Checked = !Checked; RenderValue(); };
                RenderValue();
            }

            private void RenderValue() => label.Text = (Checked ? "[√] " : "[  ] ") + caption;
        }

        private sealed class ListWidget : MirControl
        {
            private readonly string[] items;
            private readonly MirLabel rows;
            private int offset;

            internal ListWidget(string[] items)
            {
                this.items = items;
                DrawControlTexture = true;
                BackColour = Color.FromArgb(28,34,39);
                Border = true;
                BorderColour = Color.FromArgb(127,140,144);
                rows = Text(this,"",false);
                rows.Location = new Point(5,3);
                SizeChanged += (_,_) => RenderRows(0);
                MouseWheel += (_,e) => RenderRows(e.Delta < 0 ? 1 : -1);
            }

            private void RenderRows(int direction)
            {
                int visible = Math.Max(1,(Size.Height-6)/17);
                offset = Math.Clamp(offset+direction,0,Math.Max(0,items.Length-visible));
                rows.Size = new Size(Math.Max(1,Size.Width-10),Math.Max(1,Size.Height-6));
                rows.Text = string.Join(Environment.NewLine,items.Skip(offset).Take(visible));
            }
        }
    }
}
