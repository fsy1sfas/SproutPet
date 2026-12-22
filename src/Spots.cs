using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shapes=System.Windows.Shapes;

namespace SproutPet
{
    public sealed partial class Editor
    {
        void EditSpots() {
            var spots=pet.Config.Spots.Select(s=>s.Copy()).ToList();
            var image=pet.Thumbnail(Act.Idle);int current=spots.Count>0?0:-1;
            bool updating=false,drag=false,adding=spots.Count==0,flipped=pet.Config.Mirror;
            Window w=null;
            var panel=new Grid {Background=Checker(),ClipToBounds=true,Cursor=Cursors.Cross};
            var picture=new Image {Source=image,Stretch=Stretch.Uniform,RenderTransformOrigin=new Point(.5,.5)};
            if(flipped) picture.RenderTransform=new ScaleTransform(-1,1);
            var overlay=new Canvas {IsHitTestVisible=false,ClipToBounds=true};panel.Children.Add(picture);panel.Children.Add(overlay);
            var tools=new StackPanel();
            var add=Btn("新增区域",()=>{},"plus","Link");
            Field(tools,"点击区域",add,0,6);
            var chooser=new ComboBox();tools.Children.Add(chooser);
            var settings=new StackPanel();tools.Children.Add(settings);
            Field(settings,"区域名字",null,13,6);
            var name=new TextBox {MaxLength=12};settings.Children.Add(name);
            var sizeInfo=Txt("",13,"#6C55D9",true);Field(settings,"点击范围",sizeInfo,13,3);
            var range=Range(4,40,12,x=>{});settings.Children.Add(range);
            Field(settings,"点到时表演",null,10,6);
            var action=Choices(Info.Labels,(int)Act.Jump,a=>{if(!updating&&current>=0)spots[current].Action=a;});
            settings.Children.Add(action);
            Field(settings,"专属台词",null,12,6);
            var line=new TextBox{Height=62,TextWrapping=TextWrapping.Wrap,MaxLength=100,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            settings.Children.Add(line);settings.Children.Add(Hint("留空使用动作台词。支持 {name}。",5));
            var remove=Btn("删除这个区域",()=>{}, "close","Link");remove.Margin=Gap(7);settings.Children.Add(remove);
            var hint=Hint("",0);hint.VerticalAlignment=VerticalAlignment.Center;
            var apply=Btn("保存彩蛋",()=>w.DialogResult=true,"check","Primary");
            var cancel=Btn("取消",()=>w.Close());cancel.Margin=new Thickness(0,0,10,0);
            var footer=Pair(hint,Horizontal(cancel,apply),1,0);footer.Margin=Gap(15);
            Func<Rect> bounds=()=>{
                double k=Math.Min(panel.ActualWidth/image.PixelWidth,panel.ActualHeight/image.PixelHeight);
                double iw=image.PixelWidth*k,ih=image.PixelHeight*k;
                return new Rect((panel.ActualWidth-iw)/2,(panel.ActualHeight-ih)/2,iw,ih);
            };
            Action draw=()=>{
                overlay.Children.Clear();var r=bounds();double side=Math.Max(r.Width,r.Height);
                if(side<=0)return;
                for(int i=0;i<spots.Count;i++) {
                    var s=spots[i];bool chosen=i==current && !adding;
                    double x=r.Left+(flipped?1-s.X:s.X)*r.Width,y=r.Top+s.Y*r.Height,rad=side*s.Radius;
                    var marker=new Shapes.Ellipse{Width=rad*2,Height=rad*2,Stroke=chosen?ColorBrush("#7B5CFF"):Brushes.White,StrokeThickness=2.5,
                        Fill=ColorBrush(chosen?"#607E5FFF":"#48443B83")};
                    Canvas.SetLeft(marker,x-rad);Canvas.SetTop(marker,y-rad);overlay.Children.Add(marker);
                    var label=Txt((i+1).ToString(),12,"#FFFFFF",true);
                    label.HorizontalAlignment=HorizontalAlignment.Center;
                    var badge=new Border {Background=ColorBrush(chosen?"#6954E8":"#555072"),BorderThickness=new Thickness(1.5),
                        BorderBrush=Brushes.White,Width=24,Height=24,CornerRadius=new CornerRadius(13),Child=label};
                    Canvas.SetLeft(badge,x-12);Canvas.SetTop(badge,y-12);overlay.Children.Add(badge);
                }
            };
            Action refresh=()=>{
                updating=true;
                chooser.ItemsSource=spots.Select((s,i)=>(i+1)+"   "+Info.Clean(s.Label,"彩蛋",12)).ToArray();
                chooser.SelectedIndex=adding?-1:current;settings.IsEnabled=current>=0 && !adding;
                add.IsEnabled=spots.Count<6 && !adding;
                if(current>=0 && !adding) {
                    var spot=spots[current];line.Text=spot.Line;name.Text=spot.Label;
                    range.Value=spot.Radius*100;sizeInfo.Text=Math.Round(spot.Radius*100)+"%";action.SelectedIndex=spot.Action;
                }else{name.Text="";line.Text="";sizeInfo.Text="";}
                hint.Text=adding?"点击左边图片，标出一个新位置。":"拖动标记可换位置。单击彩蛋会优先于普通单击。";
                updating=false;draw();
            };
            add.Click+=(s,e)=>{adding=true;refresh();};
            remove.Click+=(s,e)=>{
                if(current<0)return;spots.RemoveAt(current);current=Math.Min(current,spots.Count-1);adding=current<0;refresh();
            };
            name.TextChanged+=(s,e)=>{if(!updating&&current>=0)spots[current].Label=name.Text;};
            name.LostKeyboardFocus+=(s,e)=>{
                if(updating || current<0 || adding)return;
                updating=true;
                chooser.ItemsSource=spots.Select((a,i)=>(i+1)+"   "+Info.Clean(a.Label,"彩蛋",12)).ToArray();chooser.SelectedIndex=current;
                updating=false;
            };
            line.TextChanged+=(s,e)=>{if(!updating&&current>=0)spots[current].Line=line.Text;};
            chooser.SelectionChanged+=(s,e)=>{if(!updating && chooser.SelectedIndex>=0){current=chooser.SelectedIndex;adding=false;refresh();}};
            range.ValueChanged+=(s,e)=>{if(updating || current<0)return;spots[current].Radius=range.Value/100;sizeInfo.Text=Math.Round(range.Value)+"%";draw();};
            Action<Point> place=p=>{
                var rect=bounds();if(current<0||rect.Width<=0||rect.Height<=0)return;
                var x=Info.Clamp((p.X-rect.X)/rect.Width,0,1);
                spots[current].X=flipped?1-x:x;spots[current].Y=Info.Clamp((p.Y-rect.Y)/rect.Height,0,1);draw();
            };
            panel.MouseLeftButtonDown+=(s,e)=>{
                var p=e.GetPosition(panel);var r=bounds();if(!r.Contains(p))return;
                int hit=-1;double best=1;
                for(int i=0;i<spots.Count;i++) {
                    var spot=spots[i];
                    var cp=new Point(r.X+(flipped?1-spot.X:spot.X)*r.Width,r.Y+spot.Y*r.Height);
                    double diff=(p-cp).Length/(Math.Max(r.Width,r.Height)*spot.Radius);
                    if(diff<=best){hit=i;best=diff;}
                }
                if(adding && spots.Count<6) {
                    spots.Add(new Spot{Label="彩蛋 "+(spots.Count+1)});current=spots.Count-1;adding=false;place(p);refresh();
                } else if(hit>=0){current=hit;refresh();}
                else if(current>=0){place(p);}
                drag=true;panel.CaptureMouse();e.Handled=true;
            };
            panel.MouseMove+=(s,e)=>{if(drag && e.LeftButton==MouseButtonState.Pressed)place(e.GetPosition(panel));};
            panel.MouseLeftButtonUp+=(s,e)=>{drag=false;panel.ReleaseMouseCapture();};
            panel.LostMouseCapture+=(s,e)=>drag=false;
            panel.SizeChanged+=(s,e)=>draw();
            refresh();
            w=Dialog("点击彩蛋",845,668,Rows(DialogTitle("藏一个只有你知道的彩蛋","在图上指定耳朵、尾巴或随身物品。最多设置六个区域，桌面和预览都能触发。"),
                MainAndSide(Tile(panel),new ScrollViewer{Content=tools,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},247),footer));
            if(w.ShowDialog()!=true)return;
            foreach(var spot in spots)spot.Validate();
            ChangeStart();pet.Config.Spots=spots.ToArray();
            RenderAppearance();State();SelectAction(0,false,false);
            Toast(spots.Count==0?"已清空彩蛋":"已保存 "+spots.Count+" 个彩蛋，点击预览里的对应位置试试。");
        }
    }
}
