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
    public void WindowsDriverReceiptDocumentUses80MmAndContainsReceiptLines()
    {
        var document = RunOnSta(() => WindowsReceiptPrintDocument.Create(
            "KHAN BABA\nGENERAL STORE\nBill# 000042\nNET AMOUNT: Rs. 1100"));
        Assert.Equal(80d * 96d / 25.4d, document.PageWidth, 2);
        Assert.True(document.PageHeight >= 4 * 12);
        var paragraphs = document.Blocks.OfType<Paragraph>().ToArray();
        Assert.Equal(4, paragraphs.Length);
        Assert.Equal(TextAlignment.Center, paragraphs[0].TextAlignment);
        Assert.Equal(TextAlignment.Center, paragraphs[3].TextAlignment);
        Assert.Equal("Bill# 000042", paragraphs[2].Inlines.OfType<Run>().Single().Text);
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T? result = default;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw error;
        return result!;
    }
}
