using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Windows.Forms;
using System.IO;

namespace KillAllBack
{
    internal enum Fx
    {
        Icon, Ripple, Ribbon, Dust,
        Scan, Orbit, Progress, Pulse,
        Wave, Gauge, Gather, Review,
        Finish, Burst, Result, Ambient,
        Tab, Details, Button, Notice, Entry, Shield, Collapse, Seal
    }

    internal static class Motion
    {
        static readonly string[] Names = {
            "图标弹起","环形冲击波","流光丝带","星尘拖尾",
            "扫描光束","圆环辉光","进度缓动","活动波形",
            "内存波浪","内存刻度","粒子汇聚","复查扫光",
            "完成扫光","粒子绽放","结果入场","背景波浪",
            "页面切换","详情展开","按钮反馈","选中与提示",
            "窗口转场","保留护盾","波形消散","完成徽章"
        };
        static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KillAllBack");
        static readonly string FileName = Path.Combine(Folder,"motion.dat");
        static byte[] levels = Load();
        static byte[] Load()
        {
            try
            {
                if (File.Exists(FileName))
                {
                    byte[] saved = File.ReadAllBytes(FileName);
                    if ((saved.Length==20 || saved.Length==Names.Length) && Array.TrueForAll(saved,n=>n<=200))
                    {
                        if(saved.Length==20)
                        {
                            Array.Resize(ref saved,Names.Length);
                            for(int i=20;i<saved.Length;i++)saved[i]=saved[0];
                        }
                        return saved;
                    }
                }
            }
            catch (IOException e) { Trace.WriteLine(e); }
            catch (UnauthorizedAccessException e) { Trace.WriteLine(e); }
            return Array.ConvertAll(Names, name => (byte)165);
        }
        internal static bool Any { get { return Array.Exists(levels, x => x != 0); } }
        internal static bool ShowFlow
        {
            get
            {
                for(int i=0;i<levels.Length;i++)
                    if(levels[i]>0 && (i<(int)Fx.Tab || i>(int)Fx.Notice))return true;
                return false;
            }
        }
        internal static float Amount(Fx fx) { return levels[(int)fx]/100F; }
        internal static float Duration(Fx fx) { return 100+Amount(fx)*112; }
        internal static bool Enabled(Fx fx) { return Amount(fx)>0 && Program.AnimationsEnabled(); }

