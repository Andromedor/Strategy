# Offline Foley mix. Use the original artillery.wav from b41327f and the unchanged CC0 source assets.
param([Parameter(Mandatory=$true)][string]$SourceDirectory,
      [Parameter(Mandatory=$true)][string]$TargetDirectory)
$source=(Resolve-Path -LiteralPath $SourceDirectory).Path
$target=(Resolve-Path -LiteralPath $TargetDirectory).Path
Add-Type -TypeDefinition @"
using System;
using System.IO;

public static class StrategyFoleyMix
{
    const int Rate=32000;
    static readonly double Tau=2*Math.PI;
    static readonly Random Rng=new Random(47021);
    static double[] Read(string path)
    {
        using(var br=new BinaryReader(File.OpenRead(path)))
        {
            if(br.ReadUInt32()!=0x46464952) throw new IOException("Expected PCM WAV");
            br.ReadUInt32();
            if(br.ReadUInt32()!=0x45564157) throw new IOException("Expected WAVE");
            int rate=0,bits=0,channels=0,format=0;
            while(br.BaseStream.Position+8<=br.BaseStream.Length)
            {
                uint id=br.ReadUInt32(); int size=br.ReadInt32();
                long end=br.BaseStream.Position+size+(size&1);
                if(id==0x20746d66)
                {
                    format=br.ReadUInt16(); channels=br.ReadUInt16(); rate=br.ReadInt32();
                    br.ReadInt32();br.ReadUInt16();bits=br.ReadUInt16();
                }
                if(id==0x61746164)
                {
                    if(format!=1||bits!=16||channels!=1||rate!=Rate) throw new IOException("Expected mono PCM16 32 kHz: "+path);
                    var x=new double[size/2];for(int i=0;i<x.Length;i++)x[i]=br.ReadInt16()/32768.0;
                    return x;
                }
                br.BaseStream.Position=end;
            }
            throw new IOException("Missing data chunk");
        }
    }
    static double Env(double t,double duration,double fade)
    { return Math.Max(0,Math.Min(1,Math.Min(t/.004,(duration-t)/fade))); }
    static void Sample(double[] x,double[] src,double at,double start,double duration,double speed,double gain,double lowpass,double fade)
    {
        int offset=(int)(at*Rate); double lp=0,k=1-Math.Exp(-Tau*lowpass/Rate);
        for(int i=0;i<duration*Rate && offset+i<x.Length;i++)
        {
            double j=(start*Rate)+i*speed;int n=(int)j;
            if(n>=src.Length-1)break;
            double s=src[n]+(src[n+1]-src[n])*(j-n);lp+=k*(s-lp);
            x[offset+i]+=gain*lp*Env(i/(double)Rate,duration,fade);
        }
    }
    static void Pressure(double[] x,double at,double duration,double gain,double attack,double decay,double low,double high)
    {
        int offset=(int)(at*Rate); double a=0,b=0,k1=1-Math.Exp(-Tau*low/Rate),k2=1-Math.Exp(-Tau*high/Rate);
        for(int i=0;i<duration*Rate && offset+i<x.Length;i++)
        {
            double t=i/(double)Rate,n=Rng.NextDouble()*2-1;
            a+=k1*(n-a);b+=k2*(n-b);
            x[offset+i]+=(b-a)*gain*Math.Min(1,t/attack)*Math.Exp(-t/decay)*Env(t,duration,.05);
        }
    }
    static void Thud(double[] x,double at,double gain,double frequency,double decay)
    {
        int offset=(int)(at*Rate); double phase=0;
        for(int i=0;i<Math.Min(decay*7,.95)*Rate && offset+i<x.Length;i++)
        {
            double t=i/(double)Rate; phase+=Tau*(frequency*.64+frequency*.36*Math.Exp(-t/.045))/Rate;
            double env=Math.Min(1,t/.003)*Math.Exp(-t/decay);
            x[offset+i]+=gain*env*(Math.Sin(phase)+.28*Math.Sin(phase*1.93));
        }
    }
    static void Clank(double[] x,double at,double gain,double pitch)
    {
        int offset=(int)(at*Rate);
        for(int i=0;i<.32*Rate && offset+i<x.Length;i++)
        {
            double t=i/(double)Rate;
            double v=.58*Math.Sin(Tau*208*pitch*t)+.33*Math.Sin(Tau*571*pitch*t)+.19*Math.Sin(Tau*931*pitch*t);
            x[offset+i]+=gain*v*Math.Min(1,t/.002)*Math.Exp(-t/.035);
        }
        Pressure(x,at,.16,gain*.8,.001,.025,260,4200);
    }
    static void Write(string path,double[] x,double peakTarget)
    {
        for(int i=0;i<x.Length;i++) x[i]=Math.Tanh(x[i]*1.2)*Env(i/(double)Rate,x.Length/(double)Rate,.045);
        double peak=0;foreach(double v in x)peak=Math.Max(peak,Math.Abs(v));
        using(var bw=new BinaryWriter(File.Create(path)))
        {
            bw.Write(0x46464952);bw.Write(36+x.Length*2);bw.Write(0x45564157);bw.Write(0x20746d66);
            bw.Write(16);bw.Write((short)1);bw.Write((short)1);bw.Write(Rate);bw.Write(Rate*2);bw.Write((short)2);bw.Write((short)16);
            bw.Write(0x61746164);bw.Write(x.Length*2);
            foreach(double v in x)bw.Write((short)Math.Round(v*peakTarget/peak*32767));
        }
    }
    public static void Build(string source,string target)
    {
        var artillery=Read(Path.Combine(source,"artillery.wav"));
        var engine=Read(Path.Combine(source,"engine_move.wav"));
        var reload=Read(Path.Combine(source,"reload.wav"));
        var impact=Read(Path.Combine(source,"impact.wav"));

        var heavy=new double[(int)(2.15*Rate)];
        Sample(heavy,artillery,.004,0,1.82,.80,.83,4600,.22);
        Pressure(heavy,.006,.75,1.10,.002,.16,48,900);
        Thud(heavy,.008,.56,92,.21);
        Pressure(heavy,.095,1.8,.42,.018,.48,35,355);
        Sample(heavy,reload,.22,.07,.52,.82,.11,3400,.08);
        Clank(heavy,.17,.065,.76);
        Write(Path.Combine(target,"artillery.wav"),heavy,.77);

        var start=new double[(int)(1.65*Rate)];
        Sample(start,engine,.06,1.30,1.57,.71,.82,1400,.24);
        Thud(start,.05,.23,118,.08);
        Clank(start,.11,.27,.72); Clank(start,.68,.18,.90);
        Sample(start,impact,.62,.25,.35,.84,.8,3200,.06);
        Pressure(start,.42,1.18,.22,.12,.34,150,1950);
        Write(Path.Combine(target,"construction_start.wav"),start,.62);

        var progress=new double[(int)(1.25*Rate)];
        Sample(progress,engine,0,3.15,1.25,1.15,.62,1800,.18);
        Clank(progress,.12,.23,.83);Clank(progress,.40,.20,.91);Clank(progress,.78,.18,.72);
        Pressure(progress,.10,.95,.20,.08,.40,400,2900);
        Write(Path.Combine(target,"construction_progress.wav"),progress,.55);

        var complete=new double[(int)(1.42*Rate)];
        Sample(complete,engine,0,6.25,.85,.86,.66,1350,.28);
        Sample(complete,reload,.34,.06,.48,.72,.42,4400,.10);
        Clank(complete,.46,.24,.68);Clank(complete,.78,.19,1.2);
        Thud(complete,.75,.29,132,.095);
        Pressure(complete,.79,.61,.31,.015,.17,310,2600);
        Write(Path.Combine(target,"construction_complete.wav"),complete,.65);
    }
}
"@
[StrategyFoleyMix]::Build($source,$target)