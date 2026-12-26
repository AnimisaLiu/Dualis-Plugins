using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Linq;
using DSPlugin;

public partial class YuyuShopPlugin
{
    public static string VerifyCardTableVisuals(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var report = new StringBuilder();
        var bay = new CardTableView {
            Theme="blackjack", Title="二十一点", Subtitle="潮汐牌桌 · 鱼鱼满 17 点停牌",
            LeftLabel="鱼鱼", LeftMeta="1 张暗牌", LeftCards=new[]{"9♠","?"},
            RightLabel="你的手牌", RightMeta="12 点", RightCards=new[]{"A♠","A♥"},
            Status="发牌完毕 · 轮到你啦", Hint="/二十一点 要牌  ·  /二十一点 停牌", Animate=true
        };
        var privateInn = new CardTableView {
            Theme="liars", Title="骗子酒馆", Subtitle="第 1 轮 · 桌牌 A · ★ 万能",
            LeftLabel="1·小鱼", LeftMeta="声称 2 张 A", LeftCards=new[]{"?","?"},
            RightLabel="2·小灰", RightMeta="余 5 张 · 灯 2", RightCards=new[]{"A","★","Q","K","Q"},
            NumberRightCards=true, Status="轮到 2·小灰 · 接牌或质疑",
            Hint="/出牌 对应牌的数字（可一次出多张）", Animate=true
        };
        File.WriteAllBytes(Path.Combine(outputDirectory,"liars-hand.png"),TableArt.Result(privateInn));
        var inn = new CardTableView {
            Theme="liars", Title="骗子酒馆", Subtitle="第 2 轮 · 桌牌 A · ★ 万能",
            LeftLabel="1·旅人", LeftMeta="报 3 张 K", LeftCards=new[]{"K","Q","★"},
            RightLabel="轮到 2·小鲸", RightMeta="余 5 张 · 灯 2", RightCards=new[]{"?","?","?","?","?"},
            Status="有假 · 质疑成功 · 1·旅人 灭一灯",
            Hint="/出牌 对应牌的数字（可一次出多张）", Animate=true
        };
        foreach (CardTableView view in new[]{bay,inn})
        {
            string stem = Path.Combine(outputDirectory,view.Theme);
            byte[] png = TableArt.Result(view);
            byte[] gif = TableArt.Animation(view);
            if (png.Length < 4000 || png.Length > 1600000 || png[0] != 137 || png[1] != 80)
                throw new InvalidDataException("Unexpected result image: " + view.Theme);
            if (gif.Length < 4000 || gif.Length > 1600000 || Encoding.ASCII.GetString(gif,0,6)!="GIF89a")
                throw new InvalidDataException("Unexpected transition: " + view.Theme);
            using (var stream = new MemoryStream(png))
            using (var image = Image.FromStream(stream,true,true))
            {
                if (image.Width != 760 || image.Height < 760 || image.Height > 1000)
                    throw new InvalidDataException("Unexpected result dimensions");
                // Sample quiet areas away from rank/suit/foreground text and
                // the gold frame. Both table palettes stay deep blue.
                using (var bitmap = new Bitmap(image))
                {
                    foreach (Point p in new[]{new Point(34,81),new Point(66,338),new Point(686,399),
                                              new Point(36,576),new Point(455,647)})
                    {
                        var pixel = bitmap.GetPixel(p.X,p.Y);
                        if (pixel.B < pixel.R + 20 || pixel.B > 130)
                            throw new InvalidDataException("Expected a dark blue table: " + view.Theme);
                    }
                }
            }
            using (var stream = new MemoryStream(gif))
            using (var image = Image.FromStream(stream))
            {
                int count = image.GetFrameCount(FrameDimension.Time);
                if (count != 17 || image.Width!=456 || image.Height!=252)
                    throw new InvalidDataException("Missing or truncated frames");
                byte[] durations = image.GetPropertyItem(0x5100).Value;
                int changes = 0;
                long last = 0;
                for (int frame = 0; frame < count; frame++)
                {
                    image.SelectActiveFrame(FrameDimension.Time,frame);
                    if (BitConverter.ToInt32(durations,frame*4) <= 0)
                        throw new InvalidDataException("No frame dwell");
                    long signature = 0;
                    using (var bitmap = new Bitmap(image))
                        for (int y=99; y<227; y+=13)
                            for (int x=41;x<435;x+=13)
                                signature += bitmap.GetPixel(x,y).ToArgb();
                    if (frame>0 && last!=signature) changes++;
                    last = signature;
                }
                if (changes < 12) throw new InvalidDataException("Card field did not move");
                report.AppendFormat("{0}: {1} frames, {2} changes, {3}/{4} bytes PNG/GIF; ",
                    view.Theme,count,changes,png.Length,gif.Length);
            }
            File.WriteAllBytes(stem + ".png",png);
            File.WriteAllBytes(stem + ".gif",gif);
        }
        var offline = new YuyuShopPlugin();
        var message = new IncomingMessageEvent { UserId=12345, ReplyText="text fallback" };
        offline.ReplyCardTable(message,bay);
        if (!message.Handled || message.ReplyText!="text fallback")
            throw new InvalidDataException("Offline fallback was lost");
        VerifyLiarRoundStack(bay, outputDirectory);
        report.Append("Liar’s Deck current-trick card count and private hand banner verified; ");
        return report.ToString();
    }

