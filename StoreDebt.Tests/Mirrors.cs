using Xunit;
using System.IO;
using Microsoft.EntityFrameworkCore;

namespace StoreDebt.Tests;
public sealed class Mirrors : IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory().FullName;
    public void Dispose()=>Directory.Delete(root,true);
    [Fact] public async Task NewInstallationMustNotOverwriteAnExistingCloudBackup()
    {
        var first=new Ledger(Path.Combine(root,"first"));
        first.SaveCustomer(0,"اسم",previous:1750);
        string original;
        using(var worker=new BackupWorker(first,null))
        {
            worker.Configure(new Preferences(Drive:root));
            await worker.Sync();
            original=Snapshot.Hash(worker.Cloud!);
        }
        var second=new Ledger(Path.Combine(root,"second"));
        using var mirror=new BackupWorker(second,null);
        mirror.Configure(new Preferences(Drive:root));
        await mirror.Sync();
        Assert.Equal(original,Snapshot.Hash(mirror.Cloud!));
        var choice=second.Archive.Inspect(mirror.Cloud!);
        second.Archive.Restore(mirror.Cloud!,choice.Info.SHA256,0);
        mirror.MarkRestored(choice.Info.SHA256);
        second.Post(1,Kind.Payment,250);
        await mirror.Sync();
        Assert.Equal(1500,second.Archive.Inspect(mirror.Cloud!).Stats.Net);
    }
    [Fact] public async Task OfflineDirectoryRetriedWithoutLosingChanges()
    {
        var ledger=new Ledger(root);
        string drive=Path.Combine(root,"disconnected");
        using var worker=new BackupWorker(ledger,null);
        worker.Configure(new Preferences(Drive:drive));
        ledger.SaveCustomer(0,"تجربة",previous:5500);
        await worker.Sync();
        Assert.False(Directory.Exists(drive));
        Directory.CreateDirectory(drive);
        await worker.Sync();
        Assert.Equal(5500,ledger.Archive.Inspect(worker.Cloud!).Stats.Net);
    }
    [Fact] public void DuplicateNamesAndDeletedHistory()
    {
        var b=new Ledger(root);
        long p=b.SaveCustomer(0,"نفس الاسم",previous:500);
        long q=b.SaveCustomer(0,"نفس الاسم",previous:1500);
        b.Post(p,Kind.Payment,500);
        b.DeleteCustomer(p);
        using var db=b.Open();
        Assert.Equal(q,db.Customers.Single().Id);
        Assert.Equal(1500,db.Transactions.Single().Amount);
    }
}
