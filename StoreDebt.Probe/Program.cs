using StoreDebt;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;

// This test harness is separate from the desktop executable. All cases run in a fresh temp folder.
if(args is ["--child",string folder,string token] && Guid.TryParseExact(token,"N",out _) &&
    Path.GetFullPath(folder)==Path.Combine(Path.GetTempPath(),"StoreDebtProbe-"+token))
{
    var writer=new Ledger(folder);
    using var keepOpen=writer.Open();
    var current=keepOpen.Customers.Single().CurrentBalance;
    writer.Post(1,current==0?Kind.Debt:Kind.Payment,1000);
    Console.WriteLine("COMMIT");
    Console.Out.Flush();
    Thread.Sleep(TimeSpan.FromSeconds(30));
    return;
}
string nonce=Guid.NewGuid().ToString("N");
string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"StoreDebtProbe-"+nonce)).FullName;
try
{
    new Ledger(dir).SaveCustomer(0,"اختبار");
    for(int i=0;i<40;i++)
    {
        var info=new ProcessStartInfo(Environment.ProcessPath!) {UseShellExecute=false,RedirectStandardOutput=true};
        info.ArgumentList.Add("--child");info.ArgumentList.Add(dir);info.ArgumentList.Add(nonce);
        using var child=Process.Start(info)!;
        try
        {
            if(await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(25))!="COMMIT")
                throw new Exception("No commit confirmation.");
        }
        finally
        {
            if(!child.HasExited)child.Kill();
            await child.WaitForExitAsync();
        }
        using var db=new Ledger(dir).Open();
        if(db.Transactions.Count()!=i+1 || db.Customers.Single().CurrentBalance!=(i%2==0?1000:0))
            throw new Exception($"Commit loss at iteration {i}");
    }
    Console.WriteLine("Crash verification passed: 20 debts and 20 payments");
}
finally{Directory.Delete(dir,true);}
