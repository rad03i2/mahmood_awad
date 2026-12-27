using System.IO;
using Xunit;
using Microsoft.EntityFrameworkCore;
using System.IO.Compression;
using static StoreDebt.Fmt;

namespace StoreDebt.Tests;

public class Accounts : IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory().FullName;
    readonly Ledger book;
    readonly Archive a;
    public Accounts(){book=new(root);a=book.Archive;}
    public void Dispose()=>Directory.Delete(root,true);

    [Fact] public void OpeningAndFullPayment()
    {
        var p=book.SaveCustomer(0,"علي",previous:25000);
        using(var db=book.Open())
        {
            Assert.Equal("دين سابق",db.Transactions.Single().Details);
            Assert.Equal(25000,db.Customers.Single().CurrentBalance);
            Assert.Equal(1,db.Metadata.Single().DataRevision);
        }
        Assert.Throws<InvalidOperationException>(()=>book.DeleteCustomer(p));
        Assert.Equal(0,book.Post(p,Kind.Payment,25000));
        book.DeleteCustomer(p);
        using var check=book.Open();
        Assert.False(check.Customers.Any());
        Assert.False(check.Transactions.Any());
        Assert.Equal(3,check.Metadata.Single().DataRevision);
        Assert.NotEmpty(a.List("Safety"));
    }
    [Fact] public void ReplayAndRollback()
    {
        var p=book.SaveCustomer(0,"علي");
        book.Post(p,Kind.Debt,8000);
        book.Post(p,Kind.Payment,2000);
        Assert.Throws<InvalidOperationException>(()=>book.Post(p,Kind.Payment,6001));
        Assert.Throws<InvalidOperationException>(()=>book.Remove(1));
        Assert.Throws<InvalidOperationException>(()=>book.Edit(1,Kind.Debt,1000,DateTime.Today,"",""));
        book.Edit(1,Kind.Debt,5000,DateTime.Today,"طلب","");
        using var db=new Ledger(root).Open();
        Assert.Equal(3000,db.Customers.Single().CurrentBalance);
        Assert.Equal(3000,db.Transactions.Single(x=>x.Id==2).BalanceAfter);
        Assert.Equal(4,db.Metadata.Single().DataRevision);
    }
    [Fact] public void RoundTrip()
    {
        var p=book.SaveCustomer(0,"زبون",previous:500);
        Assert.True(a.Sync());
        Assert.False(a.Sync());
        Assert.Equal(Snapshot.Hash(a.Latest),Snapshot.Hash(a.Monthly));
        Assert.Equal(Snapshot.Hash(a.Latest),Snapshot.Hash(a.Daily));
        var snap=a.Inspect(a.Latest);
        book.Post(p,Kind.Payment,250);
        a.Restore(a.Latest,snap.Info.SHA256,2);
        using var db=book.Open();
        Assert.Equal(500,db.Customers.Single().CurrentBalance);
        Assert.Equal(3,db.Metadata.Single().DataRevision);
        Assert.Equal(250,a.Inspect(a.List("Safety").Single()).Stats.Net);
    }
    [Fact] public void CorruptArchiveRejected()
    {
        book.SaveCustomer(0,"سالم"); a.Sync();
        using(var z=ZipFile.Open(a.Latest,ZipArchiveMode.Update))z.CreateEntry("../unexpected");
        Assert.Throws<InvalidDataException>(()=>a.Inspect(a.Latest));
        using var db=book.Open();
        Assert.True(db.Customers.Any());
    }
    [Theory]
    [InlineData("١٢٬٥٠٠",false)]
    [InlineData("-1",false)]
    [InlineData("50,000",true)]
    [InlineData("9223372036854775808",false)]
    [InlineData("۵۰۰",true)]
    [InlineData("1.25",false)]
    [InlineData("2,5",false)]
    public void Amounts(string text,bool ok)=>Assert.Equal(ok,Parse(text,out _));
    [Fact] public void Formats()
    {
        Assert.Equal("سبعة وعشرون ألف وخمسمائة دينار عراقي",Words(27500));
        Assert.Equal("10:30 م",Clock(new DateTime(2026,12,1,22,30,00)));
        Assert.Equal("9647000000000",PhoneNumber("07000000000"));
    }
}
