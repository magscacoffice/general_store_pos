using System.Printing;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Data;
using System.Windows.Media;
using KhanBabaPos.Wpf.Services;
namespace KhanBabaPos.Wpf;
public sealed class PrinterInvoiceWindow:Window
{
 readonly PrinterSettingsService service=new();readonly SaleHistoryRecord? sale;readonly IReadOnlyList<SaleHistoryItem> items;
 readonly ListView printers=new(){Height=170,MinWidth=250};
 readonly TextBox preview=new(){IsReadOnly=true,FontFamily=new FontFamily("Consolas"),FontSize=12,TextWrapping=TextWrapping.NoWrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,BorderThickness=new Thickness(0),Background=Brushes.White};
 readonly TextBlock status=new(){Foreground=Brushes.DimGray,TextWrapping=TextWrapping.Wrap};readonly bool printImmediately;PrinterPreferences prefs=new();IReadOnlyList<PrinterQueueInfo> queues=[];
 public PrinterInvoiceWindow(SaleHistoryRecord? sale=null,IReadOnlyList<SaleHistoryItem>? items=null,bool printImmediately=false){this.sale=sale;this.items=items??Array.Empty<SaleHistoryItem>();this.printImmediately=printImmediately;Title="Printer & Invoice | F9 / Ctrl+P: Thermal Print";Width=1320;Height=820;MinWidth=980;MinHeight=650;WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=Brushes.WhiteSmoke;Content=Layout();Loaded+=async(_,_)=>{try{await LoadAsync();if(this.printImmediately)await RunActionAsync(()=>PrintWindowsDriverAsync(preview.Text,"Khan Baba POS Invoice"));}catch(Exception ex){status.Text="Printer screen could not initialize: "+ex.Message;}};PreviewKeyDown+=async(_,e)=>{if(e.Key==System.Windows.Input.Key.F9||(e.Key==System.Windows.Input.Key.P&&System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control)){e.Handled=true;await PrintWindowsDriverAsync(preview.Text,"Khan Baba POS Invoice");}else if(e.Key==System.Windows.Input.Key.Escape){Close();e.Handled=true;}};}
 UIElement Layout(){var root=new DockPanel{Margin=new Thickness(20)};var header=new DockPanel{LastChildFill=false,Margin=new Thickness(0,0,0,14)};var back=Btn("← Back");back.Click+=(_,_)=>Close();DockPanel.SetDock(back,Dock.Left);header.Children.Add(back);var title=new TextBlock{Text="Printer & Invoice",FontSize=24,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(14,0,0,0)};header.Children.Add(title);DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
 var split=new Grid();split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(450),MinWidth=360});split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(14)});split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=420});
 var leftContent=new StackPanel();var printerCard=Card();var p=new StackPanel();p.Children.Add(new TextBlock{Text="PRINTER",FontWeight=FontWeights.Bold,Foreground=Brushes.DimGray});var row=new DockPanel{Margin=new Thickness(0,8,0,8)};printers.View=CreatePrinterView();row.Children.Add(printers);var scan=Btn("Refresh");scan.Click+=async(_,_)=>await RunActionAsync(RefreshPrintersAsync);DockPanel.SetDock(scan,Dock.Right);row.Children.Add(scan);p.Children.Add(row);var select=Btn("Select as Preferred Printer");select.Click+=async(_,_)=>await RunActionAsync(()=>SelectPrinterAsync());p.Children.Add(select);printerCard.Child=p;DockPanel.SetDock(printerCard,Dock.Top);leftContent.Children.Add(printerCard);
 // Receipt tuning controls are intentionally absent; output uses fixed 80mm defaults.
 
 var actions=Card();var actionPanel=new StackPanel();var print=Btn("Print Invoice (Windows)");print.Background=new SolidColorBrush(Color.FromRgb(23,59,50));print.Foreground=Brushes.White;print.FontWeight=FontWeights.Bold;print.HorizontalContentAlignment=HorizontalAlignment.Center;print.Click+=async(_,_)=>await RunActionAsync(()=>PrintWindowsDriverAsync(preview.Text,"Khan Baba POS Invoice"));actionPanel.Children.Add(print);var rawPrint=Btn("Raw ESC/POS Receipt");rawPrint.Click+=async(_,_)=>await RunActionAsync(PrintReceiptAsync);actionPanel.Children.Add(rawPrint);var testPrint=Btn("Windows Driver Test Print");testPrint.Click+=async(_,_)=>await RunActionAsync(TestPrintAsync);actionPanel.Children.Add(testPrint);var previewBtn=Btn("Invoice Preview");previewBtn.Click+=(_,_)=>RunAction(ShowInvoicePreview);actionPanel.Children.Add(previewBtn);var share=Btn("Share Bill (Copy Text)");share.Click+=(_,_)=>RunAction(ShareBill);actionPanel.Children.Add(share);var sharePdf=Btn("Share PDF");sharePdf.Click+=async(_,_)=>await RunActionAsync(()=>SavePdfAsync(true));actionPanel.Children.Add(sharePdf);var savePdf=Btn("Save PDF to Device");savePdf.Click+=async(_,_)=>await RunActionAsync(()=>SavePdfAsync(false));actionPanel.Children.Add(savePdf);actions.Child=actionPanel;DockPanel.SetDock(actions,Dock.Top);leftContent.Children.Add(actions);
 var right=new DockPanel{Margin=new Thickness(8,0,0,0)};var previewCard=Card();var pc=new DockPanel();var previewTitle=new TextBlock{Text="Receipt Preview",FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(previewTitle,Dock.Top);pc.Children.Add(previewTitle);pc.Children.Add(preview);previewCard.Child=pc;right.Children.Add(previewCard);DockPanel.SetDock(status,Dock.Bottom);status.Margin=new Thickness(0,10,0,0);right.Children.Add(status);Grid.SetColumn(right,2);split.Children.Add(right);var left=new ScrollViewer{Content=leftContent,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,0,8,0)};Grid.SetColumn(left,0);split.Children.Add(left);root.Children.Add(split);
 return root;}
 static Border Card()=>new(){Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(220,229,224)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(16),Margin=new Thickness(0,0,0,12)};
 static Button Btn(string s)=>new(){Content=s,Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,0,0,8),Cursor=System.Windows.Input.Cursors.Hand};
 GridView CreatePrinterView(){var view=new GridView();var printerCell=new FrameworkElementFactory(typeof(StackPanel));printerCell.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);var icon=new FrameworkElementFactory(typeof(TextBlock));icon.SetValue(TextBlock.TextProperty,"▣");icon.SetValue(TextBlock.MarginProperty,new Thickness(0,0,8,0));var printerName=new FrameworkElementFactory(typeof(TextBlock));printerName.SetBinding(TextBlock.TextProperty,new Binding("Name"));printerCell.AppendChild(icon);printerCell.AppendChild(printerName);view.Columns.Add(new GridViewColumn{Header="Printer",CellTemplate=new DataTemplate{VisualTree=printerCell},Width=210});view.Columns.Add(new GridViewColumn{Header="Status",DisplayMemberBinding=new Binding("DisplayStatus"),Width=95});var button=new FrameworkElementFactory(typeof(Button));button.SetValue(Button.ContentProperty,"Connect");button.SetValue(Button.PaddingProperty,new Thickness(8,4,8,4));button.SetBinding(Button.TagProperty,new Binding());button.AddHandler(Button.ClickEvent,new RoutedEventHandler(async(sender,args)=>{if(sender is Button b&&b.Tag is PrinterQueueInfo q)await RunActionAsync(()=>SelectPrinterAsync(q));}));view.Columns.Add(new GridViewColumn{Header="Action",CellTemplate=new DataTemplate{VisualTree=button},Width=85});return view;}

 async Task LoadAsync(){prefs=await service.LoadAsync();await RefreshPrintersAsync();RefreshPreview();}
 async Task RunActionAsync(Func<Task> action){try{await action();}catch(Exception ex){status.Text="Action failed: "+ex.Message;}}
 void RunAction(Action action){try{action();}catch(Exception ex){status.Text="Action failed: "+ex.Message;}}
 async Task RefreshPrintersAsync(){try{queues=await service.GetInstalledAsync();printers.ItemsSource=queues;if(!string.IsNullOrWhiteSpace(prefs.PreferredPrinter)){var saved=queues.FirstOrDefault(x=>x.Name==prefs.PreferredPrinter);printers.SelectedItem=saved;status.Text=saved is null?"Saved printer is unavailable. Select another printer explicitly.":saved.IsAvailable?"Saved printer is available in Windows.":"Saved printer queue is offline or unavailable."; }else status.Text="Select a Windows printer queue."; }catch(Exception e){status.Text="Printer discovery failed: "+e.Message;}}
 async Task SelectPrinterAsync(PrinterQueueInfo? chosen=null){var q=chosen??printers.SelectedItem as PrinterQueueInfo;if(q is null){status.Text="Choose a printer from the list first.";return;}printers.SelectedItem=q;prefs=prefs with{PreferredPrinter=q.Name};await service.SaveWorkstationAsync(prefs);status.Text=q.IsAvailable?$"Preferred printer saved: {q.Name} (Windows queue available).":$"Preferred printer saved: {q.Name}, but its queue is currently unavailable/offline.";}
 void RefreshPreview(){if(!IsLoaded)return;preview.Text=EscPosReceiptBuilder.BuildText(sale,items,prefs);}
 async Task PrintReceiptAsync(){if(sale is null||sale.SaleId<=0){status.Text="Draft receipt RAW print disabled. Save the sale first.";return;}if(printers.SelectedItem is not PrinterQueueInfo q){status.Text="Select a printer first.";return;}if(!q.IsAvailable){status.Text="Selected printer is offline/unavailable. Choose an available queue.";return;}try{prefs=prefs with{PreferredPrinter=q.Name};await service.SaveWorkstationAsync(prefs);await service.PrintRawAsync(q.Name,EscPosReceiptBuilder.BuildBytes(preview.Text,prefs));status.Text="RAW ESC/POS receipt data sent. Confirm physical output."; }catch(Exception e){status.Text="RAW receipt print failed: "+e.Message;}}
 async Task TestPrintAsync(){var sample="KHAN BABA GENERAL STORE\nWINDOWS DRIVER PRINT TEST\nPrinter queue: "+(printers.SelectedItem as PrinterQueueInfo)?.Name+"\n\nIf this test page prints, the standard Windows driver path is working.\n\n";await PrintWindowsDriverAsync(sample,"Khan Baba POS Printer Test");}
 async Task PrintWindowsDriverAsync(string text,string documentTitle){var document=WindowsReceiptPrintDocument.Create(text);var dialog=new PrintDialog();if(printers.SelectedItem is PrinterQueueInfo preferred){try{using var server=new LocalPrintServer();dialog.PrintQueue=server.GetPrintQueue(preferred.Name);dialog.PrintTicket=dialog.PrintQueue.DefaultPrintTicket;}catch(Exception ex){status.Text="Saved printer could not be selected; choose a printer in the Windows dialog. "+ex.Message;}}
 if(dialog.ShowDialog()!=true){status.Text="Print cancelled.";return;}try{if(dialog.PrintQueue is not null){var ticket=dialog.PrintTicket??dialog.PrintQueue.DefaultPrintTicket;ticket.PageOrientation=PageOrientation.Portrait;ticket.PageMediaSize=new PageMediaSize(document.PageWidth,document.PageHeight);var validated=dialog.PrintQueue.MergeAndValidatePrintTicket(dialog.PrintQueue.DefaultPrintTicket,ticket);dialog.PrintTicket=validated.ValidatedPrintTicket;}}catch(Exception ex){status.Text="Custom receipt paper size is not supported by this driver; printing using its selected paper settings. "+ex.Message;}
 var paginator=((IDocumentPaginatorSource)document).DocumentPaginator;paginator.PageSize=new Size(document.PageWidth,document.PageHeight);dialog.PrintDocument(paginator,documentTitle);status.Text="Windows print job submitted to "+(dialog.PrintQueue?.Name??"the selected printer")+"; check the printer output.";}
 void ShowInvoicePreview(){if(sale is null){MessageBox.Show("No saved invoice selected.","Invoice Preview");return;}if(sale.SaleId<=0){status.Text="Unposted draft receipt preview is shown in the preview pane.";return;}new SaleDetailsWindow(sale,items){Owner=this}.ShowDialog();}
 void ShareBill(){if(sale is null)return;Clipboard.SetText(preview.Text);status.Text="Bill text copied. Paste it into your preferred sharing app.";}
 async Task SavePdfAsync(bool openAfterSave){if(sale is null){status.Text="Open a saved invoice first to export PDF.";return;}var dialog=new SaveFileDialog{Filter="PDF document (*.pdf)|*.pdf",DefaultExt=".pdf",AddExtension=true,FileName=sale.SaleId<=0?"KhanBaba_Draft_Preview.pdf":$"KhanBaba_Invoice_{sale.SaleId:D6}.pdf",Title="Save Khan Baba Invoice"};if(dialog.ShowDialog(this)!=true)return;try{await File.WriteAllBytesAsync(dialog.FileName,PdfReceiptBuilder.Build(preview.Text,prefs));if(openAfterSave)Process.Start(new ProcessStartInfo(dialog.FileName){UseShellExecute=true});status.Text=openAfterSave?"PDF saved and opened. Attach it from your PDF viewer or file manager to share.":"PDF saved to "+dialog.FileName;}catch(Exception e){status.Text="PDF export failed: "+e.Message;}}

}

