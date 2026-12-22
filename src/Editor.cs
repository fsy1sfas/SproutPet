using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using Shapes=System.Windows.Shapes;
using Path=System.IO.Path;

namespace SproutPet
{
    public sealed partial class Editor : Window
    {
        readonly Grid root;
        readonly PetView actor = new PetView { Studio=true };
        readonly DispatcherTimer pulse = new DispatcherTimer(DispatcherPriority.Background);
        readonly DispatcherTimer toastTimer = new DispatcherTimer();
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly BitmapSource[] scenes=new BitmapSource[2];
        readonly Button[] tabButtons=new Button[4];
        readonly Button[] actionButtons=new Button[8];
        readonly Button[] sampleButtons=new Button[3];
        readonly List<Change> undo=new List<Change>(),redo=new List<Change>();
        Project pet;
        string projectPath;
        DesktopPet livePet;
        long liveRevision=-1;
        int sampleId,sceneIndex,tabIndex,selected;
        bool syncing,previewLock,mouseHeld,moved,exporting;
        double lastPulse,returnAt,hoverAt,zoom=1,mouseTime,previousClick=-5;
        int taps;
        Point dragFrom,dragOrigin;
        string mergeKey="";
        long identifier,serial,saved;
        double mergeTime;
        bool Dirty {get{return identifier!=saved;}}
        const string ProjectFilter="芽伴桌宠工程 (*.sprout)|*.sprout";
        const string ProjectAndImage="图片或芽伴工程|*.sprout;*.png;*.gif;*.jpg;*.jpeg;*.jfif;*.bmp;*.webp|"+ProjectFilter+"|"+Artwork.Filter;
        TextBox nameField;
        Slider size;
        TextBlock sizeValue;
        Button mirror;
        public Editor(string openPath=null) {
            Title="芽伴 · 桌宠工坊";
            var area=SystemParameters.WorkArea;
            Width=Math.Min(1152,area.Width-22);Height=Math.Min(790,area.Height-20);
            MinWidth=Math.Min(918,area.Width-12);MinHeight=Math.Min(628,area.Height-12);
            FontFamily=new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"); FontSize=14;
            Foreground=ColorBrush("#26283B");Background=ColorBrush("#F6F7FB");
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this,new WindowChrome {CaptionHeight=0,GlassFrameThickness=new Thickness(0),
                ResizeBorderThickness=new Thickness(6),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
            root=(Grid)XamlReader.Parse(Encoding.UTF8.GetString(Info.Resource("Layout")));
            Content=root;
            WindowStyle=WindowStyle.None;
            StateChanged+=(s,e)=>root.Margin=WindowState==WindowState.Maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            pet=Samples.Make(0);
            F<Grid>("ActorHost").Children.Add(actor);
            F<Grid>("Scene").SizeChanged+=(s,e)=>{
                F<Grid>("Scene").Clip=new RectangleGeometry(new Rect(0,0,e.NewSize.Width,e.NewSize.Height),18,18);
                UpdateScale();
            };
            SetupToolbar();InitStage();InitSettings();InitActions();InitBehavior();InitAi();
            SetScene(0);Refresh(0);OpenTab(0);
            toastTimer.Interval=TimeSpan.FromSeconds(3);
            toastTimer.Tick+=(s,e)=>{toastTimer.Stop();F<Border>("Toast").Visibility=Visibility.Collapsed;};
            pulse.Interval=TimeSpan.FromMilliseconds(50);pulse.Tick+=(s,e)=>{if(clock.Elapsed.TotalSeconds-lastPulse>.04)Tick(s,e);};
            Loaded+=(s,e)=>{
                lastPulse=clock.Elapsed.TotalSeconds;pulse.Start();CompositionTarget.Rendering+=Tick;
                if(string.IsNullOrWhiteSpace(openPath)) actor.Say("别碰我头顶的小芽哦。");
                if(!string.IsNullOrWhiteSpace(openPath)) Dispatcher.BeginInvoke(new Action(()=>OpenPaths(new[]{openPath})));
            };
            Closing+=(s,e)=>{ if(!CanLeave()) e.Cancel=true; };
            Closed+=(s,e)=>{CompositionTarget.Rendering-=Tick;pulse.Stop();toastTimer.Stop();CancelAi();if(livePet!=null)livePet.Close();};
            AllowDrop=true; PreviewDragOver+=DragOverFile;
            PreviewDragLeave+=(s,e)=>{F<Border>("DropHint").Visibility=Visibility.Collapsed;};
            PreviewDrop+=(s,e)=>{
                F<Border>("DropHint").Visibility=Visibility.Collapsed;
                if(e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Handled=true;OpenPaths((string[])e.Data.GetData(DataFormats.FileDrop)); }
            };
            PreviewKeyDown+=Hotkey;
        }
        T F<T>(string name) where T:FrameworkElement { return (T)root.FindName(name); }
        Button B(string name) {return F<Button>(name);}
        Style S(string key) {return (Style)root.Resources[key];}
        static SolidColorBrush ColorBrush(string html) {return Info.Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(html)));}
        static Thickness Gap(double top,double bottom=0) {return new Thickness(0,top,0,bottom);}
        static TextBlock Txt(string text,double sz=14,string color="#30334B",bool bold=false) {
            return new TextBlock {Text=text,FontSize=sz,Foreground=ColorBrush(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center };
        }
        static TextBlock Hint(string text,double top=6) {
            var t=Txt(text,12.5,"#7B7F95");t.LineHeight=20;t.TextWrapping=TextWrapping.Wrap;t.Margin=Gap(top);return t;
        }
        static Grid Pair(UIElement first,UIElement second,double left=1,double right=1,double gap=10) {
            var g=new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition {Width=left==0 ? GridLength.Auto:new GridLength(left,GridUnitType.Star)});
            g.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(gap)});
            g.ColumnDefinitions.Add(new ColumnDefinition {Width=right==0?GridLength.Auto:new GridLength(right,GridUnitType.Star)});
            g.Children.Add(first);g.Children.Add(second);Grid.SetColumn(second,2);return g;
        }
        static Grid Field(Panel panel,string label,UIElement extra=null,int top=17,int bottom=8) {
            var g=Pair(Txt(label,14,"#35374C",true),extra??new Border(),1,0);
            g.Margin=Gap(top,bottom);panel.Children.Add(g);return g;
        }
        static Border Separator(int gap=14) {
            return new Border {Height=1,Background=ColorBrush("#ECECF3"),Margin=Gap(gap,gap)};
        }
        static readonly Dictionary<string,string> paths=new Dictionary<string,string>{
            {"plus","M5 12 H19 M12 5 V19"},{"minus","M5 12 H19"},
            {"maximize","M5 5 H19 V19 H5 Z"},{"close","M5.5 5.5 L18.5 18.5 M5.5 18.5 L18.5 5.5"},
            {"open","M3 19 V5 Q3 4 4 4 H10 L13 7 H19 Q20 7 20 8 V10 M3 19 L6 10 H22 L19 20 H4 Q3 20 3 19Z"},
            {"save","M4 3 H16 L21 8 V20 Q21 21 20 21 H4 Q3 21 3 20 V4 Q3 3 4 3Z M8 3 V9 H16 V3 M7 21 V14 H17 V21"},
            {"undo","M8 5 L3 10 L8 15 M3 10 H14 C23 10 23 20 15 20 H11"},
            {"redo","M16 5 L21 10 L16 15 M21 10 H10 C1 10 1 20 9 20 H13"},
            {"help","M21.5 12 A9.5 9.5 0 1 1 2.5 12 A9.5 9.5 0 1 1 21.5 12 M9 9 Q9 6 12 6 Q15 6 15 9 Q15 11 13 12 Q12 12.5 12 14 M12 17.4 V17.6"},
            {"sun","M16.5 12 A4.5 4.5 0 1 1 7.5 12 A4.5 4.5 0 1 1 16.5 12 M12 2 V4 M12 20 V22 M2 12 H4 M20 12 H22 M5 5 L6.5 6.5 M17.5 17.5 L19 19 M5 19 L6.5 17.5 M17.5 6.5 L19 5"},
            {"moon","M20.5 15 A9.4 9.4 0 0 1 9 3 A9.2 9.2 0 1 0 20.5 15Z"},
            {"grid","M3 3 H10 V10 H3 Z M14 3 H21 V10 H14Z M3 14 H10 V21 H3Z M14 14 H21 V21 H14Z"},
            {"pause","M8 5 V19 M16 5 V19"},{"play","M6 4 L20 12 L6 20 Z"},
            {"center","M2 12 H7 M17 12 H22 M12 2 V7 M12 17 V22 M19 12 A7 7 0 1 1 5 12 A7 7 0 1 1 19 12"},
            {"monitor","M4 4 H20 Q22 4 22 6 V16 Q22 17 20 17 H4 Q2 17 2 15 V6 Q2 4 4 4 Z M12 17 V21 M8 21 H16"},
            {"download","M12 3 V15 M7 10 L12 15 L17 10 M3 15 V19 Q3 21 5 21 H19 Q21 21 21 19 V15"},
            {"upload","M12 16 V3 M7 8 L12 3 L17 8 M3 14 V19 Q3 21 5 21 H19 Q21 21 21 19 V14"},
            {"photo","M5 3 H19 Q21 3 21 5 V19 Q21 21 19 21 H5 Q3 21 3 19 V5 Q3 3 5 3 Z M3 17 L9 11 L15 17 L18 14 L21 17 M17 8 A1.5 1.5 0 1 1 14 8 A1.5 1.5 0 1 1 17 8"},
            {"pet","M3 13 L4 4 L9 7 Q12 6 15 7 L20 4 L21 13 C22 23 2 23 3 13Z M8 12 V13.5 M16 12 V13.5 M11 16 Q12 17 13 16"},
            {"motion","M3 8 H21 V19 Q21 21 19 21 H5 Q3 21 3 19 V8 M3 8 L2 5 L20 2 L21 5 Z M7 4 L9 7 M14 3 L16 6 M10 12 V17 L15 14.5 Z"},
            {"heart","M12 21 C-6 9 6 -1 12 7 C18 -1 30 9 12 21 Z"},
            {"sparkle","M10 4 Q11 12 18 13 Q11 14 10 21 Q9 14 2 13 Q9 12 10 4 Z M19 2 V8 M16 5 H22 M19 17 V21 M17 19 H21"},
            {"mirror","M12 3 V6 M12 10 V14 M12 18 V21 M8 5 V19 H2 Z M16 5 V19 H22 Z"},
            {"cut","M9 7 A3 3 0 1 1 3 7 A3 3 0 1 1 9 7 M9 17 A3 3 0 1 1 3 17 A3 3 0 1 1 9 17 M8 9 L21 20 M8 15 L21 4"},
            {"arrow","M5 12 H19 M13 6 L19 12 L13 18"},
            {"copy","M9 9 H21 V21 H9Z M15 6 V3 H3 V15 H6"},
            {"external","M14 3 H21 V10 M21 3 L11 13 M10 5 H4 V20 H19 V14"},
            {"check","M4 12 L10 18 L20 6"},
            {"reset","M4 4 V10 H10 M4 10 A8.5 8.5 0 1 1 5 17"},
            {"brush","M9 15 L18 3 Q23 1 21 6 L12 17 M11 15 C5 13 7 20 3 20 Q12 23 12 17 Z"}
        };
        new static Viewbox Icon(string name,double size=17,string color=null) {
            var canvas=new Canvas {Width=24,Height=24};
            var path=new Shapes.Path {Data=Geometry.Parse(paths[name]),StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeThickness=name=="pause"?3:1.85 };
            if(color==null) path.SetBinding(Shapes.Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){
                RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(Control),1)});
            else path.Stroke=ColorBrush(color);
            canvas.Children.Add(path);
            return new Viewbox {Child=canvas,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        }
        static void Decorate(Button btn,string icon,string label,double size=17) {
            var stack=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            if(icon!=null) stack.Children.Add(Icon(icon,size));
            if(!String.IsNullOrEmpty(label)) stack.Children.Add(new TextBlock {Text=label,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(icon==null?0:6,0,0,0)});
            btn.Content=stack;
            System.Windows.Automation.AutomationProperties.SetName(btn,!string.IsNullOrEmpty(label)?label:(btn.ToolTip as string ?? icon));
        }
        Button Btn(string label,Action action,string icon=null,string style=null) {
            var b=new Button{Content=label};
            if(style!=null) b.Style=S(style);
            if(icon!=null) Decorate(b,icon,label);
            b.Click+=(s,e)=>action();return b;
        }
        static ComboBox Choices(string[] list,int value,Action<int> onChange) {
            var box=new ComboBox{ItemsSource=list,SelectedIndex=value};
            box.SelectionChanged+=(s,e)=>{if(box.SelectedIndex>=0)onChange(box.SelectedIndex);};
            return box;
        }
        static Slider Range(int min,int max,int value,Action<int> change,int tick=1) {
            var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=tick,IsSnapToTickEnabled=true,Value=value};
            slider.ValueChanged+=(s,e)=>change((int)Math.Round(slider.Value));return slider;
        }
        static CheckBox Toggle(string name,bool value,Action<bool> change) {
            var c=new CheckBox {Content=name,IsChecked=value,Margin=Gap(3,3)};
            c.Click+=(s,e)=>change(c.IsChecked==true);return c;
        }
        static void Highlight(Button b,bool active,bool border=true) {
            b.Background=ColorBrush(active?"#F0EDFF":"#00FFFFFF");
            b.BorderBrush=ColorBrush(active && border?"#8772EF":"#00FFFFFF");
            b.Foreground=ColorBrush(active?"#614DD8":"#666A80");
            b.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
        }
        void SetupToolbar() {
            string[] items={"New","Open","Save","Undo","Redo","Help","Minimize","Maximize","Close","Day","Night","Checkered","Pause","Center","Smaller","Bigger","Launch","Export"};
            foreach(string n in items) {
                var b=B(n);Decorate(b,(string)b.Tag,b.Content as string,n=="Launch"||n=="Export"?19:17);
            }
            F<Grid>("DragZone").MouseLeftButtonDown+=(s,e)=>{
                if(e.ClickCount==2) ToggleWindow();
                else if(e.ButtonState==MouseButtonState.Pressed) DragMove();
            };
            B("Close").Click+=(s,e)=>Close();
            B("Minimize").Click+=(s,e)=>WindowState=WindowState.Minimized;
            B("Maximize").Click+=(s,e)=>ToggleWindow();
            B("New").Click+=(s,e)=>NewProject();
            B("Open").Click+=(s,e)=>ChooseProject();
            B("Save").Click+=(s,e)=>Save(false);
            B("Save").MouseRightButtonUp+=(s,e)=>Save(true);
            B("Undo").Click+=(s,e)=>History(false);
            B("Redo").Click+=(s,e)=>History(true);
            B("Help").Click+=(s,e)=>Help();
            B("Launch").Click+=(s,e)=>Launch();
            B("Export").Click+=(s,e)=>ExportDialog();
            B("EditAction").Click+=(s,e)=>OpenTab(1);
            B("Gif").Click+=(s,e)=>ShareGif();
            var tabs=F<UniformGrid>("Tabs");
            for(int i=0;i<4;i++) {
                int n=i;
                var b=Btn(new[]{"形象","动作","互动","AI 生图"}[n],()=>OpenTab(n),new[]{"pet","motion","heart","sparkle"}[n],"Ghost");
                b.Padding=new Thickness(2,3,2,3);b.FontSize=13.5;b.Margin=new Thickness(2,0,2,0);
                tabs.Children.Add(b);tabButtons[n]=b;
            }
        }
        void ToggleWindow() { WindowState=WindowState==WindowState.Normal?WindowState.Maximized:WindowState.Normal; }
        void OpenTab(int n) {
            tabIndex=n;int i=0;
            foreach(UIElement child in F<Grid>("Pages").Children) {
                child.Visibility=i==n?Visibility.Visible:Visibility.Collapsed;
                Highlight(tabButtons[i],i==n,false);i++;
            }
            F<ScrollViewer>("SettingsScroll").ScrollToTop();
            if(n==1) {previewLock=true;RenderMotion();}
            if(n==2) RenderBehavior();
            if(n==3) RenderAi();
        }
        void Toast(string text,int seconds=3) {
            F<TextBlock>("ToastText").Text=text;
            F<Border>("Toast").Visibility=Visibility.Visible;
            toastTimer.Stop();toastTimer.Interval=TimeSpan.FromSeconds(seconds);toastTimer.Start();
        }
        void Warn(string msg,string caption="芽伴 · 桌宠工坊") {
            MessageBox.Show(this,msg,caption,MessageBoxButton.OK,MessageBoxImage.Information);
        }
        void Error(Exception e,string prefix) {
            string reason=e.GetBaseException().Message;
            if(reason.Length>260)reason=reason.Substring(0,260)+"…";
            Warn(prefix+"\n\n"+reason);
        }

        sealed class Change
        {
            public Project Data;
            public int Sample,Selection;
            public long Id;
        }
        Change Snapshot() {return new Change{ Data=pet.Copy(), Sample=sampleId,Selection=selected,Id=identifier };}
        void ChangeStart(string key="") {
            if(syncing)return;
            double now=clock.Elapsed.TotalSeconds;
            if(key=="" || key!=mergeKey || now-mergeTime>.85 || identifier==saved || redo.Count>0) {
                undo.Add(Snapshot());
                if(undo.Count>40)undo.RemoveAt(0);
                // Bound retained source bitmaps, even after several large animated imports.
                long total=0;var unique=new HashSet<BitmapSource>();
                for(int j=undo.Count-1;j>=0;j--) {
                    foreach(var f in undo[j].Data.Clips.SelectMany(c=>c.Frames))
                        if(unique.Add(f))total+=(long)f.PixelWidth*f.PixelHeight;
                    if(total>56000000 && j<undo.Count-1) {undo.RemoveRange(0,j+1);break;}
                }
            }
            mergeKey=key;mergeTime=now;identifier=++serial;redo.Clear();
        }
        void History(bool forward) {
            var from=forward?redo:undo;var to=forward?undo:redo;
            if(from.Count==0)return;
            to.Add(Snapshot());
            var item=from[from.Count-1];from.RemoveAt(from.Count-1);
            pet=item.Data;identifier=item.Id;sampleId=item.Sample;mergeKey="";
            Refresh(item.Selection);Toast(forward?"已重做":"已撤销",1);
        }
        void State() {
            if(livePet!=null && liveRevision!=identifier) { livePet.Sync(pet); liveRevision=identifier; }
            B("Undo").IsEnabled=undo.Count>0;B("Redo").IsEnabled=redo.Count>0;
            string name=projectPath==null ? (Dirty?"未命名工程":"内置示例") :Path.GetFileName(projectPath);
            F<TextBlock>("Status").Text=name+"   ·   "+(Dirty?"尚未保存":projectPath==null?"离线可用":"已保存");
            F<Shapes.Ellipse>("StatusDot").Fill=ColorBrush(Dirty?"#EBAC4F":"#38B588");
            Title=(Dirty?"* ":"")+pet.Config.Name+" — 芽伴 · 桌宠工坊";
            var actions=pet.Config.Bindings;
            var tips=new List<string>();
            if(actions[0]>=0)tips.Add("单击"+Info.Labels[actions[0]]);
            if(actions[1]>=0)tips.Add("双击"+Info.Labels[actions[1]]);
            tips.Add("按住拖动");tips.Add("右键桌宠可退出");
            F<TextBlock>("Tip").Text=String.Join("  ·  ",tips);
        }
        void Refresh(int action) {
            syncing=true;selected=action;previewLock=action!=0;returnAt=hoverAt=0;
            actor.Assign(pet);actor.Start((Act)selected);UpdateScale();
            Pause(false);storedTimes.Clear();RenderAppearance();RenderStrip();RenderMotion();RenderBehavior();RenderAi();
            syncing=false;State();
        }
        void SetProject(Project data,string file,int sample=-1) {
            pet=data;projectPath=file;sampleId=sample;
            undo.Clear();redo.Clear();mergeKey="";identifier=saved=++serial;
            zoom=1;UpdateScale();Refresh(0);OpenTab(0);
        }
        async void ExportDialog() {
            if(exporting)return;
            var save=new SaveFileDialog{Filter="独立桌宠程序 (*.exe)|*.exe",FileName=Info.SafeName(pet.Config.Name)+".exe",
                Title="导出可直接运行的桌宠",DefaultExt=".exe",AddExtension=true,OverwritePrompt=true};
            if(save.ShowDialog(this)!=true) return;
            string path=save.FileName;
            if(!String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)) {Warn("请使用 .exe 扩展名。");return;}
            if(String.Equals(path,System.Reflection.Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))
                { Warn("请为桌宠换一个文件名，避免覆盖制作器。");return; }
            exporting=true;B("Export").IsEnabled=false;Decorate(B("Export"),null,"导出中…");var copy=pet.Copy();
            try {
                bool icon=await Task.Run(()=>SproutPet.Export.Player(copy,path));
                if(IsLoaded) ExportComplete(path,icon);
            } catch(Exception ex){ Error(ex,"导出失败，请确认同名桌宠已经退出，或换个文件夹。"); }
            finally {exporting=false;B("Export").IsEnabled=true;Decorate(B("Export"),"download","导出 EXE",19);}
        }
        bool Save(bool saveAs) {
            string path=projectPath;
            if(saveAs || String.IsNullOrEmpty(path)) {
                var dlg=new SaveFileDialog { Filter=ProjectFilter,FileName=Info.SafeName(pet.Config.Name)+".sprout",
                    Title="保存可再次编辑的桌宠工程",DefaultExt=".sprout",AddExtension=true,OverwritePrompt=true };
                if(dlg.ShowDialog(this)!=true)return false;
                path=dlg.FileName;
            }
            if(!String.Equals(Path.GetExtension(path),".sprout",StringComparison.OrdinalIgnoreCase)) {Warn("请将工程保存为 .sprout 文件。");return false;}
            try {
                Package.Save(pet,path);projectPath=path;saved=identifier;mergeKey="";State();
                Toast("已保存 "+Path.GetFileName(path));return true;
            } catch(Exception e){ Error(e,"保存工程失败。");return false; }
        }
        bool CanLeave() {
            if(exporting) {Toast("正在写入桌宠，请稍等。");return false;}
            if(aiBusy && MessageBox.Show(this,"生成请求还在进行中。现在离开会停止等候，服务商仍可能计费。确定离开？","停止等待",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return false;
            if(Dirty) {
                var result=MessageBox.Show(this,"要先保存「"+pet.Config.Name+"」的修改吗？\n工程文件以后还可以继续编辑。","保存桌宠工程",
                    MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
                if(result==MessageBoxResult.Cancel || (result==MessageBoxResult.Yes && !Save(false)))return false;
            }
            CancelAi();return true;
        }
        void NewProject() {
            if(!CanLeave())return;
            SetProject(Samples.Make(0),null,0);
            Toast("新工程已就绪，拖进图片就能换掉示例。");
        }
        void ChooseProject() {
            var dlg=new OpenFileDialog {Filter=ProjectAndImage,Title="打开芽伴工程或导入角色图片"};
            if(dlg.ShowDialog(this)==true)OpenPaths(dlg.FileNames);
        }
        void PickImages(bool onlyAction) {
            var dlg=new OpenFileDialog { Filter=Artwork.Filter, Multiselect=true,
                Title=onlyAction?"给「"+Info.Labels[selected]+"」选择单图、GIF 或多张连续图片":"导入形象 · 可多选连续帧" };
            if(dlg.ShowDialog(this)==true)ReadImages(dlg.FileNames,onlyAction);
        }
        void DragOverFile(object sender,DragEventArgs e) {
            if(e.Data.GetDataPresent(DataFormats.FileDrop)) {
                e.Handled=true;e.Effects=DragDropEffects.Copy;
                F<Border>("DropHint").Visibility=Visibility.Visible;
            }
        }
        void OpenPaths(string[] paths) {
            if(paths==null || paths.Length==0) return;
            try {
                if(paths.Length==1 && Path.GetExtension(paths[0]).Equals(".sprout",StringComparison.OrdinalIgnoreCase)) {
                    var data=Package.Load(paths[0]);
                    if(CanLeave()) {SetProject(data,paths[0]);Toast("已打开「"+data.Config.Name+"」");}
                    return;
                }
                if(!paths.All(Artwork.IsImage)) {Warn("请拖入 PNG、JPG、GIF、BMP、系统支持的 WebP，或一个 .sprout 工程。");return;}
                ReadImages(paths,tabIndex==1);
            } catch(Exception e) {Error(e,"没有打开这个文件，当前工程仍然保留。");}
        }
        void ReadImages(string[] files,bool onlyAction) {
            try {
                var set=Artwork.Many(files);
                Import(set,onlyAction,Path.GetFileNameWithoutExtension(files[0]));
            } catch(Exception e) {Error(e,"图片导入失败。");}
        }
        void PasteImage() {
            try {
                if(Clipboard.ContainsFileDropList()) {OpenPaths(Clipboard.GetFileDropList().Cast<string>().ToArray());return;}
                BitmapSource src=null;
                var obj=Clipboard.GetDataObject();
                if(obj!=null && obj.GetDataPresent("PNG")){
                    var stream=obj.GetData("PNG") as MemoryStream;
                    if(stream!=null)src=Images.Decode(stream.ToArray());
                }
                if(src==null && Clipboard.ContainsImage()) {
                    var img=Clipboard.GetImage();
                    if(img!=null) {
                        Images.Guard(img.PixelWidth,img.PixelHeight);
                        byte[] p=Images.Pixels(img);
                        bool opaqueFix=true;for(int i=3;i<p.Length;i+=4)if(p[i]!=0){opaqueFix=false;break;}
                        if(opaqueFix) for(int i=3;i<p.Length;i+=4)p[i]=255;
                        src=Images.FromPixels(img.PixelWidth,img.PixelHeight,p);
                    }
                }
                if(src==null) {Toast("剪贴板里没有图片。可以直接拖入文件。");return;}
                Import(new Frameset(new[]{Images.Fit(src,1024)}),tabIndex==1,"小伙伴");
            } catch(Exception e){Error(e,"无法粘贴图片。");}
        }
        void Import(Frameset set,bool onlyAction,string name) {
            if(set.Frames.Length==1) {
                var img=set.Frames[0];
                if(!Artwork.Transparent(img)) {
                    var matte=MatteDialog(img,true);
                    if(matte==null) return;
                    set=new Frameset(new[]{matte});
                } else set=new Frameset(new[]{Artwork.Trim(img)});
            }
            ApplyFrames(set,onlyAction,name);
        }
        void ApplyFrames(Frameset set,bool onlyAction,string name) {
            var change=pet.Copy();
            int slot=onlyAction?selected:0;
            if(!onlyAction) {
                foreach(var c in change.Clips) c.Replace(null);
                change.Config.Spots=new Spot[0];
                if(sampleId>=0) {
                    var defaults=new Project();
                    for(int i=0;i<change.Clips.Length;i++) change.Clips[i].Lines=defaults.Clips[i].Lines;
                    change.Config.Greeting=defaults.Config.Greeting;change.Config.SnackLine=defaults.Config.SnackLine;
                    change.Config.Name=Info.Clean(name,"小伙伴",20);
                }
            }
            if(slot==0)change.Config.Spots=new Spot[0];
            change.Clips[slot].Replace(set.Frames,set.Durations);
            change.Check();
            ChangeStart();pet=change;sampleId=-1;Refresh(slot);
            if(!onlyAction)OpenTab(0);
            Toast(onlyAction?"已替换「"+Info.Labels[slot]+"」的素材":"形象已导入，可以点「放到桌面」试试。");
        }
        void Launch() {
            if(livePet!=null) {livePet.Close();return;}
            try {
                var run=new DesktopPet(pet,()=>{Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();});
                livePet=run;liveRevision=identifier;
                run.PinChanged+=v=>{if(v!=pet.Config.Pinned)TogglePin(v);};
                run.Closed+=(s,e)=>{livePet=null;Decorate(B("Launch"),"monitor","放到桌面",19);B("Launch").ToolTip="启动桌面预览  F5";};
                run.Show();
                Decorate(B("Launch"),"close","收回桌宠",18);
                B("Launch").ToolTip="收回桌宠。修改工程时，桌面预览会同步更新。";
                Toast("已在桌面右下角放出。右键管理，滚轮缩放。");
            } catch(Exception e) {livePet=null;Error(e,"桌面预览启动失败。");}
        }
        void Hotkey(object sender,KeyEventArgs e) {
            bool text=Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox;
            if(e.Key==Key.F1) {Help();e.Handled=true;return;}
            if(e.Key==Key.F5) {Launch();e.Handled=true;return;}
            if((Keyboard.Modifiers&ModifierKeys.Control)!=0) {
                switch(e.Key) {
                    case Key.O:ChooseProject();break;case Key.N:NewProject();break;
                    case Key.S:Save((Keyboard.Modifiers&ModifierKeys.Shift)!=0);break;
                    case Key.E:ExportDialog();break;
                    case Key.Z:if(text)return;History(false);break;
                    case Key.Y:if(text)return;History(true);break;
                    case Key.V:if(text)return;PasteImage();break;
                    default:return;
                }
                e.Handled=true;
            } else if(!text && !(Keyboard.FocusedElement is ComboBox) && Keyboard.Modifiers==ModifierKeys.None) {
                if(e.Key==Key.Space){Pause(!actor.Paused);e.Handled=true;}
                else if(e.Key>=Key.D1 && e.Key<=Key.D8) { SelectAction((int)e.Key-(int)Key.D1,true,true);e.Handled=true; }
            }
        }
    }
}
