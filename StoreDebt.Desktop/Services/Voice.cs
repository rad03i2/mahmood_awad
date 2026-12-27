using System.Speech.Synthesis;
using System.Media;
namespace StoreDebt;

public sealed class Voice : IDisposable
{
    SpeechSynthesizer? speech;
    readonly SoundPlayer chime=new();
    public VoiceInfo[] Voices {get;private set;}=[];
    public string? Selected {get;private set;}
    public Voice(string? selected)
    {
        try
        {
            speech=new();
            Voices=speech.GetInstalledVoices().Where(v=>v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName=="ar")
                .Select(v=>v.VoiceInfo).OrderByDescending(v=>v.Culture.Name=="ar-IQ").Take(4).ToArray();
            Selected=Voices.FirstOrDefault(v=>v.Name==selected)?.Name??Voices.FirstOrDefault()?.Name;
            if(Selected!=null)speech.SelectVoice(Selected);
        }
        catch{speech?.Dispose();speech=null;Voices=[];Selected=null;}
    }
    public void Set(string name)
    {
        speech?.SpeakAsyncCancelAll();
        speech?.SelectVoice(name);Selected=name;
    }
    public void Test(string name,string text)
    {
        if(speech==null)return;
        speech.SpeakAsyncCancelAll();speech.SelectVoice(name);
        speech.SpeakAsync(text);
    }
    public void Say(string text)
    {
        if(Selected==null)return;
        speech?.SpeakAsyncCancelAll();
        speech?.SelectVoice(Selected);
        speech?.SpeakAsync(text);
    }
    public void Notify(string name,Kind type,long amount,long remaining)
    {
        try
        {
            if(type==Kind.Debt)Say("تم تسجيل دين بمبلغ "+Words(amount));
            else if(remaining==0)Say($"تَمَّ تَسْدِيدُ كَافَّةِ دُيُونِ {name} بِالْكَامِلِ.");
            else
            {
                chime.Stop();chime.Stream=Coin();chime.Play();
            }
        }
        catch(InvalidOperationException){}
        catch(System.Runtime.InteropServices.COMException){}
    }
    static MemoryStream Coin()
    {
        // A short decaying metallic click, generated locally.
        var s=new MemoryStream();
        using var w=new BinaryWriter(s,System.Text.Encoding.ASCII,true);
        const int hz=22050,count=9800;
        w.Write("RIFF"u8);w.Write(36+2*count);w.Write("WAVEfmt "u8);w.Write(16);
        w.Write((short)1);w.Write((short)1);w.Write(hz);w.Write(2*hz);w.Write((short)2);w.Write((short)16);
        w.Write("data"u8);w.Write(count*2);
        for(int i=0;i<count;i++)
        {
            double t=(double)i/hz;
            w.Write((short)(5200*Math.Exp(-14*t)*(Math.Sin(8530*t)+.55*Math.Sin(14630*t)+.3*Math.Sin(21170*t))));
        }
        s.Position=0;return s;
    }
    public void Dispose(){chime.Dispose();speech?.Dispose();}
}
