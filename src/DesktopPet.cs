using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace SproutPet
{
    public sealed partial class DesktopPet : Window
    {
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetStyle(IntPtr handle,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetStyle(IntPtr handle,int index,int value);
        const int ExtendedStyle=-20, MouseThrough=0x20, ToolWindow=0x80, NoActivate=0x08000000;
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
        readonly PetView view=new PetView();
        double fallingTop=Double.NaN,walkX=Double.NaN,lastDragTime;
        bool waitingToLand,rendering;
        int lastX=int.MinValue,lastY=int.MinValue;
        public event Action<bool> PinChanged;
#if QA
        internal System.Collections.Generic.List<double> motionProbe;
#endif

        void SetFrames(bool active) {
            if(active==rendering)return;
            rendering=active;
            if(active) {
                previous=clock.Elapsed.TotalSeconds;
                CompositionTarget.Rendering+=Tick;timer.Start();
            } else {
                CompositionTarget.Rendering-=Tick;timer.Stop();
            }
        }
        void Fallback(object sender,EventArgs args) {
            if(clock.Elapsed.TotalSeconds-previous>.024)Tick(sender,args);
        }
        // Move the layered window atomically. Fractional coordinates stay in the
        // simulation rather than being lost to a whole-pixel feed-back loop.
        void MoveTo(double x,double y) {
            int ix=(int)Math.Round(x*dpiX),iy=(int)Math.Round(y*dpiY);
            if(ix==lastX && iy==lastY && Math.Abs(Left-x)<.8 && Math.Abs(Top-y)<.8)return;
            lastX=ix;lastY=iy;
            if(handle==IntPtr.Zero || !SetWindowPos(handle,IntPtr.Zero,ix,iy,0,0,0x0015)) {Left=x;Top=y;}
        }
        void CancelVelocity() {
            velocityX=velocityY=0;fallingTop=walkX=Double.NaN;waitingToLand=false;
            view.FallSpeed=0;view.SwingTarget=0;
        }
        void ChangePin(bool pin) {
            config.SetPinned(pin);CancelVelocity();Wake();view.Start(Act.Idle);
            if(pin) RememberPosition();else ForgetPosition();
            PinChanged?.Invoke(pin);
        }
        string PositionFile() {
            string key=Assembly.GetExecutingAssembly().Location+"|"+config.Name;
            byte[] digest;
            using(var hash=System.Security.Cryptography.SHA256.Create())digest=hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key));
#if QA
            return Path.Combine(Path.GetFullPath("bin/test"),"positions",
#else
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SproutPet","positions",
#endif
                BitConverter.ToString(digest,0,12).Replace("-","")+".txt");
        }
        void RememberPosition() {
            if(!config.Pinned || !IsLoaded)return;
            try {
                var p=PositionFile();
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                File.WriteAllLines(p,new[]{(Left+Width/2).ToString("R",culture),(Top+Height).ToString("R",culture)});
            } catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void ForgetPosition() {
            try {var path=PositionFile();if(File.Exists(path))File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void RestorePosition() {
            if(!config.Pinned)return;
            try {
                var path=PositionFile();if(!File.Exists(path))return;
                var lines=File.ReadAllLines(path);if(lines.Length!=2)return;
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                double x=Double.Parse(lines[0],culture),y=Double.Parse(lines[1],culture);
                if(!(Math.Abs(x)<100000 && Math.Abs(y)<100000))return;
                var area=AreaAt(x,y-8);
                if(!area.Contains(new Point(x,y-8)))return;
                Left=x-Width*.5;Top=y-Height;ClampWindow(area);
            } catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(OverflowException){}
        }
        readonly Random random=new Random();
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
        readonly Forms.ContextMenuStrip menu=new Forms.ContextMenuStrip();
        Project project;
        PetConfig config;
        readonly Action returnToStudio;
        Drawing.Icon smallIcon;
        double dpiX=1,dpiY=1,previous,now;
        double holdUntil,walkUntil,nextWalk,quietSince,nextTalk,lastHover=-5;
        double velocityX,velocityY;
        bool dragging,pressed,canHover,locked,sleeping,closed;
        int clickCount,dir=1;
        double lastClick=-2,pressTime;
        Point downAt,grab,previousPointer;
        Spot touched;
        IntPtr handle;
        public PetView View { get { return view; } }

        public DesktopPet(Project source,Action returnToStudio=null) {
            this.returnToStudio=returnToStudio;
            project=source.Copy();config=project.Config;config.Validate();
            Title=config.Name+" · 芽伴桌宠";
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true; Background=Brushes.Transparent;
            ShowActivated=false;ShowInTaskbar=false;
            Topmost=config.OnTop; WindowStartupLocation=WindowStartupLocation.Manual;
            Content=view; view.Assign(project);
            view.MouseLeftButtonDown+=OnPress;view.MouseLeftButtonUp+=OnRelease;
            view.MouseDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Middle){Treat();e.Handled=true;}};
            view.MouseMove+=OnMove;
            view.LostMouseCapture+=(s,e)=>{ if(pressed) Release(true); };
            view.MouseRightButtonUp+=(s,e)=> { if(!pressed) ShowMenu();e.Handled=true; };
            view.MouseWheel+=(s,e)=> { ChangeSize(config.Size+Math.Sign(e.Delta)*12);e.Handled=true; };
            view.MouseEnter+=(s,e)=> { canHover=true;lastHover=now; };
            view.MouseLeave+=(s,e)=>canHover=false;
            SourceInitialized+=Init;
            Closed+=Cleanup;
            timer.Interval=TimeSpan.FromMilliseconds(16);
            timer.Tick+=Fallback;
            SizePet();
        }
        void Init(object sender,EventArgs e) {
            handle=new WindowInteropHelper(this).Handle;
            SetStyle(handle,ExtendedStyle,GetStyle(handle,ExtendedStyle)|ToolWindow|NoActivate);
            var target=PresentationSource.FromVisual(this)?.CompositionTarget;
            if(target!=null) { dpiX=target.TransformToDevice.M11;dpiY=target.TransformToDevice.M22; }
            Home(false);RestorePosition();
            try {
                smallIcon=Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                if(smallIcon==null) smallIcon=(Drawing.Icon)Drawing.SystemIcons.Application.Clone();
                tray.Icon=smallIcon;tray.Text=config.Name+" · 右键管理桌宠";
                tray.MouseClick+=(s,args)=> { if(args.Button==Forms.MouseButtons.Right) ShowMenu(); };
                tray.MouseDoubleClick+=(s,args)=>{ if(args.Button==Forms.MouseButtons.Left) { SetPass(false);Home(true); } };
                tray.Visible=true;
            } catch { tray.Visible=false; }
            menu.Font=new Drawing.Font("Microsoft YaHei UI",9.5f);
            menu.ShowImageMargin=true;
            previous=clock.Elapsed.TotalSeconds;
            nextWalk=6;nextTalk=config.IdleTalkSeconds;
            Loaded+=(s,args)=> { view.Say(config.Greeting);SetFrames(true); };
        }
        void Cleanup(object sender,EventArgs e) {
            closed=true;SetFrames(false);timer.Tick-=Fallback;
            tray.Visible=false;tray.Dispose();menu.Dispose();
            smallIcon?.Dispose();
        }
        public void Sync(Project edited) {
            if(closed)return;
            bool shapeChanged=project.Thumbnail(Act.Idle)!=edited.Thumbnail(Act.Idle);
            bool sizeChanged=config.Size!=edited.Config.Size;
            bool wasPinned=config.Pinned;
            var act=view.Current;
            project=edited.Copy();config=project.Config;config.Validate();
            Title=config.Name+" · 芽伴桌宠";
            if(tray.Visible)tray.Text=config.Name+" · 右键管理桌宠";
            Topmost=config.OnTop;
            if(sizeChanged)ChangeSize(config.Size);
            if(config.Pinned) {CancelVelocity();if(!wasPinned)RememberPosition();}
            view.Assign(project);
            Wake();
            if(pressed && dragging)view.Start(Act.Lift);
            else if(shapeChanged)view.Say(config.Greeting);
            else if(act!=Act.Idle && act!=Act.Sleep && act!=Act.Walk)ActFor(act,1.2,false);
        }
        void SizePet() {
            view.Edge=config.Size;
            Width=Math.Max(256,config.Size*1.52);
            Height=config.Size*1.36+92;
        }
        void ChangeSize(int size) {
            CancelVelocity();
            double ground=Top+Height,middle=Left+Width*.5;
            config.Size=Info.Clamp(size,64,360);
            SizePet();Top=ground-Height;Left=middle-Width*.5;
            ClampWindow(AreaAt(middle,ground-10));
        }
        Rect AreaAt(double x,double y) {
            var work=Forms.Screen.FromPoint(new Drawing.Point((int)(x*dpiX),(int)(y*dpiY))).WorkingArea;
            return new Rect(work.X/dpiX,work.Y/dpiY,work.Width/dpiX,work.Height/dpiY);
        }
        Rect Area() { return AreaAt(Left+Width*.5,Top+Height-22); }
        Point Pointer() { var p=Forms.Cursor.Position;return new Point(p.X/dpiX,p.Y/dpiY); }
        double MinLeft(Rect area) { return area.Left-(Width-config.Size)/2; }
        double MaxLeft(Rect area) { return area.Right-(Width+config.Size)/2; }
        double MinTop(Rect area) { return area.Top-(Height-config.Size-12); }
        void ClampWindow(Rect area) {
            Left=Info.Clamp(Left,MinLeft(area),MaxLeft(area));
            Top=Info.Clamp(Top,MinTop(area),area.Bottom-Height);
        }
        public void Home(bool wake) {
            var area=AreaAt(SystemParameters.WorkArea.X+8,SystemParameters.WorkArea.Y+8);
            Left=MaxLeft(area)-38;Top=area.Bottom-Height;
            CancelVelocity();dir=-1;
            if(wake) { if(!IsVisible) Show(); SetPause(false); Wake();view.Start(Act.Idle);view.Say("我回来啦！"); }
        }
        void Wake() {
            quietSince=now;
            sleeping=false;
            nextWalk=now+4+random.NextDouble()*5;
            nextTalk=now+Math.Max(15,config.IdleTalkSeconds);
            walkUntil=0; holdUntil=0;
            view.FacingLeft=false;
        }
        void ActFor(Act act,double seconds,bool say=true) {
            view.FacingLeft=false;view.Start(act,say);
            holdUntil=now+seconds;
        }
        void Treat() {
            SetPause(false);Wake();holdUntil=now+2.85;canHover=false;view.Treat();
        }
        void Trigger(int slot,double seconds) {
            int action=config.Bindings[slot];
            if(action>=0) ActFor((Act)action,seconds);
            else if(view.Current!=Act.Idle) view.Start(Act.Idle);
        }
        void OnPress(object sender,MouseButtonEventArgs e) {
            if(locked || menu.Visible) return;
            SetPause(false);
            Wake();
            pressed=true;dragging=false;CancelVelocity();lastDragTime=clock.Elapsed.TotalSeconds;
            touched=view.SpotAt(e.GetPosition(view));
            downAt=previousPointer=Pointer();
            grab=new Point(downAt.X-Left,downAt.Y-Top);
            pressTime=now;canHover=false;
            view.CaptureMouse();e.Handled=true;
        }
        void OnMove(object sender,MouseEventArgs e) {
            if(!pressed) return;
            if(e.LeftButton==MouseButtonState.Released) { Release(true);return; }
            var current=Pointer();
            if(!dragging && (current-downAt).Length>4) {
                dragging=true;view.Dragging=true;view.Start(Act.Lift,true);
            }
            if(dragging) {
                FollowDrag(current);
            }
            previousPointer=current;e.Handled=true;
        }
        void FollowDrag(Point current) {
            double sample=clock.Elapsed.TotalSeconds;
            if(current!=previousPointer) {
                double speed=(current.X-previousPointer.X)/Math.Max(.006,sample-lastDragTime);
                view.SwingTarget=Info.Clamp(speed/1450,-1,1);
                lastDragTime=sample;previousPointer=current;
            } else if(sample-lastDragTime>.034)view.SwingTarget=0;
            MoveTo(current.X-grab.X,current.Y-grab.Y);
        }
        void OnRelease(object sender,MouseButtonEventArgs e) {
            if(pressed && dragging) FollowDrag(Pointer());
            Release(false);e.Handled=true;
        }
        void Release(bool cancelled) {
            if(!pressed) return;
            pressed=false;view.Dragging=false;
            if(view.IsMouseCaptured) view.ReleaseMouseCapture();
            Wake();
            if(dragging) {
                dragging=false;
                ClampWindow(Area());
                view.SwingTarget=0;clickCount=0;
                if(config.Pinned) {
                    CancelVelocity();RememberPosition();Trigger(3,1.25);
                } else if(config.Gravity && Top<Area().Bottom-Height-.5) {
                    fallingTop=Top;velocityY=0;waitingToLand=true;
                } else Trigger(3,1.25);
            } else if(!cancelled) {
                if(now-lastClick>.43) clickCount=0;
                clickCount++;lastClick=now;
                int slot=clickCount==1?0:clickCount==2?1:4;
                if(clickCount>=3) clickCount=0;
                if(slot==0 && touched!=null) {
                    ActFor((Act)touched.Action,2.5,String.IsNullOrWhiteSpace(touched.Line));
                    if(!String.IsNullOrWhiteSpace(touched.Line))view.Say(touched.Line);
                } else Trigger(slot,1.65);
                touched=null;
            } else view.Start(Act.Idle);
        }
        void Tick(object sender,EventArgs e) {
            if(closed || view.Paused || !IsVisible) return;
            double cur=clock.Elapsed.TotalSeconds;
            if(cur-previous<.002)return;
#if QA
            if(motionProbe!=null)motionProbe.Add(cur);
#endif
            double dt=Info.Clamp(cur-previous,.001,.05);
            previous=cur;now+=dt;
            view.Advance(dt);
            if(pressed) {
                if(dragging)FollowDrag(Pointer());
                if(!dragging && now-pressTime>.36) {
                    dragging=true;view.Dragging=true;view.Start(Act.Lift,true);
                }
                return;
            }
            if(menu.Visible) return;
            var area=Area();
            if(Top>area.Bottom-Height+.5 || Top<MinTop(area)-1 || Left<MinLeft(area)-1 || Left>MaxLeft(area)+1)
                ClampWindow(area);
            double ground=area.Bottom-Height;
            if(!config.Pinned && config.Gravity && (Top<ground-.65 || !Double.IsNaN(fallingTop))) {
                if(Double.IsNaN(fallingTop))fallingTop=Top;
                // Integrate in small steps and cap terminal velocity for tall monitors.
                double remaining=dt;
                while(remaining>0) {
                    double h=Math.Min(remaining,1.0/180);remaining-=h;
                    double next=Math.Min(880,velocityY+1570*h);
                    fallingTop+=(velocityY+next)*.5*h;velocityY=next;
                    if(fallingTop>=ground) {
                        fallingTop=ground;
                        if(waitingToLand) {waitingToLand=false;Trigger(3,1.25);}
                        view.Land(velocityY);
                        velocityY=velocityY>285?-velocityY*.167:0;
                        if(velocityY==0)break;
                    }
                }
                MoveTo(Left,fallingTop);view.FallSpeed=Math.Max(0,velocityY/880);
                if(velocityY==0){fallingTop=Double.NaN;view.FallSpeed=0;}
                return;
            }
            if(now<holdUntil) return;
            if(canHover && !locked && now-lastHover>.68 && now-lastClick>2.4 && config.Bindings[2]>=0) {
                canHover=false;Wake();Trigger(2,1.85);return;
            }
            if(config.Rest && now-quietSince>=config.RestAfter && config.Bindings[5]>=0) {
                if(!sleeping) { sleeping=true;view.Start((Act)config.Bindings[5],true); }
                return;
            }
            bool moving=false;
            if(!config.Pinned && config.Follow) {
                double delta=Pointer().X-(Left+Width*.5);
                if(Math.Abs(delta)>config.Size*.58) {dir=Math.Sign(delta);moving=true;}
            } else if(!config.Pinned && config.Roam) {
                if(now>=nextWalk) {
                    dir=random.Next(2)*2-1;
                    if(Left<MinLeft(area)+config.Size) dir=1;
                    if(Left>MaxLeft(area)-config.Size) dir=-1;
                    walkUntil=now+1.8+random.NextDouble()*3.1;
                    nextWalk=walkUntil+6+random.NextDouble()*11;
                }
                moving=now<walkUntil;
            }
            if(moving && ((Left<=MinLeft(area)+1 && dir<0) || (Left>=MaxLeft(area)-1 && dir>0))) {
                if(config.Follow) moving=false;else dir*=-1;
            }
            velocityX+=((moving ? config.Speed*dir:0)-velocityX)*(1-Math.Exp(-dt*14));
            if(!config.Pinned && Math.Abs(velocityX)>.45) {
                if(Double.IsNaN(walkX))walkX=Left;
                walkX=Info.Clamp(walkX+velocityX*dt,MinLeft(area),MaxLeft(area));
                MoveTo(walkX,Top);
            } else {velocityX=0;walkX=Double.NaN;}
            var target=moving ? Act.Walk:Act.Idle;
            if(view.Current!=target) view.Start(target);
            view.FacingLeft=moving && dir<0;
            if(!moving && config.Chat && config.IdleTalkSeconds>0 && now>=nextTalk) {
                nextTalk=now+config.IdleTalkSeconds;view.SayRandom(Act.Idle);
            }
        }
        void SetPass(bool value) {
            if(!tray.Visible && value) return;
            locked=value;
            var flags=GetStyle(handle,ExtendedStyle);
            SetStyle(handle,ExtendedStyle,locked ? flags|MouseThrough : flags&~MouseThrough);
            if(locked) view.Say("双击托盘图标就能找到我。");
        }
        void SetPause(bool value) {
            view.Paused=value;
            SetFrames(!value && IsVisible);
        }
        Forms.ToolStripMenuItem Item(string text,Action click,bool? check=null,Forms.ToolStripItemCollection group=null) {
            var item=new Forms.ToolStripMenuItem(text);
            if(check.HasValue) item.Checked=check.Value;
            if(click!=null) item.Click+=(s,e)=>click();
            (group ?? menu.Items).Add(item);return item;
        }
        void ShowMenu() {
            if(closed || menu.Visible) return;
            for(int i=menu.Items.Count-1;i>=0;i--) {
                var old=menu.Items[i];menu.Items.RemoveAt(i);old.Dispose();
            }
            if(returnToStudio!=null) Item("返回工坊编辑",returnToStudio);
            if(locked) Item("解除鼠标穿透",()=>SetPass(false));
            Item("固定位置（仍可拖动）",()=>ChangePin(!config.Pinned),config.Pinned);
            Item("回到主屏幕",()=>{Home(true);RememberPosition();});
            Item("投喂小饼干   ·   鼠标中键",Treat);
            var acts=Item("表演动作",null);
            foreach(var a in Info.Actions) {
                var act=a;
                Item(Info.Labels[(int)act],()=>{ SetPause(false);Wake();ActFor(act,3.5); },null,acts.DropDownItems);
            }
            Item(view.Paused?"继续活动":"暂停活动",()=>SetPause(!view.Paused));
            menu.Items.Add(new Forms.ToolStripSeparator());
            var sizes=Item("调整大小   ·   滚轮",null);
            foreach(int n in new[]{80,120,164,208,260,320}) {
                int edge=n;Item(edge+" px",()=>ChangeSize(edge),config.Size==edge,sizes.DropDownItems);
            }
            Item("总在最前",()=>Topmost=config.OnTop=!config.OnTop,config.OnTop);
            Item("自由散步",()=>{config.Roam=!config.Roam;config.Follow=false;config.Pinned=false;CancelVelocity();Wake();},config.Roam && !config.Follow);
            Item("跟着鼠标走",()=>{config.Follow=!config.Follow;config.Pinned=false;CancelVelocity();Wake();},config.Follow);
            Item("落到任务栏",()=>{config.Gravity=!config.Gravity;config.Pinned=false;CancelVelocity();Wake();},config.Gravity);
            Item("显示气泡",()=>{config.Chat=!config.Chat;view.Say("在呢！");},config.Chat);
            if(tray.Visible) {
                Item("鼠标穿透",()=>SetPass(!locked),locked);
                Item(IsVisible?"暂时隐藏":"显示桌宠",()=>{ if(IsVisible){SetFrames(false);Hide();}else{Show();SetPause(false);} });
            }
            menu.Items.Add(new Forms.ToolStripSeparator());
            Item("关于芽伴",()=>MessageBox.Show("芽伴 · SproutPet 0.2.0\n\n"+System.Text.Encoding.UTF8.GetString(Info.Resource("License")),
                "关于芽伴",MessageBoxButton.OK,MessageBoxImage.Information));
            Item("退出桌宠",()=>Dispatcher.BeginInvoke(new Action(Close)));
            menu.Show(Forms.Cursor.Position);
        }
    }
}
