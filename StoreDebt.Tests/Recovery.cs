using Xunit;
using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.IO.Compression;
using System.Text.Json;

namespace StoreDebt.Tests;

public sealed class Recovery : IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory().FullName;
    readonly Ledger book;
    public Recovery(){book=new(root);}
    public void Dispose()=>Directory.Delete(root,true);
    [Fact] public void CycleStartsAfterLastZero()
    {
        long id=book.SaveCustomer(0,"زبون",previous:3000);
        book.Post(id,Kind.Payment,3000);
        using(var db=book.Open())Assert.Empty(MainViewModel.Active(db,id));
        book.Post(id,Kind.Debt,4000);
        book.Post(id,Kind.Payment,1500);
        using var read=book.Open();
        var cycle=MainViewModel.Active(read,id);
        Assert.Equal(2,cycle.Count);
        Assert.Equal(2500,cycle[0].BalanceAfter);
    }
    [Fact] public void FilterByIdentityNotJustName()
    {
        long id=book.SaveCustomer(0,"علي",previous:10);
        book.SaveCustomer(0,"علي",previous:20);
        var vm=new MainViewModel(book);
        vm.Refresh();vm.Go(Screen.History,id);
        using var db=book.Open();
        Assert.Equal(10,vm.History(db).Single().Amount);
        vm.ChangeQuery("علي");Assert.Equal(2,vm.History(db).Count());
        vm.Date=DateTime.Today.AddDays(-1);Assert.False(vm.History(db).Any());
    }
    [Fact] public async Task BothMirrorsPersistAcrossRestart()
    {
        string drive=Directory.CreateDirectory(Path.Combine(root,"drive")).FullName;
        book.SaveCustomer(0,"تجربة",previous:100);
        using(var worker=new BackupWorker(book,root))
        {
            worker.Configure(new Preferences(Drive:drive));
            await worker.Sync();
            Assert.Equal(Snapshot.Hash(book.Archive.Latest),Snapshot.Hash(worker.Cloud!));
            Assert.Equal(Snapshot.Hash(worker.External!),Snapshot.Hash(worker.Cloud!));
        }
        using var next=new BackupWorker(book,root);
        Assert.Equal(drive,next.Prefs.Drive);
        book.Post(1,Kind.Payment,50);
        await next.Sync();
        Assert.Equal(50,book.Archive.Inspect(next.Cloud!).Stats.Net);
    }
    [Fact] public void RejectStalePreview()
    {
        var a=book.Archive;
        var id=book.SaveCustomer(0,"مثال",previous:10000);
        a.Sync();
        var snap=a.Inspect(a.Latest);
        book.Post(id,Kind.Payment,1000);
        Assert.Throws<InvalidOperationException>(()=>a.Restore(a.Latest,snap.Info.SHA256,1));
        using var db=book.Open();
        Assert.Equal(9000,db.Customers.Single().CurrentBalance);
    }
    [Theory]
    [InlineData(1,0,"12000",true)]
    [InlineData(2,1,"12000",true)]
    [InlineData(2,1,"12001",false)]
    [InlineData(1,0,"bad",false)]
    [InlineData(12,1,"12000",false)]
    public void ImportPriorFormats(int schema,int kind,string balance,bool valid)
    {
        var data=Path.Combine(root,"legacy.db");
        using(var db=Books.Connect(data,SqliteOpenMode.ReadWriteCreate))
        {
            db.Open();
            Books.Execute(db,$"""
              CREATE TABLE Customers(Id INTEGER PRIMARY KEY,Name TEXT,Phone TEXT,CurrentBalance TEXT,CreatedAt TEXT);
              CREATE TABLE Transactions(Id INTEGER PRIMARY KEY,CustomerId INTEGER,Type INTEGER,Amount TEXT,BalanceAfter TEXT,Details TEXT,CreatedAt TEXT);
              INSERT INTO Customers VALUES(1,'اختبار','', '{balance}', '2026-02-01');
              INSERT INTO Transactions VALUES(1,1,{kind},'12000','12000','دين سابق','2026-02-01');
            """);
        }
        string file=Path.Combine(root,"old.sdbak");
        using(var z=ZipFile.Open(file,ZipArchiveMode.Create))
        {
            z.CreateEntryFromFile(data,"database.db");
            using var m=z.CreateEntry("manifest.json").Open();
            JsonSerializer.Serialize(m,new Manifest(DateTime.UtcNow,"0.3.6",schema,15,new FileInfo(data).Length,Snapshot.Hash(data),null,"Latest"));
        }
        if(valid)
        {
            book.Archive.Restore(file,Snapshot.Hash(data),0);
            using var db=book.Open();
            Assert.Equal(12000,db.Customers.Single().CurrentBalance);
            Assert.Equal(16,db.Metadata.Single().DataRevision);
        }
        else Assert.Throws<InvalidDataException>(()=>book.Archive.Inspect(file));
    }
}
