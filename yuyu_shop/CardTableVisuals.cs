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
    internal sealed class CardSeatInfo
    {
        public string Label = "";
        public int Lights, MaxLights = 2, Cards;
        public bool Active, LastActor;
    }

    // This is already a projection for ONE audience. Never put an opponent's
    // hand or undealt cards here. "?" is an opaque back, including in the GIF.
    internal sealed class CardTableView
    {
        public string Theme = "", Title = "", Subtitle = "", Status = "", Hint = "";
        public string LeftLabel = "", RightLabel = "", LeftMeta = "", RightMeta = "";
        public string[] LeftCards = new string[0], RightCards = new string[0];
        public bool Animate = false, NumberRightCards = false;
        // Only buried claims from this trick; never include their actual faces.
        public int PreviousClaimCards;
        public string PrivateHandNotice = "";
        public string TargetRank = "";
        public CardSeatInfo[] Seats;
        public string[] RevealFaces;
        public string RevealRank = "";
        public string RevealOutcome = "";
        public string[] ActionPills;
    }

    // Bound transient allocations when several groups start games at once.
    // A busy renderer skips the extra animation, never the actual result.
    static int cardTableAnimationBusy;

    void ReplyCardTable(IncomingMessageEvent ev, CardTableView view)
    {
        if (ev == null) return;
        ev.Handled = true;
        if (view == null || !CanSendCardImage(ev)) return;

        Stopwatch sent = null;
        if (view.Animate && Interlocked.CompareExchange(ref cardTableAnimationBusy, 1, 0) == 0)
        {
            try
            {
                byte[] gif = TableArt.Animation(view);
                if (gif.Length > 0 && gif.Length <= 1600000 && SendCardBytes(ev, gif, false))
                    sent = Stopwatch.StartNew();
            }
            catch { /* The static card still works without the transition. */ }
            finally { Interlocked.Exchange(ref cardTableAnimationBusy, 0); }
        }

        try
        {
            byte[] png = TableArt.Result(view);
            if (sent != null)
            {
                int gap = Math.Min(650, CfgIntRange("diceResultDelayMs", 3000, 0, 10000));
                int rest = gap - (int)sent.ElapsedMilliseconds;
                if (rest > 0) Thread.Sleep(rest);
            }
            if (SendCardBytes(ev, png, ev.MentionSender)) ev.ReplyText = null;
        }
        catch { /* Leave the game's complete text reply intact. */ }
    }

    // Original illustrations drawn entirely in process: no asset downloads,
    // disk cache, account lookup, model calls or shared random generator.
    static partial class TableArt
    {
        const int Width = 760, HandNoticeSpace = 52;
        static readonly Color Milk = C(0xfff6dc), Gold = C(0xffce80);

        static Color C(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
        static Color A(int alpha, Color color) { return Color.FromArgb(alpha, color); }
        static bool Tavern(CardTableView v) { return v.Theme == "liars"; }
        // Palette follows the Adventure star charts: light ink, blue depths,
        // hairline gold. The illustrations, card backs and accent distinguish the games.
        static Color Accent(bool inn) { return C(inn ? 0xffd893 : 0x91e9e4); }
        static Color Ground(bool inn) { return C(inn ? 0x0b1530 : 0x081a2e); }
        static int Chart(bool inn) { return inn ? 2 : 7; }
        static Color Felt(bool inn) { return C(inn ? 0x202f61 : 0x103953); }
        static Color FeltShade(bool inn) { return C(inn ? 0x101a39 : 0x0a2037); }
        static string Caption(CardTableView v)
        {
            return string.IsNullOrWhiteSpace(v.Title) ? (Tavern(v) ? "骗子酒馆" : "二十一点") : v.Title;
        }

        static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        static void Box(Graphics g, Color c, float x, float y, float w, float h)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h);
        }

        static void Disk(Graphics g, Color c, float x, float y, float r)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        }

        static void Stroke(Graphics g, Color c, float weight, float x1, float y1, float x2, float y2)
        {
            using (var p = new Pen(c, weight)) g.DrawLine(p, x1, y1, x2, y2);
        }

        static void Shape(Graphics g, Color c, params float[] xy)
        {
            var vertices = new PointF[xy.Length / 2];
            for (int i = 0; i < vertices.Length; i++) vertices[i] = new PointF(xy[2 * i], xy[2 * i + 1]);
            using (var b = new SolidBrush(c)) g.FillPolygon(b, vertices);
        }

        static void Star(Graphics g, Color c, float x, float y, float r)
        {
            float q = r * 0.23f;
            Shape(g, c, x, y-r, x+q, y-q, x+r*0.8f, y, x+q, y+q,
                x, y+r, x-q, y+q, x-r*0.8f, y, x-q, y-q);
        }

        static void Glow(Graphics g, Color c, float x, float y, float r)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(x-r, y-r, r*2, r*2);
                using (var b = new PathGradientBrush(p))
                {
                    b.CenterColor = c;
                    b.SurroundColors = new[] { A(0,c) };
                    g.FillPath(b, p);
                }
            }
        }

        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // User-defined nicknames are data, not markup. No drawing outside
            // a line, no bidi controls, no unbounded layout on long nicknames.
            if (s.Length > 512) s = s.Substring(0, 511) + "…";
            return s.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ')
                .Replace("\u202e","").Replace("\u202d","").Trim();
        }

        static void Line(Graphics g, string text, float size, Color color,
            float x, float y, float w, float h, StringAlignment align = StringAlignment.Near,
            bool bold = true, string family = "Microsoft YaHei UI")
        {
            text = Clean(text);
            if (text.Length == 0) return;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var brush = new SolidBrush(color))
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                FontStyle style = bold ? FontStyle.Bold : FontStyle.Regular;
                using (var font = new Font(family, size, style, GraphicsUnit.Pixel))
                {
                    float measured = g.MeasureString(text, font, 5000, sf).Width;
                    var target = new RectangleF(x, y, w, h);
                    if (measured <= w - 2) g.DrawString(text, font, brush, target, sf);
                    else
                    {
                        float adjusted = Math.Max(size * 0.72f, size * (w - 3) / measured);
                        using (var small = new Font(family, adjusted, style, GraphicsUnit.Pixel))
                            g.DrawString(text, small, brush, target, sf);
                    }
                }
            }
        }

        // Hand-drawn moon crest: the same jumping whale also signs the backs.
        static void Whale(Graphics g, float x, float y, float scale, Color color)
        {
            GraphicsState saved = g.Save();
            g.TranslateTransform(x,y);
            g.ScaleTransform(scale,scale);
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(color))
            {
                path.AddBezier(-74,-5, -64,-42, -5,-45, 23,-6);
                path.AddBezier(23,-6, 40,16, 57,15, 61,6);
                path.AddBezier(61,6, 50,3, 45,-6, 44,-14);
                path.AddBezier(44,-14, 53,-14, 63,-9, 65,-2);
                path.AddBezier(65,-2, 69,-12, 81,-13, 86,-13);
                path.AddBezier(86,-13, 84,-4, 76,6, 69,7);
                path.AddBezier(69,7, 55,41, -23,39, -63,12);
                path.AddBezier(-63,12, -72,6, -75,1, -74,-5);
                path.CloseFigure();
                g.FillPath(brush,path);
                Shape(g,color,-23,21, -16,43, 2,26);
            }
            Disk(g, Milk, -47, -6, 2.3f);
            using (var p = new Pen(A(175,Milk),1.7f))
                g.DrawBezier(p,-69,1,-49,20,-30,18,-22,18);
            g.Restore(saved);
        }

        static void Lighthouse(Graphics g)
        {
            Color ink = C(0x0c2543);
            Shape(g, A(44,Milk), 681,92, 505,124, 488,99);
            Shape(g, ink, 635,158,647,142,681,136,706,140,730,124,760,116,760,182,625,182);
            Shape(g, ink, 670,144,676,95,687,95,694,144);
            Shape(g, C(0x89aebe), 672,141,677,99,680,99,678,140);
            Box(g,ink,671,95,22,4);
            Box(g,Gold,676,85,12,10);
            Shape(g,ink,671,85,682,75,693,85);
            Stroke(g,ink,1.6f,682,76,682,68);
            Glow(g,A(180,Gold),682,90,22);
            Disk(g,Milk,681,90,3);
        }

        static void Bay(Graphics g)
        {
            Color ridge = C(0x174569), sea = C(0x0c3052);
            Shape(g,ridge,245,145,330,105,364,115,399,102,426,127,488,135,540,123,
                608,140,663,106,675,112,719,88,760,101,760,177,245,177);
            Box(g,sea,0,137,Width,47);
            var rng = new Random(298);
            for (int i = 0; i < 80; i++)
            {
                int x = rng.Next(328,749), y = rng.Next(138,179);
                Box(g,A(rng.Next(40,153), Math.Abs(x - 523) < 51 ? Milk : Accent(false)),x,y,rng.Next(3,24),1.3f);
            }
            Lighthouse(g);
            GraphicsState state = g.Save();
            g.TranslateTransform(529,91);
            g.RotateTransform(-17);
            Whale(g,0,0,0.93f,C(0x09203c));
            g.Restore(state);
            using (var p = new Pen(A(206,Milk),2.3f))
            {
                g.DrawBezier(p,459,136,444,114,435,111,424,114);
                g.DrawBezier(p,466,135,450,114,466,110,464,102);
            }
            for (int i = 0; i < 9; i++)
                Disk(g,A(211,Milk),432+rng.Next(0,53),rng.Next(92,133),rng.Next(1,4));
            Shape(g,sea,323,146,386,135,430,147,466,135,503,146,484,155,366,156);
        }

        static void House(Graphics g, float x, float y, float scale)
        {
            GraphicsState save = g.Save();
            g.TranslateTransform(x,y);
            g.ScaleTransform(scale,scale);
            Color ink = C(0x0a1934);
            Box(g,ink,27,-39,13,40);
            Shape(g,ink,-55,24, -6,-42,14,-42, 65,21, 54,21,54,116,-48,116,-48,24);
            Shape(g,C(0x35577e),-49,24,-6,-34,37,24,32,24,-6,-26,-44,24);
            Shape(g,C(0x253f68),-43,31,-6,-19,31,31,31,113,-43,113);
            Disk(g,Gold,-6,13,8);
            Stroke(g,ink,2,-14,13,2,13);
            Stroke(g,ink,2,-6,5,-6,21);
            for (int i = 0; i < 3; i++)
            {
                int xx = i*23-36;
                Box(g,ink,xx,36,15,24);
                Box(g,i==2 ? C(0xffbc78) : Gold,xx+2,38,11,20);
                Stroke(g,ink,2,xx+2,48,xx+13,48);
                Stroke(g,ink,1.5f,xx+7,38,xx+7,58);
                Glow(g,A(87,Gold),xx+7,48,20);
            }
            Shape(g,ink,-50,70,-42,62,33,62,43,70);
            Box(g,ink,-16,74,21,36);
            Box(g,Gold,-12,78,13,12);
            g.Restore(save);
        }

        static void Harbor(Graphics g)
        {
            Color ink = C(0x0b1b38);
            // Shelves of rock behind the inn. The lanterns, not the sky,
            // are warm: blue water is visible from roofline to sea floor.
            Shape(g,C(0x152d55),245,151,380,91,404,101,496,51,564,112,625,82,693,127,760,45,760,185,245,185);
            Shape(g,A(91,C(0x304c83)),368,101,496,51,540,100,466,83,413,103);
            using (var drift = new Pen(A(100,C(0x64a0cb)),1f))
                for (int i=0; i<5; i++)
                    g.DrawBezier(drift,354, 54+i*14, 438,39+i*15, 491,68+i*12, 628,45+i*16);
            House(g,422,126,0.7f);
            House(g,716,88,1.08f);
            House(g,515,113,0.89f);
            House(g,611,67,1.27f);
            using (var p = new Pen(ink,2))
                g.DrawBezier(p,308,0,393,54,515,43,561,0);
            for (int i = 0; i < 8; i++)
            {
                float x = 330+31*i, y = 39 - (x-430)*(x-430)/410;
                Disk(g,Gold,x,y,3);
                Glow(g,A(167,Gold),x,y,13);
            }
            for (int i=0;i<2;i++)
            {
                int x = 671 + i*54, y = 25 + i*26;
                Stroke(g,ink,3,x,-2,x,y);
                Glow(g,A(160,Gold),x,y,44);
                Shape(g,ink,x-14,y-10,x+14,y-10,x+10,y+18,x-10,y+18);
                Shape(g,Gold,x-10,y-7,x+10,y-7,x+6,y+14,x-6,y+14);
                Stroke(g,ink,2,x,y-10,x,y+14);
            }
            Shape(g,ink,301,165,440,140,508,168,553,163,647,152,760,162,760,188,301,188);
            var rng = new Random(7841);
            for (int i=0;i<14;i++)
            {
                float bx = i<7 ? 449 + rng.Next(-23,22) : 703 + rng.Next(-20,20);
                float by = 90 - (i%7)*10 + rng.Next(-3,4);
                float br = 1.25f + (i%7)*0.48f;
                using (var pen = new Pen(A(125,C(0x92c7e5)),1f))
                    g.DrawEllipse(pen,bx-br,by-br,2*br,2*br);
            }
        }

        static void Scene(Graphics g, bool inn)
        {
            // Set the scene into the chart like a softly lit porthole. The left
            // header keeps the original Adventure backdrop and clear title.
            var window = new RectangleF(360,17,384,153);
            GraphicsState save = g.Save();
            using (var inset = MakeRoundPath(window,21))
            {
                g.SetClip(inset,CombineMode.Intersect);
                using (var sky = new LinearGradientBrush(window,
                    C(inn ? 0x122347 : 0x0c2648), C(inn ? 0x284d78 : 0x2a7891), 65f))
                    g.FillRectangle(sky,window);
                int mx = inn ? 539 : 526, my = inn ? 46 : 78;
                Color beam = C(inn ? 0x8fbcf0 : 0x94e1ee);
                Glow(g,A(134,beam),mx,my,137);
                if (inn)
                {
                    Shape(g,A(45,beam),463,17,489,17,575,166,541,166);
                    Shape(g,A(42,beam),507,17,518,17,603,166,578,166);
                    Shape(g,A(32,beam),547,17,560,17,624,165,602,165);
                }
                else Disk(g,C(0xd8f9ff),mx,my,50);
                var rng = new Random(67);
                for (int i=0;i<46;i++)
                {
                    int x = rng.Next(361,745), y = rng.Next(17,126);
                    if (i%9 == 0) Star(g,A(190,Milk),x,y,4.6f);
                    else Disk(g,A(140,beam),x,y,rng.Next(1,3)*0.67f);
                }
                if (inn) Harbor(g); else Bay(g);
                using (var fade = new LinearGradientBrush(new Rectangle(359,16,112,155),
                    Ground(inn),A(0,Ground(inn)),0f))
                    g.FillRectangle(fade,360,17,111,153);
                g.Restore(save);
                using (var rim = new Pen(A(100,inn ? Gold : Accent(false)),1.15f))
                    g.DrawPath(rim,inset);
            }
        }

    }
}
