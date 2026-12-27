using System.IO;
using Xunit;

namespace StoreDebt.Tests;

public sealed class TotalDebtPrivacy
{
    [Fact]
    public void OnlyTotalRequiresLocalPinAndEveryRevealNeedsAuthentication()
    {
        var root=Directory.CreateTempSubdirectory("StoreDebt-TotalPin-").FullName;
        try
        {
            var ledger=new Ledger(root);
            var vm=new MainViewModel(ledger);
            Assert.False(vm.TotalPinConfigured);
            Assert.Equal("••••••",vm.Display(Secret.Total,125000));
            vm.Toggle(Secret.Total);Assert.False(vm.Visible(Secret.Total));
            Assert.Equal(TotalPinResult.NotConfigured,vm.UnlockTotal("2468"));
            Assert.Equal(TotalPinResult.InvalidFormat,vm.ConfigureTotalPin("123","123"));
            Assert.Equal(TotalPinResult.ConfirmationMismatch,vm.ConfigureTotalPin("2468","2469"));
            Assert.False(vm.Visible(Secret.Total));
            Assert.Equal(TotalPinResult.Granted,vm.ConfigureTotalPin("٢٤٦٨","2468"));
            Assert.True(vm.TotalPinConfigured);Assert.True(vm.Visible(Secret.Total));
            Assert.Equal("125,000 د.ع",vm.Display(Secret.Total,125000));
            vm.Toggle(Secret.Total);Assert.False(vm.Visible(Secret.Total));
            vm.Toggle(Secret.Total);Assert.False(vm.Visible(Secret.Total));
            Assert.Equal(TotalPinResult.Incorrect,vm.UnlockTotal("2469"));
            Assert.False(vm.Visible(Secret.Total));
            foreach(var key in new[]{Secret.TodayPaid,Secret.List,Secret.Person})
            {vm.Toggle(key);Assert.True(vm.Visible(key));Assert.False(vm.Visible(Secret.Total));}
            Assert.Equal(TotalPinResult.Granted,vm.UnlockTotal("2468"));
            vm.Go(Screen.Home);Assert.False(vm.Visible(Secret.Total));
            var restarted=new MainViewModel(new Ledger(root));
            Assert.True(restarted.TotalPinConfigured);Assert.False(restarted.Visible(Secret.Total));
            Assert.Equal(TotalPinResult.AlreadyConfigured,restarted.ConfigureTotalPin("1234","1234"));
            Assert.Equal(TotalPinResult.Granted,restarted.UnlockTotal("2468"));
            Assert.False(File.ReadAllBytes(Path.Combine(root,TotalDebtPin.FileName)).AsSpan().SequenceEqual(System.Text.Encoding.UTF8.GetBytes("2468")));
            Assert.Equal(49,new FileInfo(Path.Combine(root,TotalDebtPin.FileName)).Length);
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void WrongAttemptsAreLimitedAndDamagedCredentialFailsClosed()
    {
        var root=Directory.CreateTempSubdirectory("StoreDebt-TotalPin-").FullName;
        try
        {
            var pin=new TotalDebtPin(root);
            Assert.Equal(TotalPinResult.Granted,pin.Configure("2468","2468"));
            for(int i=0;i<4;i++)Assert.Equal(TotalPinResult.Incorrect,pin.Verify("0000"));
            Assert.Equal(TotalPinResult.Locked,pin.Verify("0000"));
            Assert.True(pin.RetrySeconds>0);
            Assert.Equal(TotalPinResult.Locked,pin.Verify("2468"));
            File.WriteAllBytes(Path.Combine(root,TotalDebtPin.FileName),[0,1,2]);
            var damaged=new TotalDebtPin(root);
            Assert.True(damaged.Configured);
            Assert.Equal(TotalPinResult.Unavailable,damaged.Verify("2468"));
            Assert.Equal(TotalPinResult.AlreadyConfigured,damaged.Configure("2468","2468"));
        }
        finally{Directory.Delete(root,true);}
    }
}
