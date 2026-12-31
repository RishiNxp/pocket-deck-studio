// Build-time artwork. Draw the mark at each target resolution so 16 px stays legible.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class Brand {
    static Color C(string hex) {return (Color)ColorConverter.ConvertFromString("#"+hex);}
    static Brush Solid(string hex) {return new SolidColorBrush(C(hex));}
    static Brush Fade(string a,string b) {return new LinearGradientBrush(C(a),C(b),66);}
    static void Logo(DrawingContext dc,int size) {
        bool small=size<=24;
        dc.PushTransform(new ScaleTransform(size/256.0,size/256.0));
        dc.DrawRoundedRectangle(Fade("62637B","323447"),null,new Rect(4,4,248,248),61,61);
        dc.DrawRoundedRectangle(Fade("303243","10111A"),null,new Rect(7,7,242,240),58,58);
        foreach(var pt in new[]{new Point(42,41), new Point(42,135),new Point(136,135)}) {
            double x=pt.X,y=pt.Y;
            if(!small) {
                dc.DrawRoundedRectangle(Solid("090A14"),null,new Rect(x-4,y-2,86,90),23,23);
                dc.DrawRoundedRectangle(Fade("9370DA","6748B1"),null,new Rect(x,y,78,84),20,20);
            }
            dc.DrawRoundedRectangle(Fade("F3EFFF","BDA2FF"),null,new Rect(x,y,78,76),19,19);
            if(!small)dc.DrawRoundedRectangle(Fade("D9C9FF","AF92FF"),null,new Rect(x+2,y+3,74,71),17,17);
        }
        Point p=new Point(175,80);
        if(!small){
            dc.DrawEllipse(Solid("0A0C16"),null,new Point(175,83),45,45);
            dc.DrawEllipse(Solid("218976"),null,new Point(175,85),39,39);
        }
        dc.DrawEllipse(Fade("B8FFE5","40DEB2"),null,p,39,39);
        var pen=new Pen(Solid("103439"),small?14:10){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        dc.DrawLine(pen,new Point(177,77),new Point(193,58));
        dc.Pop();
    }
    static RenderTargetBitmap Art(int w,int h,bool panel) {
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()){
            if(panel){
                dc.DrawRectangle(Fade("282A42","11111C"),null,new Rect(0,0,w,h));
                for(int x=12;x<w;x+=24)for(int y=12;y<h;y+=24)
                    dc.DrawEllipse(Solid("424262"),null,new Point(x,y),1.4,1.4);
                dc.PushTransform(new TranslateTransform(42,166)); Logo(dc,244); dc.Pop();
                for(int i=0;i<3;i++)
                    dc.DrawRoundedRectangle(Solid(i==0?"6CEAC3":"57527B"),null,new Rect(109+i*40,448,30,6),3,3);
            } else Logo(dc,w);
        }
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bmp.Render(v);return bmp;
    }
    static byte[] Png(BitmapSource image){
        using(var stream=new MemoryStream()){
            var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(image));e.Save(stream);
            return stream.ToArray();
        }
    }
    static byte[] Dib(BitmapSource image){
        int n=image.PixelWidth;
        var pixels=new byte[n*n*4];
        new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0).CopyPixels(pixels,4*n,0);
        using(var ms=new MemoryStream())using(var writer=new BinaryWriter(ms)){
            writer.Write(40); writer.Write(n); writer.Write(n*2);
            writer.Write((short)1);writer.Write((short)32);writer.Write(0);writer.Write(pixels.Length);
            writer.Write(new byte[16]);
            for(int i=n-1;i>=0;i--)writer.Write(pixels,i*n*4,n*4);
            writer.Write(new byte[((n+31)/32)*4*n]);
            return ms.ToArray();
        }
    }
    [STAThread] static void Main(){
        File.WriteAllBytes("release/Logo.png",Png(Art(256,256,false)));
        File.WriteAllBytes("release/Welcome.png",Png(Art(328,628,true)));
        int[] sizes={16,20,24,32,40,48,64,96,128,256};
        using(var w=new BinaryWriter(File.Create("release/PocketDeck.ico"))){
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            foreach(int n in sizes){
                var image=Art(n,n,false);
                var bytes=n==256?Png(image):Dib(image);
                w.Write((byte)n);w.Write((byte)n);w.Write((short)0);
                w.Write((short)1);w.Write((short)32);w.Write(bytes.Length);w.Write(offset);
                long next=w.BaseStream.Position;w.BaseStream.Position=offset;
                w.Write(bytes);w.BaseStream.Position=next;offset+=bytes.Length;
            }
        }
    }
}
