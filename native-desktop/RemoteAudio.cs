using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Alvis.Native;

// WASAPI loopback reads only the default render endpoint. The microphone is
// never opened. PCM16 mono at 24 kHz, 40 ms per network packet.
internal sealed class AudioPackets
{
    public const int Rate=24000,Size=1920;
    readonly BufferedWaveProvider pending;
    readonly IWaveProvider pcm;
    readonly int threshold;
    sealed class Mono(ISampleProvider source):ISampleProvider
    {
        readonly int channels=source.WaveFormat.Channels;
        float[] samples=[];
        public WaveFormat WaveFormat{get;}=WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate,1);
        public int Read(float[] buffer,int offset,int count)
        {
            if(samples.Length<count*channels)samples=new float[count*channels];
            int frames=source.Read(samples,0,count*channels)/channels;
            for(int i=0;i<frames;i++){
                float sum=0;
                for(int j=0;j<channels;j++)sum+=samples[i*channels+j];
                buffer[offset+i]=sum/channels;
            }
            return frames;
        }
    }
    public AudioPackets(WaveFormat format)
    {
        if(format is WaveFormatExtensible extended)format=extended.ToStandardWaveFormat();
        pending=new BufferedWaveProvider(format){ReadFully=false,BufferDuration=TimeSpan.FromSeconds(1),DiscardOnBufferOverflow=true};
        pcm=new SampleToWaveProvider16(new WdlResamplingSampleProvider(new Mono(pending.ToSampleProvider()),Rate));
        threshold=format.AverageBytesPerSecond/20;
    }
    public void Feed(byte[] buffer,int length,Action<byte[]> publish)
    {
        pending.AddSamples(buffer,0,length);
        while(pending.BufferedBytes>=threshold)
        {
            var packet=new byte[Size];
            int n=pcm.Read(packet,0,Size);
            if(n<=0)break;
            publish(n==Size?packet:packet[..n]);
        }
    }
}

internal sealed class RemoteSound:IDisposable
{
    WasapiLoopbackCapture? capture;
    WasapiOut? player;
    BufferedWaveProvider? buffer;
    public void Start(Action<byte[]> send,Action failed)
    {
        var device=capture=new WasapiLoopbackCapture();
        var packets=new AudioPackets(device.WaveFormat);
        device.DataAvailable+=(_,e)=>{
            try{packets.Feed(e.Buffer,e.BytesRecorded,send);}
            catch(Exception){failed();}
        };
        device.RecordingStopped+=(_,e)=>{if(e.Exception!=null)failed();};
        device.StartRecording();
    }
    public void Play(byte[] sound)
    {
        if(player==null)
        {
            buffer=new BufferedWaveProvider(new WaveFormat(AudioPackets.Rate,16,1)){
                BufferDuration=TimeSpan.FromMilliseconds(400),DiscardOnBufferOverflow=true};
            player=new WasapiOut(AudioClientShareMode.Shared,false,100);
            player.Init(buffer);
        }
        if(buffer!.BufferedDuration.TotalMilliseconds>300)buffer.ClearBuffer();
        buffer.AddSamples(sound,0,sound.Length);
        if(player.PlaybackState==PlaybackState.Stopped)player.Play();
    }
    public void Dispose()
    {
        var device=capture;capture=null;
        var output=player;player=null;buffer=null;
        try{device?.Dispose();}catch(Exception){}
        try{output?.Dispose();}catch(Exception){}
    }
}
