using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;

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
    // Head follows the neck, shoulders lift and the rib cage expands above the belt.
    BitmapSource Frame(double t,bool closed,int index=5){
        var pixels=closed && !working?closedEyes:settling[working?1:0,index];
        double breath=Breath(t), phase=t*Math.PI/2;
        // The low ponytail swings around its tie, just behind the side lock.
        double angle=.126*Math.Sin(phase-.9)+.048*Math.Sin(2*phase-1.65);
        double sin=Math.Sin(angle), cos=Math.Cos(angle);
        Buffer.BlockCopy(pixels,0,output,0,output.Length);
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
                int row=(int)sampleY;
                double v=sampleY-row;
                int col=(int)sx;
                double u=sx-col;
                int a=(row*W+col)*4,b=a+W*4;
                for(int k=0;k<4;k++,a++,b++)
                    output[(y*W+x)*4+k]=(byte)(.5+(1-v)*((1-u)*pixels[a]+u*pixels[a+4])+v*((1-u)*pixels[b]+u*pixels[b+4]));
            }
        }
        surface.WritePixels(new Int32Rect(0,0,W,H),output,W*4,0);
        return surface;
    }
    Idle(){
        Title="田山 · 待机预览";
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
        var pause=new MenuItem{Header="暂停动效"};
        pause.Click+=delegate{
            paused=!paused;
            if(paused){clock.Stop();timer.Stop();if(!turning)Frame(clock.Elapsed.TotalSeconds,false);}
            else{clock.Start();timer.Start();}
            pause.Header=paused?"继续动效":"暂停动效";
            pause.Icon=Theme.Icon(paused?Theme.Play:Theme.Pause);
        };
        var quit=new MenuItem{Header="退出"};
        quit.Click+=delegate{Close();};
        ContextMenu=new ContextMenu();ContextMenu.Items.Add(pause);ContextMenu.Items.Add(quit);
        change.Click+=delegate{Switch();};ContextMenu.Items.Insert(0,change);
        nextBlink=3+random.NextDouble()*3;
        timer.Tick+=delegate{
            double t=clock.Elapsed.TotalSeconds;
            if(t>=nextBlink){reopen=t+.135;nextBlink=t+3+random.NextDouble()*3;}
            blinking=!working && t<reopen;
            if(turning)Turn(t);else Frame(t,blinking);
        };
        Loaded+=delegate{clock.Start();timer.Start();};
        Closed+=delegate{timer.Stop();};
    }
    [STAThread] static void Main(string[] args){
        var app=new Application();
        var pet=new Idle();
        if(args.Length>0 && args[0]=="--preview"){pet.Preview(false);return;}
        if(args.Length>0 && args[0]=="--whirl"){pet.Preview(true);return;}
        if(args.Length>0 && args[0]=="--test"){
            if(!pet.SingleFigureTest()){Environment.ExitCode=6;return;}
            pet.Opacity=0;pet.nextBlink=.35;
            int n=0;bool sawBlink=false;
            pet.timer.Tick+=delegate{if(pet.blinking)sawBlink=true;};
            var test=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            test.Tick+=delegate{
                n++;
                if(n==16 && !sawBlink)Environment.ExitCode=1;
                if(n==12 || n==14)((MenuItem)pet.ContextMenu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if(n==13 && pet.timer.IsEnabled)Environment.ExitCode=2;
                if(n==16){
                    if(!pet.timer.IsEnabled)Environment.ExitCode=3;
                    pet.Switch();
                }
                if(n==42){
                    if(!pet.working || pet.turning)Environment.ExitCode=4;
                    pet.Switch();
                }
                if(n==68){
                    if(pet.working || pet.turning)Environment.ExitCode=5;
                    ((MenuItem)pet.ContextMenu.Items[2]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                }
            };pet.Loaded+=delegate{test.Start();};
        }
        else new ScreenshotTools(pet);
        app.Run(pet);
    }
    // Combine indexed frames with one shared palette and explicit GIF timing.
    void Preview(bool whirl){
        string path=whirl?"design/tayama-switch.gif":"design/tayama-idle.gif";
        int width=whirl?222:180, height=whirl?456:360;
        using(var output=File.Create(path)){
            BitmapPalette palette=null;
            for(int i=0;i<(whirl?192:80);i++){
                var scene=new DrawingVisual();
                using(var g=scene.RenderOpen()){
                    g.DrawRectangle(new SolidColorBrush(Color.FromRgb(247,241,236)),null,new Rect(0,0,width,height));
                    if(!whirl)g.DrawEllipse(new SolidColorBrush(Color.FromRgb(223,211,205)),null,new Point(89,341),35,4);
                    if(whirl){
                        double p=Progress((i%96-7)*.025);
                        working=(i>=96)^(p>=.5);
                        g.PushTransform(new ScaleTransform(1.2,1.2));
                        g.PushTransform(new TranslateTransform(0,60));DrawTurn(g,Frame(i*.025,false,RestIndex(p)),p,i>=96?-1:1);g.Pop();
                        g.Pop();
                    }else g.DrawImage(Frame(i*.05,i>=49 && i<52),new Rect(30,0,126,360));
                }
                var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(scene);
                if(palette==null){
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
                var indexed=new FormatConvertedBitmap(bmp,PixelFormats.Indexed8,palette,0);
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
                    if(whirl)delay[4]=(byte)(2+i%2);output.Write(delay,0,delay.Length);output.Write(bytes,pos,bytes.Length-pos-1);
                }
            }
            output.WriteByte(59);
        }
        using(var file=File.OpenRead(path)){
            var gif=new GifBitmapDecoder(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            if(gif.Frames.Count!=(whirl?192:80))throw new InvalidDataException();
            if(whirl)return;
            foreach(int n in new[]{0,50}){
                var png=new PngBitmapEncoder();png.Frames.Add(gif.Frames[n]);
                using(var f=File.Create("design/check"+(n/50)+".png"))png.Save(f);
            }
        }
    }
}
