using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SproutPet
{
    // The editor stage and the portable desktop player use the same renderer.
    public sealed class PetView : FrameworkElement
    {
        readonly Random random = new Random();
        static readonly Brush Ink=BrushOf("#292940"), Blush=BrushOf("#FF6F92"), Gold=BrushOf("#FFBD42"),
            ShadowBrush=BrushOf("#332F2543"), Cloud=BrushOf("#FDFEFDFF"), Purple=BrushOf("#7761E3");
        static readonly Pen BubbleLine=Info.Frozen(new Pen(BrushOf("#222C2550"),1));
        static readonly Pen Rim=Info.Frozen(new Pen(Brushes.White,1.6) {LineJoin=System.Windows.Media.PenLineJoin.Round});
        static readonly Geometry Heart=Info.Frozen(Geometry.Parse("M 0,7 C -14,-2 -5,-11 0,-5 C 5,-11 14,-2 0,7 Z"));
        static readonly Geometry Star=Info.Frozen(Geometry.Parse("M 0,-10 Q 2,-2 8,0 Q 2,2 0,10 Q -2,2 -8,0 Q -2,-2 0,-10 Z"));
        static readonly Geometry Note=Info.Frozen(Geometry.Parse("M -3,4 L -3,-7 6,-9 6,-5 0,-4 0,5 C 0,10 -9,10 -8,6 Q -7,3 -3,4 Z"));
        static readonly Geometry BubbleTip=Info.Frozen(Geometry.Parse("M -7,-1 Q 0,9 2,8 L 7,-1 Z"));
        static readonly Typeface face=new Typeface(new FontFamily("Microsoft YaHei UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        static readonly Typeface display=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        static readonly FormattedText zed=Text("Z",display,17,Purple), bang=Text("!",display,22,Gold);
        static readonly FormattedText zedge=Text("Z",display,17,Brushes.White), bedge=Text("!",display,22,Brushes.White);

        static SolidColorBrush BrushOf(string hex) { return Info.Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))); }
        static FormattedText Text(string s,Typeface f,double em,Brush b) {
            return new FormattedText(s,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,f,em,b,1.0);
        }

        public Project Pet { get; private set; }
        public Act Current { get; private set; }
        public double Time { get; private set; }
        public bool Studio;
        public double Edge;
        public double OffsetX,OffsetY;
        public bool FacingLeft;
        public bool Paused;
        public bool Dragging;
        public double Lean,SwingTarget,FallSpeed;
        double swingVelocity,impactTime=1,impactStrength;
        public void Land(double speed) {
            if(speed<140)return;
            impactTime=0;impactStrength=Info.Clamp(speed/900,.35,1);
        }
        public double GroundFraction=.795;
        public double LoopDuration;
        public Rect SpriteBounds { get; private set; }
        public bool Speaking { get { return talkRemaining>0; } }
        double talkRemaining;
        bool snack;
        static readonly Brush Biscuit=BrushOf("#FFCF6B"), BiscuitEdge=BrushOf("#D58636"), Chip=BrushOf("#874B36");
        static readonly Pen CookieRim=Info.Frozen(new Pen(BrushOf("#79422F"),1.65));
        static readonly Point[] Crumbs={new Point(-5,-4),new Point(3,-7),new Point(7,0),new Point(-7,4),new Point(1,6),new Point(0,0)};
        public void Treat() {
            Paused=false;Start(Act.Pat);snack=true;Say(Pet.Config.SnackLine);
        }
        FormattedText speech;
        int priorLine=-1;
        public PetView() { Cursor=Cursors.Hand; Focusable=false; }
        public void Assign(Project pet) {
            Pet=pet; FacingLeft=false;
            ApplyScaling(); OffsetX=OffsetY=0;
            Start(Act.Idle);
        }
        public void ApplyScaling() {
            RenderOptions.SetBitmapScalingMode(this,Pet.Config.PixelArt ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        }
        public void Start(Act action,bool talk=false) {
            Current=action; Time=0;snack=false;
            if(talk && Pet.Config.Chat) SayRandom(action); else talkRemaining=0;
            InvalidateVisual();
        }
        public void SayRandom(Act action) {
            string[] choices=Pet.At(action).Lines.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            if(choices.Length==0) { talkRemaining=0;return; }
            int next=random.Next(choices.Length);
            if(next==priorLine && choices.Length>1) next=(next+1)%choices.Length;
            priorLine=next;
            Say(choices[next]);
        }
        public void Say(string line) {
            if(!Pet.Config.Chat || string.IsNullOrWhiteSpace(line)) { talkRemaining=0; return; }
            line=Info.Clean(line.Replace("{name}",Pet.Config.Name),"",120);
            speech=Text(line,face,Studio?14:13,Ink);
            speech.MaxTextWidth=Math.Min(216,Math.Max(102,ActualWidth-38));
            speech.MaxLineCount=3; speech.Trimming=TextTrimming.CharacterEllipsis;
            talkRemaining=Math.Min(6,2.5+line.Length*.055); InvalidateVisual();
        }
        public void Advance(double dt) {
            if(Paused || Pet==null) return;
            Time+=dt;talkRemaining-=dt;impactTime+=dt;
            if(!Dragging)SwingTarget=0;
            double step=dt;
            while(step>0) {
                double h=Math.Min(step,.008);
                swingVelocity+=((SwingTarget-Lean)*144-17*swingVelocity)*h;
                Lean+=swingVelocity*h;step-=h;
            }
            InvalidateVisual();
        }
        Matrix inverse=Matrix.Identity;
        Rect local;
        public bool IsOver(Point p) { return SpriteBounds.Contains(p); }
        public Spot SpotAt(Point point) {
            if(Pet==null || local.Width<.1 || local.Height<.1 || Pet.Config.Spots.Length==0)return null;
            var p=inverse.Transform(point);
            Spot winner=null;double score=1;
            foreach(var spot in Pet.Config.Spots) {
                double dx=(p.X-local.Left-spot.X*local.Width);
                double dy=(p.Y-local.Top-spot.Y*local.Height);
                double radius=spot.Radius*Math.Max(local.Width,local.Height);
                double dist=(dx*dx+dy*dy)/(radius*radius);
                if(dist<=score){score=dist;winner=spot;}
            }
            return winner;
        }
#if QA
        public Point TestPointAt(double x,double y) {
            var m=inverse;m.Invert();return m.Transform(new Point(local.X+local.Width*x,local.Y+local.Height*y));
        }
#endif
        protected override HitTestResult HitTestCore(PointHitTestParameters p) {
            return IsOver(p.HitPoint) ? new PointHitTestResult(this,p.HitPoint) : null;
        }
        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc);
            if (Pet==null || ActualWidth<=0 || ActualHeight<=0) return;
            var clip=Pet.At(Current);
            var source=Pet.Source(Current);
            double sampleTime=Time;
            if(LoopDuration>0 && source.Frames.Length>1) {
                double cycle=source.Times.Length>0?source.Times.Sum()/1000.0:source.Frames.Length/(double)source.Fps;
                if(cycle<=LoopDuration || Current==Act.Walk)
                    sampleTime=(Time/LoopDuration)*Math.Max(1,Math.Round(LoopDuration/cycle))*cycle;
            }
            var frame=source.Frame(sampleTime);
            if(Current==Act.Lift && FallSpeed>.12 && source.Frames.Length>=4 && clip.Own)
                frame=source.Frames[3];
            double edge=Edge>0 ? Edge : Math.Min(ActualHeight*.50,ActualWidth*.45);
            double t=Time, sx=1, sy=1, angle=0,dx=0,dy=0;
            double floor=(Studio ? ActualHeight*GroundFraction : ActualHeight-8)+OffsetY;
            double cx=ActualWidth*.5+OffsetX;
            double scale=edge/Math.Max(frame.PixelWidth,frame.PixelHeight);
            double w=frame.PixelWidth*scale,h=frame.PixelHeight*scale;
            double phase=LoopDuration>0?2*Math.PI*t/LoopDuration:0;
            double pace=LoopDuration>0?phase*Math.Max(1,Math.Round(LoopDuration/3.6)):t*1.72;
            double breathPhase=LoopDuration>0?phase*Math.Max(1,Math.Round(LoopDuration/2.5)):t*2.6;
            double wave=Math.Sin(breathPhase),breathe=(1-Math.Cos(breathPhase))*.5;
            double fadeIn=1-Math.Exp(-14*t);
            double jiggle=Math.Sin(2*Math.PI*t*1.8);
            double jump=LoopDuration>0 ? (Time/LoopDuration*Math.Max(1,Math.Round(LoopDuration/1.4)))%1 : (t%1.4)/1.4;
            switch(clip.Motion) {
                case 0: sy=1+breathe*.025; sx=1-breathe*.011; angle=wave*.6;break;
                case 1:
                    double f=source.Frames.Length>1?source.Fps/4.0:1.55;
                    double stride=LoopDuration>0?Math.Sin(phase*Math.Max(1,Math.Round(LoopDuration*f))):Math.Sin(t*2*Math.PI*f);
                    dy=-Math.Abs(stride)*edge*(source.Frames.Length>1?.032:.073);
                    angle=stride*(source.Frames.Length>1?1.25:6);sy=1+.018*stride;
                    if(Studio && !Dragging) dx=Math.Sin(pace)*Math.Min(edge*.39,ActualWidth*.16);
                    break;
                case 2:
                    angle=Math.Sin(t*6.2)*6*fadeIn;sy=1-.048*(1-Math.Cos(t*8));
                    sx=1+(1-sy)*.6;dx=w*.025*Math.Sin(t*6.2); break;
                case 3:
                    angle=3.4*Math.Sin(t*4.2)*fadeIn+Lean*15;
                    sy=1+Math.Sin(t*4.2)*.018+FallSpeed*.047;
                    sx=1-.022*FallSpeed;
                    dy=-edge*(.022+.011*wave)*fadeIn*(1-FallSpeed);break;
                case 4:
                    if(jump<.13) { sy=1-.14*Math.Sin(Math.PI*jump/.13);sx=1+(1-sy)*.65; }
                    else if(jump<.74) {
                        double u=(jump-.13)/.61;
                        dy=-edge*.28*4*u*(1-u);angle=-Math.Sin(u*Math.PI*2)*7;
                        sy=1+.046*Math.Sin(u*Math.PI*2);sx=1-.025*Math.Sin(u*Math.PI*2);
                    } else if(jump<.89) { sy=1-.125*Math.Sin((jump-.74)*Math.PI/.15);sx=1+(1-sy)*.78; }
                    break;
                case 5:
                    sy=(clip.Own?1:.91)+.024*Math.Sin(t*1.83);
                    sx=1+.009*Math.Cos(t*1.83);angle=clip.Own?0:-8;break;
                case 6:
                    angle=6.8*Math.Sin(t*3.3)*fadeIn;dx=w*.068*Math.Sin(t*3.3);
                    sy=1-.05*(1-Math.Cos(t*3.3));break;
                case 7:
                    dx=Math.Sin(t*37)*w*.044*Math.Exp(-t*2.8);
                    sy=1+.115*jiggle*Math.Exp(-t*2);dy=-Math.Max(0,Math.Sin(t*10))*edge*.1*Math.Exp(-t*2);break;
            }
            if(impactTime<.38) {
                double squash=.13*impactStrength*Math.Sin(impactTime*29)*Math.Exp(-impactTime*10);
                sy*=1-squash;sx*=1+squash*.62;
            }
            if(Pet.Config.Shadow && Current!=Act.Lift && !Dragging) {
                double radius=Math.Max(.16,.35+dy/edge*.29)*w;
                dc.DrawEllipse(ShadowBrush,null,new Point(cx+dx,floor-1),radius,Math.Max(2,edge*.031));
            }
            bool reverse=FacingLeft ^ Pet.Config.Mirror;
            if (Studio && Current==Act.Walk) reverse=(Math.Cos(pace)<0) ^ Pet.Config.Mirror;
            double pivot=(clip.Motion==3) ? -.85*h : -.24*h;
            var m=Matrix.Identity; m.ScaleAt((reverse?-1:1)*sx,sy,0,0); m.RotateAt(angle,0,pivot); m.Translate(cx+dx,floor+dy);
            var rect=new Rect(-w*.5,-h,w,h);
            var transform=new MatrixTransform(m);
            SpriteBounds=transform.TransformBounds(rect);local=rect;inverse=m;inverse.Invert();
            dc.PushTransform(transform);dc.DrawImage(frame,rect);dc.Pop();
            if(clip.Particle!=0) DrawParticles(dc,clip.Particle,cx+dx,floor+dy-h*sy,w,h,t,edge);
            if(snack && t<1.65)DrawTreat(dc,cx+dx,floor+dy,h,w,t,edge);
            if (speech!=null && talkRemaining>0 && Pet.Config.Chat)
                Bubble(dc,cx+dx,floor+dy-h*sy-14);
        }
        static void DrawTreat(DrawingContext dc,double center,double ground,double height,double width,double t,double size) {
            double u=Info.Clamp(t/.52,0,1);
            double x=center+width*(.61*(1-u)-.025);
            double y=ground-height*.45+(1-u)*height*.29-4*u*(1-u)*height*.48;
            if(t>.52)y+=height*.025*Math.Sin((t-.52)*16);
            if(t<1.24) {
                double k=Info.Clamp(size/131,.66,2.6)*(1-.24*Info.Clamp(Math.Floor((t-.53)/.22),0,3));
                var m=Matrix.Identity;m.Scale(k,k);m.Rotate(-190*(1-u)+Math.Sin(t*9)*17);m.Translate(x,y);
                dc.PushTransform(new MatrixTransform(m));
                dc.DrawEllipse(BiscuitEdge,CookieRim,new Point(0,1.7),12.4,11.8);
                dc.DrawEllipse(Biscuit,CookieRim,new Point(0,-.4),12.4,11.8);
                foreach(var p in Crumbs)dc.DrawEllipse(Chip,null,p,1.75,1.65);
                dc.Pop();
            }
            for(int i=0;i<15;i++) {
                double v=(t-.59-(i%3)*.225)/.57;if(v<=0 || v>=1)continue;
                double sign=i%2==0?1:-1;
                double cx=x+sign*Math.Max(36,width)*(.04+.19*v*(.6+Math.Abs(Math.Cos(5*i))));
                double cy=y+height*(v*v*.40-v*(.24+.11*Math.Sin(i*7)));
                double r=Info.Clamp(size*.014,1.65,4.5)*(1-.66*v);
                dc.PushOpacity(Math.Min(1,(1-v)*3));
                dc.DrawEllipse(i%4==0?Chip:Biscuit,null,new Point(cx,cy),r,r*.84);dc.Pop();
            }
        }
        void Bubble(DrawingContext dc,double center,double bottom) {
            double width=Math.Ceiling(speech.Width)+28, height=Math.Ceiling(speech.Height)+16;
            double x=Info.Clamp(center-width*.5,5,Math.Max(5,ActualWidth-width-5));
            double y=Math.Max(4,bottom-height);
            var box=new Rect(x,y,width,height);
            dc.PushOpacity(Math.Min(1,talkRemaining*4));
            dc.DrawRoundedRectangle(ShadowBrush,null,new Rect(x,y+2,width,height),15,15);
            dc.DrawRoundedRectangle(Cloud,BubbleLine,box,15,15);
            dc.PushTransform(new TranslateTransform(Info.Clamp(center,x+13,x+width-13),y+height-1));
            dc.DrawGeometry(Cloud,null,BubbleTip);dc.Pop();
            dc.DrawText(speech,new Point(x+14,y+7));
            dc.Pop();
        }
        void DrawParticles(DrawingContext dc,int kind,double cx,double top,double w,double h,double t,double edge) {
            int count=kind==4?1:kind==3?3:5;
            for(int i=0;i<count;i++) {
                double cycles=kind==3?.52:.81;
                if(LoopDuration>0)cycles=Math.Max(1,Math.Round(LoopDuration*cycles))/LoopDuration;
                double progress=(t*cycles+i/(double)count)%1;
                double side=(kind==3 || kind==4 || (i%2)==0)?1:-1;
                double x=cx+side*(w*.40+edge*(.06+Math.Sin(i*13+progress*3)*.072));
                double y=top+h*(kind==3?.24:.41)-edge*progress*(kind==3?.46:.58);
                if(kind==4) y=top+Math.Sin(t*7)*4;
                double factor=kind==4?1:Math.Sin(progress*Math.PI);
                double size=Info.Clamp(edge/168,.6,1.55)*(.72+factor*.44);
                dc.PushOpacity(Math.Min(1,factor*2));
                var m=Matrix.Identity;
                m.Scale(size,size);m.Rotate(side*14*Math.Cos(i*2+t*2));m.Translate(x,y);
                dc.PushTransform(new MatrixTransform(m));
                if(kind==1 || kind==2 || kind==5)
                    dc.DrawGeometry(kind==1?Blush:kind==5?Purple:Gold,Rim,kind==1?Heart:kind==5?Note:Star);
                else {
                    var outline=kind==3?zedge:bedge;var form=kind==3?zed:bang;
                    dc.DrawText(outline,new Point(-5,-10));dc.DrawText(outline,new Point(-7,-10));
                    dc.DrawText(outline,new Point(-6,-11));dc.DrawText(outline,new Point(-6,-9));
                    dc.DrawText(form,new Point(-6,-10));
                }
                dc.Pop(); dc.Pop();
            }
        }
    }
}
