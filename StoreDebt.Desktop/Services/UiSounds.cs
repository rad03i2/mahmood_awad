using System.Media;
using System.Reflection;

namespace StoreDebt;

public enum SoundEffect { Touch, Open, CustomerAdded, Payment, Failure }

public static class UiSounds
{
    static readonly object gate=new();
    static readonly Dictionary<SoundEffect,(SoundPlayer Player,Stream Stream,int Duration)> players=[];
    static long priorityUntil,lastTap;
    public static string AssetName(SoundEffect effect)=>effect switch
    {
        SoundEffect.Touch or SoundEffect.Open=>"touch.wav",SoundEffect.CustomerAdded=>"subscriber_added.wav",
        SoundEffect.Payment=>"payment_success.wav",_=>"payment_failed.wav"
    };
    public static int Duration(SoundEffect effect)=>effect switch
    {
        SoundEffect.Touch or SoundEffect.Open=>103,SoundEffect.CustomerAdded=>1063,SoundEffect.Payment=>874,_=>601
    };
    public static Stream OpenAsset(SoundEffect effect)=>typeof(UiSounds).Assembly.GetManifestResourceStream("StoreDebt.Sound."+AssetName(effect))
        ??throw new InvalidDataException("Missing embedded sound: "+AssetName(effect));
    // Small embedded WAVs are loaded on first use, not before the window opens.
    static void LoadOne(SoundEffect effect)
    {
        if(players.ContainsKey(effect))return;
        Stream? stream=null;SoundPlayer? player=null;
        try
        {
            stream=OpenAsset(effect);player=new SoundPlayer(stream);player.Load();
            players.Add(effect,(player,stream,Duration(effect)));
        }
        catch{player?.Dispose();stream?.Dispose();}
    }
    public static void Initialize()
    {
        lock(gate)foreach(var effect in Enum.GetValues<SoundEffect>())
            if(effect!=SoundEffect.Open)LoadOne(effect);
    }
    public static void Play(SoundEffect effect)
    {
        lock(gate)
        {
            // Opening a screen is the same tap, not a second popup sound.
            if(effect==SoundEffect.Open)effect=SoundEffect.Touch;
            LoadOne(effect);
            if(!players.TryGetValue(effect,out var sound))return;
            long now=Environment.TickCount64;
            bool navigation=effect==SoundEffect.Touch;
            if(navigation&&now<priorityUntil)return;
            if(effect==SoundEffect.Touch&&now-lastTap<45)return;
            if(effect==SoundEffect.Touch)lastTap=now;
            if(!navigation)priorityUntil=now+sound.Duration;
            try{sound.Player.Play();}catch{ /* Audio availability must never prevent a ledger action. */ }
        }
    }
    public static void Dispose()
    {
        lock(gate)
        {
            foreach(var sound in players.Values){sound.Player.Dispose();sound.Stream.Dispose();}
            players.Clear();
        }
    }
}