        internal static void Configure(Form owner)
        {
            byte[] draft = (byte[])levels.Clone();
            using (var form = new Form { Text="动效设置", StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,
                BackColor=Theme.Bg, ForeColor=Theme.Text, Font=Theme.GetFont(10,FontStyle.Regular,false),
                FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false,
                AutoScaleDimensions=new SizeF(96,96), AutoScaleMode=AutoScaleMode.Dpi, ClientSize=new Size(492,436) })
            {
                Func<string,int,int,int,Button> button = (text,x,y,w) => {
                    var b = new GlassButton {Text=text, Bounds=new Rectangle(x,y,w,34), BackColor=Theme.Surface,
                        ForeColor=Theme.Text, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand};
                    form.Controls.Add(b);
                    return b;
                };
                var groups = new [] {"启动","扫描","清理","完成","操作","更多"};
                Fx[] order = {Fx.Icon,Fx.Ripple,Fx.Ribbon,Fx.Dust, Fx.Entry,Fx.Scan,Fx.Shield,Fx.Pulse,
                    Fx.Wave,Fx.Orbit,Fx.Collapse,Fx.Gather, Fx.Review,Fx.Seal,Fx.Burst,Fx.Result,
                    Fx.Tab,Fx.Details,Fx.Button,Fx.Notice, Fx.Gauge,Fx.Progress,Fx.Finish,Fx.Ambient};
                int group = 0;
                var tabs = new GlassButton[groups.Length];
                var checks = new CheckBox[4];
                var sliders = new TrackBar[4];
                var labels = new Label[4];
                bool binding = false;
                Action refresh = delegate {
                    binding=true;
                    for(int i=0;i<groups.Length;i++) tabs[i].Selected=i==group;
                    for(int i=0;i<4;i++)
                    {
                        int k=(int)order[group*4+i];
                        checks[i].Text=Names[k];
                        checks[i].AccessibleName=sliders[i].AccessibleName=Names[k];
                        checks[i].Checked=sliders[i].Enabled=draft[k]!=0;
                        sliders[i].Value=draft[k]==0?165:draft[k];
                        labels[i].Text=draft[k]==0?"关闭":draft[k]+"%";
                    }
                    binding=false;
                };
                int[] preset={55,100,165,200,0};
                string[] modes={"轻柔","标准","华丽","超强","全部关闭"};
                for(int i=0;i<5;i++)
                {
                    int j=i;
                    button(modes[i],20+i*92,18,84).Click+=delegate {
                        for(int k=0;k<draft.Length;k++) draft[k]=(byte)preset[j];
                        refresh();
                    };
                }
                for(int i=0;i<groups.Length;i++)
                {
                    int j=i;
                    tabs[i]=(GlassButton)button(groups[i],20+i*76,70,72);
                    tabs[i].Tab=true;
                    tabs[i].Click+=delegate {group=j;refresh();};
                }
                for(int i=0;i<4;i++)
                {
                    int j=i,y=124+i*54;
                    checks[i]=new CheckBox {Bounds=new Rectangle(22,y,124,34)};
                    sliders[i]=new TrackBar {Minimum=1,Maximum=200,TickStyle=TickStyle.None,AutoSize=false,
                        Bounds=new Rectangle(148,y+5,256,34),BackColor=Theme.Bg};
                    labels[i]=new Label {Bounds=new Rectangle(406,y,60,34),TextAlign=ContentAlignment.MiddleRight,ForeColor=Theme.Primary};
                    form.Controls.AddRange(new Control[]{checks[i],sliders[i],labels[i]});
                    checks[i].CheckedChanged+=delegate {
                        if(binding)return;
                        sliders[j].Enabled=checks[j].Checked;
                        draft[(int)order[group*4+j]]=(byte)(checks[j].Checked?sliders[j].Value:0);
                        labels[j].Text=checks[j].Checked?sliders[j].Value+"%":"关闭";
                    };
                    sliders[i].ValueChanged+=delegate {
                        if(binding)return;
                        draft[(int)order[group*4+j]]=(byte)sliders[j].Value;
                        labels[j].Text=sliders[j].Value+"%";
                    };
                }
                var demo=new FlowScene(true){Dock=DockStyle.None};
                var previous=levels;
                levels=draft;
                var initial=(owner==null?Screen.PrimaryScreen:Screen.FromControl(owner)).WorkingArea;
                float scale;
                using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96;
                int width=Math.Max(740,Math.Min(1250,(int)(initial.Width/scale)-42));
                int height=Math.Max(435,Math.Min(776,(int)(initial.Height/scale)-80));
                int panel=Math.Min(490,width-310);
                int stageWidth=width-panel;
                form.ClientSize=new Size(width,height);
                foreach(Control c in form.Controls)
                {
                    c.Left=stageWidth+c.Left*panel/492;
                    c.Width=c.Width*panel/492;
                }
                demo.Bounds=new Rectangle(0,40,stageWidth,height-40);
                form.Controls.Add(demo);
                var play=button("暂停",6,3,66);
                var reset=button("重播",76,3,65);
                var slow=button("0.5×",145,3,58);
                var seek=new TrackBar {Minimum=0,Maximum=9600,AutoSize=false,TickStyle=TickStyle.None,
                    Bounds=new Rectangle(206,8,stageWidth-212,28),AccessibleName="播放进度"};
                form.Controls.Add(seek);
                demo.Frame+=delegate(int t){seek.Value=t;play.Text=demo.Playing?"暂停":"播放";};
                play.Click+=delegate {if(demo.Playing){demo.Pause();play.Text="播放";}else demo.Play(seek.Value>=9600?0:seek.Value);};
                reset.Click+=delegate {demo.Play(0);};
                slow.Click+=delegate {bool playing=demo.Playing;demo.Pause();demo.Speed=demo.Speed==1?.5:1;slow.Text=demo.Speed==1?"0.5×":"1×";if(playing)demo.Play(seek.Value);};
                seek.Scroll+=delegate {demo.Seek(seek.Value);};
                for(int i=0;i<4;i++)
                {
                    int j=i;
                    sliders[i].Width-=38;
                    labels[i].Left-=38;
                    var preview=button("▶",stageWidth+panel-49,124+i*54,35);
                    preview.AccessibleName="预览该动效";
                    preview.Click+=delegate {
                        int[] starts={0,0,0,0,600,1150,2500,1850,3800,3900,3540,3970,6150,7450,7450,8900};
                        int k=group*4+j;
                        if(group==4) { demo.Example(j); return; }
                        demo.Play(k<16?starts[k]:group==5&&j>=2?7460:1500);
                    };
                    checks[i].CheckedChanged+=delegate {demo.Invalidate();};
                    sliders[i].ValueChanged+=delegate {demo.Invalidate();};
                }
                form.Controls.Add(new Label {Text="点击 ▶ 预览对应阶段 · 使用模拟数据",
                    Bounds=new Rectangle(stageWidth+18,342,panel-30,30),ForeColor=Theme.Muted});
                form.Shown+=delegate {demo.Play(0);};
                var cancel=button("取消",width-214,382,88);
                cancel.DialogResult=DialogResult.Cancel;
                form.CancelButton=cancel;
                var save=button("保存",width-114,382,92);
                save.BackColor=Theme.Primary;
                save.ForeColor=Theme.OnPrimary;
                save.Click+=delegate {
                    try
                    {
                        Directory.CreateDirectory(Folder);
                        File.WriteAllBytes(FileName,draft);
                        levels=draft;
                        form.DialogResult=DialogResult.OK;
                    }
                    catch(IOException e) { MessageBox.Show(form,e.Message,"动效设置保存失败"); }
                    catch(UnauthorizedAccessException e) { MessageBox.Show(form,e.Message,"动效设置保存失败"); }
                };
                refresh();
                try {form.ShowDialog(owner);}
                finally {if(form.DialogResult!=DialogResult.OK)levels=previous;}
            }
        }

