using System.Net.Http;
using System.Security.Cryptography;
using System.Net;

namespace StoreDebt;

public sealed record ReleasePackage(System.Version Version,Uri Download,long Size,string SHA256);

public sealed class ReleaseUpdates(HttpClient http)
{
    public const string AssetName="StoreDebt-Setup-x64.exe";
    const string Repository="rad03i2/mahmood_awad";
    const long MaximumBytes=250L*1024*1024;
    static readonly Uri Latest=new("https://api.github.com/repos/"+Repository+"/releases/latest");
    public async Task<ReleasePackage?> Check(System.Version installed,CancellationToken token)
    {
        using var req=new HttpRequestMessage(HttpMethod.Get,Latest);
        req.Headers.UserAgent.ParseAdd("StoreDebtDesktop/"+installed.ToString(3));
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        response.EnsureSuccessStatusCode();
        await using var body=await response.Content.ReadAsStreamAsync(token);
        using var release=await JsonDocument.ParseAsync(body,cancellationToken:token);
        return Parse(release.RootElement,installed);
    }

    public static ReleasePackage? Parse(JsonElement release,System.Version installed)
    {
        if(release.GetProperty("draft").GetBoolean()||release.GetProperty("prerelease").GetBoolean())return null;
        string tag=release.GetProperty("tag_name").GetString()??"";
        if(!tag.StartsWith("v",StringComparison.Ordinal)||!System.Version.TryParse(tag[1..],out var version)||
            version.Build<0||version.Revision!=-1||"v"+version.ToString(3)!=tag||version<=installed)return null;
        var url=new Uri("https://github.com/"+Repository+"/releases/download/"+tag+"/"+AssetName);
        var assets=release.GetProperty("assets").EnumerateArray().Where(a=>a.GetProperty("name").GetString()==AssetName).ToArray();
        if(assets.Length!=1)throw new InvalidDataException("الإصدار الجديد لا يحتوي على مثبّت Windows صالح.");
        var asset=assets[0];
        if(asset.GetProperty("browser_download_url").GetString()!=url.AbsoluteUri||
            asset.GetProperty("state").GetString()!="uploaded"||
            !asset.TryGetProperty("digest",out var digestElement)||
            digestElement.GetString() is not string digest||!digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)||
            digest.Length!=71||!digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("تعذّر التحقق من مصدر المثبّت وبصمته.");
        long size=asset.GetProperty("size").GetInt64();
        if(size<=0||size>MaximumBytes)throw new InvalidDataException("حجم المثبّت غير صالح.");
        return new(version,url,size,digest[7..]);
    }

    public async Task<string> Download(ReleasePackage package,IProgress<int>? progress,CancellationToken token)
    {
        string folder=Path.Combine(Path.GetTempPath(),"StoreDebt-Update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,AssetName);
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,package.Download);
            request.Headers.UserAgent.ParseAdd("StoreDebtDesktop/"+Fmt.Version);
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentLength is long length&&length!=package.Size)
                throw new InvalidDataException("حجم الملف المستلم لا يطابق الإصدار.");
            await using var input=await response.Content.ReadAsStreamAsync(token);
            await using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
            {
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer=new byte[81920];
                long total=0;int last=-1;
                while(true)
                {
                    int read=await input.ReadAsync(buffer.AsMemory(),token);
                    if(read==0)break;
                    total+=read;
                    if(total>package.Size)throw new InvalidDataException("حجم المثبّت غير مطابق.");
                    hash.AppendData(buffer,0,read);
                    await output.WriteAsync(buffer.AsMemory(0,read),token);
                    int percent=(int)(total*100/package.Size);
                    if(percent!=last){last=percent;progress?.Report(percent);}
                }
                await output.FlushAsync(token);
                if(total!=package.Size||!Convert.ToHexString(hash.GetHashAndReset()).Equals(package.SHA256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("المثبّت ناقص أو لا يطابق بصمة GitHub. لم يُشغّل.");
            }
            token.ThrowIfCancellationRequested();
            return file;
        }
        catch
        {
            try{Directory.Delete(folder,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            throw;
        }
    }
}
