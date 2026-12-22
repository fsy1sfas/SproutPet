using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;


namespace SproutPet
{
    public sealed class Frameset
    {
        public BitmapSource[] Frames;
        public int[] Durations;
        public Frameset(BitmapSource[] frames, int[] durations = null) {
            Frames=frames; Durations = durations ?? new int[0];
        }
    }

    public static class Artwork
    {
        public const string Filter = "图片与动图|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.jfif|所有文件|*.*";
        public static readonly string[] Extensions={".jpg",".jpeg",".png",".gif",".bmp",".webp",".jfif"};
        public static bool IsImage(string path) { return Extensions.Contains(Path.GetExtension(path).ToLowerInvariant()); }

        public static byte[] FileBytes(string path) {
            if (!File.Exists(path) || new FileInfo(path).Length>40*1024*1024)
                throw new InvalidDataException("找不到图片，或图片超过了 40 MB。");
            return File.ReadAllBytes(path);
        }
        public static Frameset Load(string path, int maxEdge=1024) {
            var bytes=FileBytes(path);
            if (bytes.Length < 10) throw new InvalidDataException("这张图无法读取。");
            if (bytes[0]=='G' && bytes[1]=='I' && bytes[2]=='F') return Gif(bytes,maxEdge);
            try {
                using (var mem=new MemoryStream(bytes,false)) {
                    var d=BitmapDecoder.Create(mem,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
                    var image=d.Frames[0];
                    Images.Guard(image.PixelWidth,image.PixelHeight);
                    BitmapSource src=Images.Raw(image);
                    // Camera pictures can carry an EXIF orientation instead of pre-rotated pixels.
                    ushort orientation=1;
                    try {
                        var meta=image.Metadata as BitmapMetadata;
                        if (meta!=null && d is JpegBitmapDecoder)
                            orientation=Convert.ToUInt16(meta.GetQuery("/app1/ifd/{ushort=274}") ?? 1);
                    } catch { }
                    var m=Matrix.Identity;
                    if (orientation==2 || orientation==5 || orientation==7) m.Scale(-1,1);
                    if (orientation==4) m.Scale(1,-1);
                    if (orientation==3) m.Rotate(180);
                    if (orientation==5 || orientation==8) m.Rotate(270);
                    if (orientation==6 || orientation==7) m.Rotate(90);
                    if (!m.IsIdentity) src=Images.Raw(new TransformedBitmap(src,new MatrixTransform(m)));
                    return new Frameset(new[]{ Images.Fit(src,maxEdge) });
                }
            } catch(NotSupportedException) {
                throw new InvalidDataException("系统无法解码此图片。请转换成 PNG、JPEG 或 GIF 再试。");
            }
        }
        static int GifNumber(BitmapMetadata metadata,string path,int value=0) {
            try {return Convert.ToInt32(metadata?.GetQuery(path) ?? value);}catch{return value;}
        }
        // Decode every image block, including non-looping GIFs without a NETSCAPE
        // extension. A frame may contain only a rectangle of changed pixels.
        static Frameset Gif(byte[] bytes,int maxEdge) {
            using(var input=new MemoryStream(bytes,false)) {
                int width=bytes[6]+256*bytes[7],height=bytes[8]+256*bytes[9];
                Images.Guard(width,height,4096);
                var decoder=new GifBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
                int count=decoder.Frames.Count;
                if(count<1 || count>120 || (long)width*height*count>210000000)
                    throw new InvalidDataException("GIF 太大。每个动作最多 120 帧，请缩短动画或降低尺寸。");
                int edge=Math.Min(maxEdge,(int)Math.Sqrt(12800000.0/count));
                var frames=new BitmapSource[count];var delays=new int[count];
                var canvas=new byte[width*height*4];
                for(int i=0;i<count;i++) {
                    var frame=decoder.Frames[i];var meta=frame.Metadata as BitmapMetadata;
                    int x0=GifNumber(meta,"/imgdesc/Left"),y0=GifNumber(meta,"/imgdesc/Top");
                    int disposal=GifNumber(meta,"/grctlext/Disposal");
                    int delay=10*GifNumber(meta,"/grctlext/Delay",10);
                    int fw=frame.PixelWidth,fh=frame.PixelHeight;
                    if(fw<1||fh<1||x0<0||y0<0||x0+fw>width||y0+fh>height)
                        throw new InvalidDataException("GIF 的局部帧超出画布。");
                    byte[] prior=disposal==3?(byte[])canvas.Clone():null;
                    byte[] px=Images.Pixels(frame);
                    for(int y=0;y<fh;y++) for(int x=0;x<fw;x++) {
                        int k=(y*fw+x)*4;if(px[k+3]==0)continue;
                        int d=((y+y0)*width+x0+x)*4;
                        canvas[d]=px[k];canvas[d+1]=px[k+1];canvas[d+2]=px[k+2];canvas[d+3]=px[k+3];
                    }
                    frames[i]=Images.Fit(Images.FromPixels(width,height,canvas),edge);
                    delays[i]=delay<20 ?100:Info.Clamp(delay,20,30000);
                    if(disposal==3)canvas=prior;
                    if(disposal==2)for(int y=y0;y<y0+fh;y++) Array.Clear(canvas,4*(y*width+x0),4*fw);
                }
                return new Frameset(frames,count==1?null:delays);
            }
        }
        public static Frameset Many(string[] paths) {
            if(paths.Length==0 || paths.Length>120) throw new InvalidDataException("请一次选择 1～120 张图片。");
            if(paths.Length==1) return Load(paths[0]);
            int edge=Math.Min(768,(int)Math.Sqrt(12800000.0/paths.Length));
            var frames=new List<BitmapSource>(); long pixels=0;
            foreach(var path in paths.OrderBy(p=>Regex.Replace(Path.GetFileName(p),@"\d+",m=>m.Value.PadLeft(12,'0')),StringComparer.OrdinalIgnoreCase)) {
                var item=Load(path,edge);
                pixels+=item.Frames.Sum(f=>(long)f.PixelHeight*f.PixelWidth);
                if(pixels>18000000 || frames.Count+item.Frames.Length>120) throw new InvalidDataException("动作超过 120 帧或图片太大，请减少素材。");
                frames.AddRange(item.Frames);
            }
            return new Frameset(frames.ToArray());
        }

        public static bool Transparent(BitmapSource image) {
            var bytes=Images.Pixels(image); int n=0;
            for(int i=3;i<bytes.Length;i+=4) if (bytes[i]<64 && ++n>bytes.Length/400) return true;
            return false;
        }
        public static BitmapSource Trim(BitmapSource src,int threshold=22) {
            int w=src.PixelWidth, h=src.PixelHeight, left=w,top=h,right=-1,bottom=-1;
            byte[] p=Images.Pixels(src);
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                if(p[(y*w+x)*4+3]<=threshold) continue;
                left=Math.Min(left,x);right=Math.Max(right,x);
                top=Math.Min(top,y);bottom=Math.Max(bottom,y);
            }
            if(right<left || bottom<top) throw new InvalidDataException("没有找到可见的形象。可以降低去底强度，或检查行列数。");
            int margin=Math.Max(1,Math.Min(w,h)/160);
            left=Math.Max(0,left-margin); top=Math.Max(0,top-margin);
            right=Math.Min(w-1,right+margin); bottom=Math.Min(h-1,bottom+margin);
            if (left==0 && top==0 && right==w-1 && bottom==h-1) return src;
            return Images.Raw(new CroppedBitmap(src,new Int32Rect(left,top,right-left+1,bottom-top+1)));
        }
        public static BitmapSource[] Grid(BitmapSource sheet,int columns,int rows,bool trim,bool removeMatte=false) {
            if(columns<1 || rows<1 || columns*rows>120 || sheet.PixelWidth<columns || sheet.PixelHeight<rows)
                throw new InvalidDataException("请检查动作表的行列数，总帧数应在 1～120 之间。");
            int edge= Math.Min(1024,(int)Math.Sqrt(18000000.0/(columns*rows)));
            var result=new List<BitmapSource>();
            for(int r=0;r<rows;r++) for(int c=0;c<columns;c++) {
                int x=c*sheet.PixelWidth/columns, y=r*sheet.PixelHeight/rows;
                int width=(c+1)*sheet.PixelWidth/columns-x, height=(r+1)*sheet.PixelHeight/rows-y;
                BitmapSource frame=Images.Raw(new CroppedBitmap(sheet,new Int32Rect(x,y,width,height)));
                if(removeMatte && !Transparent(frame)) frame=Cutout.Flood(frame,44);
                if(trim) frame=Trim(frame,48);
                result.Add(Images.Fit(frame,edge));
            }
            return result.ToArray();
        }
    }
}
