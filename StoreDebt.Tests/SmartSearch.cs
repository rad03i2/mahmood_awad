using System.Diagnostics;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace StoreDebt.Tests;

public sealed class SmartSearch(ITestOutputHelper output)
{
    static Customer Person(long id,string name,string phone="",string address="")=>
        new(){Id=id,Name=name,Phone=phone,Address=address};
    [Fact]
    public void FirstNameThenSecondThenThirdAndArabicNormalization()
    {
        Customer[] people=[
            Person(1,"حُسَيْن علي جابر"),Person(2,"حسن رائد"),
            Person(3,"رضوان حازم سامي"),Person(4,"محمد حازم حسين"),
            Person(5,"محمد  علي حيدر"),Person(6,"أحمد مُوسَى"),
            Person(7,"عبد اللّٰه راشد"),Person(8,"زهراء","٠٧٧٠-١٢٣٤٥٦٧","حي النصر"),
            Person(9,"محمد علي حيدر")];
        var index=new CustomerSearchIndex(people);
        void Expect(string q,params long[] ids)=>Assert.Equal(ids,index.Find(q).Select(x=>x.Id).ToArray());
        Expect("ر",3);             // First-name ر wins over رائد and راشد.
        Expect("ح",1,2);             // The first name wins even though others match later.
        Expect("حا",3,4);           // Only the second name matches.
        Expect("حي",5,9);           // The third name; duplicate names remain distinct customers.
        Expect("حُـس",1,2);
        Expect("اح مو",6);          // Multi-word prefixes, alef and diacritics.
        Expect("موسى",6);
        Expect("مُح ع ح",5,9);
        Expect("سين");             // No substring match in the middle of حسين.
        Expect("ن");                // Not the letter in the address or middle of a name.
        Expect("٧٧٠ ١٢٣",8);
        Expect("النصر",8);
        Assert.Equal(people.Length,index.Find("  ").Count);
    }
    [Fact]
    public void HistoryUsesSamePriorityAcrossPagesDateAndIdentity()
    {
        var root=Directory.CreateTempSubdirectory("StoreDebt-SmartSearch-").FullName;
        try
        {
            var ledger=new Ledger(root);
            long first=ledger.SaveCustomer(0,"حسين علي","07701234567","حي النصر"),
                first2=ledger.SaveCustomer(0,"حسن رائد"),
                second=ledger.SaveCustomer(0,"رضوان حازم"),
                third=ledger.SaveCustomer(0,"محمد علي حيدر");
            var day=new DateTime(2025,1,3);
            for(int i=0;i<20;i++)
            {
                ledger.Post(first,Kind.Debt,100,when:day.AddMinutes(i));
                ledger.Post(first2,Kind.Debt,100,when:day.AddMinutes(i));
            }
            ledger.Post(second,Kind.Debt,100,details:"مواد خاصة",when:day);
            ledger.Post(third,Kind.Debt,100,notes:"ملاحظة مميزة",when:day.AddDays(1));
            using var db=ledger.Open();
            HistoryPageData Read(string term,DateTime? date=null)=>HistoryQuery.Read(db,new(true,null,term,date),null,true);
            var page=Read("ح");
            Assert.Equal(40,page.Total);Assert.NotNull(page.Next);
            Assert.All(page.Rows,e=>Assert.Contains(e.CustomerId,new[]{first,first2}));
            var next=HistoryQuery.Read(db,new(true,null,"ح",null),page.Next,false);
            Assert.Equal(15,next.Rows.Count);Assert.Null(next.Next);
            Assert.Empty(page.Rows.Select(x=>x.Id).Intersect(next.Rows.Select(x=>x.Id)));
            Assert.Equal(second,Assert.Single(Read("حا").Rows).CustomerId);
            Assert.Equal(third,Assert.Single(Read("حي").Rows).CustomerId);
            Assert.Empty(Read("ح",day.AddDays(1)).Rows);
            Assert.Equal(20,Read("٧٧٠١٢٣").Total);
            Assert.Equal(20,Read("النصر").Total);
            Assert.Equal(second,Assert.Single(Read("مواد خاصة").Rows).CustomerId);
            Assert.Equal(third,Assert.Single(Read("مميزة").Rows).CustomerId);
            Assert.Empty(Read("س").Rows);
            var vm=new MainViewModel(ledger);vm.Refresh();vm.Search="ح";
            Assert.Equal(new[]{first,first2}.Order(),vm.Matches().Select(x=>x.Id).Order());
            vm.Go(Screen.History,third);Assert.Equal(third,Assert.Single(vm.History(db)).CustomerId);
            vm.ChangeQuery("حا");Assert.Equal(second,Assert.Single(vm.History(db)).CustomerId);
            // Refreshing the dashboard also replaces its index after a customer edit.
            ledger.SaveCustomer(second,"حازم رضوان");
            vm.Refresh();vm.Search="حا";Assert.Equal(second,Assert.Single(vm.Matches()).Id);
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void LargeCustomerIndexReusesNormalizedPrefixes()
    {
        var people=Enumerable.Range(1,50000).Select(i=>Person(i,"محمد علي "+i)).Append(Person(50001,"حسين رائد")).ToArray();
        var watch=Stopwatch.StartNew();
        var index=new CustomerSearchIndex(people);
        output.WriteLine($"Indexed {people.Length:N0} synthetic customers in {watch.Elapsed.TotalMilliseconds:F1} ms.");
        watch.Restart();
        for(int i=0;i<1000;i++)Assert.Equal(50001,Assert.Single(index.Find("ح")).Id);
        output.WriteLine($"1,000 prefix queries: {watch.Elapsed.TotalMilliseconds:F1} ms (no database reads).");
        Assert.Equal(50000,index.Find("م").Count);
    }
}
