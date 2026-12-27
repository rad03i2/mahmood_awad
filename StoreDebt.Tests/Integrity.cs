using Xunit;
using System.IO;
using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace StoreDebt.Tests;
public class Integrity : IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory().FullName;
    public void Dispose()=>Directory.Delete(root,true);

    [Fact] public void TamperedManifestCannotReplaceLiveData()
    {
        var b=new Ledger(root);b.SaveCustomer(0,"اختبار",previous:15000);
        var archive=b.Archive;archive.Sync();
        var hash=archive.Inspect(archive.Latest).Info.SHA256;
        using(var zip=ZipFile.Open(archive.Latest,ZipArchiveMode.Update))
        {
            var entry=zip.GetEntry("database.db")!;
            using var data=entry.Open();
            data.Position=0;data.WriteByte(1);
        }
        Assert.Throws<InvalidDataException>(()=>archive.Restore(archive.Latest,hash,1));
        using var db=b.Open();
        Assert.Equal(15000,db.Customers.Single().CurrentBalance);
        Assert.True(archive.Sync());
        Assert.Equal(15000,archive.Inspect(archive.Latest).Stats.Net);
    }

    [Fact] public void OpeningDebtAndCustomerRollBackTogether()
    {
        var b=new Ledger(root);
        using var db=b.Open();
        db.Database.ExecuteSqlRaw("""
          CREATE TRIGGER fail_debt BEFORE INSERT ON Transactions
          BEGIN SELECT RAISE(ABORT,'simulated write failure'); END;
          """);
        Assert.Throws<DbUpdateException>(()=>b.SaveCustomer(0,"مثال",previous:500));
        Assert.Empty(db.Customers.ToList());
        Assert.Equal(0,db.Metadata.Single().DataRevision);
    }

    [Fact] public void ProtectionRequiredBeforeChange()
    {
        var b=new Ledger(root);long id=b.SaveCustomer(0,"حساب");
        Directory.CreateDirectory(b.Archive.Folder);
        File.WriteAllText(Path.Combine(b.Archive.Folder,"Safety"),"occupied");
        Assert.ThrowsAny<IOException>(()=>b.DeleteCustomer(id));
        using var db=b.Open();
        Assert.Equal(id,db.Customers.Single().Id);
    }

    [Fact] public void StorageAndDurabilityPragmas()
    {
        var b=new Ledger(root);b.SaveCustomer(0,"تجربة",previous:3000000000L);
        using var db=b.Open();
        var c=(SqliteConnection)db.Database.GetDbConnection();
        Assert.Equal("wal",Books.Execute(c,"PRAGMA journal_mode"));
        Assert.Equal(2L,Books.Execute(c,"PRAGMA synchronous"));
        Assert.Equal(1L,Books.Execute(c,"PRAGMA foreign_keys"));
        Assert.Equal("integer",Books.Execute(c,"SELECT typeof(CurrentBalance) FROM Customers"));
        Assert.Equal("integer",Books.Execute(c,"SELECT typeof(Amount) FROM Transactions"));
        Assert.Equal("integer",Books.Execute(c,"SELECT typeof(BalanceAfter) FROM Transactions"));
    }
}
