using System.Runtime.InteropServices;
namespace Ordex;

// Slow optional providers run outside the input receive loop.
static class Sensors
{
    [StructLayout(LayoutKind.Sequential)] struct Power { public uint number,max,current,limit,maxIdle,idle; }
    [DllImport("powrprof.dll")] static extern int CallNtPowerInformation(int level,IntPtr input,uint inputSize,[Out] Power[] output,uint size);
    public static int? Clock()
    {
        var cores=new Power[Environment.ProcessorCount];
        if(CallNtPowerInformation(11,IntPtr.Zero,0,cores,(uint)(cores.Length*Marshal.SizeOf<Power>()))!=0)return null;
        return cores.Length>0&&cores[0].current>0?(int)cores[0].current:null;
    }
    internal sealed record Temperatures(double? Cpu,double? Gpu);
    static Temperatures latest=new(null,null);
    static long next;
    static int busy;
    public static Temperatures Read()
    {
        var now=Environment.TickCount64;
        if(now>Interlocked.Read(ref next)&&Interlocked.Exchange(ref busy,1)==0)
        {
            Interlocked.Exchange(ref next,now+6000);
            _=Task.Run(()=>{
                double? cpu=null,gpu=null;
                try{
                    var type=Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                    if(type!=null){
                        dynamic locator=Activator.CreateInstance(type)!;
                        dynamic source=locator.ConnectServer(".",@"root\LibreHardwareMonitor");
                        foreach(dynamic item in source.ExecQuery("SELECT Name, Identifier, Value FROM Sensor WHERE SensorType='Temperature'")){
                            string name=item.Name, id=item.Identifier;
                            if(item.Value==null)continue;
                            double value=Convert.ToDouble(item.Value);
                            if(!double.IsFinite(value))continue;
                            if(id.Contains("cpu")&&(name.Contains("Package")||name.Contains("Tctl")||name.Contains("Tdie")||name.Contains("Core")))
                                cpu=Math.Max(cpu??value,value);
                            if(id.Contains("gpu")&&name.Contains("GPU Core"))gpu=value;
                        }
                    }
                }catch(Exception){}
                try{
                    var smi=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
                    if(gpu==null&&File.Exists(smi)){
                        using var process=Process.Start(new ProcessStartInfo(smi,"--query-gpu=temperature.gpu --format=csv,noheader,nounits -i 0"){
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
                        });
                        if(process!=null){
                            if(!process.WaitForExit(2000))process.Kill();
                            else if(process.ExitCode==0&&int.TryParse(process.StandardOutput.ReadLine(),out int c))gpu=c;
                        }
                    }
                }catch(Exception){}
                finally{Volatile.Write(ref latest,new(cpu,gpu));Interlocked.Exchange(ref busy,0);}
            });
        }
        return Volatile.Read(ref latest);
    }
}
