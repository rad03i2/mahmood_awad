using System.Security.Cryptography;

namespace StoreDebt;

public enum TotalPinResult { Granted, InvalidFormat, ConfirmationMismatch, Incorrect, Locked, AlreadyConfigured, NotConfigured, Unavailable }

// This local UI privacy gate is intentionally independent of the ledger and
// backup format. Never put the owner's PIN in source code or the release.
public sealed class TotalDebtPin(string root)
{
    const int SaltSize=16,HashSize=32,Iterations=210_000;
    const byte Version=1;
    public const string FileName="total-debt-pin.bin";
    string PathName=>Path.Combine(root,FileName);
    int failures;
    long lockedUntil;
    public bool Configured=>File.Exists(PathName);
    public int RetrySeconds=>Math.Max(0,(int)Math.Ceiling((lockedUntil-Environment.TickCount64)/1000d));

    public static bool Valid(string pin)=>pin.Length==4&&Digits(pin).All(char.IsAsciiDigit);
    static byte[] Derive(string pin,byte[] salt)=>
        Rfc2898DeriveBytes.Pbkdf2(Digits(pin),salt,Iterations,HashAlgorithmName.SHA256,HashSize);

    public TotalPinResult Configure(string pin,string confirmation)
    {
        if(!Valid(pin)||!Valid(confirmation))return TotalPinResult.InvalidFormat;
        if(Digits(pin)!=Digits(confirmation))return TotalPinResult.ConfirmationMismatch;
        if(Configured)return TotalPinResult.AlreadyConfigured;
        string? temporary=null;
        try
        {
            Directory.CreateDirectory(root);
            var salt=RandomNumberGenerator.GetBytes(SaltSize);
            var hash=Derive(pin,salt);
            temporary=Path.Combine(root,".total-pin-"+Guid.NewGuid().ToString("N")+".tmp");
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                stream.WriteByte(Version);
                stream.Write(salt);
                stream.Write(hash);
                stream.Flush(true);
            }
            CryptographicOperations.ZeroMemory(hash);
            // Atomic, no overwrite: a failed setup cannot destroy an existing PIN.
            File.Move(temporary,PathName,false);
            temporary=null;
            failures=0;lockedUntil=0;
            return TotalPinResult.Granted;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return Configured?TotalPinResult.AlreadyConfigured:TotalPinResult.Unavailable;
        }
        finally
        {
            if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    public TotalPinResult Verify(string pin)
    {
        if(RetrySeconds>0)return TotalPinResult.Locked;
        if(lockedUntil!=0){lockedUntil=0;failures=0;}
        if(!Valid(pin))return TotalPinResult.InvalidFormat;
        try
        {
            using var stream=new FileStream(PathName,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length!=1+SaltSize+HashSize||stream.ReadByte()!=Version)return TotalPinResult.Unavailable;
            byte[] salt=new byte[SaltSize],expected=new byte[HashSize];
            stream.ReadExactly(salt);stream.ReadExactly(expected);
            var actual=Derive(pin,salt);
            bool match=CryptographicOperations.FixedTimeEquals(actual,expected);
            CryptographicOperations.ZeroMemory(actual);
            if(match){failures=0;return TotalPinResult.Granted;}
            if(++failures>=5)
            {
                lockedUntil=Environment.TickCount64+30_000;
                return TotalPinResult.Locked;
            }
            return TotalPinResult.Incorrect;
        }
        catch(FileNotFoundException){return TotalPinResult.NotConfigured;}
        catch(DirectoryNotFoundException){return TotalPinResult.NotConfigured;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or CryptographicException)
        {return TotalPinResult.Unavailable;}
    }
}
