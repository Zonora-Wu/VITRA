using System;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Dsp;

sealed class AudioAnalyzer : IDisposable {
    public static readonly AudioAnalyzer Shared=new AudioAnalyzer();
    MMDeviceEnumerator devices;
    MMDevice device;
    WasapiLoopbackCapture capture;
    AudioEndpointVolume endpoint;
    volatile AudioBlock latest;
    public AudioBlock RecentBlock {
        get {var block=latest;return block!=null && Board.Now-block.Time<450?block:null;}
    }
    double nextCheck;
    bool running;
    public bool Available {get {return endpoint!=null;}}
    public bool Muted;
    public double Volume;
    public readonly double[] Bars=new double[64],Peaks=new double[64],Needles=new double[2];
    readonly double[] hold=new double[64],velocity=new double[2];
    public string Status="";
    public bool Moving;
    public void Configure(bool active,bool analyze,double now) {
        if(!active) {
            if(running) Dispose();
            return;
        }
        running=true;
        if(now>=nextCheck) {
            nextCheck=now+1500;
            try {
                if(devices==null) devices=new MMDeviceEnumerator();
                var current=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                if(device==null || device.ID!=current.ID) {
                    ReleaseDevice();
                    device=current;
                    endpoint=device.AudioEndpointVolume;
                } else current.Dispose();
                ReadVolume();
            } catch(Exception) {ReleaseDevice();}
        }
        if(!analyze) {
            StopCapture();
            Status="";
            return;
        }
        if(device==null) {Status="无音频设备";return;}
        if(capture!=null && capture.CaptureState==CaptureState.Stopped) StopCapture();
        if(capture==null && now>=retry) {
            retry=now+3000;
            try {
                capture=new WasapiLoopbackCapture(device);
                var format=capture.WaveFormat;
                var processor=new AudioProcessor(format);
                capture.DataAvailable+=(sender,args)=>{
                    var block=processor.Add(args.Buffer,args.BytesRecorded);
                    if(block!=null && sender==capture) latest=block;
                };
                capture.StartRecording();
            } catch(Exception) {StopCapture();retry=now+3000;}
        }
        Status=capture==null?"音频捕获不可用":latest==null || now-latest.Time>600?"未收到音频":"";
    }
    double retry;
    public bool SetVolume(double value,bool toggle) {
        if(endpoint==null) {
            nextCheck=0;
            Configure(true,false,Board.Now);
        }
        if(endpoint==null) return false;
        try {
            if(toggle) endpoint.Mute=!endpoint.Mute;
            else {
                endpoint.MasterVolumeLevelScalar=(float)Math.Max(0,Math.Min(1,value));
                if(value>0 && endpoint.Mute) endpoint.Mute=false;
            }
            ReadVolume();
            return true;
        } catch(Exception) {ReleaseDevice();nextCheck=0;return false;}
    }
    void ReadVolume() {
        Volume=endpoint.MasterVolumeLevelScalar;
        Muted=endpoint.Mute;
    }
    void StopCapture() {
        var old=capture;
        capture=null;
        if(old!=null) {
            try {old.StopRecording();old.Dispose();} catch(Exception) {}
            retry=0;
        }
        latest=null;
    }
    void ReleaseDevice() {
        StopCapture();
        endpoint=null;
        if(device!=null) device.Dispose();
        device=null;
    }
    public void Dispose() {
        ReleaseDevice();
        if(devices!=null) devices.Dispose();
        devices=null;
        running=false;
        nextCheck=0;
        Reset();
    }
    public void Reset() {
        foreach(var values in new[]{Bars,Peaks,Needles,hold,velocity}) Array.Clear(values,0,values.Length);
        Moving=false;
    }
    public void Step(double dt,MusicSettings settings,bool playing) {
        var block=latest;
        if(!playing || block==null || Board.Now-block.Time>450) block=null;
        Moving=false;
        int count=settings.BandCount;
        for(int i=0;i<count;i++) {
            double target=block==null?0:block.Level(i,count,settings.Sensitivity);
            if(target>Bars[i]) Bars[i]+=(target-Bars[i])*(1-Math.Exp(-dt*22));
            else Bars[i]=Math.Max(target,Bars[i]-dt*(settings.Decay?1.6:6));
            if(Bars[i]>=Peaks[i]) {Peaks[i]=Bars[i];hold[i]=.28;}
            else if(hold[i]>0) hold[i]-=dt;
            else Peaks[i]=Math.Max(Bars[i],Peaks[i]-dt*1.2);
            Moving|=Peaks[i]>.001;
        }
        for(int i=0;i<2;i++) {
            double rms=block==null?0:block.Rms[i];
            double target=Math.Max(0,Math.Min(1,(20*Math.Log10(Math.Max(.001,rms))+48)/48));
            double step=Math.Min(.04,dt);
            velocity[i]+=((target-Needles[i])*230-velocity[i]*21)*step;
            Needles[i]=Math.Max(0,Math.Min(1,Needles[i]+velocity[i]*step));
            Moving|=Needles[i]>.001;
        }
    }
}

