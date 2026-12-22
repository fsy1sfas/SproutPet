using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace SproutPet
{
    // GIF89a with a shared, image-derived palette and a full-frame disposal rule.
    // Encoding full frames keeps the file interoperable with other GIF editors.
    internal static class AnimationFile
    {
        sealed class Bucket
        {
            public List<int> Colors;
            public double Score;
            public int Axis;
            public long Count;
            public Bucket(List<int> values,int[] hist) {
                Colors=values;int rmin=31,gmin=31,bmin=31,rmax=0,gmax=0,bmax=0;
                foreach(int c in values) {
                    Count+=hist[c];int r=c>>10,g=(c>>5)&31,b=c&31;
                    rmin=Math.Min(rmin,r);rmax=Math.Max(rmax,r);gmin=Math.Min(gmin,g);gmax=Math.Max(gmax,g);
                    bmin=Math.Min(bmin,b);bmax=Math.Max(bmax,b);
                }
                int dr=(rmax-rmin)*3,dg=(gmax-gmin)*4,db=(bmax-bmin)*2;
                Axis=dg>=dr && dg>=db?5:dr>=db?10:0;
                Score=values.Count>1?Math.Max(dg,Math.Max(dr,db))*Math.Pow(Count,.4):0;
            }
        }
        static int Index(byte[] px,int offset) {
            return ((px[offset+2]>>3)<<10)|((px[offset+1]>>3)<<5)|(px[offset]>>3);
        }
        static byte[] MakePalette(List<byte[]> frames,byte[] indices) {
            var hist=new int[32768];var r=new long[32768];var g=new long[32768];var b=new long[32768];
            foreach(var pixels in frames) for(int i=0;i<pixels.Length;i+=4) {
                if(pixels[i+3]<112) continue;
                int key=Index(pixels,i);hist[key]++;r[key]+=pixels[i+2];g[key]+=pixels[i+1];b[key]+=pixels[i];
            }
            var entries=Enumerable.Range(0,hist.Length).Where(i=>hist[i]>0).ToList();
            if(entries.Count==0)throw new InvalidDataException("没有可导出的画面。");
            var buckets=new List<Bucket>{new Bucket(entries,hist)};
            while(buckets.Count<255) {
                var c=buckets.OrderByDescending(x=>x.Score).First();
                if(c.Score<.0001)break;
                int axis=c.Axis;
                var sorted=c.Colors.OrderBy(v=>(v>>axis)&31).ToList();
                long sum=0;int cut=0;
                while(cut<sorted.Count-1 && sum*2<c.Count)sum+=hist[sorted[cut++]];
                buckets.Remove(c);buckets.Add(new Bucket(sorted.GetRange(0,cut),hist));
                buckets.Add(new Bucket(sorted.GetRange(cut,sorted.Count-cut),hist));
            }
            var palette=new byte[768];int slot=1;
            foreach(var group in buckets) {
                palette[slot*3]=(byte)(group.Colors.Sum(i=>r[i])/group.Count);
                palette[slot*3+1]=(byte)(group.Colors.Sum(i=>g[i])/group.Count);
                palette[slot*3+2]=(byte)(group.Colors.Sum(i=>b[i])/group.Count);
                slot++;
            }
            foreach(int key in entries) {
                int best=Int32.MaxValue;
                int cr=(int)(r[key]/hist[key]),cg=(int)(g[key]/hist[key]),cb=(int)(b[key]/hist[key]);
                for(int i=1;i<slot;i++) {
                    int dr=cr-palette[i*3],dg=cg-palette[i*3+1],db=cb-palette[i*3+2];
                    int value=dr*dr*3+dg*dg*4+db*db*2;
                    if(value<best){best=value;indices[key]=(byte)i;}
                }
            }
            return palette;
        }
        static void Block(BinaryWriter bin,byte[] pixels,byte[] index) {
            var table=new Dictionary<int,int>(4096);
            int bits=9,next=258,buffer=0,used=0;
            var data=new List<byte>(pixels.Length/12);
            Action<int> write=value=>{
                buffer|=value<<used;used+=bits;
                while(used>=8){data.Add((byte)buffer);buffer>>=8;used-=8;}
            };
            write(256);
            int code=-1;
            for(int i=0;i<pixels.Length;i+=4) {
                int sym=pixels[i+3]<112?0:index[Index(pixels,i)];
                if(code<0){code=sym;continue;}
                int key=(code<<8)|sym;
                int found;
                if(table.TryGetValue(key,out found)){code=found;continue;}
                write(code);
                if(next>=(1<<bits)&&bits<12) bits++;
                if(next<4096)table.Add(key,next++);
                else {write(256);table.Clear();next=258;bits=9;}
                code=sym;
            }
            if(code>=0)write(code);
            if(next>=(1<<bits)&&bits<12)bits++;
            write(257);if(used>0)data.Add((byte)buffer);
            bin.Write((byte)8);var raw=data.ToArray();
            for(int i=0;i<raw.Length;i+=255){
                int n=Math.Min(255,raw.Length-i);bin.Write((byte)n);bin.Write(raw,i,n);
            }
            bin.Write((byte)0);
        }
        public static void Write(string path,int width,int height,List<byte[]> frames,int fps) {
            byte[] indices=new byte[32768],palette=MakePalette(frames,indices);
            Package.Atomic(path,tmp=>{
                using(var output=File.Open(tmp,FileMode.CreateNew,FileAccess.Write))
                using(var writer=new BinaryWriter(output)) {
                    writer.Write(Encoding.ASCII.GetBytes("GIF89a"));writer.Write((ushort)width);writer.Write((ushort)height);
                    writer.Write(new byte[]{0xF7,0,0});writer.Write(palette);
                    writer.Write(new byte[]{0x21,0xFF,0x0B});writer.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                    writer.Write(new byte[]{3,1,0,0,0});
                    for(int i=0;i<frames.Count;i++){
                        int tick=(int)Math.Round((i+1)*100.0/fps)-(int)Math.Round(i*100.0/fps);
                        writer.Write(new byte[]{0x21,0xF9,4,9});writer.Write((ushort)tick);
                        writer.Write(new byte[]{0,0,0x2C,0,0,0,0});writer.Write((ushort)width);writer.Write((ushort)height);
                        writer.Write((byte)0);Block(writer,frames[i],indices);
                    }
                    writer.Write((byte)0x3b);
                }
            });
        }
        public static Task Make(Project p, Act action, string file, BitmapSource scene, bool speech,int seconds,int fps=24) {
            var task=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker=new Thread(()=>{
                try {
                    const int h=360;int w=scene==null?360:540;
                    var stage=new Grid {Width=w,Height=h,ClipToBounds=true};
                    if(scene!=null) stage.Background=new ImageBrush(scene){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Bottom};
                    var actor=new PetView{Studio=true,Edge=scene==null?213:188,GroundFraction=.84,LoopDuration=seconds};
                    stage.Children.Add(actor);actor.Assign(p);actor.Start(action);
                    stage.Measure(new Size(w,h));stage.Arrange(new Rect(0,0,w,h));stage.UpdateLayout();
                    if(speech) actor.SayRandom(action);
                    var frames=new List<byte[]>();
                    for(int i=0;i<seconds*fps;i++) {
                        if(i>0)actor.Advance(1.0/fps);
                        stage.UpdateLayout();
                        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bitmap.Render(stage);
                        frames.Add(Images.Pixels(bitmap));
                    }
                    Write(file,w,h,frames,fps);
                    task.SetResult(true);
                } catch(Exception ex) {task.SetException(ex);}
                finally {System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();}
            });
            worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
            return task.Task;
        }
    }

    public sealed partial class Editor
    {
        internal static BitmapSource SheetImage(Project source) {
            const int cell=384;
            var pictures=new List<BitmapSource>();
            Func<Act,int,BitmapSource> sample=(a,i)=>{
                var clip=source.Source(a);
                return clip.Frames[Math.Min(i,clip.Frames.Length-1)];
            };
            pictures.Add(sample(Act.Idle,0));pictures.Add(sample(Act.Idle,1));pictures.Add(sample(Act.Pat,0));
            for(int i=0;i<3;i++)pictures.Add(sample(Act.Walk,i));
            pictures.Add(sample(Act.Sleep,0));pictures.Add(sample(Act.Lift,0));pictures.Add(sample(Act.Jump,0));
            var drawing=new DrawingVisual();
            using(var dc=drawing.RenderOpen()) {
                for(int i=0;i<pictures.Count;i++) {
                    var image=pictures[i];double ratio=(cell-40)/(double)Math.Max(image.PixelWidth,image.PixelHeight);
                    int width=(int)Math.Round(ratio*image.PixelWidth),height=(int)Math.Round(ratio*image.PixelHeight);
                    dc.DrawImage(image,new Rect(i%3*cell+(cell-width)/2,i/3*cell+cell-height-20,width,height));
                }
            }
            var result=new RenderTargetBitmap(cell*3,cell*3,96,96,PixelFormats.Pbgra32);
            result.Render(drawing);return Images.Raw(result);
        }
        void ExportReference() {
            Window w=null;
            var cover=pet.Thumbnail(Act.Idle);
            var sheet=SheetImage(pet);
            var image=new Image{Source=cover,Stretch=Stretch.Uniform};
            var title=DialogTitle("保存角色素材","用透明 PNG 继续绘制，或把待机图交给常用的生图工具。");
            var box=Tile(image,Checker());
            var choice=Choices(new[]{"待机首帧 · 透明 PNG","九宫格动作示意图 · 透明 PNG","当前动作的第一帧 · 透明 PNG"},0,i=>{});
            choice.SelectionChanged+=(s,e)=>image.Source=choice.SelectedIndex==1?sheet:choice.SelectedIndex==2?pet.Thumbnail((Act)selected):cover;
            var footer=new StackPanel{Margin=Gap(14)};
            footer.Children.Add(Pair(choice,Btn("保存 PNG",()=>SavePng((BitmapSource)image.Source,pet.Config.Name+(choice.SelectedIndex==1?"-九宫格":choice.SelectedIndex==2?"-"+Info.Labels[selected]:"-待机"),w),"download","Primary"),1,0));
            footer.Children.Add(Hint("九宫格只列出代表姿势。要保留所有帧、台词和互动，请保存为工程。"));
            w=Dialog("保存素材",580,620,Rows(title,box,footer));w.ShowDialog();
        }
        async void ShareGif() {
            if(exporting)return;
            var name=Info.Labels[selected];int slot=selected;
            Window w=null;
            var panel=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            Field(panel,"背景",null,0,5);
            var background=Choices(new[]{"透明背景","晴日草地","星夜露台"},sceneIndex==2?0:sceneIndex+1,i=>{});
            panel.Children.Add(background);
            Field(panel,"循环时长",null,12,5);
            var length=Choices(new[]{"2 秒","3 秒","4 秒","5 秒","6 秒"},slot==0?2:1,i=>{});
            panel.Children.Add(length);
            var words=Toggle("带上这个动作的台词",false,x=>{});words.Margin=Gap(10);panel.Children.Add(words);
            var submit=Btn("保存 GIF",()=>w.DialogResult=true,"download","Primary");
            var buttons=Pair(Btn("取消",()=>w.Close()),submit);buttons.Margin=Gap(13);
            w=Dialog("分享动图",460,451,Rows(DialogTitle("导出「"+name+"」动图","生成循环 GIF，方便分享当前动作。"),panel,buttons,24));
            if(w.ShowDialog()!=true)return;
            var save=new SaveFileDialog {Title="保存 GIF 动图",Filter="GIF 动图|*.gif",DefaultExt=".gif",FileName=Info.SafeName(pet.Config.Name)+"-"+name+".gif"};
            if(save.ShowDialog(this)!=true)return;
            int bg=background.SelectedIndex-1;
            if(bg>=0 && scenes[bg]==null)scenes[bg]=Images.Decode(Info.Resource(bg==0?"day.png":"night.png"));
            exporting=true;B("Export").IsEnabled=B("Gif").IsEnabled=false;Toast("正在渲染动图…",25);
            var copy=pet.Copy();copy.Config.Chat=words.IsChecked==true;
            try {
                await AnimationFile.Make(copy,(Act)slot,save.FileName,bg<0?null:scenes[bg],copy.Config.Chat,length.SelectedIndex+2);
                Toast("已保存动图 "+Path.GetFileName(save.FileName));
            } catch(Exception e) {Error(e,"动图导出失败。");}
            finally{exporting=false;B("Export").IsEnabled=B("Gif").IsEnabled=true;}
        }
    }
}
