using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Lanxi
{
    // Reuse a premultiplied 32-bit DIB. Transparent pixels pass clicks through to the desktop.
    internal class Layer : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public int Size,Width,Height;
            public ushort Planes,Bits;
            public int Compression,Bytes,X,Y,Colors,Important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend { public byte Op,Flags,Opacity,Format; }

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header info,int usage,out IntPtr data,IntPtr section,int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr dst,
            ref Point where,ref Size size,IntPtr src,ref Point origin,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);

        IntPtr dc,dib,original;
        Bitmap surface;
        Graphics canvas;
        internal Layer()
        {
            SetStyle(ControlStyles.StandardDoubleClick,false);
            FormBorderStyle=FormBorderStyle.None;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false; TopMost=true; StartPosition=FormStartPosition.Manual;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get {var p=base.CreateParams; p.ExStyle|=0x80000|0x08000000|0x80; return p;}
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x21) { m.Result=new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        internal static float Dpi(Control c)
        {
            try { return Math.Max(1,GetDpiForWindow(c.Handle)/96f); } catch {return 1;}
        }
        internal static int Fit(int x,int lo,int hi) {return Math.Max(lo,Math.Min(hi,x));}
        internal static int Px(float n) {return (int)Math.Round(n);}

        void FreeCanvas()
        {
            if(canvas!=null) {canvas.Dispose();canvas=null;}
            if(surface!=null) {surface.Dispose();surface=null;}
            if(original!=IntPtr.Zero) SelectObject(dc,original);
            if(dib!=IntPtr.Zero) DeleteObject(dib);
            if(dc!=IntPtr.Zero) DeleteDC(dc);
            original=dib=dc=IntPtr.Zero;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) FreeCanvas();
            base.Dispose(disposing);
        }
        internal Graphics BeginFrame(Size size)
        {
            if(IsDisposed || Disposing || size.Width<=0 || size.Height<=0) return null;
            try { return PrepareFrame(size); }
            catch(Exception error)
            {
                FreeCanvas();
                System.Diagnostics.Trace.WriteLine("[Lanxi] BeginFrame: "+error.GetType().Name);
                return null;
            }
        }
        Graphics PrepareFrame(Size size)
        {
            if(surface==null || surface.Size!=size)
            {
                FreeCanvas();
                var header=new Header{Size=40,Width=size.Width,Height=-size.Height,Planes=1,Bits=32};
                dc=CreateCompatibleDC(IntPtr.Zero);
                if(dc==IntPtr.Zero) throw new InvalidOperationException("DC");
                IntPtr pixels;
                dib=CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
                if(dib==IntPtr.Zero || pixels==IntPtr.Zero) throw new InvalidOperationException("DIB");
                original=SelectObject(dc,dib);
                if(original==IntPtr.Zero || original==new IntPtr(-1))
                {
                    original=IntPtr.Zero;
                    throw new InvalidOperationException("SelectObject");
                }
                surface=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppPArgb,pixels);
                canvas=Graphics.FromImage(surface);
                canvas.SmoothingMode=SmoothingMode.AntiAlias;
                canvas.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            }
            canvas.ResetTransform();
            canvas.Clear(Color.Transparent);
            return canvas;
        }
        internal void Present(Point pt,byte opacity)
        {
            if(IsDisposed || Disposing || canvas==null) return;
            canvas.Flush(FlushIntention.Sync);
            Point zero=Point.Empty;
            Size size=surface.Size;
            var blend=new Blend{Opacity=opacity,Format=1};
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pt,ref size,dc,ref zero,0,ref blend,2))
            {
                System.Diagnostics.Trace.WriteLine("[Lanxi] UpdateLayeredWindow: "+Marshal.GetLastWin32Error());
                FreeCanvas();
                return;
            }
            if(!Visible) Show();
        }
    }

    internal sealed class Speech : Layer
    {
        public Speech() { Cursor=Cursors.Hand; }

        internal void Say(string text,Rectangle anchor,Rectangle area,float scale)
        {
            int width=Layer.Px(255*scale),pad=Layer.Px(16*scale);
            using(var font=UI.Font(14*scale,false))
            using(var format=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.LineLimit})
            {
                SizeF measure;
                using(var test=new Bitmap(1,1))
                using(var gr=Graphics.FromImage(test))
                    measure=gr.MeasureString(text,font,width,format);
                int w=Math.Min(width,Math.Max(Px(65*scale),(int)Math.Ceiling(measure.Width)+4))+2*pad;
                int h=Math.Min(Px(105*scale),(int)Math.Ceiling(measure.Height)+2)+2*pad;
                int tip=Px(12*scale);
                int center=anchor.Left+anchor.Width*45/100;
                int x=Fit(center-w/2,area.Left+3,area.Right-w-3);
                bool above=anchor.Top-h>=area.Top;
                int y=above?anchor.Top-h:anchor.Bottom-tip;
                int top=above?0:tip;
                // When neither vertical gap fits, place the bubble next to the pet.
                bool beside=!above && y+h+tip>area.Bottom;
                if(beside)
                {
                    y=Fit(anchor.Top,area.Top,area.Bottom-h-tip);
                    x=Fit(anchor.Left-w>area.Left?anchor.Left-w:anchor.Right,area.Left,area.Right-w);
                }
                Graphics g=BeginFrame(new Size(w,h+tip));
                if(g==null) return;
                UI.Box(g,3,top+4,w-6,h-5,18*scale,Color.FromArgb(60,16,44,100));
                UI.Box(g,2,top+1,w-5,h-6,18*scale,Color.White,UI.Rim);
                if(!beside)
                {
                    float u=Fit(center-x,2*pad,w-2*pad),v=above?h-7:tip+2;
                    g.FillPolygon(Brushes.White,new[]{new PointF(u-9*scale,v),new PointF(u+9*scale,v),new PointF(u,above?h+tip-4:2)});
                }
                using(var brush=new SolidBrush(UI.Ink))
                    g.DrawString(text,font,brush,new RectangleF(pad,top+pad-2,w-2*pad,h-2*pad+2),format);
                Present(new Point(x,y),255);
            }
        }
    }
}
