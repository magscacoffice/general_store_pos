using KhanBabaPos.Wpf.Services;
using Xunit;

namespace KhanBabaPos.Wpf.Tests;

public sealed class KhataEntrySemanticsTests
{
    [Fact]
    public void ManualDebitIncreasesCustomerDebitAndRunningBalance()
    {
        var entry = new KhataEntry(1, "2026-12-04", "manual_debit", 250, "Manual debit", 750);
        Assert.Equal(250, entry.Debit);
        Assert.Equal(0, entry.Credit);
        Assert.Equal("Manual Debit", entry.TypeLabel);
        Assert.Equal(750, entry.RunningBalance);
    }

    [Fact]
    public void ManualCreditIsShownAsCustomerCredit()
    {
        var entry = new KhataEntry(2, "2026-12-04", "manual_credit", 100, "Manual credit", 650);
        Assert.Equal(0, entry.Debit);
        Assert.Equal(100, entry.Credit);
        Assert.Equal("Manual Credit", entry.TypeLabel);
    }
}
