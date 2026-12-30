using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Taktwerk
{
    internal sealed class IceMark : Control
    {
        readonly Timer frames = new Timer { Interval = 42 };
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        readonly Form host;

        public IceMark(Form form, Panel rail)
        {
            host = form;
            BackColor = rail.BackColor;
            DoubleBuffered = true;
            TabStop = false;
            Cursor = Cursors.Hand;
            AccessibleName = "Logoanimation pausieren oder fortsetzen";
            Click += delegate { paused = !paused; Sync(this, EventArgs.Empty); };
            SetStyle(ControlStyles.Selectable, false);
            frames.Tick += delegate { Invalidate(); };
            form.Activated += ActivateMark;
            form.Deactivate += Pause;
            form.Resize += Sync;
            VisibleChanged += Sync;
            rail.Resize += PositionMark;
            PositionMark(rail, EventArgs.Empty);
        }

        void PositionMark(object sender, EventArgs e)
        {
            int room = ((Panel)sender).Height - 420;
            int side = Math.Max(0, Math.Min(244, room));
            SetBounds((244-side)/2, 320+(room-side)/2, side, side);
            Visible = side >= 120;
        }

        bool active, paused;
        void ActivateMark(object sender, EventArgs e) { active=true; Sync(sender,e); }
        void Pause(object sender, EventArgs e) { active=false; frames.Stop(); clock.Stop(); }
        void Sync(object sender, EventArgs e)
        {
            if (Visible && host.WindowState != FormWindowState.Minimized &&
                active
                && !paused)
            {
                frames.Start(); clock.Start();
            }
            else { frames.Stop(); clock.Stop(); }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                host.Activated -= ActivateMark;
                host.Deactivate -= Pause;
                host.Resize -= Sync;
                VisibleChanged -= Sync;
                if (Parent != null) Parent.Resize -= PositionMark;
                frames.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 1) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(Width/244f, Width/244f);
            float t = (float)clock.Elapsed.TotalSeconds;
            g.TranslateTransform(122,122 + 4*(float)Math.Sin(t*1.65));
            using (var halo = new GraphicsPath())
            {
                halo.AddEllipse(-109,-109,218,218);
                using (var fill = new PathGradientBrush(halo))
                {
                    fill.CenterColor = Color.FromArgb(154,70,181,255);
                    fill.SurroundColors = new [] { Color.FromArgb(0,100,196,255) };
                    g.FillPath(fill,halo);
                }
            }
            for (int i=0; i<3; i++)
            {
                int r=79+9*i;
                float angle = (i==1 ? -28 : 18)*t + 121*i;
                using (var ring = new Pen(Color.FromArgb(75,63,157,231),1))
                    g.DrawArc(ring,-r,-r,2*r,2*r,angle,134);
                double a = angle*Math.PI/180;
                float x=r*(float)Math.Cos(a), y=r*(float)Math.Sin(a);
                using (var dot = new SolidBrush(Color.FromArgb(135,47,158,246)))
                    g.FillEllipse(dot,x-3,y-3,6,6);
                g.FillEllipse(Brushes.White,x-1.6f,y-1.6f,3.2f,3.2f);
            }
            using (var tilt = new Matrix(1,0,-.14f,1,0,0)) g.MultiplyTransform(tilt);
            using (var n = new GraphicsPath())
            {
                n.AddLines(new Point[]{new Point(-48,43),new Point(-48,-43),new Point(-22,-43),new Point(-22,-32)});
                n.AddBezier(-22,-32,4,-60,47,-47,47,-10);
                n.AddLines(new Point[]{new Point(47,-10),new Point(47,32),new Point(35,44),new Point(17,44),new Point(17,-6)});
                n.AddBezier(17,-6,17,-28,-18,-24,-18,0);
                n.AddLines(new Point[]{new Point(-18,0),new Point(-18,32),new Point(-30,44),new Point(-48,44)});
                n.CloseFigure();
                var state=g.Save();
                g.TranslateTransform(0,5);
                using(var edge = new SolidBrush(Color.FromArgb(31,107,182))) g.FillPath(edge,n);
                g.Restore(state);
                using(var ice = new LinearGradientBrush(new Rectangle(-60,-53,120,110), Color.White,Color.Blue,90f))
                {
                    ice.InterpolationColors = new ColorBlend {
                        Positions=new float[]{0,.32f,.54f,.56f,.92f,1},
                        Colors=new []{Color.White,Color.FromArgb(130,219,255),Color.FromArgb(55,165,252),Color.FromArgb(30,124,224),Color.FromArgb(101,208,255),Color.White}};
                    g.FillPath(ice,n);
                }
                float shift=(t%4.5f)*72-135;
                using(var beam = new LinearGradientBrush(new PointF(shift-26,0),new PointF(shift+26,15),Color.Transparent,Color.White))
                {
                    beam.InterpolationColors = new ColorBlend { Positions=new float[]{0,.5f,1}, Colors=new []{Color.Transparent,Color.FromArgb(210,Color.White),Color.Transparent}};
                    beam.WrapMode=WrapMode.TileFlipX;
                    var clip=g.Save();
                    g.SetClip(new RectangleF(shift-36,-55,72,110));
                    g.FillPath(beam,n);
                    g.Restore(clip);
                }
                g.DrawPath(Pens.White,n);
            }
            for (int i=0;i<7;i++)
            {
                double a=i*2.4;
                float x=(float)Math.Cos(a)*(61+i*6),y=(float)Math.Sin(a)*(61+i*6);
                float s=4+3*(float)Math.Sin(i*4+t*2);
                g.FillPolygon(Brushes.White,new []{new PointF(x-s,y),new PointF(x-1,y-1),new PointF(x,y-1.5f*s),new PointF(x+1,y-1),new PointF(x+s,y),new PointF(x+1,y+1),new PointF(x,y+s*1.5f),new PointF(x-1,y+1)});
            }
        }
    }
}