    static void VerifyLiarRoundStack(CardTableView blackjack, string outputDirectory)
    {
        byte[] plain = TableArt.Result(blackjack);
        blackjack.PreviousClaimCards = 7;
        blackjack.PrivateHandNotice = "手牌已私发 · QQ 私聊查看";
        if (!plain.SequenceEqual(TableArt.Result(blackjack)))
            throw new InvalidDataException("Liar-only fields altered blackjack art");

        var pile = new CardTableView {
            Theme="liars", Subtitle="第 3 轮 · 桌牌 A · ★ 万能",
            LeftLabel="2·旅人", LeftMeta="待质疑 2 张", LeftCards=new[]{"?","?"},
            RightLabel="轮到 3·小鲸", RightMeta="余 4 张 · 灯 1", RightCards=new[]{"?","?","?","?"},
            Status="轮到 3·小鲸 · 接牌或质疑", Hint="/手牌（私发） · /出牌 对应牌的数字（可一次出多张） · /质疑"
        };
        byte[] simple = TableArt.Result(pile);
        pile.PreviousClaimCards = 5;
        byte[] stacked = TableArt.Result(pile);
        using (var baseline = new Bitmap(new MemoryStream(simple)))
        using (var after = new Bitmap(new MemoryStream(stacked)))
        {
            if (after.Size != baseline.Size || simple.SequenceEqual(stacked))
                throw new InvalidDataException("Current-trick pile did not appear in the existing card row");
            // Every old 108px-wide card has its own pale blue edge. Below the
            // cards there is no extra row of counters or cards.
            for (int i=0;i<5;i++) VerifyOldCardEdge(after,184+i*33);
            using (var thumb = new Bitmap(after,380,after.Height/2))
                thumb.Save(Path.Combine(outputDirectory,"liars-stack-thumb.png"),ImageFormat.Png);
        }
        File.WriteAllBytes(Path.Combine(outputDirectory,"liars-stack.png"),stacked);
        pile.LeftCards = new[]{"?","?","?"};
        pile.LeftMeta = "待质疑 3 张";
        pile.PreviousClaimCards = 16;
        byte[] largest = TableArt.Result(pile);
        using (var stream = new MemoryStream(largest))
        using (var after = new Bitmap(stream))
            for (int i=0;i<16;i++) VerifyOldCardEdge(after,61+(int)Math.Round(i*18.125));
        File.WriteAllBytes(Path.Combine(outputDirectory,"liars-stack-large.png"),largest);

        // Public reveal / new round / private hand don't draw buried backs
        // even if an upstream snapshot supplied a nonzero count.
        pile.LeftCards = new[]{"A","Q","★"};
        pile.LeftMeta = "质疑 · 已翻牌";
        pile.PreviousClaimCards = 0;
        byte[] reveal = TableArt.Result(pile);
        pile.PreviousClaimCards = 16;
        if (!reveal.SequenceEqual(TableArt.Result(pile)))
            throw new InvalidDataException("Buried cards leaked into the public reveal");
        pile.LeftCards = new[]{"A"};
        pile.LeftLabel = "本轮桌牌";
        pile.LeftMeta = "★ 万能";
        pile.Status = "每人两盏鲸灯 · 盖 1–3 张";
        byte[] opening = TableArt.Result(pile);
        pile.PreviousClaimCards = 0;
        if (!opening.SequenceEqual(TableArt.Result(pile)))
            throw new InvalidDataException("Old claims were drawn on the new round board");
        pile.PrivateHandNotice = "第 12 轮开始 · 手牌已私发 · QQ私聊查看";
        byte[] sent = TableArt.Result(pile);
        pile.PrivateHandNotice = "第 12 轮开始 · 已尝试私发 · 可发 /手牌补取";
        byte[] unconfirmed = TableArt.Result(pile);
        using (var beforeStream = new MemoryStream(opening))
        using (var before = new Bitmap(beforeStream))
        using (var sentStream = new MemoryStream(sent))
        using (var ok = new Bitmap(sentStream))
        using (var retryStream = new MemoryStream(unconfirmed))
        using (var retry = new Bitmap(retryStream))
        {
            if (ok.Width != before.Width || ok.Height != before.Height + 52 ||
                retry.Size != ok.Size || sent.SequenceEqual(unconfirmed))
                throw new InvalidDataException("Private hand hint did not preserve both delivery states");
            // Check the inlaid envelope/gold edge above the cards is present.
            if (ok.GetPixel(90,185).R < 160 || retry.GetPixel(90,185).R < 160)
                throw new InvalidDataException("Private hand hint was not anchored above the play area");
            using (var thumb = new Bitmap(ok,380,ok.Height/2))
                thumb.Save(Path.Combine(outputDirectory,"liars-hand-sent-thumb.png"),ImageFormat.Png);
        }
        File.WriteAllBytes(Path.Combine(outputDirectory,"liars-hand-sent.png"),sent);
        File.WriteAllBytes(Path.Combine(outputDirectory,"liars-hand-retry.png"),unconfirmed);
    }

    static void VerifyOldCardEdge(Bitmap table, int x)
    {
        for (int j=-2;j<=2;j++)
        {
            Color px = table.GetPixel(x+j,325);
            if (px.B >= 155 && px.G >= 124 && px.B >= px.R + 45) return;
        }
        throw new InvalidDataException("A previous card edge disappeared: x="+x);
    }
}
