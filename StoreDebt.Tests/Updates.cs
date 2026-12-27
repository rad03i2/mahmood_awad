using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using StoreDebt;
using Xunit;

public class Updates
{
    static readonly byte[] Payload=[1,2,3,4,5];
    static readonly string Digest=Convert.ToHexString(SHA256.HashData(Payload));
    static JsonElement Release(string tag="v1.2.0",string? digest=null,string? url=null,bool draft=false,bool prerelease=false)
        =>JsonSerializer.SerializeToElement(new {tag_name=tag,draft,prerelease,assets=new[]{
            new {name=ReleaseUpdates.AssetName,state="uploaded",size=Payload.Length,
                digest=digest??"sha256:"+Digest,browser_download_url=url??"https://github.com/rad03i2/mahmood_awad/releases/download/"+tag+"/"+ReleaseUpdates.AssetName}
        }});
    static readonly Version Installed=new(1,1,0);
    [Fact] public void OnlyNewStableRelease()
    {
        Assert.Null(ReleaseUpdates.Parse(Release("v1.1.0"),Installed));
        Assert.Null(ReleaseUpdates.Parse(Release("v1.0.9"),Installed));
        Assert.Null(ReleaseUpdates.Parse(Release(draft:true),Installed));
        Assert.Null(ReleaseUpdates.Parse(Release(prerelease:true),Installed));
        Assert.Null(ReleaseUpdates.Parse(Release("v1.2.0-beta"),Installed));
        Assert.Equal(new Version(1,2,0),ReleaseUpdates.Parse(Release(),Installed)!.Version);
    }
    [Fact] public void RejectUntrustedMetadata()
    {
        Assert.Throws<InvalidDataException>(()=>ReleaseUpdates.Parse(Release(url:"https://example.com/installer.exe"),Installed));
        Assert.Throws<InvalidDataException>(()=>ReleaseUpdates.Parse(Release(digest:""),Installed));
        Assert.Throws<InvalidDataException>(()=>ReleaseUpdates.Parse(Release(digest:"sha256:"+new string('X',64)),Installed));
    }
    [Fact] public async Task CheckAndDownloadVerified()
    {
        using var http=new HttpClient(new Handler(req=>req.RequestUri!.Host=="api.github.com"
            ?new StringContent(Release().GetRawText()):new ByteArrayContent(Payload)));
        var service=new ReleaseUpdates(http);
        var package=await service.Check(Installed,CancellationToken.None);
        Assert.NotNull(package);
        var file=await service.Download(package!,null,CancellationToken.None);
        try{Assert.Equal(Payload,await File.ReadAllBytesAsync(file));}
        finally{Directory.Delete(Path.GetDirectoryName(file)!,true);}
    }
    [Fact] public async Task TamperedOrTruncatedPayloadRejected()
    {
        var package=ReleaseUpdates.Parse(Release(),Installed)!;
        using var corrupt=new HttpClient(new Handler(_=>new ByteArrayContent([9,9,9,9,9])));
        await Assert.ThrowsAsync<InvalidDataException>(()=>new ReleaseUpdates(corrupt).Download(package,null,CancellationToken.None));
        using var truncated=new HttpClient(new Handler(_=>new ByteArrayContent([1,2])));
        await Assert.ThrowsAsync<InvalidDataException>(()=>new ReleaseUpdates(truncated).Download(package,null,CancellationToken.None));
    }
    sealed class Handler(Func<HttpRequestMessage,HttpContent> content):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            =>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=content(request)});
    }
}
