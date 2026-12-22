using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SproutPet
{
    // Only the editor references this type. The player has no API implementation or credentials.
    public static class ImageApi
    {
        public const string WanBase="https://dashscope.aliyuncs.com";
        public const string OpenBase="https://api.openai.com/v1";
        public const string WanKeys="https://bailian.console.aliyun.com/cn-beijing/model/settings/api-key";
        public const string OpenKeys="https://platform.openai.com/api-keys";
        const int Limit=32*1024*1024;
        public static Uri Endpoint(int provider,string setting,bool textOnly) {
            if(provider==0) {
                string workspace=(setting??"").Trim();
                if(workspace!="" && !Regex.IsMatch(workspace,@"^[a-zA-Z0-9-]{1,72}$"))
                    throw new InvalidDataException("请填北京地域的业务空间 ID，或留空使用默认地址。");
                string host=workspace==""?WanBase:"https://"+workspace+".cn-beijing.maas.aliyuncs.com";
                return new Uri(host+"/api/v1/services/aigc/multimodal-generation/generation");
            }
            Uri uri;
            if(!Uri.TryCreate(provider==1?OpenBase:setting.Trim().TrimEnd('/'),UriKind.Absolute,out uri) ||
               uri.Scheme!="https" || !String.IsNullOrEmpty(uri.UserInfo) || !String.IsNullOrEmpty(uri.Query) ||
               !String.IsNullOrEmpty(uri.Fragment) || uri.IsLoopback || String.IsNullOrWhiteSpace(uri.Host))
                throw new InvalidDataException("请输入可信服务的 HTTPS 基础地址，例如 https://api.openai.com/v1。");
            return new Uri(uri.AbsoluteUri.TrimEnd('/') + (textOnly?"/images/generations":"/images/edits"));
        }
        public static byte[] OpaqueReference(BitmapSource image) {
            const int side=768;
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()) {
                dc.DrawRectangle(Brushes.White,null,new Rect(0,0,side,side));
                double scale=(side-48)/(double)Math.Max(image.PixelWidth,image.PixelHeight);
                double w=image.PixelWidth*scale,h=image.PixelHeight*scale;
                dc.DrawImage(image,new Rect((side-w)/2,(side-h)/2,w,h));
            }
            var rendered=new RenderTargetBitmap(side,side,96,96,PixelFormats.Pbgra32);rendered.Render(visual);
            var rgb=new FormatConvertedBitmap(rendered,PixelFormats.Bgr24,null,0);
            return Images.Encode(rgb);
        }
        static JavaScriptSerializer Json() { return new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=24}; }
        static StringContent AsJson(object body) {
            return new StringContent(Json().Serialize(body),Encoding.UTF8,"application/json");
        }
        public static HttpRequestMessage Request(int provider,Uri url,string model,string key,string prompt,byte[] image) {
            if (String.IsNullOrWhiteSpace(key) || key.Any(x=>x<33||x>126))
                throw new InvalidDataException("请粘贴有效的 API Key，不要包含空格或换行。");
            if(String.IsNullOrWhiteSpace(model) || model.Length>120)throw new InvalidDataException("请填写图片模型名称。");
            var request=new HttpRequestMessage(HttpMethod.Post,url);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            if(provider==0) {
                var content=new List<object> {new {text=prompt}};
                if(image!=null)content.Add(new {image="data:image/png;base64,"+Convert.ToBase64String(image)});
                object options=image!=null?(object)new {size="1280*1280",n=1,prompt_extend=false,enable_interleave=false}:
                    new {size="1280*1280",n=1,prompt_extend=false};
                request.Content=AsJson(new {model=model,input=new {messages=new[]{new {role="user",content=content}}},parameters=options});
            } else if(image==null) {
                request.Content=AsJson(new {model=model,prompt=prompt,n=1,size="1024x1024"});
            } else {
                var form=new MultipartFormDataContent();
                form.Add(new StringContent(model),"model");form.Add(new StringContent(prompt,Encoding.UTF8),"prompt");
                form.Add(new StringContent("1"),"n");form.Add(new StringContent("1024x1024"),"size");
                var binary=new ByteArrayContent(image);binary.Headers.ContentType=new MediaTypeHeaderValue("image/png");
                form.Add(binary,"image","pet.png");request.Content=form;
            }
            return request;
        }
        static object Child(object source,string name) {
            var obj=source as IDictionary<string,object>;object value;return obj!=null && obj.TryGetValue(name,out value)?value:null;
        }
        static object First(object source) {
            var arr=source as IList;return arr!=null && arr.Count>0?arr[0]:null;
        }
        public static string Result(JSONProvider provider,string json) {
            var obj=Json().DeserializeObject(json);
            if(provider==JSONProvider.Wan) {
                var choice=First(Child(Child(obj,"output"),"choices"));
                var items=Child(Child(choice,"message"),"content") as IList;
                if(items!=null) foreach(var item in items) {
                    string link=Child(item,"image") as string;
                    if(!String.IsNullOrEmpty(link))return link;
                }
            } else {
                var data=First(Child(obj,"data"));
                var b64=Child(data,"b64_json") as string;
                if(!String.IsNullOrEmpty(b64))return b64;
            }
            throw new InvalidDataException("没有得到可用图片。万相需要图片链接，兼容服务需要返回 b64_json。");
        }
        public enum JSONProvider {Wan,Images}
        static async Task<byte[]> Fetch(HttpClient client,HttpRequestMessage request,CancellationToken cancel) {
            using(var res=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false)) {
                int status=(int)res.StatusCode;
                if(!res.IsSuccessStatusCode) {
                    string hint=status==401||status==403?"检查密钥、服务地区、权限和可用余额。":
                       status==429?"服务繁忙或额度不足，请查看服务商控制台。":
                       status==400?"检查图片、模型、提示词和参数是否符合服务要求。":
                       status==404?"检查服务地址及模型名称。":"请查看服务商控制台的请求记录。";
                    throw new InvalidDataException("请求未成功（HTTP "+status+"）。"+hint);
                }
                if(res.Content.Headers.ContentLength>Limit)throw new InvalidDataException("返回的图片过大。");
                using(var s=await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using(var mem=new MemoryStream()) {
                    byte[] block=new byte[65536];int n;
                    while((n=await s.ReadAsync(block,0,block.Length,cancel).ConfigureAwait(false))>0) {
                        if(mem.Length+n>Limit)throw new InvalidDataException("服务返回的数据过大。");
                        mem.Write(block,0,n);
                    }
                    return mem.ToArray();
                }
            }
        }
        public static async Task<byte[]> Send(HttpClient client,int provider,HttpRequestMessage request,CancellationToken cancel) {
            byte[] response=await Fetch(client,request,cancel).ConfigureAwait(false);
            string data=Result(provider==0?JSONProvider.Wan:JSONProvider.Images,Encoding.UTF8.GetString(response));
            if(provider!=0)return Convert.FromBase64String(data);
            Uri url;
            if(!Uri.TryCreate(data,UriKind.Absolute,out url)||url.Scheme!="https"||url.UserInfo.Length!=0||
                !(url.Host.EndsWith(".aliyuncs.com",StringComparison.OrdinalIgnoreCase)||url.Host.EndsWith(".alicdn.com",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("返回的图片地址不在支持的服务域名中。");
            // The download must never inherit the API request's bearer token.
            using(var get=new HttpRequestMessage(HttpMethod.Get,url)) return await Fetch(client,get,cancel).ConfigureAwait(false);
        }
    }

    public sealed partial class Editor
    {
        ComboBox aiProvider,aiGoal,aiLook;
        TextBox aiExtra,aiAddress,aiModel;
        PasswordBox aiKey;
        TextBlock aiNote,aiStatus,aiRef,aiAddressLabel;
        Button aiGo,aiRegister,aiWeb;
        Grid addressHeader;
        CancellationTokenSource cancellation;
        bool aiBusy;
        BitmapSource lastAi;
        int lastGoal,lastSlot;
        Button lastResult;
        readonly string[] looks={"保留原画风","Q 版手绘","像素风","软陶玩偶","水彩绘本"};
        string Prompt() {
            int goal=aiGoal.SelectedIndex;int look=Math.Max(0,aiLook.SelectedIndex);
            string style=look==0?(goal==2?"清晰可爱的扁平手绘风格":"保持参考图的画风"):looks[look];
            string common=style+"，主体完整，清楚轮廓，细节适合缩小到 128 像素。背景是完全平整的纯白色，不要渐变，不要阴影，不要文字和格线。";
            string note=Info.Clean(aiExtra.Text,"",500);
            if(goal==2)return "为 Windows 桌宠设计一个独立原创角色，正方形，全身正面待机姿势，居中，四周留白。"+common+"角色描述："+note;
            string consistency="依据参考角色作画，严格保留体型、颜色、花纹和装饰，不改变角色身份。";
            if(goal==1)return consistency+"仅生成一张正方形全身图，居中，四周留白。动作："+new[]{"正面坐着待机","侧面朝右迈步","被摸头后开心闭眼","被提起，双脚悬空","开心跳跃","蜷缩睡觉","好奇地探头","受惊瞪大眼睛"}[selected]+"。"+common+note;
            return consistency+"一张正方形动作表，九个相同大小的正方形区域，严格三行三列，无分割线。每格正中央只放一个完整的角色，四边留出 12% 空白，脚底对齐，造型比例完全一致。"+
                "第一行从左至右：正面坐着睁眼、完全相同姿势闭眼、开心被摸头（不要画人手）。第二行：侧面面向右走路的连续三帧，左脚在前、双脚交错、右脚在前。"+
                "第三行：蜷缩睡觉、被提起双脚悬空（不要出现手）、开心跳跃。"+common+note;
        }
        void WebPage(string url) {
            try {Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
            catch(Exception ex){Error(ex,"没能打开默认浏览器。");}
        }
        void InitAi() {
            var panel=F<StackPanel>("Generate");
            var note=new StackPanel();note.Children.Add(Txt("不用密钥也能做动作",14,"#5140B1",true));
            note.Children.Add(Hint("复制提示词，和原图一起交给常用的生图工具。把生成的九宫格带回来，工坊会帮你切图。",4));
            var shortcuts=Pair(Btn("复制提示词",()=>{try{Clipboard.SetText(Prompt());Toast("已复制当前任务的提示词");}catch{Toast("复制失败，请稍后重试。");}},"copy"),
                Btn("导入动作表",()=>OpenSheet(true),"grid"));
            shortcuts.Margin=Gap(10);note.Children.Add(shortcuts);
            var reference=Btn("保存参考图或九宫格 PNG",ExportReference,"download","Link");reference.Margin=Gap(5);note.Children.Add(reference);
            panel.Children.Add(Tile(note,ColorBrush("#F7F6FF")));
            aiRef=Txt("",12.5,"#766BC0");Field(panel,"想生成什么",aiRef,15,6);
            aiGoal=Choices(new[]{"整套九宫格","重绘当前动作","文字生角色"},0,i=>{if(aiProvider!=null){ProviderChange(false);RenderAi();}});
            aiLook=Choices(looks,0,i=>{});
            panel.Children.Add(Pair(aiGoal,aiLook,1.23,1));
            aiExtra=new TextBox {Height=58,MaxLength=500,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=13.5};
            Field(panel,"补充描述",Btn("查看提示词",()=>Warn(Prompt(),"发送前可核对提示词"),null,"Link"),9,4);
            panel.Children.Add(aiExtra);
            aiRegister=Btn("去官网申请密钥",()=>WebPage(aiProvider.SelectedIndex==0?ImageApi.WanKeys:ImageApi.OpenKeys),"external","Link");
            Field(panel,"直接生成 · 可选",aiRegister,12,6);
            aiProvider=Choices(new[]{"阿里云百炼 · 万相（北京）","OpenAI 官方","自定义 OpenAI 兼容接口"},0,n=>ProviderChange(true));
            panel.Children.Add(aiProvider);
            aiNote=Hint("");panel.Children.Add(aiNote);
            aiAddressLabel=Txt("",13.5,"#383951",true);
            addressHeader=Pair(aiAddressLabel,new Border(),1,0);addressHeader.Margin=Gap(10,6);panel.Children.Add(addressHeader);
            aiAddress=new TextBox{MaxLength=300,FontSize=13};
            aiAddress.TextChanged+=(s,e)=>{if(aiKey!=null && aiProvider.SelectedIndex==2)aiKey.Clear();};
            panel.Children.Add(aiAddress);
            aiModel=new TextBox {MaxLength=110,FontSize=13};
            Field(panel,"图片模型",null,11,6);panel.Children.Add(aiModel);
            aiKey=new PasswordBox{MaxLength=512};
            aiWeb=Btn("使用说明",()=>WebPage(aiProvider.SelectedIndex==0?"https://help.aliyun.com/zh/model-studio/get-api-key":"https://developers.openai.com/api/docs/guides/image-generation"),"external","Link");
            Field(panel,"API Key",aiWeb,8,4);panel.Children.Add(aiKey);
            panel.Children.Add(Hint("密钥仅在本次打开期间使用。直接生成会把提示词和所选参考图发送给服务商，可能产生费用。"));
            aiGo=Btn("生成 1 张图片",RunAi,"sparkle","Primary");aiGo.Margin=Gap(12);panel.Children.Add(aiGo);
            aiStatus=Hint("",7);panel.Children.Add(aiStatus);
            lastResult=Btn("重新查看生成结果",ViewAiResult,"photo");lastResult.Visibility=Visibility.Collapsed;panel.Children.Add(lastResult);
            ProviderChange(true);
        }
        void ProviderChange(bool clearKey) {
            int n=aiProvider.SelectedIndex;
            if(clearKey){aiKey.Clear();aiAddress.Text=n==2?ImageApi.OpenBase:"";}
            aiRegister.Visibility=n==2?Visibility.Collapsed:Visibility.Visible;
            aiAddressLabel.Text=n==0?"业务空间 ID（可选）":"接口基础地址（以 /v1 结尾）";
            addressHeader.Visibility=aiAddress.Visibility=n==1?Visibility.Collapsed:Visibility.Visible;
            if(n==0) aiModel.Text=aiGoal.SelectedIndex==2?"wan2.6-t2i":"wan2.6-image";
            else if(clearKey)aiModel.Text=n==1?"gpt-image-2.6-sunburst":"gpt-image-2";
            aiModel.IsReadOnly=n==0;
            aiNote.Text=n==0?"使用北京地域的密钥，空间 ID 可留空。也可填业务空间 ID 使用专属域名。":
                n==1?"需开通相应的图片模型权限。API 单独计费。":"请只使用可信地址。需支持 Images API 并返回 b64_json。修改地址后需要重新填密钥。";
        }
        void RenderAi() {
            if(aiRef==null)return;
            aiRef.Text=aiGoal.SelectedIndex==2?"不上传图片":aiGoal.SelectedIndex==1?"目标 · "+Info.Labels[selected]:"参考 · 待机首帧";
        }
        void CancelAi() {if(cancellation!=null)cancellation.Cancel();}
        async void RunAi() {
            if(aiBusy){CancelAi();return;}
            if(aiKey.SecurePassword.Length==0){aiStatus.Text="请先在上方输入 API Key，或者直接复制提示词。";aiKey.Focus();return;}
            int provider=aiProvider.SelectedIndex,goal=aiGoal.SelectedIndex,slot=selected;
            if(goal==2 && String.IsNullOrWhiteSpace(aiExtra.Text)) {aiStatus.Text="请先在补充描述里写下要画的角色。";aiExtra.Focus();return;}
            Uri url;
            try {url=ImageApi.Endpoint(provider,aiAddress.Text,goal==2);}
            catch(Exception ex){aiStatus.Text=ex.Message;return;}
            string model=aiModel.Text.Trim();
            if(MessageBox.Show(this,"将向 "+url.GetLeftPart(UriPartial.Authority)+" 发送"+(goal==2?"提示词":"待机首帧和提示词")+"，调用 "+model+" 请求 1 张图片。\n\n使用你填写的密钥，服务商可能收费。确定继续吗？",
                "确认生成",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            aiBusy=true;
            var cts=new CancellationTokenSource(TimeSpan.FromMinutes(4));cancellation=cts;
            aiProvider.IsEnabled=aiGoal.IsEnabled=aiAddress.IsEnabled=aiKey.IsEnabled=aiModel.IsEnabled=false;
            aiGo.Content="停止等待";aiStatus.Text="生成中… 可以继续调整桌宠。停止等待不一定会取消计费。";
            try {
                var reference=goal==2?null:provider==0?ImageApi.OpaqueReference(pet.Thumbnail(Act.Idle)):Images.Encode(pet.Thumbnail(Act.Idle));
                using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
                using(var client=new HttpClient(handler){Timeout=TimeSpan.FromMinutes(4)})
                using(var request=ImageApi.Request(provider,url,model,aiKey.Password.Trim(),Prompt(),reference)) {
                    var bytes=await ImageApi.Send(client,provider,request,cts.Token);
                    cts.Token.ThrowIfCancellationRequested();
                    lastAi=Images.Decode(bytes,4096);lastGoal=goal;lastSlot=slot;
                    lastResult.Visibility=Visibility.Visible;aiStatus.Text="生成结果已就绪。应用前请先检查图片。";
                    if(IsActive && tabIndex==3)ViewAiResult();else Toast("图片已生成，回到 AI 生图页查看。");
                }
            } catch(OperationCanceledException){aiStatus.Text="已停止等待或请求超时。再次生成前请核对服务商的计费记录。";}
            catch(InvalidDataException ex){aiStatus.Text=ex.Message;}
            catch(Exception){aiStatus.Text="请求失败或返回的图片无法读取。请检查网络、模型权限和服务商的请求记录。";}
            finally {
                aiBusy=false;cancellation=null;cts.Dispose();
                aiProvider.IsEnabled=aiGoal.IsEnabled=aiAddress.IsEnabled=aiKey.IsEnabled=aiModel.IsEnabled=true;
                Decorate(aiGo,"sparkle","生成 1 张图片");
            }
        }
        void ViewAiResult() {
            if(lastAi==null)return;
            try {
                if(lastGoal==0) { Sheet(lastAi,true);return; }
                var img=MatteDialog(Images.Fit(lastAi,1024),true);if(img==null)return;
                if(lastGoal==1)selected=lastSlot;
                ApplyFrames(new Frameset(new[]{img}),lastGoal==1,"新伙伴");
            } catch(Exception ex){Error(ex,"无法应用生成结果。");}
        }
    }
}
