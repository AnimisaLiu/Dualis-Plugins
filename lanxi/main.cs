using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using DSPlugin;

namespace Lanxi
{
    public sealed class Companion : IPluginV2, IPluginUi, IHealth
    {
        IPluginHostV2 host;
        string dir;
        Pet pet;
        Timer watcher;
        bool lastKnownEnabled = true;
        volatile bool stopped;

        Rectangle btnSummon;
        Rectangle btnPeek;
        Rectangle btnChat;

        public IEnumerable<PluginTool> Tools { get { return new PluginTool[0]; } }
        public IEnumerable<PluginCmd> Commands { get { return new PluginCmd[0]; } }

        public void Init(IPluginHost h)
        {
            host = h as IPluginHostV2;
            if (host == null) return;
            dir = Path.Combine(host.AppDir, "plugin", host.PluginId);
            StartOnUi();
        }

        public void OnTick(DateTime now)
        {
            // Config changes apply smoothly via OnTick check or manual UI actions
        }

        void StartOnUi()
        {
            Form f = host.Form as Form;
            if (f == null || f.IsDisposed || f.Disposing || stopped) return;
            if (f.InvokeRequired)
            {
                f.BeginInvoke((Action)StartPet);
                return;
            }
            StartPet();
        }

        void StartPet()
        {
            if (stopped || host == null || (pet != null && !pet.IsDisposed)) return;
            pet = new Pet(host, dir);
            try { pet.Show(); }
            catch { pet.Dispose(); pet = null; throw; }

            if (watcher == null)
            {
                watcher = new Timer { Interval = 1200 };
                watcher.Tick += CheckEnabledState;
                watcher.Start();
            }
        }

        void CheckEnabledState(object sender, EventArgs e)
        {
            if (stopped || host == null) return;
            bool enabled = IsEnabledFlag();
            if (enabled != lastKnownEnabled)
            {
                lastKnownEnabled = enabled;
                if (pet != null && !pet.IsDisposed)
                {
                    if (enabled)
                    {
                        pet.Bridge.SeedExisting(host.Form);
                        pet.Show();
                    }
                    else
                    {
                        pet.ForgetRequest(null);
                        pet.speech.Hide();
                        if (pet.chat != null) pet.chat.Dismiss();
                        pet.Hide();
                    }
                }
            }
            else if (enabled && pet != null && !pet.IsDisposed)
            {
                pet.ApplyConfig();
            }
        }

        bool IsEnabledFlag()
        {
            try
            {
                string path = Path.Combine(host.AppDir, "plugin", "_enabled.tsv");
                if (!File.Exists(path)) return true;
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string[] cols = lines[i].Split('\t');
                    if (cols.Length >= 2 && string.Equals(cols[0].Trim(), host.PluginId, StringComparison.OrdinalIgnoreCase))
                        return cols[1].Trim() == "1" || cols[1].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }
            return true;
        }

        public int UiHeight() { return 68; }

