using System.Runtime.InteropServices;
using Microsoft.Win32;
namespace Ordex;

sealed record Sample(double? Cpu,int? MHz,double UsedGB,double TotalGB,double? Gpu,double? VramMB,
    double? CpuTemp,double? GpuTemp,double? NetworkKB,long Uptime,object[] Disks);
sealed class Metrics
{
    [StructLayout(LayoutKind.Sequential)] struct Memory {public uint length,percent;public ulong total,free,page,avail,virt,vfree,ext;}
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    ulong lastTotal,lastIdle;
    long lastTime,bytes;
    readonly Dictionary<string,PerformanceCounter> engines=new();
    PerformanceCounter? vram;
    double? gpu,vm;
    long lastGpu=-1;
    public Sample Read()
    {
        lock(engines)
        {
            var now=Environment.TickCount64;
            var mem=new Memory{length=(uint)Marshal.SizeOf<Memory>()};
            if(!GlobalMemoryStatusEx(ref mem)) throw new InvalidOperationException();
            double? cpu=null;
            if(GetSystemTimes(out var idle,out var kernel,out var user)){
                var total=kernel+user;
                if(lastTotal!=0&&total>lastTotal)cpu=Math.Clamp(100d*(1d-(idle-lastIdle)/(double)(total-lastTotal)),0,100);
                lastTotal=total;lastIdle=idle;
            }
            long current=0;
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback))
                try{var s=n.GetIPStatistics();current+=s.BytesReceived+s.BytesSent;}catch(NetworkInformationException){}
            double? speed=lastTime>0&&now>lastTime&&current>=bytes?(current-bytes)*1000d/1024/(now-lastTime):null;
            bytes=current;lastTime=now;
            List<object> disks=[];
            foreach(var d in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed))
                try{if(d.IsReady)disks.Add(new{name=d.Name,free=d.AvailableFreeSpace/1073741824d});}catch(IOException){}
            if(lastGpu<0||now-lastGpu>=3000){
                lastGpu=now;
                try {
                    var names=new PerformanceCounterCategory("GPU Engine").GetInstanceNames().Where(n=>n.EndsWith("engtype_3D")).ToHashSet();
                    foreach(var old in engines.Keys.Except(names).ToArray()){engines[old].Dispose();engines.Remove(old);}
                    foreach(var n in names)if(!engines.ContainsKey(n))engines[n]=new("GPU Engine","Utilization Percentage",n,true);
                    gpu=engines.Count==0?null:Math.Min(100,engines.Values.Sum(x=>x.NextValue()));
                }catch(Exception){gpu=null;}
                try {
                    var instance=new PerformanceCounterCategory("GPU Adapter Memory").GetInstanceNames().First();
                    vram??=new("GPU Adapter Memory","Dedicated Usage",instance,true);
                    vm=vram.NextValue()/1048576d;
                }catch(Exception){vm=null;}
            }
            return new(cpu,Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","~MHz",null) as int?,
                (mem.total-mem.free)/1073741824d,mem.total/1073741824d,gpu,vm,null,null,speed,now/1000,disks.ToArray());
        }
    }
}
