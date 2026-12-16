using System.Runtime.InteropServices;
namespace Ordex;

sealed class Input
{
    [StructLayout(LayoutKind.Sequential)] struct Mouse { public int x,y,data; public uint flags,time; public nuint extra; }
    [StructLayout(LayoutKind.Sequential)] struct Key { public ushort code,scan; public uint flags,time; public nuint extra; }
    [StructLayout(LayoutKind.Explicit)] struct Payload { [FieldOffset(0)]public Mouse m; [FieldOffset(0)]public Key k; }
    [StructLayout(LayoutKind.Sequential)] struct Event { public uint type;public Payload payload; }
    [DllImport("user32.dll")] static extern uint SendInput(uint count,Event[] events,int size);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desk);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr handle,int index,StringBuilder buffer,int length,out uint needed);
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate,bool force,bool disableWake);
    readonly HashSet<int> held=new(),buttons=new();
    readonly object gate=new();
    bool closed;
    public static bool Interactive()
    {
        var desk=OpenInputDesktop(0,false,1);
        if(desk==IntPtr.Zero)return false;
        try{
            var b=new StringBuilder(128);
            return GetUserObjectInformation(desk,2,b,256,out _)&&b.ToString().Equals("Default",StringComparison.OrdinalIgnoreCase);
        }finally{CloseDesktop(desk);}
    }
    static void Send(params Event[] events)
    {
        if(SendInput((uint)events.Length,events,Marshal.SizeOf<Event>())!=events.Length)
            throw new InvalidOperationException("Input blocked");
    }
    static Event Keyboard(int code,bool up,bool unicode=false)=>new(){type=1,payload=new(){k=new(){
        code=unicode?(ushort)0:(ushort)code,scan=unicode?(ushort)code:(ushort)0,
        flags=(up?2u:0)|(unicode?4u:code is >=33 and <=40 or 45 or 46 or 91 or 92 or 163 or 165?1u:0)}}};
    static void Pointer(uint flags,int x=0,int y=0,int data=0)=>Send(new Event{payload=new(){m=new(){x=x,y=y,data=data,flags=flags}}});
    static void Button(int id,bool up)=>Pointer((uint)(2<<(2*id+(up?1:0))));
    public void Release(bool end=false)
    {
        lock(gate)
        {
            closed|=end;
            foreach(var k in held)try{Send(Keyboard(k,true));}catch(InvalidOperationException){}
            foreach(var b in buttons)try{Button(b,true);}catch(InvalidOperationException){}
            held.Clear();buttons.Clear();
        }
    }
    public void Handle(JsonElement j)
    {
        lock(gate)
        {
            if(closed||!Interactive())return;
            int k=j.Num("key"),b=Math.Clamp(j.Num("button"),0,2);
            switch(j.Str("op"))
            {
                case "release": Release();break;
                case "move": Pointer(1,Math.Clamp(j.Num("x"),-4096,4096),Math.Clamp(j.Num("y"),-4096,4096));break;
                case "point":
                    var r=Display.At(j.Num("monitor")).Bounds;
                    SetCursorPos(r.X+(int)Math.Round(j.Real("x")*(r.Width-1)),r.Y+(int)Math.Round(j.Real("y")*(r.Height-1)));break;
                case "wheel": Pointer(0x800,data:Math.Clamp(j.Num("dy"),-1200,1200));break;
                case "down": if(buttons.Add(b))Button(b,false); break;
                case "up": if(buttons.Remove(b))Button(b,true);break;
                case "click": if(!buttons.Contains(b)) {buttons.Add(b);Button(b,false);Button(b,true);buttons.Remove(b);} break;
                case "key" when k is >=8 and <=254:
                    if(j.Flag("down")){held.Add(k);Send(Keyboard(k,false));}
                    else if(held.Remove(k)) Send(Keyboard(k,true));
                    break;
                case "text":
                    foreach(var chunk in j.Str("text").Chunk(128))
                        Send(chunk.SelectMany(c=>new[]{Keyboard(c,false,true),Keyboard(c,true,true)}).ToArray());
                    break;
            }
        }
    }
    public static void Action(string op,bool confirmed)
    {
        var code=op switch{"volume+"=>175,"volume-"=>174,"mute"=>173,"play"=>179,"next"=>176,"previous"=>177,_=>0};
        if(code!=0){Send(Keyboard(code,false),Keyboard(code,true));return;}
        if(!confirmed)throw new UnauthorizedAccessException();
        switch(op)
        {
            case "lock": LockWorkStation();break;
            case "sleep":SetSuspendState(false,false,false);break;
            case "shutdown": case "restart":
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),op=="restart"?"/r /t 0":"/s /t 0"){UseShellExecute=false});break;
            default: throw new UnauthorizedAccessException();
        }
    }
}
