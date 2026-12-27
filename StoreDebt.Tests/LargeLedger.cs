using System.IO;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace StoreDebt.Tests;

public sealed class LargeLedger(ITestOutputHelper output):IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory("StoreDebt-Large-").FullName;
    public void Dispose()=>Directory.Delete(root,true);
    [Fact]
    public void TenYearsAndMoreThanOneMillionTransactions()
    {
        var watch=Stopwatch.StartNew();
        var book=new Ledger(Path.Combine(root,"live"));
        using(var db=book.Open())
        {
            using var tx=db.Database.BeginTransaction();
            db.Database.ExecuteSqlRaw("""
                WITH RECURSIVE nums(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM nums WHERE i<263)
                INSERT INTO Customers(Id,Name,Phone,CreatedAt,CurrentBalance)
                SELECT i,'زبون وهمي '||i,'07000000000','2017-01-01 00:00:00',0 FROM nums;
                WITH RECURSIVE nums(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM nums WHERE i<4000)
                INSERT INTO Transactions(CustomerId,Type,Amount,BalanceAfter,CreatedAt,Details)
                SELECT Customers.Id,CASE WHEN i%2=1 THEN 1 ELSE 2 END,100,
                       CASE WHEN i%2=1 THEN 100 ELSE 0 END,
                       datetime('2017-01-01','+'||((i-1)*3650/4000)||' days'),
                       CASE WHEN i%2=1 THEN 'دين وهمي' ELSE 'تسديد وهمي' END
                FROM Customers CROSS JOIN nums;
                UPDATE Metadata SET DataRevision=1;
                """);
            tx.Commit();
        }
        output.WriteLine($"Synthetic 263 customers / 1,052,000 transactions seeded in {watch.Elapsed.TotalSeconds:F2}s.");
        watch.Restart();
        var reopened=new Ledger(book.Root);
        var vm=new MainViewModel(reopened);vm.Refresh();Assert.Equal(263,vm.People.Count);Assert.Equal(0,vm.Debt);
        output.WriteLine($"Startup: full integrity check and dashboard for 1,052,000 movements in {watch.Elapsed.TotalMilliseconds:F1}ms.");
        watch.Restart();
        var filter=new HistoryFilter(true,null,"",null);
        using(var db=book.Open())
        {
            var first=HistoryQuery.Read(db,filter,null,true);
            Assert.Equal(1052000,first.Total);
            Assert.Equal(25,first.Rows.Count);Assert.NotNull(first.Next);
            var second=HistoryQuery.Read(db,filter,first.Next,false);
            Assert.Equal(25,second.Rows.Count);
            Assert.Empty(first.Rows.Select(x=>x.Id).Intersect(second.Rows.Select(x=>x.Id)));
            var deep=HistoryQuery.Read(db,filter,new HistoryCursor(new(2018,1,1),long.MaxValue),false);
            Assert.Equal(25,deep.Rows.Count);Assert.All(deep.Rows,x=>Assert.True(x.CreatedAt<=new DateTime(2018,1,1)));
            var search=HistoryQuery.Read(db,new HistoryFilter(true,263,"",null),null,true);
            Assert.Equal(4000,search.Total);Assert.All(search.Rows,e=>Assert.Equal(263,e.CustomerId));
            var text=HistoryQuery.Read(db,new HistoryFilter(true,null,"زبون وهمي 263",null),null,true);
            Assert.Equal(4000,text.Total);Assert.All(text.Rows,e=>Assert.Equal(263,e.CustomerId));
            Assert.Equal(new CustomerTotals(200000,200000,4000),HistoryQuery.Totals(db,263));
            Assert.Equal(0,HistoryQuery.Cycle(db,263).Total);
        }
        output.WriteLine($"Dashboard, first/next/deep pages, text search, totals and cycle completed in {watch.Elapsed.TotalSeconds:F2}s.");
        watch.Restart();
        Assert.Equal(2500,book.Post(1,Kind.Debt,2500,when:new DateTime(2028,1,1)));
        output.WriteLine($"Append to the million-row ledger completed in {watch.Elapsed.TotalMilliseconds:F1}ms.");
        watch.Restart();
        Assert.True(book.Archive.Sync());
        var snapshot=book.Archive.Preview(book.Archive.Latest);
        Assert.Equal(1052001,snapshot.Stats.Rows);Assert.Equal(2500,snapshot.Stats.Net);
        Assert.False(book.Archive.Sync());
        output.WriteLine($"Verified backup/preview and unchanged sync completed in {watch.Elapsed.TotalSeconds:F2}s.");
        watch.Restart();
        book.DeleteCustomer(263);
        using(var db=book.Open())
        {
            Assert.Equal(262,db.Customers.Count());
            Assert.Equal(1048001,db.Transactions.Count());
            Assert.Equal(2500,db.Customers.Sum(c=>c.CurrentBalance));
        }
        Assert.Equal(1052001,book.Archive.Preview(book.Archive.List("Safety").Single()).Stats.Rows);
        output.WriteLine($"Protected deletion completed in {watch.Elapsed.TotalSeconds:F2}s.");
        watch.Restart();
        var restored=new Ledger(Path.Combine(root,"restored"));
        restored.Archive.Restore(book.Archive.Latest,snapshot.Info.SHA256,0);
        using(var db=restored.Open())
        {
            Assert.Equal(263,db.Customers.Count());Assert.Equal(1052001,db.Transactions.Count());
            Assert.Equal(2500,db.Customers.Sum(c=>c.CurrentBalance));
            Assert.Equal(2500,db.Customers.Single(x=>x.Id==1).CurrentBalance);
        }
        output.WriteLine($"Streaming restoration of 1,052,001 transactions completed in {watch.Elapsed.TotalSeconds:F2}s.");
    }

    [Fact]
    public void RecomputeOnlyChronologicalSuffixAndRollbackInvalidCorrection()
    {
        var book=new Ledger(Path.Combine(root,"correction"));
        var id=book.SaveCustomer(0,"تجربة");
        var day=new DateTime(2020,1,1);
        book.Post(id,Kind.Debt,1000,when:day);
        book.Post(id,Kind.Payment,400,when:day.AddDays(1));
        book.Post(id,Kind.Debt,500,when:day.AddDays(2));
        book.Post(id,Kind.Payment,100,when:day.AddDays(3));
        book.Edit(3,Kind.Debt,700,day.AddDays(2),"تصحيح","");
        Assert.Equal(1300,book.Post(id,Kind.Debt,100,when:day.AddDays(2).AddHours(1)));
        book.Remove(4);
        using(var db=book.Open())
        {
            Assert.Equal(new long[]{1000,600,1300,1400},db.Transactions.OrderBy(x=>x.CreatedAt).ThenBy(x=>x.Id).Select(x=>x.BalanceAfter).ToArray());
            Assert.Equal(1400,db.Customers.Single().CurrentBalance);
        }
        Assert.Throws<InvalidOperationException>(()=>book.Edit(1,Kind.Debt,100,day,"",""));
        using var check=book.Open();
        Assert.Equal(1400,check.Customers.Single().CurrentBalance);
        Assert.Equal(1000,check.Transactions.Single(x=>x.Id==1).Amount);
    }
    [Theory]
    [InlineData(SoundEffect.Touch,9128)]
    [InlineData(SoundEffect.Open,9128)]
    [InlineData(SoundEffect.CustomerAdded,93800)]
    [InlineData(SoundEffect.Payment,77042)]
    [InlineData(SoundEffect.Failure,53028)]
    public void OriginalWavResourceEmbedded(SoundEffect effect,int size)
    {
        using var stream=UiSounds.OpenAsset(effect);
        Assert.Equal(size,stream.Length);
        using var reader=new BinaryReader(stream);
        Assert.Equal("RIFF",System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4)));
        reader.ReadUInt32();
        Assert.Equal("WAVE",System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4)));
    }
}
