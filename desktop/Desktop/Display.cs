using System.Drawing;
using System.Drawing.Imaging;
namespace Ordex;

static class Display
{
    static readonly ImageCodecInfo Jpeg=ImageCodecInfo.GetImageEncoders().First(c=>c.FormatID==ImageFormat.Jpeg.Guid);
    public static Forms.Screen At(int i) {
        var screens=Forms.Screen.AllScreens;
        return screens[Math.Clamp(i,0,screens.Length-1)];
    }
    public static Size Scale(Rectangle bounds,int h)
    {
        h=h is 480 or 720 or 1080?Math.Min(bounds.Height,h):bounds.Height;
        return new(Math.Max(2,(bounds.Width*h/bounds.Height)&~1),h&~1);
    }
    public static byte[] Frame(Rectangle r,Size size,int quality)
    {
        using var bitmap=new Bitmap(r.Width,r.Height,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(bitmap)){
            g.CopyFromScreen(r.Location,Point.Empty,r.Size);
            var p=Forms.Cursor.Position;
            if(r.Contains(p)) Forms.Cursors.Default.Draw(g,new Rectangle(p.X-r.X,p.Y-r.Y,24,24));
        }
        using var smaller=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(smaller)){
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Bilinear;
            g.DrawImage(bitmap,0,0,size.Width,size.Height);
        }
        using var stream=new MemoryStream();
        using var options=new EncoderParameters(1);
        options.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,(long)quality);
        smaller.Save(stream,Jpeg,options);return stream.ToArray();
    }
    public static async Task Avc(string exe,Size size,int fps,Func<byte[],Task> send,CancellationToken cancel)
    {
        // ddagrab output 0 is used only for a single physical display.
        var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in new[]{"-nostdin","-loglevel","error","-f","lavfi","-i",$"ddagrab=output_idx=0:framerate={fps}:draw_mouse=1",
            "-vf",$"hwdownload,format=bgra,scale={size.Width}:{size.Height}:flags=fast_bilinear,format=nv12",
            "-c:v","h264_nvenc","-preset","p1","-tune","ull","-zerolatency","1","-bf","0","-g",fps.ToString(),
            "-b:v",size.Height>720?"10M":"5M","-bsf:v","h264_metadata=aud=insert","-f","h264","pipe:1"})start.ArgumentList.Add(arg);
        using var proc=Process.Start(start)??throw new IOException();
        proc.BeginErrorReadLine();
        try
        {
            var stream=proc.StandardOutput.BaseStream;
            var buf=new byte[65536];
            using var frame=new MemoryStream();
            bool seen=false;uint tail=uint.MaxValue;
            while(!cancel.IsCancellationRequested)
            {
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(TimeSpan.FromSeconds(4));
                int len=await stream.ReadAsync(buf,limit.Token);
                if(len==0) throw new IOException("NVENC stopped");
                for(int i=0;i<len;i++)
                {
                    tail=(tail<<8)|buf[i];
                    frame.WriteByte(buf[i]);
                    if(frame.Length>8*1024*1024)throw new IOException();
                    if(tail!=0x00000109)continue;
                    if(seen)
                    {
                        var data=frame.GetBuffer();
                        int end=(int)frame.Length-4;
                        if(end>0&&data[end-1]==0)end--;
                        await send(data.AsSpan(0,end).ToArray());
                        frame.SetLength(0);frame.Write(new byte[]{0,0,0,1,9});
                    }
                    seen=true;
                }
            }
        }
        finally{if(!proc.HasExited)proc.Kill(true);}
    }
}