        // Only clip the incoming view; the layout and keyboard focus remain native.
        internal static void Reveal(Control view, Fx effect)
        {
            if(!view.Visible || !Enabled(effect)) return;
            var timer=new Timer { Interval=15 };
            var clock=Stopwatch.StartNew();
            Region clip=null;
            timer.Tick+=delegate {
                double t=clock.Elapsed.TotalMilliseconds/Duration(effect);
                if(view.IsDisposed || !ReferenceEquals(view.Region,clip) || t>=1 || !view.Visible)
                {
                    if(!view.IsDisposed && ReferenceEquals(view.Region,clip)) view.Region=null;
                    timer.Dispose();
                    return;
                }
                int h=(int)(view.Height*(1-.46*Amount(effect)*(1-MotionCurve.Ease(t))));
                view.Region=clip=new Region(new Rectangle(0,0,view.Width,h));
            };
            if(view.Region!=null) {timer.Dispose();return;}
            view.Region=clip=new Region(new Rectangle(0,0,view.Width,(int)(view.Height*(1-.46*Amount(effect)))));
            timer.Start();
        }
    }

    internal partial class HeroCard
    {
        double launchStart=-5000, settledAt=-5000;
        int settled;
        internal bool Reviewing, Attention;
        internal void SetSettled(int count)
        {
            if(count>settled) settledAt=elapsed;
            settled=count;
        }

