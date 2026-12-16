using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Idle {
    const int SmokeSeconds=16;
    const double PuffSeconds=4.4;
    const double LitAt=12.36;
    const double TuckAt=13.96, PocketedAt=15.16;
    const double ReleaseAt=6.34, StubLength=36;
    const double FlickAngle=.27;
    static readonly Point ReleaseFilter=new Point(84,405);
    static readonly Point Pinch=new Point(77,366);
    const double PackTilt=23, PickUp=8.25, ClearPack=8.74;
    const double StickLength=58, GripDepth=16, HoldDepth=24;
    const double Exposed=24, Slot=-12, Rim=-26, MouthAngle=-.08;
    const double PickupAngle=(PackTilt-90)*Math.PI/180;
    static readonly Vector pullAxis=new Vector(Math.Cos(PickupAngle),Math.Sin(PickupAngle));
    // The opening and the direction of withdrawal share the pack's local axes.
    static readonly Vector slotOffset=-Rim*pullAxis+Slot*new Vector(-pullAxis.Y,pullAxis.X);
    static double ShortTurn(double from,double to){
        return Math.Atan2(Math.Sin(to-from),Math.Cos(to-from));
    }
    readonly byte[] restFrame=new byte[W*H*4], foreground=new byte[W*H*4];
    // Hand masks follow the ink of the registered settling cels at 2x scale.
    readonly BitmapSource[] smokingCels=new BitmapSource[6];
    BitmapSource shutCel;
    readonly DrawingVisual smokeVisual=new DrawingVisual();
    RenderTargetBitmap normalPatch,fallingPatch;
    static readonly double[] exhales={2.48,5.55,13.91};
    static readonly Rect fullCel=new Rect(0,0,420,1200);
    static readonly Geometry shoulder=Geometry.Parse("M46 424 L121 396 Q136 420 139 480 L132 508 Q108 517 96 540 Q90 552 76 554 L44 544 Z");
    static readonly Geometry bareHand=Geometry.Parse("M53 397 L63 365 92 355 91 365 84 370 99 378 112 399 115 435 120 462 80 462 81 437 Z");
    static readonly Geometry cuff=Geometry.Parse("M80 461 H120 L125 473 136 494 135 517 Q129 550 98 551 Q72 544 67 522 L64 474 Z");
    static readonly Geometry fingerMask=Geometry.Parse("M59 367 L94 351 96 362 66 383 Z");
    static void Cut(DrawingContext dc,BitmapSource source,Geometry mask){
        dc.PushClip(mask);dc.DrawImage(source,fullCel);dc.Pop();
    }
    static double Span(double t,double a,double b){return Smooth((t-a)/(b-a));}
    static double Pulse(double t,double a,double b,double c,double d){
        return Span(t,a,b)-Span(t,c,d);
    }
    static readonly Brush outline=Paint(30,24,39,1), paper=Paint(255,246,233,1);
    static readonly Pen edge=new Pen(outline,3);
    static void Stroke(DrawingContext dc,Brush color,double width,Point a,Point b){
        var pen=new Pen(color,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        dc.DrawLine(pen,a,b);
    }
    // Feather both edges with nested translucent contours. Keep the narrow
    // rising trail separate from the wider plume that leaves the mouth.
    static void Wisp(DrawingContext dc,Point start,double u,double phase,bool exhaled){
        if(u<=0 || u>=1)return;
        double alpha=Math.Sin(Math.PI*u)*(exhaled ? .22 : .16);
        double front=exhaled?201-166*Math.Pow(u,.82):0;
        var grey=new SolidColorBrush(Color.FromArgb((byte)(255*alpha),181,184,187));
        for(int layer=0;layer<5;layer++){
            double width=(exhaled?18:6)*(.36+.23*layer);
            var cloud=new StreamGeometry();
            using(var path=cloud.Open()){
                path.BeginFigure(start,true,true);
                for(int i=0;i<=48;i++){
                    double s=1-Math.Abs(24-i)/24.0;
                    double spread=width*Math.Sin(Math.PI*s)*(i<24?1:-1);
                    double curl=14*Math.Sin(8*s-phase)*s;
                    double travel=u*s;
                    double x=start.X-46*travel+curl+spread;
                    double y=start.Y-133*travel;
                    if(exhaled){
                        // The leading edge drifts while the tail detaches from the lips.
                        x=start.X+s*(front-start.X);
                        double ripple=.82+.18*Math.Sin(14*s+phase);
                        y=start.Y-60*travel*travel+curl*.66+spread*(.40+s)*ripple;
                    }
                    path.LineTo(new Point(x,y),true,false);
                }
            }
            dc.DrawGeometry(grey,null,cloud);
        }
    }
    // The inverse head transform fades into the collar in the body layer.
    struct HeadMotion {
        public double dx,dy,sine,cosine,compression;
        public HeadMotion(double t,bool puff){
            double draw=Pulse(t,.80,1.58,1.94,2.58);
            if(!puff)draw+=Pulse(t,3.88,4.66,5.04,5.66);
            double lift=Pulse(t,2.1,2.86,3.12,3.98)+Pulse(t,5.15,5.88,6.14,6.65)
                       +Pulse(t,12.8,14.0,14.51,15.68);
            double look=Pulse(t,6.0,7.54,8.69,10.12);
            double lean=Pulse(t,9.68,10.83,11.04,11.75);
            double cup=Pulse(t,10.90,11.97,12.61,13.65);
            double bend=.42*draw+.76*look+.55*lean+cup;
            double angle=(-2.8*draw+2.8*lift+4.7*look-3.1*lean-5.0*cup)*Math.PI/180;
            dx=-2.1*draw+1.8*lift-2*look-2.4*lean-3.0*cup;
            dy=6.3*bend-2.4*lift;
            compression=.042*bend;
            cosine=Math.Cos(angle);
            sine=Math.Sin(angle);
        }
    }
    // All attachment points are in the 2x cel coordinate system. Invert the
    // head sampling transform at the mouth once instead of warping a rigid line.
    struct ArmAnchors {
        public readonly Point lips, rightShoulder, leftShoulder;
        public readonly double tilt;
        public readonly Vector belt, chest;
        public ArmAnchors(double breath,HeadMotion head){
            double c=head.cosine,s=head.sine,k=head.compression;
            double det=1+c*k;
            const double dx=204-218,dy=325-356;
            lips=new Point(218+2*head.dx+((c+k)*dx-s*dy)/det,
                           356+2*head.dy+(s*dx+c*dy)/det-18*breath*H/2120);
            tilt=Math.Atan2(s,c+k);
            chest=Shift(99,375,breath);
            belt=Shift(218,545,breath);
            rightShoulder=new Point(128,412)+Shift(128,412,breath);
            leftShoulder=new Point(305,409)+Shift(305,409,breath);
        }
        static Vector Shift(double x,double y,double breath){
            double h=y*1060/H;
            double ribs=Smooth((h-650)/125)*Smooth((1015-h)/200);
            return new Vector((x-W*1.08)*.013*breath*ribs*Smooth((x-56)/80),
                -breath*(9*Smooth((1000-h)/180)+8*ribs)*H/1060);
        }
    }
    // Match the lash curves from the open and shut cels before interpolating.
    // Only sample the eye strips, leaving the bangs and face contour alone.
    static double Eyelids(double t){
        return Pulse(t,1.44,1.61,2.04,2.23)+Pulse(t,4.49,4.68,5.07,5.25)
             + Pulse(t,7.34,7.46,7.52,7.66)+Pulse(t,11.67,11.91,12.74,12.99);
    }
    static double EyeSample(byte[] pixels,int x,double y,int channel){
        int row=(int)y,i=(row*W+x)*4+channel;
        return pixels[i]+(pixels[i+W*4]-pixels[i])*(y-row);
    }
    readonly byte[][] bodies=new byte[9][];
    BitmapSource EyePose(int step){
        if(step==0)return smokingCels[5];
        if(step==8)return shutCel;
        double amt=step/8.0;
        byte[] open=settling[0,5];
        var pose=(byte[])open.Clone();
        for(int eye=0;eye<2;eye++){
            for(int dx=-17;dx<=17;dx++){
                int x=(eye==0?68:121)+dx;
                double top=eye==0?135.1-.13*dx+.011*dx*dx:126.4-.16*dx+.004*dx*dx;
                double bottom=(eye==0?142.9:135.7)-.13*dx-.014*dx*dx;
                double travel=Math.Max(0,bottom-top);
                double line=top+travel*amt;
                double offset=travel*Smooth((16-Math.Abs(dx))/3.0);
                for(int y=120;y<=150;y++){
                    double yo=y-amt*offset*Smooth((y-top+5)/3.5)*Smooth((line+4-y)/2.7);
                    double yc=y+(1-amt)*offset*Smooth((y-line+4)/2.7)*Smooth((bottom+4-y)/2.8);
                    for(int k=0;k<4;k++){
                        double a=EyeSample(open,x,yo,k),b=EyeSample(closedEyes,x,yc,k);
                        pose[(y*W+x)*4+k]=(byte)(.5+a+(b-a)*amt);
                    }
                }
            }
        }
        return BitmapSource.Create(W,H,96,96,PixelFormats.Pbgra32,null,pose,W*4);
    }

    // Keep the zipper and hem in the body layer. Extend the jacket behind
    // the elbow so lifting the left arm never exposes a gap at the waist.
    static readonly Geometry shieldBody=Geometry.Parse("M0 0 H420 V398 H308 L302 477 294 537 298 592 307 613 H420 V1200 H0 V558 L119 558 126 536 127 472 115 425 112 396 100 369 91 343 0 338 Z");
    static readonly Geometry jacket=Geometry.Parse("M288 523 L301 476 310 482 Q318 515 299 590 L285 596 282 565 Z");
    static readonly Geometry shieldSleeve=Geometry.Parse("M295 394 H361 V535 Q359 562 333 566 Q325 548 296 552 L292 512 301 446 Z");
    // The cuff and the pocket lip come from the pocketed cel. Neither mask
    // includes the old hand. Rotate the cuff itself rather than fading it out.
    static readonly Geometry pocketCuff=Geometry.Parse("M295 532 Q321 503 361 534 V574 L335 587 323 581 328 573 C321 558 306 545 300 564 L295 562 Z");
    static readonly Geometry pocketLip=Geometry.Parse("M233 502 H291 L297 563 Q305 576 309 593 L302 605 283 615 H233 Z");
    static readonly Geometry palm=Geometry.Parse("M264 579 L269 578 279 580 300 593 305 601 291 623 Q281 636 259 636 L250 632 248 605 259 581 Z");
    static readonly Pen wristInk=new Pen(Paint(53,34,44,1),2.8);
    // Start both contours in the original palm, before the narrowing at the
    // wrist. Join them to the rolled sleeve without an outline across the skin.
    static void Wrist(DrawingContext dc,Transform hand,Transform sleeve,double cover){
        Point a=hand.Transform(new Point(269,578)), b=hand.Transform(new Point(304,600));
        Point u=hand.Transform(new Point(285,570)), v=hand.Transform(new Point(309,590));
        Point c=sleeve.Transform(new Point(298,561)), d=sleeve.Transform(new Point(329,572));
        // Taper into the heel of the palm as the wrist flexes over the mouth.
        Vector taper=(c-d)*(.16*cover);
        var arm=new StreamGeometry();
        using(var path=arm.Open()){
            path.BeginFigure(a,true,false);
            path.BezierTo(u,c+.50*(u-c)+.55*taper,c,true,true);
            path.LineTo(sleeve.Transform(new Point(299,544)),false,false);
            path.LineTo(sleeve.Transform(new Point(334,552)),false,false);
            path.LineTo(d,false,false);
            path.BezierTo(d+.40*(v-d),v+.028*(d-v)+taper,b,true,true);
            // Leave a few pixels of skin underneath the antialiased cel edge.
            path.LineTo(hand.Transform(new Point(296,606)),false,false);
            path.LineTo(hand.Transform(new Point(269,586)),false,false);
        }
        var skin=new LinearGradientBrush{
            MappingMode=BrushMappingMode.Absolute,StartPoint=a+.5*(b-a),EndPoint=c+.5*(d-c)
        };
        skin.GradientStops.Add(new GradientStop(Color.FromRgb(249,225,220),0));
        skin.GradientStops.Add(new GradientStop(Color.FromRgb(255,229,221),.60));
        skin.GradientStops.Add(new GradientStop(Color.FromRgb(244,204,198),1));
        dc.DrawGeometry(skin,wristInk,arm);
    }
    static double PackLift(double t){return Pulse(t,7.20,8.02,8.88,9.90);}
    static Point PackCenter(double lift){return new Point(282-64*lift,568-23*lift);}
    static double Pull(double t){return 50*Span(t,PickUp,8.89);}
    static void DrawPack(DrawingContext dc,double t,double lift,Vector belt){
        // Turn the pack out of the palm. Its contents share that projection.
        // It is face-on well before the fingers reach the filter.
        double pitch=Span(lift,.13,.82);
        if(pitch<=0)return;
        Point location=PackCenter(lift)+belt;
        dc.PushTransform(new TranslateTransform(location.X,location.Y));
        dc.PushTransform(new RotateTransform(PackTilt));
        dc.PushTransform(new ScaleTransform(1,pitch));
        if(t<ClearPack){
            var filter=new Point(Slot,Rim-Exposed-Pull(t));
            dc.PushClip(new RectangleGeometry(new Rect(-22,Rim-100,43,100)));
            Cigarette(dc,filter,filter+new Vector(0,StickLength),false,false);
            dc.Pop();
        }
        dc.DrawRoundedRectangle(paper,edge,new Rect(-22,Rim,43,55),3,3);
        dc.DrawRoundedRectangle(Paint(149,48,62,1),edge,new Rect(-22,Rim,43,24),3,3);
        dc.DrawEllipse(Brushes.Wheat,null,new Point(-1,-14),5,5);
        dc.DrawLine(edge,new Point(-16,21),new Point(14,21));
        dc.Pop();dc.Pop();dc.Pop();
    }
    void LeftArm(DrawingContext dc,double t,double visible,double cover,ArmAnchors anchors){
        double pack=PackLift(t);
        double arc=Math.Sin(Math.PI*cover);
        bool returning=t>TuckAt && t<PocketedAt;
        var elbow=new Point(322-33*cover+10*arc,539-74*cover+14*arc)+anchors.belt+cover*(anchors.chest-anchors.belt);
        double reach=Math.Sin(Math.PI*visible);
        // Begin turning the fingers before the forearm finishes descending.
        // Lift the wrist over the lip, then let the sleeve settle behind it.
        double turn=returning?reach:0;
        var wrist=new Point(320-20*visible-75*cover-27*arc-5*reach,
                            569-4*visible-235*cover+6*arc-5*reach-6*pack);
        elbow+=turn*new Vector(5,-9);
        wrist+=turn*new Vector(9,-19);
        wrist+=(1-cover)*anchors.belt+cover*(anchors.lips-new Point(204,325));
        var hand=new TransformGroup();
        hand.Children.Add(new TranslateTransform(-309,-565));
        hand.Children.Add(new ScaleTransform(1+.08*cover,1+.08*cover));
        hand.Children.Add(new RotateTransform(30+27*pack+32*cover+19*arc-20*turn+cover*anchors.tilt*180/Math.PI));
        hand.Children.Add(new TranslateTransform(wrist.X,wrist.Y));

        Vector upper=elbow-anchors.leftShoulder;
        double armAngle=Math.Atan2(-upper.X,upper.Y)+Math.Atan2(17,130);
        dc.PushTransform(new TranslateTransform(anchors.leftShoulder.X,anchors.leftShoulder.Y));
        dc.PushTransform(new RotateTransform(armAngle*180/Math.PI));
        dc.PushTransform(new ScaleTransform(1,Math.Sqrt(upper.LengthSquared/17189)));
        dc.PushTransform(new TranslateTransform(-305,-409));
        Cut(dc,smokingCels[5],shieldSleeve);
        dc.Pop();dc.Pop();dc.Pop();dc.Pop();

        // Point the cuff at the wrist joint instead of interpolating a separate
        // rotation. In particular the forearm passes horizontal on the way up.
        Vector toHand=hand.Transform(new Point(296,580.5))-elbow;
        double cuffAngle=ShortTurn(Math.Atan2(-10,-30),Math.Atan2(toHand.X,-toHand.Y));
        var sleeve=new TransformGroup();
        sleeve.Children.Add(new TranslateTransform(-322,-539));
        sleeve.Children.Add(new ScaleTransform(1+.08*cover,1+1.18*cover));
        sleeve.Children.Add(new RotateTransform(cuffAngle*visible*180/Math.PI));
        sleeve.Children.Add(new TranslateTransform(elbow.X,elbow.Y));
        // Project the knuckles and the forearm attachment through one transform.
        double projection=Math.Max(.17,visible);
        if(returning){
            // Keep the fingers extended until they reach the opening.
            double tuck=1-visible;
            projection=1-.83*tuck*(.35+.65*tuck);
        }
        double f=(1-projection)/(19*19+26*26.0);
        double xx=1-19*19*f,xy=19*26*f,yy=1-26*26*f;
        hand.Children.Insert(0,new MatrixTransform(xx,xy,xy,yy,283*(1-xx)-571*xy,571*(1-yy)-283*xy));
        if(pack>0)DrawPack(dc,t,pack,anchors.belt);
        Wrist(dc,hand,sleeve,cover);
        dc.PushTransform(sleeve);
        Cut(dc,smokingCels[5],pocketCuff);
        dc.Pop();
        // As the palm emerges, only the fabric on the near side of the
        // opening can occlude it. Do not mix two different wrist poses.
        dc.PushTransform(hand);
        Cut(dc,smokingCels[0],palm);
        dc.Pop();

        if(visible<.64 || returning){
            double offset=returning?96*Math.Pow(visible,1.30):73*Span(visible,.045,.64);
            var lip=pocketLip.Clone();
            lip.Transform=new TranslateTransform(-offset,0);
            // The longer return stroke must not repaint the breathing shirt.
            if(returning)dc.PushClip(new RectangleGeometry(Rect.Inflate(pocketLip.Bounds,1,1)));
            Cut(dc,smokingCels[5],lip);
            if(returning)dc.Pop();
        }
        double flash=Pulse(t,12.15,LitAt,12.54,12.85);
        if(flash>0){
            var light=new RadialGradientBrush(Color.FromArgb((byte)(154*flash),255,173,73),Color.FromArgb(0,255,115,21));
            dc.DrawEllipse(light,null,anchors.lips+new Vector(-54,5),25,22);
        }
    }
    // Keep the shoulder anchored. Map the original jacket sleeve from shoulder
    // to elbow, independently of the rotation of the wrist and cigarette.
    void UpperArm(DrawingContext dc,Point elbow,Point origin){
        double x=origin.X,y=origin.Y;
        double dx=elbow.X-x,dy=elbow.Y-y;
        double angle=Math.Atan2(-dx,dy)-Math.Atan2(37,133);
        double length=Math.Sqrt(dx*dx+dy*dy)/138;
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new RotateTransform(angle*180/Math.PI));
        dc.PushTransform(new ScaleTransform(1,Math.Max(.60,length)));
        dc.PushTransform(new TranslateTransform(-128,-412));
        Cut(dc,smokingCels[1],shoulder);
        dc.Pop();dc.Pop();dc.Pop();dc.Pop();
    }
    static void Cigarette(DrawingContext dc,Point filter,Point tip,bool lit,bool hot){
        Vector segment=tip-filter;
        double length=segment.Length;
        if(length<.01)return;
        if(!lit){
            // A fresh paper tube has square cuts and a narrow rim at the end.
            dc.PushTransform(new TranslateTransform(filter.X,filter.Y));
            dc.PushTransform(new RotateTransform(Math.Atan2(segment.Y,segment.X)*180/Math.PI));
            dc.DrawRoundedRectangle(paper,edge,new Rect(-3.5,-4.5,length+7,9),1.2,1.2);
            dc.DrawRectangle(Brushes.Peru,null,new Rect(-2,-3,14,6));
            dc.DrawRectangle(Brushes.BurlyWood,null,new Rect(10,-3,2,6));
            dc.DrawRectangle(Brushes.Tan,null,new Rect(length,-3,2,6));
            dc.Pop();dc.Pop();
            return;
        }
        Stroke(dc,outline,12,filter,tip);
        Stroke(dc,paper,7,filter,tip);
        Stroke(dc,Brushes.Peru,7,filter,filter+Math.Min(1,12/length)*segment);
        if(hot)dc.DrawEllipse(Paint(255,155,60,.52),null,tip,10,10);
        dc.DrawEllipse(Brushes.OrangeRed,null,tip,5,5);
    }
    void RaiseHand(DrawingContext dc,double t,ArmAnchors anchors){
        bool puff=smokeMode==SmokeMode.Puff;
        double sip=Pulse(t,.8,1.55,2.1,2.9);
        if(!puff)sip+=Pulse(t,3.8,4.6,5.1,5.9);
        double seat=Pulse(t,ClearPack,10.96,13.30,14.46);
        double raised=sip+seat;
        double flick=Pulse(t,6.08,6.3,6.4,6.89);
        double lower=Pulse(t,6.78,7.80,ClearPack,10.96);
        double reach=Span(t,7.59,8.17);
        double pull=Pull(t);
        double distance=puff?HoldDepth:HoldDepth-9*Span(t,1.92,2.82)-6*Span(t,3.2,4.23)+15*Span(t,ReleaseAt,6.89);
        double angle=.45-.29*sip+(MouthAngle-.45)*seat+(FlickAngle-.45)*flick+raised*anchors.tilt;
        var rest=new Point(99,375)+anchors.chest;
        var filter=rest+raised*(anchors.lips-rest)+flick*(ReleaseFilter+anchors.chest-rest);
        Point grip=filter-distance*new Vector(Math.Cos(angle),Math.Sin(angle));
        if(t>6.78 && t<10.96){
            // Lock the filter and the fingers to one grip point. Translate on
            // the pack axis until the far end is clear, then turn during the lift.
            Point pickup=PackCenter(1)+anchors.belt+slotOffset+(Exposed-GripDepth)*pullAxis;
            if(t<PickUp){
                Point low=new Point(163,547)+anchors.belt;
                low+=reach*(pickup-low);
                grip+=lower*(low-grip)+new Vector(38,6)*Math.Sin(Math.PI*lower);
            }else{
                Point drawn=pickup+pull*pullAxis;
                double aim=anchors.tilt+MouthAngle;
                Point atMouth=anchors.lips-HoldDepth*new Vector(Math.Cos(aim),Math.Sin(aim));
                grip=drawn+seat*(atMouth-drawn)+Math.Sin(Math.PI*seat)*new Vector(-31,8);
                angle=PickupAngle+(aim-PickupAngle)*Span(t,ClearPack,10.47);
                filter=grip+(GripDepth+(HoldDepth-GripDepth)*seat)*new Vector(Math.Cos(angle),Math.Sin(angle));
            }
        }
        double bend=(24+anchors.tilt*180/Math.PI)*raised-10*flick+lower*(107-11*reach-.10*pull);
        double sleeve=1+.46*raised;
        var pose=new TransformGroup();
        double pinch=lower*reach;
        pose.Children.Add(new TranslateTransform(-Pinch.X-11*pinch,-Pinch.Y+5*pinch));
        pose.Children.Add(new ScaleTransform(1,1+.11*raised-.31*lower));
        pose.Children.Add(new RotateTransform(bend));
        pose.Children.Add(new TranslateTransform(grip.X,grip.Y));
        UpperArm(dc,pose.Transform(new Point(104,462+57*sleeve)),anchors.rightShoulder);
        dc.PushTransform(pose);
        dc.PushTransform(new ScaleTransform(1,sleeve,104,462));
        Cut(dc,smokingCels[5],cuff);
        dc.Pop();dc.Pop();

        // While rotating the fresh cigarette, the palm sits behind the paper
        // and the index finger stays in front. Re-seat it under the cupped hand.
        bool grasp=t>=ClearPack && t<LitAt;
        if(grasp){
            dc.PushTransform(pose);
            Cut(dc,smokingCels[5],bareHand);
            dc.Pop();
        }
        bool lit=t<ReleaseAt || t>=LitAt;
        if(t<ReleaseAt || t>=ClearPack){
            double length=StickLength;
            if(!puff && t<ReleaseAt)length-=12*Span(t,1.55,2.45)+(46-StubLength)*Span(t,4.6,5.8);
            var tip=filter-length*new Vector(Math.Cos(angle),Math.Sin(angle));
            Cigarette(dc,filter,tip,lit,sip>.97);
            if(lit){
                double fade=Span(t,.65,1.05)*(1-Span(t,15.17,15.65));
                if(t<ReleaseAt)fade*=1-Span(t,5.98,ReleaseAt);
                else fade*=Span(t,12.80,13.41);
                dc.PushOpacity(fade);
                Wisp(dc,tip,(.51+.08*Math.Sin(t*4))*(1-.54*raised),4*t,false);
                dc.Pop();
            }
        }
        DropButt(dc,t,anchors.chest);
        dc.PushTransform(pose);
        if(!grasp)Cut(dc,smokingCels[5],bareHand);
        Cut(dc,smokingCels[5],fingerMask);
        dc.Pop();
    }
    static void DropButt(DrawingContext dc,double t,Vector chest){
        double u=(t-ReleaseAt)/.84;
        if(u<0 || u>=1)return;
        dc.PushOpacity(1-Span(u,.78,1));
        // Start at the exact position, angle and length of the released stub.
        double half=StubLength/2;
        var center=ReleaseFilter+chest-new Vector(half*Math.Cos(FlickAngle),half*Math.Sin(FlickAngle));
        dc.PushTransform(new TranslateTransform(center.X-30*(1-Math.Pow(1-u,5)),center.Y-97*u+757*u*u));
        dc.PushTransform(new RotateTransform(FlickAngle*180/Math.PI-375*u));
        Cigarette(dc,new Point(half,0),new Point(-half,0),true,false);
        dc.Pop();dc.Pop();dc.Pop();
    }
    // Cache the nine body-only poses. The moving arms have no pixels in
    // these cels, so the hair can sway behind them without pulling the props.
    byte[] SmokeBody(double t,bool closed){
        int step=closed?8:(int)Math.Round(Eyelids(t)*8);
        if(bodies[step]!=null)return bodies[step];
        if(shutCel==null){
            foreach(int i in new[]{0,1,5})
                smokingCels[i]=BitmapSource.Create(W,H,96,96,PixelFormats.Pbgra32,null,settling[0,i],W*4);
            shutCel=BitmapSource.Create(W,H,96,96,PixelFormats.Pbgra32,null,closedEyes,W*4);
        }
        using(var dc=smokeVisual.RenderOpen()){
            dc.PushTransform(new ScaleTransform(.5,.5));
            Cut(dc,EyePose(step),shieldBody);
            dc.PushClip(jacket);
            dc.DrawImage(smokingCels[5],new Rect(-7,56,420,1200));
            dc.Pop();dc.Pop();
        }
        var bmp=new RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
        bmp.Render(smokeVisual);
        var pixels=new byte[W*H*4];
        bmp.CopyPixels(pixels,W*4,0);
        return bodies[step]=pixels;
    }
    void Smoke(double t,double breath,HeadMotion head,double blend){
        var anchors=new ArmAnchors(breath,head);
        double visible=Pulse(t,7.0,7.58,TuckAt,PocketedAt);
        double cover=Pulse(t,10.30,11.91,12.74,14.17);
        using(var dc=smokeVisual.RenderOpen()){
            dc.PushTransform(new MatrixTransform(.5,0,0,.5,0,-80));
            if(cover==0)LeftArm(dc,t,visible,cover,anchors);
            RaiseHand(dc,t,anchors);
            if(cover>0)LeftArm(dc,t,visible,cover,anchors);
            foreach(double start in exhales){
                double u=(t-start)/1.55;
                Wisp(dc,anchors.lips+new Vector(-3-127*Span(u,.42,1),-25*u*u),u,t*3,true);
            }
            dc.Pop();
        }
        // Reuse the render surfaces. Only the falling stub needs the lower area.
        bool falling=t>=ReleaseAt && t<ReleaseAt+.84;
        if(normalPatch==null)normalPatch=new RenderTargetBitmap(W,245,96,96,PixelFormats.Pbgra32);
        if(falling && fallingPatch==null)fallingPatch=new RenderTargetBitmap(W,475,96,96,PixelFormats.Pbgra32);
        var patch=falling?fallingPatch:normalPatch;
        patch.Clear();
        patch.Render(smokeVisual);
        int startByte=80*W*4, endByte=startByte+patch.PixelHeight*W*4;
        patch.CopyPixels(foreground,W*4,startByte);
        // Both buffers use premultiplied alpha. Never resample the paper or
        // the hand after the forearm, fingers and filter have been composed.
        for(int i=startByte;i<endByte;i+=4){
            int a=foreground[i+3];
            if(a==0)continue;
            for(int k=i;k<i+4;k++)
                output[k]=(byte)(foreground[k]+((255-a)*output[k]+127)/255);
        }
        if(blend<1){
            for(int i=startByte;i<endByte;i++)
                output[i]=(byte)(restFrame[i]+(output[i]-restFrame[i])*blend+.5);
        }
    }
}
