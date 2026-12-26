using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Threading;
using DSPlugin;

public partial class YuyuShopPlugin
{
    static partial class TableArt
    {
        static void Board(Graphics g, CardTableView v, int noticeSpace)
        {
            bool inn = Tavern(v);
            bool hasTarget = inn && !string.IsNullOrWhiteSpace(v.TargetRank);
            Scene(g,inn);
            Line(g,inn ? "M I S T   H A R B O R" : "M O O N T I D E    /    2 1",16,
                Accent(inn),43,19,hasTarget ? 212 : 363,24,StringAlignment.Near,true,"Segoe UI");
            Line(g,Caption(v),48,Milk,39,44,hasTarget ? 212 : 312,70);
            Line(g,v.Subtitle,24,Milk,42,116,hasTarget ? 212 : 305,39,StringAlignment.Near,false);
            if (hasTarget) DrawTargetBadge(g, v.TargetRank);
            using (var felt = MakeRoundPath(new RectangleF(22,166,716,502+noticeSpace),34))
            using (var bg = new LinearGradientBrush(new Rectangle(22,164,716,508+noticeSpace),
                A(238,Felt(inn)), A(245,FeltShade(inn)), 68f))
            using (var rim = new Pen(A(204,Gold),2.3f))
            using (var stitch = MakeRoundPath(new RectangleF(31,175,698,484+noticeSpace),26))
            using (var thread = new Pen(A(87,Milk),1f) { DashPattern = new[]{ 5f,5f } })
            {
                g.FillPath(bg,felt);
                g.DrawPath(rim,felt);
                g.DrawPath(thread,stitch);
            }
            if (noticeSpace > 0) HandNotice(g,v.PrivateHandNotice);
            TableEtching(g,inn,noticeSpace);
            bool hasSeatStrip = inn && v.Seats != null && v.Seats.Length >= 2;
            if (hasSeatStrip)
                DrawSeatStrip(g, v.Seats, noticeSpace);
            else
            {
                float seam = 417+noticeSpace;
                Stroke(g,A(99,Milk),1.4f,57,seam,351,seam);
                Stroke(g,A(99,Milk),1.4f,409,seam,703,seam);
                Star(g,Gold,380,seam,11);
                Disk(g,Gold,363,seam,2);
                Disk(g,Gold,397,seam,2);
            }
            Row(g,v,false,noticeSpace);
            Row(g,v,true,noticeSpace);
            if (!string.IsNullOrWhiteSpace(v.Status))
            {
                using (var strip = MakeRoundPath(new RectangleF(23,688+noticeSpace,714,67),19))
                using (var b = new LinearGradientBrush(new Rectangle(22,688+noticeSpace,718,70),
                    C(inn ? 0x2e3969 : 0x17465c), Ground(inn),20f))
                using (var trim = new Pen(A(164,inn ? Gold : Accent(false)),1.35f))
                {
                    g.FillPath(b,strip);
                    g.DrawPath(trim,strip);
                }
                bool hasReveal = inn && v.RevealFaces != null && v.RevealFaces.Length > 0;
                if (hasReveal)
                {
                    int shown = Math.Min(3, v.RevealFaces.Length);
                    float cardX = 42f;
                    for (int i = 0; i < shown; i++)
                        DrawMiniRevealCard(g, v.RevealFaces[i],
                            string.IsNullOrEmpty(v.RevealRank) ? v.TargetRank : v.RevealRank,
                            cardX + i * 42f, 697 + noticeSpace);
                    float textX = cardX + shown * 42f + 12f;
                    string summary = string.IsNullOrWhiteSpace(v.RevealOutcome) ? v.Status : v.RevealOutcome;
                    Line(g, summary, 27, Milk, textX, 692 + noticeSpace, 712 - textX, 58, StringAlignment.Center);
                }
                else
                {
                    Star(g,Accent(inn),46,722+noticeSpace,9);
                    Star(g,Accent(inn),714,722+noticeSpace,9);
                    Line(g,v.Status,30,Milk,63,692+noticeSpace,634,58,StringAlignment.Center);
                }
            }
        }

