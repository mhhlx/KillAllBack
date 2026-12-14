using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace KillAllBack
{
    // 所有绘制和状态更新均在窗口线程。演示时钟只驱动合成数据。
    internal sealed class FlowScene : ThemedControl
    {
        internal sealed class Lane
        {
            internal string Name, Pid, Memory, State;
            internal bool Kept, Exited, Problem;
            internal double End = -10000;
        }

        static readonly string[] Steps = {"启动","扫描","匹配","结束","复查","完成"};
        static readonly int[] Times = {0,1200,2530,3560,6150,7450,9600};
        internal readonly Lane[] Rows = new Lane[6];
        internal int Targets, Kept, Done, Phase;
        internal string Before="", After="", Total="", Detail="", Available="";
        internal double? Usage;
        internal bool Attention, Reviewing, PlanReady;
        int next;
        internal void Record(int pid,string name,double mb,string status,bool exited,bool problem)
        {
            string id="PID "+pid;
            int index=Array.FindIndex(Rows,r=>r!=null && r.Pid==id);
            if(index<0)index=next++%Math.Max(1,6-Math.Min(Kept,2));
            Rows[index]=new Lane{Name=name,Pid=id,Memory=mb.ToString("0")+" MB",State=status,
                End=Time,Exited=exited,Problem=problem};
            if(exited)Done++;
        }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmFlush();
        // 一次播放只允许一个待绘制帧。窗口线程忙时跳过旧请求，避免积压。
        volatile int generation;
        int pending;
        void StartFrames()
        {
            int playback=++generation;
            MethodInvoker draw=delegate {
                try
                {
                    if(playback!=generation)return;
                    Tick();
                    if(!IsDisposed)Update();
                }
                finally { System.Threading.Interlocked.Exchange(ref pending,0); }
            };
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                while(playback==generation)
                {
                    long start=Stopwatch.GetTimestamp();
                    // 远程桌面等环境下合成器可能直接返回。
                    if(DwmFlush()!=0 || Stopwatch.GetTimestamp()-start<Stopwatch.Frequency/500)
                        System.Threading.Thread.Sleep(10);
                    if(playback!=generation)break;
                    if(System.Threading.Interlocked.Exchange(ref pending,1)!=0)continue;
                    try { BeginInvoke(draw); }
                    catch(InvalidOperationException)
                    {
                        System.Threading.Interlocked.Exchange(ref pending,0);
                        if(playback==generation)throw;
                        break;
                    }
                }
            });
        }
        readonly Stopwatch watch = new Stopwatch();
        readonly AppGlyphs glyphs = new AppGlyphs();
        readonly HeroCard card = new HeroCard();
        readonly bool demo;
        readonly Bitmap[] layers=new Bitmap[5];
        bool motion;
        int offset, lastPhase=-1;
        double now, changed, complete=-1;
        internal event Action Finished;
        internal event Action<int> Frame;
        internal bool Playing {get{return watch.IsRunning;}}
        internal double Time {get{return offset+watch.Elapsed.TotalMilliseconds*Speed;}}
        internal double Speed=1;
        int interaction=-1;
        internal void Example(int id)
        {
            Play(9020);
            interaction=id;
        }
        internal FlowScene(bool preview)
        {
            demo=preview;
            motion=Program.AnimationsEnabled();
            SetStyle(ControlStyles.Opaque,true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer,false);
            Dock=DockStyle.Fill;
            AccessibleName=preview?"清理动效预览":"清理进度";

            if(!demo) MouseClick+=delegate { if(complete>=0)End(); };
            if(demo)
            {
                string[] names={"云盘同步","音乐播放器","截图工具","更新助手","资源管理器","PowerShell"};
                int[] pids={6824,4592,1072,9016,2140,8344}, memory={846,552,287,107,182,98};
                for(int i=0;i<6;i++)Rows[i]=new Lane{Name=names[i],Pid="PID "+pids[i],Memory=memory[i]+" MB",Kept=i>=4};
                Targets=4; Kept=2;
            }
        }
        bool prepared;
        // 首次加载、缩放和绘图路径初始化在计时之前完成，避免切换阶段时停帧。
        void PrepareFrames()
        {
            if(prepared || Width<80 || Height<80)return;
            using(var dc=CreateGraphics())
            using(var scratch=new Bitmap(32,32,PixelFormat.Format32bppPArgb))
            {
                scratch.SetResolution(dc.DpiX,dc.DpiY);
                using(var g=Graphics.FromImage(scratch))
                {
                    int oldPhase=Phase;
                    double oldTime=now;
                    int[] points=demo ? new[]{9200,7900,2700,0} : new[]{2700,0};
                    foreach(int point in points)
                    {
                        now=point;
                        Phase=point>=7450?5:1;
                        var state=g.Save();
                        Render(g);
                        g.Restore(state);
                    }
                    if(!demo)
                    {
                        LaneView(g,new Lane{Name="Killer",State="",Pid="",Memory=""},0,10,0,Width-20,SF(48),0,0);
                        Victory(g,0,SF(280));
                    }
                    now=oldTime;
                    Phase=oldPhase;
                }
            }
            prepared=true;
        }
        internal void Play(int ms)
        {
            motion=Program.AnimationsEnabled();
            interaction=-1;
            PrepareFrames();
            offset=ms;
            bool active=Playing;
            watch.Restart();
            if(!active)StartFrames();
            Tick();
        }
        internal void Pause()
        {
            offset=(int)Time;
            watch.Reset();
            generation++;
        }
        internal void Seek(int ms)
        {
            Pause();
            motion=Program.AnimationsEnabled();
            interaction=-1;
            offset=ms;
            Tick();
        }
        internal void Complete()
        {
            if(Attention || !motion || (Power(Fx.Seal)+Power(Fx.Burst)+Power(Fx.Result)==0)){End();return;}
            complete=Time;
            Tick();
        }
        void End()
        {
            Pause();
            if(Finished!=null)Finished();
        }
        float Power(Fx fx){return motion?Motion.Amount(fx):0;}
        static float Limit(double x){return (float)Math.Max(0,Math.Min(1,x));}
        static float Ease(double x){float t=Limit(x);return t*t*(3-2*t);}
        static float Sin(double x){return (float)Math.Sin(x);}
        static float Cos(double x){return (float)Math.Cos(x);}
        static Color Alpha(Color c,double v){return Color.FromArgb((int)(255*Limit(v)),c);}
        void Tick()
        {
            now=Time;
            if(demo)
            {
                if(now>=9600){Pause();offset=9600;now=9600;}
                Phase=0;
                while(Phase<5 && now>=Times[Phase+1])Phase++;
                Done=0;
                for(int i=0;i<6;i++)
                {
                    var row=Rows[i];
                    row.End=4210+i*530;
                    row.Exited=i<4 && now>=row.End;
                    if(row.Exited)Done++;
                    row.State=now<2580+120*i?"已识别":row.Kept?"已保留":now>6660+i*103?"已核实":
                        row.Exited?"已退出":now>=row.End-535?"退出中":"待结束";
                }
                Usage=57-Done*3;
                Before="已用 "+(9.08-Done*.4875).ToString("0.00")+" GB · 可用 "+(6.92+Done*.4875).ToString("0.00")+" GB";
                After="−1.95"; Total="已用 9.08 → 7.13 GB"; Available="可用 8.87 GB";
                Detail=Phase<2?"扫描当前会话":Phase==2?"绿色盾牌表示已保留":Phase==3?"正在等待目标进程退出":"复查进程状态";
                complete=Phase==5?7450:-1;
                if(Frame!=null)Frame((int)now);
            }
            else
            {
                if(complete>=0 && now>=Math.Max(complete,1900)+1250){End();return;}
                Phase=now<810?0:now<1120||(!PlanReady && complete<0)?1:now<1370?2:now<1650?3:
                    complete>=0 && now>=Math.Max(complete,1900)?5:Reviewing || complete>=0?4:3;
            }
            if(lastPhase!=Phase){changed=demo?Times[Phase]:now;lastPhase=Phase;}
            Invalidate();
        }

        Bitmap Layer(int index,string name)
        {
            if(layers[index]==null)
            {
                using(var stream=typeof(FlowScene).Assembly.GetManifestResourceStream("flow-"+name+".png"))
                using(var decoded=new Bitmap(stream))
                    layers[index]=decoded.Clone(new Rectangle(0,0,decoded.Width,decoded.Height),PixelFormat.Format32bppPArgb);
            }
            return layers[index];
        }
        void Caption(Graphics g,string text,float x,float y,float w,float h,float pt,Color color,bool bold=false,bool center=false)
        {
            if(w<=0 || string.IsNullOrEmpty(text))return;
            using(var b=new SolidBrush(color))
            using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=center?StringAlignment.Center:StringAlignment.Near,
                FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
                g.DrawString(text,Theme.GetFont(pt,bold?FontStyle.Bold:FontStyle.Regular,false),b,new RectangleF(x,y,w,h),fmt);
        }
        Bitmap sky;
        bool hasRibbon;
        void Splash(Graphics g,float zoom)
        {
            float x=Width*.5F,y=Height*.36F,pop=Sin(Math.PI*Limit((now-105)/605)),wind=Ease(now/1130);
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            float size=Math.Min(Width/908F,Height/734F);
            float ribbon=Power(Fx.Ribbon),dust=Power(Fx.Dust);
            int margin=S(52);
            if(sky==null || sky.Width!=Width+margin*2 || sky.Height!=Height+margin*2 || hasRibbon!=(ribbon>0))
            {
                if(sky!=null)sky.Dispose();
                hasRibbon=ribbon>0;
                sky=new Bitmap(Width+margin*2,Height+margin*2,PixelFormat.Format32bppPArgb);
                sky.SetResolution(g.DpiX,g.DpiY);
                using(var bg=Graphics.FromImage(sky))
                using(var brush=new LinearGradientBrush(new Rectangle(0,0,sky.Width,sky.Height),Color.FromArgb(184,218,255),Color.White,90))
                {
                    bg.InterpolationMode=InterpolationMode.NearestNeighbor;
                    bg.PixelOffsetMode=PixelOffsetMode.Half;
                    bg.FillRectangle(brush,0,0,sky.Width,sky.Height);
                    bg.DrawImage(Layer(0,"water"),0,0,sky.Width,sky.Height);
                    if(ribbon>0)bg.DrawImage(Layer(1,"corona"),0,0,sky.Width,sky.Height);
                }
            }
            g.DrawImageUnscaled(sky,(int)(-margin+margin*ribbon*.38F*Sin(wind*5)),(int)(-margin+margin*ribbon*(.28F*pop-.42F*zoom)));
            if(dust>0)
            {
                var stars=Layer(2,"drift");
                g.DrawImageUnscaled(stars,(int)(x-stars.Width*.5F+SF(53)*wind*dust),(int)(y-stars.Height*.36F-SF(44)*pop*dust));
            }
            float ripple=Power(Fx.Ripple);
            if(ripple>0)
            {
                var ring=g.Save();
                float scale=1+ripple*(.27F*pop+1.48F*zoom);
                float radius=Math.Min(SF(1.15F),Math.Max(size,Math.Min(Width/640F,Height/580F)))*scale;
                g.TranslateTransform(x,y-SF(62)*zoom*ripple);
                g.RotateTransform(120*ripple*Ease(now/1060));
                g.DrawImage(Layer(3,"orbit-art"),-454*radius,-264*radius,908*radius,734*radius);
                g.Restore(ring);
            }
            float a=Power(Fx.Icon);
            var logo=g.Save();
            float d=Math.Min(SF(94),Height*.15F)*(1+a*(-.085F*Sin(Math.PI*Limit(now/250))+.205F*pop+.04F*Ease(now/470)-.19F*zoom));
            g.TranslateTransform(x,y-SF(74)*zoom*a);
            g.RotateTransform(a*(-5*Sin(Math.PI*Limit(now/300))+6*pop));
            g.InterpolationMode=InterpolationMode.Bilinear;
            var box=new RectangleF(-d/2,-d/2,d,d);
            using(var outline=Theme.Rounded(box,d*.24F))
            using(var edge=new Pen(Alpha(Color.White,.82),SF(10)))
            {
                g.DrawPath(edge,outline);
                g.SetClip(outline,CombineMode.Intersect);
                g.DrawImage(Layer(4,"bootlogo"),box);
                if(a>0)Theme.Reflection(g,box,Ease(now/655),118);
            }
            g.Restore(logo);
            float top=y+Math.Min(SF(70),Height*.135F)+SF(12)*pop*Power(Fx.Icon);
            Caption(g,"Killer",0,top,Width,SF(47),25,Theme.Text,true,true);
            Caption(g, demo?"正在读取保留规则":"正在准备清理",0,top+SF(46),Width,SF(24),10,Theme.Muted,false,true);
        }

        void StepsBar(Graphics g,float height)
        {
            g.FillRectangle(Brushes.White,0,0,Width,height);
            float span=Width/6F;
            bool tiny=Width<SF(520);
            for(int i=0;i<6;i++)
            {
                float x=span*i+SF(tiny?4:14),r=SF(tiny?8:11),y=height/2;
                Color ink=i<Phase?Theme.Ok:i==Phase?Theme.Primary:Theme.Muted;
                using(var bg=new SolidBrush(i==Phase?ink:Alpha(ink,.10)))g.FillEllipse(bg,x,y-r,r*2,r*2);
                Caption(g,i<Phase?"✓":(i+1).ToString(),x,y-r,r*2,r*2,tiny?7:8,i==Phase?Color.White:ink,false,true);
                Caption(g,Steps[i],x+2*r+SF(4),0,span-2*r-SF(tiny?8:18),height,tiny?8:9.5F,ink,i==Phase);
                if(!tiny && i<5)
                {
                    float l=x+SF(62),w=span-SF(75);
                    using(var pen=new Pen(Theme.Line,SF(2)))g.DrawLine(pen,l,y,l+w,y);
                    if(i<=Phase)using(var pen=new Pen(Theme.Primary,SF(2)))g.DrawLine(pen,l,y,l+w*(i<Phase?1:Ease((now-changed)/480)),y);
                }
            }
        }

        void LaneView(Graphics g,Lane row,int i,float pad,float y,float w,float h,float endX,float endY)
        {
            bool small=w<SF(540),tiny=w<SF(400);
            float age=(float)(now-(demo?row.End:Math.Max(row.End,1380+50*i)));
            bool busy=row.State=="退出中" || row.State=="正在结束";
            bool protectedRow=row.Kept && Phase>=2 && (!demo||now>=2580+i*120);
            Color ink=row.Problem?Theme.Danger:protectedRow||row.Exited?Theme.Ok:Theme.Primary;
            float cy=y+h/2, x=pad+SF(12);
            if(busy) using(var b=new SolidBrush(Theme.Track))g.FillRectangle(b,pad+SF(4),y+1,w-SF(8),h-2);
            if(i!=0)using(var line=new Pen(Theme.RowLine))g.DrawLine(line,pad+SF(8),y,pad+w-SF(8),y);
            float d=Math.Min(SF(25),h-SF(4));
            g.DrawImage(glyphs.For(row.Name),x,cy-d/2,d,d);
            float nameW=small?w*.34F:w*.19F;
            Caption(g,row.Name,x+d+SF(8),y,nameW-SF(4),h,9.5F,Theme.Text);
            x+=d+SF(8)+nameW;
            if(!small){Caption(g,row.Pid,x,y,w*.14F,h,9,Theme.Muted);x+=w*.14F;}
            if(!tiny){Caption(g,row.Memory,x,y,SF(73),h,9,ink);x+=SF(75);}
            float tag=pad+w-SF(78);
            float wave=Power(Fx.Pulse),collapse=Power(Fx.Collapse);
            float fraction=row.Exited?(collapse>0?1-Ease(age/(190+130*collapse)):0):1;
            if(tag>x+SF(24))
            {
                using(var pen=new Pen(Alpha(ink,.18),SF(1)))g.DrawLine(pen,x,cy,tag-SF(6),cy);
                using(var pen=new Pen(Alpha(ink,.58),SF(2.4F)){StartCap=LineCap.Round,EndCap=LineCap.Round})
                for(float q=0;q<fraction;q+=SF(5)/(tag-x-SF(18)))
                {
                    float v=.15F+.85F*Math.Abs(Sin(q*16+i+now*.005*wave)*Cos(q*37-now*.003*wave));
                    float amp=h*.16F*v*wave*fraction;
                    g.DrawLine(pen,x+q*(tag-x-SF(18)),cy-amp,x+q*(tag-x-SF(18)),cy+amp);
                }
            }
            float scale=1+Power(Fx.Shield)*.19F*Sin(Math.PI*Limit((now-changed)/500));
            if(protectedRow)
            {
                float r=SF(6)*scale;
                using(var pen=new Pen(ink,SF(1.25F))){
                    g.DrawPolygon(pen,new[]{new PointF(tag,cy-r),new PointF(tag+r,cy-r*.6F),new PointF(tag+r*.8F,cy+r*.6F),new PointF(tag,cy+r),new PointF(tag-r*.8F,cy+r*.6F),new PointF(tag-r,cy-r*.6F)});
                    g.DrawLines(pen,new[]{new PointF(tag-r*.45F,cy),new PointF(tag,cy+r*.38F),new PointF(tag+r*.51F,cy-r*.36F)});
                }
            }
            else using(var pen=new Pen(ink,SF(1.4F)))g.DrawArc(pen,tag-SF(6),cy-SF(6),SF(12),SF(12),busy?(float)(now*.45%360):0,busy?265:360);
            Caption(g,!demo && Phase<=2 && !row.Problem ? (Phase==2 && protectedRow?"已保留":"已识别") : row.State,tag+SF(9),y,SF(66),h,9,ink);
            if(row.Exited && age>=0 && age<800)
            {
                float flight=Power(Fx.Gather);
                for(int j=0;j<38*flight;j++)
                {
                    float t=Ease((age-j*3)/520),f=Sin(Math.PI*t);
                    if(f<.01F)continue;
                    float px=tag+(endX-tag)*t-SF(85+Sin(j)*15)*f;
                    float py=cy+(endY-cy)*t+SF(18)*Cos(j*7)*f;
                    Glow(g,px,py,SF(2+j%4)*flight,f);
                }
            }
        }

        void Glow(Graphics g,float x,float y,float r,float strength)
        {
            if(r<=0 || strength<=0)return;
            using(var b=new SolidBrush(Alpha(Color.CornflowerBlue,.11*strength)))
            {
                for(int i=5;i>=1;i--)
                {
                    float d=r*i*.21F;
                    b.Color=Alpha(i>2?Color.DodgerBlue:Color.DeepSkyBlue,strength*(.055+.18/i));
                    g.FillEllipse(b,x-d,y-d,d*2,d*2);
                }
                b.Color=Alpha(Color.White,strength);
                g.FillEllipse(b,x-r*.18F,y-r*.18F,r*.36F,r*.36F);
                if(r>SF(11))
                {
                    using(var star=new GraphicsPath())
                    {
                        for(int i=0;i<4;i++)
                        {
                            double angle=i*Math.PI/2;
                            star.AddBezier(x+r*Cos(angle),y+r*Sin(angle),x,y,x,y,
                                x-r*Sin(angle),y+r*Cos(angle));
                        }
                        g.FillPath(b,star);
                    }
                }
            }
        }

        void Result(Graphics g,float pad,float w)
        {
            float u=Ease((now-9020)/550);
            float fx=Power(Fx.Result);
            g.TranslateTransform(0,SF(24)*fx*(1-u));
            g.FillRectangle(Brushes.White,0,0,Width,SF(48));
            float tab=interaction==0?Ease((now-9020)/Motion.Duration(Fx.Tab)):0;
            using(var b=new SolidBrush(Theme.Track))
            using(var path=Theme.Rounded(new RectangleF(pad+SF(86)*tab,SF(7),SF(84),SF(34)),SF(16)))
                g.FillPath(b,path);
            Caption(g,"清理结果",pad,0,SF(84),SF(48),10,Theme.Primary,false,true);
            Caption(g,"白名单",pad+SF(86),0,SF(84),SF(48),10,Theme.Text2,false,true);
            Caption(g,"清理完成",pad,SF(58),w,SF(32),16,Theme.Text,true);
            Caption(g,"已结束 4 个进程 · 复查完成",pad,SF(90),w,SF(20),9,Theme.Muted);
            int height=Height<SF(600)?132:171;
            card.UiScale=UiScale;
            card.Size=new Size((int)w,S(height));
            card.HeroText=After;card.HeroUnit="GB";card.FreedLabel="物理内存已用变化";
            card.SummaryText=Total;card.AvailableText=Available;card.CaptionText="采样差包含同期其他系统活动";
            card.UsagePct=Usage;card.Preparing=false;card.MotionActive=false;
            var state=g.Save();
            g.TranslateTransform(pad,SF(121));card.DrawContent(g);
            g.Restore(state);
            float y=SF(121+height);
            Caption(g,interaction==1?"收起内存与网络详情  ⌃":"展开内存与网络详情  ﹀",pad,y,w,SF(40),9.5F,Theme.Muted,false,true);
            y+=SF(40);
            if(interaction==1)
            {
                float h=SF(43)*Ease((now-9020)/Motion.Duration(Fx.Details));
                Caption(g,"物理内存 16 GB · 可用 8.87 GB",pad,y,w,h,9.5F,Theme.Text2);
                y+=h;
            }
            using(var box=Theme.Rounded(new RectangleF(pad,y,w,SF(267)),SF(12)))
            using(var edge=new Pen(Theme.Line))
            {
                g.FillPath(Brushes.White,box);
                g.DrawPath(edge,box);
            }
            Caption(g,"处理记录",pad+SF(14),y,w,SF(45),12,Theme.Text,true);
            if(w>SF(400))Caption(g,"进程工作集累计 1.75 GB",Width-pad-SF(167),y,SF(165),SF(45),9,Theme.Muted);
            y+=SF(45);
            g.FillRectangle(Brushes.AliceBlue,pad+1,y,w-2,SF(32));
            string[] paths={@"C:\Apps\Drive",@"D:\Music",@"C:\Apps\Capture",@"C:\Apps\Updater"};
            for(int i=-1;i<4;i++)
            {
                bool head=i<0;
                float h=SF(head?32:47);
                float top=y+(head?0:SF(14)*fx*(1-Ease((now-9020-50*i)/320)));
                if(interaction==3 && i==0)using(var tint=new SolidBrush(Alpha(Theme.Ok,.09*u)))g.FillRectangle(tint,pad+1,top,w-2,h);
                Caption(g,head?"状态":"● 已结束",pad+SF(13),top,SF(65),h,9,head?Theme.Muted:Theme.Ok);
                float x=pad+SF(w<SF(420)?74:94);
                if(head)Caption(g,"应用 / 进程",x,top,SF(110),h,9,Theme.Muted);
                else
                {
                    g.DrawImage(glyphs.For(Rows[i].Name),x,top+SF(11),SF(25),SF(25));
                    Caption(g,Rows[i].Name,x+SF(33),top+SF(3),SF(92),SF(21),9.5F,Theme.Text);
                    Caption(g,paths[i],x+SF(33),top+SF(24),SF(100),SF(19),8,Theme.Muted);
                }
                if(w>SF(420))Caption(g,head?"内存 MB":Rows[i].Memory.Replace(" MB",".0"),Width-pad-SF(167),top,SF(68),h,9,Theme.Text2,false,true);
                Caption(g,head?"白名单":interaction==3&&i==0?"撤销保留":"下次保留",Width-pad-SF(88),top,SF(78),h,9.5F,head?Theme.Muted:Theme.Primary,false,true);
                y+=h;
                if(i<3)using(var line=new Pen(Theme.RowLine))g.DrawLine(line,pad+1,y,Width-pad-1,y);
            }
            if(interaction==3)Caption(g,"已加入白名单，下次清理生效。",pad,y,w,SF(34),9,Theme.Ok,false,true);
            if(y+SF(50)<Height)
            {
                float pos=Height-SF(49);
                using(var b=new SolidBrush(Theme.Primary))
                using(var path=Theme.Rounded(new RectangleF(pad,pos,SF(128),SF(36)),SF(9)))
                {
                    g.FillPath(b,path);
                    if(interaction==2)Theme.Reflection(g,path.GetBounds(),Ease((now-9020)/Motion.Duration(Fx.Button)),170);
                }
                Caption(g,"重新打开应用",pad,pos,SF(128),SF(36),10,Color.White,false,true);
                Caption(g,"打开日志",pad+SF(136),pos,SF(84),SF(36),10,Theme.Text,false,true);
                Caption(g,"关闭",Width-pad-SF(54),pos,SF(54),SF(36),10,Theme.Muted,false,true);
            }
        }

        void Victory(Graphics g,float y,float h)
        {
            float t=(float)(now-(demo?complete:Math.Max(1900,complete)));
            float k=Power(Fx.Seal),burst=Power(Fx.Burst);
            float x=Width*.5F,cy=y+h*.39F;
            float r=Math.Min(SF(53),h*.23F)*(1+.18F*k*Sin(t*.013)*Limit(1-t/640));
            if(k>0)
            {
                r*=Ease(t/235);
                if(r<1)return;
                for(int i=0;i<4;i++)
                {
                    float a=r*(1.26F+i*.55F+.25F*Sin(t*.004+i)*k);
                    using(var p=new Pen(Alpha(Theme.Primary,.28-i*.05),SF(1.5F)))
                        g.DrawEllipse(p,x-a,cy-a*.42F,a*2,a*.84F);
                }
            }
            for(int j=0;j<58*burst;j++)
            {
                float f=Limit((t-j*1.4)/1100);
                float a=j*2.39996F;
                float radius=r*(1+Ease(f*1.8)*(.65F+(j%17)*.15F)*burst);
                float px=x+radius*Cos(a),py=cy+radius*.6F*Sin(a)+r*f*f;
                if(Math.Abs(px-x)<SF(122) && py>cy+r && py<cy+r+SF(69))continue;
                if((j&1)==0)Glow(g,px,py,SF(6+j%11),Sin(f*Math.PI));
                else using(var p=new Pen(Alpha(j%3==0?Theme.Ok:Color.RoyalBlue,Sin(f*Math.PI)),SF(3)))
                    g.DrawLine(p,px,py,px+SF(6)*Cos(a+t*.008),py+SF(6)*Sin(a+t*.008));
            }
            var badge=new RectangleF(x-r,cy-r,r*2,r*2);
            using(var fill=new LinearGradientBrush(badge,Color.FromArgb(114,220,255),Color.FromArgb(15,93,222),63))
            using(var border=new Pen(Color.White,SF(5)))
            {
                g.FillEllipse(fill,badge);
                g.DrawEllipse(border,badge);
                border.LineJoin=LineJoin.Round;
                border.EndCap=border.StartCap=LineCap.Round;
                g.DrawLines(border,new[]{new PointF(x-r*.37F,cy),new PointF(x-r*.12F,cy+r*.25F),new PointF(x+r*.37F,cy-r*.23F)});
            }
            Caption(g,demo?"复查通过":"清理完成",0,cy+r+SF(8),Width,SF(30),15,Theme.Text,true,true);
            Caption(g,Done+" 个进程已退出 · "+Kept+" 个进程已保留",0,cy+r+SF(40),Width,SF(24),10,Theme.Muted,false,true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<80 || Height<80)return;
            var dc=e.Graphics;
            int w=Width,h=Height;
            if(frame==null || frame.Width!=w || frame.Height!=h || frame.HorizontalResolution!=dc.DpiX)
            {
                if(frame!=null)frame.Dispose();
                frame=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                frame.SetResolution(dc.DpiX,dc.DpiY);
            }
            using(var g=Graphics.FromImage(frame))Render(g);
            var info=new BitmapHeader {size=40,width=w,height=-h,planes=1,bits=32};
            var data=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,frame.PixelFormat);
            try
            {
                IntPtr hdc=dc.GetHdc();
                try { SetDIBitsToDevice(hdc,0,0,w,h,0,0,0,h,data.Scan0,ref info,0); }
                finally { dc.ReleaseHdc(hdc); }
            }
            finally {frame.UnlockBits(data);}
        }
        // 直接提交已合成的原尺寸像素，避免 GDI+ 再次缩放和混合整个窗口。
        Bitmap frame;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct BitmapHeader
        {
            public int size,width,height;
            public short planes,bits;
            public int compression,bytes,xppm,yppm,colors,important;
        }
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        static extern int SetDIBitsToDevice(IntPtr dc,int x,int y,int w,int h,int sx,int sy,int start,int lines,
            IntPtr pixels,ref BitmapHeader header,int usage);


        void Render(Graphics g)
        {
            UiScale=g.DpiX/96;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Theme.Bg);
            float enter=Power(Fx.Entry);
            double intro=demo?1100:810;
            if(now<intro && (Power(Fx.Icon)+Power(Fx.Ribbon)+Power(Fx.Ripple)+Power(Fx.Dust)>0))
            {
                Splash(g,Ease((now/intro-.51)/.55));
                if(enter>0) using(var fade=new SolidBrush(Alpha(Theme.Bg,Ease((now/intro-.79)/.21))))g.FillRectangle(fade,ClientRectangle);
                return;
            }
            bool compact=Height<SF(600);
            float pad=SF(Width<SF(760)?17:25),w=Width-pad*2;
            float bar=SF(compact?39:54),top=bar+SF(compact?52:90);
            float cardHeight=SF(compact?132:171);
            if(demo && now>=9020)
            {
                if(Height<SF(565))g.ScaleTransform(1,Height/SF(565));
                Result(g,pad,w);
                if(now<9240 && Power(Fx.Result)>0)
                    using(var veil=new SolidBrush(Alpha(Theme.Bg,1-Ease((now-9020)/220))))g.FillRectangle(veil,0,-100,Width,Height+200);
                return;
            }
            float fit=Math.Min(1,Height/SF(510));
            if(fit<1){g.ScaleTransform(1,fit);}
            float reveal=1-Ease((now-intro)/320);
            if(Phase<5)g.TranslateTransform(0,SF(32)*enter*reveal);
            StepsBar(g,bar);
            string[] headings={"正在准备","正在扫描进程","正在匹配保留规则","正在结束进程","正在复查","清理完成"};
            Caption(g,headings[Phase],pad,bar+SF(compact?2:16),w-SF(82),SF(30),compact?13:16,Theme.Text,true);
            string counts=Phase==2?"待处理 "+Targets+" 个 · 保留 "+Kept+" 个":"已确认退出 "+Done+" 个 · 保留 "+Kept+" 个";
            Caption(g,Phase<=1?"正在分析当前会话":counts,pad,bar+SF(compact?28:49),w,SF(21),9.5F,Theme.Muted);
            Caption(g,demo?"模拟演示":"本次清理",Width-pad-SF(75),bar,SF(75),top-bar,9,Theme.Primary,false,true);

            card.UiScale=UiScale;
            card.Size=new Size((int)w,(int)cardHeight);
            card.MotionActive=motion;
            card.Preparing=Phase<2 && !Usage.HasValue;
            card.UsagePct=Usage;
            card.AdvanceGlass(now);
            card.HeroText=Phase==5?After:Phase<2?"—":Phase==2?Kept.ToString():Done.ToString();
            card.HeroUnit=Phase==5?(After=="—"?"":"GB"):Phase<3?"":"/ "+Targets;
            card.FreedLabel=Phase==5?"物理内存已用变化":Phase==2?"命中保留规则":Phase<2?"正在获取进程信息":"已确认退出";
            card.SummaryText=Phase==5?Total:Before;
            card.AvailableText=Phase==5?Available:"";
            card.CaptionText=Phase==5?"采样差包含同期其他系统活动":Phase==3?"仅处理未命中保留规则的进程":"读取当前会话状态";
            var state=g.Save();
            g.TranslateTransform(pad,top);
            card.DrawContent(g);
            g.Restore(state);
            float rad=w<SF(480)?SF(41.5F):Math.Min((cardHeight-SF(22))/2,SF(w<SF(760)?53:66));
            float cx=Width-pad-SF(w<SF(480)?16:w<SF(760)?21:30)-rad;
            float cy=top+(w<SF(480)?SF(51.5F):cardHeight/2);
            float wave=Power(Fx.Wave);
            if(w>SF(540)&&wave>0)
            {
                float start=Math.Max(pad+SF(242),cx-w*.54F);
                for(int j=0;j<15;j++)
                {
                    float z=j/14F-.5F;
                    using(var p=new Pen(Alpha(j%2==0?Color.White:Color.DodgerBlue,.47),SF(1)))
                        g.DrawBezier(p,start,cy+rad*(1+.17F*Sin(now*.004+z)),cx-w*.34F,cy+rad*z,
                            cx-w*.24F,cy+rad*(z+.68F*wave*Sin(now*.003+z*2)),cx-rad,cy+rad*(.25F+z*.37F));
                }
            }
            if(Power(Fx.Orbit)>0)
            {
                using(var p=new Pen(Alpha(Color.DodgerBlue,.61),SF(1.3F)))
                    g.DrawArc(p,cx-rad-4,cy-rad-4,2*rad+8,2*rad+8,(float)(now*.16%360),90*Power(Fx.Orbit));
                Glow(g,cx+Cos(now*.004)*rad,cy+Sin(now*.004)*rad,SF(8)*Power(Fx.Orbit),.96F);
            }
            float progress=demo?Limit(now/7450):Phase==5?1:(Phase+Limit((double)Done/Math.Max(1,Targets)))/6F;
            using(var p=new Pen(Color.DodgerBlue,SF(3)))g.DrawLine(p,pad+SF(14),top+cardHeight-SF(2),pad+SF(14)+(w-SF(28))*progress,top+cardHeight-SF(2));
            float y=top+cardHeight+SF(compact?29:45);
            float h=Math.Max(SF(22),Math.Min(SF(48),(Height/fit-y-SF(36))/6));
            if(Phase==5)
            {
                Victory(g,y-SF(20),6*h+SF(24));
                float fade=Ease((now-(demo?8760:Math.Max(complete,1900)+1010))/240);
                if(fade>0 && Power(Fx.Result)>0)
                    using(var veil=new SolidBrush(Alpha(Theme.Bg,fade)))g.FillRectangle(veil,0,0,Width,Height/fit);
                if(!demo)Caption(g,"点击查看结果",0,Height/fit-SF(31),Width,SF(23),9,Theme.Muted,false,true);
                return;
            }

            Caption(g,Phase<2?"进程扫描":Phase==4?"复查记录":"进程活动",pad,top+cardHeight,w,y-top-cardHeight,11.5F,Theme.Text,true);
            int count=demo?6:Math.Max(1,Array.FindAll(Rows,row=>row!=null).Length);
            using(var box=Theme.Rounded(new RectangleF(pad,y,w,h*count),SF(12)))
            using(var edge=new Pen(Theme.Line))
            {
                g.FillPath(Brushes.White,box);
                g.DrawPath(edge,box);
            }
            int position=0;
            for(int i=0;i<6;i++)
            {
                if(Rows[i]==null || (demo && now<1250+175*i))continue;
                var rowState=g.Save();
                float enterRow=demo?1-Ease((now-1250-175*i)/290):0;
                g.TranslateTransform(-SF(20)*Power(Fx.Scan)*enterRow,0);
                LaneView(g,Rows[i],i,pad,y+h*position++,w,h,cx,cy);
                g.Restore(rowState);
            }
            if(position==0)Caption(g,PlanReady?"暂无进程活动":"正在读取进程快照",pad,y,w,h,9,Theme.Muted,false,true);
            if(Phase==1||Phase==4)
            {
                float scan=Power(Phase==1?Fx.Scan:Fx.Review);
                float line=y+count*h*Limit((now-changed)/(demo?1220:550));
                if(scan>0)
                {
                    var area=new RectangleF(pad+2,line-SF(29),w-4,SF(30));
                    using(var band=new LinearGradientBrush(area,Color.Transparent,Alpha(Phase==1?Color.DodgerBlue:Theme.Ok,.11*scan),90))
                        g.FillRectangle(band,area);
                    using(var p=new Pen(Alpha(Phase==1?Theme.Primary:Theme.Ok,.45),SF(1.6F)*scan))
                        g.DrawLine(p,pad+4,line,Width-pad-4,line);
                }
            }
            Caption(g,Detail,pad,y+count*h,w,SF(31),9.5F,Theme.Muted,false,true);
            if(enter>0 && reveal>0)
                using(var veil=new SolidBrush(Alpha(Theme.Bg,reveal)))g.FillRectangle(veil,0,-SF(72),Width,Height/fit+SF(72));
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                generation++;
                foreach(var layer in layers)if(layer!=null)layer.Dispose();
                if(frame!=null)frame.Dispose();
                if(sky!=null)sky.Dispose();
                glyphs.Dispose();
                card.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
