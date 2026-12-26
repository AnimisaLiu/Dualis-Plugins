using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Lanxi
{
    internal sealed partial class Pet
    {
        internal void RenderNow()
        {
            if (IsDisposed || !Visible) return;
            float s = TotalScale;
            Graphics g = BeginFrame(Size);
            if (g == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            if (State.HiddenOnEdge)
            {
                Art.DrawEdgeTail(g, Width, Height, State.EdgeRight, hovered, unreadCount > 0, s);
                if (unreadCount > 0)
                {
                    float bx = State.EdgeRight ? (22f * s) : (Width - 22f * s);
                    Art.DrawNotifyBadge(g, bx, 20f * s, s, unreadCount);
                }
                if (hovered)
                {
                    float pillW = Px(68 * s);
                    float pillH = Px(22 * s);
                    float px = State.EdgeRight ? Width - pillW - 4 : 4;
                    float py = Height - pillH - 2;
                    UI.Box(g, px, py, pillW, pillH, pillH * 0.5f, UI.ToolbarBg, UI.ToolbarRim);
                    UI.Text(g, "点我出来", px, py, pillW, pillH, 11f * s, Color.White, true, true);
                }
            }
            else
            {
                float actElapsed = (float)(DateTime.UtcNow - actStarted).TotalSeconds;
                Art.DrawPet(g, Width, Height, s, act, actElapsed);
                if (unreadCount > 0)
                {
                    float bx = Art.FacingRight ? (Width - 40f * s) : (40f * s);
                    Art.DrawNotifyBadge(g, bx, 52f * s, s, unreadCount);
                }
                if (toolbarAlpha > 0.04f)
                    DrawHoverToolbar(g, s);
            }
            Present(Location, 255);
        }

        void DrawHoverToolbar(Graphics g, float s)
        {
            int alpha = (int)Math.Max(0, Math.Min(240, toolbarAlpha * 240));
            float barW = 196f * s;
            float barH = 34f * s;
            float bx = (Width - barW) * 0.5f;
            float by = 6f * s;

            UI.Box(g, bx, by, barW, barH, barH * 0.5f,
                Color.FromArgb(alpha, 15, 23, 42),
                Color.FromArgb((int)(alpha * 0.7f), 147, 197, 253));

            var glyphs = new[] { GlyphId.Chat, GlyphId.Screen, GlyphId.Play, GlyphId.Hide };
            var tips = new[] { "聊", "看", "走", "藏" };
            for (int i = 0; i < 4; i++)
            {
                float ix = bx + (6f + i * 47f) * s;
                float iy = by + 4f * s;
                float iw = 43f * s;
                float ih = 26f * s;
                if (hoverTool == i)
                    UI.Box(g, ix, iy, iw, ih, ih * 0.5f, Color.FromArgb(alpha, 37, 99, 235));
                Color c = Color.FromArgb(alpha, 240, 248, 255);
                if (i == 1 && !VisionOn) c = Color.FromArgb(alpha, 148, 163, 184);
                UI.Glyph(g, glyphs[i], ix + 12f * s, iy + ih * 0.5f, c, 13f * s);
                UI.Text(g, tips[i], ix + 18f * s, iy, 23f * s, ih, 11.5f * s, c, true, true);
            }
        }

        int HitToolbar(Point pt)
        {
            if (State.HiddenOnEdge || toolbarAlpha < 0.2f) return -1;
            float s = TotalScale;
            float barW = 196f * s;
            float barH = 34f * s;
            float bx = (Width - barW) * 0.5f;
            float by = 6f * s;
            if (pt.Y < by - 4f * s || pt.Y > by + barH + 8f * s || pt.X < bx || pt.X > bx + barW) return -1;
            int idx = (int)((pt.X - bx - 4f * s) / (47f * s));
            return (idx >= 0 && idx < 4) ? idx : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pointerDown = true;
                dragging = false;
                dragStartScreen = Cursor.Position;
                dragStartForm = Location;
                prevDragScreen = dragStartScreen;
                prevDragTime = DateTime.UtcNow;
                autoSlept = false;
                Motion.CancelAutonomous(Art);
            }
            else if (e.Button == MouseButtons.Right)
            {
                UpdateMenuChecks();
                menu.Show(Cursor.Position);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            hovered = true;
            if (!pointerDown)
            {
                int th = HitToolbar(e.Location);
                hoverTool = th;
                Cursor = (th >= 0 || State.HiddenOnEdge) ? Cursors.Hand : Cursors.Default;
                base.OnMouseMove(e);
                return;
            }

            Point cur = Cursor.Position;
            int dx = cur.X - dragStartScreen.X;
            int dy = cur.Y - dragStartScreen.Y;
            if (!dragging && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5))
            {
                dragging = true;
                speech.Hide();
                if (!State.HiddenOnEdge) SetAct(Act.Drag, 0f);
            }

            if (dragging)
            {
                if (State.HiddenOnEdge)
                {
                    Rectangle area = Screen.FromPoint(cur).WorkingArea;
                    int ny = Math.Max(area.Top + 16, Math.Min(area.Bottom - Height - 16, dragStartForm.Y + dy));
                    Location = new Point(Location.X, ny);
                }
                else
                {
                    double dtMs = Math.Max(8.0, (DateTime.UtcNow - prevDragTime).TotalMilliseconds);
                    float vx = (float)((cur.X - prevDragScreen.X) * (16.0 / dtMs));
                    float vy = (float)((cur.Y - prevDragScreen.Y) * (16.0 / dtMs));
                    Art.SetDragTilt(vx, vy);
                    if (Math.Abs(vx) > 2.5f) Art.SetFacing(vx >= 0);
                    prevDragScreen = cur;
                    prevDragTime = DateTime.UtcNow;

                    Location = ClampToWorkingArea(dragStartForm.X + dx, dragStartForm.Y + dy, Width, Height);
                    if (chat != null && chat.Visible) chat.Place();
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !pointerDown) return;
            pointerDown = false;

            if (dragging)
            {
                dragging = false;
                Art.SetDragTilt(0f, 0f);
                if (State.HiddenOnEdge)
                {
                    State.EdgeY = Location.Y;
                    SaveState();
                    return;
                }

                Rectangle area = Screen.FromHandle(Handle).WorkingArea;
                if (Location.X <= area.Left + 8)
                {
                    HideToEdge(false);
                    return;
                }
                if (Location.X + Width >= area.Right - 8)
                {
                    HideToEdge(true);
                    return;
                }

                int floorY = area.Bottom - Height;
                if (floorY - Location.Y > 8 && floorY - Location.Y <= Px(340 * TotalScale))
                {
                    SetAct(Act.Idle, 0f);
                    Motion.StartDrop(Location.Y, floorY);
                    return;
                }

                State.PetX = Location.X;
                State.PetY = Location.Y;
                SaveState();
                Art.Impulse(1.16f, 0.84f, -14f);
                SetAct(Act.Idle, 0f);
                return;
            }

            if (State.HiddenOnEdge)
            {
                if (unreadCount > 0)
                {
                    ClearUnread();
                    FocusHostWindow();
                }
                else
                {
                    RestoreFromEdge();
                }
                return;
            }

            if (unreadCount > 0)
            {
                float s = TotalScale;
                float bx = Art.FacingRight ? (Width - 40f * s) : (40f * s);
                float by = 52f * s;
                if (Math.Abs(e.X - bx) <= 18f * s && Math.Abs(e.Y - by) <= 18f * s)
                {
                    ClearUnread();
                    FocusHostWindow();
                    return;
                }
            }

            int tb = HitToolbar(e.Location);
            if (tb >= 0)
            {
                switch (tb)
                {
                    case 0: ToggleChat(); break;
                    case 1: BeginRead(false); break;
                    case 2: Motion.TriggerWalkNow(this, Art, TotalScale, Location); break;
                    case 3: HideToEdge(); break;
                }
                return;
            }

            HandleSpriteClick(e.Location);
            base.OnMouseUp(e);
        }

        void HandleSpriteClick(Point pt)
        {
            if (act == Act.Sleep)
            {
                autoSlept = false;
                SetAct(Act.Talk, 2.0f);
                Art.Impulse(1.08f, 0.92f, -6f);
                Say("唔嗯…被主人点醒啦，早安~");
                return;
            }

            float nx = pt.X / (float)Width;
            float ny = pt.Y / (float)Height;
            bool hitTail = Art.FacingRight ? (nx < 0.37f) : (nx > 0.63f);

            if (ny < 0.60f)
            {
                PatHead();
            }
            else if (hitTail && ny >= 0.58f)
            {
                PokeTail();
            }
            else
            {
                double since = (DateTime.UtcNow - lastBodyClickAt).TotalMilliseconds;
                lastBodyClickAt = DateTime.UtcNow;
                if (since > 0 && since < 360.0)
                {
                    lastBodyClickAt = DateTime.MinValue;
                    Art.Impulse(1.12f, 0.88f, -8f);
                    Art.SpawnBurst(1, 5, LogicalW * 0.5f, LogicalH * 0.45f);
                    Interact(Act.Flip, "看本鲸的空中转体三百六十度~ 咻！");
                    return;
                }
                PokeBody();
            }
        }

        void BuildContextMenu()
        {
            menu.Items.Add("🔔 查看主动消息", null, delegate { ClearUnread(); FocusHostWindow(); });
            menu.Items.Add("💬 打开桌宠聊天窗", null, delegate { ToggleChat(); });
            menu.Items.Add("👀 看看主人在干嘛 (全屏)", null, delegate { BeginRead(false); });
            menu.Items.Add("👆 凑近屏幕戳一戳", null, delegate { StartPokeGlass(); });
            menu.Items.Add("🐾 出来散步溜达", null, delegate
            {
                if (State.HiddenOnEdge) RestoreFromEdge();
                else Motion.TriggerWalkNow(this, Art, TotalScale, Location);
            });
            menu.Items.Add("🏠 打开 Dualis 主对话", null, delegate { ClearUnread(); FocusHostWindow(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("🐾 自由走动 (开启)", null, delegate
            {
                State.WalkDisabled = !State.WalkDisabled;
                if (State.WalkDisabled) Motion.CancelAutonomous(Art);
                SaveState();
            });
            menu.Items.Add("🐋 藏到桌边 / 回到桌面", null, delegate { if (State.HiddenOnEdge) RestoreFromEdge(); else HideToEdge(); });
            menu.Items.Add("💤 打盹 / 叫醒", null, delegate { Nap(); });
            menu.Items.Add("⏱️ 专注 25 分钟", null, delegate { StartFocus(); });
        }

        void UpdateMenuChecks()
        {
            menu.Items[0].Visible = unreadCount > 0;
            menu.Items[0].Text = string.Format("🔔 查看未读消息 ({0})：{1}", unreadCount, lastAlertPreview);
            menu.Items[7].Text = State.WalkDisabled ? "🐾 自由走动 (已暂停)" : "🐾 自由走动 (开启)";
            menu.Items[8].Text = State.HiddenOnEdge ? "✨ 回到桌面" : "🐋 藏到屏幕边缘 (只露尾巴)";
            menu.Items[9].Text = Sleeping ? "☀️ 叫醒蓝汐" : "💤 小睡一会儿";
            menu.Items[10].Text = Focusing ? ("⏹️ 结束专注 (" + FocusTime + ")") : "⏱️ 专注 25 分钟";
        }

        internal void ToggleChat()
        {
            ClearUnread();
            if (chat == null || chat.IsDisposed)
                chat = new ChatWindow(this);
            if (chat.Visible) chat.Dismiss();
            else chat.Open();
        }

        internal void FocusHostWindow()
        {
            try
            {
                Form f = Host.Form as Form;
                if (f != null && !f.IsDisposed)
                {
                    if (f.WindowState == FormWindowState.Minimized)
                        f.WindowState = FormWindowState.Normal;
                    f.Show();
                    f.Activate();
                }
            }
            catch { }
        }
    }
}
