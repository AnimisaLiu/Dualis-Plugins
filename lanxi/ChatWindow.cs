using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Lanxi
{
    internal sealed class ChatWindow : Form
    {
        sealed class ChatLine
        {
            internal bool Mine;
            internal string Text;
            internal RectangleF Box;
        }

        const int W = 354;
        const int H = 440;
        const int TopY = 104;
        const int BottomY = 312;

        static readonly string[] Actions = new[] { "看全屏", "戳屏幕", "后空翻", "小睡" };
        static readonly GlyphId[] Icons = new[] { GlyphId.Screen, GlyphId.Play, GlyphId.Heart, GlyphId.Moon };

        readonly Pet pet;
        readonly List<ChatLine> lines = new List<ChatLine>();
        sealed class CompositionEdit : TextBox
        {
            internal bool Composing;
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x010D) Composing = true;
                else if (m.Msg == 0x010E) Composing = false;
                base.WndProc(ref m);
            }
        }
        readonly CompositionEdit edit = new CompositionEdit();
        readonly ToolTip hint = new ToolTip();

        float scale = 1f;
        int hover = -1;
        float scroll;
        float maxScroll;
        DateTime clearUntil = DateTime.MinValue;
        string notice = "";
        DateTime noticeUntil = DateTime.MinValue;
        Font inputFont;
        bool composing;
        bool seededFromMain;

        bool dragging;
        Point dragStartScreen;
        Point dragStartForm;

        internal ChatWindow(Pet owner)
        {
            pet = owner;
            scale = Layer.Dpi(this);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = UI.Paper;
            Size = new Size(Layer.Px(W * scale), Layer.Px(H * scale));

            using (var p = UI.Round(0, 0, Width, Height, Layer.Px(22 * scale)))
                Region = new Region(p);

            inputFont = UI.Font(14f * scale, false);
            edit.BorderStyle = BorderStyle.None;
            edit.Multiline = true;
            edit.BackColor = Color.White;
            edit.ForeColor = UI.Ink;
            edit.Font = inputFont;
            edit.SetBounds(Layer.Px(26 * scale), Layer.Px(379 * scale), Layer.Px(256 * scale), Layer.Px(38 * scale));
            edit.KeyDown += OnEditKeyDown;
            Controls.Add(edit);

            lines.Add(new ChatLine { Mine = false, Text = "主人找蓝汐啦~ 这里的对话和 Dualis 主对话页完全同步（自动略过表情包，直接播放语音）！" });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x010D) composing = true;
            else if (m.Msg == 0x010E) composing = false;
            base.WndProc(ref m);
        }

        internal void Open()
        {
            if (!seededFromMain)
            {
                seededFromMain = true;
                var recent = pet.Bridge.ReadRecentCleanHistory(pet.Host.Form, 10);
                if (recent.Count > 0)
                {
                    lines.Clear();
                    for (int i = 0; i < recent.Count; i++)
                    {
                        lines.Add(new ChatLine
                        {
                            Mine = recent[i].Kind == BridgeEventKind.UserText,
                            Text = recent[i].Text
                        });
                    }
                }
            }
            Place();
            Show();
            BringToFront();
            edit.Focus();
            Invalidate();
        }

        internal void Dismiss()
        {
            Hide();
        }

        internal void Place()
        {
            Rectangle area = Screen.FromHandle(pet.Handle).WorkingArea;
            int x = pet.Right + 10;
            if (x + Width > area.Right) x = pet.Left - Width - 10;
            if (x < area.Left) x = Math.Max(area.Left + 8, (area.Left + area.Right - Width) / 2);
            int y = Math.Max(area.Top + 12, Math.Min(area.Bottom - Height - 12, pet.Bottom - Height));
            Location = new Point(x, y);
        }

        internal void Add(bool mine, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            lines.Add(new ChatLine { Mine = mine, Text = text });
            if (lines.Count > 60) lines.RemoveAt(0);
            scroll = 0;
            Invalidate();
        }

        void Banner(string message)
        {
            notice = message;
            noticeUntil = DateTime.UtcNow.AddSeconds(2.6);
            Invalidate();
        }

        void OnEditKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift && !composing && !edit.Composing)
            {
                e.SuppressKeyPress = true;
                Submit(false);
            }
            else if (e.KeyCode == Keys.Escape && !composing && !edit.Composing)
            {
                e.SuppressKeyPress = true;
                Dismiss();
            }
        }

        internal static string SubmissionAction(bool busy, bool stopButton, string draft)
        {
            if (busy && (stopButton || string.IsNullOrWhiteSpace(draft))) return "stop";
            if (string.IsNullOrWhiteSpace(draft)) return "none";
            return busy ? "replace" : "send";
        }

        void Submit(bool stopButton)
        {
            string text = edit.Text.Trim();
            string action = SubmissionAction(pet.Busy, stopButton, text);
            if (action == "stop") { pet.ForgetRequest("已停止等待"); return; }
            if (action == "none") return;
            edit.Clear();
            if (action == "replace") pet.ReplaceAndSend(text);
            else pet.Send(text);
            edit.Focus();
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Dismiss();
            }
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale, scale);

            UI.Box(g, 0, 0, W - 1, H - 1, 22, UI.Paper, UI.Rim);

            var hdrClip = g.Save();
            g.SetClip(new Rectangle(1, 1, W - 2, 102));
            using (var grad = new LinearGradientBrush(new Rectangle(1, 0, W, 103), Color.FromArgb(216, 237, 255), UI.Paper, 90f))
                g.FillRectangle(grad, 0, 0, W, 103);
            g.Restore(hdrClip);

            UI.Box(g, 17, 15, 48, 48, 24, Color.White, UI.Rim);
            var porClip = g.Save();
            using (var path = UI.Round(18, 16, 46, 46, 23)) g.SetClip(path);
            pet.Art.Portrait(g, 41, 40, 23f);
            g.Restore(porClip);

            UI.Box(g, 52, 51, 12, 12, 6, pet.Sleeping ? UI.Muted : UI.Mint, Color.White);
            UI.Text(g, "蓝汐", 75, 14, 64, 26, 18, UI.Ink, true);
            string status = pet.Busy ? "正在看/想…" : pet.Focusing ? ("专注中  " + pet.FocusTime) : pet.Eating ? "啃白饭团中…" : pet.Sleeping ? "做梦中…" : "趴在桌面陪伴中";
            UI.Text(g, status, 75, 40, 140, 22, 12, UI.Muted);

            var topGlyphs = new[] { GlyphId.Chat, GlyphId.Clock, GlyphId.Clear, GlyphId.Close };
            for (int i = 0; i < 4; i++)
            {
                int x = 200 + i * 36;
                bool active = hover == i || (i == 1 && pet.Focusing);
                if (active) UI.Box(g, x - 15, 22, 30, 30, 15, Color.White, UI.Rim);
                Color ic = (i == 1 && pet.Focusing) ? UI.Mint : (i == 0 ? UI.Blue : UI.Muted);
                UI.Glyph(g, topGlyphs[i], x, 37, ic, 18);
            }

            if (DateTime.UtcNow < clearUntil)
                UI.Text(g, "再点一次垃圾桶，清空本次桌宠对话", 19, 66, 320, 30, 13, UI.Pink, true, true);
            else if (DateTime.UtcNow < noticeUntil)
                UI.Text(g, notice, 19, 66, 320, 30, 13, UI.Blue, true, true);
            else
            {
                Meter(g, 19, pet.State.Fullness, pet.Eating ? "开饭中" : "饱腹", GlyphId.Food, UI.Blue);
                Meter(g, 186, pet.State.Hearts, "亲密", GlyphId.Heart, UI.Pink);
            }

            DrawLines(g);

            Color btnBg = Color.FromArgb(239, 246, 255);
            for (int i = 0; i < 4; i++)
            {
                float x = 17 + 81 * i;
                bool active = hover == 4 + i;
                UI.Box(g, x, 322, 76, 35, 12, active ? UI.Blue : btnBg, active ? UI.Blue : UI.Rim);
                Color ink = active ? Color.White : (i == 0 && !pet.VisionOn ? UI.Muted : UI.Blue);
                bool wake = i == 3 && pet.Sleeping;
                UI.Glyph(g, wake ? GlyphId.Sun : Icons[i], x + 17, 339, ink, 16);
                UI.Text(g, wake ? "叫醒" : Actions[i], x + 28, 322, 44, 34, 13, ink, true, true);
            }

            UI.Box(g, 16, 370, 322, 54, 17, Color.White, edit.Focused ? Color.FromArgb(114, 163, 247) : UI.Rim);
            UI.Box(g, 292, 378, 38, 38, 14, hover == 8 ? UI.Ink : UI.Blue);
            UI.Glyph(g, pet.Busy ? GlyphId.Stop : GlyphId.Send, 311, 397, Color.White, 20);
        }

        void Meter(Graphics g, float x, int value, string title, GlyphId icon, Color c)
        {
            UI.Glyph(g, icon, x + 9, 82, c, 17);
            UI.Text(g, title + " " + value, x + 22, 68, 62, 27, 12, UI.Muted);
            UI.Box(g, x + 84, 79, 63, 6, 3, Color.FromArgb(219, 230, 249));
            if (value > 0) UI.Box(g, x + 84, 79, 0.63f * value, 6, 3, c);
        }

        void DrawLines(Graphics g)
        {
            var st = g.Save();
            g.SetClip(new Rectangle(8, TopY, 338, BottomY - TopY));
            using (var font = UI.Font(14f, false))
            using (var fmt = new StringFormat(StringFormatFlags.MeasureTrailingSpaces))
            {
                float height = 0;
                foreach (var l in lines)
                {
                    SizeF size = g.MeasureString(l.Text, font, 248, fmt);
                    float w = Math.Min(278, (float)Math.Ceiling(size.Width) + 28);
                    float h = (float)Math.Ceiling(size.Height) + 18;
                    l.Box = new RectangleF(l.Mine ? W - 18 - w : 18, height, w, h);
                    height += h + 10;
                }
                if (pet.Busy) height += 30;
                maxScroll = Math.Max(0, height - 10 - (BottomY - TopY));
                scroll = Math.Min(maxScroll, Math.Max(0, scroll));
                float offset = TopY - maxScroll + scroll;
                foreach (var l in lines)
                {
                    var b = l.Box;
                    b.Y += offset;
                    l.Box = b;
                    if (b.Bottom < TopY || b.Y > BottomY) continue;
                    UI.Box(g, b.X, b.Y, b.Width, b.Height, 14, l.Mine ? UI.Blue : Color.White, l.Mine ? UI.Blue : UI.Rim);
                    using (var brush = new SolidBrush(l.Mine ? Color.White : UI.Ink))
                        g.DrawString(l.Text, font, brush, new RectangleF(b.X + 12, b.Y + 9, 250, b.Height - 10), fmt);
                }
                if (pet.Busy) UI.Text(g, "蓝汐正在看屏幕 / 思考…", 23, offset + height - 30, 260, 24, 13, UI.Blue);
                if (maxScroll > 0)
                {
                    float bar = Math.Max(15, 204f * 204f / height);
                    UI.Box(g, 345, TopY + (204f - bar) * (1f - scroll / maxScroll), 3, bar, 2, UI.Rim);
                }
            }
            g.Restore(st);
        }

        int Hit(float x, float y)
        {
            if (y >= 18 && y < 56 && x >= 182 && x < 326) return (int)((x - 182) / 36); // 0..3 top buttons
            if (y >= 375 && y < 420 && x >= 286 && x <= 334) return 8; // send/stop
            if (y >= 322 && y <= 357 && x >= 17 && x < 337) return 4 + (int)((x - 17) / 81); // 4..7 action buttons
            if (y >= TopY && y <= BottomY && lines.Exists(l => l.Box.Contains(x, y))) return 9;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            float y = e.Y / scale;
            if (e.Button == MouseButtons.Left && y < 64 && Hit(e.X / scale, y) < 0)
            {
                dragging = true;
                dragStartScreen = Cursor.Position;
                dragStartForm = Location;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                Point cur = Cursor.Position;
                Location = new Point(dragStartForm.X + cur.X - dragStartScreen.X, dragStartForm.Y + cur.Y - dragStartScreen.Y);
                return;
            }

            int i = Hit(e.X / scale, e.Y / scale);
            if (hover != i)
            {
                hover = i;
                Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
                string msg = i == 0 ? "回到 Dualis 主对话页" :
                    i == 1 ? (pet.Focusing ? "提前结束专注" : "专注 25 分钟") :
                    i == 2 ? "清空桌宠聊天" :
                    i == 3 ? "收起面板" :
                    i == 4 ? "一键截全屏给蓝汐看" :
                    i == 5 ? "让蓝汐凑近屏幕戳一戳" :
                    i == 8 ? (pet.Busy ? "停止等待" : "发送 (Enter)") :
                    i == 9 ? "单击复制这条消息" : "";
                hint.SetToolTip(this, msg);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            scroll = Math.Max(0, Math.Min(maxScroll, scroll + e.Delta * 0.45f));
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            float x = e.X / scale, y = e.Y / scale;
            int i = Hit(x, y);
            if (i != 2) clearUntil = DateTime.MinValue;
            if (pet.Busy && (i == 4 || i == 5 || i == 6 || i == 7))
            {
                Banner("等蓝汐说完这句，或点右侧方块停止");
                return;
            }

            switch (i)
            {
                case 0: pet.FocusHostWindow(); break;
                case 1: pet.StartFocus(); break;
                case 2:
                    if (DateTime.UtcNow < clearUntil)
                    {
                        clearUntil = DateTime.MinValue;
                        pet.ClearChat();
                        lines.Clear();
                        edit.Clear();
                        Add(false, "好哒，我们从这里重新开始聊~");
                    }
                    else clearUntil = DateTime.UtcNow.AddSeconds(3);
                    break;
                case 3: Dismiss(); return;
                case 4:
                    pet.BeginRead(false, edit.Text.Trim());
                    if (edit.Text.Trim().Length > 0) edit.Clear();
                    break;
                case 5:
                    pet.StartPokeGlass();
                    break;
                case 6:
                    pet.Interact(Act.Flip, "看本鲸的三百六十度旋转~ 咻！");
                    break;
                case 7:
                    pet.Nap();
                    break;
                case 8: Submit(true); break;
                case 9:
                    var line = lines.Find(l => l.Box.Contains(x, y));
                    try { if (line != null) { Clipboard.SetText(line.Text); Banner("已复制这条消息"); } }
                    catch (ExternalException) { Banner("剪贴板正忙，稍后再试"); }
                    break;
            }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hint.Dispose();
                if (inputFont != null) { inputFont.Dispose(); inputFont = null; }
            }
            base.Dispose(disposing);
        }
    }
}
