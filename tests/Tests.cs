using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Path=System.IO.Path;

namespace SproutPet
{
    public static class Tests
    {
        public static int Count;
        public static void Check(bool ok,string name) {
            if(!ok)throw new Exception("FAIL: "+name);
            Count++;Console.WriteLine("ok "+name);
        }
        public static void Reject(Action test,string name) {
            try{test();}catch(Exception){Check(true,name);return;}Check(false,name);
        }
        public static void Frame(FrameworkElement el,string name) {
            el.UpdateLayout();
            int w=(int)Math.Ceiling(el.ActualWidth),h=(int)Math.Ceiling(el.ActualHeight);
            var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);target.Render(el);
            File.WriteAllBytes(Path.Combine("bin","captures",name+".png"),Images.Encode(target));
        }
        public static void Pump(int delay=42) {
            var frame=new DispatcherFrame();var timer=new DispatcherTimer(DispatcherPriority.ApplicationIdle);
            timer.Interval=TimeSpan.FromMilliseconds(delay);
            timer.Tick+=(s,e)=>{ timer.Stop();frame.Continue=false; };
            timer.Start();Dispatcher.PushFrame(frame);
        }
        public static IEnumerable<T> Tree<T>(DependencyObject obj) where T:DependencyObject {
            if(obj is T)yield return (T)obj;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)
                foreach(var el in Tree<T>(VisualTreeHelper.GetChild(obj,i)))yield return el;
        }
        public static void Click(ButtonBase b) {
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        public static void Modal(Window owner,Action run,string name,int delay=150,Action<Window> onShown=null) {
            bool handled=false;Exception error=null;
            var timer=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromMilliseconds(delay)};
            timer.Tick+=(s,e)=>{
                timer.Stop();
                var child=owner.OwnedWindows.Cast<Window>().LastOrDefault(x=>x.IsVisible);
                if(child==null)return;
                try{
                    var body=(FrameworkElement)VisualTreeHelper.GetChild(child,0);
                    Frame(body,name);handled=true;
                    if(onShown!=null)onShown(child);
                } catch(Exception ex){error=ex;}
                finally { if(child.IsVisible) child.Close(); }
            };
            timer.Start();run();timer.Stop();if(error!=null)throw error;Check(handled,name+" dialog loads");
        }
        [STAThread] public static int Main() {
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                Directory.CreateDirectory("bin/captures");
                Directory.CreateDirectory("bin/test");
                var ui=new Editor { ShowInTaskbar=false,ShowActivated=false,Top=-6000,Left=-6000,WindowStartupLocation=WindowStartupLocation.Manual };
                ui.Show();Pump(160);
                ui.Exercise();
                ui.Close();Pump();
                Data();
                Network().GetAwaiter().GetResult();
                app.Shutdown();Console.WriteLine("PASS "+Count);
                return 0;
            } catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
        public static void Data() {
            var a=Samples.Make(0);
            a.Config.Greeting="工程 \"测试\" {name} 🌱";a.At(Act.Walk).Lines="第一行\n第二行";
            a.Config.Bindings[0]=(int)Act.Sleep;
            string path="bin/test/分享样例.sprout";
            Package.Save(a,path);var b=Package.Load(path);
            Check(b.Config.Greeting==a.Config.Greeting && b.At(Act.Walk).Lines==a.At(Act.Walk).Lines,"UTF-8 round-trip");
            Check(b.Config.Bindings[0]==5 && b.At(Act.Idle).Times[1]==125,"binding and timing round-trip");
            Check(b.At(Act.Idle).Frame(2.95)==b.At(Act.Idle).Frames[1],"blink duration");
            Check(b.At(Act.Idle).Frame(0)==b.At(Act.Idle).Frame(7.76),"timed loop");
            Check(b.At(Act.Walk).Frames.Length>=4 && b.At(Act.Walk).Frame(1.1/b.At(Act.Walk).Fps)==b.At(Act.Walk).Frames[1],"fps loop");
            var cloned=b.Copy();cloned.Config.Bindings[0]=-1;cloned.At(Act.Walk).Replace(null);
            Check(b.Config.Bindings[0]==5 && b.At(Act.Walk).Own,"independent snapshot");
            Check(cloned.Source(Act.Walk)==cloned.At(Act.Idle),"single-photo fallback");
            Package.Save(cloned,path);Check(!Package.Load(path).At(Act.Walk).Own,"atomic overwrite");
            Reject(()=>Package.Atomic(path,x=>{File.WriteAllText(x,"broken");throw new IOException();}),"simulate interrupted write");
            Check(Package.Load(path).Config.Greeting==a.Config.Greeting,"prior project preserved after interruption");
            Reject(()=>Package.Unpack(new byte[131]),"reject invalid archive");
            Reject(()=>Package.Unpack(Package.Pack(a).Take(100).ToArray()),"reject truncated archive");
            Reject(()=>Package.ReadPlayer(path),"reject unmarked player");
            Reject(()=>Artwork.Grid(a.Thumbnail(Act.Idle),0,2,true),"invalid grid");
            var pixels=new byte[4*32*32]; for(int i=0;i<32*32;i++) {
                int x=i%32,y=i/32;byte v=(byte)((x>=8 && x<=23 && y>=8 && y<=23 && (x!=14||y!=14))?45:254);
                pixels[i*4]=pixels[i*4+1]=pixels[i*4+2]=v;pixels[i*4+3]=255;
            }
            var test=Images.FromPixels(32,32,pixels);
            var cut=Cutout.Flood(test,28);
            Check(Images.Pixels(cut)[3]==0 && Images.Pixels(cut)[(14*32+14)*4+3]==255,"edge-only background fill");
            Check(Images.Pixels(Cutout.Flood(cut,28,14,14))[(14*32+14)*4+3]==0,"manual fill a hole");
            Check(Artwork.Trim(cut).PixelWidth==18,"alpha crop");
            var opaqueHidden=Images.Pixels(Images.Decode(Images.Encode(cut)));
            Check(opaqueHidden.Take(4).All(component=>component==0),"strip transparent RGB on export");
            Reject(()=>Artwork.Trim(Images.FromPixels(4,4,new byte[64])),"empty mask rejected");
            var photo=Artwork.Load("tests/corgi.png").Frames[0];
            var dog=Task.Run(()=>Cutout.Subject(photo)).GetAwaiter().GetResult();
            byte[] dp=Images.Pixels(dog);
            Check(dp[3]<10 && dp[4*(512*dog.PixelWidth+512)+3]>238,"WinML local photo inference");
            File.WriteAllBytes("bin/captures/dog.png",Images.Encode(Artwork.Trim(dog)));
            var seq=new GifBitmapEncoder();seq.Frames.Add(BitmapFrame.Create(test));seq.Frames.Add(BitmapFrame.Create(cut));
            using(var stream=File.Create("bin/test/两帧.gif"))seq.Save(stream);
            var gif=Artwork.Load("bin/test/两帧.gif");
            Check(gif.Frames.Length==2 && gif.Durations.Length==2,"GIF decode and timing");
            var jpg=new JpegBitmapEncoder();jpg.Frames.Add(BitmapFrame.Create(photo));
            using(var s=File.Create("bin/test/1.jpg"))jpg.Save(s);
            Check(Artwork.Load("bin/test/1.jpg").Frames[0].PixelWidth==1024,"JPEG load");
            File.WriteAllBytes("bin/test/walk10.png",Images.Encode(cut));File.WriteAllBytes("bin/test/walk2.png",Images.Encode(test));
            var many=Artwork.Many(new[]{"bin/test/walk10.png","bin/test/walk2.png"});
            Check(!Artwork.Transparent(many.Frames[0]) && Artwork.Transparent(many.Frames[1]),"numeric sequence order");
            Check(Info.SafeName("CON")!="CON" && !Info.SafeName("a/b:c?").Contains("/"),"valid filenames");
        }
        sealed class Mock:HttpMessageHandler
        {
            public int Counter;
            public bool Wan;
            public byte[] Pixels;
            public bool Refused;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel) {
                Counter++;
                if(Refused)return new HttpResponseMessage(HttpStatusCode.Unauthorized){Content=new StringContent("not reflected")};
                if(req.Method==HttpMethod.Get) {
                    Check(req.Headers.Authorization==null && req.RequestUri.Host=="result.example.aliyuncs.com","image fetch has no bearer key");
                    return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Pixels)};
                }
                Check(req.Headers.Authorization.Scheme=="Bearer" && req.Headers.Authorization.Parameter=="unit-test-only","authorization scoped to generation");
                var text=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                Check(text.Contains("unit prompt")&&!text.Contains("unit-test-only"),"prompt and no embedded credential");
                if(Wan)Check(text.Contains("data:image/png;base64,") && text.Contains("\"n\":1"),"Wan single reference request");
                else Check(text.Contains("pet.png") && text.Contains("image/png"),"multipart edit request");
                string content=Wan?"{\"output\":{\"choices\":[{\"message\":{\"content\":[{\"image\":\"https://result.example.aliyuncs.com/test.png\"}]}}]}}":
                    "{\"data\":[{\"b64_json\":\""+Convert.ToBase64String(Pixels)+"\"}]}";
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(content)};
            }
        }
        static async Task Network() {
            Reject(()=>ImageApi.Endpoint(2,"http://example.com",false),"no insecure endpoint");
            Reject(()=>ImageApi.Endpoint(2,"https://name:token@example.com/v1",false),"no embedded URL credentials");
            Reject(()=>ImageApi.Endpoint(0,"/../",false),"invalid Workspace ID");
            Check(ImageApi.Endpoint(1,"",true).AbsolutePath=="/v1/images/generations","OpenAI text endpoint");
            var sample=Samples.Make(0).Thumbnail(Act.Idle);var bytes=ImageApi.OpaqueReference(sample);
            Check(!Artwork.Transparent(Images.Decode(bytes)),"opaque Wan reference image");
            for(int i=0;i<2;i++) {
                var mock=new Mock{Wan=i==0,Pixels=bytes};
                using(var client=new HttpClient(mock))
                using(var req=ImageApi.Request(i,ImageApi.Endpoint(i,"",false),"test-model","unit-test-only","unit prompt",bytes)) {
                    var response=await ImageApi.Send(client,i,req,CancellationToken.None).ConfigureAwait(false);
                    Check(response.SequenceEqual(bytes) && mock.Counter==(i==0?2:1),"mock response "+i);
                }
            }
            using(var client=new HttpClient(new Mock{Refused=true}))
            using(var req=ImageApi.Request(1,ImageApi.Endpoint(1,"",false),"test-model","unit-test-only","unit prompt",bytes)) {
                try{await ImageApi.Send(client,1,req,CancellationToken.None).ConfigureAwait(false);Check(false,"unexpected HTTP success");}
                catch(InvalidDataException ex){Check(!ex.Message.Contains("not reflected") && ex.Message.Contains("401"),"no server error data or secrets shown");}
            }
        }
    }
    public sealed partial class Editor
    {
        internal void Exercise() {
            Tests.Check(IsLoaded && actor.ActualHeight>0,"editor opens");
            Tests.Check(Encoding.UTF8.GetString(Info.Resource("License")).Contains("MIT License"),"embedded MIT notice");
            Tests.Frame(root,"main");
            Tests.Click(B("Treat"));actor.Advance(.67);Tests.Pump();
            Tests.Check(actor.Current==Act.Pat && actor.Speaking,"editor cookie interaction");
            Tests.Frame(root,"snack");SelectAction(0,false,false);Tests.Pump();
            Tests.Modal(this,EditSpots,"spots");
            Tests.Modal(this,ExportReference,"exportpng");
            var sheetImage=SheetImage(pet);
            Tests.Check(sheetImage.PixelWidth==1152 && sheetImage.PixelHeight==1152 && Artwork.Transparent(sheetImage),"transparent reference sheet");
            var nine=Artwork.Grid(sheetImage,3,3,true);
            var sheetPet=new Project();Samples.ApplyNine(sheetPet,nine);
            Tests.Check(nine.Length==9 && sheetPet.At(Act.Walk).Frames.Length==4 && sheetPet.At(Act.Sleep).Own,"reference sheet reimport");
            File.WriteAllBytes("bin/test/9-grid.png",Images.Encode(sheetImage));
            var touch=pet.Config.Spots.First();
            var point=actor.TestPointAt(touch.X,touch.Y);
            Tests.Check(actor.SpotAt(point)==touch,"spot maps through preview");
            pet.Config.Mirror=true;actor.InvalidateVisual();Tests.Pump();
            var p2=actor.TestPointAt(touch.X,touch.Y);
            Tests.Check(point.X!=p2.X && actor.SpotAt(p2)==touch,"mirrored click maps to same landmark");
            pet.Config.Mirror=false;actor.InvalidateVisual();
            var isolated=pet.Copy();isolated.Config.Spots[0].Line="changed";
            Tests.Check(touch.Line!="changed" && Package.Unpack(Package.Pack(pet)).Config.Spots[0].Line==touch.Line,"hotspots persist independently");
            var runtime=new DesktopPet(pet) {Opacity=0};
            runtime.Show();Tests.Pump(95);
            runtime.ExerciseDesktop();
            runtime.Close();Tests.Pump(50);
            for(int i=1;i<4;i++) {
                OpenTab(i);Tests.Pump();Tests.Frame(root,"page"+i);
                Tests.Check(((FrameworkElement)F<Grid>("Pages").Children[i]).IsVisible,"tab "+i);
            }
            F<ScrollViewer>("SettingsScroll").ScrollToBottom();Tests.Pump();Tests.Frame(root,"api");
            OpenTab(0);
            for(int i=0;i<3;i++) {
                UseSample(i);SetScene(i);
                F<Border>("Toast").Visibility=Visibility.Collapsed;
                SelectAction(i==1?2:i==2?4:0,i!=0,true);actor.Advance(.44);
                Tests.Pump(30);Tests.Frame(root,"sample"+i);
                var copy=pet.Copy();var exe="bin/test/pet"+i+".exe";
                bool icon=Task.Run(()=>Export.Player(copy,exe)).GetAwaiter().GetResult();
                Tests.Check(icon && Package.ReadPlayer(exe).Config.Name==pet.Config.Name,"worker export with icon "+i);
                Tests.Check(new FileInfo(exe).Length<4000000,"compact standalone "+i);
                Tests.Check(pet.Clips.All(c=>c.Frames.Distinct().Count()>=2),"each action has multiple distinct poses "+i);
                Package.Save(pet,"bin/test/pet"+i+".sprout");
            }
            SetProject(Samples.Make(0),null,0);SetScene(0);
            nameField.Text="小青团";size.Value=228;Tests.Check(pet.Config.Name=="小青团" && pet.Config.Size==228 && Dirty,"edit name and size");
            History(false);Tests.Check(pet.Config.Size==164,"undo size");
            History(true);Tests.Check(pet.Config.Size==228,"redo size");
            OpenTab(2);behaviorPreset.SelectedIndex=2;Tests.Check(pet.Config.Follow,"follow preset");
            triggers[1].SelectedIndex=(int)Act.Sleep+1;PreviewTrigger(1);Tests.Check(actor.Current==Act.Sleep,"custom trigger");
            OpenTab(1);SelectAction((int)Act.Walk,false,true);
            rate.Value=12;motionEffect.SelectedIndex=8;particle.SelectedIndex=2;
            Tests.Check(pet.At(Act.Walk).Motion==8 && pet.At(Act.Walk).Fps==12 && pet.At(Act.Walk).Particle==2,"motion settings");
            Tests.Modal(this,EditFrames,"frames");
            Tests.Modal(this,()=>Sheet(Images.Decode(Info.Resource("bunny.png")),true),"sheet");
            Tests.Modal(this,()=>MatteSequence((int)Act.Walk),"sequence");
            Tests.Modal(this,Help,"help");
            Tests.Modal(this,()=>ExportComplete("bin/test/pet0.exe",true),"completed");
            var photo=Artwork.Load("tests/corgi.png").Frames[0];
            BitmapSource cut=null;
            Tests.Modal(this,()=>cut=MatteDialog(photo,true),"matte",1500,w=>{
                var accept=Tests.Tree<Button>(w).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="应用抠图");
                Tests.Check(accept.IsEnabled,"smart cutout finished");Tests.Click(accept);
            });
            Tests.Check(cut!=null && Artwork.Transparent(cut),"accept local cutout");
            OpenTab(0);ApplyFrames(new Frameset(new[]{cut}),false,"豆包");
            Tests.Check(pet.Clips.Count(c=>c.Own)==1 && pet.Config.Name=="豆包","photo replaces sample and removes sample actions");
            Tests.Check(pet.Config.Spots.Length==0,"no sample hit regions retained on import");
            F<Border>("Toast").Visibility=Visibility.Collapsed;Tests.Pump();Tests.Frame(root,"dogEditor");
            OpenTab(3);aiKey.Password="dummy-sentinel-271828";aiProvider.SelectedIndex=1;
            Tests.Check(aiKey.Password=="","switch provider clears secret");
            aiKey.Password="dummy-sentinel-271828";aiExtra.Text="test-gen-prompt-only";
            var data=Package.Pack(pet);string encoded=Encoding.UTF8.GetString(data);
            Tests.Check(!encoded.Contains("dummy-sentinel-271828") && !encoded.Contains("test-gen-prompt-only"),"project excludes secrets and prompts");
            aiKey.Clear();aiExtra.Clear();
            OpenTab(0);
            Width=935;Height=634;Tests.Pump(140);Tests.Frame(root,"small");
            Tests.Check(B("Launch").IsVisible && B("Export").IsVisible && actor.ActualHeight>275,"small layout");
            if (Environment.GetEnvironmentVariable("SPROUT_FULL")=="1") {
                var pet1=Samples.Make(0);
                AnimationFile.Make(pet1,Act.Walk,"bin/test/walk.gif",scenes[0],false,3).GetAwaiter().GetResult();
                AnimationFile.Make(pet1,Act.Pat,"bin/test/pat.gif",null,false,3).GetAwaiter().GetResult();
                AnimationFile.Make(Samples.Make(1),Act.Jump,"bin/test/berry.gif",scenes[1],false,3).GetAwaiter().GetResult();
                var animation=Artwork.Load("bin/test/pat.gif");
                Tests.Check(animation.Frames.Length==72 && animation.Durations.Sum()==3000,"exported GIF frame duration");
                Tests.Check(Artwork.Transparent(animation.Frames[0]),"exported GIF transparency");
                Tests.Check(!Images.Pixels(animation.Frames[0]).SequenceEqual(Images.Pixels(animation.Frames[7])),"exported GIF motion");
            }
            saved=identifier;
        }
    }
}