        public void UiDraw(Graphics g, Rectangle area, int alpha)
        {
            if (alpha <= 5) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            UI.Box(g, area.X, area.Y, area.Width, area.Height - 4, 12,
                Color.FromArgb(Math.Min(230, alpha), 241, 247, 255),
                Color.FromArgb(Math.Min(210, alpha), 191, 219, 254));

            if (pet != null && !pet.IsDisposed && pet.Art != null)
            {
                var st = g.Save();
                using (var clip = UI.Round(area.X + 10, area.Y + 10, 44, 44, 22))
                    g.SetClip(clip);
                pet.Art.Portrait(g, area.X + 32, area.Y + 32, 22f);
                g.Restore(st);
            }

            string title = "蓝汐 · Q版桌面伴游 v3.0";
            string sub = (pet != null && !pet.IsDisposed) ? pet.StatusSummary() : "正在初始化…";
            UI.Text(g, title, area.X + 64, area.Y + 10, Math.Max(80, area.Width - 280), 22, 14f, Color.FromArgb(alpha, 30, 41, 59), true);
            UI.Text(g, sub, area.X + 64, area.Y + 32, Math.Max(80, area.Width - 280), 20, 11.5f, Color.FromArgb(alpha, 100, 116, 139));

            int rx = area.Right - 216;
            int by = area.Y + 16;
            btnChat = new Rectangle(rx, by, 64, 32);
            btnPeek = new Rectangle(rx + 70, by, 68, 32);
            btnSummon = new Rectangle(rx + 144, by, 62, 32);

            UI.Box(g, btnChat.X, btnChat.Y, btnChat.Width, btnChat.Height, 10, Color.FromArgb(alpha, 255, 255, 255), Color.FromArgb(alpha, 191, 219, 254));
            UI.Text(g, "对话", btnChat.X, btnChat.Y, btnChat.Width, btnChat.Height, 12.5f, Color.FromArgb(alpha, 37, 99, 235), true, true);

            UI.Box(g, btnPeek.X, btnPeek.Y, btnPeek.Width, btnPeek.Height, 10, Color.FromArgb(alpha, 37, 99, 235));
            UI.Text(g, "看屏幕", btnPeek.X, btnPeek.Y, btnPeek.Width, btnPeek.Height, 12.5f, Color.FromArgb(alpha, 255, 255, 255), true, true);

            string dockTxt = (pet != null && pet.State.HiddenOnEdge) ? "出来" : "藏边";
            UI.Box(g, btnSummon.X, btnSummon.Y, btnSummon.Width, btnSummon.Height, 10, Color.FromArgb(alpha, 255, 255, 255), Color.FromArgb(alpha, 191, 219, 254));
            UI.Text(g, dockTxt, btnSummon.X, btnSummon.Y, btnSummon.Width, btnSummon.Height, 12.5f, Color.FromArgb(alpha, 30, 41, 59), true, true);
        }

        public bool UiClick(Point p)
        {
            if (pet == null || pet.IsDisposed) StartPet();
            if (pet == null || pet.IsDisposed) return false;

            if (btnChat.Contains(p))
            {
                if (pet.State.HiddenOnEdge) pet.RestoreFromEdge();
                pet.ToggleChat();
                return true;
            }
            if (btnPeek.Contains(p))
            {
                if (pet.State.HiddenOnEdge) pet.RestoreFromEdge();
                pet.BeginRead(false);
                return true;
            }
            if (btnSummon.Contains(p))
            {
                if (pet.State.HiddenOnEdge) pet.RestoreFromEdge();
                else pet.HideToEdge();
                return true;
            }
            return false;
        }

        public bool Ready()
        {
            return pet != null && !pet.IsDisposed && pet.Art != null && pet.Art.AssetsLoaded;
        }

        public string HealthText()
        {
            if (pet == null || pet.IsDisposed) return "蓝汐桌宠未启动";
            if (pet.Art == null || !pet.Art.AssetsLoaded) return "缺少 assets/*.png 立绘素材";
            return pet.StatusSummary();
        }

        public void Shutdown()
        {
            stopped = true;
            Pet p = pet;
            if (p != null) p.Bridge.Stop();
            Action cleanup = delegate
            {
                if (watcher != null)
                {
                    watcher.Stop();
                    watcher.Dispose();
                    watcher = null;
                }
                pet = null;
                if (p == null || p.IsDisposed) return;
                try { p.SaveState(); }
                finally { p.Dispose(); }
            };
            Form owner = host == null ? null : host.Form as Form;
            Control ui = p != null && p.IsHandleCreated ? (Control)p : owner;
            try
            {
                if (ui != null && ui.IsHandleCreated && ui.InvokeRequired) ui.BeginInvoke(cleanup);
                else cleanup();
            }
            catch (InvalidOperationException) { if (owner != null && owner.IsHandleCreated && !owner.IsDisposed) owner.BeginInvoke(cleanup); }
        }
    }
}
