using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Shapes=System.Windows.Shapes;
using Path=System.IO.Path;

namespace SproutPet
{
    public static class Studio
    {
        [STAThread] public static int Main(string[] args) {
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                var w=new Editor(args.FirstOrDefault());
                return app.Run(w);
            } catch(Exception e) {
                MessageBox.Show(e.GetBaseException().Message,"芽伴启动失败",MessageBoxButton.OK,MessageBoxImage.Warning);
                return 1;
            }
        }
    }

    public sealed partial class Editor
    {
        static Brush Checker() {
            var drawing=new DrawingGroup();
            using(var ctx=drawing.Open()) {
                ctx.DrawRectangle(ColorBrush("#FAFAFF"),null,new Rect(0,0,24,24));
                ctx.DrawRectangle(ColorBrush("#E7E8F1"),null,new Rect(0,0,12,12));
                ctx.DrawRectangle(ColorBrush("#E7E8F1"),null,new Rect(12,12,12,12));
            }
            return Info.Frozen(new DrawingBrush(drawing){TileMode=TileMode.Tile,Viewport=new Rect(0,0,24,24),ViewportUnits=BrushMappingMode.Absolute});
        }
        void SetScene(int n) {
            sceneIndex=n;
            for(int i=0;i<3;i++) Highlight(B(new[]{"Day","Night","Checkered"}[i]),i==n,false);
            var stage=F<Border>("Stage");
            if(n==2) stage.Background=Checker();
            else {
                if(scenes[n]==null) scenes[n]=Images.Decode(Info.Resource(n==0?"day.png":"night.png"));
                stage.Background=Info.Frozen(new ImageBrush(scenes[n]) {Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Bottom});
            }
            actor.GroundFraction=n==1?.83:.80;
            actor.InvalidateVisual();
        }
        void UpdateScale() {
            if(actor.ActualHeight<=0) return;
            double sizeFactor=Info.Clamp(Math.Pow(pet.Config.Size/164.0,.47),.62,1.27);
            actor.Edge=Math.Min(actor.ActualHeight*.52,actor.ActualWidth*.41)*zoom*sizeFactor;
            actor.OffsetX=Info.Clamp(actor.OffsetX,-actor.ActualWidth*.31,actor.ActualWidth*.31);
            actor.OffsetY=Info.Clamp(actor.OffsetY,-Math.Max(0,actor.ActualHeight*.76-actor.Edge),actor.ActualHeight*.12);
            B("Zoom").Content=(int)Math.Round(zoom*100)+"%";
            B("Bigger").IsEnabled=zoom<1.499;B("Smaller").IsEnabled=zoom>.501;
            actor.InvalidateVisual();
        }
        void ZoomBy(double delta) {zoom=Info.Clamp(Math.Round(zoom+delta,2),.5,1.5);UpdateScale();}
        Spot pressedSpot;
        Button spotEditor;
        void InitStage() {
            B("Day").Click+=(s,e)=>SetScene(0);B("Night").Click+=(s,e)=>SetScene(1);B("Checkered").Click+=(s,e)=>SetScene(2);
            B("Smaller").Click+=(s,e)=>ZoomBy(-.10);B("Bigger").Click+=(s,e)=>ZoomBy(.10);
            B("Zoom").Click+=(s,e)=>{zoom=1;UpdateScale();};
            F<Grid>("Scene").MouseWheel+=(s,e)=>{ZoomBy(.1*Math.Sign(e.Delta));e.Handled=true;};
            B("Pause").Click+=(s,e)=>Pause(!actor.Paused);
            B("Treat").Click+=(s,e)=>{SelectAction((int)Act.Pat,false,false);actor.Treat();returnAt=clock.Elapsed.TotalSeconds+2.85;};
            B("Center").Click+=(s,e)=>{actor.OffsetX=actor.OffsetY=0;zoom=1;UpdateScale();SelectAction(0,false,false);};
            var strip=F<UniformGrid>("ActionStrip");
            foreach(var a in Info.Actions) {
                int index=(int)a;
                var b=Btn(Info.Labels[index],()=>SelectAction(index,true,true));
                b.Padding=new Thickness(1,6,1,6);b.Margin=new Thickness(3,0,3,0);
                b.ToolTip=Info.Labels[index]+"   "+(index+1);
                System.Windows.Automation.AutomationProperties.SetName(b,Info.Labels[index]);
                b.MouseDoubleClick+=(s,e)=>{selected=index;OpenTab(1);};
                strip.Children.Add(b);actionButtons[index]=b;
            }
            actor.MouseLeftButtonDown+=(s,e)=>{
                Pause(false);mouseHeld=true;moved=false;mouseTime=clock.Elapsed.TotalSeconds;
                dragFrom=e.GetPosition(actor);pressedSpot=actor.SpotAt(dragFrom);dragOrigin=new Point(actor.OffsetX,actor.OffsetY);
                hoverAt=0;actor.CaptureMouse();e.Handled=true;
            };
            actor.MouseMove+=(s,e)=>{
                if(!mouseHeld)return;
                var point=e.GetPosition(actor);
                if((point-dragFrom).Length>4 || moved) {
                    if(!moved) {moved=true;actor.Dragging=true;SelectAction((int)Act.Lift,true,false);}
                    var dx=dragOrigin.X+point.X-dragFrom.X;
                    actor.SwingTarget=Info.Clamp((dx-actor.OffsetX)*.08,-1,1);
                    actor.OffsetX=dx;actor.OffsetY=dragOrigin.Y+point.Y-dragFrom.Y;UpdateScale();
                }
            };
            actor.MouseLeftButtonUp+=(s,e)=>{
                if(!mouseHeld)return;
                mouseHeld=false;actor.Dragging=false;actor.ReleaseMouseCapture();
                double time=clock.Elapsed.TotalSeconds;
                if(moved) {PreviewTrigger(3);taps=0;}
                else {
                    if(time-previousClick>.43) taps=0;
                    previousClick=time;taps++;
                    if(taps==1 && pressedSpot!=null) {
                        SelectAction(pressedSpot.Action,String.IsNullOrWhiteSpace(pressedSpot.Line),false);
                        if(!String.IsNullOrWhiteSpace(pressedSpot.Line))actor.Say(pressedSpot.Line);
                    } else PreviewTrigger(taps==1?0:taps==2?1:4);
                    pressedSpot=null;
                    if(taps>=3)taps=0;
                }
                e.Handled=true;
            };
            actor.LostMouseCapture+=(s,e)=>{if(mouseHeld){mouseHeld=false;actor.Dragging=false;SelectAction(0,false,false);}};
            actor.MouseEnter+=(s,e)=>{if(!mouseHeld && !previewLock && !actor.Paused)hoverAt=clock.Elapsed.TotalSeconds+.77;};
            actor.MouseLeave+=(s,e)=>hoverAt=0;
        }
        void PreviewTrigger(int i) {
            int slot=pet.Config.Bindings[i];
            if(slot>=0) SelectAction(slot,true,false);
            else SelectAction(0,false,false);
        }
        void SelectAction(int n,bool talk,bool locked) {
            selected=n; previewLock=locked && n!=0;
            Pause(false);actor.Start((Act)n,talk);hoverAt=0;
            returnAt=!previewLock && n!=0 ? clock.Elapsed.TotalSeconds+2.45:0;
            HighlightStrip();
            if(tabIndex==1)RenderMotion();
            if(tabIndex==3)RenderAi();
        }
        void Pause(bool pause) {
            actor.Paused=pause;
            Decorate(B("Pause"),pause?"play":"pause",null);
            F<TextBlock>("LiveText").Text=pause?"已暂停":"实时预览";
            F<Shapes.Ellipse>("LiveDot").Fill=ColorBrush(pause?"#E79E39":"#24B47E");
        }
        void HighlightStrip() {
            for(int i=0;i<actionButtons.Length;i++) {
                var b=actionButtons[i];Highlight(b,i==selected);
                if(i!=selected) { b.Background=ColorBrush("#F7F8FC");b.BorderBrush=ColorBrush("#F0F1F7"); }
                b.BorderThickness=new Thickness(i==selected?1.7:1);
            }
            F<TextBlock>("ActionHint").Text=selected==0?(pet.Config.Spots.Length>0?"试试点它的"+pet.Config.Spots[0].Label:"点击下方动作试一试"):Info.Labels[selected]+"  ·  "+(pet.At((Act)selected).Own?"独立素材":"沿用待机图");
        }
        void RenderStrip() {
            for(int i=0;i<actionButtons.Length;i++) {
                var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
                var image=new Image {Source=pet.Thumbnail((Act)i),Width=48,Height=48,Stretch=Stretch.Uniform,Margin=Gap(0,5)};
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
                stack.Children.Add(image);stack.Children.Add(new TextBlock{Text=Info.Labels[i],HorizontalAlignment=HorizontalAlignment.Center,FontSize=12.5});
                actionButtons[i].Content=stack;
            }
            HighlightStrip();
        }
        void Tick(object sender,EventArgs e) {
            double time=clock.Elapsed.TotalSeconds;
            if(time-lastPulse<.002)return;
            double dt=Info.Clamp(time-lastPulse,.001,.05);lastPulse=time;
            if(WindowState==WindowState.Minimized || actor.Paused || !IsVisible)return;
            if(mouseHeld && !moved && time-mouseTime>.42) {moved=true;actor.Dragging=true;SelectAction((int)Act.Lift,true,false);}
            if(!mouseHeld && !previewLock) {
                if(hoverAt>0 && time>=hoverAt && time-previousClick>2.5 && selected==0) {
                    hoverAt=0;if(pet.Config.Bindings[2]>=0)PreviewTrigger(2);
                }
                if(returnAt>0 && time>=returnAt)SelectAction(0,false,false);
            }
            actor.Advance(dt);
        }
        void InitSettings() {
            var panel=F<StackPanel>("Appearance");
            var picker=Btn("",()=>PickImages(false),null,"Ghost");
            picker.MinHeight=112;picker.Padding=new Thickness(0);
            picker.ToolTip="选择一张图片或动图。也可以将文件拖入窗口，或按 Ctrl+V 粘贴。";
            System.Windows.Automation.AutomationProperties.SetName(picker,"导入图片");
            var box=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            box.Children.Add(Icon("upload",25,"#705DE6"));
            var title=Txt("拖入图片，或点击导入",14.5,"#5143B3",true);
            title.Margin=Gap(7,4);title.HorizontalAlignment=HorizontalAlignment.Center;
            box.Children.Add(title);var desc=Txt("PNG、JPG、GIF   ·   支持 Ctrl+V 粘贴",12,"#8583A5");
            desc.HorizontalAlignment=HorizontalAlignment.Center;box.Children.Add(desc);
            var zone=new Grid();
            zone.Children.Add(new Shapes.Rectangle {RadiusX=13,RadiusY=13,Stroke=ColorBrush("#B7ABF1"),StrokeThickness=1.3,
                StrokeDashArray=new DoubleCollection{4,3},Fill=ColorBrush("#F8F7FF")});
            picker.Content=box;zone.Children.Add(picker);panel.Children.Add(zone);
            Field(panel,"试试内置角色",null,17,8);
            var sampleRow=new UniformGrid{Columns=3,Rows=1,Margin=new Thickness(-4,0,-4,0)};
            for(int i=0;i<3;i++) {
                int id=i;
                var button=Btn("",()=>UseSample(id));
                var pieces=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                var image=new Image{Source=Samples.Make(i).Thumbnail(Act.Idle),Width=35,Height=38,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,6,0)};
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
                pieces.Children.Add(image);pieces.Children.Add(new TextBlock {Text=Samples.Names[i],FontSize=12.5,VerticalAlignment=VerticalAlignment.Center});
                button.Padding=new Thickness(1,6,1,6);button.Content=pieces;button.Margin=new Thickness(4,0,4,0);
                button.ToolTip="换成"+Samples.Names[i]+"的形象和动作";
                System.Windows.Automation.AutomationProperties.SetName(button,Samples.Names[i]);
                sampleButtons[i]=button;sampleRow.Children.Add(button);
            }
            panel.Children.Add(sampleRow);
            Field(panel,"桌宠名字",Btn("保存素材 PNG",ExportReference,"download","Link"),12,6);
            nameField=new TextBox {MaxLength=20,ToolTip="桌宠名称，最多 20 个字"};
            nameField.TextChanged+=(s,e)=>{
                if(syncing)return;
                ChangeStart("name");pet.Config.Name=Info.Clean(nameField.Text,"小伙伴",20);State();
            };
            nameField.LostKeyboardFocus+=(s,e)=>{syncing=true;nameField.Text=pet.Config.Name;syncing=false;};
            panel.Children.Add(nameField);
            sizeValue=Txt("",13,"#6853DD",true);Field(panel,"桌面大小",sizeValue,17,5);
            size=Range(64,360,164,x=>{
                if(syncing)return;
                ChangeStart("size");pet.Config.Size=x;sizeValue.Text=x+" px";UpdateScale();State();
            },4);
            panel.Children.Add(size);
            pinMain=Toggle("固定位置 · 拖到哪里就停在哪里",true,TogglePin);
            pinMain.Margin=Gap(5,0);panel.Children.Add(pinMain);
            var remove=Btn("智能抠图",()=>EditMatte(0),"cut");
            mirror=Btn("镜像翻转",()=>{
                ChangeStart();pet.Config.Mirror=!pet.Config.Mirror;actor.InvalidateVisual();RenderAppearance();State();
            },"mirror");
            var row=Pair(remove,mirror);row.Margin=Gap(7,0);panel.Children.Add(row);
            var extra=new UniformGrid {Columns=3,Rows=1};
            extra.Children.Add(Btn("导入动作表",()=>OpenSheet(true),"grid","Link"));
            spotEditor=Btn("点击彩蛋",EditSpots,"sparkle","Link");
            spotEditor.ToolTip="为耳朵、尾巴等位置设置专属动作和台词";
            extra.Children.Add(spotEditor);extra.Children.Add(Btn("粘贴图片",PasteImage,"copy","Link"));
            extra.Margin=Gap(10);panel.Children.Add(extra);
        }
        void RenderAppearance() {
            bool previous=syncing;syncing=true;
            nameField.Text=pet.Config.Name;size.Value=pet.Config.Size;
            spotEditor.ToolTip=pet.Config.Spots.Length==0?"在图上点选耳朵或尾巴等区域，为它设置专属动作。":"试试点它的"+String.Join("和",pet.Config.Spots.Select(x=>x.Label))+"。点这里编辑位置。";
            sizeValue.Text=pet.Config.Size+" px";
            for(int i=0;i<3;i++) {
                Highlight(sampleButtons[i],sampleId==i);
                if(sampleId!=i){sampleButtons[i].Background=ColorBrush("#FCFCFE");sampleButtons[i].BorderBrush=ColorBrush("#E4E6F0");}
            }
            Highlight(mirror,pet.Config.Mirror);
            if(!pet.Config.Mirror)mirror.BorderBrush=ColorBrush("#DFE1EB");
            syncing=previous;
        }
        void UseSample(int id) {
            ChangeStart();var data=Samples.Make(id);
            pet=data;sampleId=id;
            Refresh(0);actor.Say(pet.Config.Greeting);Toast("已换成"+pet.Config.Name+"，可按 Ctrl+Z 撤销");
        }


        ComboBox motionSlot,motionEffect,particle;
        Slider rate;
        TextBlock rateText,frameInfo;
        TextBox lines;
        Button removeFrames,trimFrames,frameEditor;
        CheckBox useTiming;
        readonly Dictionary<int,int[]> storedTimes=new Dictionary<int,int[]>();
        void InitActions() {
            var panel=F<StackPanel>("Motion");
            motionSlot=Choices(Info.Labels,0,n=>{if(!syncing)SelectAction(n,true,true);});
            var play=Btn("试播",()=>SelectAction(selected,true,true),"play","Link");
            Field(panel,"当前动作",play,0,6);panel.Children.Add(motionSlot);
            frameInfo=Hint("");panel.Children.Add(frameInfo);
            var imports=Pair(Btn("换图 / 多帧",()=>PickImages(true),"photo"),Btn("切分动作表",()=>OpenSheet(false),"grid"));
            imports.Margin=Gap(12,5);panel.Children.Add(imports);
            trimFrames=Btn("抠图",()=>EditMatte(selected),"cut","Link");
            frameEditor=Btn("编辑帧",EditFrames,"motion","Link");
            removeFrames=Btn("还原",ResetAction,"reset","Link");
            removeFrames.ToolTip="移除该动作的单独图片，恢复默认动效。待机图会保留。";
            var tools=new UniformGrid{Columns=3};tools.Children.Add(trimFrames);tools.Children.Add(frameEditor);tools.Children.Add(removeFrames);
            panel.Children.Add(tools);
            var labels=Pair(Txt("动效",14,"#30334B",true),Txt("点缀",14,"#30334B",true));
            labels.Margin=Gap(13,7);panel.Children.Add(labels);
            motionEffect=Choices(Info.Effects,0,n=>{if(!syncing){ChangeStart();pet.Clips[selected].Motion=n;actor.Start((Act)selected);State();}});
            particle=Choices(Info.Particles,0,n=>{if(!syncing){ChangeStart();pet.Clips[selected].Particle=n;actor.Start((Act)selected);State();}});
            panel.Children.Add(Pair(motionEffect,particle));
            rateText=Txt("",12.5,"#6952DB",true);
            Field(panel,"播放速度",rateText,16,3);
            rate=Range(1,30,8,n=>{
                if(syncing)return;
                ChangeStart("rate"+selected);pet.Clips[selected].Fps=n;rateText.Text=n+" 帧 / 秒";State();
            });
            panel.Children.Add(rate);
            useTiming=Toggle("保留原帧时长",true,on=>{
                if(syncing)return;
                int[] durations;
                if(!storedTimes.TryGetValue(selected,out durations))return;
                ChangeStart();pet.Clips[selected].Times=on ? durations:new int[0];
                RenderMotion();State();
            });
            panel.Children.Add(useTiming);
            Field(panel,"动作台词",Btn("说一句",()=>{Pause(false);actor.SayRandom((Act)selected);},null,"Link"),10,5);
            lines=new TextBox {MaxLength=1024,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top,
                Height=78,FontSize=13.5};
            lines.TextChanged+=(s,e)=>{if(!syncing){ChangeStart("line"+selected);pet.Clips[selected].Lines=lines.Text;State();}};
            panel.Children.Add(lines);
            panel.Children.Add(Hint("每行一句，触发时随机说一句。用 {name} 代入名字。"));
        }
        void RenderMotion() {
            bool prior=syncing;syncing=true;
            var c=pet.Clips[selected];var used=pet.Source((Act)selected);
            motionSlot.SelectedIndex=selected;
            frameInfo.Text=(c.Own?"独立素材":"沿用待机图")+"  ·  "+used.Frames.Length+" 帧  ·  "+
                used.Frames[0].PixelWidth+" × "+used.Frames[0].PixelHeight+" px";
            motionEffect.SelectedIndex=c.Motion;particle.SelectedIndex=c.Particle;
            rate.Value=c.Fps;
            if(c.Times.Length>0)storedTimes[selected]=c.Times;
            bool hasTiming=storedTimes.ContainsKey(selected) && storedTimes[selected].Length==c.Frames.Length;
            useTiming.Visibility=hasTiming?Visibility.Visible:Visibility.Collapsed;
            useTiming.IsChecked=c.Times.Length>0;
            rate.IsEnabled=c.Frames.Length>1 && c.Times.Length==0;
            rate.Opacity=rate.IsEnabled?1:.45;
            rateText.Text=!c.Own?"沿用待机":c.Frames.Length<2?"单张图":c.Times.Length>0?"原始节奏":c.Fps+" 帧 / 秒";
            trimFrames.IsEnabled=c.Own;frameEditor.IsEnabled=c.Own;
            lines.Text=c.Lines;
            syncing=prior;
        }
        void ResetAction() {
            ChangeStart();var orig=pet.Clips[selected];var replacement=new Project().Clips[selected];
            if(selected==0)replacement.Replace(orig.Frames,orig.Times);
            replacement.Lines=orig.Lines;
            pet.Clips[selected]=replacement;
            storedTimes.Remove(selected);Refresh(selected);Toast(selected==0?"已还原待机动效，保留了图片":"已还原动效，沿用待机图");
        }
        ComboBox[] triggers=new ComboBox[6];
        ComboBox behaviorPreset;
        TextBox greeting,snackLine;
        CheckBox roam,follow,gravity,rest,chat,onTop,shadow,pixel,pinMain,pinBehavior;
        void TogglePin(bool value) {
            if(syncing)return;
            ChangeStart();pet.Config.SetPinned(value);CustomBehavior();RenderBehavior();
            Toast(value?"已固定，松手后停在原地。再次拖动可以换位置。":"已解除固定，可在互动页设置散步、跟随和下落。",2);
        }
        Slider speed,restAfter,talkAfter;
        TextBlock speedInfo,restInfo,talkInfo;
        void InitBehavior() {
            var panel=F<StackPanel>("Behavior");
            Field(panel,"互动风格",Btn("预览问候",()=>actor.Say(pet.Config.Greeting),null,"Link"),0,6);
            behaviorPreset=Choices(new[]{"活泼好奇","安静陪伴","黏人跟随","自定义"},0,n=>{
                if(syncing)return;
                ChangeStart();var cfg=pet.Config;cfg.Style=n;
                if(n<3) {
                    cfg.Pinned=n==1;cfg.Gravity=false;cfg.Roam=n==0;cfg.Follow=n==2;cfg.Chat=n!=1;cfg.Rest=true;
                    cfg.Speed=new[]{68,40,96}[n];cfg.RestAfter=new[]{90,30,150}[n];
                    cfg.IdleTalkSeconds=n==2?75:0;
                    cfg.Bindings=new[]{new[]{2,4,6,7,7,5},new[]{2,6,-1,0,7,5},new[]{2,4,2,4,6,5}}[n];
                }
                RenderBehavior();State();
            });
            panel.Children.Add(behaviorPreset);
            pinBehavior=Toggle("固定位置 · 仍可拖动和互动",true,TogglePin);
            pinBehavior.Margin=Gap(10,0);panel.Children.Add(pinBehavior);
            Field(panel,"见面第一句话",null,14,7);
            greeting=new TextBox{MaxLength=100};
            greeting.TextChanged+=(s,e)=>{if(!syncing){ChangeStart("hello");pet.Config.Greeting=greeting.Text;State();}};
            panel.Children.Add(greeting);
            Field(panel,"触发动作",Btn("设置点击彩蛋",EditSpots,"sparkle","Link"),12,6);
            string[] list=new[]{"不触发"}.Concat(Info.Labels).ToArray();
            for(int i=0;i<triggers.Length;i++) {
                int which=i;
                triggers[i]=Choices(list,0,n=>{
                    if(syncing)return;
                    ChangeStart();pet.Config.Bindings[which]=n-1;CustomBehavior();
                });
                triggers[i].MinHeight=33;
                var row=Pair(Txt(Info.Triggers[i],13.5,"#52566B"),triggers[i],1,1.15);
                row.Margin=Gap(0,6);panel.Children.Add(row);
            }
            Field(panel,"吃到饼干时说",null,8,6);
            snackLine=new TextBox{MaxLength=100};
            snackLine.TextChanged+=(s,e)=>{if(!syncing){ChangeStart("snack");pet.Config.SnackLine=snackLine.Text;State();}};
            panel.Children.Add(snackLine);
            panel.Children.Add(Separator(9));
            chat=BehaviorSwitch(panel,"显示台词气泡",(cfg,v)=>cfg.Chat=v);
            roam=BehaviorSwitch(panel,"空闲时自由散步",(cfg,v)=>{cfg.Roam=v;if(v){cfg.Follow=false;cfg.Pinned=false;}});
            follow=BehaviorSwitch(panel,"沿水平方向跟着鼠标",(cfg,v)=>{cfg.Follow=v;if(v){cfg.Roam=false;cfg.Pinned=false;}});
            gravity=BehaviorSwitch(panel,"松手后落到任务栏",(cfg,v)=>{cfg.Gravity=v;if(v)cfg.Pinned=false;});
            rest=BehaviorSwitch(panel,"长时间没有摸它时休息",(cfg,v)=>cfg.Rest=v);
            onTop=BehaviorSwitch(panel,"显示在其他窗口上方",(cfg,v)=>cfg.OnTop=v);
            shadow=BehaviorSwitch(panel,"脚下阴影",(cfg,v)=>{cfg.Shadow=v;actor.InvalidateVisual();});
            pixel=BehaviorSwitch(panel,"保留像素画的硬边",(cfg,v)=>{cfg.PixelArt=v;actor.ApplyScaling();});
            speedInfo=Txt("",13,"#6A56E7");Field(panel,"散步速度",speedInfo,14,3);
            speed=Range(15,180,68,x=>{ if(!syncing){ChangeStart("speed");pet.Config.Speed=x;speedInfo.Text=x+" px / 秒";CustomBehavior();} });
            panel.Children.Add(speed);
            restInfo=Txt("",13,"#6A56E7");Field(panel,"多久后休息",restInfo,14,3);
            restAfter=Range(10,600,90,x=>{if(!syncing){ChangeStart("rest");pet.Config.RestAfter=x;restInfo.Text=x+" 秒";CustomBehavior();}},10);
            panel.Children.Add(restAfter);
            talkInfo=Txt("",13,"#6A56E7");Field(panel,"主动说话间隔",talkInfo,14,3);
            talkAfter=Range(0,600,0,x=>{if(!syncing){ChangeStart("talk");pet.Config.IdleTalkSeconds=x;talkInfo.Text=x==0?"关闭":x+" 秒";CustomBehavior();}},15);
            panel.Children.Add(talkAfter);
            panel.Children.Add(Hint("主动说话时从待机台词中随机选择。右键桌宠可以临时调整部分设置。"));
        }
        CheckBox BehaviorSwitch(Panel panel,string title,Action<PetConfig,bool> write) {
            var box=Toggle(title,false,value=>{
                if(syncing)return;
                ChangeStart();write(pet.Config,value);CustomBehavior();RenderBehavior();
            });
            panel.Children.Add(box);return box;
        }
        void CustomBehavior() {
            pet.Config.Style=3;syncing=true;behaviorPreset.SelectedIndex=3;syncing=false;State();
        }
        void RenderBehavior() {
            bool prior=syncing;syncing=true;
            var c=pet.Config;
            behaviorPreset.SelectedIndex=Info.Clamp(c.Style,0,3);greeting.Text=c.Greeting;snackLine.Text=c.SnackLine;
            for(int i=0;i<triggers.Length;i++) triggers[i].SelectedIndex=c.Bindings[i]+1;
            pinMain.IsChecked=pinBehavior.IsChecked=c.Pinned;
            roam.IsChecked=c.Roam && !c.Follow;follow.IsChecked=c.Follow;
            rest.IsChecked=c.Rest;chat.IsChecked=c.Chat;
            gravity.IsChecked=c.Gravity;onTop.IsChecked=c.OnTop;pixel.IsChecked=c.PixelArt;shadow.IsChecked=c.Shadow;
            speed.Value=c.Speed;speedInfo.Text=c.Speed+" px / 秒";
            restAfter.Value=c.RestAfter;restInfo.Text=c.RestAfter+" 秒";restAfter.IsEnabled=c.Rest;
            talkAfter.Value=c.IdleTalkSeconds;talkInfo.Text=c.IdleTalkSeconds==0?"关闭":c.IdleTalkSeconds+" 秒";
            talkAfter.IsEnabled=c.Chat;syncing=prior;
        }
    }
}
