using Xunit;
namespace StoreDebt.Tests;

public sealed class Privacy
{
    [Theory]
    [InlineData(Secret.List)]
    [InlineData(Secret.Person)]
    [InlineData(Secret.Total)]
    [InlineData(Secret.TodayPaid)]
    public void MaskOnlyInView(Secret key)
    {
        var vm=new MainViewModel(null!);
        Assert.Equal("••••••",vm.Display(key,125000));
        vm.Toggle(key);
        Assert.Equal("125,000 د.ع",vm.Display(key,125000));
        foreach(var other in Enum.GetValues<Secret>().Except([key]))Assert.False(vm.Visible(other));
        vm.Toggle(key);Assert.False(vm.Visible(key));
        vm.Toggle(key);vm.Go(Screen.File,10);Assert.False(vm.Visible(key));
        vm.Toggle(Secret.Person);vm.Select(11);Assert.False(vm.Visible(Secret.Person));
    }
}