        public static byte[] Result(CardTableView v)
        {
            int noticeSpace = Tavern(v) && !string.IsNullOrWhiteSpace(v.PrivateHandNotice) ? HandNoticeSpace : 0;
            int footer = (string.IsNullOrWhiteSpace(v.Status) ? 679 : 766) + noticeSpace;
            bool usePills = Tavern(v) && v.ActionPills != null && v.ActionPills.Length > 0;
            string hint = Clean(v.Hint);
            using (var f = new Font("Microsoft YaHei UI",25,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var pf = new Font("Microsoft YaHei UI",21,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var b = new SolidBrush(Milk))
            using (var fmt = new StringFormat { Alignment=StringAlignment.Center,
                LineAlignment=StringAlignment.Center, Trimming=StringTrimming.EllipsisCharacter })
            {
                int h = 0;
                List<List<Tuple<string, float>>> pillRows = null;
                if (usePills)
                {
                    using (var sample = NewCardBitmap(1,1))
                    using (var measure = Graphics.FromImage(sample))
                    {
                        Prepare(measure);
                        pillRows = LayoutActionPills(measure, v.ActionPills, pf, 684f);
                    }
                    if (pillRows.Count > 0) h = pillRows.Count * 38 + (pillRows.Count - 1) * 10 + 14;
                }
                else if (hint.Length != 0)
                {
                    using (var sample = NewCardBitmap(1,1))
                    using (var measure = Graphics.FromImage(sample))
                    {
                        Prepare(measure);
                        h = Math.Min(194,12+(int)Math.Ceiling(measure.MeasureString(hint,f,684,fmt).Height));
                    }
                }
                using (var bitmap = NewCardBitmap(Width,footer+h+21))
                using (var g = Graphics.FromImage(bitmap))
                using (var data = new MemoryStream())
                {
                    Prepare(g);
                    DrawConstellationBackdrop(g,Width,bitmap.Height,Chart(Tavern(v)),Accent(Tavern(v)));
                    Board(g,v,noticeSpace);
                    if (usePills && pillRows != null && pillRows.Count > 0)
                    {
                        float py = footer + 6f;
                        const float gapX = 10f, pillH = 38f;
                        foreach (var row in pillRows)
                        {
                            float rowW = -gapX;
                            foreach (var item in row) rowW += item.Item2 + gapX;
                            float px = (Width - rowW) * 0.5f;
                            foreach (var item in row)
                            {
                                bool primary = item.Item1.Contains("出牌") || item.Item1.Contains("质疑");
                                Color fill = primary ? C(0x23345e) : C(0x162445);
                                Color border = primary ? Gold : A(165, C(0x9fb8de));
                                DrawBadgePill(g, item.Item1, 21, fill, border, Milk, px, py, item.Item2, pillH, 14f);
                                px += item.Item2 + gapX;
                            }
                            py += pillH + 10f;
                        }
                    }
                    else if (h>0) g.DrawString(hint,f,b,new RectangleF(38,footer,684,h),fmt);
                    bitmap.Save(data,ImageFormat.Png);
                    return data.ToArray();
                }
            }
        }

        static float Unit(float t) { return Math.Max(0,Math.Min(1,t)); }

        static void Motion(Graphics g, CardTableView v, List<string> visible, int frame)
        {
            bool inn = Tavern(v);
            int n = visible.Count;
            float phase = frame/16f;
            for (int i=0;i<20;i++)
            {
                float x = 39+(i*101)%690;
                float y = 390 - (i*167+phase*108)%227;
                Star(g,A(146,Gold),x,y,4+(float)Math.Cos(i+phase*7)*3);
            }
            for (int i=0;i<n;i++)
            {
                float offset = i-(n-1)*0.5f;
                float t = Unit((frame-0.8f*i)/8.5f);
                float eased = 1-(1-t)*(1-t)*(1-t);
                float flip = Unit((frame-6-0.8f*i)/6.0f);
                float angle = 9*offset*eased-19*(1-eased);
                float x = 147+(233+offset*158)*eased;
                float y = 295+(offset*offset*12-41)*eased-48*(float)Math.Sin(Math.PI*t);
                if (inn)
                {
                    // At the inn the pack opens from the centre like a fan,
                    // unlike the low, staggered deal across the bay table.
                    float spread = (float)Math.Sin(t*Math.PI);
                    x = 380 + offset*166*eased;
                    y = 253 + offset*offset*12 + (1-eased)*43 - 30*spread;
                    angle = offset*(10*eased + 21*spread);
                }
                float sx = (float)Math.Cos(flip*Math.PI);
                float zoom = 0.85f+eased*0.47f;
                GraphicsState state = g.Save();
                g.TranslateTransform(x,y);
                g.RotateTransform(angle);
                g.ScaleTransform(Math.Max(0.035f,Math.Abs(sx))*zoom,zoom);
                Card(g, sx>0 ? "?" : visible[i], inn);
                g.Restore(state);
                if (flip>0.5f)
                {
                    float size = (float)Math.Sin(flip*Math.PI)*19;
                    Star(g,Milk,x+61,y-86,Math.Max(1,size));
                    Star(g,Gold,x-62,y+72,Math.Max(1,size*0.8f));
                }
            }
            float progress = Unit(frame/14f);
            Stroke(g,A(79,Milk),2,265,389,495,389);
            Stroke(g,Accent(inn),3,265,389,265+230*progress,389);
            Star(g,Milk,265+230*progress,389,8);
        }


        // The default GDI+ GIF saver uses a web palette and moving dither.
        // Use one weighted palette across the whole short clip, so the night
        // sky stays still while cards move. No unsafe code or per-pixel GDI.
        static int Bin(int p)
        {
            return ((p >> 9) & 31744) | ((p >> 6) & 992) | ((p >> 3) & 31);
        }

        static void ReadPixels(Bitmap bmp, int[] data)
        {
            var rect = new Rectangle(0,0,bmp.Width,bmp.Height);
            var locked = bmp.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try
            {
                if (locked.Stride != bmp.Width * 4) throw new NotSupportedException();
                System.Runtime.InteropServices.Marshal.Copy(locked.Scan0,data,0,data.Length);
            }
            finally { bmp.UnlockBits(locked); }
        }

        static void IndexFrames(List<Tuple<Bitmap,int>> frames)
        {
            Bitmap first = frames[0].Item1;
            int w = first.Width, h = first.Height;
            var pixels = new int[w*h];
            const int size = 32768;
            var bins = new List<int>();
            var freq = new int[size];
            var r = new int[size]; var g = new int[size]; var b = new int[size];
            foreach (var frame in frames)
            {
                ReadPixels(frame.Item1,pixels);
                foreach (int p in pixels)
                {
                    int k = Bin(p);
                    if (freq[k]++ == 0) bins.Add(k);
                    r[k] += (p >> 16) & 255; g[k] += (p >> 8) & 255; b[k] += p & 255;
                }
            }
            var nearest = new int[size];
            var map = new byte[size];
            int chosen = bins[0];
            foreach (int k in bins)
            {
                r[k] /= freq[k]; g[k] /= freq[k]; b[k] /= freq[k];
                nearest[k] = int.MaxValue;
                freq[k] = 1 + (int)Math.Sqrt(freq[k]);
                if (freq[k] > freq[chosen]) chosen = k;
            }
            var colors = new Color[256];
            for (int i=0;i<colors.Length;i++)
            {
                int top = -1, next = chosen;
                colors[i] = Color.FromArgb(r[chosen],g[chosen],b[chosen]);
                foreach (int k in bins)
                {
                    int dr = r[k]-r[chosen], dg = g[k]-g[chosen], db = b[k]-b[chosen];
                    int dist = dr*dr + dg*dg + db*db;
                    if (dist < nearest[k]) { nearest[k] = dist; map[k] = (byte)i; }
                    int score = nearest[k]*freq[k];
                    if (score > top) { top=score; next=k; }
                }
                chosen=next;
            }
            var indices = new byte[w*h];
            for (int i=0;i<frames.Count;i++)
            {
                var old = frames[i];
                ReadPixels(old.Item1,pixels);
                for (int j=0;j<pixels.Length;j++) indices[j] = map[Bin(pixels[j])];
                var bmp = new Bitmap(w,h,PixelFormat.Format8bppIndexed);
                try
                {
                    var palette = bmp.Palette;
                    colors.CopyTo(palette.Entries,0);
                    bmp.Palette = palette;
                    var bits = bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,bmp.PixelFormat);
                    try
                    {
                        if (bits.Stride != w) throw new NotSupportedException();
                        System.Runtime.InteropServices.Marshal.Copy(indices,0,bits.Scan0,indices.Length);
                    }
                    finally { bmp.UnlockBits(bits); }
                    frames[i] = Tuple.Create(bmp,old.Item2);
                }
                catch { bmp.Dispose(); throw; }
                old.Item1.Dispose();
            }
        }

        public static byte[] Animation(CardTableView v)
        {
            // The animation is a short flourish, not an independent draw.
            // Only the public projection supplied by the game can be flipped.
            var visible = new List<string>();
            if (Tavern(v))
            {
                // Only the bid/target on the table: the count of another
                // player's remaining cards must not look like part of the bid.
                if (v.LeftCards != null)
                    for (int i=0;i<v.LeftCards.Length && i<4;i++) visible.Add(v.LeftCards[i]);
            }
            else
            {
                // Show the newest cards on each side, not a stale opening hand.
                foreach (string[] hand in new[] {v.LeftCards,v.RightCards})
                {
                    if (hand == null) continue;
                    for (int i=Math.Max(0,hand.Length-2);i<hand.Length;i++) visible.Add(hand[i]);
                }
            }
            if (visible.Count == 0) visible.Add("?");
            const int w = 456, h = 252;
            var frames = new List<Tuple<Bitmap,int>>(17);
            try
            {
                using (var scene = NewCardBitmap(w,h))
                {
                    using (var g = Graphics.FromImage(scene))
                    {
                        Prepare(g);
                        g.Clear(Ground(Tavern(v)));
                        g.ScaleTransform(0.6f,0.6f);
                        DrawConstellationBackdrop(g,Width,420,Chart(Tavern(v)),Accent(Tavern(v)));
                        Scene(g,Tavern(v));
                        Line(g,Caption(v),43,Milk,43,29,308,64);
                        Line(g,Tavern(v) ? (visible.Contains("?") ? "雾 港  ·  盖 牌" : "雾 港  ·  翻 牌") : "月 湾  ·  发 牌",24,
                            Accent(Tavern(v)),46,90,333,43);
                        using (var inset = MakeRoundPath(new RectangleF(17,160,726,242),19))
                        using (var bg = new LinearGradientBrush(new Rectangle(17,160,726,242),
                            A(241,Felt(Tavern(v))),A(234,FeltShade(Tavern(v))),90f))
                        using (var rim = new Pen(A(115,Gold),1.35f))
                        {
                            g.FillPath(bg,inset);
                            g.DrawPath(rim,inset);
                        }
                    }
                    for (int i=0;i<17;i++)
                    {
                        Bitmap bmp = (Bitmap)scene.Clone();
                        frames.Add(Tuple.Create(bmp,i==16 ? 135 : 6));
                        using (var g = Graphics.FromImage(bmp))
                        {
                            Prepare(g);
                            g.ScaleTransform(0.6f,0.6f);
                            Motion(g,v,visible,i);
                        }
                    }
                }
                try { IndexFrames(frames); }
                catch (NotSupportedException) { /* Retain the framework palette. */ }
                return EncodeAnimatedGif(frames);
            }
            finally
            {
                foreach (var frame in frames) frame.Item1.Dispose();
            }
        }
    }
}
