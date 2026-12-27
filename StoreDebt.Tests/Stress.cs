using System.IO;
using Xunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace StoreDebt.Tests;

public sealed class Stress : IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory().FullName;
    public void Dispose()=>Directory.Delete(root,true);

    [Fact] public void OneHundredThousandEntries()
    {
        var ledger=new Ledger(root);
        ledger.SaveCustomer(0,"اختبار الحمل");
        using(var db=ledger.Open())
        {
            using var tx=db.Database.BeginTransaction();
            db.Database.ExecuteSqlRaw("""
                WITH RECURSIVE nums(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM nums WHERE i<100000)
                INSERT INTO Transactions (CustomerId,Type,Amount,BalanceAfter,CreatedAt)
                    SELECT 1,1,10,i*10,'2026-01-01 00:00:00' FROM nums;
                UPDATE Customers SET CurrentBalance=1000000;
                UPDATE Metadata SET DataRevision=2;
                """);
            tx.Commit();
        }
        using(var db=ledger.Open())
        {
            var cycle=HistoryQuery.Cycle(db,1);
            Assert.Equal(100000,cycle.Total);Assert.Equal(6,cycle.Rows.Count);
        }
        ledger.Archive.Sync();
        var stats=ledger.Archive.Inspect(ledger.Archive.Latest).Stats;
        Assert.Equal(100000,stats.Rows);
        Assert.Equal(1000000,stats.Net);
        Assert.Equal(999750,ledger.Post(1,Kind.Payment,250));
    }

    [Fact] public async Task ConcurrentChangesAndSnapshots()
    {
        var ledger=new Ledger(root);
        var id=ledger.SaveCustomer(0,"سجل");
        var tasks=Enumerable.Range(0,25).Select(i=>Task.Run(()=>{
            ledger.Post(id,Kind.Debt,1000);
            if(i%4==0)ledger.Archive.Sync();
        }));
        await Task.WhenAll(tasks);
        ledger.Archive.Sync();
        var state=ledger.Archive.Inspect(ledger.Archive.Latest);
        Assert.Equal(25000,state.Stats.Net);
        Assert.Equal(26,state.Info.DataRevision);
        Assert.False(ledger.Archive.Sync());
    }

    [Fact] public void AtomicOverwriteFailure()
    {
        string path=Path.Combine(root,"fixed.sdbak");
        File.WriteAllText(path,"old");
        Assert.Throws<IOException>(()=>Archive.Atomic(path,tmp=>{
            File.WriteAllText(tmp,"interrupted");
            throw new IOException();
        }));
        Assert.Equal("old",File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(root));
    }

    [Fact] public void SafetyRetention()
    {
        var ledger=new Ledger(root);
        var id=ledger.SaveCustomer(0,"زبون",previous:5000);
        for(int i=1;i<=23;i++)ledger.Edit(1,Kind.Debt,i*100,DateTime.Today,"","");
        Assert.Equal(20,ledger.Archive.List("Safety").Count());
        foreach(string layer in new[]{"Daily","Monthly"})
        {
            var dir=Directory.CreateDirectory(Path.Combine(root,"Backups",layer));
            for(var i=0;i<40;i++)File.WriteAllText(Path.Combine(dir.FullName,i+".sdbak"),"");
        }
        ledger.Archive.Sync();
        Assert.Equal(30,ledger.Archive.List("Daily").Count());
        Assert.Equal(24,ledger.Archive.List("Monthly").Count());
    }
}
