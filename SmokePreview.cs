using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Preview export only. Quantize once, then map identical colors to identical
// indices in every frame. Error diffusion makes static areas crawl in a GIF.
sealed class SmokePreview {
    readonly Dictionary<int,byte> index=new Dictionary<int,byte>();
    readonly int[] pixels;
    readonly byte[] mapped;
    readonly List<Color> colors=new List<Color> {
        Color.FromRgb(247,241,236), Color.FromRgb(223,211,205), Colors.OrangeRed,
        Colors.Peru, Colors.Wheat, Color.FromRgb(149,48,62), Color.FromRgb(255,156,66),
        Color.FromRgb(255,177,102), Color.FromRgb(255,204,150),
        Color.FromRgb(181,184,187), Color.FromRgb(194,196,199), Color.FromRgb(207,207,208),
        Color.FromRgb(219,217,216), Color.FromRgb(230,227,224)
    };
    readonly BitmapPalette palette;

    // Split the group with the most remaining variance along its widest channel.
    sealed class Group {
        public readonly List<int> samples;
        public readonly Color mean;
        public readonly double error;
        readonly int shift;
        public Group(List<int> rgb){
            samples=rgb;
            long[] sum=new long[3],square=new long[3];
            foreach(int pixel in rgb)for(int k=0;k<3;k++){
                int v=(pixel>>(8*k))&255;
                sum[k]+=v;
                square[k]+=v*v;
            }
            for(int k=0;k<3;k++){
                double variance=square[k]-(double)sum[k]*sum[k]/rgb.Count;
                if(variance>error){shift=8*k;error=variance;}
            }
            mean=Color.FromRgb((byte)(sum[2]/rgb.Count),(byte)(sum[1]/rgb.Count),(byte)(sum[0]/rgb.Count));
        }
        public void Split(List<Group> groups){
            var low=new List<int>();
            var high=new List<int>();
            int cut=shift==16?mean.R:shift==8?mean.G:mean.B;
            foreach(int p in samples){
                if(((p>>shift)&255)<=cut)low.Add(p);
                else high.Add(p);
            }
            groups.Remove(this);
            groups.Add(new Group(low));
            groups.Add(new Group(high));
        }
    }

    public SmokePreview(BitmapSource sample){
        pixels=new int[sample.PixelWidth*sample.PixelHeight];
        mapped=new byte[pixels.Length];
        sample.CopyPixels(pixels,sample.PixelWidth*4,0);
        var figure=new List<int>();
        foreach(int p in pixels)if(p!=pixels[0])figure.Add(p);
        if(figure.Count==0)figure.Add(pixels[0]);
        var groups=new List<Group>{new Group(figure)};
        while(groups.Count+colors.Count<256){
            var next=groups[0];
            foreach(var g in groups)if(g.error>next.error)next=g;
            if(next.error<=0)break;
            next.Split(groups);
        }
        foreach(var g in groups)colors.Add(g.mean);
        palette=new BitmapPalette(colors);
    }

    byte Nearest(int rgb){
        byte best;
        if(index.TryGetValue(rgb,out best))return best;
        int score=int.MaxValue;
        for(int i=0;i<colors.Count;i++){
            var c=colors[i];
            int r=((rgb>>16)&255)-c.R,g=((rgb>>8)&255)-c.G,b=(rgb&255)-c.B;
            int distance=3*r*r+4*g*g+2*b*b;
            if(distance<score){best=(byte)i;score=distance;}
        }
        index.Add(rgb,best);
        return best;
    }

    public BitmapSource Map(BitmapSource frame){
        frame.CopyPixels(pixels,frame.PixelWidth*4,0);
        for(int i=0;i<pixels.Length;i++)mapped[i]=Nearest(pixels[i]);
        return BitmapSource.Create(frame.PixelWidth,frame.PixelHeight,96,96,PixelFormats.Indexed8,palette,mapped,frame.PixelWidth);
    }
}