namespace SproutPet
{
    public sealed partial class DesktopPet
    {
        internal void ExerciseDesktop() {
            Tests.Check(IsVisible && Width>=config.Size && view.SpriteBounds.Width>32 && tray.Visible,"desktop view and tray");
            Tests.Check(Math.Abs(Top+Height-Area().Bottom)<1.5,"safe taskbar placement");
            Tests.Frame(view,"desktop");
            var sample=project.Copy();sample.Config.Name="同步测试";sample.Config.Size=228;sample.Config.Roam=false;
            Sync(sample);Tests.Pump();Tests.Check(Title.Contains("同步测试") && view.Edge==228 && view.Pet.Config.Size==228,"live editor changes");
            ChangeSize(600);Tests.Check(config.Size==360 && Top+Height<=Area().Bottom+.5,"wheel maximum");
            ChangeSize(1);Tests.Check(config.Size==64,"wheel minimum");
            ChangeSize(172);
            SetPass(true);Tests.Check((GetStyle(handle,ExtendedStyle)&MouseThrough)!=0,"click through enabled");
            SetPass(false);Tests.Check((GetStyle(handle,ExtendedStyle)&MouseThrough)==0,"tray click through recovery");
            Treat();Tests.Check(view.Current==Act.Pat && view.Speaking && holdUntil>now+2,"desktop cookie interaction");
            SetPause(true);Tests.Check(!timer.IsEnabled,"true pause");
            SetPause(false);Tests.Check(timer.IsEnabled,"resume");
            Wake();Trigger(0,1.0);Tests.Check(view.Current==Act.Pat && view.Speaking,"single tap with speech");
            Trigger(1,1.0);Tests.Check(view.Current==Act.Jump,"double tap");
            Trigger(4,1.0);Tests.Check(view.Current==Act.Surprise,"triple tap");
            Wake();quietSince=now-config.RestAfter-1;previous-=.0167;Tick(this,EventArgs.Empty);Tests.Check(view.Current==Act.Sleep && sleeping,"sleep after idle");
            Wake();Tests.Check(!sleeping,"wake after interaction");
            Tests.Check(config.Pinned && !config.Roam && !config.Follow && !config.Gravity,"fixed mode is the default");
            Top-=160;Left-=100;Double fixedX=Left,fixedY=Top;
            pressed=dragging=true;view.Dragging=true;view.Start(Act.Lift);Release(false);
            Tests.Check(Top==fixedY && Left==fixedX && !waitingToLand && velocityY==0,"release at pointer without gravity");
            Home(false);RestorePosition();
            Tests.Check(Math.Abs(Left-fixedX)<1 && Math.Abs(Top-fixedY)<1,"saved position restores after home");
            ForgetPosition();
            nextWalk=0;for(int i=0;i<500;i++){previous-=.035;Tick(this,EventArgs.Empty);}
            Tests.Check(Left==fixedX && Top==fixedY,"pinned pet remains steady for 17.5 seconds");
            config.Pinned=false;config.Gravity=true;Top-=150;velocityY=0;
            pressed=dragging=true;view.Dragging=true;view.Start(Act.Lift);Release(false);
            Tests.Check(waitingToLand && view.Current==Act.Lift,"hold carried pose until contact");
            double startY=Top;
            motionProbe=new List<double>();Tests.Pump(1050);
            var times=motionProbe;motionProbe=null;
            var spans=times.Skip(1).Zip(times,(second,first)=>(second-first)*1000).OrderBy(ms=>ms).ToArray();
            Console.WriteLine("Window updates "+times.Count+" over 1.05 s, median interval "+(spans.Length>0?spans[spans.Length/2]:0).ToString("F2")+" ms");
            Tests.Check(Top>startY && !waitingToLand && Math.Abs(Top+Height-Area().Bottom)<1.5,"real-time fall reaches taskbar");
            Top-=150;velocityY=0;
            for(int i=0;i<45;i++){previous-=.033;Tick(this,EventArgs.Empty);}
            Tests.Check(Math.Abs(Top+Height-Area().Bottom)<1,"fall and settle");
            config.Roam=true;nextWalk=0;double x0=Left;
            for(int i=0;i<15;i++){previous-=.033;Tick(this,EventArgs.Empty);}
            Tests.Check(view.Current==Act.Walk && Math.Abs(Left-x0)>4,"walk changes real desktop position");
            foreach(var act in Info.Actions){view.Start(act,true);view.Advance(.34);view.UpdateLayout();Tests.Check(view.SpriteBounds.Width>0 && view.SpriteBounds.Height>0,"render "+act);}
            SetPause(true);
        }
    }
}
