// UI layer: macOS-inspired spacing and surfaces, with the original blue palette.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KillAllBack
{
    internal static class MotionCurve
    {
        // Invert x(t), then evaluate y(t): cubic-bezier(.23,1,.32,1).
        internal static double Ease(double x)
        {
            if(x<=0)return 0;if(x>=1)return 1;
            double lo=0,hi=1,t=0;
            for(int i=0;i<24;i++){t=(lo+hi)/2;double a=1-t;double px=3*a*a*t*.23+3*a*t*t*.32+t*t*t;if(px<x)lo=t;else hi=t;}
            return 1-Math.Pow(1-t,3);
        }
    }
    internal sealed class ProgressTrack : ThemedControl
    {
        private readonly Timer timer=new Timer();
        private readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        private double shown,from,target,changed;
        private bool unknown,reduced,stopped;
        internal event Action<double> Sample;
        internal double Value{get{return shown;}}
        internal bool Running{get{return timer.Enabled;}}
        internal ProgressTrack(){timer.Interval=15;timer.Tick+=delegate{Advance(clock.Elapsed.TotalMilliseconds);Invalidate();};}
        internal void SetTarget(double value,bool indeterminate,bool reduce,bool stop)
        {
            double now=clock.Elapsed.TotalMilliseconds;bool wasUnknown=unknown;Advance(now);
            value=Math.Max(target,Math.Max(0,Math.Min(99,value)));
            if(value!=target||wasUnknown!=indeterminate){from=shown;target=value;changed=now;}
            unknown=indeterminate;reduced=reduce;stopped=stop;
            if(reduced)shown=target;
            if(!stopped&&!reduced&&(unknown||shown<target))timer.Start();else timer.Stop();
            Invalidate();
        }
        internal void Advance(double now)
        {
            double duration=Motion.Duration(Fx.Progress);
            if(!unknown)shown=Math.Max(shown,from+(target-from)*MotionCurve.Ease((now-changed)/duration));
            if(Sample!=null)Sample(shown);
            if(!unknown&&now-changed>=duration)timer.Stop();
        }
        internal void Finish(){timer.Stop();stopped=true;}
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            RectangleF r=new RectangleF(0,0,Width,Height);
            using(var p=Theme.Rounded(r,Height/2F))using(var b=new SolidBrush(Theme.Track))g.FillPath(b,p);
            if(unknown)
            {
                double phase=reduced?.5:(clock.Elapsed.TotalMilliseconds%1400)/1400;
                float span=Width*.25F;r.X=(float)((Width+span)*phase-span);r.Width=span;
                var state=g.Save();g.SetClip(ClientRectangle);
                using(var p=Theme.Rounded(r,Height/2F))Theme.FillGradient(g,p,r,Color.FromArgb(47,145,245),Theme.Primary,0);
                g.Restore(state);
            }
            else
            {
                r.Width=(float)(Width*shown/100);
                if(r.Width>.1F)using(var p=Theme.Rounded(r,Height/2F))Theme.FillGradient(g,p,r,Color.FromArgb(47,145,245),Theme.Primary,0);
            }
        }
    }
    // 处理 WM_DPICHANGED 的窗体：把窗口拖到另一块 DPI 不同的显示器、或运行中改系统
    // 缩放时采用建议矩形，并按当前 DPI 从设计单位重新布局，避免反复乘比率的累计误差。
    // （docs/KNOWN-ISSUES.md：PerMonitorV2 下未处理 WM_DPICHANGED，原来只能重启程序）。
    // 运行在 system-DPI-aware 下时这个分支不会触发，等同于原来的行为。
    // Standard Windows non-client frame. The OS owns caption buttons, dragging,
    // hit testing, system menu, Snap, resizing and accessibility.
    internal class DpiAwareForm : Form
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int value, int size);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        private float dpi = InitialDpi();
        private Icon shellIcon;
        private bool frameLayoutQueued;
        public float UiScale { get { return dpi / 96F; } }
        public event EventHandler UiDpiChanged;
        public event EventHandler UiLayoutSettled;
        public DpiAwareForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            ControlBox = true; ShowIcon = true;
            BackColor = Theme.Bg;
            Padding = Padding.Empty;
            try { shellIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);if(shellIcon!=null)Icon=shellIcon; } catch { }
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if(!IsHandleCreated || frameLayoutQueued || IsDisposed) return;
            frameLayoutQueued=true;
            BeginInvoke(new MethodInvoker(delegate {
                frameLayoutQueued=false;
                if(!IsDisposed){PerformLayout();if(UiLayoutSettled!=null)UiLayoutSettled(this,EventArgs.Empty);}
            }));
        }
        protected override void OnShown(EventArgs e)
        {
            if(StartPosition!=FormStartPosition.Manual)
            {
                Rectangle wa=Screen.FromHandle(Handle).WorkingArea;int gap=(int)Math.Round(16*UiScale);
                int width=Math.Min(Width,wa.Width-gap*2),height=Math.Min(Height,wa.Height-gap*2);
                if(width>0&&height>0)Bounds=new Rectangle(Math.Max(wa.Left+gap,Math.Min(Left,wa.Right-gap-width)),Math.Max(wa.Top+gap,Math.Min(Top,wa.Bottom-gap-height)),width,height);
            }
            base.OnShown(e);
        }
        protected override void Dispose(bool disposing) {base.Dispose(disposing);if(disposing&&shellIcon!=null){shellIcon.Dispose();shellIcon=null;}}
        private static float InitialDpi()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { return g.DpiX; } } catch { return 96; }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { uint value = GetDpiForWindow(Handle); if (value > 0) dpi = value; } catch { }
            ApplyCorners();
        }
        private void ApplyCorners() { try { int round = 2, caption = ColorTranslator.ToWin32(Theme.Bg), ink = ColorTranslator.ToWin32(Theme.Text); DwmSetWindowAttribute(Handle, 33, ref round, 4); DwmSetWindowAttribute(Handle, 35, ref caption, 4); DwmSetWindowAttribute(Handle, 36, ref ink, 4); } catch { } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0)
            {
                float next = (m.WParam.ToInt64() & 65535); if (next <= 0) next = dpi;
                dpi = next;
                MinimumSize=new Size((int)Math.Round(360*UiScale),(int)Math.Round(420*UiScale));
                ApplyUiScale(this, UiScale);
                if (m.LParam != IntPtr.Zero)
                {
                    RECT r=(RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam,typeof(RECT));
                    Bounds=new Rectangle(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top);
                }
                ApplyCorners(); if (UiDpiChanged != null) UiDpiChanged(this, EventArgs.Empty);
                PerformLayout(); Invalidate(true); m.Result = IntPtr.Zero; return;
            }
            base.WndProc(ref m);
        }
        internal static void ApplyUiScale(Control root, float scale)
        {
            foreach (Control c in root.Controls)
            {
                ThemedControl themed=c as ThemedControl;
                if(themed!=null){themed.UiScale=scale;themed.Invalidate();}
                CardPanel card=c as CardPanel;
                if(card!=null && card.Padding!=Padding.Empty)card.Padding=new Padding((int)Math.Round(12*scale));
                RoundedField field=c as RoundedField;if(field!=null)field.UpdateInputLayout();
                ApplyUiScale(c,scale);
            }
        }
    }

    internal class AppleComboBox : ComboBox
    {
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(m.Msg!=15&&m.Msg!=0x318)return;
            if(Width<24||Height<10)return;
            using(Graphics g=m.Msg==0x318&&m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):Graphics.FromHwnd(Handle))
            {
                float scale=g.DpiX/96F;float edge=2*scale;
                using(Pen border=new Pen(BackColor,edge*2))g.DrawRectangle(border,0,0,Width-1,Height-1);
                RectangleF arrow=new RectangleF(Width-22*scale,0,22*scale,Height);
                using(var b=new SolidBrush(BackColor))g.FillRectangle(b,arrow);
                g.SmoothingMode=SmoothingMode.AntiAlias;float x=arrow.Left+arrow.Width/2,y=Height/2F;
                using(Pen pen=new Pen(Enabled?Theme.Muted:Theme.Line,scale))g.DrawLines(pen,new PointF[]{new PointF(x-3*scale,y-1*scale),new PointF(x,y+2*scale),new PointF(x+3*scale,y-1*scale)});
            }
        }
    }
    internal class RoundedField : CardPanel
    {
        private readonly Control input;
        public bool Search;
        public RoundedField(Control control)
        {
            input=control; Radius=10; Fill=Theme.Surface; BackColor=Theme.Bg;
            TextBox text=input as TextBox; if(text!=null) { text.BorderStyle=BorderStyle.None; text.AutoSize=false; }
            ComboBox combo=input as ComboBox; if(combo!=null) {
                combo.FlatStyle=FlatStyle.Flat;combo.BackColor=Theme.Surface;combo.ForeColor=Theme.Text;
                combo.DrawMode=DrawMode.OwnerDrawFixed;
                combo.DrawItem+=delegate(object sender,DrawItemEventArgs e){e.DrawBackground();if(e.Index>=0)TextRenderer.DrawText(e.Graphics,combo.Items[e.Index].ToString(),combo.Font,e.Bounds,Theme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis);};
            }
            Controls.Add(input);
            input.GotFocus+=delegate {Border=Theme.Primary;Invalidate();}; input.LostFocus+=delegate {Border=Theme.Line;Invalidate();};
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);UpdateInputLayout();
        }
        internal void UpdateInputLayout()
        {
            if(input==null)return;
            int pad=S(12), h=input.PreferredSize.Height;
            int left = Search ? S(34) : pad;
            input.SetBounds(left,Math.Max(2,(Height-h)/2),Math.Max(1,Width-pad-left),h);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!Search) return;
            float y = Height/2F;
            using (var pen = new Pen(input.Focused ? Theme.Primary : Theme.Muted, SF(1.4F)))
            {
                e.Graphics.DrawEllipse(pen,SF(12),y-SF(7),SF(11),SF(11));
                e.Graphics.DrawLine(pen,SF(21),y+SF(2.5F),SF(26),y+SF(7.5F));
            }
        }
    }
    internal class AppleListView : ListView
    {
        [System.Runtime.InteropServices.DllImport("uxtheme.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]private static extern int SetWindowTheme(IntPtr hwnd,string app,string id);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);SetWindowTheme(Handle,"Explorer",null);}
        private ImageList rowImages;
        public AppleListView()
        {
            DoubleBuffered=true; BorderStyle=BorderStyle.None; OwnerDraw=true;
            BackColor=Theme.Surface; ForeColor=Theme.Text; Font=new Font(Theme.UiFont,9.5F);
            DrawColumnHeader+=delegate(object sender,DrawListViewColumnHeaderEventArgs e)
            {
                using(SolidBrush b=new SolidBrush(Theme.Surface))e.Graphics.FillRectangle(b,e.Bounds);
                TextRenderer.DrawText(e.Graphics,e.Header.Text,Theme.GetFont(8.5F,FontStyle.Regular,false),Rectangle.Inflate(e.Bounds,-10,0),Theme.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                using(Pen p=new Pen(Theme.Line))e.Graphics.DrawLine(p,e.Bounds.Left,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1);
            };
            DrawItem+=delegate(object sender,DrawListViewItemEventArgs e) { if(View!=View.Details)e.DrawDefault=true; };
            DrawSubItem+=delegate(object sender,DrawListViewSubItemEventArgs e)
            {
                Color bg=e.Item.Selected?Theme.Bg:Theme.Surface;
                using(SolidBrush b=new SolidBrush(bg))e.Graphics.FillRectangle(b,e.Bounds);
                Rectangle rect=Rectangle.Inflate(e.Bounds,-10,0);
                if(e.ColumnIndex==0 && CheckBoxes)
                {
                    Point pos=new Point(e.Bounds.Left+4,e.Bounds.Top+(e.Bounds.Height-16)/2);
                    CheckBoxRenderer.DrawCheckBox(e.Graphics,pos,e.Item.Checked?System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal:System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal);
                    rect.X+=22;rect.Width=Math.Max(0,rect.Width-22);
                }
                Color ink=e.Item.Selected?Theme.Primary:(e.Item.ForeColor==Theme.Muted?Theme.Muted:Theme.Text2);
                TextRenderer.DrawText(e.Graphics,e.SubItem.Text,Font,rect,ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                using(Pen p=new Pen(Theme.RowLine))e.Graphics.DrawLine(p,e.Bounds.Left,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1);
                if(Focused && e.Item.Focused && e.ColumnIndex==0)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(e.Item.Bounds,-1,-1));
            };
            SetRowScale(1);
        }
        public void SetRowScale(float scale)
        {
            ImageList old=rowImages; rowImages=new ImageList();rowImages.ImageSize=new Size(1,Math.Max(1,(int)Math.Round(36*scale)));SmallImageList=rowImages;if(old!=null)old.Dispose();
        }
        protected override void Dispose(bool disposing) { if(disposing&&rowImages!=null)rowImages.Dispose();base.Dispose(disposing); }
    }
    internal static class AppleUi
    {
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]private static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wp,string text);
        public static void Cue(TextBox input,string text){input.AccessibleName=text;input.HandleCreated+=delegate{SendMessage(input.Handle,0x1501,(IntPtr)1,text);};if(input.IsHandleCreated)SendMessage(input.Handle,0x1501,(IntPtr)1,text);}
        public static RoundedField Field(Control input,Control parent,float scale)
        {
            RoundedField host=new RoundedField(input);host.UiScale=scale;parent.Controls.Add(host);return host;
        }
        public static CardPanel ListHost(ListView list,Control parent,float scale)
        {
            CardPanel host=new CardPanel();host.Radius=18;host.UiScale=scale;host.BackColor=Theme.Bg;
            host.Padding=new Padding((int)(12*scale));list.Dock=DockStyle.Fill;host.Controls.Add(list);parent.Controls.Add(host);return host;
        }
        public static Panel Content(Form form)
        {
            Panel panel=new Panel();panel.BackColor=Theme.Bg;panel.Dock=DockStyle.Fill;
            List<Control> items=new List<Control>();foreach(Control c in form.Controls)items.Add(c);
            foreach(Control c in items)panel.Controls.Add(c);form.Controls.Add(panel);return panel;
        }
    }

    internal static class Theme
    {

        public static Color Bg, Surface, Card, Line, Track, Muted, Text2, Text;
        public static Color Coral, CoralDeep, Yellow, Violet, Mint, Sky, Emerald, EmeraldDot, Attention, BarAfter;
        public static Color Blue;                 // 明细数据条：克莱因蓝
        public static Color OnCoralInk, OkText;
        public static Color Ring1, Ring2, Ring3;
        public static Color HeroBg, HeroInk, HeroSoft, HeroLine, HeroPlate;

        // v1.1.5-dev 新增令牌
        public static Color HeroTop, HeroMid, HeroBottom;    // 首卡克莱因蓝渐变
        public static Color HeroTrack;                       // 首卡环形轨道（半透明白）
        public static Color BarBeforeTop, BarBeforeBottom;   // 对比柱「清理前」竖向渐变
        public static Color RowLine, HeadLine;               // 表格行线 / 表头线
        public static Color Success, WarnInk, DangerInk, DangerDot, Muted2;
        public static Color SecondaryLine;                   // 次要按钮描边
        public static Color ProcessCard, ProcessLine, ChipBg, ChipLine;
        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();

        public static void Apply()
        {
            Bg = Color.FromArgb(243,247,252);
            Surface = Card = Color.White;
            Line = Color.FromArgb(215,229,244);
            Track = Color.FromArgb(232,243,255);
            Muted = Color.FromArgb(87,112,141);
            Muted2 = Color.FromArgb(105,129,153);
            Text2 = Color.FromArgb(41,74,108);
            Text = Color.FromArgb(16,43,75);
            HeroTop = Color.FromArgb(107,168,255);
            HeroMid = Color.FromArgb(238,248,255);
            HeroBottom = Color.FromArgb(62,84,210);
            HeroSoft = Color.FromArgb(217, 0xFF, 0xFF, 0xFF);
            HeroLine = Color.FromArgb(56, 0xFF, 0xFF, 0xFF);
            HeroTrack = Color.FromArgb(66, 0xFF, 0xFF, 0xFF);
            HeroPlate = Color.FromArgb(0, 0, 0, 0);
            BarBeforeTop = Color.FromArgb(0xBF, 0xE3, 0xFF);
            BarBeforeBottom = Color.FromArgb(0x8F, 0xC7, 0xFF);
            BarAfter = Color.FromArgb(107, 0xFF, 0xFF, 0xFF);
            RowLine = Color.FromArgb(233,239,247);
            HeadLine = SecondaryLine = Color.FromArgb(204,221,238);
            Success = OkText = Color.FromArgb(8,121,102);
            WarnInk = Color.FromArgb(155,91,0);
            DangerInk = Color.FromArgb(188,48,44);
            DangerDot = Color.FromArgb(208,55,49);
            ProcessCard = Surface;
            ProcessLine = Line;
            ChipBg = Color.FromArgb(26, 0x22, 0xC5, 0x5E);
            ChipLine = Color.FromArgb(82, 0x22, 0xC5, 0x5E);

            Ring1 = Color.White;
            Ring2 = Ring3 = Ring1;
            Coral = Color.FromArgb(7,101,207);
            CoralDeep = Color.FromArgb(6,89,185);
            Blue = Coral;
            Yellow = Color.FromArgb(155,91,0);
            Violet = Color.FromArgb(0x65, 0x5A, 0xB8);
            Mint = BarBeforeTop;
            Sky = BarBeforeBottom;
            Emerald = Success;
            EmeraldDot = Success;
            Attention = Color.FromArgb(155,91,0);
            OnCoralInk = Color.White;
            HeroInk = Color.White;
            HeroBg = HeroMid;
            Primary = Coral;
            PrimaryHover = CoralDeep;
            OnPrimary = OnCoralInk;
            Ok = OkText;
            Warn = WarnInk;
            Danger = DangerInk;
            OkFill = Success;
            WarnFill = Color.FromArgb(0xF5, 0x9E, 0x0B);
            DangerFill = DangerDot;
        }

        public static Color Primary, PrimaryHover, OnPrimary, Ok, Warn, Danger, OkFill, WarnFill, DangerFill;

        // Paint methods share a small point-size cache so repeated invalidations
        // never allocate GDI fonts. Point sizes remain correct across DPI changes.
        public static Font GetFont(float size, FontStyle style, bool numeric)
        {
            string family = numeric ? NumFont : UiFont;
            string key = family + "|" + size.ToString("R", CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (FontCache)
            {
                Font font;
                if (!FontCache.TryGetValue(key, out font))
                {
                    font = new Font(family, size, style, GraphicsUnit.Point);
                    FontCache.Add(key, font);
                }
                return font;
            }
        }

        static Theme() { Apply(); }

        // 设计字号（pt）：标题 12 / 正文 10 / 列头 9 / 数字 10.5 —— 与预览稿一致。
        public const float FontTitle = 12F;
        public const float FontBody = 10.5F;
        public const float FontHead = 9F;
        public const float FontNum = 10.5F;

        public const string UiFont = "Microsoft YaHei UI";
        public const string NumFont = "Segoe UI";

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) { return p; }
            radius = Math.Max(0, Math.Min(radius, Math.Min(r.Width, r.Height) / 2F));
            float d = radius * 2f;
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 线性渐变填充。angle 用 GDI+ 约定（90 = 自下而上，180 = 自右向左）；
        // CSS 的 140deg 视觉效果 = 从左上到右下，对应这里约 135°。
        public static void FillGradient(Graphics g, GraphicsPath path, RectangleF r, Color from, Color to, float angle)
        {
            if (r.Width <= 0.5F || r.Height <= 0.5F) { return; }
            using (LinearGradientBrush b = new LinearGradientBrush(r, from, to, angle))
            {
                g.FillPath(b, path);
            }
        }

        // 三停渐变：首卡是「亮蓝 → 主蓝 55% → 主蓝」，比两停更接近预览的层次。
        public static void FillGradient3(Graphics g, GraphicsPath path, RectangleF r,
                                         Color from, Color to, float midPos, float angle)
        {
            if (r.Width <= 0.5F || r.Height <= 0.5F) { return; }
            using (LinearGradientBrush b = new LinearGradientBrush(r, from, to, angle))
            {
                ColorBlend blend = new ColorBlend(3);
                blend.Colors = new Color[] { from, to, to };
                blend.Positions = new float[] { 0F, Math.Max(0.01F, Math.Min(0.99F, midPos)), 1F };
                b.InterpolationColors = blend;
                g.FillPath(b, path);
            }
        }

        public static Color Blend(Color a, Color b, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // 在尺寸改变时放大这张径向渐变底图。动画只移动缓存的位图。
        public static readonly Lazy<Bitmap> Frost = new Lazy<Bitmap>(delegate
        {
            const int w = 192, h = 64;
            var image = new Bitmap(w,h);
            var blue = Color.FromArgb(205,231,255);
            for (int x=0; x<w; x++)
                for (int y=0; y<h; y++)
                {
                    double dx=(x/(double)w-.78)/1.18, dy=(y/(double)h-.35)/.99;
                    double r=Math.Sqrt(dx*dx+dy*dy);
                    image.SetPixel(x,y,r<.39 ? Blend(blue,HeroMid,r/.39) : Blend(HeroMid,Color.White,(r-.39)/.40));
                }
            return image;
        });

        internal static void Reflection(Graphics g, RectangleF area, float phase, int alpha)
        {
            float width = area.Width * .44F;
            var band = new RectangleF(area.X-width+(area.Width+width)*phase,area.Y,width,area.Height);
            using (var light = new LinearGradientBrush(band,Color.Transparent,Color.Transparent,0F))
            {
                light.InterpolationColors = new ColorBlend {
                    Colors = new [] { Color.FromArgb(0,Color.White), Color.FromArgb(alpha,Color.White), Color.FromArgb(0,Color.White) },
                    Positions = new [] { 0F,.5F,1F } };
                g.FillRectangle(light,band);
            }
        }

    }

    // 找不到本机应用图标时，按应用类型显示简洁的占位图标。
    internal sealed class AppGlyphs : IDisposable
    {
        enum Kind { Window, Cloud, Music, Capture }
        readonly Dictionary<Kind,Bitmap> cache = new Dictionary<Kind,Bitmap>();

        public Bitmap For(string name)
        {
            string key = name.ToLowerInvariant();
            Kind kind = key.Contains("云盘") || key.Contains("网盘") || key.Contains("drive") || key.Contains("sync") ? Kind.Cloud
                : key.Contains("音乐") || key.Contains("music") || key.Contains("audio") ? Kind.Music
                : key.Contains("截图") || key.Contains("截屏") || key.Contains("snip") || key.Contains("capture") ? Kind.Capture
                : Kind.Window;
            Bitmap image;
            if (!cache.TryGetValue(kind,out image)) cache.Add(kind,image=Draw(kind));
            return image;
        }

        static Bitmap Draw(Kind kind)
        {
            Color color = kind==Kind.Music ? Color.FromArgb(129,88,223) :
                kind==Kind.Capture ? Color.FromArgb(243,105,59) : Color.FromArgb(26,116,231);
            var image = new Bitmap(40,40);
            using (var g = Graphics.FromImage(image))
            using (var pen = new Pen(Color.White, 2.1F) {StartCap=LineCap.Round,EndCap=LineCap.Round})
            using (var tile = Theme.Rounded(new RectangleF(0,0,40,40),10))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Theme.FillGradient(g,tile,new RectangleF(0,0,40,40),Theme.Blend(color,Color.White,.27),color,70);
                switch (kind)
                {
                    case Kind.Cloud:
                        using(var cloud=new GraphicsPath())
                        {
                            cloud.AddBezier(16,27,5,27,6,12,16,12);
                            cloud.AddBezier(16,12,20,12,23,14,24,18);
                            cloud.AddBezier(24,18,33,17,32,27,26,27);
                            cloud.CloseFigure();
                            g.DrawPath(pen,cloud);
                        }
                        break;
                    case Kind.Music:
                        g.DrawEllipse(pen,11,22,9,9);
                        g.DrawLines(pen,new []{new Point(20,26),new Point(20,9),new Point(27,13)});
                        break;
                    case Kind.Capture:
                        g.DrawEllipse(pen,10,10,6,6);
                        g.DrawEllipse(pen,10,24,6,6);
                        g.DrawLine(pen,15,25,28,11);
                        g.DrawLine(pen,15,15,28,29);
                        break;
                    default:
                        using(var frame=Theme.Rounded(new RectangleF(9,11,22,18),4)) g.DrawPath(pen,frame);
                        g.DrawLine(pen,9,17,31,17);
                        break;
                }
            }
            return image;
        }

        public void Dispose()
        {
            foreach(Bitmap image in cache.Values) image.Dispose();
            cache.Clear();
        }
    }

    // 保留原生 Button 的键盘和辅助功能语义，统一页签和操作按钮的高光边缘。
    internal sealed class GlassButton : Button
    {
        internal bool Tab;
        private bool selected;
        private readonly Timer shine = new Timer { Interval = 15 };
        private readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        internal bool Selected
        {
            get { return selected; }
            set
            {
                if (selected == value) return;
                selected = value;
                shine.Stop();
                if (value && Visible && IsHandleCreated && Motion.Enabled(Fx.Tab))
                {
                    clock.Restart();
                    shine.Start();
                }
                Invalidate();
            }
        }

        internal GlassButton()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            shine.Tick += delegate {
                if (clock.ElapsedMilliseconds >= Motion.Duration(Tab ? Fx.Tab : Fx.Button)) shine.Stop();
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) shine.Dispose();
            base.Dispose(disposing);
        }
        private bool hover;
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            if(!Tab && Motion.Enabled(Fx.Button)) { clock.Restart(); shine.Start(); }
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float scale = g.DpiX / 96F;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (BackColor != Color.Transparent) g.Clear(Parent.BackColor);
            bool primary = BackColor == Theme.Primary;
            var r = new RectangleF(.5F, .5F, Width-1, Height-1);
            if (!Tab || Selected || hover || Focused)
            {
                Color fill = !Enabled ? Theme.Track : primary ? (hover ? Theme.PrimaryHover : Theme.Primary)
                    : Selected ? Theme.Blend(Theme.Surface, Theme.Primary, .14) : hover ? Theme.Track : Theme.Surface;
                using (var path = Theme.Rounded(r, (Tab ? 16 : 8) * scale))
                using (var edge = new Pen(Focused && ShowFocusCues ? Theme.Primary :
                    Selected ? Theme.Blend(Theme.Line,Theme.Primary,.18) : primary ? fill : Theme.Line, scale))
                {
                    Theme.FillGradient(g,path,r,Theme.Blend(fill,Color.White,primary ? .07 : .025),fill,90);
                    if (shine.Enabled)
                    {
                        var state = g.Save();
                        g.SetClip(path);
                        Theme.Reflection(g,r,clock.ElapsedMilliseconds/Motion.Duration(Tab ? Fx.Tab : Fx.Button),70);
                        g.Restore(state);
                    }
                    g.DrawPath(edge,path);
                }
            }
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled ? ForeColor : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Base class: double-buffered painting + a design-unit scaler so that hand
    // written offsets follow the monitor DPI the same way control bounds do.
    internal class ThemedControl : Control
    {
        public float UiScale = 1F;

        // 窗口换到另一块 DPI 不同的显示器时，手写的设计单位偏移也要跟着变，
        // 否则自绘内容会和被 ScaleTree 缩放过的控件边界错位。
        public void RescaleBy(float factor)
        {
            if (factor <= 0F) { return; }
            UiScale *= factor;
            Invalidate();
        }

        public ThemedControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        protected int S(float v) { return (int)Math.Round(v * UiScale); }
        protected float SF(float v) { return v * UiScale; }
    }

    // Rounded surface with a hairline border (cards 16, popups 20).
    internal class CardPanel : ThemedControl
    {
        public override Rectangle DisplayRectangle { get { return new Rectangle(Padding.Left,Padding.Top,Math.Max(0,Width-Padding.Horizontal),Math.Max(0,Height-Padding.Vertical)); } }
        public float Radius = 12F;
        public Color Fill = Theme.Surface;
        public Color Border = Theme.Line;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF r = new RectangleF(SF(0.5F), SF(0.5F), Width - SF(1F), Height - SF(1F));
            using (GraphicsPath p = Theme.Rounded(r, SF(Radius)))
            using (SolidBrush b = new SolidBrush(Fill))
            using (Pen pen = new Pen(Border, SF(1F)))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
        }
    }

    // Buttons with the six required states: default / hover / focus / disabled /
    // busy (loading) / error(= danger tint). Keyboard: Space or Enter activates.
    internal class FlatButton : ThemedControl
    {
        public enum Style { Primary, Secondary, Ghost, Warn }

        public Style Kind = Style.Secondary;
        public bool? Expanded;
        public string BusyText = "正在处理…";
        public bool Danger = false;
        public bool Busy = false;
        private bool hover;
        private bool down;
        private bool focused;
        private readonly Timer feedbackTimer=new Timer();
        private readonly System.Diagnostics.Stopwatch feedbackClock=System.Diagnostics.Stopwatch.StartNew();
        private double feedback,feedbackFrom,feedbackTarget,feedbackChanged;
        private void Feedback(){feedbackFrom=feedback;feedbackTarget=hover||down?1:0;feedbackChanged=feedbackClock.Elapsed.TotalMilliseconds;if(Motion.Enabled(Fx.Button))feedbackTimer.Start();else{feedback=feedbackTarget;feedbackTimer.Stop();Invalidate();}}
        protected override void Dispose(bool disposing){if(disposing)feedbackTimer.Dispose();base.Dispose(disposing);}

        public FlatButton()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            SetStyle(ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
            feedbackTimer.Interval=15;feedbackTimer.Tick+=delegate{double t=(feedbackClock.Elapsed.TotalMilliseconds-feedbackChanged)/Motion.Duration(Fx.Button);feedback=feedbackFrom+(feedbackTarget-feedbackFrom)*MotionCurve.Ease(t);Invalidate();if(t>=1)feedbackTimer.Stop();};
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new ButtonAccessible(this); }
        private class ButtonAccessible : ControlAccessibleObject
        {
            private readonly FlatButton button;
            public ButtonAccessible(FlatButton b) : base(b) {button=b;}
            public override string Name {get{return button.Busy?button.BusyText:button.Text;}set{}}
            public override AccessibleRole Role {get{return AccessibleRole.PushButton;}}
            public override string DefaultAction {get{return "按下";}}
            public override void DoDefaultAction() {if(button.Enabled&&!button.Busy)button.OnClick(EventArgs.Empty);}
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Feedback();Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Feedback();Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { focused = true; Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { focused = false; Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space || keyData == Keys.Enter) { return true; }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                down = true;
                Invalidate();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                down = false;
                Invalidate();
                if (Enabled && !Busy) { OnClick(EventArgs.Empty); }
                e.Handled = true;
            }
            base.OnKeyUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            RectangleF r = new RectangleF(SF(0.5F), SF(0.5F), Width - SF(1F), Height - SF(1F));
            Color fill;
            Color border;
            Color ink;

            if (!Enabled || Busy)
            {
                fill = Theme.Surface;
                border = Theme.Line;
                ink = Theme.Muted;
            }
            else if (Kind == Style.Primary)
            {
                fill = Danger ? Theme.DangerFill : (down ? Theme.CoralDeep : Theme.Blend(Theme.Primary,Theme.PrimaryHover,feedback));
                border = fill;
                ink = Theme.OnPrimary;                // 白字 on #002FA7
            }
            else if (Kind == Style.Secondary)
            {
                fill = Theme.Blend(Theme.Surface,Theme.Bg,feedback);
                border = Theme.SecondaryLine;
                ink = Theme.Text;
            }
            else if (Kind == Style.Warn)
            {
                fill = hover || down ? ControlPaint.Dark(Theme.WarnFill, 0.04F) : Theme.WarnFill;
                border = fill;
                ink = Color.FromArgb(0x3A, 0x24, 0x00);
            }
            else
            {
                fill = (hover || down) ? Theme.Surface : Color.Empty;
                border = Color.Empty;
                ink = hover ? Theme.Text2 : Theme.Muted;
            }

            using (GraphicsPath p = Theme.Rounded(r, SF(8F)))
            {
                if (fill != Color.Empty)
                {
                    if (Kind == Style.Primary && Enabled && !Busy)
                    {
                        Theme.FillGradient(g,p,r,Theme.Blend(fill, Color.White, .07 + .06 * feedback),fill,90);
                        using (var edge = new Pen(Color.FromArgb(115,Color.White), SF(1)))
                            g.DrawLine(edge, SF(9), SF(1.5F), Width-SF(9), SF(1.5F));
                    }
                    else using (SolidBrush b = new SolidBrush(fill)) { g.FillPath(b, p); }
                }
                if (border != Color.Empty)
                {
                    using (Pen pen = new Pen(border, SF(1F))) { g.DrawPath(pen, p); }
                }
                if (focused && Enabled)
                {
                    RectangleF ring = new RectangleF(r.X + SF(2F), r.Y + SF(2F), r.Width - SF(4F), r.Height - SF(4F));
                    using (GraphicsPath rp = Theme.Rounded(ring, SF(7F)))
                    using (Pen pen = new Pen(Color.FromArgb(135,Theme.PrimaryHover), SF(1F)))
                    {
                        g.DrawPath(pen, rp);
                    }
                }
            }

            string text = Busy ? BusyText : Text;
            Font f = Theme.GetFont(Kind == Style.Ghost ? 9.5F : 10F, FontStyle.Regular, false);
            using (SolidBrush b = new SolidBrush(ink))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                float reserve = Expanded.HasValue ? SF(20) : 0;
                g.DrawString(text, f, b, new RectangleF(0, 0, Width-reserve, Height), sf);
                if (Expanded.HasValue)
                {
                    float x = Math.Min(Width-SF(12), (Width + g.MeasureString(text,f).Width)/2 + SF(2));
                    float y = Height/2F, tip = SF(2)*(Expanded.Value ? -1 : 1);
                    using (var chevron = new Pen(ink,SF(1.4F)))
                        g.DrawLines(chevron,new [] { new PointF(x-SF(4),y-tip),new PointF(x,y+tip),new PointF(x+SF(4),y-tip) });
                }
            }
        }
    }

    internal class MemRow
    {
        public string Label = "";
        public string Before = "";
        public string After = "";
        public string Delta = "";
        public Color DeltaColor = Theme.Muted;
        public Color TickColor = Theme.Primary;
    }

    // Memory detail table: title + header + rows, 1px separators, tabular numbers.
    internal class MemTable : ThemedControl
    {
        public float Radius = 12F;
        public string Title = "内存明细";
        public string ColBefore = "清理前";
        public string ColAfter = "清理后";
        public string ColDelta = "变化";
        public List<MemRow> Rows = new List<MemRow>();
        public bool Narrow = false;
        public bool Micro = false;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
            using(GraphicsPath p=Theme.Rounded(new RectangleF(SF(.5F),SF(.5F),Width-SF(1),Height-SF(1)),SF(12)))
            using(SolidBrush b=new SolidBrush(Theme.Surface))using(Pen pen=new Pen(Theme.Line,SF(1))){g.FillPath(b,p);g.DrawPath(pen,p);}
            float pad=SF(20),w=Width-pad*2;bool small=Width<SF(560);float y=SF(20);
            using(SolidBrush ink=new SolidBrush(Theme.Text2))using(SolidBrush muted=new SolidBrush(Theme.Muted))using(Pen line=new Pen(Theme.RowLine,SF(1)))
            using(StringFormat trim=new StringFormat())using(StringFormat right=new StringFormat())
            {
                trim.Trimming=StringTrimming.EllipsisCharacter;trim.FormatFlags=StringFormatFlags.NoWrap;
                right.Alignment=StringAlignment.Far;right.Trimming=StringTrimming.EllipsisCharacter;
                g.DrawString(Title,Theme.GetFont(12,FontStyle.Bold,false),ink,pad,y);y+=SF(34);
                if(!small)
                {
                    float before=pad+w*(Narrow?.72F:.55F),after=pad+w*.79F;
                    g.DrawString(Narrow?"清理前 → 后":"清理前",Theme.GetFont(8.5F,FontStyle.Regular,false),muted,new RectangleF(before-SF(Narrow?210:130),y,SF(Narrow?210:130),SF(20)),right);
                    if(!Narrow)g.DrawString(ColAfter,Theme.GetFont(8.5F,FontStyle.Regular,false),muted,new RectangleF(after-SF(130),y,SF(130),SF(20)),right);
                    g.DrawString(ColDelta,Theme.GetFont(8.5F,FontStyle.Regular,false),muted,new RectangleF(Width-pad-SF(110),y,SF(110),SF(20)),right);y+=SF(26);
                }
                foreach(MemRow row in Rows)
                {
                    float height=SF(small?68:36);
                    g.DrawLine(line,pad,y,Width-pad,y);
                    g.DrawString(row.Label,Theme.GetFont(small?9:9.5F,FontStyle.Regular,false),ink,new RectangleF(pad,y+SF(10),small?w:w*.34F,SF(22)),trim);
                    using(SolidBrush delta=new SolidBrush(row.DeltaColor))
                    {
                        if(small)
                        {
                            g.DrawString(Narrow?(row.Before.Replace(" GB / ","/").Replace(" MiB / ","/")+" → "+row.After.Replace(" GB / ","/").Replace(" MiB / ","/")):row.Before,Theme.GetFont(8.5F,FontStyle.Regular,true),muted,new RectangleF(pad,y+SF(32),Math.Max(SF(100),w-SF(90)),SF(33)));
                            g.DrawString(row.Delta,Theme.GetFont(9F,FontStyle.Regular,true),delta,new RectangleF(Width-pad-SF(88),y+SF(32),SF(88),SF(24)),right);
                        }
                        else
                        {
                            float before=pad+w*(Narrow?.72F:.55F),after=pad+w*.79F;
                            g.DrawString(Narrow?(row.Before.Replace(" GB / ","/").Replace(" MiB / ","/")+" → "+row.After.Replace(" GB / ","/").Replace(" MiB / ","/")):row.Before,Theme.GetFont(9F,FontStyle.Regular,true),ink,new RectangleF(before-SF(Narrow?210:160),y+SF(10),SF(Narrow?210:160),SF(24)),right);
                            if(!Narrow)g.DrawString(row.After,Theme.GetFont(9F,FontStyle.Regular,true),ink,new RectangleF(after-SF(160),y+SF(10),SF(160),SF(24)),right);
                            g.DrawString(row.Delta,Theme.GetFont(9F,FontStyle.Regular,true),delta,new RectangleF(Width-pad-SF(110),y+SF(10),SF(110),SF(24)),right);
                        }
                    }
                    y+=height;
                }
            }
        }
    }

    internal class ProcRow
    {
        public string State = "";
        public string Name = "";
        public string Memory = "";
        public string Path = "";
        public string IconPath;
        public string Folder;
        public Color StateColor = Theme.Muted;
        public bool IsProblem;
        public bool Keepable = false;
        public bool Kept = false;
        public bool CanKeepNextTime;
        public bool KeptNextTime;
        public bool CanUndoKeep;
    }

    // Process list: hand painted, keyboard scrollable, with a restrained paper
    // header and compact state markers. The logo uses the evergreen hero token.
    internal class LogoBox : ThemedControl
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF r = new RectangleF(SF(0.5F), SF(0.5F), Width - SF(1F), Height - SF(1F));
            using (GraphicsPath p = Theme.Rounded(r, SF(12F)))
            {
                Theme.FillGradient3(g, p, r, Theme.HeroTop, Theme.HeroBottom, 0.55F, 135F);
            }
            using (Pen pen = new Pen(Color.White, Math.Max(SF(1.6F), Width * 0.075F)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float cx = Width / 2F;
                float cy = Height / 2F + SF(1F);
                float rad = Width * 0.27F;
                g.DrawArc(pen, cx - rad, cy - rad, rad * 2F, rad * 2F, 300F, 300F);
                g.DrawLine(pen, cx, cy - rad - SF(4F), cx, cy - rad + SF(4F));
            }
        }
    }

    // Status chip: success=green, warning=ochre, busy=evergreen.
    internal class StatusChip : ThemedControl
    {
        public string LabelText = "网络自检正常";
        public bool IsOk = true;
        public bool Busy = false;
        public bool Neutral = false;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF r = new RectangleF(SF(0.5F), SF(0.5F), Width - SF(1F), Height - SF(1F));
            Color dot;
            Color bg;
            Color line;
            Color ink;
            if (Busy)
            {
                dot = Theme.Primary;
                bg = Color.FromArgb(26, Theme.Primary);
                line = Color.FromArgb(82, Theme.Primary);
                ink = Theme.Primary;
            }
            else if (Neutral)
            {
                dot = Theme.Muted;
                bg = Theme.Bg;
                line = Theme.Line;
                ink = Theme.Text2;
            }
            else if (IsOk)
            {
                dot = Theme.EmeraldDot;
                bg = Theme.ChipBg;
                line = Theme.ChipLine;
                ink = Theme.OkText;
            }
            else
            {
                dot = Theme.Attention;
                bg = Color.FromArgb(34, Theme.WarnFill);
                line = Color.FromArgb(92, Theme.WarnFill);
                ink = Theme.WarnInk;
            }
            using (GraphicsPath p = Theme.Rounded(r, SF(999F)))
            using (SolidBrush b = new SolidBrush(bg))
            using (Pen pen = new Pen(line, SF(1F)))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            float dy = Height / 2F;
            using (SolidBrush db = new SolidBrush(dot))
            {
                g.FillEllipse(db, SF(10F), dy - SF(4F), SF(8F), SF(8F));
            }
            Font f = Theme.GetFont(9F, FontStyle.Regular, false);
            using (SolidBrush tb = new SolidBrush(ink))
            using (StringFormat sf = new StringFormat())
            {
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(LabelText, f, tb, new RectangleF(SF(24F), 0, Width - SF(32F), Height), sf);
            }
        }
    }

    // 内存摘要与实时进度
    internal partial class HeroCard : ThemedControl
    {
        public double? UsagePct;
        internal bool MotionActive;
        public string AvailText = "可用 8.79 GB";
        public string FreedLabel = "物理内存已用变化";
        public string HeroText = "0.00";
        public string HeroUnit = "GB";
        public string NoteText = "";
        public string SummaryText = "", AvailableText = "";
        public string CaptionText = "";

        // 清理中（live）态：底部换成「当前动作 + 细粒度进度条 + 一行统计」
        public bool Live = false;
        public string ActionText = "";
        public double ActionPct = 0;
        public string LiveStats = "";
        public bool Indeterminate, Preparing;
        internal readonly ProgressTrack Progress=new ProgressTrack();
        public HeroCard()
        {
            Controls.Add(Progress);
            Progress.Visible = false;
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (frost != null)
            {
                frost.Dispose();
                frost = null;
            }
            int pad = S(Width < SF(560) ? 18 : 28);
            Progress.Bounds = new Rectangle(pad, Height - S(15), Math.Max(1,Width-pad*2), S(5));
        }

        private double elapsed, revealStart, ringStart, ringFrom, ringValue, ringTarget;
        private float phase, reveal = 1;
        private Bitmap frost;
        private bool hovering;
        private float pointerX = .65F, pointerY = .5F, lightX = .65F, lightY = .5F, light;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointerX = (float)e.X / Width;
            pointerY = (float)e.Y / Height;
            hovering = true;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovering = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && frost != null) frost.Dispose();
            base.Dispose(disposing);
        }


        internal void BeginReveal()
        {
            revealStart = elapsed;
            if (Live) launchStart = elapsed;
            reveal = MotionActive ? 0 : 1;
            if (!MotionActive) ringFrom = ringValue = ringTarget = UsagePct.GetValueOrDefault();
            Invalidate();
        }

        internal bool AtRest
        {
            get { return !Live && reveal >= 1 && Motion.Amount(Fx.Ambient)==0; }
        }

        internal void AdvanceGlass(double milliseconds)
        {
            // 按时间平滑跟随指针，移出后逐渐恢复波纹自身的节奏。
            float follow = (float)(1 - Math.Exp(Math.Min(0,elapsed - milliseconds) / 105));
            lightX += (pointerX - lightX) * follow;
            lightY += (pointerY - lightY) * follow;
            light += ((hovering ? Math.Min(1F, Motion.Amount(Fx.Ambient)*.65F) : 0F) - light) * follow;
            elapsed = milliseconds;
            phase = (float)((elapsed % 9600) * Math.PI * 2 / 9600);
            reveal = (float)Math.Min(1, (elapsed - revealStart) / 1200);
            double target = Preparing ? 0 : UsagePct.GetValueOrDefault();
            if (target != ringTarget)
            {
                ringFrom = ringValue;
                ringTarget = target;
                ringStart = elapsed;
            }
            double t = Motion.Amount(Fx.Gauge)>0 ? Math.Max(0,Math.Min(1, (elapsed - ringStart) / (400*Motion.Amount(Fx.Gauge)))) : 1;
            ringValue = ringFrom + (ringTarget - ringFrom) * t*t*(3-2*t);
        }

        // 各层的波峰、斜率、两端及控制点采用卡片宽高的比例。
        static readonly float[,] Waves = {
            { .69F,.38F, .09F,.76F,.55F,1.41F,.82F },
            { .77F,.48F, .24F,.85F,.31F,1.21F,.46F },
            { .63F,.59F,-.11F,.81F,.04F,1.30F,.27F }
        };

        private void PaintGlass(Graphics g)
        {
            float w = Width, h = Height;
            var card = new RectangleF(SF(.5F),SF(.5F),w-SF(1),h-SF(1));
            using (var edge = Theme.Rounded(card,SF(18)))
            {
                var state = g.Save();
                g.SetClip(edge);
                float amp = MotionActive ? Motion.Amount(Live ? (Preparing ? Fx.Ribbon : Fx.Wave) : Fx.Ambient) : 0;
                float drift = (float)Math.Sin(phase)*amp*.58F;
                float rise = (float)Math.Cos(phase)*amp*.58F;
                float offset = MotionActive ? (float)(1 - MotionCurve.Ease(reveal))*amp : 0;
                // 放大模糊纹理的成本远高于平移；只在卡片尺寸改变后重新取样。
                if (frost == null)
                {
                    frost = new Bitmap((int)(w*1.2F), (int)(h*1.3F), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    frost.SetResolution(g.DpiX,g.DpiY);
                    using (var source = Graphics.FromImage(frost))
                        source.DrawImage(Theme.Frost.Value,0,0,frost.Width,frost.Height);
                }
                float dx = light*(lightX-.5F), dy = light*(lightY-.5F);
                g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.DrawImageUnscaled(frost, (int)(-w*(.10F+.059F*drift-.05F*dx)),
                    (int)(-h*(.15F+.095F*rise-.08F*dy)));

                float envelope = amp * (.5F - .5F*(float)Math.Cos(phase));
                using (var rim = new Pen(Color.FromArgb(176,Color.White),SF(1.3F)))
                for (int i=0; i<3; i++)
                {
                    float flow = envelope*(float)Math.Sin(phase+i*2.1);
                    float lift = envelope*(float)Math.Cos(phase+i*1.6);
                    float x = w*(Waves[i,0]+.092F*flow-.055F*offset+.08F*dx);
                    float y = h*(Waves[i,1]+.165F*lift+.12F*offset+.18F*dy);
                    float slope = h*(Waves[i,2]+.19F*flow);
                    float right = h*(Waves[i,4]+.14F*flow);
                    using (var wave = new GraphicsPath())
                    using (var tint = new LinearGradientBrush(card,Color.White,Theme.Primary,90F))
                    {
                        wave.AddBezier(-2,h*Waves[i,3],w*.39F,h*Waves[i,5],x-w*.21F,y+slope,x,y);
                        wave.AddBezier(x,y,x+w*.13F,y-slope*.62F,w*.91F,h*(Waves[i,6]+.18F*lift),w+2,right);
                        g.DrawPath(rim,wave);
                        wave.AddLine(w+2,h+2,-2,h+2);
                        tint.InterpolationColors = new ColorBlend {
                            Colors = new [] { Color.FromArgb(187,Color.White), Color.FromArgb(72,38,148,255), Color.FromArgb(97,Color.White) },
                            Positions = new [] { 0F,Math.Max(.02F,Math.Min(.98F,y/h+.12F)),1F } };
                        g.FillPath(tint,wave);
                    }
                }
                using (var veil = new LinearGradientBrush(card,Color.White,Color.Transparent,0F))
                {
                    veil.InterpolationColors = new ColorBlend {
                        Colors = new [] { Color.FromArgb(249,Color.White), Color.FromArgb(222,Color.White),
                            Color.FromArgb(16,Color.White), Color.FromArgb(0,Color.White) },
                        Positions = new [] { 0F,.31F,.79F,1F } };
                    g.FillRectangle(veil,card);
                }
                if (light > .01F)
                {
                    float radius = Math.Min(w*.25F,h*.94F);
                    using (var halo = new GraphicsPath())
                    {
                        halo.AddEllipse(w*lightX-radius,h*lightY-radius*.65F,radius*2,radius*1.3F);
                        using (var glow = new PathGradientBrush(halo))
                        {
                            glow.CenterColor = Color.FromArgb((int)(145*light),Color.White);
                            glow.SurroundColors = new [] { Color.FromArgb(0,Color.White) };
                            g.FillPath(glow,halo);
                        }
                    }
                }
                DrawEffects(g,card);
                g.Restore(state);
                using (var pen = new Pen(Color.FromArgb(193,221,251),SF(1))) g.DrawPath(pen,edge);
            }
        }

        private void DrawGauge(Graphics g, RectangleF lens)
        {
            float d = lens.Width, cx = lens.X+d/2, cy = lens.Y+d/2;
            bool small = d < SF(102);
            using (var glass = new LinearGradientBrush(lens,Color.White,Color.Transparent,62F))
            using (var edge = new Pen(Color.FromArgb(209,Color.White),SF(1)))
            {
                glass.InterpolationColors = new ColorBlend {
                    Colors = new [] { Color.FromArgb(247,Color.White), Color.FromArgb(153,Color.White), Color.FromArgb(223,238,249,255) },
                    Positions = new [] { 0F,.44F,1F } };
                g.FillEllipse(glass,lens);
                g.DrawEllipse(edge,lens);
            }
            float stroke = d*.056F;
            lens.Inflate(-d*.082F,-d*.082F);
            using (var track = new Pen(Color.FromArgb(214,233,253),stroke)) g.DrawEllipse(track,lens);
            double shown = MotionActive ? ringValue : UsagePct.GetValueOrDefault();
            if (!Preparing && UsagePct.HasValue && shown > 0)
            {
                float sweep = (float)Math.Min(360,shown*3.6);
                using (var blue = new LinearGradientBrush(lens,Color.FromArgb(6,97,207),Color.FromArgb(50,174,255),63F))
                using (var arc = new Pen(blue,stroke) { StartCap=LineCap.Round, EndCap=LineCap.Round })
                    g.DrawArc(arc,lens,-90,sweep);
                double angle = (sweep-90)*Math.PI/180;
                float endX = cx + (float)Math.Cos(angle)*lens.Width/2;
                float endY = cy + (float)Math.Sin(angle)*lens.Height/2;
                using (var halo = new SolidBrush(Color.FromArgb(40,Theme.Primary)))
                    g.FillEllipse(halo,endX-stroke,endY-stroke,stroke*2,stroke*2);
                g.FillEllipse(Brushes.White,endX-stroke*.31F,endY-stroke*.31F,stroke*.62F,stroke*.62F);
            }
            using (var center = new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center })
            using (var ink = new SolidBrush(Theme.Text))
            using (var muted = new SolidBrush(Theme.Text2))
            {
                string value = Preparing || !UsagePct.HasValue ? "—" : Math.Round(UsagePct.Value)+"%";
                g.DrawString(value,Theme.GetFont(small ? 13 : d < SF(120) ? 16.5F : 19.5F,FontStyle.Bold,true),ink,
                    new PointF(cx,cy-SF(small ? 6 : 10)),center);
                g.DrawString(small ? "占用" : "内存占用",Theme.GetFont(small ? 8 : 9,FontStyle.Regular,false),muted,
                    new PointF(cx,cy+SF(small ? 11 : 16)),center);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            DrawContent(g);
        }

        internal void DrawContent(Graphics g)
        {
            PaintGlass(g);
            float h = Height - SF(Live ? 20 : 0);
            bool stacked = Width < SF(480), dense = h < SF(156), compact = Width < SF(760);
            float pad = SF(stacked ? 16 : compact ? 21 : 30);
            float ring = stacked ? SF(83) : Math.Min(h-SF(22),SF(compact ? 106 : 132));
            float x = Width - pad - ring, y = stacked ? SF(10) : (h-ring)/2;
            DrawDial(g,new RectangleF(x,y,ring,ring));
            if (!Live && MotionActive)
                g.TranslateTransform(0,SF(16)*Motion.Amount(Fx.Result)*(float)(1-MotionCurve.Ease(reveal*1.65)));
            using (var trim = new StringFormat { FormatFlags=StringFormatFlags.NoWrap, Trimming=StringTrimming.EllipsisCharacter,
                LineAlignment=StringAlignment.Center })
            using (var ink = new SolidBrush(Theme.Text2))
            using (var accent = new SolidBrush(Theme.PrimaryHover))
            using (var muted = new SolidBrush(Theme.Muted))
            {
                float top = stacked ? SF(12) : (h - SF(dense ? 112 : 139))/2;
                float titleWidth = x-pad-SF(6);
                float numberH = SF(stacked ? 54 : dense ? 47 : 60);
                float numberSize = stacked ? (Width < SF(350) ? 20 : 26) : dense ? 29 : compact ? 31.5F : 36;
                string digits = HeroText.Replace('-', '−');
                var numberFont = Theme.GetFont(numberSize,FontStyle.Bold,true);
                var unitFont = Theme.GetFont(stacked ? 14 : 19,FontStyle.Bold,true);
                float unitWidth = Preparing || HeroUnit.Length==0 ? 0 : g.MeasureString(HeroUnit,unitFont).Width;
                if (g.MeasureString(digits,numberFont).Width + unitWidth > titleWidth)
                    numberFont=Theme.GetFont(stacked ? 16 : 25,FontStyle.Bold,true);
                float numberWidth = Math.Min(titleWidth-unitWidth,g.MeasureString(digits,numberFont).Width);
                g.DrawString(digits,numberFont,accent,new RectangleF(pad-SF(4),top,numberWidth,numberH),trim);
                if(unitWidth>0)
                    g.DrawString(HeroUnit,unitFont,accent,new RectangleF(pad+numberWidth-SF(7),
                        top+(numberFont.GetHeight(g)-unitFont.GetHeight(g))*.32F,unitWidth+SF(4),numberH),trim);
                g.DrawString(FreedLabel,Theme.GetFont(10,FontStyle.Regular,false),ink,
                    new RectangleF(pad,top+numberH,titleWidth,SF(22)),trim);
                float tw = stacked ? Width-2*pad : titleWidth;
                float ty = stacked ? h-SF(56) : top + SF(dense ? 70 : 91);
                Font reading = Theme.GetFont(stacked ? 9F : 9.75F,FontStyle.Regular,false);
                string summary = Live ? ActionText : SummaryText;
                if (!Live && AvailableText.Length>0)
                {
                    float left = g.MeasureString(summary,reading).Width;
                    if (left+SF(23)+g.MeasureString(AvailableText,reading).Width <= tw)
                    {
                        using(var divider = new Pen(Color.FromArgb(187,211,237),SF(1)))
                            g.DrawLine(divider,pad+left+SF(10),ty+SF(2),pad+left+SF(10),ty+SF(20));
                        g.DrawString(AvailableText,reading,ink,new RectangleF(pad+left+SF(21),ty,tw-left-SF(21),SF(22)),trim);
                    }
                    else summary += " · " + AvailableText;
                }
                g.DrawString(summary,reading,ink,new RectangleF(pad,ty,tw,SF(22)),trim);
                g.DrawString(Live ? LiveStats : CaptionText,Theme.GetFont(9,FontStyle.Regular,false),muted,
                    new RectangleF(pad,ty+SF(dense ? 20 : 22),tw,SF(21)),trim);
            }
        }
    }

    internal class ProcList : ThemedControl
    {
        public List<ProcRow> Rows = new List<ProcRow>();
        public bool ShowPath = true;
        public bool Selectable = false;
        public event EventHandler KeptChanged;
        public string Title = "已结束的进程";
        public string Subtitle = "";
        public int Offset = 0;

        public int RowHeight = 32;
        private const int headH = 33;
        private int titleH {get{return Width>=SF(440)?47:Height<SF(240)?40:60;}}

        private const int KeepActionWidth = 80;
        private int RowPadding { get { return Width < SF(800) ? 13 : 20; } }

        private readonly Dictionary<int, Button> keepActions = new Dictionary<int, Button>();
        private readonly ToolTip rowTip = new ToolTip();
        private readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly AppGlyphs glyphs = new AppGlyphs();
        private int tipRow = -1;
        public ProcList()
        {
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            MouseMove += delegate(object sender, MouseEventArgs e) {
                int index = Offset + (e.Y - S(titleH + headH)) / Math.Max(1,S(RowHeight));
                if(e.Y < S(titleH+headH))index=-1;
                if (index == tipRow) return;
                InvalidateRow(tipRow);
                tipRow = index;
                InvalidateRow(tipRow);
                string tip = "";
                if (index >= 0 && index < Rows.Count)
                {
                    ProcRow row = Rows[index];
                    tip = row.Name + "\n" + row.Path;
                    if (keepActions.Count > 0 && Width < SF(430) && row.IconPath != null)
                        tip += "\n" + row.Memory + " MB";
                }
                rowTip.SetToolTip(this, tip);
            };
            MouseLeave += delegate { InvalidateRow(tipRow); tipRow = -1; };
            Disposed += delegate
            {
                rowTip.Dispose();
                glyphs.Dispose();
                foreach (Bitmap image in icons.Values) if (image != null) image.Dispose();
                icons.Clear();
            };
        }

        public void SetKeepActions(Action<ProcRow> activate)
        {
            SuspendLayout();
            foreach (Button action in keepActions.Values) action.Dispose();
            keepActions.Clear();
            for (int i = 0; i < Rows.Count; i++)
            {
                ProcRow row = Rows[i];
                if (!row.CanKeepNextTime) continue;

                var action = new Button
                {
                    Name = "KeepResultRow" + i, TabIndex = i, Visible = false,
                    FlatStyle = FlatStyle.Flat, Font = Theme.GetFont(9.75F, FontStyle.Regular, false),
                    BackColor = Theme.Surface, Cursor = Cursors.Hand,
                    ForeColor = Theme.Primary, UseVisualStyleBackColor = false, UseMnemonic = false,
                    Margin = Padding.Empty
                };
                action.FlatAppearance.BorderSize = 0;
                action.FlatAppearance.MouseOverBackColor = Theme.Track;
                rowTip.SetToolTip(action, row.IconPath);
                action.Click += delegate { activate(row); };
                keepActions.Add(i, action);
                Controls.Add(action);
            }
            RefreshKeepActions();
            ResumeLayout();
        }

        public void RefreshKeepActions()
        {
            int bottom = Offset + VisibleRows();
            foreach (var item in keepActions)
            {
                int index = item.Key;
                Button action = item.Value;
                bool visible = index >= Offset && index < bottom;
                if (!visible && action.Focused) Focus();
                action.Visible = visible;
                ProcRow row = Rows[index];
                action.Text = row.CanUndoKeep ? "撤销保留" : row.KeptNextTime ? "已保留" : "下次保留";
                action.AccessibleName = action.Text + " · " + row.Name + " · " + row.IconPath;
                action.Enabled = row.CanUndoKeep || !row.KeptNextTime;
                if (!visible) continue;
                action.SetBounds(Width - S(RowPadding + KeepActionWidth),
                    S(titleH + headH + (index - Offset) * RowHeight + 3), S(KeepActionWidth), S(RowHeight - 6));
            }
        }

        private Bitmap RowIcon(string path, string name)
        {
            if (string.IsNullOrEmpty(path)) return glyphs.For(name);
            Bitmap icon;
            if (!icons.TryGetValue(path, out icon))
            {
                icons.Add(path, null);
                LoadRowIcon(path);
            }
            return icon ?? glyphs.For(name);
        }

        private void LoadRowIcon(string path)
        {
            Task.Run(delegate
            {
                Bitmap icon = KeepPage.LocalIcon(path);
                if (icon == null) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) { icon.Dispose(); return; }
                        icons[path] = icon;
                        Invalidate();
                    }));
                }
                catch (InvalidOperationException) { icon.Dispose(); }
            });
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(-Math.Sign(e.Delta));
            base.OnMouseWheel(e);
        }

        // 预览时点一下整行即可勾选"这个进程要保留"，勾完由调用方写回 keep.json。
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Selectable) { return; }
            float top = SF(titleH + headH);
            if (e.Y < top) { return; }
            int idx = Offset + (int)((e.Y - top) / SF(RowHeight));
            if (idx < 0 || idx >= Rows.Count) { return; }
            ProcRow row = Rows[idx];
            if (!row.Keepable) { return; }
            row.Kept = !row.Kept;
            Invalidate();
            if (KeptChanged != null) { KeptChanged(this, EventArgs.Empty); }
        }

        private void DrawCheck(Graphics g, float x, float y, bool on)
        {
            float s = SF(15F);
            using (GraphicsPath p = Theme.Rounded(new RectangleF(x, y, s, s), SF(4F)))
            {
                if (on)
                {
                    using (SolidBrush b = new SolidBrush(Theme.Primary)) { g.FillPath(b, p); }
                    using (Pen pen = new Pen(Theme.OnPrimary, SF(1.8F)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + s * 0.24F, y + s * 0.54F),
                            new PointF(x + s * 0.44F, y + s * 0.74F),
                            new PointF(x + s * 0.78F, y + s * 0.30F)
                        });
                    }
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Theme.Surface)) { g.FillPath(b, p); }
                    using (Pen pen = new Pen(Theme.Line, SF(1.2F))) { g.DrawPath(pen, p); }
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int page = Math.Max(1, (Height - S(titleH) - S(headH)) / S(RowHeight) - 1);
            switch (e.KeyCode)
            {
                case Keys.Down: ScrollBy(1); e.Handled = true; break;
                case Keys.Up: ScrollBy(-1); e.Handled = true; break;
                case Keys.PageDown: ScrollBy(page); e.Handled = true; break;
                case Keys.PageUp: ScrollBy(-page); e.Handled = true; break;
                case Keys.Home: ScrollBy(-Offset); e.Handled = true; break;
                case Keys.End: ScrollBy(Rows.Count); e.Handled = true; break;
            }
            base.OnKeyDown(e);
        }

        private int VisibleRows()
        {
            int h = Height - S(titleH) - S(headH) - S(5);
            return Math.Max(1, h / S(RowHeight));
        }

        private void ScrollBy(int rows)
        {
            int max = Math.Max(0, Rows.Count - VisibleRows());
            Offset = Math.Max(0, Math.Min(max, Offset + rows));
            RefreshKeepActions();
            Invalidate();
        }

        public void InvalidateHeader()
        {
            Invalidate(new Rectangle(0, 0, Width, S(titleH + headH + 4)));
        }

        public void InvalidateRow(ProcRow row)
        {
            InvalidateRow(Rows.IndexOf(row));
        }

        private void InvalidateRow(int index)
        {
            if (index < Offset || index >= Offset + VisibleRows()) { return; }
            int top = S(titleH + headH + (index - Offset) * RowHeight);
            Invalidate(new Rectangle(0, top, Width, S(RowHeight + 2)));
        }

        protected override void OnResize(EventArgs e)
        {
            int max = Math.Max(0, Rows.Count - VisibleRows());
            if (Offset > max) { Offset = max; }
            RefreshKeepActions();
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
            using(GraphicsPath p=Theme.Rounded(new RectangleF(SF(.5F),SF(.5F),Width-SF(1),Height-SF(1)),SF(12)))
            using(SolidBrush b=new SolidBrush(Theme.Surface))using(Pen pen=new Pen(Theme.Line,SF(1))){g.FillPath(b,p);g.DrawPath(pen,p);}
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float pad=SF(RowPadding),wide=Width-pad*2;
            bool showActions=keepActions.Count>0;
            bool showMemory=!showActions||Width>=SF(430);
            float actionX=Width-pad-SF(KeepActionWidth);
            float contentRight=showActions?actionX-SF(8):Width-pad;
            using(StringFormat clip=new StringFormat())using(StringFormat right=new StringFormat())
            using(SolidBrush ink=new SolidBrush(Theme.Text))using(SolidBrush muted=new SolidBrush(Theme.Muted))
            using(Pen line=new Pen(Theme.RowLine,SF(1)))
            {
                clip.Trimming=StringTrimming.EllipsisCharacter;clip.FormatFlags=StringFormatFlags.NoWrap;right.Alignment=StringAlignment.Far;right.FormatFlags=StringFormatFlags.NoWrap;
                g.DrawString(Title,Theme.GetFont(12,FontStyle.Bold,false),ink,new RectangleF(pad,SF(12),wide,SF(24)),clip);
                if (Width >= SF(440))
                    g.DrawString(Subtitle,Theme.GetFont(9F,FontStyle.Regular,false),muted,new RectangleF(pad+SF(110),SF(15),wide-SF(110),SF(21)),right);
                else if(titleH>40)
                    g.DrawString(Subtitle,Theme.GetFont(9F,FontStyle.Regular,false),muted,new RectangleF(pad,SF(36),wide,SF(18)),clip);
                using (var wash = new SolidBrush(Color.FromArgb(245,248,252)))
                    g.FillRectangle(wash,SF(1),SF(titleH),Width-SF(2),SF(headH));
                float cy=SF(titleH+8),nameX=pad+SF(Selectable?106:showMemory?78:60),memX=ShowPath?Width*.49F:contentRight;
                float pathX=Width*.53F;
                g.DrawString("状态",Theme.GetFont(9F,FontStyle.Regular,false),muted,pad,cy);
                g.DrawString("应用 / 进程",Theme.GetFont(9F,FontStyle.Regular,false),muted,nameX,cy);
                if(showMemory)g.DrawString("内存 MB",Theme.GetFont(9F,FontStyle.Regular,false),muted,new RectangleF(memX-SF(82),cy,SF(82),SF(20)),right);
                if(ShowPath)g.DrawString("路径 / 说明",Theme.GetFont(9F,FontStyle.Regular,false),muted,pathX,cy);
                if(showActions)
                {
                    using(var center=new StringFormat { Alignment=StringAlignment.Center })
                        g.DrawString("白名单",Theme.GetFont(9F,FontStyle.Regular,false),muted,new RectangleF(actionX,cy,SF(KeepActionWidth),SF(20)),center);
                }
                float top=SF(titleH+headH);
                g.DrawLine(line,1,SF(titleH),Width-1,SF(titleH));
                g.DrawLine(line,1,top,Width-1,top);
                int visible=VisibleRows();
                if(Rows.Count==0)g.DrawString("暂无进程记录",Theme.GetFont(10,FontStyle.Regular,false),muted,new RectangleF(pad,top+SF(20),wide,SF(30)),clip);
                for(int i=0;i<visible&&Offset+i<Rows.Count;i++)
                {
                    ProcRow row=Rows[Offset+i];float y=top+i*SF(RowHeight);
                    if (row.Kept || row.IsProblem || Offset+i == tipRow)
                    {
                        Color tint = row.Kept ? Theme.Primary : row.IsProblem ? Theme.DangerInk : Theme.Primary;
                        using (var b = new SolidBrush(Color.FromArgb(row.Kept ? 26 : 11, tint)))
                        using (var band = Theme.Rounded(new RectangleF(pad-SF(9),y+SF(1),wide+SF(18),SF(RowHeight-2)),SF(7)))
                            g.FillPath(b,band);
                    }
                    float middle=y+SF(RowHeight)*.5F;
                    if(Selectable&&row.Keepable)DrawCheck(g,pad,middle-SF(7.5F),row.Kept);
                    float stateX=pad+(Selectable?SF(24):0);
                    if (nameX-stateX >= SF(74) && row.State.Length <= 4)
                    {
                        using (var dot = new SolidBrush(row.StateColor))
                            g.FillEllipse(dot,stateX,middle-SF(3),SF(6),SF(6));
                        stateX += SF(13);
                    }
                    using(SolidBrush b=new SolidBrush(row.StateColor))g.DrawString(row.State,Theme.GetFont(9F,FontStyle.Regular,false),b,new RectangleF(stateX,middle-SF(9),nameX-stateX-SF(4),SF(22)),clip);
                    float textX = nameX;
                    if (row.IconPath != null)
                    {
                        float iconSize = SF(Width<SF(400)?20:25);
                        g.DrawImage(RowIcon(row.IconPath,row.Name), nameX, y + (SF(RowHeight) - iconSize) / 2, iconSize, iconSize);
                        textX += iconSize + SF(Width<SF(400)?6:10);
                    }
                    float nameRight = showMemory ? memX - SF(76) : contentRight;
                    float nameWidth = Math.Max(SF(24), nameRight - textX - SF(8));
                    string detail = string.IsNullOrEmpty(row.Folder) ? row.Path : row.Folder;
                    bool showPathUnderName = !ShowPath && !string.IsNullOrEmpty(detail);
                    g.DrawString(row.Name,Theme.GetFont(9.75F,FontStyle.Regular,false),ink,
                        new RectangleF(textX,showPathUnderName ? y+SF(5) : middle-SF(9),nameWidth,SF(22)),clip);
                    if (showPathUnderName)
                        g.DrawString(detail,Theme.GetFont(8.25F,FontStyle.Regular,false),muted,
                            new RectangleF(textX,y+SF(26),nameWidth,SF(18)),clip);
                    if(showMemory)g.DrawString(row.Memory,Theme.GetFont(9.75F,FontStyle.Regular,true),ink,new RectangleF(memX-SF(76),middle-SF(9),SF(76),SF(22)),right);
                    if(ShowPath)g.DrawString(row.Path,Theme.GetFont(9F,FontStyle.Regular,false),muted,new RectangleF(pathX,middle-SF(9),contentRight-pathX,SF(22)),clip);
                    if(i<visible-1&&Offset+i<Rows.Count-1)g.DrawLine(line,1,y+SF(RowHeight),Width-1,y+SF(RowHeight));
                }
                if(Rows.Count>visible)
                {
                    float h=Height-top-SF(12),thumb=Math.Max(SF(28),h*visible/Rows.Count),y=top+(h-thumb)*Offset/Math.Max(1F,Rows.Count-visible);
                    using(GraphicsPath p=Theme.Rounded(new RectangleF(Width-SF(9),y,SF(4),thumb),SF(2)))using(SolidBrush b=new SolidBrush(Theme.SecondaryLine))g.FillPath(b,p);
                }
            }
        }
    }
}
