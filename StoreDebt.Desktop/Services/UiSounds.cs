using System.Media;
using System.Reflection;

namespace StoreDebt;

public enum Effect { Touch, Open, CustomerAdded, Payment, Failure }

public static class UiSounds
{
    static readonly object gate=new();
    static readonly Dictionary<Effect,(SoundPlayer Player,Stream Stream,int Duration)> players=[];
    static long priorityUntil,lastTap;
    public static string AssetName(Effect effect)=>effect switch
    {
        Effect.Touch=>"touch.wav",Effect.Open=>"open.wav",Effect.CustomerAdded=>"subscriber_added.wav",
        Effect.Payment=>"payment_success.wav",_=>"payment_failed.wav"
    };
    public static int Duration(Effect effect)=>effect switch
    {
        Effect.Touch=>103,Effect.Open=>155,Effect.CustomerAdded=>1063,Effect.Payment=>874,_=>601
    };
    public static Stream OpenAsset(Effect effect)=>typeof(UiSounds).Assembly.GetManifestResourceStream("StoreDebt.Sound."+AssetName(effect))
        ??throw new InvalidDataException("Missing embedded sound: "+AssetName(effect));
    public static void Initialize()
    {
        lock(gate)
        {
            foreach(var effect in Enum.GetValues<Effect>())
            {
                if(players.ContainsKey(effect))continue;
                Stream? stream=null;SoundPlayer? player=null;
                try
                {
                    stream=OpenAsset(effect);player=new SoundPlayer(stream);player.Load();
                    players.Add(effect,(player,stream,Duration(effect)));
                }
                catch{player?.Dispose();stream?.Dispose();}
            }
        }
    }
    public static void Play(Effect effect)
    {
        lock(gate)
        {
            if(!players.TryGetValue(effect,out var sound))return;
            long now=Environment.TickCount64;
            bool navigation=effect is Effect.Touch or Effect.Open;
            if(navigation&&now<priorityUntil)return;
            if(effect==Effect.Touch&&now-lastTap<45)return;
            if(effect==Effect.Touch)lastTap=now;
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