        void DrawDial(Graphics g, RectangleF r)
        {
            float d=r.Width,cx=r.X+d/2,cy=r.Y+d/2;
            float intro=(float)Math.Min(1,(elapsed-launchStart)/850);
            float pop=Live && MotionActive ? Motion.Amount(Fx.Icon)*(1-intro) : 0;
            var state=g.Save();
            g.TranslateTransform(cx,cy);
            float zoom=1-pop*.32F*(float)Math.Cos(intro*9);
            g.ScaleTransform(zoom,zoom);
            g.RotateTransform(-18*pop);
            g.TranslateTransform(-cx,-cy);
            DrawGauge(g,r);
            if(Preparing && MotionActive && !Attention && Motion.Amount(Fx.Icon)>0)
            {
                using(var b=new SolidBrush(Theme.Surface))g.FillEllipse(b,cx-d*.33F,cy-d*.33F,d*.66F,d*.66F);
                using(var p=new Pen(Theme.Primary,d*.045F){StartCap=LineCap.Round,EndCap=LineCap.Round})
                {
                    g.DrawArc(p,cx-d*.17F,cy-d*.14F,d*.34F,d*.34F,305,290);
                    g.DrawLine(p,cx,cy-d*.19F,cx,cy-d*.02F);
                }
            }
            g.Restore(state);
            if(!MotionActive || Attention) return;
            state=g.Save();
            using(var edge=Theme.Rounded(new RectangleF(0,0,Width,Height),SF(18))) g.SetClip(edge,CombineMode.Intersect);
            if(Live)
            {
                float orbit=Motion.Amount(Fx.Orbit);
                if(orbit>0)
                    using(var pen=new Pen(Theme.PrimaryHover,SF(1.8F)){StartCap=LineCap.Round})
                        g.DrawArc(pen,r,(float)(elapsed*.24%360),74*orbit);
                float shock=Motion.Amount(Fx.Ripple);
                if(intro<1 && shock>0)
                    for(int i=0;i<3;i++)
                    {
                        float t=Math.Max(0,intro*1.5F-i*.24F);
                        if(t>=1)continue;
                        float radius=d*(.49F+.55F*t*shock);
                        using(var p=new Pen(Color.FromArgb((int)(140*(1-t)),Theme.Primary),SF(2)))
                            g.DrawEllipse(p,cx-radius,cy-radius,radius*2,radius*2);
                    }
                Particles(g,cx,cy,d,intro,Fx.Dust);
                Particles(g,cx,cy,d,(float)((elapsed-settledAt)/660),Fx.Gather);
            }
            else Particles(g,cx,cy,d,reveal,Fx.Burst);
            g.Restore(state);
        }

        void Particles(Graphics g,float x,float y,float d,float t,Fx effect)
        {
            float strength=Motion.Amount(effect);
            if(t>=1 || strength<=0)return;
            float life=(float)Math.Sin(Math.PI*t);
            float travel=effect==Fx.Gather ? 1-t : t;
            using(var b=new SolidBrush(Color.FromArgb((int)(225*life),effect==Fx.Burst?Theme.Ok:Theme.PrimaryHover)))
                for(int i=0;i<32*strength;i++)
                {
                    double angle=i*2.39996+travel*.9;
                    float radius=d*(.45F+strength*travel*(.12F+i%9*.046F));
                    float size=SF(1+i%4)*life;
                    g.FillEllipse(b,x+radius*(float)Math.Cos(angle),y+radius*(float)Math.Sin(angle),size,size);
                }
        }

        void DrawEffects(Graphics g, RectangleF card)
        {
            if(!MotionActive || Attention)return;
            Fx sweep=Live?(Reviewing?Fx.Review:Fx.Scan):Fx.Finish;
            float strength=Motion.Amount(sweep);
            if(strength>0 && (!Live || Reviewing || Preparing || elapsed-launchStart<1050))
            {
                float t=Live?(float)((elapsed-launchStart)%1050/1050):reveal;
                if(t<1)Theme.Reflection(g,card,t,(int)(strength*39));
            }
            float pulse=Motion.Amount(Fx.Pulse);
            if(!Live || pulse==0 || Width<SF(580))return;
            using(var pen=new Pen(Color.FromArgb(122,Theme.Primary),SF(2)))
            {
                float y=Height*.41F;
                for(int i=0;i<26;i++)
                {
                    float x=Width*(.47F+.008F*i);
                    float h=SF(1)+Height*.087F*pulse*(float)(Math.Pow(Math.Sin(i*.12),2)*Math.Abs(Math.Cos(i*.49-elapsed*.005)));
                    g.DrawLine(pen,x,y-h,x,y+h);
                }
            }
        }
    }
}
