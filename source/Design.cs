using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class Theme {
    public static readonly Color Bg=Color.FromArgb(20,24,27), Top=Color.FromArgb(15,18,20), Card=Color.FromArgb(31,37,41), Inner=Color.FromArgb(24,29,33), Field=Color.FromArgb(36,43,47), Line=Color.FromArgb(64,75,81), Mint=Color.FromArgb(126,228,194), Text=Color.FromArgb(239,243,244), Dim=Color.FromArgb(165,177,184), Red=Color.FromArgb(255,113,113);
    public static GraphicsPath Round(RectangleF r,float radius){var p=new GraphicsPath();float d=Math.Max(1,Math.Min(radius*2,Math.Min(r.Width,r.Height)));p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
    public static void Fill(Graphics g,RectangleF r,float rad,Color c){if(r.Width<=0||r.Height<=0)return;using(var p=Round(r,rad))using(var b=new SolidBrush(c))g.FillPath(b,p);}
    public static void Border(Graphics g,RectangleF r,float rad,Color c,float width=1){if(r.Width<=0||r.Height<=0)return;using(var p=Round(r,rad))using(var pen=new Pen(c,width))g.DrawPath(pen,p);}
    public static Color Mix(Color a,Color b,float t){return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
    static readonly Bitmap PainterLogo=LoadProductIcon("Painter.png"),ZBrushLogo=LoadProductIcon("ZBrush.png");
    static Bitmap LoadProductIcon(string name){try{using(var stream=typeof(Theme).Assembly.GetManifestResourceStream(name)){if(stream==null)return null;using(var image=new Bitmap(stream)){var bitmap=new Bitmap(image);bitmap.MakeTransparent(Color.White);return bitmap;}}}catch{return null;}}
    public static void Icon(Graphics g,string kind,RectangleF r,Color c){
        Bitmap product=kind=="pt"?PainterLogo:kind=="zb"?ZBrushLogo:null;
        if(product!=null){var save=g.Save();g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(product,r);g.Restore(save);return;}

        var old=g.Save();g.TranslateTransform(r.X,r.Y);g.ScaleTransform(r.Width/24f,r.Height/24f);g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var p=new Pen(c,1.9f)){p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
            switch(kind){
                case "plus":g.DrawLine(p,4,12,20,12);g.DrawLine(p,12,4,12,20);break;
                case "x":g.DrawLine(p,6,6,18,18);g.DrawLine(p,18,6,6,18);break;
                case "minus":g.DrawLine(p,5,12,19,12);break;
                case "max":g.DrawRectangle(p,5,5,14,14);break;
                case "restore":g.DrawRectangle(p,4,8,12,12);g.DrawLines(p,new[]{new Point(8,8),new Point(8,4),new Point(20,4),new Point(20,16),new Point(16,16)});break;
                case "trash":g.DrawLine(p,3,6,21,6);g.DrawLines(p,new[]{new Point(6,6),new Point(7,21),new Point(17,21),new Point(18,6)});g.DrawLines(p,new[]{new Point(9,6),new Point(9,3),new Point(15,3),new Point(15,6)});g.DrawLine(p,10,10,10,17);g.DrawLine(p,14,10,14,17);break;
                case "folder":g.DrawPolygon(p,new[]{new Point(3,5),new Point(10,5),new Point(13,8),new Point(21,8),new Point(21,20),new Point(3,20)});break;
                case "open":g.DrawLines(p,new[]{new Point(3,19),new Point(3,6),new Point(10,6),new Point(13,9),new Point(20,9)});g.DrawPolygon(p,new[]{new Point(3,19),new Point(7,11),new Point(22,11),new Point(18,19)});break;
                case "upload":g.DrawLines(p,new[]{new Point(3,13),new Point(3,20),new Point(21,20),new Point(21,13)});g.DrawLine(p,12,3,12,15);g.DrawLines(p,new[]{new Point(7,8),new Point(12,3),new Point(17,8)});break;
                case "down":g.DrawLine(p,12,3,12,20);g.DrawLines(p,new[]{new Point(6,14),new Point(12,20),new Point(18,14)});break;
                case "right":g.DrawLine(p,3,12,21,12);g.DrawLines(p,new[]{new Point(14,5),new Point(21,12),new Point(14,19)});break;
                case "swap":g.DrawLine(p,3,7,20,7);g.DrawLines(p,new[]{new Point(15,2),new Point(20,7),new Point(15,12)});g.DrawLine(p,21,17,4,17);g.DrawLines(p,new[]{new Point(9,12),new Point(4,17),new Point(9,22)});break;
                case "chev":g.DrawLines(p,new[]{new Point(5,9),new Point(12,16),new Point(19,9)});break;
                case "chevr":g.DrawLines(p,new[]{new Point(9,5),new Point(16,12),new Point(9,19)});break;
                case "info":g.DrawEllipse(p,2,2,20,20);g.DrawLine(p,12,11,12,17);using(var b=new SolidBrush(c))g.FillEllipse(b,11,6,2,2);break;
                case "layers":g.DrawPolygon(p,new[]{new Point(12,2),new Point(22,8),new Point(12,14),new Point(2,8)});g.DrawLines(p,new[]{new Point(2,12),new Point(12,18),new Point(22,12)});g.DrawLines(p,new[]{new Point(2,16),new Point(12,22),new Point(22,16)});break;
                case "check":g.DrawEllipse(p,2,2,20,20);g.DrawLines(p,new[]{new Point(7,12),new Point(10,15),new Point(17,8)});break;
                case "stop":using(var b=new SolidBrush(c))g.FillRectangle(b,5,5,14,14);break;
                case "clock":g.DrawEllipse(p,2,2,20,20);g.DrawLines(p,new[]{new Point(12,6),new Point(12,12),new Point(16,14)});break;
                case "zb":using(var b=new SolidBrush(Color.FromArgb(140,54,5)))g.FillEllipse(b,1,1,22,22);using(var f=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel))using(var b=new SolidBrush(Color.Orange))using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})g.DrawString("Z",f,b,new RectangleF(0,0,24,24),fmt);break;
                case "pt":using(var b=new SolidBrush(Color.FromArgb(25,35,16)))g.FillRectangle(b,2,2,20,20);using(var pen=new Pen(Color.FromArgb(140,220,38),1.4f))using(var path=Round(new RectangleF(1.5f,1.5f,21,21),4))g.DrawPath(pen,path);using(var f=new Font("Segoe UI",11,FontStyle.Bold,GraphicsUnit.Pixel))using(var b=new SolidBrush(Color.FromArgb(149,233,43)))using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})g.DrawString("Pt",f,b,new RectangleF(0,0,24,24),fmt);break;
            }
        }
        g.Restore(old);
    }
    public static void Logo(Graphics g,RectangleF r){
        var old=g.Save();g.TranslateTransform(r.X,r.Y);g.ScaleTransform(r.Width/64,r.Height/64);g.SmoothingMode=SmoothingMode.AntiAlias;
        Action<PointF[],Color> poly=(pts,c)=>{using(var b=new SolidBrush(c))g.FillPolygon(b,pts);};
        var a=new[]{new PointF(32,33),new PointF(60,46),new PointF(32,60),new PointF(4,46)};
        poly(new[]{new PointF(4,46),new PointF(32,60),new PointF(32,63),new PointF(4,50)},Color.FromArgb(79,183,155));
        poly(new[]{new PointF(32,60),new PointF(60,46),new PointF(60,50),new PointF(32,63)},Color.FromArgb(47,142,124));
        poly(a,Color.FromArgb(126,224,189));
        poly(new[]{new PointF(32,19),new PointF(60,32),new PointF(32,46),new PointF(4,32)},Color.FromArgb(35,91,87));
        poly(new[]{new PointF(4,32),new PointF(32,46),new PointF(32,51),new PointF(4,38)},Color.FromArgb(22,48,49));
        poly(new[]{new PointF(32,46),new PointF(60,32),new PointF(60,38),new PointF(32,51)},Color.FromArgb(18,33,37));
        poly(new[]{new PointF(32,12),new PointF(49,20),new PointF(32,28),new PointF(15,20)},Color.FromArgb(19,40,43));
        using(var p=new Pen(Mint,7.5f)){p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;g.DrawLine(p,32,3,32,29);g.DrawLines(p,new[]{new PointF(21,18),new PointF(32,29),new PointF(43,18)});}
        g.Restore(old);
    }
}
internal class CardPanel:Panel{
    public CardPanel(){DoubleBuffered=true;BackColor=Theme.Card;}
    protected override void OnPaintBackground(PaintEventArgs e){e.Graphics.Clear(Parent==null?Theme.Bg:Parent.BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;Theme.Fill(e.Graphics,new RectangleF(0,0,Width-1,Height-1),10,Theme.Card);Theme.Border(e.Graphics,new RectangleF(.5f,.5f,Width-1,Height-1),10,Theme.Line);}
}
internal class IconLabel:Control{
    public string Glyph; public Color Ink=Theme.Mint;
    public IconLabel(string glyph){Glyph=glyph;SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;}
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);float s=Math.Min(Width,Height);if(Glyph=="logo")Theme.Logo(e.Graphics,new RectangleF((Width-s)/2,(Height-s)/2,s,s));else Theme.Icon(e.Graphics,Glyph,new RectangleF((Width-s)/2,(Height-s)/2,s,s),Ink);}
}
internal class ProButton:Control{
    public string Glyph=""; public bool Primary, Danger, Outline, Selected, TitleBar; public bool RightGlyph; bool hover,pressed;
    public ProButton(string text,string glyph=""){Text=text;Glyph=glyph;TabStop=true;Cursor=Cursors.Hand;Font=new Font("Segoe UI",10,FontStyle.Bold);SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable|ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;}
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;pressed=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){pressed=true;Focus();Invalidate();}base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
    protected override void OnTextChanged(EventArgs e){Invalidate();base.OnTextChanged(e);}
    protected override void OnKeyDown(KeyEventArgs e){if(Enabled&&(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter)){e.Handled=true;OnClick(EventArgs.Empty);}else base.OnKeyDown(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;Color ink=Danger?Theme.Red:Primary?Theme.Bg:Outline||Selected?Theme.Mint:Theme.Text;
        Color fill=TitleBar?Theme.Top:Primary?Theme.Mint:Theme.Field, line=Danger?Theme.Red:Outline||Selected?Theme.Mint:Theme.Line;
        if(TitleBar&&!Selected){fill=hover?(Danger?Color.FromArgb(130,44,46):Theme.Field):Theme.Top;}
        else if(hover&&Enabled)fill=Theme.Mix(fill,Danger?Theme.Red:Theme.Mint,.16f);
        if(pressed)fill=Theme.Mix(fill,Theme.Bg,.16f);
        if(!Enabled){ink=Theme.Mix(ink,Theme.Dim,.65f);fill=Theme.Mix(fill,Theme.Inner,.68f);line=Theme.Mix(line,Theme.Line,.72f);}
        var rect=new RectangleF(1,1,Width-3,Height-3);Theme.Fill(g,rect,TitleBar&&!Selected?4:8,fill);
        if(!TitleBar||Selected)Theme.Border(g,rect,8,line,Selected||Outline?1.5f:1);
        if(Focused&&Enabled)Theme.Border(g,new RectangleF(3,3,Width-7,Height-7),5,Theme.Mint);
        int iconSize=String.IsNullOrEmpty(Glyph)?0:Math.Min(22,Height-10), gap=iconSize>0&&!String.IsNullOrEmpty(Text)?8:0;
        int tw=String.IsNullOrEmpty(Text)?0:TextRenderer.MeasureText(Text,Font,new Size(1000,1000),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;
        int total=tw+iconSize+gap;int x=Math.Max(5,(Width-total)/2);
        if(RightGlyph){TextRenderer.DrawText(g,Text,Font,new Rectangle(10,0,Math.Max(0,Width-iconSize-26),Height),ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);if(iconSize>0)Theme.Icon(g,Glyph,new RectangleF(Width-iconSize-10,(Height-iconSize)/2f,iconSize,iconSize),ink);}
        else{if(iconSize>0){Theme.Icon(g,Glyph,new RectangleF(x,(Height-iconSize)/2f,iconSize,iconSize),ink);x+=iconSize+gap;}if(tw>0)TextRenderer.DrawText(g,Text,Font,new Rectangle(x,0,Math.Max(0,Width-x-3),Height),ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);}
    }
}
internal class ToggleSwitch:Control{
    bool value=true,hover;public event EventHandler CheckedChanged;
    public bool Checked{get{return value;}set{if(this.value==value)return;this.value=value;Invalidate();if(CheckedChanged!=null)CheckedChanged(this,EventArgs.Empty);}}
    public ToggleSwitch(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable|ControlStyles.SupportsTransparentBackColor,true);TabStop=true;BackColor=Color.Transparent;Cursor=Cursors.Hand;Font=new Font("Segoe UI",10);}
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnClick(EventArgs e){if(Enabled)Checked=!Checked;base.OnClick(e);}
    protected override void OnTextChanged(EventArgs e){Invalidate();base.OnTextChanged(e);}
    protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
    protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space){e.Handled=true;OnClick(EventArgs.Empty);}else base.OnKeyDown(e);}
    protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;int h=24,w=43,y=(Height-h)/2;Color track=value?Theme.Mint:Theme.Field;if(!Enabled)track=Theme.Mix(track,Theme.Inner,.65f);if(hover&&Enabled)track=Theme.Mix(track,Theme.Text,.15f);Theme.Fill(g,new RectangleF(0,y,w,h),12,track);Theme.Border(g,new RectangleF(.5f,y+.5f,w-1,h-1),12,value?Theme.Mint:Theme.Line);using(var b=new SolidBrush(Enabled?Theme.Text:Theme.Dim))g.FillEllipse(b,value?w-21:3,y+3,18,18);TextRenderer.DrawText(g,Text,Font,new Rectangle(w+12,0,Math.Max(0,Width-w-12),Height),Enabled?Theme.Text:Theme.Dim,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);if(Focused)Theme.Border(g,new RectangleF(0,0,Width-1,Height-1),5,Theme.Mint);}
}
internal class SweepProgress:Control{
    public bool Running;public float Fraction;float phase;
    readonly Timer timer=new Timer{Interval=28};
    public SweepProgress(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;timer.Tick+=(s,e)=>{if(Running){phase=(phase+0.013f)%1;Invalidate();}};}
    public void SetRunning(bool b){Running=b;if(b)timer.Start();else timer.Stop();Invalidate();}
    protected override void Dispose(bool d){if(d)timer.Dispose();base.Dispose(d);}
    protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;int h=18,y=(Height-h)/2;var rect=new RectangleF(1,y,Width-3,h);Theme.Fill(g,rect,9,Color.FromArgb(48,58,63));Theme.Border(g,rect,9,Theme.Line);using(var path=Theme.Round(rect,9)){var saved=g.Save();g.SetClip(path);if(Fraction>0){using(var b=new SolidBrush(Theme.Mint))g.FillRectangle(b,rect.X,rect.Y,(Width-3)*Math.Min(1,Fraction),h);}
        if(Running){float x=phase*1.3f*Width-.2f*Width;var beam=new RectangleF(x,rect.Y,Math.Max(40,Width*.22f),h);using(var b=new LinearGradientBrush(beam,Color.Transparent,Color.Transparent,0f)){b.InterpolationColors=new ColorBlend{Colors=new[]{Color.FromArgb(0,Theme.Mint),Color.FromArgb(225,Theme.Mint),Color.FromArgb(0,Theme.Mint)},Positions=new[]{0f,.5f,1f}};g.FillRectangle(b,beam);}}g.Restore(saved);}}
}
internal class DropZone:Control{
    public bool Hot;public bool Hovered;public string Prompt="";public bool Busy;
    public DropZone(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;Cursor=Cursors.Hand;Font=new Font("Segoe UI",12,FontStyle.Bold);}
    protected override void OnMouseEnter(EventArgs e){Hovered=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){Hovered=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;var r=new RectangleF(1,1,Width-3,Height-3);Theme.Fill(g,r,8,Hot?Theme.Mix(Theme.Card,Theme.Mint,.13f):Theme.Inner);using(var path=Theme.Round(r,8))using(var pen=new Pen(Busy?Theme.Line:Theme.Mint,Hot?2:1)){pen.DashPattern=new[]{6f,4f};g.DrawPath(pen,path);}int icon=33;int text=TextRenderer.MeasureText(Prompt,Font).Width;int x=Math.Max(6,(Width-text-icon-15)/2);Theme.Icon(g,"upload",new RectangleF(x,(Height-icon)/2f,icon,icon),Busy?Theme.Dim:Theme.Mint);TextRenderer.DrawText(g,Prompt,Font,new Rectangle(x+icon+15,0,Math.Max(0,Width-x-icon-20),Height),Busy?Theme.Dim:Theme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.Left);}
}
