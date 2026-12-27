using System.Diagnostics;
using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace StoreDebt.Tests;

public sealed class Startup(ITestOutputHelper output)
{
    [Fact]
    public void FastDashboardMatchesEfAndReopenKeepsIntegrity()
    {
        var root=Directory.CreateTempSubdirectory("StoreDebt-Startup-").FullName;
        try
        {
            var first=new Ledger(root);
            long a=first.SaveCustomer(0,"أحمد تجريبي","07701234567","عنوان اختبار");
            long b=first.SaveCustomer(0,"حسن تجريبي");
            var day=DateTime.Today;
            first.Post(a,Kind.Debt,3_000_000_000,when:day.AddDays(-2));
            first.Post(a,Kind.Payment,10,when:day.AddDays(-1));
            first.Post(a,Kind.Payment,20,when:day);
            first.Post(a,Kind.Payment,30,when:day.AddDays(1).AddTicks(-1));
            first.Post(a,Kind.Payment,40,when:day.AddDays(1));
            first.Post(b,Kind.Debt,300,when:day);
            var clock=Stopwatch.StartNew();
            var reopened=new Ledger(root);
            var data=new MainViewModel(reopened).ReadDashboard();
            output.WriteLine($"Existing ledger check and lean dashboard: {clock.Elapsed.TotalMilliseconds:F1}ms.");
            using(var db=reopened.Open())
            {
                var expected=db.Customers.AsNoTracking().AsEnumerable()
                    .OrderBy(x=>x.Name,StringComparer.Create(new System.Globalization.CultureInfo("ar-IQ"),true)).ThenBy(x=>x.Id).ToArray();
                var expectedCollected=db.Transactions.Where(x=>x.Type==Kind.Payment&&x.CreatedAt>=day&&x.CreatedAt<day.AddDays(1)).Sum(x=>x.Amount);
                Assert.Equal(expected.Select(x=>(x.Id,x.Name,x.Phone,x.Address,x.Notes,x.CreatedAt,x.CurrentBalance)),
                    data.People.Select(x=>(x.Id,x.Name,x.Phone,x.Address,x.Notes,x.CreatedAt,x.CurrentBalance)));
                Assert.Equal(expected.Sum(x=>x.CurrentBalance),data.Debt);
                Assert.Equal(expectedCollected,data.Collected);Assert.Equal(50,data.Collected);
                Assert.Equal(a,Assert.Single(data.SearchIndex.Find("اح")).Id);
            }
            // Inject a broken foreign key using an isolated raw connection; neither
            // the fast path nor dashboard should allow a corrupt ledger at startup.
            using(var db=Books.Connect(reopened.FilePath,SqliteOpenMode.ReadWrite))
            {
                db.Open();
                Books.Execute(db,"PRAGMA foreign_keys=OFF;");
                Books.Execute(db,"UPDATE Transactions SET CustomerId=999999 WHERE Id=(SELECT MIN(Id) FROM Transactions);");
            }
            Assert.Throws<InvalidDataException>(()=>new Ledger(root));
            using var read=Books.Connect(reopened.FilePath,SqliteOpenMode.ReadOnly);
            read.Open();Assert.Equal(999999L,Books.Execute(read,"SELECT CustomerId FROM Transactions ORDER BY Id LIMIT 1"));
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void EndpointIsSetToMaximumAndUnmuted()
    {
        float level=.50f;bool muted=true;
        Assert.Equal(VolumeAttempt.Applied,WindowsMasterVolume.ApplyEndpoint(x=>level=x,x=>muted=x,()=>level,()=>muted));
        Assert.Equal(1f,level);Assert.False(muted);
        Assert.Equal(VolumeAttempt.Failed,WindowsMasterVolume.ApplyEndpoint(_=>{},_=>{},()=>.60f,()=>true));
    }
    [Fact]
    public async Task VolumeBoostIsReleaseScopedAndPersistsBeforeAnyChange()
    {
        var root=Directory.CreateTempSubdirectory("StoreDebt-Volume-").FullName;
        try
        {
            int calls=0;
            VolumeAttempt Apply()
            {
                Assert.True(File.Exists(Path.Combine(root,ReleaseVolumeBoost.MarkerName)));
                calls++;
                return calls<3?VolumeAttempt.Unavailable:VolumeAttempt.Applied;
            }
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.3",Apply));
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.5",Apply));
            Assert.Equal(0,calls);Assert.False(File.Exists(Path.Combine(root,ReleaseVolumeBoost.MarkerName)));
            Assert.Equal(VolumeBoostResult.Applied,await ReleaseVolumeBoost.RunOnce(root,"1.2.4",Apply,delay:_=>Task.CompletedTask));
            Assert.Equal(3,calls);
            // User may reduce or mute sound afterwards; no setter is called again.
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.4",Apply));
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.5",Apply));
            Assert.Equal(3,calls);
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public async Task VolumeBoostNeverRepeatsAfterFailureOrAcrossConcurrentLaunches()
    {
        var root=Directory.CreateTempSubdirectory("StoreDebt-VolumeOnce-").FullName;
        try
        {
            int calls=0;
            var paused=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var first=ReleaseVolumeBoost.RunOnce(root,"1.2.4",()=>{
                calls++;
                if(calls==1){started.SetResult();return VolumeAttempt.Unavailable;}
                return VolumeAttempt.Failed;
            },delay:_=>paused.Task);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1,calls);
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.4",()=>{calls++;return VolumeAttempt.Applied;}));
            paused.SetResult();
            Assert.Equal(VolumeBoostResult.Failed,await first);
            Assert.Equal(2,calls);
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.4",()=>{calls++;return VolumeAttempt.Applied;}));
            Assert.Equal(2,calls);
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public async Task VolumeBoostDoesNotTouchAudioWhenCancelledOrWhenDeviceNeverAppears()
    {
        var root=Directory.CreateTempSubdirectory("StoreDebt-VolumeMissing-").FullName;
        try
        {
            int calls=0;
            VolumeAttempt Missing(){calls++;return VolumeAttempt.Unavailable;}
            using var stop=new CancellationTokenSource();stop.Cancel();
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.4",Missing,stop.Token));
            Assert.Equal(0,calls);Assert.False(File.Exists(Path.Combine(root,ReleaseVolumeBoost.MarkerName)));
            Assert.Equal(VolumeBoostResult.Unavailable,await ReleaseVolumeBoost.RunOnce(root,"1.2.4",Missing,delay:_=>Task.CompletedTask));
            Assert.Equal(12,calls);
            Assert.Equal(VolumeBoostResult.Skipped,await ReleaseVolumeBoost.RunOnce(root,"1.2.4",Missing));
            Assert.Equal(12,calls);
        }
        finally{Directory.Delete(root,true);}
    }
}
