using System;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace SproutPet
{
    public static class Samples
    {
        public static readonly string[] Names={"芽芽","莓莓","小邮差"};
        static readonly string[] Assets={"cat.png","bunny.png","duck.png"};
        static readonly Project[] cache=new Project[3];

        public static Project Make(int id) {
            if (cache[id]==null) {
                var sheet=Images.Decode(Info.Resource(Assets[id]));
                BitmapSource[] frames;
                if (id==2) {
                    // The third row of this hand-composed sheet starts just above two thirds.
                    frames=new BitmapSource[9];
                    int[] cuts={0,(int)(sheet.PixelHeight*.328),(int)(sheet.PixelHeight*.634),sheet.PixelHeight};
                    for(int row=0;row<3;row++) for(int col=0;col<3;col++) {
                        int x=col*sheet.PixelWidth/3;
                        frames[row*3+col]=Artwork.Trim(Images.Raw(new CroppedBitmap(sheet,new Int32Rect(x,cuts[row],
                            (col+1)*sheet.PixelWidth/3-x,cuts[row+1]-cuts[row]))),60);
                    }
                } else frames=Artwork.Grid(sheet,id==0?4:3,3,true);
                var p=new Project();
                p.Config.Name=Names[id];
                p.Config.SnackLine=new[]{"咔嚓！再来一块？","有草莓味的吗？","给你留了半块！"}[id];
                p.Config.Greeting=new[]{ "我在任务栏上发芽啦！", "今天也有草莓吃吗？", "叮咚！有一封给你的信。" }[id];
                p.At(Act.Idle).Lines=new[]{ "要一起晒太阳吗？\n把光标借我玩一下。\n什么时候开饭呀？", "等你忙完，一起去摘草莓吧。\n我的铃铛响啦！", "别着急，慢慢来。\n我在等一封来自春天的信。" }[id];
                p.At(Act.Pat).Lines=new[]{ "呼噜呼噜～\n再摸两下嘛。\n下巴也要！", "给你一颗草莓！\n喜欢你～", "谢谢签收！\n今天的信都送到啦。" }[id];
                p.At(Act.Lift).Lines=new[]{ "我的爪子悬空啦！", "小心我的草莓！", "哎呀，信要掉啦！" }[id];
                p.At(Act.Sleep).Lines=new[]{ "等我睡醒再抓鼠标。","做个甜甜的梦。","明天再出发。" }[id];
                if(id==0)p.Config.Spots=new[] {
                    new Spot{Label="小芽",X=.45,Y=.075,Radius=.105,Action=7,Line="小心，我才刚发芽！"},
                    new Spot{Label="尾巴",X=.84,Y=.78,Radius=.15,Action=4,Line="尾巴不可以拔！"}
                };
                else if(id==1)p.Config.Spots=new[]{
                    new Spot{Label="草莓",X=.52,Y=.10,Radius=.125,Action=6,Line="这一颗留给你。"},
                    new Spot{Label="铃铛",X=.50,Y=.65,Radius=.10,Action=4,Line="叮铃！草莓快递到了。"}
                };
                else p.Config.Spots=new[]{
                    new Spot{Label="邮包",X=.20,Y=.76,Radius=.19,Action=4,Line="有一封写给你的信！"}
                };
                ApplyNine(p,frames,id==0);
                var extra=Images.Decode(Info.Resource(Assets[id].Replace(".png","motion.png")));
                var key=Artwork.Grid(extra,4,4,true);
                // All keyed poses use consistent cell bounds. Hold times match anticipation,
                // lift-off, the flight arc and contact in PetView (1.4 seconds per jump).
                p.At(Act.Walk).Replace(key.Take(4).ToArray());
                p.At(Act.Walk).Fps=10;
                p.At(Act.Lift).Replace(new[]{key[4],key[5],key[6],key[7],key[5],key[4]},
                    new[]{180,135,160,180,135,300});
                p.At(Act.Jump).Replace(new[]{key[8],key[9],key[10],key[9],key[11],key[8]},
                    new[]{168,145,534,181,167,205});
                p.At(Act.Pat).Replace(new[]{key[12],key[13],key[12],key[13]},
                    new[]{130,340,180,500});
                p.At(Act.Sleep).Replace(new[]{key[14],key[15]},new[]{1570,1860});
                p.At(Act.Peek).Replace(new[]{frames[0],frames[1],frames[0],key[8]},
                    new[]{340,100,520,430});
                p.At(Act.Surprise).Replace(new[]{key[8],frames[id==0?3:7],key[8],frames[0]},
                    new[]{75,625,110,740});
                if(id==2)p.At(Act.Surprise).Replace(new[]{key[8],key[4],key[5],frames[0]},new[]{85,465,260,740});
                cache[id]=p;
            }
            return cache[id].Copy();
        }
        public static void ApplyNine(Project p,BitmapSource[] f,bool cat=false) {
            if(f==null || f.Length!=(cat?12:9)) throw new ArgumentException("动作图的数量不正确。");
            p.At(Act.Idle).Replace(new[]{f[0],f[1],f[0],f[1]},new[]{2900,125,4600,135});
            p.At(Act.Walk).Replace(cat ? f.Skip(4).Take(4).ToArray() : new[]{f[3],f[4],f[5],f[4]});
            p.At(Act.Walk).Fps=7;
            p.At(Act.Pat).Replace(new[]{f[2]});
            p.At(Act.Lift).Replace(new[]{f[cat?10:7]});
            p.At(Act.Jump).Replace(new[]{f[cat?11:8]});
            p.At(Act.Sleep).Replace(new[]{f[cat?8:6]});
            p.At(Act.Peek).Replace(new[]{f[cat?9:0]});
            p.At(Act.Surprise).Replace(new[]{f[cat?3:7]});
        }
    }
}
