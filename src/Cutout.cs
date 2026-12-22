using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.AI.MachineLearning;
using Windows.Storage.Streams;

namespace SproutPet
{
    public static class Cutout
    {
        public static BitmapSource Flood(BitmapSource source, int tolerance, int seedX=-1, int seedY=-1) {
            int w = source.PixelWidth, h = source.PixelHeight;
            byte[] p=Images.Pixels(source);
            bool manual=seedX>=0 && seedY>=0;
            int seed = manual ? Info.Clamp(seedY,0,h-1)*w+Info.Clamp(seedX,0,w-1) : Background(p,w,h);
            int b=p[4*seed],g=p[4*seed+1],r=p[4*seed+2];
            bool[] visited=new bool[w*h];
            int[] queue=new int[w*h]; int head=0,tail=0;
            Action<int> push=id=> {
                if(visited[id]) return;
                visited[id]=true;
                int k=id*4;
                double db=p[k]-b,dg=p[k+1]-g,dr=p[k+2]-r;
                double distance=Math.Sqrt(db*db*.2+dg*dg*.5+dr*dr*.3);
                if(distance>tolerance+12 && p[k+3]>8) return;
                double opacity=Info.Clamp((distance-tolerance)/12,0,1);
                p[k+3]=(byte)Math.Round(p[k+3]*opacity);
                if(opacity<.55 || p[k+3]<8) queue[tail++]=id;
            };
            if (manual) push(seed);
            else {
                for(int x=0;x<w;x++) { push(x);push((h-1)*w+x); }
                for(int y=1;y<h-1;y++) { push(y*w);push(y*w+w-1); }
            }
            while(head<tail) {
                int i=queue[head++],x=i%w;
                if(x>0) push(i-1); if(x<w-1) push(i+1);
                if(i>=w) push(i-w); if(i<w*(h-1)) push(i+w);
            }
            return Images.FromPixels(w,h,p);
        }
        static int Background(byte[] p,int w,int h) {
            var ids=new List<int>();
            for(int x=0;x<w;x+=Math.Max(1,w/40)) { ids.Add(x);ids.Add((h-1)*w+x); }
            for(int y=0;y<h;y+=Math.Max(1,h/40)) { ids.Add(y*w);ids.Add(y*w+w-1); }
            return ids.GroupBy(i=>(p[i*4]/16)*256+(p[i*4+1]/16)*16+(p[i*4+2]/16))
                .OrderByDescending(g=>g.Count()).First().First();
        }

        // WinML runs a bundled U²-Netp saliency model entirely in memory and on this PC.
        // No model installer, HTTP request, Python environment or GPU is needed.
        public static async Task<BitmapSource> Subject(BitmapSource source) {
            const int dim=320, len=dim*dim;
            var small = new TransformedBitmap(source,new ScaleTransform((double)dim/source.PixelWidth,(double)dim/source.PixelHeight));
            var pixels=Images.Pixels(small);
            if (pixels.Length!=len*4) throw new InvalidDataException("无法缩放这张图片。");
            var floats=new float[len*3]; float max=1;
            for(int i=0;i<len;i++) for(int j=0;j<3;j++) max=Math.Max(max,pixels[i*4+j]);
            for(int i=0;i<len;i++) {
                floats[i]=(pixels[i*4+2]/max-.485f)/.229f;
                floats[i+len]=(pixels[i*4+1]/max-.456f)/.224f;
                floats[i+len*2]=(pixels[i*4]/max-.406f)/.225f;
            }
            float[] mask;
            using(var stream=new InMemoryRandomAccessStream()) {
                using(var writer=new DataWriter(stream.GetOutputStreamAt(0))) {
                    writer.WriteBytes(Info.Resource("Model"));
                    await writer.StoreAsync(); await writer.FlushAsync(); writer.DetachStream().Dispose();
                }
                stream.Seek(0);
                using(var model = LearningModel.LoadFromStream(RandomAccessStreamReference.CreateFromStream(stream)))
                using(var session = new LearningModelSession(model,new LearningModelDevice(LearningModelDeviceKind.Cpu)))
                using(var tensor=TensorFloat.CreateFromArray(new long[]{1,3,dim,dim},floats)) {
                    var binding=new LearningModelBinding(session);
                    binding.Bind(model.InputFeatures[0].Name,tensor);
                    var result=session.Evaluate(binding,"sprout");
                    var output=(TensorFloat)result.Outputs[model.OutputFeatures[0].Name];
                    mask=output.GetAsVectorView().ToArray();
                    foreach(var value in result.Outputs.Values) (value as IDisposable)?.Dispose();
                }
            }
            float low=mask.Min(),high=mask.Max();
            if (high-low<.001) throw new InvalidDataException("主体不够明显，试试纯色抠图。");
            byte[] original=Images.Pixels(source);
            int w=source.PixelWidth,h=source.PixelHeight;
            for(int y=0;y<h;y++) {
                double v=Info.Clamp((y+.5)*dim/h-.5,0,dim-1.0001);
                int iy=(int)v;double fy=v-iy;
                for(int x=0;x<w;x++) {
                    double u=Info.Clamp((x+.5)*dim/w-.5,0,dim-1.0001);
                    int ix=(int)u;double fx=u-ix;int off=iy*dim+ix;
                    double a=(1-fy)*((1-fx)*mask[off]+fx*mask[off+1])+fy*((1-fx)*mask[off+dim]+fx*mask[off+dim+1]);
                    a=Info.Clamp(((a-low)/(high-low)-.06)/.88,0,1);
                    int k=4*(y*w+x)+3;original[k]=(byte)Math.Round(original[k]*a);
                }
            }
            return Images.FromPixels(w,h,original);
        }
    }
}
