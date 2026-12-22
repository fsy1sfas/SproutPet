using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SproutPet
{
    public static class Export
    {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr BeginUpdateResource(string path,bool deleteExisting);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool UpdateResource(IntPtr h,IntPtr type,IntPtr id,ushort language,byte[] data,uint size);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool EndUpdateResource(IntPtr h,bool discard);
        static readonly int[] Sizes={16,24,32,48,64,128,256};

        // Transparent square PNG representations used by both ICO and Win32 resources.
        static byte[][] IconPieces(BitmapSource src) {
            var parts=new List<byte[]>();
            foreach(int size in Sizes) {
                double factor=(double)size/Math.Max(src.PixelWidth,src.PixelHeight);
                int w=Math.Max(1,(int)Math.Round(src.PixelWidth*factor)),h=Math.Max(1,(int)Math.Round(src.PixelHeight*factor));
                var scaled = new TransformedBitmap(src,new ScaleTransform(w/(double)src.PixelWidth,h/(double)src.PixelHeight));
                byte[] px=Images.Pixels(scaled), centered=new byte[size*size*4];
                int x=(size-scaled.PixelWidth)/2,y=(size-scaled.PixelHeight)/2;
                for(int r=0;r<scaled.PixelHeight;r++)
                    Buffer.BlockCopy(px,r*scaled.PixelWidth*4,centered,4*((y+r)*size+x),4*scaled.PixelWidth);
                parts.Add(Images.Encode(Images.FromPixels(size,size,centered)));
            }
            return parts.ToArray();
        }
        static byte[] IconTable(byte[][] parts,bool group) {
            using(var mem=new MemoryStream())
            using(var bin=new BinaryWriter(mem)) {
                bin.Write((ushort)0);bin.Write((ushort)1);bin.Write((ushort)parts.Length);
                int offset=6+16*parts.Length;
                for(int i=0;i<parts.Length;i++) {
                    bin.Write((byte)(Sizes[i]%256));bin.Write((byte)(Sizes[i]%256));
                    bin.Write((ushort)0);bin.Write((ushort)1);bin.Write((ushort)32);
                    bin.Write(parts[i].Length);
                    if(group) bin.Write((ushort)(i+1));
                    else {bin.Write(offset);offset+=parts[i].Length;}
                }
                if(!group) foreach(var p in parts) bin.Write(p);
                bin.Flush();return mem.ToArray();
            }
        }
        public static byte[] Icon(BitmapSource src) {return IconTable(IconPieces(src),false);}
        static bool SetPlayerIcon(string path,BitmapSource src) {
            var parts=IconPieces(src);var group=IconTable(parts,true);
            IntPtr res=BeginUpdateResource(path,false);
            if(res==IntPtr.Zero) return false;
            bool success=false;
            try {
                for(int i=0;i<parts.Length;i++)
                    if(!UpdateResource(res,(IntPtr)3,(IntPtr)(i+1),0,parts[i],(uint)parts[i].Length)) return false;
                // The C# compiler uses resource 32512 for its default group.
                if(!UpdateResource(res,(IntPtr)14,(IntPtr)32512,0,group,(uint)group.Length)) return false;
                success=true;
            } finally { if(!EndUpdateResource(res,!success)) success=false; }
            return success;
        }
        public static bool Player(Project project,string path) {
            var data=Package.Pack(project);
            var stub=Info.Resource("Player");
            bool custom=false;
            Package.Atomic(path,temp=>{
                File.WriteAllBytes(temp,stub);
                custom=SetPlayerIcon(temp,project.Thumbnail(Act.Idle));
                if(!custom) File.WriteAllBytes(temp,stub);
                using(var file=File.Open(temp,FileMode.Append,FileAccess.Write))
                using(var writer=new BinaryWriter(file)) {
                    writer.Write(data);
                    writer.Write(data.Length);
                    writer.Write(Encoding.ASCII.GetBytes(Package.Tail));
                }
                // Refuse to commit incomplete exports, even when saving over an old build.
                Package.ReadPlayer(temp);
            });
            return custom;
        }
    }
}
