using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Pukey
{
    internal static class Art
    {
        internal static Color C(string hex) { return ColorTranslator.FromHtml("#" + hex); }
        internal static readonly Color Bg = C("191621"), Surface = C("24202F"), Line = C("3B344B"),
            Text = C("FAF5FF"), Secondary = C("C9BED8"), Muted = C("AAA0BA"), Pink = C("FF9BC9"),
            Teal = C("7BE4C5"), Purple = C("C6A2FF"), Gold = C("FFCD79"), Well = C("191620"),
            Red = C("FF919C"), Action = C("F593BF"), Ink = C("32192E");
        internal static readonly Color[] Tints = { Gold, Pink, Purple, Teal };
        internal static float Scale = 1;
        internal static int S(float x) { return (int)Math.Round(x * Scale); }
        internal static Rectangle Rect(float x, float y, float w, float h)
        {
            return new Rectangle(S(x), S(y), S(x + w) - S(x), S(y + h) - S(y));
        }
        internal static Font FontOf(float px, bool bold = false, bool num = false)
        {
            return new Font(num ? "Segoe UI" : "Microsoft YaHei UI", px * Scale,
                bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        internal static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(Scale, Scale);
        }
        internal static void Words(Graphics g, string text, float x, float y, float w, float h,
            float px, Color color, bool bold = false, bool center = false, bool numeric = false)
        {
            if (String.IsNullOrEmpty(text)) return;
            using (var family = new Font(numeric ? "Segoe UI" : "Microsoft YaHei UI", px,
                bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat())
            {
                format.Alignment = center ? StringAlignment.Center : StringAlignment.Near;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags = StringFormatFlags.NoWrap;
                format.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, family, brush, new RectangleF(x, y, w, h), format);
            }
        }
        internal static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            p.AddArc(x, y, r*2, r*2, 180, 90);
            p.AddArc(x+w-2*r, y, r*2, r*2, 270, 90);
            p.AddArc(x+w-2*r, y+h-2*r, r*2, r*2, 0, 90);
            p.AddArc(x, y+h-2*r, r*2, r*2, 90, 90);
            p.CloseFigure();
            return p;
        }
        internal static void Box(Graphics g, float x, float y, float w, float h, float r, Color fill,
            Color border, float stroke = 1)
        {
            using (var p = Round(x,y,w,h,r))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(border,stroke))
            {
                g.FillPath(b,p);
                if (border.A > 0) g.DrawPath(pen,p);
            }
        }
        internal static void Dot(Graphics g, Color c, float x, float y, float r)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b,x-r,y-r,2*r,2*r);
        }
        internal static void Star(Graphics g, Color c, float x, float y, float r)
        {
            float t = r * .26f;
            using (var b = new SolidBrush(c)) g.FillPolygon(b, new [] {
                new PointF(x, y-r), new PointF(x+t,y-t), new PointF(x+r*.82f,y),
                new PointF(x+t,y+t), new PointF(x,y+r), new PointF(x-t,y+t),
                new PointF(x-r*.82f,y), new PointF(x-t,y-t) });
        }
        internal static Pen Stroke(Color color, float w)
        {
            return new Pen(color,w) {StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round};
        }
        internal static void Cocktail(Graphics g, Color col, Color liquid)
        {
            using (var p = Stroke(col,1.85f))
            using (var b = new SolidBrush(liquid))
            {
                g.DrawLines(p, new []{ new Point(-10,-5),new Point(10,-5),new Point(0,5),new Point(-10,-5) });
                g.FillPolygon(b, new[] {new Point(-6,-2),new Point(6,-2),new Point(0,4)});
                g.DrawLine(p,0,5,0,11);
                g.DrawLine(p,-5,11,5,11);
                g.DrawLine(p,4,-5,8,-11);
                Dot(g,liquid,8,-10,2.4f);
            }
        }
        internal static void Symbol(Graphics g, int kind, float x, float y, Color c)
        {
            var state = g.Save();
            g.TranslateTransform(x,y);
            using (var p = Stroke(c,1.8f))
            {
                if (kind == 0)
                {
                    g.DrawEllipse(p,-9,-9,18,18);
                    g.DrawPolygon(p,new[]{new Point(0,-5),new Point(3,0),new Point(0,5),new Point(-3,0)});
                    Star(g,c,8,-8,4);
                }
                if (kind == 1) Cocktail(g,c,c);
                if (kind == 2)
                {
                    g.DrawLines(p,new[]{new Point(-9,0),new Point(0,-7),new Point(9,0)});
                    g.DrawLines(p,new[]{new Point(-9,7),new Point(0,0),new Point(9,7)});
                }
                if (kind == 3)
                {
                    Star(g,c,-2,1,11);
                    Star(g,c,7,-6,5);
                    Star(g,c,7,7,3.2f);
                }
                if (kind == 4)
                {
                    g.DrawArc(p,-7,-7,14,14,206,300);
                    g.DrawLines(p,new[]{new Point(-7,-8),new Point(-7,-3),new Point(-2,-3)});
                }
                if (kind == 5)
                {
                    g.DrawArc(p,-7,-7,14,14,205,304);
                    g.DrawLines(p,new[]{new Point(-7,-8),new Point(-7,-3),new Point(-2,-3)});
                    g.DrawLines(p,new[]{new Point(0,-4),new Point(0,0),new Point(3,2)});
                }
                if (kind == 6)
                {
                    g.DrawPolygon(p,new[] {new Point(-7,-7),new Point(4,-7),new Point(7,-4),new Point(7,7),new Point(-7,7)});
                    g.DrawRectangle(p,-3,-7,5,5);
                    g.DrawRectangle(p,-3,2,6,5);
                }
                if (kind == 7 || kind == 8)
                {
                    g.DrawLine(p,-5,0,5,0);
                    if (kind == 8) g.DrawLine(p,0,-5,0,5);
                }
                if (kind == 9) g.DrawLines(p,new[]{new Point(-5,0),new Point(-1,4),new Point(5,-4)});
            }
            g.Restore(state);
        }
        internal static void Header(Graphics g, int width)
        {
            var state = g.Save();
            g.SetClip(new Rectangle(0,0,width,102));
            using (var bg = new LinearGradientBrush(new Rectangle(0,0,width,102), C("251E32"),C("47283F"),12f))
                g.FillRectangle(bg,0,0,width,102);
            g.TranslateTransform(width-114,52);
            using (var p = new Pen(Color.FromArgb(35,Pink),1))
            {
                g.DrawEllipse(p,-127,-99,254,210);
                g.DrawEllipse(p,-94,-78,188,167);
                g.DrawEllipse(p,-80,-66,160,138);
                g.DrawBezier(p,-234,49,-72,-21,4,100,142,-38);
            }
            foreach (var dot in new[]{new Point(-145,-25),new Point(-121,12),new Point(75,27),
                new Point(-86,37),new Point(98,-24),new Point(49,-35),new Point(-72,-33)}) Dot(g, Purple,dot.X,dot.Y,1.5f);
            Star(g,Gold,-99,-8,8); Star(g,Pink,-59,23,5);
            Star(g,Purple,70,-13,10); Star(g,Gold,90,6,4);
            var card = g.Save();
            g.TranslateTransform(-17,5); g.RotateTransform(-17);
            Box(g,-25,-34,50,68,5,C("423052"),Purple,1.4f);
            Box(g,-21,-30,42,60,3,C("342644"),Color.FromArgb(120,Purple));
            Star(g,Purple,-14,-22,4); Star(g,Purple,0,1,15);
            g.Restore(card);
            g.TranslateTransform(15,-2); g.RotateTransform(13);
            Box(g,-25,-34,50,68,5,C("503049"),Pink,1.5f);
            Box(g,-21,-30,42,60,3,C("3A213B"),Color.FromArgb(115,Pink));
            Star(g,Gold,-15,-23,4); Star(g,Gold,15,23,4);
            g.ScaleTransform(1.32f,1.32f);
            Cocktail(g,C("FFE7F1"),Pink);
            g.Restore(state);
        }
    }

    internal sealed class ActionButton : Button
    {
        internal bool Primary = false, Quiet = false;
        internal int Symbol = -1;
        private bool hover, down;
        internal ActionButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            BackColor = Art.Bg;
        }
        protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover=down=false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down=true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down=false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Art.Setup(g);
            float w=Width/Art.Scale, h=Height/Art.Scale;
            Color fg = Primary ? Art.Ink : Quiet ? Art.Secondary : Art.Text;
            Color fill = Primary ? Art.Action : Quiet ? Art.C("352E44") : Art.C("2C263A");
            Color edge = Primary || Quiet ? Color.Transparent : Art.C("483D59");
            if (!Enabled)
            {
                fg = Art.C("9E90AE");
                fill = Primary ? Art.C("49374D") : Art.C("2A2436");
            }
            else if (hover || down)
            {
                fill = Primary ? (down ? Art.C("E685B5") : Art.C("FFB4D9")) :
                    down ? Art.C("3C304C") : Art.C("493B5E");
                fg = Primary ? Art.Ink : Art.Text;
            }
            if (Focused && ShowFocusCues) edge = Art.Pink;
            bool step = Symbol == 7 || Symbol == 8;
            if (!step || hover || (Focused && ShowFocusCues))
                Art.Box(g, .9f,.9f,w-1.8f,h-1.8f,step?5:8,fill,edge);
            if (Symbol >= 0) Art.Symbol(g,Symbol,step?w/2:22,h/2,fg);
            float shift=Symbol>=0?20:0;
            Art.Words(g,Text,shift,0,w-shift,h,Quiet?13:14,fg,Primary,true);
        }
    }
}
