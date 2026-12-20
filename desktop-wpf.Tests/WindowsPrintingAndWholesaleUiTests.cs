using System.Windows;
using System.Windows.Documents;
using KhanBabaPos.Wpf;
using Xunit;

namespace KhanBabaPos.Wpf.Tests;

public sealed class WindowsPrintingAndWholesaleUiTests
{
    [Fact]
    public void SaleTypeOptionsIncludeVisibleWholesaleCustomerLabelAndLegacyValue()
    {
        var wholesale = MainWindow.SaleTypeOptions.Single(x => x.Value == "Wholesale");
        Assert.Equal("Wholesale Customer", wholesale.Label);
        Assert.Equal("Wholesale", wholesale.ToString());
        Assert.Equal(new[] { "Walk-in", "Khata", "Wholesale" },
            MainWindow.SaleTypeOptions.Select(x => x.Value));
    }

    [Fact]
    public void MotionTokensKeepCashierTransitionsShortAndHoldConfirmWithinRequestedWindow()
    {
        Assert.Equal(120, MotionSpecs.Quick.TotalMilliseconds);
        Assert.Equal(220, MotionSpecs.Standard.TotalMilliseconds);
        Assert.Equal(360, MotionSpecs.Settle.TotalMilliseconds);
        Assert.InRange(MotionSpecs.HoldConfirm.TotalMilliseconds, 900, 1200);
    }

    [Theory]
    [InlineData("Black Copper BC-86AC", true)]
    [InlineData("BC86-AC", true)]
    [InlineData("Microsoft Print to PDF", false)]
    [InlineData(null, false)]
    public void ThermalPrinterDetectionSelectsEscPosOnlyForBc86Ac(string? printerName, bool expected)
    {
        Assert.Equal(expected, MainWindow.IsEscPosThermalPrinter(printerName));
    }

    [Fact]
    public void CartLineRateAndQuantityChangesRecalculateLineTotalAndRespectStockFloor()
    {
        var line = new CartLine("Test item", "123", 120, 2, 100, "pcs", 3);
        line.Price = 90;
        Assert.Equal(105d, line.Price);
        Assert.Equal(210d, line.LineTotal);

        line.Quantity = 3;
        Assert.Equal(315d, line.LineTotal);
        line.Quantity = 4;
        Assert.Equal(3, line.Quantity);
    }

    [Fact]
    public void WindowsDriverReceiptDocumentUses80MmAndContainsReceiptLines()
    {
        RunOnSta(() =>
        {
            var document = WindowsReceiptPrintDocument.Create(
                "KHAN BABA\nGENERAL STORE\nBill# 000042\nNET AMOUNT: Rs. 1100");
            Assert.Equal(80d * 96d / 25.4d, document.PageWidth, 2);
            Assert.True(document.PageHeight >= 4 * 12);
            var paragraphs = document.Blocks.OfType<Paragraph>().ToArray();
            Assert.Equal(4, paragraphs.Length);
            Assert.Equal(TextAlignment.Center, paragraphs[0].TextAlignment);
            Assert.Equal(TextAlignment.Center, paragraphs[3].TextAlignment);
            Assert.Equal("Bill# 000042", paragraphs[2].Inlines.OfType<Run>().Single().Text);
        });
    }

    private static void RunOnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw error;
    }
}
