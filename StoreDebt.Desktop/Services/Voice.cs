using System.Speech.Synthesis;
namespace StoreDebt;

public sealed class Voice : IDisposable
{
    SpeechSynthesizer? speech;
    int notificationId;
    readonly string? preferred;
    bool initialized;
    VoiceInfo[] voices=[];
    string? selected;
    public VoiceInfo[] Voices {get{EnsureInitialized();return voices;}}
    public string? Selected {get{EnsureInitialized();return selected;}}
    public Voice(string? preferred){this.preferred=preferred;}
    // SAPI may enumerate slow audio devices during Windows sign-in. Only create
    // it when Settings or an actual spoken notification needs it.
    void EnsureInitialized()
    {
        if(initialized)return;
        initialized=true;
        try
        {
            speech=new();
            voices=speech.GetInstalledVoices().Where(v=>v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName=="ar")
                .Select(v=>v.VoiceInfo).OrderByDescending(v=>v.Culture.Name=="ar-IQ").Take(4).ToArray();
            selected=voices.FirstOrDefault(v=>v.Name==preferred)?.Name??voices.FirstOrDefault()?.Name;
            if(selected!=null)speech.SelectVoice(selected);
        }
        catch{speech?.Dispose();speech=null;voices=[];selected=null;}
    }
    public void Set(string name)
    {
        EnsureInitialized();
        speech?.SpeakAsyncCancelAll();
        speech?.SelectVoice(name);selected=name;
    }
    public void Test(string name,string text)
    {
        EnsureInitialized();
        if(speech==null)return;
        speech.SpeakAsyncCancelAll();speech.SelectVoice(name);
        speech.SpeakAsync(text);
    }
    public void Say(string text)
    {
        EnsureInitialized();
        if(selected==null)return;
        speech?.SpeakAsyncCancelAll();
        speech?.SelectVoice(selected);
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
    public void Dispose(){notificationId++;initialized=true;speech?.Dispose();speech=null;}
}
