using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class IconBuild {
    public static void Main(string[] args) {
        int[] sizes={16,20,24,32,48,64,128,256};
        using(var f=new BinaryWriter(File.Create(args[0]))) {
            f.Write((short)0);f.Write((short)1);f.Write((short)sizes.Length);
            int start=6+16*sizes.Length;
            foreach(int size in sizes) {
                using(var b=new Bitmap(size,size))
                using(var g=Graphics.FromImage(b))
                using(var brush=new LinearGradientBrush(new Rectangle(0,0,64,64),Color.FromArgb(0,122,255),Color.FromArgb(175,82,222),45f))
                using(var path=new GraphicsPath())
                using(var pen=new Pen(Color.White,5.5f))
                using(var stream=new MemoryStream()) {
                    g.ScaleTransform(size/64f,size/64f);g.SmoothingMode=SmoothingMode.AntiAlias;
                    path.AddArc(1,1,32,32,180,90);path.AddArc(31,1,32,32,270,90);
                    path.AddArc(31,31,32,32,0,90);path.AddArc(1,31,32,32,90,90);path.CloseFigure();
                    g.FillPath(brush,path);pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                    g.DrawLines(pen,new Point[]{new Point(10,34),new Point(20,34),new Point(27,16),new Point(37,48),new Point(44,30),new Point(54,30)});
                    b.Save(stream,ImageFormat.Png);
                    f.Write((byte)size);f.Write((byte)size);f.Write((short)0);f.Write((short)1);f.Write((short)32);f.Write((int)stream.Length);f.Write(start);
                    long pos=f.BaseStream.Position;f.BaseStream.Position=start;f.Write(stream.ToArray());start+=(int)stream.Length;f.BaseStream.Position=pos;
                }
            }
        }
    }
}
