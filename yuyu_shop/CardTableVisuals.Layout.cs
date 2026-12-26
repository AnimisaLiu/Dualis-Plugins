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
        // Vector suits avoid missing glyphs on a fresh Windows installation.
        static void Pip(Graphics g, char suit, float x, float y, float radius, Color color)
        {
            GraphicsState save = g.Save();
            g.TranslateTransform(x,y);
            g.ScaleTransform(radius,radius);
            bool spade = suit == '♠';
            if (suit == '♦')
                Shape(g,color,0,-1,0.77f,0,0,1,-0.77f,0);
            else if (suit == '♣')
            {
                Disk(g,color,0,-0.46f,0.5f);
                Disk(g,color,-0.43f,0.16f,0.47f);
                Disk(g,color,0.43f,0.16f,0.47f);
            }
            else
            {
                GraphicsState p = g.Save();
                if (spade) g.ScaleTransform(1,-1);
                using (var path = new GraphicsPath())
                using (var b = new SolidBrush(color))
                {
                    path.AddBezier(0,1,-0.34f,0.50f,-0.90f,0.12f,-0.90f,-0.28f);
                    path.AddBezier(-0.90f,-0.28f,-0.90f,-0.88f,-0.23f,-0.98f,0,-0.53f);
                    path.AddBezier(0,-0.53f,0.23f,-0.98f,0.90f,-0.88f,0.90f,-0.28f);
                    path.AddBezier(0.90f,-0.28f,0.90f,0.12f,0.34f,0.50f,0,1);
                    g.FillPath(b,path);
                }
                g.Restore(p);
            }
            if (spade || suit == '♣') Shape(g,color,0,0,-0.30f,0.97f,0.30f,0.97f);
            g.Restore(save);
        }

        static void Back(Graphics g, bool inn)
        {
            Color edge = inn ? Gold : C(0xb4f8ec);
            using (var p = MakeRoundPath(new RectangleF(-49,-67,98,134),8))
            using (var bg = new LinearGradientBrush(new Rectangle(-49,-67,98,134),
                C(inn ? 0x324c7d : 0x21667c), Ground(inn), 65f))
            using (var pen = new Pen(A(169,edge),1.3f))
            {
                g.FillPath(bg,p);
                g.DrawPath(pen,p);
            }
            for (int i=-2;i<=2;i++)
                for (int j=-3;j<=3;j++)
                    if (i*i+j*j > 2) Star(g,A(152,edge),i*18,j*17,i==0 ? 5:2.5f);
            Shape(g,A(36,edge),0,-46,37,0,0,46,-37,0);
            using (var pen = new Pen(A(202,edge),1.4f))
            {
                g.DrawPolygon(pen,new[]{ new Point(0,-46),new Point(37,0),new Point(0,46),new Point(-37,0) });
                g.DrawEllipse(pen,-25,-25,50,50);
            }
            if (inn)
            {
                // A lantern suspended inside the diamond.
                Stroke(g,edge,2,0,-23,0,-15);
                Shape(g,edge,-12,-10,0,-17,12,-10,8,13,-8,13);
                Shape(g,Ground(inn),-9,-8,9,-8,6,10,-6,10);
                Star(g,edge,0,1,8);
            }
            else Whale(g,0,0,0.28f,edge);
        }

        // Draw in local card coordinates, 108 x 146, centered on (0,0).
        static void Card(Graphics g, string value, bool inn)
        {
            using (var shadow = MakeRoundPath(new RectangleF(-53,-68,108,146),11))
            using (var brush = new SolidBrush(C(inn ? 0x090f24 : 0x051426)))
                g.FillPath(brush,shadow);
            using (var outline = MakeRoundPath(new RectangleF(-54,-73,108,146),11))
            using (var paper = new LinearGradientBrush(new Rectangle(-55,-74,110,148),
                Color.White, C(inn?0xf3ead4:0xe0eff4),58f))
            using (var pen = new Pen(C(0xc4a77d),1.7f))
            {
                g.FillPath(paper,outline);
                g.DrawPath(pen,outline);
            }
            value = Clean(value);
            if (value == "?" || value == "") { Back(g,inn); return; }
            char suit = '\0';
            foreach (char symbol in "♥♦♠♣")
                if (value.IndexOf(symbol) >= 0) suit = symbol;
            string rank = value.Replace(suit.ToString(),"").Trim();
            bool wild = rank == "★";
            Color ink = C(suit == '♥' || suit == '♦' || rank == "Q" && inn ? 0xae273c
                : wild ? 0x8d5e1c : inn ? 0x1d315b : 0x11334e);
            using (var path = MakeRoundPath(new RectangleF(-48,-67,96,134),7))
            using (var pen = new Pen(A(78,ink),1)) g.DrawPath(pen,path);
            for (int corner = 0; corner < 2; corner++)
            {
                GraphicsState state = g.Save();
                if (corner==1) g.RotateTransform(180);
                if (wild) Star(g,ink,-32,-48,13);
                else Line(g,rank,25,ink,-49,-66,36,32,StringAlignment.Center,true,"Georgia");
                if (suit != '\0') Pip(g,suit,-31,-26,10,ink);
                g.Restore(state);
            }
            if (suit != '\0')
            {
                Pip(g,suit,0,2,27,ink);
            }
            else
            {
                if (wild) Star(g,ink,0,0,34);
                else Line(g,rank,64,ink,-43,-43,86,86,StringAlignment.Center,true,"Georgia");
                for (int i=-1;i<=1;i+=2)
                {
                    Stroke(g,A(164,ink),1.5f,-17,i*42,17,i*42);
                    Star(g,ink,0,i*42,5);
                }
            }
        }

        static void DrawBadgePill(Graphics g, string text, float size, Color fill, Color border, Color ink,
            float x, float y, float w, float h, float radius = 12f)
        {
            var rect = new RectangleF(x, y, w, h);
            using (var path = MakeRoundPath(rect, radius))
            using (var bg = new SolidBrush(fill))
            using (var pen = new Pen(border, 1.45f))
            {
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }
            Line(g, text, size, ink, x + 6, y, w - 12, h, StringAlignment.Center, true);
        }

        static void DrawTargetBadge(Graphics g, string rank)
        {
            rank = Clean(rank);
            if (rank.Length == 0) return;
            var box = new RectangleF(258, 36, 88, 114);
            Glow(g, A(68, Gold), 302, 93, 66);
            using (var outer = MakeRoundPath(box, 13))
            using (var bg = new LinearGradientBrush(box, C(0x243b70), C(0x0d1836), 75f))
            using (var pen = new Pen(Gold, 1.9f))
            using (var inner = MakeRoundPath(new RectangleF(263, 41, 78, 104), 9))
            using (var thin = new Pen(A(92, Gold), 1f))
            {
                g.FillPath(bg, outer);
                g.DrawPath(pen, outer);
                g.DrawPath(thin, inner);
            }
            Line(g, "本轮桌牌", 14, Gold, 260, 42, 84, 20, StringAlignment.Center, true);
            Color rankColor = rank == "Q" ? C(0xff9aa6) : Milk;
            Line(g, rank, 48, rankColor, 260, 60, 84, 58, StringAlignment.Center, true, "Georgia");
            Line(g, "★ 万能", 14, Accent(true), 260, 121, 84, 22, StringAlignment.Center, true);
        }

        static void DrawSeatStrip(Graphics g, CardSeatInfo[] seats, int noticeSpace)
        {
            if (seats == null || seats.Length < 2) return;
            int count = Math.Min(4, seats.Length);
            const float left = 48f, totalW = 664f, gap = 10f, h = 30f;
            float y = 403f + noticeSpace;
            float chipW = (totalW - gap * (count - 1)) / count;
            for (int i = 0; i < count; i++)
            {
                CardSeatInfo s = seats[i];
                float x = left + i * (chipW + gap);
                var rect = new RectangleF(x, y, chipW, h);
                Color fill = s.Active ? C(0x2c4070) : C(0x132042);
                Color border = s.Active ? Gold : A(105, C(0x88a4d4));
                using (var path = MakeRoundPath(rect, 9))
                using (var bg = new SolidBrush(fill))
                using (var pen = new Pen(border, s.Active ? 1.8f : 1.1f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(pen, path);
                }
                if (s.Active)
                    Shape(g, Gold, x + 8, y + 10, x + 15, y + 15, x + 8, y + 20);
                float nameX = s.Active ? x + 19 : x + 9;
                float rightZone = 68f;
                float nameW = Math.Max(40f, chipW - (nameX - x) - rightZone - 4f);
                Line(g, s.Label, 16, s.Active ? Milk : A(220, Milk), nameX, y, nameW, h, StringAlignment.Near, s.Active);
                // Visual whale lanterns (lit = warm gold glow, extinguished = hollow dim slate).
                int maxLights = Math.Max(1, Math.Min(3, s.MaxLights));
                float lampEnd = x + chipW - 38f;
                for (int l = 0; l < maxLights; l++)
                {
                    float lx = lampEnd - (maxLights - 1 - l) * 14f;
                    float ly = y + h * 0.5f;
                    if (l < s.Lights)
                    {
                        Glow(g, A(140, Gold), lx, ly, 8f);
                        Disk(g, C(0xffdc8a), lx, ly, 4.4f);
                    }
                    else
                    {
                        using (var dim = new Pen(C(0x526992), 1.4f))
                            g.DrawEllipse(dim, lx - 4f, ly - 4f, 8f, 8f);
                    }
                }
                Line(g, s.Cards.ToString(CultureInfo.InvariantCulture) + "张", 14,
                    s.Active ? Gold : C(0x9fb8de), x + chipW - 34f, y, 30f, h, StringAlignment.Far, true);
            }
        }

        static void DrawMiniRevealCard(Graphics g, string face, string targetRank, float x, float y)
        {
            face = Clean(face);
            bool wild = face == "★";
            bool truth = wild || (!string.IsNullOrEmpty(targetRank) && face == targetRank);
            var rect = new RectangleF(x, y, 36, 48);
            using (var path = MakeRoundPath(rect, 6))
            using (var bg = new LinearGradientBrush(rect, Color.White, C(0xf3ead4), 60f))
            using (var border = new Pen(truth ? C(0x7be0b8) : C(0xf06072), 2.1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }
            if (wild)
                Star(g, C(0x8d5e1c), x + 18, y + 24, 12);
            else
            {
                Color ink = face == "Q" ? C(0xae273c) : C(0x1d315b);
                Line(g, face, 24, ink, x + 2, y + 2, 32, 44, StringAlignment.Center, true, "Georgia");
            }
        }

        static List<List<Tuple<string, float>>> LayoutActionPills(Graphics g, string[] pills, Font font, float maxWidth)
        {
            var rows = new List<List<Tuple<string, float>>>();
            if (pills == null || pills.Length == 0) return rows;
            const float padX = 28f, gapX = 10f;
            var current = new List<Tuple<string, float>>();
            float used = 0f;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags = StringFormatFlags.NoWrap;
                foreach (string raw in pills)
                {
                    string text = Clean(raw);
                    if (text.Length == 0) continue;
                    float w = Math.Min(maxWidth, (float)Math.Ceiling(g.MeasureString(text, font, 2000, sf).Width) + padX);
                    if (current.Count > 0 && used + gapX + w > maxWidth)
                    {
                        rows.Add(current);
                        current = new List<Tuple<string, float>>();
                        used = 0f;
                    }
                    if (current.Count > 0) used += gapX;
                    current.Add(Tuple.Create(text, w));
                    used += w;
                }
            }
            if (current.Count > 0) rows.Add(current);
            return rows;
        }

        static void Row(Graphics g, CardTableView v, bool lower, int noticeSpace)
        {
            bool inn = Tavern(v);
            float y = (lower ? 432 : 196) + noticeSpace;
            bool hasSeatStrip = inn && v.Seats != null && v.Seats.Length >= 2;
            float headerY = lower && hasSeatStrip ? y + 6 : y;
            string label = lower ? v.RightLabel : v.LeftLabel;
            string meta = lower ? v.RightMeta : v.LeftMeta;
            string[] cards = lower ? v.RightCards : v.LeftCards;
            int n = cards == null ? 0 : Math.Min(12,cards.Length);
            bool numbers = lower && v.NumberRightCards;
            Color accent = Accent(inn);
            Star(g,accent,61,headerY+21,10);
            Line(g,label,28,Milk,83,headerY,293,44);
            if (inn && !lower && !string.IsNullOrWhiteSpace(meta))
            {
                bool liveClaim = meta.StartsWith("待质疑", StringComparison.Ordinal);
                if (liveClaim)
                {
                    DrawBadgePill(g, meta, 22, Gold, C(0xffe9b5), Ground(true), 535, headerY + 5, 168, 34, 14f);
                    if (v.PreviousClaimCards > 0)
                        DrawBadgePill(g, "较早 " + v.PreviousClaimCards + " 张", 17, C(0x162447),
                            A(140, C(0x83a6ce)), C(0xb6cceb), 413, headerY + 7, 114, 30, 12f);
                }
                else
                    DrawBadgePill(g, meta, 20, C(0x162447), A(110, C(0x83a6ce)), C(0xaec4e3), 507, headerY + 6, 196, 32, 13f);
            }
            else
                Line(g,meta,27,accent,384,headerY,319,44,StringAlignment.Far);
            if (n==0)
            {
                // Empty rows are a valid state at the end of a trick.
                for (int i=-1;i<=1;i++)
                {
                    using (var p = MakeRoundPath(new RectangleF(326+i*128,y+55,108,146),11))
                    using (var pen = new Pen(A(80,Milk),2) { DashStyle = DashStyle.Dot })
                        g.DrawPath(pen,p);
                    Star(g,A(118,Milk),380+i*128,y+128,12);
                }
                return;
            }
            if (inn && !lower && v.PreviousClaimCards > 0 && n <= 3 && Array.TrueForAll(cards, c => c == "?"))
            {
                DrawClaimStack(g, n, Math.Min(20, v.PreviousClaimCards), y+129);
                return;
            }
            bool highlightLive = inn && !lower && n <= 3 && Array.TrueForAll(cards, c => c == "?");
            float step = Math.Min(122f, 537f / Math.Max(n-1,1));
            for (int i=0;i<n;i++)
            {
                float offset = i-(n-1)*0.5f, x = 380+offset*step;
                float arc = n<6 && !numbers ? 2.1f*offset*offset : 0;
                GraphicsState state = g.Save();
                g.TranslateTransform(x,y+(numbers?119:129)+arc);
                if (n<6 && !numbers) g.RotateTransform(offset*3.6f);
                if (highlightLive) Glow(g, A(72, Gold), 0, 0, 82);
                Card(g,cards[i],inn);
                if (highlightLive)
                {
                    using (var hl = MakeRoundPath(new RectangleF(-54, -73, 108, 146), 11))
                    using (var rim = new Pen(C(0xffe29e), 2.1f))
                        g.DrawPath(rim, hl);
                }
                g.Restore(state);
                if (numbers)
                {
                    Disk(g,Gold,x,y+200,16);
                    Line(g,(i+1).ToString(CultureInfo.InvariantCulture),22,Ground(inn),
                        x-18,y+184,36,32,StringAlignment.Center);
                }
            }
        }

        static void DrawClaimStack(Graphics g, int current, int previous, float y)
        {
            // Keep the normal 108 × 146 card geometry. Each older card is
            // covered by the next one except for a clearly lit edge and a
            // strip wide enough to count even in the small conversation image.
            const float frontStep = 120, rowSpan = 530;
            float oldStep = Math.Min(33, (rowSpan - (current-1)*frontStep) / previous);
            float first = (Width - ((current-1)*frontStep + previous*oldStep))*0.5f;
            using (var shape = MakeRoundPath(new RectangleF(-54,-73,108,146),11))
            using (var shade = new SolidBrush(A(197,C(0x0a172e))))
            using (var rim = new Pen(C(0x83a6ce),1.8f))
            {
                for (int i=0;i<previous;i++)
                {
                    GraphicsState old = g.Save();
                    float lift = 4 + 6f*(previous-1-i)/Math.Max(previous-1,1);
                    g.TranslateTransform(first+i*oldStep,y-lift);
                    Card(g,"?",true);
                    g.FillPath(shade,shape);
                    g.DrawPath(rim,shape);
                    g.Restore(old);
                }
            }
            using (var shape = MakeRoundPath(new RectangleF(-54,-73,108,146),11))
            using (var brightRim = new Pen(C(0xffe29e),2.2f))
            {
                for (int i=0;i<current;i++)
                {
                    GraphicsState front = g.Save();
                    g.TranslateTransform(first+previous*oldStep+i*frontStep,y);
                    Glow(g, A(76, Gold), 0, 0, 82);
                    Card(g,"?",true);
                    g.DrawPath(brightRim, shape);
                    g.Restore(front);
                }
            }
        }

        static void HandNotice(Graphics g, string notice)
        {
            // Front-load the QQ private-hand cue. Delivery state is provided by
            // the game: the renderer must not report success on its own.
            var area = new RectangleF(51,185,658,44);
            Color gold = C(0xffdc9b);
            using (var panel = MakeRoundPath(area,12))
            using (var bg = new LinearGradientBrush(area,C(0x283c5c),C(0x14213e),90f))
            using (var border = new Pen(gold,1.65f))
            using (var envelope = new Pen(gold,2f) { LineJoin=LineJoin.Round })
            using (var icon = MakeRoundPath(new RectangleF(69,196,30,22),3))
            {
                g.FillPath(bg,panel);
                g.DrawPath(border,panel);
                g.DrawPath(envelope,icon);
                g.DrawLines(envelope,new[]{new Point(70,198),new Point(84,208),new Point(98,198)});
            }
            string clean = Clean(notice);
            int sep = clean.IndexOf(" · ", StringComparison.Ordinal);
            if (sep > 0)
            {
                string lead = clean.Substring(0, sep);
                string rest = clean.Substring(sep + 3);
                DrawBadgePill(g, lead, 19, Gold, C(0xffecc0), Ground(true), 108, 191, 126, 32, 10f);
                Line(g, rest, 22, Milk, 242, 185, 456, 44, StringAlignment.Center);
            }
            else
                Line(g, clean, 25, Milk, 112, 185, 580, 44, StringAlignment.Center);
        }

        static void TableEtching(Graphics g, bool inn, int noticeSpace)
        {
            // Compass/glass engravings echo the chart behind the felt, faint so
            // they cannot be mistaken for card marks. Both games share geometry.
            Color line = A(67,inn ? C(0xa2b8e3) : Accent(false));
            using (var p = new Pen(line,1.05f))
            using (var dots = new Pen(A(60,Gold),1f) { DashStyle=DashStyle.Dot })
            {
                for (int row=0;row<2;row++)
                {
                    float cy = (row==0 ? 325 : 557) + noticeSpace;
                    foreach (int cx in new[] {145,615})
                    {
                        g.DrawEllipse(dots,cx-47,cy-47,94,94);
                        g.DrawArc(p,cx-37,cy-37,74,74,-54,108);
                        g.DrawArc(p,cx-37,cy-37,74,74,126,108);
                        if (inn)
                        {
                            g.DrawPolygon(p,new[]{ new PointF(cx,cy-31),new PointF(cx+19,cy),
                                new PointF(cx,cy+31),new PointF(cx-19,cy) });
                            Star(g,line,cx,cy,13);
                        }
                        else
                        {
                            g.DrawBezier(p,cx-29,cy-2,cx-15,cy-18,cx+11,cy+13,cx+29,cy-2);
                            g.DrawBezier(p,cx-29,cy+8,cx-15,cy-8,cx+11,cy+23,cx+29,cy+8);
                        }
                    }
                }
            }
        }

    }
}