internal static class WindowsReceiptPrintDocument
{
    private const double DipsPerInch=96d;
    private const double MillimetersPerInch=25.4d;
    private const double ReceiptWidthMm=80d;
    private const double SideMarginMm=3d;
    private const double TopMarginMm=2d;
    private const double LineHeight=12d;
    internal static FlowDocument Create(string receiptText)
    {
        var lines=(receiptText??string.Empty).Replace("\\r",string.Empty).Split('\\n');
        var width=ReceiptWidthMm*DipsPerInch/MillimetersPerInch;
        var height=Math.Max(160d,lines.Length*LineHeight+TopMarginMm*2*DipsPerInch/MillimetersPerInch);
        var doc=new FlowDocument{PageWidth=width,PageHeight=height,PagePadding=new Thickness(SideMarginMm*DipsPerInch/MillimetersPerInch,TopMarginMm*DipsPerInch/MillimetersPerInch),ColumnWidth=width,ColumnGap=0,IsColumnWidthFlexible=false,FontFamily=new FontFamily("Consolas"),FontSize=8,TextWrapping=TextWrapping.NoWrap};
        foreach(var source in lines)
        {
            var line=source.TrimEnd();
            var trimmed=line.Trim();
            var centered=trimmed is "KHAN BABA" or "GENERAL STORE" or "G.T ROAD SANAWAN" or "PH#03451444325" or "THANK YOU - VISIT AGAIN" or "KHAN BABA GENERAL STORE" || trimmed.StartsWith("NET AMOUNT:",StringComparison.Ordinal);
            var paragraph=new Paragraph(new Run(line)){Margin=new Thickness(0),LineHeight=LineHeight,TextAlignment=centered?TextAlignment.Center:TextAlignment.Left};
            doc.Blocks.Add(paragraph);
        }
        return doc;
    }
}