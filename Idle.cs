using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;
using Forms = System.Windows.Forms;

partial class Idle : Window {
    const int W=210,H=600;
    byte[] closedEyes;
    readonly byte[] output=new byte[W*H*4];
    readonly WriteableBitmap surface=new WriteableBitmap(W,H,96,96,PixelFormats.Pbgra32,null);
    bool blinking;
    readonly Image sprite=new Image{Width=185,Height=380};
    readonly DrawingImage idleImage;
    readonly Random random=new Random();
    readonly Stopwatch clock=new Stopwatch();
    readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(32)};
    double nextBlink, reopen;
    bool paused;
    readonly MenuItem pause=new MenuItem{Header="暂停动效"};
    readonly MenuItem smokeAction=new MenuItem{Header="抽一支烟"};
    enum SmokeMode { None, Puff, Full }
    SmokeMode smokeMode;
    double smokeStart, nextPuff;

    bool CanSmoke {get{return !working && !turning && !paused && smokeMode==SmokeMode.None;}}
    double SmokeDuration {get{return smokeMode==SmokeMode.Puff?PuffSeconds:SmokeSeconds;}}
    void SchedulePuff(double t){
        nextPuff=t+120+180*random.NextDouble();
    }
    void TryIdlePuff(double t){
        if(t>=nextPuff && CanSmoke)StartSmoking(SmokeMode.Puff,t);
    }
    void UpdateSmokeAction(){
        smokeAction.Visibility=working?Visibility.Collapsed:Visibility.Visible;
        smokeAction.IsEnabled=CanSmoke;
        smokeAction.Header=smokeMode!=SmokeMode.None?"抽烟中…":"抽一支烟";
    }
    void StartSmoking(SmokeMode mode,double t){
        if(!CanSmoke)return;
        smokeMode=mode;
        if(shutCel==null)RenderPixels(.7,false,5,.7);
        smokeStart=t;
        UpdateSmokeAction();
    }
    static double Smooth(double x){
        x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);
    }
    static double Breath(double t){
        double s=t%4;
        return Smooth(s<1.65?s/1.65:(4-s)/2.35);
    }
    static BitmapSource Load(string name){
        using(var stream=typeof(Idle).Assembly.GetManifestResourceStream(name)){
            return BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        }
    }
    // Composite only the eye area, leaving bangs and facial contours anchored.
    static byte[] Pose(BitmapSource original,Rect bounds,BitmapSource shut){
        var drawing=new DrawingVisual();
        using(var g=drawing.RenderOpen()){
            g.DrawImage(original,bounds);
            if(shut!=null){
                g.PushTransform(new MatrixTransform(.274,0,0,.274,-1.5,-4));
                var eyes=Geometry.Parse("M164 486 L301 475 323 537 284 565 216 570 Z M366 465 L523 437 510 518 402 535 Z");
                g.PushClip(eyes);
                g.DrawImage(shut,new Rect(-1,1,742,2119));
                g.Pop();
                g.Pop();
            }
        }
        var bmp=new RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
        bmp.Render(drawing);
        var data=new byte[W*H*4];bmp.CopyPixels(data,W*4,0);return data;
    }
    BitmapSource Frame(double t,bool closed,int index=5){
        double elapsed=t-smokeStart;
        if(smokeMode!=SmokeMode.None && elapsed>=SmokeDuration){
            smokeMode=SmokeMode.None;
            SchedulePuff(t);
            UpdateSmokeAction();
        }
        RenderPixels(t,closed,index,elapsed);
        surface.WritePixels(new Int32Rect(0,0,W,H),output,W*4,0);
        return surface;
    }
    // Breathing runs on the idle clock through both actions.
    void RenderPixels(double t,bool closed,int index,double cycle){
        bool smoking=smokeMode!=SmokeMode.None && cycle>=0 && !working && !turning && index==5;
        bool puff=smokeMode==SmokeMode.Puff;
        // Glance at the pack before reaching. Do not move the eye contour.
        double glance=smoking && !closed?Pulse(cycle,6.10,7.30,9.52,10.63)*(1-Eyelids(cycle)):0;
        var head=smoking?new HeadMotion(cycle,puff):default(HeadMotion);
        var pixels=closed && !working?closedEyes:settling[working?1:0,index];
        double breath=Breath(t);
        double blend=smoking?Pulse(cycle,.12,.66,puff?3.88:15.65,SmokeDuration-.04):0;
        // Only the body goes through the hair and facial displacement field.
        // Composite the hands and the rigid props in the resulting coordinates.
        if(blend>0){
            if(blend<1)Deform(t,breath,head,true,glance,pixels,restFrame);
            Deform(t,breath,head,true,glance,SmokeBody(cycle,closed),output);
            Smoke(cycle,breath,head,blend);
        }else Deform(t,breath,head,smoking,glance,pixels,output);
    }
    void Deform(double t,double breath,HeadMotion head,bool smoking,double glance,byte[] pixels,byte[] dest){
        double phase=t*Math.PI/2;
        // The low ponytail swings around its tie, just behind the side lock.
        double angle=.126*Math.Sin(phase-.9)+.048*Math.Sin(2*phase-1.65);
        double sin=Math.Sin(angle), cos=Math.Cos(angle);
        Buffer.BlockCopy(pixels,0,dest,0,dest.Length);
        for(int y=0;y<H/2;y++){
            double h=y*2120.0/H;
            double ribs=Smooth((h-650)/125)*Smooth((1015-h)/200);
            double dy=breath*(9*Smooth((1000-h)/180)+8*ribs)*H/2120;
            double sy=y+dy;
            double height=sy*2120/H;
            double length=Smooth((height-535)/265);
            double lag=phase-.35-.57*length;
            double left=length*(13*Math.Sin(lag)+4*Math.Sin(2*lag+.4));
            double right=length*(12*Math.Sin(lag-.38)+4*Math.Sin(2*lag-.7));
            double tail=Smooth((height-500)/44)*Smooth((721-height)/26);
            double neck=smoking?Smooth((230-sy)/58):0;
            double ox=109+head.dx,oy=178+head.dy;
            double rotationX=neck*(head.cosine-1);
            double rotationY=neck*head.sine;
            double pitch=neck*head.compression;
            for(int x=1;x<W-1;x++){
                double sx=x-(x-W*.54)*.013*breath*ribs*Smooth((x-28)/40.0);
                double sampleY=sy;
                if(!working && height>500 && height<835){
                    double px=sx*742/W;
                    double dx=px-531,dyTail=height-598;
                    double weight=tail*Smooth((px-540)/42);
                    sx+=weight*((cos-1)*dx+sin*dyTail)*W/742;
                    sampleY+=weight*((cos-1)*dyTail-sin*dx)*H/2120;
                    // Bend along each curved lock, keeping its root and the face still.
                    double d=height-535;
                    double centerL=175+.18*d+.00065*d*d;
                    double centerR=529-.06*d-.00058*d*d;
                    double wl=Smooth((58-Math.Abs(px-centerL))/36);
                    double wr=Smooth((56-Math.Abs(px-centerR))/35);
                    double fade=Smooth((832-height)/37);
                    sx-=(wl*left+wr*right)*fade*W/742;
                    sampleY+=(wl*left*.29-wr*right*.21)*fade*H/2120;
                }
                if(neck>0){
                    double hx=sx-ox,hy=sampleY-oy;
                    sx+=rotationX*hx+rotationY*hy-neck*head.dx;
                    sampleY+=(rotationX+pitch)*hy-rotationY*hx-neck*head.dy;
                    if(sx<0 || sx>=W-1 || sampleY<0){
                        Array.Clear(dest,(y*W+x)*4,4);
                        continue;
                    }
                }
                if(glance>0 && sampleY>124 && sampleY<147 && sx>55 && sx<138){
                    double ex=sx<98?sx-71:sx-122;
                    double ey=sampleY+(sx<98 ? .10 : .13)*ex-(sx<98?139:131);
                    double iris=glance*Smooth((13-Math.Abs(ex))/6)*Smooth((5.5-Math.Abs(ey))/2.6);
                    sx+=2.0*iris;
                    sampleY-=1.2*iris;
                }
                int row=(int)sampleY;
                double v=sampleY-row;
                int col=(int)sx;
                double u=sx-col;
                int a=(row*W+col)*4,b=a+W*4;
                for(int k=0;k<4;k++,a++,b++)
                    dest[(y*W+x)*4+k]=(byte)(.5+(1-v)*((1-u)*pixels[a]+u*pixels[a+4])+v*((1-u)*pixels[b]+u*pixels[b+4]));
            }
        }
    }
    Idle(){
        Title="田山 · 待机预览";
        Icon=Theme.AppIcon;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        Topmost=true;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;
        SizeToContent=SizeToContent.WidthAndHeight;
        Left=SystemParameters.WorkArea.Right-185;Top=SystemParameters.WorkArea.Bottom-390;
        LoadSettling();
        var idle=new DrawingGroup();
        using(var g=idle.Open()){
            g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,185,380));
            g.DrawImage(Frame(0,false),new Rect(40,70,105,300));
        }
        idleImage=new DrawingImage(idle);
        Content=sprite;
        sprite.Source=idleImage;
        RenderOptions.SetBitmapScalingMode(sprite,BitmapScalingMode.HighQuality);
        MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Switch();else if(!turning)DragMove();};
        KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape)Close();};
        pause.Click+=delegate{
            paused=!paused;
            if(paused){clock.Stop();timer.Stop();if(!turning)Frame(clock.Elapsed.TotalSeconds,false);}
            else{clock.Start();timer.Start();}
            pause.Header=paused?"继续动效":"暂停动效";
            pause.Icon=Theme.Icon(paused?Theme.Play:Theme.Pause);
            UpdateSmokeAction();
        };
        var quit=new MenuItem{Header="退出"};
        quit.Click+=delegate{Close();};
        change.Click+=delegate{Switch();};
        smokeAction.Click+=delegate{StartSmoking(SmokeMode.Full,clock.Elapsed.TotalSeconds);};
        ContextMenu=new ContextMenu{Items={change,smokeAction,pause,quit}};
        UpdateSmokeAction();
        nextBlink=3+random.NextDouble()*3;
        SchedulePuff(0);
        timer.Tick+=delegate{
            double t=clock.Elapsed.TotalSeconds;
            if(t>=nextBlink){reopen=t+.135;nextBlink=t+3+random.NextDouble()*3;}
            blinking=!working && t<reopen;
            if(turning)Turn(t);
            else{
                TryIdlePuff(t);
                Frame(t,blinking);
                // DispatcherTimer starts counting again after the handler returns.
                double cost=working?0:(clock.Elapsed.TotalSeconds-t)*1000;
                timer.Interval=TimeSpan.FromMilliseconds(Math.Max(2,32-Math.Round(cost)));
            }
        };
        Loaded+=delegate{clock.Start();timer.Start();};
        Closed+=delegate{timer.Stop();};
    }
    // The test clock is stopped at zero. Sample the same idle pose before
    // and after a menu click, including a frame well past the action end.
    bool SmokeActionTest(){
        const double pickup=8.4;
        Frame(SmokeSeconds+pickup,false);
        if(smokeMode!=SmokeMode.None || shutCel!=null || !smokeAction.IsEnabled)return false;
        var idle=(byte[])output.Clone();
        smokeAction.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        nextPuff=pickup;
        TryIdlePuff(pickup);
        Frame(pickup,false);
        if(smokeMode!=SmokeMode.Full || smokeAction.IsEnabled || System.Linq.Enumerable.SequenceEqual(output,idle))return false;
        Frame(SmokeSeconds,false);
        if(smokeMode!=SmokeMode.None || !smokeAction.IsEnabled)return false;
        Frame(SmokeSeconds+pickup,false);
        return System.Linq.Enumerable.SequenceEqual(output,idle);
    }
    // Advance the idle clock directly so the test need not wait several minutes.
    bool IdlePuffTest(){
        double due=nextPuff;
        if(due<SmokeSeconds+120 || due>SmokeSeconds+300)return false;
        TryIdlePuff(due-.01);
        if(smokeMode!=SmokeMode.None)return false;
        paused=true;TryIdlePuff(due);paused=false;
        working=true;TryIdlePuff(due);working=false;
        turning=true;TryIdlePuff(due);turning=false;
        if(smokeMode!=SmokeMode.None)return false;

        double end=due+PuffSeconds+.01;
        Frame(end,false);
        var idle=(byte[])output.Clone();
        TryIdlePuff(due);
        TryIdlePuff(due+1.8);
        Frame(due+1.8,false);
        if(smokeMode!=SmokeMode.Puff || smokeStart!=due || smokeAction.IsEnabled)return false;
        Frame(end,false);
        return smokeMode==SmokeMode.None && smokeAction.IsEnabled &&
               nextPuff>=end+120 && nextPuff<=end+300 && System.Linq.Enumerable.SequenceEqual(output,idle);
    }
    [STAThread] static void Main(string[] args){
        var app=new Application();
        var pet=new Idle();
        if(args.Length>0 && args[0]=="--smoking"){pet.Preview(false,SmokeMode.Full);return;}
        if(args.Length>0 && args[0]=="--puff"){pet.Preview(false,SmokeMode.Puff);return;}
        if(args.Length>0 && args[0]=="--preview"){pet.Preview(false);return;}
        if(args.Length>0 && args[0]=="--whirl"){pet.Preview(true);return;}
        if(args.Length>0 && args[0]=="--test"){
            if(!pet.SmokeActionTest()){Environment.ExitCode=7;return;}
            if(!pet.IdlePuffTest()){Environment.ExitCode=11;return;}
            if(!pet.SingleFigureTest()){Environment.ExitCode=6;return;}
            pet.Opacity=0;pet.nextBlink=.35;
            int n=0;bool sawBlink=false;
            pet.timer.Tick+=delegate{if(pet.blinking)sawBlink=true;};
            var test=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            test.Tick+=delegate{
                n++;
                if(n==1)pet.smokeAction.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if(n==16 && !sawBlink)Environment.ExitCode=1;
                if(n==12 || n==14)pet.pause.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if(n==13 && pet.timer.IsEnabled)Environment.ExitCode=2;
                if(n==16){
                    if(!pet.timer.IsEnabled)Environment.ExitCode=3;
                    if(pet.smokeMode!=SmokeMode.Full)Environment.ExitCode=8;
                    pet.Switch();
                }
                if(n==42){
                    if(!pet.working || pet.turning)Environment.ExitCode=4;
                    if(pet.smokeMode!=SmokeMode.None || pet.smokeAction.IsEnabled)Environment.ExitCode=9;
                    pet.Switch();
                }
                if(n==68){
                    if(pet.working || pet.turning)Environment.ExitCode=5;
                    if(pet.smokeMode!=SmokeMode.None || !pet.smokeAction.IsEnabled)Environment.ExitCode=10;
                    pet.Close();
                }
            };pet.Loaded+=delegate{test.Start();};
        }
        else {
            pet.RunWithTray(app);
            return;
        }
        app.Run(pet);
    }

    void RunWithTray(Application app){
        using(var stream=typeof(Idle).Assembly.GetManifestResourceStream("tayama.ico"))
        using(var icon=new System.Drawing.Icon(stream,Forms.SystemInformation.SmallIconSize))
        using(var tray=new Forms.NotifyIcon{Icon=icon,Text="田山桌宠"}){
            new ScreenshotTools(this, message => tray.Text = "田山桌宠 · " + message);
            tray.MouseClick+=(s,e)=>{
                if(e.Button==Forms.MouseButtons.Right){
                    Activate();
                    ContextMenu.PlacementTarget=this;
                    ContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                    ContextMenu.IsOpen=true;
                }else if(e.Button==Forms.MouseButtons.Left){
                    foreach(Window window in OwnedWindows){
                        if(!(window is ScreenshotText) || !window.IsVisible)continue;
                        if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
                        window.Activate();
                        return;
                    }
                    Activate();
                }
            };
            tray.Visible=true;
            app.Run(this);
        }
    }
    // Combine indexed frames with one shared palette and explicit GIF timing.
    void Preview(bool whirl,SmokeMode mode=SmokeMode.None){
        smokeMode=mode;
        bool smoking=mode!=SmokeMode.None;
        string path=mode==SmokeMode.Puff?"design/tayama-puff.gif":smoking?"design/tayama-smoking.gif":whirl?"design/tayama-switch.gif":"design/tayama-idle.gif";
        int width=whirl?222:smoking?240:180, height=whirl?456:smoking?600:360;
        const int smokeFps=25;
        int frameCount=whirl?192:smoking?(int)Math.Round(SmokeDuration*smokeFps):80;
        using(var output=File.Create(path)){
            BitmapPalette palette=null;
            SmokePreview smokePalette=null;
            for(int i=0;i<frameCount;i++){
                var scene=new DrawingVisual();
                using(var g=scene.RenderOpen()){
                    g.DrawRectangle(new SolidColorBrush(Color.FromRgb(247,241,236)),null,new Rect(0,0,width,height));
                    if(!whirl)g.DrawEllipse(new SolidColorBrush(Color.FromRgb(223,211,205)),null,smoking?new Point(117,569):new Point(89,341),smoking?57:35,smoking?6:4);
                    if(whirl){
                        double p=Progress((i%96-7)*.025);
                        working=(i>=96)^(p>=.5);
                        g.PushTransform(new ScaleTransform(1.2,1.2));
                        g.PushTransform(new TranslateTransform(0,60));DrawTurn(g,Frame(i*.025,false,RestIndex(p)),p,i>=96?-1:1);g.Pop();
                        g.Pop();
                    }else if(smoking)g.DrawImage(Frame((double)i/smokeFps,false),new Rect(15,0,W,H));
                    else g.DrawImage(Frame(i*.05,i>=49 && i<52),new Rect(30,0,126,360));
                }
                var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(scene);
                if(!smoking && palette==null){
                    var sample=bmp;
                    if(whirl){
                        var chart=new DrawingVisual();
                        using(var dc=chart.RenderOpen()){
                            dc.DrawImage(bmp,new Rect(0,0,width,height));
                            working=true;
                            dc.PushTransform(new TranslateTransform(width,0));
                            dc.PushTransform(new ScaleTransform(1.2,1.2));
                            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(247,241,236)),null,new Rect(0,0,185,380));
                            dc.PushTransform(new TranslateTransform(0,60));DrawTurn(dc,Frame(0,false),.68,1);dc.Pop();
                            dc.Pop();dc.Pop();working=false;
                        }
                        sample=new RenderTargetBitmap(width*2,height,96,96,PixelFormats.Pbgra32);
                        sample.Render(chart);
                    }
                    var colors=new List<Color>(new BitmapPalette(sample,253).Colors);
                    colors.Add(Color.FromRgb(247,241,236));colors.Add(Color.FromRgb(223,211,205));colors.Add(Color.FromRgb(163,70,85));
                    palette=new BitmapPalette(colors);
                }
                BitmapSource indexed;
                if(smoking){
                    if(smokePalette==null)smokePalette=new SmokePreview(bmp);
                    indexed=smokePalette.Map(bmp);
                }else indexed=new FormatConvertedBitmap(bmp,PixelFormats.Indexed8,palette,0);
                var enc=new GifBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(indexed));
                using(var ms=new MemoryStream()){
                    enc.Save(ms);var bytes=ms.ToArray();
                    int pos=13;
                    if((bytes[10]&128)!=0)pos+=6<<(bytes[10]&7);
                    if(i==0){
                        bytes[4]=(byte)'9';output.Write(bytes,0,pos);
                        byte[] loop={33,255,11,78,69,84,83,67,65,80,69,50,46,48,3,1,0,0,0};
                        output.Write(loop,0,loop.Length);
                    }
                    while(bytes[pos]==33){
                        pos+=2;while(bytes[pos]!=0)pos+=1+bytes[pos];pos++;
                    }
                    if(bytes[pos]!=44)throw new InvalidDataException();
                    byte[] delay={33,249,4,8,5,0,0,0};
                    if(whirl)delay[4]=(byte)(2+i%2);
                    if(smoking)delay[4]=(byte)(100/smokeFps);
                    output.Write(delay,0,delay.Length);output.Write(bytes,pos,bytes.Length-pos-1);
                }
            }
            output.WriteByte(59);
        }
        using(var file=File.OpenRead(path)){
            var gif=new GifBitmapDecoder(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            if(gif.Frames.Count!=frameCount)throw new InvalidDataException();
            if(whirl || smoking)return;
            foreach(int n in new[]{0,50}){
                var png=new PngBitmapEncoder();png.Frames.Add(gif.Frames[n]);
                using(var f=File.Create("design/check"+(n/50)+".png"))png.Save(f);
            }
        }
    }
}