sealed class AudioBlock {
    public const int Size=2048;
    public readonly double Time=Board.Now;
    public readonly double[] Rms=new double[2];
    readonly double[] energy=new double[Size/2];
    readonly int rate;
    public AudioBlock(Complex[] left,Complex[] right,int sampleRate,double l,double r) {
        rate=sampleRate;
        Rms[0]=Math.Sqrt(l/Size);
        Rms[1]=Math.Sqrt(r/Size);
        FastFourierTransform.FFT(true,11,left);
        FastFourierTransform.FFT(true,11,right);
        for(int i=1;i<energy.Length;i++)
            energy[i]=left[i].X*left[i].X+left[i].Y*left[i].Y+right[i].X*right[i].X+right[i].Y*right[i].Y;
    }
    public double Level(int index,int count,double sensitivity) {
        double range=Math.Min(rate*.49,18000)/40;
        double low=40*Math.Pow(range,index/(double)count);
        double high=40*Math.Pow(range,(index+1.0)/count);
        int start=Math.Max(1,(int)Math.Round(low*Size/rate));
        int end=Math.Min(energy.Length,Math.Max(start+1,(int)Math.Round(high*Size/rate)));
        double power=0;
        for(int i=start;i<end;i++) power+=energy[i];
        return Math.Min(1,Math.Max(0,(10*Math.Log10(Math.Max(power,1e-10))+72)/62*sensitivity));
    }
}

sealed class AudioProcessor {
    static readonly double[] window=BuildWindow();
    static double[] BuildWindow() {
        var values=new double[AudioBlock.Size];
        for(int i=0;i<values.Length;i++) values[i]=.5-.5*Math.Cos(2*Math.PI*i/(values.Length-1));
        return values;
    }
    readonly Complex[] left=new Complex[AudioBlock.Size],right=new Complex[AudioBlock.Size];
    readonly WaveFormat format;
    readonly bool floats;
    int index;
    double l,r;
    public AudioProcessor(WaveFormat format) {
        this.format=format;
        floats=format.Encoding==WaveFormatEncoding.IeeeFloat && format.BitsPerSample==32;
        if(!floats && (format.Encoding!=WaveFormatEncoding.Pcm || format.BitsPerSample!=16))
            throw new NotSupportedException("Unsupported output sample format");
    }
    double Sample(byte[] data,int offset) {
        return floats?BitConverter.ToSingle(data,offset):BitConverter.ToInt16(data,offset)/32768.0;
    }
    public AudioBlock Add(byte[] data,int bytes) {
        AudioBlock result=null;
        int stride=format.BlockAlign,second=format.Channels==1?0:format.BitsPerSample/8;
        for(int offset=0;offset+stride<=bytes;offset+=stride) {
            double a=Sample(data,offset),b=second==0?a:Sample(data,offset+second);
            l+=a*a;r+=b*b;
            left[index]=new Complex{X=(float)(a*window[index])};
            right[index]=new Complex{X=(float)(b*window[index])};
            if(++index==AudioBlock.Size) {
                result=new AudioBlock(left,right,format.SampleRate,l,r);
                index=0;l=r=0;
            }
        }
        return result;
    }
}

static class TrackWaveform {
    public static double[] Decode(string path,double duration,CancellationToken token) {
        using(var file=new AudioFileReader(path)) {
            if(Math.Abs(file.TotalTime.TotalSeconds-duration)>Math.Max(2,duration*.01))
                throw new InvalidOperationException("音频时长与当前歌曲不符");
            var peaks=new double[160];
            var buffer=new float[8192];
            long length=Math.Max(1,file.Length/4),position=0;
            int read;
            while((read=file.Read(buffer,0,buffer.Length))>0) {
                token.ThrowIfCancellationRequested();
                for(int i=0;i<read;i++) {
                    int bin=(int)Math.Min(peaks.Length-1,position++*peaks.Length/length);
                    peaks[bin]=Math.Max(peaks[bin],Math.Abs(buffer[i]));
                }
            }
            return peaks;
        }
    }
}
