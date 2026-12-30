using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Taktwerk
{
    internal sealed class RoundedButton : Button
    {
        public string Section, Badge;
        public bool Selected;
        private bool hover, pressed;
        public RoundedButton()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            FlatStyle = FlatStyle.Flat;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(17,47,82);
            FlatAppearance.BorderColor = Color.FromArgb(207,226,242);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover=pressed=false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed=true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed=false; Invalidate(); base.OnMouseUp(e); }
        private static GraphicsPath Shape(float x,float y,float w,float h,float r)
        {
            float d=Math.Min(Math.Min(w,h),r*2);
            var p=new GraphicsPath();
            p.AddArc(x,y,d,d,180,90); p.AddArc(x+w-d,y,d,d,270,90);
            p.AddArc(x+w-d,y+h-d,d,d,0,90); p.AddArc(x,y+h-d,d,d,90,90);
            p.CloseFigure(); return p;
        }
        private void Glyph(Graphics g,Color color)
        {
            var state=g.Save();
            g.TranslateTransform(14,Height/2-9);
            using(var p=new Pen(color,1.55f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
            {
                if(Section=="Tweaks")
                {
                    using(var rect=Shape(1,2,16,11,2)) g.DrawPath(p,rect);
                    g.DrawLine(p,9,13,9,16); g.DrawLine(p,6,16,12,16);
                }
                else if(Section=="Übersicht")
                    g.DrawLines(p,new[]{new Point(1,8),new Point(9,1),new Point(17,8),new Point(16,8),new Point(16,16),new Point(11,16),new Point(11,11),new Point(7,11),new Point(7,16),new Point(2,16),new Point(2,8),new Point(1,8)});
                else if(Section=="Fortnite")
                {
                    g.DrawEllipse(p,3,3,12,12);
                    g.DrawLine(p,9,0,9,5); g.DrawLine(p,9,13,9,18);
                    g.DrawLine(p,0,9,5,9); g.DrawLine(p,13,9,18,9);
                }
                else
                    g.DrawLines(p,new[]{new Point(11,2),new Point(14,1),new Point(11,5),new Point(13,7),new Point(17,4),new Point(16,8),new Point(13,10),new Point(10,10),new Point(4,17),new Point(1,14),new Point(8,7),new Point(8,5),new Point(11,2)});
            }
            g.Restore(state);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<4 || Height<4) return;
            var g=e.Graphics;
            g.Clear(Parent==null ? SystemColors.Control : Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool nav=Section!=null;
            var fill=Selected ? Color.FromArgb(16,49,84) : BackColor;
            if(hover && Enabled) fill=Selected ? Color.FromArgb(22,62,104) :
                FlatAppearance.MouseOverBackColor.IsEmpty ? Color.FromArgb(227,242,255) : FlatAppearance.MouseOverBackColor;
            if(pressed) fill=ControlPaint.Dark(fill,.06f);
            var ink=Enabled ? (Selected ? Color.White : ForeColor) : SystemColors.GrayText;
            using(var shape=Shape(.5f,.5f,Width-1,Height-1,nav?12:10))
            using(var brush=new SolidBrush(fill))
            using(var pen=new Pen(ShowFocusCues && Focused ? Color.FromArgb(69,155,248) : nav || Selected ? fill : FlatAppearance.BorderColor))
            {
                g.FillPath(brush,shape); g.DrawPath(pen,shape);
            }
            if(Selected)
                using(var marker=Shape(0,9,3,Height-18,1.5f))
                using(var brush=new SolidBrush(Color.FromArgb(66,153,255))) g.FillPath(brush,marker);
            if(nav) Glyph(g,Selected?Color.FromArgb(141,214,255):Color.FromArgb(54,91,129));
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
            int right=4;
            if(!String.IsNullOrEmpty(Badge))
            {
                right=78;
                var box=new Rectangle(Width-71,(Height-22)/2,61,22);
                using(var chip=Shape(box.X,box.Y,box.Width,box.Height,11))
                using(var brush=new SolidBrush(Selected?Color.FromArgb(28,66,106):Color.FromArgb(207,230,252)))
                using(var font=new Font("Segoe UI",8.5f,FontStyle.Bold))
                {
                    g.FillPath(brush,chip);
                    TextRenderer.DrawText(g,Badge,font,box,Selected?Color.FromArgb(189,225,255):Color.FromArgb(38,88,138),flags|TextFormatFlags.HorizontalCenter);
                }
            }
            int left=nav?42:TextAlign==ContentAlignment.MiddleLeft?10:1;
            if(!nav && TextAlign!=ContentAlignment.MiddleLeft) flags|=TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(left,0,Width-left-right,Height),ink,flags);
        }
    }
}
