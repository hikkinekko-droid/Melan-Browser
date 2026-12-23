using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed class Surface : Panel
{
    public Surface() { DoubleBuffered = true; ResizeRedraw = true; }
}

static class Art
{
    public static Color Chrome = Color.FromArgb(51,51,55);
    public static Color Field = Color.FromArgb(29,29,32);
    public static Color Active = Color.FromArgb(82,82,89);
    public static Color Text = Color.FromArgb(241,241,245);
    public static Color Accent = Color.FromArgb(182,170,255);
    public static GraphicsPath Box(Rectangle rect, int r)
    {
        int d = r*2;
        var path = new GraphicsPath();
        path.AddArc(rect.Left,rect.Top,d,d,180,90);
        path.AddArc(rect.Right-d,rect.Top,d,d,270,90);
        path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);
        path.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    public static void Fill(Graphics g, Color color, Rectangle rect, int r)
    {
        using (var path = Box(rect,r))
        using (var brush = new SolidBrush(color)) g.FillPath(brush,path);
    }
    public static void Icon(Graphics g,string icon,int x,int y,Color color)
    {
        var old = g.Save();
        g.TranslateTransform(x-10,y-10);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = new Pen(color,1.52f) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round })
        using (var brush = new SolidBrush(color))
        {
            switch(icon)
            {
                case "side":
                case "right":
                case "bottom":
                case "top":
                    using(var path=Box(new Rectangle(2,3,16,14),2)) g.DrawPath(p,path);
                    if(icon=="side")g.DrawLine(p,7,3,7,17);
                    else if(icon=="right")g.DrawLine(p,13,3,13,17);
                    else if(icon=="bottom")g.DrawLine(p,2,12,18,12);
                    else g.DrawLine(p,2,8,18,8);
                    break;
                case "back": case "next":
                    int sign=icon=="back"?1:-1;
                    g.DrawLine(p,10+sign*3,3,10-sign*4,10);
                    g.DrawLine(p,10+sign*3,17,10-sign*4,10);break;
                case "refresh":
                    g.DrawArc(p,3,3,14,14,15,302);g.DrawLine(p,16,2,16,6);g.DrawLine(p,12,6,16,6);break;
                case "home":
                    g.DrawLines(p,new[]{new Point(2,9),new Point(10,2),new Point(18,9)});
                    g.DrawLines(p,new[]{new Point(4,8),new Point(4,17),new Point(8,17),new Point(8,12),new Point(12,12),new Point(12,17),new Point(16,17),new Point(16,8)});break;
                case "tabs":
                    using(var path=Box(new Rectangle(2,3,16,14),2))g.DrawPath(p,path);
                    g.DrawLine(p,3,7,17,7);g.DrawLine(p,7,11,10,14);g.DrawLine(p,10,14,13,11);break;
                case "search":
                    g.DrawEllipse(p,3,3,10,10);g.DrawLine(p,12,12,17,17);break;
                case "plus":
                    g.DrawLine(p,3,10,17,10);g.DrawLine(p,10,3,10,17);break;
                case "minus":g.DrawLine(p,4,10,16,10);break;
                case "close":
                    g.DrawLine(p,6,6,14,14);g.DrawLine(p,6,14,14,6);break;
                case "shield":
                    using(var outline=new GraphicsPath()){
                        outline.AddLines(new[]{new Point(10,2),new Point(17,5),new Point(17,9)});
                        outline.AddBezier(17,9,17,14,13,17,10,19);
                        outline.AddBezier(10,19,7,17,3,14,3,9);
                        outline.AddLine(3,9,3,5);outline.CloseFigure();g.DrawPath(p,outline);
                    }
                    g.DrawEllipse(p,8,7,4,4);g.DrawLine(p,10,11,10,13);break;
                case "unsplit":
                    g.DrawRectangle(p,2,3,16,14);g.DrawLine(p,8,3,8,17);
                    g.DrawLine(p,11,8,15,12);g.DrawLine(p,11,12,15,8);break;
                case "download":
                    g.DrawLine(p,10,2,10,12);g.DrawLine(p,5,8,10,13);g.DrawLine(p,15,8,10,13);
                    g.DrawLine(p,3,17,17,17);break;
                case "menu":
                    for(int i=5;i<=15;i+=5)g.DrawLine(p,3,i,17,i);break;
                case "extensions":
                    using(var path=new GraphicsPath()){
                        path.AddLine(3,5,7,5);path.AddArc(7,1,5,6,155,230);path.AddLine(12,5,16,5);
                        path.AddLine(16,5,16,9);path.AddArc(13,8,6,5,-110,220);
                        path.AddLine(16,13,16,17);path.AddLine(16,17,11,17);path.AddArc(6,14,5,6,0,-180);
                        path.AddLine(6,17,3,17);path.CloseFigure();g.DrawPath(p,path);
                    }break;
                case "web":
                    g.DrawEllipse(p,3,3,14,14);g.DrawEllipse(p,7,3,6,14);g.DrawLine(p,3,10,17,10);break;
            }
        }
        g.Restore(old);
    }
}

sealed class RouteBadge : Button
{
    bool hot;
    public Color Signal;
    public RouteBadge(){DoubleBuffered=true;BackColor=Art.Chrome;ForeColor=Art.Text;TabStop=false;}
    protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Art.Chrome);g.SmoothingMode=SmoothingMode.AntiAlias;
        var box=new Rectangle(1,1,Width-3,Height-3);
        Art.Fill(g,hot?Art.Active:Art.Field,box,13);
        using(var path=Art.Box(box,13))
        using(var outline=new Pen(Color.FromArgb(hot?170:55,Signal)))g.DrawPath(outline,path);
        using(var dot=new SolidBrush(Signal))g.FillEllipse(dot,11,11,7,7);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(20,0,Width-40,Height),Art.Text,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        using(var pen=new Pen(Art.Text,1.4f))g.DrawLines(pen,new[]{new Point(Width-17,13),new Point(Width-13,17),new Point(Width-9,13)});
    }
}

sealed class ToolButton : Button
{
    public string Symbol;
    public bool IconRight;
    bool hover;
    public ToolButton(string icon)
    {
        Symbol=icon;Size=new Size(32,32);FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        BackColor=Art.Chrome;ForeColor=Art.Text;TabStop=false;DoubleBuffered=true;
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        if(hover && Enabled) Art.Fill(g,Art.Active,new Rectangle(1,1,Width-2,Height-2),7);
        Art.Icon(g,Symbol,Text.Length==0?Width/2:IconRight?Width-16:16,Height/2,Enabled?ForeColor:Color.FromArgb(138,138,145));
        if(Text.Length>0)TextRenderer.DrawText(g,Text,Font,new Rectangle(32,0,Width-64,Height),ForeColor,
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
    }
}

sealed class MenuStyle : ToolStripProfessionalRenderer
{
    public MenuStyle() : base(new Palette()) {RoundedEdges=false;}
    sealed class Palette : ProfessionalColorTable
    {
        public override Color MenuItemSelected {get{return Art.Active;}}
        public override Color MenuItemBorder {get{return Art.Active;}}
        public override Color MenuBorder {get{return Art.Active;}}
        public override Color ToolStripDropDownBackground {get{return Art.Chrome;}}
        public override Color ImageMarginGradientBegin {get{return Art.Chrome;}}
        public override Color ImageMarginGradientMiddle {get{return Art.Chrome;}}
        public override Color ImageMarginGradientEnd {get{return Art.Chrome;}}
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor=Art.Text;base.OnRenderItemText(e);
    }
}


