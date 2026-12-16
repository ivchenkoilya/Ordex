using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;

namespace Ordex;

sealed class Host(Store db,Func<string,bool> confirm,Action<string?> indicate)
{
    const int Port=45921;
    readonly object gate=new();
    readonly Invitation invite=new();
    readonly CancellationTokenSource life=new();
    readonly SemaphoreSlim pairLock=new(1,1);
    WebApplication? server;
    X509Certificate2? cert;
    Session? session;
    bool stopped;
    public Adapter? Network {get;private set;}
    public string? Active {get {lock(gate) return session?.Device.Name;}}
    public List<Device> Devices=>db.Get("devices",new List<Device>());
    public void DevicesChanged(List<Device> devices)
    {
        lock(gate) { db.Save("devices",devices); session?.Cancel(); }
        db.Log("Access list updated");
    }
    static string Hash(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    X509Certificate2 Identity()
    {
        var encrypted=db.Get("identity","");
        if(encrypted!="")
        {
            var bytes=ProtectedData.Unprotect(Convert.FromBase64String(encrypted),null,DataProtectionScope.CurrentUser);
            try {return X509CertificateLoader.LoadPkcs12(bytes,null,X509KeyStorageFlags.UserKeySet);}
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        using var key=RSA.Create(3072);
        var req=new CertificateRequest("CN=ORDEX",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
        using var identity=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddYears(3));
        var raw=identity.Export(X509ContentType.Pfx);
        db.Save("identity",Convert.ToBase64String(ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser)));
        try {return X509CertificateLoader.LoadPkcs12(raw,null,X509KeyStorageFlags.UserKeySet);}
        finally {CryptographicOperations.ZeroMemory(raw);}
    }
    public string QR()
    {
        if(Network==null||cert==null||Active!=null) throw new InvalidOperationException();
        return Encode(new {v=1,ip=Network.ToString(),name=Environment.MachineName,mac=Network.Mac,
            pin=Convert.ToHexString(SHA256.HashData(cert.PublicKey.ExportSubjectPublicKeyInfo())),code=invite.Issue(DateTime.UtcNow)});
    }
    public void CancelQR()=>invite.Cancel();
    public async Task Start(Adapter a)
    {
        cert=Identity();
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{ContentRootPath=AppContext.BaseDirectory,Args=[]});
        builder.Logging.ClearProviders();
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true")builder.Logging.AddConsole().SetMinimumLevel(LogLevel.Debug);
        builder.WebHost.ConfigureKestrel(k=>{
            k.Limits.MaxRequestBodySize=4*1024*1024;
            k.Limits.MaxConcurrentConnections=24;
            k.Limits.MaxConcurrentUpgradedConnections=4;
            k.Listen(a.Address,Port,o=>o.UseHttps(cert));
        });
        builder.Services.AddRateLimiter(o=> {
            o.RejectionStatusCode=429;
            o.AddFixedWindowLimiter("attempts",options=>{options.PermitLimit=12;options.Window=TimeSpan.FromMinutes(1);options.QueueLimit=0;});
        });
        var app=server=builder.Build();
        app.Use(async (HttpContext ctx,RequestDelegate next)=>{
            if(ctx.Connection.RemoteIpAddress is not {} ip||!Fence.Local(a.Address,a.Mask,ip)||ctx.Request.Headers.ContainsKey("Origin"))
            {ctx.Response.StatusCode=403;return;}
            ctx.Response.Headers.CacheControl="no-store";
            try { await next(ctx); }
            catch(OperationCanceledException) {ctx.Abort();}
            catch(Exception e)
            {
                if(!ctx.Response.HasStarted) ctx.Response.StatusCode=e is UnauthorizedAccessException?403:400;
                else ctx.Abort();
                if(e is not WebSocketException) db.Log(e.GetType().Name);
            }
        });
        app.UseWebSockets(new WebSocketOptions{KeepAliveInterval=TimeSpan.FromSeconds(5)});
        app.UseRouting();
        app.UseRateLimiter();
        app.MapPost("/pair",Pair).RequireRateLimiting("attempts");
        app.MapGet("/control",Connect).RequireRateLimiting("attempts");
        app.MapGet("/screen",ctx=>Authorized(ctx,Access.View,s=>s.Video(ctx)));
        app.MapGet("/read",ctx=>Authorized(ctx,Access.Files,s=>s.Files.Download(ctx,s.Token)));
        app.MapPost("/write",ctx=>Authorized(ctx,Access.Files|Access.Write,s=>s.Files.Upload(ctx,s.Token)));
        app.MapPost("/files",ctx=>Authorized(ctx,Access.Files,s=>s.Files.Commands(ctx,s.Device.Rights,s.Token)));
        await app.StartAsync();
        Network=a; db.Log("LAN · "+a); _=Discover(a);
    }
    async Task Discover(Adapter a)
    {
        try {
            using var udp=new UdpClient(new IPEndPoint(IPAddress.Any,Port));
            var answer=Encoding.UTF8.GetBytes("ORDEX/1 "+Environment.MachineName+" "+a.Address);
            while(!life.IsCancellationRequested)
            {
                var msg=await udp.ReceiveAsync(life.Token);
                if(msg.Buffer.AsSpan().SequenceEqual("ORDEX?"u8)&&Fence.Local(a.Address,a.Mask,msg.RemoteEndPoint.Address))
                    await udp.SendAsync(answer,msg.RemoteEndPoint,life.Token);
            }
        } catch(OperationCanceledException){} catch(Exception e){db.Log(e.Message);}
    }
    async Task Pair(HttpContext ctx)
    {
        if(!await pairLock.WaitAsync(0)){ctx.Response.StatusCode=429;return;}
        try
        {
            if(ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is {IsReadOnly:false} limits)limits.MaxRequestBodySize=4096;
            if(ctx.Request.ContentLength is >4096 || Active!=null) {ctx.Response.StatusCode=403;return;}
            var j=await ctx.Request.ReadFromJsonAsync<JsonElement>();
            string name=new(j.Str("name").Where(c=>char.IsLetterOrDigit(c)||" -_".Contains(c)).Take(40).ToArray());
            if(name==""||!invite.Redeem(j.Str("code"),DateTime.UtcNow)) {ctx.Response.StatusCode=403;return;}
            var peer=name+"  ·  "+ctx.Connection.RemoteIpAddress;
            if(!confirm(peer)) {db.Log("Declined · "+peer);ctx.Response.StatusCode=403;return;}
            var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            lock(gate){
                if(stopped||session!=null){ctx.Response.StatusCode=409;return;}
                var devices=Devices; devices.Add(new(name,Hash(token),Access.View)); db.Save("devices",devices);
            }
            db.Log("Paired · "+peer);
            await ctx.Response.WriteAsJsonAsync(new{token});
        } finally {pairLock.Release();}
    }
    static string Digest(HttpContext c)
    {
        string header=c.Request.Headers.Authorization.ToString();
        return header.Length==71&&header.StartsWith("Bearer ",StringComparison.Ordinal)?Hash(header[7..]):"";
    }
    async Task Connect(HttpContext ctx)
    {
        if(!ctx.WebSockets.IsWebSocketRequest){ctx.Response.StatusCode=400;return;}
        Session current;
        lock(gate)
        {
            var device=Devices.FirstOrDefault(d=>d.Digest==Digest(ctx));
            if(device==null||stopped){ctx.Response.StatusCode=403;return;}
            if(session!=null||pairLock.CurrentCount==0){ctx.Response.StatusCode=409;return;}
            invite.Cancel(); current=session=new(device,db,life.Token);
        }
        try
        {
            indicate(current.Device.Name);
            db.Log("Connected · "+current.Device.Name+" · "+ctx.Connection.RemoteIpAddress);
            await current.Control(ctx);
        }
        finally
        {
            current.Cancel();
            db.Log("Disconnected · "+current.Device.Name);
            indicate(null);
            lock(gate) session=null;
        }
    }
    async Task Authorized(HttpContext ctx,Access needed,Func<Session,Task> work)
    {
        Session? s;
        lock(gate) s=session;
        if(s==null||s.Token.IsCancellationRequested||Digest(ctx)!=s.Device.Digest||!s.Device.Rights.HasFlag(needed))
        {ctx.Response.StatusCode=403;return;}
        await work(s);
    }
    public async Task Stop()
    {
        lock(gate) {stopped=true;invite.Cancel();session?.Cancel();}
        life.Cancel(); Network=null;
        if(server!=null)
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await server.StopAsync(timeout.Token);
            await server.DisposeAsync();
        }
        cert?.Dispose();
    }
}
