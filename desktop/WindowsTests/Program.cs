using Ordex;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text;

if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true")
    throw new InvalidOperationException("Run the network integration suite only on an isolated CI runner.");
static void Assert(bool expected,string what)
{
    if(!expected)throw new Exception(what);
    Console.WriteLine("PASS  "+what);
}
var adapter=Adapter.All().FirstOrDefault()??throw new InvalidOperationException("Private network required.");
var folder=Directory.CreateTempSubdirectory("ordex-ci-");
var store=new Store(folder.FullName);
int requests=0;
bool approved=false;
bool visible=false;
var host=new Host(store,_=>{requests++;return approved;},name=>visible=name!=null);
using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
var ct=timeout.Token;
try {
    await host.Start(adapter);
    var root=new Uri($"https://{adapter.Address}:45921");
    var invitation=JsonDocument.Parse(host.QR()).RootElement;
    bool Pin(X509Certificate? cert)=>cert!=null&&Convert.ToHexString(SHA256.HashData(cert.GetPublicKeyInfo()))==invitation.GetProperty("pin").GetString();
    using var client=new HttpClient(new HttpClientHandler{UseProxy=false,ServerCertificateCustomValidationCallback=(_,cert,_,_)=>Pin(cert)}){BaseAddress=root};
    Task<HttpResponseMessage> Pair(JsonElement qr)=>client.PostAsJsonAsync("/pair",new {name="CI",code=qr.GetProperty("code").GetString()},ct);
    Assert((await client.GetAsync("/read",ct)).StatusCode==HttpStatusCode.Forbidden,"unpaired read denied");
    Assert((await Pair(invitation)).StatusCode==HttpStatusCode.Forbidden&&requests==1,"desktop decline");
    approved=true;
    Assert((await Pair(invitation)).StatusCode==HttpStatusCode.Forbidden&&requests==1,"declined invitation consumed");
    var second=JsonDocument.Parse(host.QR()).RootElement;
    var response=await Pair(second); response.EnsureSuccessStatusCode();
    var token=(await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
    Assert((await Pair(second)).StatusCode==HttpStatusCode.Forbidden,"no replay");
    async Task<ClientWebSocket> Connect(string credential)
    {
        var ws=new ClientWebSocket();
        ws.Options.Proxy=null;
        ws.Options.RemoteCertificateValidationCallback=(_,cert,_,_)=>Pin(cert);
        ws.Options.SetRequestHeader("Authorization","Bearer "+credential);
        try {await ws.ConnectAsync(new Uri($"wss://{adapter.Address}:45921/control"),ct);return ws;}
        catch{ws.Dispose();throw;}
    }
    async Task Reject(string credential)
    {
        try{using var s=await Connect(credential);throw new Exception("Unauthorized session accepted");}
        catch(WebSocketException){Console.WriteLine("PASS  unknown or revoked token denied");}
    }
    await Reject(new string('F',64));
    async Task Hello(ClientWebSocket channel)
    {
        var bytes=new byte[16384];
        var frame=await channel.ReceiveAsync(new ArraySegment<byte>(bytes),ct);
        var hello=JsonDocument.Parse(bytes.AsMemory(0,frame.Count)).RootElement;
        Assert(visible&&hello.GetProperty("rights").GetInt32()==1,"visible view-only session");
    }
    using var socket=await Connect(token);
    await Hello(socket);
    client.DefaultRequestHeaders.Authorization=new("Bearer",token);
    Assert((await client.GetAsync("/read",ct)).StatusCode==HttpStatusCode.Forbidden,"files denied to view-only device");
    if(Input.Interactive())
    {
        var ping=Encoding.UTF8.GetBytes("""{"op":"ping","stamp":739}""");
        await socket.SendAsync(ping,WebSocketMessageType.Text,true,ct);
        var inbox=new byte[2048];
        var pong=await socket.ReceiveAsync(new ArraySegment<byte>(inbox),ct);
        Assert(JsonDocument.Parse(inbox.AsMemory(0,pong.Count)).RootElement.GetProperty("stamp").GetInt32()==739,"heartbeat on active desktop");
        using var display=new ClientWebSocket();
        display.Options.Proxy=null;
        display.Options.RemoteCertificateValidationCallback=(_,cert,_,_)=>Pin(cert);
        display.Options.SetRequestHeader("Authorization","Bearer "+token);
        await display.ConnectAsync(new Uri($"wss://{adapter.Address}:45921/screen?height=480&fps=15"),ct);
        var header=await display.ReceiveAsync(new ArraySegment<byte>(inbox),ct);
        Assert(JsonDocument.Parse(inbox.AsMemory(0,header.Count)).RootElement.GetProperty("codec").GetString()=="jpeg","negotiated JPEG");
        byte[] raw=new byte[4*1024*1024];
        int used=0; WebSocketReceiveResult result;
        do{
            result=await display.ReceiveAsync(new ArraySegment<byte>(raw,used,raw.Length-used),ct);
            used+=result.Count;
        }while(!result.EndOfMessage);
        Assert(used>4&&raw[0]==255&&raw[1]==216&&raw[used-2]==255&&raw[used-1]==217,"complete JPEG frame over pinned WSS");
        display.Abort();
    }else Console.WriteLine("SKIP  runner has no interactive desktop, no image capture");
    socket.Abort();
    while(host.Active!=null)await Task.Delay(50,ct);
    Assert(!visible,"indicator cleared after loss");
    using var again=await Connect(token);
    await Hello(again);
    host.DevicesChanged([]);
    while(host.Active!=null)await Task.Delay(50,ct);
    await Reject(token);
}finally{
    await host.Stop();
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    folder.Delete(true);
}
static class Certificates
{
    public static byte[] GetPublicKeyInfo(this X509Certificate cert)=>
        X509CertificateLoader.LoadCertificate(cert.GetRawCertData()).PublicKey.ExportSubjectPublicKeyInfo();
}
