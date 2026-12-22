using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Shape=System.Windows.Shapes;
using Path=System.IO.Path;

namespace SproutPet
{
    public sealed partial class Editor
    {
        Window Dialog(string title,double width,double height,UIElement content,Window owner=null) {
            var screen=SystemParameters.WorkArea;
            var w=new Window{ Owner=owner??this,Title=title+"  ·  芽伴", WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(width,screen.Width-16),Height=Math.Min(height,screen.Height-16),
                MinWidth=Math.Min(width,Math.Min(660,screen.Width-16)),MinHeight=Math.Min(height,Math.Min(508,screen.Height-16)),
                Background=Brushes.White,FontFamily=FontFamily,FontSize=14,Foreground=Foreground, ShowInTaskbar=false,
                UseLayoutRounding=true,SnapsToDevicePixels=true,Content=content,ResizeMode=ResizeMode.CanResize };
            TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
            w.Resources.MergedDictionaries.Add(root.Resources);
#if QA
            w.WindowStartupLocation=WindowStartupLocation.Manual;w.ShowActivated=false;w.Left=-6000;w.Top=-6000;
#endif
            w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;w.Close();}};
            return w;
        }
        static Grid Rows(UIElement top,UIElement middle,UIElement bottom,int margin=21) {
            var g=new Grid {Margin=new Thickness(margin)};
            g.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            g.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            g.Children.Add(top);g.Children.Add(middle);g.Children.Add(bottom);
            Grid.SetRow(middle,1);Grid.SetRow(bottom,2);return g;
        }
        static Border Tile(UIElement content,Brush brush=null) {
            return new Border{CornerRadius=new CornerRadius(12),Background=brush??ColorBrush("#F6F6FC"),
                Padding=new Thickness(12),Child=content,BorderThickness=new Thickness(1),BorderBrush=ColorBrush("#E9EAF2")};
        }
        static Grid MainAndSide(UIElement primary,UIElement aside,double width=238) {
            var g=Pair(primary,aside,1,1,18);
            g.ColumnDefinitions[2].Width=new GridLength(width);return g;
        }
        static Grid DialogTitle(string title,string subtitle) {
            var top=new StackPanel{Margin=Gap(0,17)};
            top.Children.Add(Txt(title,19,"#282B42",true));
            top.Children.Add(Hint(subtitle,5));
            var g=new Grid();g.Children.Add(top);return g;
        }
        static StackPanel Horizontal(params UIElement[] elems) {
            var s=new StackPanel {Orientation=Orientation.Horizontal};
            foreach(var e in elems)s.Children.Add(e);return s;
        }
        static void SetIcon(Button b,string tag,string text) { Decorate(b,tag,text); }
        BitmapSource MatteDialog(BitmapSource source,bool automatic,Window owner=null) {
            Window w=null;
            var canvas=new Grid {Background=Checker(),ClipToBounds=true};
            var view=new Image {Source=source,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(view,BitmapScalingMode.HighQuality);
            canvas.Children.Add(view);
            var overlay=new Shape.Ellipse {Visibility=Visibility.Collapsed,Stroke=Brushes.White,StrokeThickness=2,
                Fill=ColorBrush("#356B55F2"),IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
            canvas.Children.Add(overlay);
            var side=new StackPanel();
            var status=Hint("所有处理都在本机完成。",0);
            status.VerticalAlignment=VerticalAlignment.Center;status.MaxWidth=405;
            var original=Images.Raw(source);int width=source.PixelWidth,height=source.PixelHeight;
            byte[] originalData=Images.Pixels(original);
            BitmapSource current=original,result=null;
            BitmapSource cached=null;
            var edits=new List<BitmapSource>();
            bool drawing=false,processing=false;int mode=0,tolerance=32,radius=20,token=0;
            byte[] stroke=null;
            Point last=new Point(-1,-1);
            var prev=Btn("撤销",()=>{}, "undo");prev.IsEnabled=false;
            var accept=Btn("应用抠图",()=>{}, "check","Primary");
            var compare=Btn("按住看原图",()=>{},null,"Link");
            var modes=new Button[3];
            Action<BitmapSource,bool> display=(img,push)=>{
                if(push){edits.Add(current);if(edits.Count>10)edits.RemoveAt(0);}
                current=img;view.Source=current;prev.IsEnabled=edits.Count>0;
            };
            Action reset=()=>{token++;processing=false;display(original,true);status.Text="已恢复原图。";};
            var auto=Btn("智能识别主体",()=>{},"sparkle");
            var flat=Btn("一键去纯色背景",()=>{},"cut");
            auto.HorizontalContentAlignment=HorizontalAlignment.Center;
            auto.Background=ColorBrush("#F1EEFF");auto.Foreground=ColorBrush("#634FD0");auto.BorderBrush=ColorBrush("#DED9FE");
            auto.Height=42;flat.Height=40;flat.Margin=Gap(8);
            side.Children.Add(auto);side.Children.Add(flat);
            var toleranceInfo=Txt("32",13,"#6853DB");
            Field(side,"去色容差",toleranceInfo,14,2);
            var toleranceSlider=Range(1,130,32,n=>{tolerance=n;toleranceInfo.Text=n.ToString();});
            side.Children.Add(toleranceSlider);
            side.Children.Add(Hint("纯色背景点一下即可去除。边缘残留时调高容差，再点一次。"));
            side.Children.Add(Separator());
            Field(side,"手动修边",null,0,8);
            var row=new UniformGrid {Columns=3};
            Action<int> choose=i=>{
                mode=i;for(int j=0;j<modes.Length;j++)Highlight(modes[j],i==j);
                canvas.Cursor=i==0 ? Cursors.Cross:Cursors.Pen;
            };
            for(int j=0;j<3;j++){
                int i=j;modes[j]=Btn(new[]{"点去色","擦除","恢复"}[i],()=>choose(i));
                modes[j].Padding=new Thickness(3);modes[j].Margin=new Thickness(1);
                row.Children.Add(modes[j]);
            }
            side.Children.Add(row);choose(0);
            var radiusInfo=Txt("20 px",13,"#6853DB");
            Field(side,"画笔半径",radiusInfo,15,2);
            side.Children.Add(Range(2,90,20,x=>{radius=x;radiusInfo.Text=x+" px";}));
            side.Children.Add(Hint("按住左键涂抹，恢复笔可找回被误删的细节。用 Ctrl+Z 撤销。"));
            var originalBtn=Btn("重置",reset,"reset");
            var history=Pair(prev,originalBtn);history.Margin=Gap(16,0);side.Children.Add(history);
            var trim=Toggle("裁掉透明留白",true,_=>{});trim.Margin=Gap(11);side.Children.Add(trim);
            var bottomRight=Horizontal(compare,Btn("取消",()=>w.Close()),accept);
            ((FrameworkElement)bottomRight.Children[1]).Margin=new Thickness(12,0,10,0);
            var footer=Pair(status,bottomRight,1,0);footer.Margin=Gap(17);
            var body=MainAndSide(Tile(canvas),new ScrollViewer {Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},244);
            w=Dialog("抠图与修边",850,672,Rows(DialogTitle("把它从背景里请出来", "选好效果后点「应用抠图」。想用原图，点重置后直接应用即可。"),body,footer),owner);
            w.Closed+=(s,e)=>{token++;};
            Action isBusy=()=>{auto.IsEnabled=flat.IsEnabled=accept.IsEnabled=!processing;auto.Content=processing?"正在本地识别…":"智能识别主体";};
            Func<Task> smart=async ()=>{
                if(processing)return;
                int id=++token;
                processing=true;isBusy();status.Text="正在本机计算，图片不会上传。";
                try {
                    var mask=cached??await Task.Run(()=>Cutout.Subject(original));
                    if(id!=token)return;
                    cached=mask;display(mask,true);
                    status.Text="主体已识别。可以用擦除或恢复笔微调。";choose(1);
                } catch(Exception) {
                    if(id==token) status.Text="此设备未能识别主体，请试试去纯色背景或画笔。";
                } finally {if(id==token){processing=false;isBusy();}}
            };
            auto.Click+=async (s,e)=>await smart();
            originalBtn.Click+=(s,e)=>isBusy();
            flat.Click+=(s,e)=> {
                display(Cutout.Flood(original,tolerance),true);
                status.Text="已去掉与边缘相连的背景。点选剩余色块可继续去色。";choose(0);
            };
            Action undoBrush=()=>{
                if(edits.Count==0 || processing || drawing)return;
                var previous=edits[edits.Count-1];edits.RemoveAt(edits.Count-1);display(previous,false);
                status.Text="已撤销上一步。";
            };
            prev.Click+=(s,e)=>undoBrush();
            w.PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control){undoBrush();e.Handled=true;} };
            compare.PreviewMouseLeftButtonDown+=(s,e)=>{view.Source=original;};
            compare.PreviewMouseLeftButtonUp+=(s,e)=>view.Source=current;
            compare.MouseLeave+=(s,e)=>view.Source=current;
            Func<Point,Point> map=point=>{
                double scale=Math.Min(canvas.ActualWidth/width,canvas.ActualHeight/height);
                if(scale<=0)return new Point(-1,-1);
                return new Point((point.X-(canvas.ActualWidth-width*scale)/2)/scale,
                    (point.Y-(canvas.ActualHeight-height*scale)/2)/scale);
            };
            Action<Point> paint=target=>{
                if(stroke==null)return;
                if(last.X<0) last=target;
                int steps=Info.Clamp((int)Math.Ceiling((target-last).Length/Math.Max(1,radius*.26)),1,300);
                for(int step=1;step<=steps;step++) {
                    var p=last+(target-last)*(step/(double)steps);
                    int x0=(int)p.X,y0=(int)p.Y;
                    for(int y=Math.Max(0,y0-radius);y<=Math.Min(height-1,y0+radius);y++)
                    for(int x=Math.Max(0,x0-radius);x<=Math.Min(width-1,x0+radius);x++){
                        double d2=(x-p.X)*(x-p.X)+(y-p.Y)*(y-p.Y);
                        if(d2>radius*radius)continue;
                        int alpha=(y*width+x)*4+3;
                        double amount=Math.Min(1,(radius-Math.Sqrt(d2))*.67);
                        stroke[alpha]=(byte)Math.Round(stroke[alpha]*(1-amount)+(mode==2?originalData[alpha]:0)*amount);
                    }
                }
                last=target;view.Source=Images.FromPixels(width,height,stroke);
            };
            canvas.MouseLeftButtonDown+=(s,e)=>{
                if(processing)return;
                var p=map(e.GetPosition(canvas));if(p.X<0||p.Y<0||p.X>=width||p.Y>=height)return;
                if(mode==0) {display(Cutout.Flood(current,tolerance,(int)p.X,(int)p.Y),true);status.Text="已移除相连的颜色区域。";return;}
                drawing=true;stroke=Images.Pixels(current);last=p;canvas.CaptureMouse();paint(p);
            };
            canvas.MouseMove+=(s,e)=>{
                var p=e.GetPosition(canvas);
                double factor=Math.Min(canvas.ActualWidth/width,canvas.ActualHeight/height);
                double size=factor*radius*2;
                overlay.Width=overlay.Height=Math.Max(3,size);
                overlay.Margin=new Thickness(p.X-size/2,p.Y-size/2,0,0);
                overlay.Visibility=mode!=0 ? Visibility.Visible:Visibility.Collapsed;
                if(drawing)paint(map(p));
            };
            canvas.MouseLeave+=(s,e)=>overlay.Visibility=Visibility.Collapsed;
            Action endStroke=()=>{
                if(!drawing)return;drawing=false;display(Images.FromPixels(width,height,stroke),true);stroke=null;
                if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();
            };
            canvas.MouseLeftButtonUp+=(s,e)=>endStroke();
            canvas.LostMouseCapture+=(s,e)=>endStroke();
            accept.Click+=(s,e)=>{
                if(processing)return;
                try {var cropped=Artwork.Trim(current);result=trim.IsChecked==true?cropped:current;w.DialogResult=true;}
                catch(Exception ex){status.Text=ex.Message;}
            };
            if(automatic) w.ContentRendered+=async (s,e)=>await smart();
            return w.ShowDialog()==true?result:null;
        }
        void EditMatte(int slot) {
            var clip=pet.Clips[slot];
            if(!clip.Own)return;
            if(clip.Frames.Length>1 && clip.Frames.Distinct().Count()>1) {
                MatteSequence(slot);return;
            }
            try {
                var result=MatteDialog(clip.Frames[0],false);if(result==null)return;
                ChangeStart();clip.Replace(new[]{result});sampleId=-1;Refresh(slot);
            }catch(Exception ex){Error(ex,"无法应用抠图。");}
        }
        void MatteSequence(int slot) {
            var clip=pet.Clips[slot];
            Window w=null;
            var img=new Image{Source=clip.Frames[0],Stretch=Stretch.Uniform};
            var box=new Border {Background=Checker(),Child=img,Padding=new Thickness(12)};
            var selector=Choices(new[]{"所有帧去除纯色背景","只精修第一帧","逐帧编辑，自己选择"},0,i=>{});
            var tol=Range(1,130,32,x=>{});
            var hint=Hint("调整容差会实时预览第一帧的去底效果。",8);
            var config=new StackPanel();Field(config,"处理方式",null,0);config.Children.Add(selector);
            Field(config,"去色容差");config.Children.Add(tol);config.Children.Add(hint);
            Action update=()=>{
                tol.IsEnabled=selector.SelectedIndex==0;
                img.Source=tol.IsEnabled ? Cutout.Flood(clip.Frames[0],(int)tol.Value):clip.Frames[0];
            };
            selector.SelectionChanged+=(s,e)=>update();tol.ValueChanged+=(s,e)=>update();update();
            var ok=Btn("继续",()=>w.DialogResult=true,"arrow","Primary");
            var footer=Pair(Hint("共有 "+clip.Frames.Length+" 帧。修改后可以撤销。"),ok,1,0);footer.Margin=Gap(14);
            w=Dialog("多帧抠图",730,500,Rows(DialogTitle("处理多帧图片","可以批量去除纯色背景，或逐帧修边。"),MainAndSide(box,config),footer));
            if(w.ShowDialog()!=true)return;
            if(selector.SelectedIndex==2) {OpenTab(1);SelectAction(slot,false,true);EditFrames();return;}
            try {
                var copy=(BitmapSource[])clip.Frames.Clone();
                if(selector.SelectedIndex==0) {
                    var lookup=new Dictionary<BitmapSource,BitmapSource>();
                    for(int i=0;i<copy.Length;i++) {
                        if(!lookup.ContainsKey(copy[i])) {
                            var masked=Cutout.Flood(copy[i],(int)tol.Value);
                            Artwork.Trim(masked);lookup.Add(copy[i],masked);
                        }
                        copy[i]=lookup[copy[i]];
                    }
                } else {
                    var updated=MatteDialog(copy[0],false);if(updated==null)return;copy[0]=updated;
                }
                var data=pet.Copy();data.Clips[slot].Replace(copy,clip.Times);data.Check();
                ChangeStart();pet=data;sampleId=-1;Refresh(slot);
            } catch(Exception ex) {Error(ex,"未改动原有动作。");}
        }

        void EditFrames() {
            int slot=selected;var clip=pet.Clips[slot];if(!clip.Own)return;
            var frames=clip.Frames.ToList();
            var durations=clip.Times.Length==frames.Count?clip.Times.ToList():frames.Select(x=>(int)Math.Round(1000.0/clip.Fps)).ToList();
            int index=0;bool refreshing=false,changedTiming=clip.Times.Length>0;
            Window w=null;
            var img=new Image{Stretch=Stretch.Uniform};
            var tile=Tile(img,Checker());
            var column=new StackPanel();
            var number=Txt("",15,"#35334F",true);
            column.Children.Add(number);
            var timing=new TextBox{MaxLength=5};
            Field(column,"本帧时长（毫秒）",null,17,7);column.Children.Add(timing);
            var prev=Btn("前移",()=>{});var next=Btn("后移",()=>{});
            var move=Pair(prev,next);move.Margin=Gap(12,8);column.Children.Add(move);
            var duplicate=Btn("复制帧",()=>{});var del=Btn("删除帧",()=>{});
            column.Children.Add(Pair(duplicate,del));
            var cut=Btn("精修这一帧",()=>{},"cut");cut.Margin=Gap(10,8);column.Children.Add(cut);
            var append=Btn("追加图片或 GIF",()=>{},"plus");column.Children.Add(append);
            var hint=Hint("修改单帧时长后，将保留逐帧节奏。可在动作页切回统一帧率。",10);column.Children.Add(hint);
            var thumbnails=new StackPanel{Orientation=Orientation.Horizontal};
            var strip=new ScrollViewer{Content=thumbnails,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Height=102,Margin=Gap(12,10)};
            var side=new ScrollViewer{Content=column,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            Action render=null;
            render=()=>{
                refreshing=true;index=Info.Clamp(index,0,frames.Count-1);img.Source=frames[index];
                number.Text="第 "+(index+1)+" 帧  /  "+frames.Count;
                timing.Text=durations[index].ToString();prev.IsEnabled=index>0;next.IsEnabled=index<frames.Count-1;
                del.IsEnabled=frames.Count>1;duplicate.IsEnabled=append.IsEnabled=frames.Count<120;
                thumbnails.Children.Clear();
                for(int j=0;j<frames.Count;j++) {
                    int pos=j;
                    var frame=Btn("",()=>{index=pos;render();});frame.Width=70;frame.Height=74;
                    frame.Margin=new Thickness(0,0,5,0);frame.Padding=new Thickness(3);
                    var pic=new Image{Source=frames[j],Width=46,Height=45};
                    var label=Txt((j+1).ToString(),11,"#67637B");label.HorizontalAlignment=HorizontalAlignment.Center;
                    var stack=new StackPanel();stack.Children.Add(pic);stack.Children.Add(label);frame.Content=stack;
                    Highlight(frame,index==j);thumbnails.Children.Add(frame);
                }
                if(index*75<strip.HorizontalOffset)strip.ScrollToHorizontalOffset(75*index);
                if(index*75+70>strip.HorizontalOffset+strip.ViewportWidth)strip.ScrollToHorizontalOffset(Math.Max(0,(index+1)*75-strip.ViewportWidth));
                refreshing=false;
            };
            timing.TextChanged+=(s,e)=>{
                int val;
                if(!refreshing && Int32.TryParse(timing.Text,out val) && val>=20 && val<=30000) {
                    durations[index]=val;changedTiming=true;
                }
            };
            timing.LostKeyboardFocus+=(s,e)=>{refreshing=true;timing.Text=durations[index].ToString();refreshing=false;};
            Action<int> shift=by=>{
                var image=frames[index];frames[index]=frames[index+by];frames[index+by]=image;
                int time=durations[index];durations[index]=durations[index+by];durations[index+by]=time;
                index+=by;render();
            };
            prev.Click+=(s,e)=>shift(-1);next.Click+=(s,e)=>shift(1);
            del.Click+=(s,e)=>{frames.RemoveAt(index);durations.RemoveAt(index);render();};
            duplicate.Click+=(s,e)=>{frames.Insert(index+1,frames[index]);durations.Insert(index+1,durations[index]);index++;render();};
            cut.Click+=(s,e)=>{
                var frame=MatteDialog(frames[index],false,w);if(frame!=null){frames[index]=frame;render();}
            };
            append.Click+=(s,e)=>{
                var dlg=new OpenFileDialog{Title="追加动作帧",Multiselect=true,Filter=Artwork.Filter};
                if(dlg.ShowDialog(w)!=true)return;
                try {
                    var more=Artwork.Many(dlg.FileNames);
                    if(more.Frames.Length+frames.Count>120)throw new InvalidDataException("每个动作最多 120 帧。");
                    var preliminary=pet.Copy();preliminary.Clips[slot].Replace(frames.Concat(more.Frames).ToArray());preliminary.Check();
                    index=frames.Count;frames.AddRange(more.Frames);
                    if(more.Durations.Length>0) {durations.AddRange(more.Durations);changedTiming=true;}
                    else durations.AddRange(more.Frames.Select(f=>(int)Math.Round(1000.0/clip.Fps)));
                    render();
                }catch(Exception ex){MessageBox.Show(w,ex.Message,"追加失败");}
            };
            var bottom=new StackPanel();bottom.Children.Add(strip);
            var done=Btn("保存动作",()=>w.DialogResult=true,"check","Primary");
            bottom.Children.Add(Pair(Hint("单击缩略图选帧。时长范围 20～30000 毫秒。",0),done,1,0));
            w=Dialog("逐帧编辑",810,652,Rows(DialogTitle("编辑「"+Info.Labels[slot]+"」","可以调整顺序、时长或追加新画面。关闭窗口会放弃本次编辑。"),MainAndSide(tile,side),bottom));
            render();
            if(w.ShowDialog()!=true)return;
            try {
                var data=pet.Copy();data.Clips[slot].Replace(frames.ToArray(),changedTiming&&frames.Count>1?durations.ToArray():null);data.Check();
                ChangeStart();pet=data;sampleId=-1;Refresh(slot);SelectAction(slot,false,true);Toast("已更新 "+frames.Count+" 帧");
            }catch(Exception ex){Error(ex,"修改未保存。");}
        }
        void OpenSheet(bool all) {
            var dlg=new OpenFileDialog{Title="选择一张多格动作图",Filter=Artwork.Filter};
            if(dlg.ShowDialog(this)!=true)return;
            try {Sheet(Artwork.Load(dlg.FileName,4096).Frames[0],all);}
            catch(Exception ex){Error(ex,"无法读取动作表。");}
        }
        void Sheet(BitmapSource sheet,bool all) {
            Window w=null;
            var original=new Image{Source=sheet,Stretch=Stretch.Uniform};
            var canvas=new Canvas{IsHitTestVisible=false};
            var preview=new Grid{Background=Checker(),ClipToBounds=true};preview.Children.Add(original);preview.Children.Add(canvas);
            var side=new StackPanel();
            Field(side,"使用方式",null,0,7);
            var mode=Choices(new[]{"九宫格 · 一次填好所有动作","连续帧 · 只给当前动作"},all?0:1,n=>{});
            side.Children.Add(mode);
            var which=Choices(Info.Labels,selected,n=>{});which.Margin=Gap(8);side.Children.Add(which);
            var columns=new TextBox { Text=all?"3":"4",MaxLength=2 };
            var rows=new TextBox { Text=all?"3":"1",MaxLength=2 };
            var names=Pair(Txt("横向列数",13.5,"#393B52",true),Txt("纵向行数",13.5,"#393B52",true));
            names.Margin=Gap(17,7);side.Children.Add(names);
            side.Children.Add(Pair(columns,rows));
            var trim=Toggle("逐格裁掉透明留白",all,n=>{});trim.Margin=Gap(16,6);side.Children.Add(trim);
            var clear=Toggle("自动去纯色背景",!Artwork.Transparent(sheet),n=>{});side.Children.Add(clear);
            var details=Hint("",10);side.Children.Add(details);
            var download=Btn("另存原图",()=>SavePng(sheet,"动作表",w),"download","Link");download.Margin=Gap(13);side.Children.Add(download);
            var status=Hint("",0);
            var ok=Btn("应用动作表",()=>{},"check","Primary");
            var footer=Pair(status,ok,1,0);footer.Margin=Gap(15);
            int cols=3,linesCount=3;
            Action redraw=()=>{
                canvas.Children.Clear();
                bool nine=mode.SelectedIndex==0;
                bool valid=Int32.TryParse(columns.Text,out cols)&&Int32.TryParse(rows.Text,out linesCount)&&cols>0&&linesCount>0&&cols*linesCount<=120;
                ok.IsEnabled=valid;
                details.Text=nine?"第一行   待机、眨眼、摸头\n第二行   连续三帧向右走\n第三行   睡觉、拎起、跳跃\n\n探头和惊讶会沿用其中的素材。":"从左到右、从上到下播放。已有透明边距的序列帧建议关闭裁边，以减少抖动。";
                status.Text=valid?sheet.PixelWidth+" × "+sheet.PixelHeight+" px     ·     共 "+(cols*linesCount)+" 格":"请填写正整数，总数不能超过 120 格。";
                if(!valid || preview.ActualWidth<=0)return;
                double fit=Math.Min(preview.ActualWidth/sheet.PixelWidth,preview.ActualHeight/sheet.PixelHeight);
                double sw=fit*sheet.PixelWidth,sh=fit*sheet.PixelHeight;
                double ox=(preview.ActualWidth-sw)*.5,oy=(preview.ActualHeight-sh)*.5;
                for(int i=0;i<=cols;i++)canvas.Children.Add(new Shape.Line { X1=ox+sw*i/cols,Y1=oy,X2=ox+sw*i/cols,Y2=oy+sh,Stroke=ColorBrush("#9E614ADC"),StrokeThickness=1.5 });
                for(int j=0;j<=linesCount;j++)canvas.Children.Add(new Shape.Line { X1=ox,Y1=oy+sh*j/linesCount,X2=ox+sw,Y2=oy+sh*j/linesCount,Stroke=ColorBrush("#9E614ADC"),StrokeThickness=1.5 });
            };
            Action setMode=()=>{
                bool nine=mode.SelectedIndex==0;columns.IsEnabled=rows.IsEnabled=which.IsEnabled=!nine;
                if(nine)columns.Text=rows.Text="3";
                trim.IsChecked=nine;redraw();
            };
            mode.SelectionChanged+=(s,e)=>setMode();rows.TextChanged+=(s,e)=>redraw();columns.TextChanged+=(s,e)=>redraw();preview.SizeChanged+=(s,e)=>redraw();
            setMode();
            ok.Click+=(s,e)=>{
                try {
                    var frames=Artwork.Grid(sheet,cols,linesCount,trim.IsChecked==true,clear.IsChecked==true);
                    var changed=pet.Copy();
                    bool nine=mode.SelectedIndex==0;
                    if(nine)Samples.ApplyNine(changed,frames);
                    else changed.Clips[which.SelectedIndex].Replace(frames);
                    changed.Check();
                    ChangeStart();pet=changed;sampleId=-1;Refresh(nine?0:which.SelectedIndex);
                    w.DialogResult=true;Toast(nine?"已套用整套动作。点击下方缩略图预览。":"已切分 "+frames.Length+" 帧");
                } catch(Exception ex) {status.Text=ex.Message;}
            };
            w=Dialog("导入动作表",850,627,Rows(DialogTitle("把一张图切成多个动作","检查紫色分割线是否穿过角色。动作图应等距排列，每格只放一帧。"),
                MainAndSide(Tile(preview),new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},249),footer));
            w.ShowDialog();
        }
        void SavePng(BitmapSource src,string name,Window owner) {
            var dlg=new SaveFileDialog{Title="保存透明 PNG",FileName=Info.SafeName(name)+".png",Filter="PNG 图片|*.png",DefaultExt=".png"};
            if(dlg.ShowDialog(owner)!=true)return;
            try{Package.Atomic(dlg.FileName,t=>File.WriteAllBytes(t,Images.Encode(src)));}
            catch(Exception ex){MessageBox.Show(owner,ex.Message,"保存失败");}
        }
        void ExportComplete(string path,bool customIcon) {
            Window w=null;
            var column=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            var icon=new Image{Source=pet.Thumbnail(Act.Idle),Width=84,Height=84,Margin=Gap(0,15)};
            column.Children.Add(icon);
            var title=Txt("桌宠打包好了",20,"#302D45",true);title.HorizontalAlignment=HorizontalAlignment.Center;column.Children.Add(title);
            var filename=Txt(Path.GetFileName(path)+"   ·   "+(new FileInfo(path).Length/1048576.0).ToString("0.00")+" MB",14,"#6954DA",true);
            filename.Margin=Gap(9,7);filename.HorizontalAlignment=HorizontalAlignment.Center;column.Children.Add(filename);
            var tip=Hint("只需分享这个 EXE，接收者无需安装工坊。为了日后继续修改，建议另外保存 .sprout 工程。"+(customIcon?"":" 本次使用了默认程序图标。"));
            tip.TextAlignment=TextAlignment.Center;tip.MaxWidth=372;column.Children.Add(tip);
            var buttons=Pair(Btn("打开文件夹",()=>{Process.Start("explorer.exe","/select,\""+path+"\"");w.Close();},"open"),
                Btn("完成",()=>w.Close(),"check","Primary"));
            buttons.Margin=Gap(19);
            w=Dialog("导出完成",485,397,Rows(new Border(),column,buttons,26));w.ShowDialog();
        }
        void Help() {
            Window w=null;
            var body=new StackPanel();
            string[][] sections={
                new[]{"01    做出第一只桌宠","拖一张 PNG、JPG 或 GIF 到形象页，也可粘贴截图。照片会打开本地抠图工具。选好名字和大小，点「放到桌面」。编辑时桌面上的预览也会同步更新。"},
                new[]{"02    让它动起来","点击底部动作，或按 1～8 预览。单张图使用内置动效。动作页可单独替换每个动作，多选图片可组成序列，支持 GIF、切分网格图、逐帧修边和调整时长。"},
                new[]{"03    桌面操作","按住拖动，滚轮缩放，按鼠标中键投喂小饼干，右键打开菜单。鼠标穿透或隐藏后，双击系统托盘中的桌宠图标找回。选择「退出桌宠」即可结束。工坊里的试养会随工坊关闭。"},
                new[]{"04    保存和分享","Ctrl+S 保存 .sprout 工程，Ctrl+Shift+S 另存，Ctrl+O 打开。Ctrl+E 导出独立 EXE。点「导出动图」保存 GIF 预览。发布版未签名，跨电脑下载可能出现 Windows 安全提示。只运行来自可信来源的程序。"},
                new[]{"05    快捷键","Ctrl+Z 撤销，Ctrl+Y 重做，Ctrl+V 粘贴图片，空格暂停预览，F5 放出或收回桌宠。按 Esc 退出子窗口。"},
                new[]{"本地处理和许可","SproutPet 0.2.0 · Windows x64。除手动使用 AI 生图外，导入、抠图、编辑和打包均在本机进行。AI 密钥只留在当前窗口内存中，不包含在导出文件里。请使用自己拥有或获授权的素材。"},
                new[]{"鸣谢","智能抠图使用 Qin 等人的 U²-Netp（Apache 2.0），从 rembg 提供的 ONNX 版本转换为 WinML 兼容格式。精细毛发和低对比度背景可能需要手动修正。"}
            };
            foreach(var s in sections) {var heading=Txt(s[0],14,"#5242B9",true);heading.Margin=Gap(0,4);body.Children.Add(heading);var p=Hint(s[1],0);p.FontSize=13.5;p.LineHeight=23;p.Foreground=ColorBrush("#4F556D");p.Margin=new Thickness(0,0,14,16);body.Children.Add(p);}
            var license=Btn("查看开源许可",()=>{
                var t=new TextBox{Text=System.Text.Encoding.UTF8.GetString(Info.Resource("License"))+"\n\n"+System.Text.Encoding.UTF8.GetString(Info.Resource("ModelLicense")),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top};
                Dialog("许可 · MIT 与 Apache 2.0",750,580,t,w).ShowDialog();
            },"open","Link");
            var footer=Pair(license,Btn("知道了",()=>w.Close(),"check","Primary"),1,0);footer.Margin=Gap(13);license.HorizontalAlignment=HorizontalAlignment.Left;
            w=Dialog("使用说明",642,670,Rows(DialogTitle("芽伴 · 桌宠工坊","用自己的画和照片，做一只住在桌面上的小伙伴。"),
                new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},footer,26));w.ShowDialog();
        }
    }
}
