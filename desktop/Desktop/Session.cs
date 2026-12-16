namespace Ordex;
sealed class Session(Device device,Store db,CancellationToken parent)
{
    readonly CancellationTokenSource end=CancellationTokenSource.CreateLinkedTokenSource(parent);
    readonly Input input=new();
    readonly Metrics metrics=new();
    readonly SemaphoreSlim video=new(1,1);
    public Shares Files {get;}=new(db,device.Digest);
    public CancellationToken Token=>end.Token;
    public Device Device=>device;
    bool Has(Access right)=>device.Rights.HasFlag(right);
    public void Cancel(){end.Cancel();input.Release(true);}
    static async Task Send(WebSocket ws,object data,CancellationToken ct)=>
        await ws.SendAsync(Encoding.UTF8.GetBytes(Encode(data)),WebSocketMessageType.Text,true,ct);
    string[] Programs=>db.Get("programs",Array.Empty<string>());
    public async Task Control(HttpContext ctx)
    {
        using var ws=await ctx.WebSockets.AcceptWebSocketAsync();
        using var abort=Token.Register(ws.Abort);
        try{
            await Send(ws,new{op="hello",rights=(int)device.Rights,monitors=Forms.Screen.AllScreens.Select(x=>new{w=x.Bounds.Width,h=x.Bounds.Height}),
                programs=Has(Access.System)?Programs.Select(p=>Path.GetFileNameWithoutExtension(p)):[],
                folders=Has(Access.System)&&Has(Access.Files)?Files.Roots.Select(p=>Path.GetFileName(p)):[]},Token);
            byte[] buf=new byte[65536];
            while(ws.State==WebSocketState.Open&&!Token.IsCancellationRequested)
            {
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(7));
                int len=0;WebSocketReceiveResult result;
                do {
                    if(len>=buf.Length)return;
                    result=await ws.ReceiveAsync(new ArraySegment<byte>(buf,len,buf.Length-len),timeout.Token);
                    if(result.MessageType!=WebSocketMessageType.Text)return;
                    len+=result.Count;
                }while(!result.EndOfMessage);
                using var msg=JsonDocument.Parse(buf.AsMemory(0,len));
                var j=msg.RootElement;
                if(!Input.Interactive())return;
                Token.ThrowIfCancellationRequested();
                switch(j.Str("op")){
                    case "ping": await Send(ws,new{op="pong",stamp=j.GetProperty("stamp").GetInt64()},Token);break;
                    case "stats":
                        var settings=db.Get("mode",0);
                        await Send(ws,new{op="stats",pc=Has(Access.Monitor)?metrics.Read():null,mode=settings,paused=db.Get("pause",false),
                            moved=db.Query("SELECT count(*) FROM journal WHERE state='moved'",r=>r.GetInt32(0))[0]},Token);break;
                    case "clip" when Has(Access.Clipboard):
                        var text=j.Str("text");
                        if(j.Flag("get")){
                            var value=await System.Windows.Application.Current.Dispatcher.InvokeAsync(()=>System.Windows.Clipboard.GetText());
                            await Send(ws,new{op="clip",text=value[..Math.Min(value.Length,16000)]},Token);
                        }else if(text.Length>0)await System.Windows.Application.Current.Dispatcher.InvokeAsync(()=>System.Windows.Clipboard.SetText(text));
                        break;
                    case "action" when Has(Access.System):
                        string act=j.Str("action");int idx=j.Num("index");
                        if(act=="app"&&idx>=0&&idx<Programs.Length){
                            string path=Programs[idx];if(!File.Exists(path)||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new UnauthorizedAccessException();
                            Process.Start(new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)!});
                        } else if(act=="folder"&&Has(Access.Files)&&idx>=0&&idx<Files.Roots.Length){
                            var pi=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
                            pi.ArgumentList.Add(Fence.Resolve(Files.Roots[idx],""));Process.Start(pi);
                        } else Input.Action(act,j.Flag("confirmed"));
                        db.Log("System · "+act);break;
                    default:if(Has(Access.Input))input.Handle(j);break;
                }
            }
        }finally{Cancel();}
    }
    public async Task Video(HttpContext c)
    {
        if(!c.WebSockets.IsWebSocketRequest||!await video.WaitAsync(0,Token)){c.Response.StatusCode=409;return;}
        try{
            using var ws=await c.WebSockets.AcceptWebSocketAsync();
            using var link=CancellationTokenSource.CreateLinkedTokenSource(Token,c.RequestAborted);
            var ct=link.Token;
            using var abort=ct.Register(ws.Abort);
            var query=c.Request.Query;
            int fps=query["fps"].ToString() switch {"60"=>60,"30"=>30,_=>15};
            int.TryParse(query["monitor"],out int monitor);int.TryParse(query["height"],out int height);
            var r=Display.At(monitor).Bounds;var size=Display.Scale(r,height);
            var exe=db.Get("encoder","");
            async Task Packet(byte[] data){
                if(!Input.Interactive())throw new UnauthorizedAccessException();
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(2000);
                await ws.SendAsync(data,WebSocketMessageType.Binary,true,deadline.Token);
            }
            if(query["avc"]=="1"&&File.Exists(exe)&&Forms.Screen.AllScreens.Length==1&&Input.Interactive()){
                try {
                    await Send(ws,new{codec="avc",w=size.Width,h=size.Height},ct);
                    await Display.Avc(exe,size,fps,Packet,ct);
                    return;
                }catch(Exception e)when(!ct.IsCancellationRequested&&ws.State==WebSocketState.Open){db.Log("AVC → JPEG · "+e.Message);}
            }
            await Send(ws,new{codec="jpeg",w=size.Width,h=size.Height},ct);
            int quality=query["fast"]=="1"?52:82;
            double target=1000d/fps;
            while(!ct.IsCancellationRequested&&ws.State==WebSocketState.Open&&Input.Interactive()){
                var watch=Stopwatch.StartNew();
                byte[] frame=Display.Frame(r,size,quality);
                await Packet(frame);
                double elapsed=watch.Elapsed.TotalMilliseconds;
                if(query["auto"]=="1")quality=Math.Clamp(quality+(elapsed>target*1.1?-5:1),32,86);
                if(elapsed<target)await Task.Delay(TimeSpan.FromMilliseconds(target-elapsed),ct);
            }
        } finally {video.Release();}
    }
}
