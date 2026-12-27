using System.Speech.Synthesis;
namespace StoreDebt;

public sealed class Voice : IDisposable
{
    SpeechSynthesizer? speech;
    int notificationId;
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
    public async void Notify(string name,Kind type,long amount,long remaining)
    {
        int current=++notificationId;
        UiSounds.Play(SoundEffect.Payment);
        try
        {
            speech?.SpeakAsyncCancelAll();
            if(type==Kind.Payment&&remaining!=0)return;
            await Task.Delay(UiSounds.Duration(SoundEffect.Payment));
            if(current!=notificationId)return;
            if(type==Kind.Debt)Say("تم تسجيل دين بمبلغ "+Words(amount));
            else Say($"تَمَّ تَسْدِيدُ كَافَّةِ دُيُونِ {name} بِالْكَامِلِ.");
        }
        catch(InvalidOperationException){}
        catch(System.Runtime.InteropServices.COMException){}
    }
    public void Dispose(){notificationId++;speech?.Dispose();speech=null;}
}
