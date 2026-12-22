using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("芽伴 · 桌宠工坊")]
[assembly: AssemblyProduct("SproutPet")]
[assembly: AssemblyCompany("SproutPet contributors")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace SproutPet
{
    public enum Act { Idle, Walk, Pat, Lift, Jump, Sleep, Peek, Surprise }

    public static class Info
    {
        public static readonly string[] Labels = { "待机", "散步", "摸头", "拎起", "跳跃", "睡觉", "探头", "惊讶" };
        public static readonly string[] Triggers = { "单击", "双击", "鼠标悬停", "放下时", "连续点三下", "长时间安静" };
        public static readonly string[] Effects = { "轻轻呼吸", "小步摇摆", "蹭一蹭", "晃悠悠", "弹跳", "打瞌睡", "探探头", "吓一跳", "只播放画面" };
        public static readonly string[] Particles = { "无", "爱心", "星星", "呼噜", "惊叹号", "音符" };
        public static readonly int[] DefaultParticles = { 0,0,1,0,2,3,0,4 };
        public static readonly Act[] Actions = (Act[])Enum.GetValues(typeof(Act));
        public static int Clamp(int n, int min, int max) { return Math.Max(min,Math.Min(max,n)); }
        public static double Clamp(double n, double min, double max) { return Math.Max(min,Math.Min(max,n)); }
        public static string Clean(string s, string fallback, int max) {
            if (String.IsNullOrWhiteSpace(s)) return fallback;
            s = s.Trim();
            return s.Length > max ? s.Substring(0,max) : s;
        }
        public static byte[] Resource(string name) {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var mem = new MemoryStream()) {
                if (input == null) throw new FileNotFoundException("缺少安装资源 " + name);
                input.CopyTo(mem); return mem.ToArray();
            }
        }
        public static string SafeName(string s) {
            string n = Clean(s, "我的桌宠", 32);
            foreach(char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            n = n.TrimEnd('.',' ');
            if (n.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(n,@"^(con|nul|prn|aux|com[0-9]|lpt[0-9])(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                n = "桌宠_" + n;
            return n;
        }
        public static T Frozen<T>(T freezable) where T : Freezable {
            if (!freezable.IsFrozen) freezable.Freeze();
            return freezable;
        }
    }

    // Images are immutable, so the editor can share them between undo snapshots.
    public sealed class Clip
    {
        public BitmapSource[] Frames = new BitmapSource[0];
        public int[] Times = new int[0];
        public int Fps = 8;
        public int Motion;
        public int Particle;
        public string Lines = "";
        public Clip Copy() { return (Clip)MemberwiseClone(); }
        public bool Own { get { return Frames.Length > 0; } }
        public void Replace(BitmapSource[] frames, int[] times = null) {
            Frames = frames ?? new BitmapSource[0];
            Times = times ?? new int[0];
        }
        public BitmapSource Frame(double elapsed) {
            if (Frames.Length <= 1) return Frames[0];
            if (Times.Length == Frames.Length) {
                int ms = (int)(elapsed * 1000 % Times.Sum());
                for (int i=0; i<Times.Length; i++) if ((ms-=Times[i]) < 0) return Frames[i];
            }
            return Frames[(int)(elapsed * Fps % Frames.Length)];
        }
    }

    public sealed class Spot
    {
        public string Label {get;set;} = "彩蛋";
        public double X {get;set;} = .5;
        public double Y {get;set;} = .5;
        public double Radius {get;set;} = .12;
        public int Action {get;set;} = (int)Act.Jump;
        public string Line {get;set;} = "你发现我啦！";
        public Spot Copy(){return (Spot)MemberwiseClone();}
        public void Validate() {
            Label=Info.Clean(Label,"彩蛋",12);
            Line=Info.Clean(Line,"",100);
            X=Double.IsNaN(X)?.5:Info.Clamp(X,0,1);
            Y=Double.IsNaN(Y)?.5:Info.Clamp(Y,0,1);
            Radius=Double.IsNaN(Radius)?.12:Info.Clamp(Radius,.035,.4);
            Action=Info.Clamp(Action,0,7);
        }
    }
    public sealed class PetConfig
    {
        public int Version { get; set; } = 1;
        public string Name { get; set; } = "芽芽";
        public int Size { get; set; } = 164;
        public int Speed { get; set; } = 68;
        public int RestAfter { get; set; } = 90;
        public bool Roam { get; set; }
        public bool Pinned {get;set;} = true;
        public void SetPinned(bool value) {
            Pinned=value;
            if(value){Roam=Follow=Gravity=false;}
            else if(!Roam && !Follow && !Gravity)Roam=true;
        }
        public bool Follow { get; set; }
        public bool Rest { get; set; } = true;
        public bool Gravity { get; set; }
        public bool Chat { get; set; } = true;
        public bool OnTop { get; set; } = true;
        public bool Mirror { get; set; }
        public bool Shadow { get; set; } = true;
        public bool PixelArt { get; set; }
        public int IdleTalkSeconds { get; set; } = 0;
        public Spot[] Spots {get;set;} = new Spot[0];
        public int Style { get; set; }
        public int[] Bindings { get; set; } = {2,4,6,7,7,5};
        public string Greeting { get; set; } = "嗨，我是{name}！";
        public string SnackLine { get; set; } = "好香！还有吗？";
        public PetConfig Copy() {
            var t=(PetConfig)MemberwiseClone(); t.Bindings = (int[])Bindings.Clone(); t.Spots=Spots.Select(s=>s.Copy()).ToArray();return t;
        }
        public void Validate() {
            if (Version != 1) throw new InvalidDataException("这个工程的版本不受支持，请更新芽伴。");
            if(Pinned) SetPinned(true);
            Spots=(Spots??new Spot[0]).Where(s=>s!=null).Take(6).ToArray();
            foreach(var spot in Spots)spot.Validate();
            Name=Info.Clean(Name,"小伙伴",20);
            Greeting=Info.Clean(Greeting,"",160);
            SnackLine=Info.Clean(SnackLine,"",100);
            Size=Info.Clamp(Size,64,360); Speed=Info.Clamp(Speed,15,180);
            RestAfter=Info.Clamp(RestAfter,10,600); IdleTalkSeconds=Info.Clamp(IdleTalkSeconds,0,600);
            if (IdleTalkSeconds!=0 && IdleTalkSeconds<15) IdleTalkSeconds=15;
            if (Bindings==null || Bindings.Length!=6) Bindings=new PetConfig().Bindings;
            for(int i=0;i<Bindings.Length;i++) if (Bindings[i] < -1 || Bindings[i]>=Info.Actions.Length) Bindings[i]=-1;
        }
    }

    public sealed class Project
    {
        public PetConfig Config = new PetConfig();
        public Clip[] Clips = new Clip[Info.Actions.Length];
        public Project() {
            string[] lines = {
                "今天也一起加油吧。\n在忙什么呢？\n我在这儿陪你。",
                "出去转一圈。", "再摸一下嘛！\n嘿嘿，喜欢。", "轻一点呀～",
                "接住我！\n好耶！", "晚安，做个好梦。", "在看我吗？", "哇！\n吓了我一跳。"
            };
            for(int i=0;i<Clips.Length;i++)
                Clips[i]=new Clip { Motion=i, Particle=Info.DefaultParticles[i], Lines=lines[i] };
        }
        public Clip At(Act a) { return Clips[(int)a]; }
        public Clip Source(Act a) { return At(a).Own ? At(a) : Clips[0]; }
        public BitmapSource Thumbnail(Act a) { return Source(a).Frames[0]; }
        public Project Copy() {
            return new Project { Config = Config.Copy(), Clips=Clips.Select(c=>c.Copy()).ToArray() };
        }
        public long Pixels { get { return Clips.SelectMany(x=>x.Frames).Distinct().Sum(x=>(long)x.PixelWidth*x.PixelHeight); } }
        public void Check() {
            if (!Clips[0].Own) throw new InvalidDataException("请先选择一张待机图片。");
            if (Clips.Any(x=>x.Frames.Length>120) || Clips.Sum(x=>x.Frames.Length)>420 || Pixels>40000000)
                throw new InvalidDataException("动作素材太多。请减少帧数或缩小图片后重试。");
        }
    }

    public static class Images
    {
        public static BitmapSource Decode(byte[] bytes, int maxSide = 8192) {
            using(var mem=new MemoryStream(bytes,false)) {
                var decoder = BitmapDecoder.Create(mem,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
                var source = decoder.Frames[0];
                Guard(source.PixelWidth,source.PixelHeight,maxSide);
                return Raw(source);
            }
        }
        public static void Guard(int width, int height, int limit=8192) {
            if (width<1 || height<1 || width>limit || height>limit || ((long)width*height)>32000000L)
                throw new InvalidDataException("图片尺寸超出限制，请先缩小图片。");
        }
        public static byte[] Pixels(BitmapSource src) {
            var s=src.Format==PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
            int stride=s.PixelWidth*4; byte[] pixels = new byte[stride*s.PixelHeight];
            s.CopyPixels(pixels,stride,0); return pixels;
        }
        public static BitmapSource FromPixels(int w,int h,byte[] pixels) {
            return Info.Frozen(BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,4*w));
        }
        public static BitmapSource Raw(BitmapSource src) {
            return FromPixels(src.PixelWidth,src.PixelHeight,Pixels(src));
        }
        public static BitmapSource Fit(BitmapSource src,int edge) {
            double scale = edge / (double)Math.Max(src.PixelWidth,src.PixelHeight);
            return scale>=1 ? src : Raw(new TransformedBitmap(src,new ScaleTransform(scale,scale)));
        }
        public static byte[] Encode(BitmapSource src) {
            using(var mem = new MemoryStream()) {
                var png = new PngBitmapEncoder();
                // Discard hidden RGB and source metadata when a cutout is shared.
                if(src.Format==PixelFormats.Bgra32) {
                    var px=Pixels(src);
                    for(int i=0;i<px.Length;i+=4)if(px[i+3]==0)px[i]=px[i+1]=px[i+2]=0;
                    src=FromPixels(src.PixelWidth,src.PixelHeight,px);
                }
                png.Frames.Add(BitmapFrame.Create(src));png.Save(mem);return mem.ToArray();
            }
        }
    }

    // A .sprout file is data only. Only fixed, indexed PNG names are read, never extracted.
    // The standalone viewer carries the exact same archive after its executable image.
    public static class Package
    {
        public const int MaxBytes = 100 * 1024 * 1024;
        public const string Tail = "SPROUTPET01!";
        public sealed class ClipData {
            public int[] Images {get;set;}
            public int[] Times {get;set;}
            public int Fps {get;set;}
            public int Motion {get;set;}
            public int Particle {get;set;}
            public string Lines {get;set;}
        }
        public sealed class Manifest {
            public PetConfig Pet {get;set;}
            public ClipData[] Actions {get;set;}
        }
        static void Entry(ZipArchive zip,string path,byte[] bytes) {
            var e=zip.CreateEntry(path,CompressionLevel.NoCompression);
            e.LastWriteTime=new DateTimeOffset(2025,1,1,0,0,0,TimeSpan.Zero);
            using (var s=e.Open()) s.Write(bytes,0,bytes.Length);
        }
        static byte[] ReadEntry(ZipArchive zip,string path,int limit) {
            var item=zip.GetEntry(path);
            if (item==null || item.Length>limit) throw new InvalidDataException("缺少文件或文件过大：" + path);
            using (var s=item.Open())
            using (var bin=new BinaryReader(s)) {
                byte[] bytes = bin.ReadBytes((int)item.Length);
                if (bytes.Length != item.Length || s.ReadByte()!=-1) throw new InvalidDataException("工程数据不完整。");
                return bytes;
            }
        }
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength=160000, RecursionLimit=12 }; }
        public static byte[] Pack(Project p) {
            p.Check();
            var unique = p.Clips.SelectMany(c=>c.Frames).Distinct().ToList();
            var manifest = new Manifest { Pet=p.Config, Actions=p.Clips.Select(c=> new ClipData {
                Images=c.Frames.Select(f=>unique.IndexOf(f)).ToArray(),
                Times=c.Times,Fps=c.Fps,Motion=c.Motion,Particle=c.Particle,Lines=c.Lines
            }).ToArray() };
            using (var mem=new MemoryStream()) {
                using (var zip = new ZipArchive(mem,ZipArchiveMode.Create,true)) {
                    Entry(zip,"pet.json",Encoding.UTF8.GetBytes(Json().Serialize(manifest)));
                    for(int i=0; i<unique.Count; i++) {
                        Entry(zip,"pictures/"+i+".png",Images.Encode(unique[i]));
                        if (mem.Length>MaxBytes-100000) throw new InvalidDataException("工程需小于 100 MB。请减少动作帧。");
                    }
                }
                return mem.ToArray();
            }
        }
        public static Project Unpack(byte[] bytes) {
            if (bytes.Length>MaxBytes || bytes.Length<16) throw new InvalidDataException("工程大小不符合要求。");
            using(var mem=new MemoryStream(bytes,false))
            using(var zip=new ZipArchive(mem,ZipArchiveMode.Read)) {
                if (zip.Entries.Count>425) throw new InvalidDataException("文件数过多。");
                var data=Json().Deserialize<Manifest>(Encoding.UTF8.GetString(ReadEntry(zip,"pet.json",160000)));
                if (data==null || data.Pet==null || data.Actions==null || data.Actions.Length!=Info.Labels.Length)
                    throw new InvalidDataException("无法识别桌宠工程。");
                data.Pet.Validate();
                var p=new Project{ Config=data.Pet };
                var images=new Dictionary<int,BitmapSource>(); long pixels=0;
                for(int i=0;i<p.Clips.Length;i++) {
                    var c=data.Actions[i];
                    if (c==null || c.Images==null || c.Images.Length>120) throw new InvalidDataException("动作数据无效。");
                    var frames=new List<BitmapSource>();
                    foreach(int id in c.Images) {
                        if(id<0 || id>=420) throw new InvalidDataException("无效的图片编号。");
                        if(!images.ContainsKey(id)) {
                            var raw=ReadEntry(zip,"pictures/"+id+".png",8*1024*1024);
                            if(raw.Length<24 || raw[0]!=137 || raw[1]!=80 || raw[2]!=78 || raw[3]!=71) throw new InvalidDataException("图片格式错误。");
                            var frame=Images.Decode(raw,1280);
                            pixels+=(long)frame.PixelWidth*frame.PixelHeight;
                            if(pixels>40000000) throw new InvalidDataException("素材像素总数超限。");
                            images[id]=frame;
                        }
                        frames.Add(images[id]);
                    }
                    p.Clips[i]=new Clip { Frames=frames.ToArray(), Times=(c.Times!=null && c.Times.Length==frames.Count)
                        ? c.Times.Select(t=>Info.Clamp(t,20,30000)).ToArray() : new int[0],
                        Fps=Info.Clamp(c.Fps,1,30), Motion=Info.Clamp(c.Motion,0,8), Particle=Info.Clamp(c.Particle,0,5),
                        Lines=Info.Clean(c.Lines,"",1024) };
                }
                p.Check(); return p;
            }
        }
        public static Project Load(string path) {
            if (new FileInfo(path).Length>MaxBytes) throw new InvalidDataException("工程太大。");
            return Unpack(File.ReadAllBytes(path));
        }
        public static Project ReadPlayer(string path) {
            using(var stream=File.OpenRead(path))
            using(var data=new BinaryReader(stream)) {
                stream.Seek(-Tail.Length-4,SeekOrigin.End);
                int len=data.ReadInt32();
                if (Encoding.ASCII.GetString(data.ReadBytes(Tail.Length))!=Tail || len<=0 || len>MaxBytes || stream.Length<len+Tail.Length+4)
                    throw new InvalidDataException("未找到桌宠资料，请从芽伴工坊重新导出。");
                stream.Seek(-Tail.Length-4-len,SeekOrigin.End);
                return Unpack(data.ReadBytes(len));
            }
        }
        public static void Atomic(string path,Action<string> write) {
            string full=Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            string temp=Path.Combine(Path.GetDirectoryName(full),".sprout-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                write(temp);
                if(File.Exists(full)) File.Replace(temp,full,null); else File.Move(temp,full);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        public static void Save(Project p,string path) {
            var bytes=Pack(p); Atomic(path,t=>File.WriteAllBytes(t,bytes));
        }
    }
}
