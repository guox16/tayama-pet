using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Idle {
    const double Duration=1.96;
    // Extend only the pickup and settling phases, preserving the airborne trajectory.
    static double Progress(double elapsed){
        const double pickup=.125,settle=.547;
        if(elapsed<pickup)return Math.Max(0,elapsed/pickup)*.04;
        if(elapsed>Duration-settle)return 1-Math.Max(0,(Duration-elapsed)/settle)*.04;
        return .04+(elapsed-pickup)/1.4;
    }
    // Every settling frame is one isolated full-body cel. Register on the
    // belt and feet, so moving the arms cannot leave a second silhouette.
    readonly byte[,][] settling=new byte[2,6][];
    static readonly int[,] buckle={{166,483,800,1117,1434,1751},{198,504,808,1111,1416,1720}};
    static readonly int[,] borders={{0,318,636,950,1267,1585,1902},{0,355,659,965,1270,1576,1902}};
    void LoadSettling(){
        for(int row=0;row<2;row++){
            var sheet=Load("settle"+row);
            for(int index=0;index<6;index++){
                int left=borders[row,index];
                var area=new Int32Rect(left,15,borders[row,index+1]-left,row==0?800:807);
                var cel=new CroppedBitmap(sheet,area);
                double scale=row==0?.70:.684;
                double x=(row==0?105:107)-(buckle[row,index]-left)*scale;
                var bounds=new Rect(x,32,cel.PixelWidth*scale,548);
                settling[row,index]=Pose(cel,bounds,null);
                if(row==0 && index==5)closedEyes=Pose(cel,bounds,Load("closed"));
            }
        }
    }
    // The final drawing is the idle pose. Its breathing phase never resets.
    static int RestIndex(double p){
        double q=Math.Min(p,1-p);
        return Math.Min(5,(int)(6*Math.Max(0,1-q/.04)));
    }
    void DrawRest(DrawingContext g,BitmapSource image,double q){
        double dip=5.3*Smooth((q-.022)/.018);
        g.DrawImage(image,new Rect(40,10+dip,105,300-dip));
    }
    bool working,turning,fromWork;
    double started;
    readonly MenuItem change=new MenuItem{Header="切换到山田 · 上班"};

    void Switch(){
        if(turning)return;
        fromWork=working;started=clock.Elapsed.TotalSeconds;
        turning=true;change.IsEnabled=false;
        smokeMode=SmokeMode.None;
        UpdateSmokeAction();
        if(paused)Turn(started+Duration+.01);
        else {timer.Interval=TimeSpan.FromMilliseconds(16);Turn(started);}
    }
    void Turn(double time){
        double p=Progress(time-started);
        working=fromWork^(p>=.5);
        if(p<.04 || p>.96)Frame(time,false,RestIndex(p));
        if(p>=1){
            timer.Interval=TimeSpan.FromMilliseconds(32);turning=false;
            if(!working)SchedulePuff(clock.Elapsed.TotalSeconds);
            UpdateSmokeAction();
            if(sprite.Source!=idleImage)sprite.Source=idleImage;
            nextBlink=Math.Max(nextBlink,time+.4);reopen=0;
            change.Header=working?"切换到田山 · 下班":"切换到山田 · 上班";
            Title=working?"山田 · 上班":"田山 · 下班";
            change.IsEnabled=true;return;
        }
        if(p>.96 && RestIndex(p)==5){
            if(sprite.Source!=idleImage)sprite.Source=idleImage;
            return;
        }
        var layer=new DrawingGroup();
        using(var g=layer.Open()){
            g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,185,380));
            g.PushClip(new RectangleGeometry(new Rect(0,0,185,380)));
            g.PushTransform(new TranslateTransform(0,60));DrawTurn(g,surface,p,fromWork?-1:1);g.Pop();g.Pop();
        }
        sprite.Source=new DrawingImage(layer);

    }
    // Test the actual on-screen drawing tree, including both idle boundaries.
    static int FigureCount(Drawing drawing){
        if(drawing is ImageDrawing)return 1;
        var group=drawing as DrawingGroup;
        int count=0;
        if(group!=null)foreach(var child in group.Children)count+=FigureCount(child);
        return count;
    }
    bool SingleFigureTest(){
        bool valid=true;
        for(int pass=0;pass<2;pass++){
            fromWork=working;started=0;turning=true;
            for(int i=0;i<=120;i++){
                Turn(Duration*i/120.0);
                if(FigureCount(((DrawingImage)sprite.Source).Drawing)!=1)valid=false;
            }
            Turn(Duration-.001);
            if(sprite.Source!=idleImage)return false;
            var before=(byte[])output.Clone();
            Frame(Duration-.001,false);
            for(int i=0;i<before.Length;i++)if(before[i]!=output[i])return false;
            Turn(Duration+.01);
            if(working==fromWork || turning || sprite.Source!=idleImage)valid=false;
        }
        return valid;
    }
    static SolidColorBrush Paint(byte r,byte g,byte b,double opacity){
        return new SolidColorBrush(Color.FromArgb((byte)(255*Smooth(opacity)),r,g,b));
    }
    // Project a rising helix in two passes so every other half-turn is behind the figure.
    static void Wind(DrawingContext g,double p,int dir,bool front){
        if(p<=.21 || p>=.79)return;
        double power=.82*Smooth((p-.21)/.24)*Smooth((.79-p)/.24);
        double head=1.12*Smooth((p-.21)/.27),foot=1.15*Smooth((p-.44)/.36);
        for(int n=0;n<3;n++){
            var shape=new StreamGeometry();
            using(var path=shape.Open()){
                var edge=new System.Collections.Generic.List<Point>();
                for(int j=0;j<=420;j++){
                    double u=j/420.0;
                    double a=2*Math.PI*(4.2*u-2.7*p+n*.333);
                    double z=Math.Sin(a);
                    if((z>=0)==front && u<=head && u>=foot){
                        double r=(27+48*u+4*Math.Sin(7*u-12*p))*(.75+.25*power);
                        double x=92.5+dir*(r*Math.Cos(a)+5*Math.Sin(10*u-13*p));
                        double y=291-(258+57*Smooth(power))*u+z*r*.19;
                        double fade=Smooth((head-u)/.14)*Smooth((u-foot)/.13)*Smooth((1-u)/.10);
                        double band=fade*power*(n==0?13:n==1?5:2.1)*(.22+.78*Math.Abs(z));
                        if(edge.Count==0)path.BeginFigure(new Point(x,y),true,true);
                        path.LineTo(new Point(x,y-band),true,false);
                        edge.Add(new Point(x,y+band));
                        if(j!=420)continue;
                    }
                    for(int k=edge.Count-1;k>=0;k--)path.LineTo(edge[k],true,false);
                    edge.Clear();
                }
            }
            var brush=n==0?Paint(255,247,225,power*.95):n==1?Paint(242,132,125,power*.9):Paint(255,192,94,power);
            g.DrawGeometry(brush,new Pen(Paint(221,113,101,.48*power),.8),shape);
        }
    }
    // Frame coordinates in the two 1536x1024 pose sheets, measured from
    // the crown and the planted toe. The diagonal split keeps fingertips intact.
    readonly BitmapSource[] sheets={Load("jump0"),Load("jump1")};
    static readonly Geometry[] cuts={
        Geometry.Parse("M0 0 H365 V460 L316 509 V1024 H0 Z"),
        Geometry.Parse("M365 0 H732 V1024 H316 V509 L365 460 Z"),
        new RectangleGeometry(new Rect(732,0,369,1024)),
        new RectangleGeometry(new Rect(1101,0,435,1024))
    };
    // Even indices use new breakdown drawings. Odd ones use the original key poses.
    readonly BitmapSource[] steps={Load("step0"),Load("step1")};
    static readonly int[] edges={0,308,667,1021,1395,1774};
    static readonly double[,] roots={
        {163,184,464,458,839,919,1213,1310,1584},
        {166,165,462,456,842,915,1212,1310,1584}
    };
    static readonly double[,] crowns={
        {117,171,96,112,66,100,68,99,71},
        {117,153,101,98,70,91,69,92,76}
    };
    static readonly double[,] soles={{866,985,864,975},{859,986,858,978}};
    static readonly double[] beats={.04,.09,.166,.211,.274,.333,.391,.432,.467};
    static readonly double[] lean={0,0,0,0,-1,-3,1,3,0};

    void DrawPose(DrawingContext g,BitmapSource image,double q,int facing,double lift){
        int pose=beats.Length-1;
        while(pose>=0 && q<beats[pose])pose--;
        double bend=Smooth(q/.137)*Smooth((.225-q)/.088);
        double crown=26+26*bend-lift;
        if(pose<0){

            DrawRest(g,image,q);
            return;
        }
        if(pose==0)facing=1;
        int outfit=working?1:0, index=pose/2;
        bool extra=pose%2==0;
        var source=extra?steps[outfit]:sheets[outfit];
        Geometry clip=extra?new RectangleGeometry(new Rect(edges[index],0,edges[index+1]-edges[index],source.PixelHeight)):cuts[index];
        double top=crowns[outfit,pose];
        double scale=extra?.35:.31;
        // Keep toes planted until takeoff, then move the pivot towards the torso.
        double sy=pose<=3?(300-lift-crown)/(soles[outfit,pose]-top):scale;
        double anchor=roots[outfit,pose];
        if(pose==3)anchor+=60*Smooth((q-.225)/.049);
        double x=92.5+facing*(5*Math.Sin(Math.PI*Smooth((q-.225)/.275))-2*bend);
        double roll=lean[pose];
        if(pose<beats.Length-1)roll+=(lean[pose+1]-roll)*Smooth((q-beats[pose])/(beats[pose+1]-beats[pose]));
        g.PushTransform(new TranslateTransform(x,crown));
        g.PushTransform(new RotateTransform(facing*roll));
        g.PushTransform(new ScaleTransform(scale*facing,sy));
        g.PushTransform(new TranslateTransform(-anchor,-top));
        g.PushClip(clip);
        g.DrawImage(source,new Rect(0,0,source.PixelWidth,source.PixelHeight));
        for(int j=0;j<5;j++)g.Pop();
    }
    void DrawTurn(DrawingContext g,BitmapSource image,double p,int dir){
        const double floor=300;
        bool landing=p>=.5;

        double q=landing?1-p:p;
        double flight=Math.Max(0,Math.Min(1,(p-.225)/.55));
        double arc=4*flight*(1-flight);
        double lift=56*arc;
        double wind=Math.Max(0,Math.Min(1,(p-.14)/.72));
        double contact=Smooth(q/.075);
        g.DrawEllipse(Paint(125,77,78,(.33-.18*arc)*contact),null,new Point(92.5,floor),29-11*arc,3.2-arc);
        Wind(g,wind,dir,false);
        DrawPose(g,image,q,dir*(landing?-1:1),lift);
        double flash=Smooth((.085-Math.Abs(p-.5))/.085);
        if(flash>0){
            var glow=new RadialGradientBrush(Paint(255,238,193,flash).Color,Colors.Transparent);
            g.DrawEllipse(glow,null,new Point(92.5,110),88,153);
        }
        Wind(g,wind,dir,true);
        // Short spreading dust strokes at take-off and impact.
        double dust=(p-(landing?.775:.215))/(landing?.16:.105);
        if(dust>0 && dust<1){
            for(int side=-1;side<=1;side+=2){
                double x=92.5+side*(16+37*dust);
                var pen=new Pen(Paint(229,149,104,.88*(1-dust)),2.2*(1-dust));
                pen.StartLineCap=pen.EndLineCap=PenLineCap.Round;
                g.DrawLine(pen,new Point(x,299),new Point(x+side*13,297));
                g.DrawLine(pen,new Point(x-4*side,294),new Point(x+side*5,289-5*dust));
            }
        }
        for(int k=0;k<14;k++){
            double spark=(wind-.08-(k%5)*.055)/.68;
            if(spark<=0 || spark>=1)continue;
            double a=k*2.4+dir*spark*4.5;
            double x=92.5+(52+28*spark)*Math.Cos(a);
            double y=273-(k*53%175)-spark*109;
            double size=(3+k%4)*Math.Sin(Math.PI*spark);
            g.PushTransform(new TranslateTransform(x,y));
            g.PushTransform(new ScaleTransform(size,size));
            g.DrawGeometry(k%2==0?Brushes.Goldenrod:Brushes.Coral,null,Star);
            g.Pop();g.Pop();
        }
    }
    static readonly Geometry Star=Geometry.Parse("M0 -1 Q.08 -.1 .75 0 Q.08 .1 0 1 Q-.08 .1 -.75 0 Q-.08 -.1 0 -1 Z");
}
