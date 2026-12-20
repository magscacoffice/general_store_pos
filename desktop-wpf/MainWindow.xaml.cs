using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KhanBabaPos.Wpf.Services;

namespace KhanBabaPos.Wpf;

public partial class MainWindow : Window
{
    public ObservableCollection<CartLine> CartLines { get; } = [];
    public ObservableCollection<CustomerLookup> Customers { get; } = [];
    public ObservableCollection<PendingBillSnapshot> PendingBills { get; } = [];

    private readonly ProductLookupService _products = new();
    private readonly InventoryService _inventory = new();
    private readonly CustomerLookupService _customers = new();
    private readonly SalePostingService _sales;
    private readonly AccessService _access;
    private readonly AccessSession _session;
    private readonly WindowsDriveSyncService _driveSync;
    private IReadOnlyList<CustomerLookup> _allCustomers = [];
    private readonly PendingBillService _pendingBills;
    private readonly DispatcherTimer _searchTimer;
    private readonly DispatcherTimer _pendingSaveTimer;
    private CancellationTokenSource? _searchCts;
    private string _activeBillId = Guid.NewGuid().ToString("N");
    private bool _suppressPersistence;
    private bool _suppressPendingSelection;
    private bool _checkoutInProgress;
    private int? _recalledSaleId;

    public MainWindow(AccessService access, AccessSession session)
    {
        _access = access;
        _session = session;
        _pendingBills = new PendingBillService(access);
        _sales = new SalePostingService(access);
        _driveSync = new WindowsDriveSyncService(access);
        _driveSync.StatusChanged += DriveSync_StatusChanged;
        _driveSync.StartAutoSync();
        Closed += (_, _) =>
        {
            _driveSync.StopAutoSync();
            _driveSync.StatusChanged -= DriveSync_StatusChanged;
        };
        InitializeComponent();
        // Keep the complete window inside the usable display area (excluding the taskbar).
        // WPF dimensions and SystemParameters.WorkArea are both device-independent units.
        var workArea = SystemParameters.WorkArea;
        var availableWidth = Math.Max(480, workArea.Width - 16);
        var availableHeight = Math.Max(480, workArea.Height - 16);
        MinWidth = Math.Min(760, availableWidth);
        MinHeight = Math.Min(560, availableHeight);
        Width = Math.Min(1360, availableWidth);
        Height = Math.Min(860, availableHeight);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = workArea.Left + Math.Max(0, (workArea.Width - Width) / 2);
        Top = workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);
        AdminNavigationPanel.Visibility = session.Role == AccessRole.Admin
            ? Visibility.Visible
            : Visibility.Collapsed;
        DataContext = this;

        SaleTypeBox.DisplayMemberPath = nameof(SaleTypeOption.Label);
        SaleTypeBox.SelectedValuePath = nameof(SaleTypeOption.Value);
        foreach (var option in SaleTypeOptions)
            SaleTypeBox.Items.Add(option);
        SaleTypeBox.SelectedValue = "Walk-in";

        PaymentModeBox.Items.Add("Cash");
        PaymentModeBox.Items.Add("Credit");
        PaymentModeBox.Items.Add("Partial");
        PaymentModeBox.SelectedIndex = 0;
        DiscountModeBox.Items.Add("Rupe");
        DiscountModeBox.Items.Add("FeeSad (%)");
        DiscountModeBox.SelectedIndex = 0;

        CartLines.CollectionChanged += (_, args) =>
        {
            if (args.NewItems is not null)
                foreach (CartLine line in args.NewItems) line.PropertyChanged += CartLine_PropertyChanged;
            if (args.OldItems is not null)
                foreach (CartLine line in args.OldItems) line.PropertyChanged -= CartLine_PropertyChanged;
            RefreshTotals();
            SchedulePendingSave();
        };

        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _searchTimer.Tick += async (_, _) =>
        {
            _searchTimer.Stop();
            await SearchProductsAsync(ScannerBox.Text.Trim());
        };

        _pendingSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _pendingSaveTimer.Tick += async (_, _) =>
        {
            _pendingSaveTimer.Stop();
            await PersistActiveBillAsync();
        };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _products.VerifyDatabaseAsync();
            DatabaseStatusText.Text = "Existing SQLite v18 verified";
            DatabaseStatusText.Foreground = Brushes.SeaGreen;
            SearchStatusText.Text = "Database ready. Scan or search an item.";

            _allCustomers = await _customers.GetCustomersAsync();
            ApplyCustomerTypeFilter();
            CustomerBox.SelectedValue = 0;

            var pending = await _pendingBills.GetAllAsync();
            if (pending.Count > 0)
            {
                _suppressPendingSelection = true;
                PendingBills.Clear();
                foreach (var bill in pending) PendingBills.Add(bill);
                _suppressPendingSelection = false;
                RestoreBill(pending[0]);
            }
            else
            {
                _activeBillId = Guid.NewGuid().ToString("N");
                await RefreshPendingBillsAsync();
            }
        }
        catch (Exception ex)
        {
            DatabaseStatusText.Text = "Database unavailable";
            DatabaseStatusText.Foreground = Brushes.Firebrick;
            SearchStatusText.Text = ex.Message;
        }
        UserStatusText.Text = $"Signed in: {_session.DisplayName} ({_session.Role})";
        UpdateDriveStatus();
        _ = LoadPrinterStatusAsync();
        RefreshTotals();
        FocusScanner();
        _ = CheckForUpdatesOnStartupAsync();
    }


    private void DriveSync_StatusChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.InvokeAsync(UpdateDriveStatus);
            return;
        }
        UpdateDriveStatus();
    }

    private void UpdateDriveStatus()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.InvokeAsync(UpdateDriveStatus);
            return;
        }

        DriveStatusText.Text = !_driveSync.IsEnabled
            ? "Drive: Disabled"
            : !_driveSync.HasSavedCredentials
                ? "Drive: Connect required"
                : _driveSync.LastError is not null
                    ? "Drive: Sync error"
                    : _driveSync.LastSyncAtUtc is DateTimeOffset lastSync
                        ? $"Drive: Synced {lastSync.LocalDateTime:t}"
                        : "Drive: Connected — first sync pending";
        DriveStatusText.ToolTip = _driveSync.Status;
    }

    private async Task LoadPrinterStatusAsync()
    {
        try
        {
            var printerService = new PrinterSettingsService();
            var preferences = await printerService.LoadAsync();
            if (string.IsNullOrWhiteSpace(preferences.PreferredPrinter))
            {
                PrinterStatusText.Text = "Printer: Not selected";
                return;
            }

            var queues = await printerService.GetInstalledAsync();
            var saved = queues.FirstOrDefault(x =>
                string.Equals(x.Name, preferences.PreferredPrinter, StringComparison.OrdinalIgnoreCase));
            PrinterStatusText.Text = saved is null
                ? $"Printer: {preferences.PreferredPrinter} (not installed)"
                : saved.IsAvailable
                    ? $"Printer: {saved.Name} (available)"
                    : $"Printer: {saved.Name} (unavailable)";
        }
        catch
        {
            PrinterStatusText.Text = "Printer: Status unavailable";
        }
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            var updater = new NativeUpdateService();
            var installed = NativeUpdateService.GetInstalledVersion();
            var latest = await updater.GetLatestVersionAsync();
            UpdateStatusText.Text = $"Windows version: installed {installed} • latest {latest}";
            if (latest <= installed)
            {
                UpdateButton.Content = "✓ POS is up to date";
                UpdateStatusText.Foreground = Brushes.SeaGreen;
                return;
            }
            var update = await updater.CheckForUpdateAsync();
            if (update is null) return;
            UpdateButton.Content = $"⬆ Update {update.Version} available";
            UpdateButton.Background = new SolidColorBrush(Color.FromRgb(220, 239, 226));
            UpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(23, 75, 49));
            UpdateStatusText.Text = $"Update available: installed {installed} • latest {update.Version}. Admin can open Check for Updates.";
            UpdateStatusText.Foreground = Brushes.SeaGreen;

            // Persist the last notified stable version so startup does not repeat the same popup.
            var notificationDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KhanBabaPOS");
            Directory.CreateDirectory(notificationDirectory);
            var notificationFile = Path.Combine(notificationDirectory, "last-notified-version.txt");
            var lastNotified = File.Exists(notificationFile)
                ? (await File.ReadAllTextAsync(notificationFile)).Trim()
                : string.Empty;
            var versionText = update.Version.ToString();
            if (!string.Equals(lastNotified, versionText, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                    $"Khan Baba POS ka naya stable version {versionText} available hai.\n\n{update.ReleaseNotes}\n\nInstaller download/install tab tak disabled rahega jab tak production signing certificate configure nahi hota.",
                    "Khan Baba POS — Update Available",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                await File.WriteAllTextAsync(notificationFile, versionText);
            }
        }
        catch (Exception ex)
        {
            // Update checks are best-effort and must never block offline billing.
            UpdateStatusText.Text = "Update check unavailable (offline or release not published).";
            UpdateStatusText.Foreground = Brushes.Gray;
            System.Diagnostics.Debug.WriteLine("Khan Baba update check: " + ex.Message);
        }
    }

    private void ApplyCustomerTypeFilter()
    {
        var type = SaleTypeBox.SelectedItem?.ToString() ?? "Walk-in";
        Customers.Clear();
        if (type == "Walk-in")
        {
            Customers.Add(new CustomerLookup(0, "Walk-in Customer", string.Empty, 0, "Walk-in"));
            CustomerBox.SelectedValue = 0;
            return;
        }

        foreach (var customer in _allCustomers.Where(x =>
                     string.Equals(x.CustomerType, type, StringComparison.OrdinalIgnoreCase)))
            Customers.Add(customer);
        CustomerBox.SelectedValue = null;
    }

    private void SaleTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressPersistence)
        {
            ApplyCustomerTypeFilter();
            return;
        }
        if (CartLines.Count > 0 && e.RemovedItems.Count > 0)
        {
            _suppressPersistence = true;
            SaleTypeBox.SelectedItem = e.RemovedItems[0];
            _suppressPersistence = false;
            SearchStatusText.Text = "Customer type change karne se pehle cart clear karein.";
            return;
        }
        ApplyCustomerTypeFilter();
        RefreshTotals();
        SchedulePendingSave();
    }

    private void FocusScanner()
    {
        SuggestionsPopup.IsOpen = false;
        ScannerBox.Focus();
        Keyboard.Focus(ScannerBox);
        ScannerBox.CaretIndex = ScannerBox.Text.Length;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // WPF can expose system/Alt-modified keys as Key.System. Normalize the
        // key before dispatch so the cashier shortcuts are not silently missed.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        var textEntryFocused = Keyboard.FocusedElement is TextBox ||
                              Keyboard.FocusedElement is PasswordBox;
        var scannerFocused = ScannerBox.IsKeyboardFocusWithin;

        // Ctrl+P must remain available in the always-ready scanner field, while
        // ordinary editable fields keep their normal text-editing behaviour.
        if (key == Key.P && modifiers == ModifierKeys.Control &&
            (!textEntryFocused || scannerFocused))
        {
            SaveAndPrint_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (key == Key.F3 && modifiers == ModifierKeys.None)
        {
            _ = CyclePendingBillAsync(1);
            e.Handled = true;
            return;
        }
        if (key == Key.F3 && modifiers == ModifierKeys.Shift)
        {
            _ = CyclePendingBillAsync(-1);
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.None)
        {
            switch (key)
            {
                case Key.F1:
                    MessageBox.Show(
                        "CASHIER KEYBOARD SHORTCUTS\n\nF1  Keyboard help\nF2  Barcode scanner / product search\nF3  Next pending bill (Shift+F3 previous)\nF4  Customer selection\nF5  New bill\nF6  Discount\nF7  Cash received\nF8  Payment mode\nF9  Save & Print (final saved receipt)\nF10 Save Only (no print)\nF11 Increase selected item quantity\nF12 Decrease selected item quantity\nCtrl+Delete Remove selected item\nCtrl+Shift+Delete Clear current bill\nCtrl+P Save & Print\n\nDraft Preview is separate and does not post a sale.",
                        "Khan Baba POS — Keyboard Shortcuts", MessageBoxButton.OK, MessageBoxImage.Information);
                    break;
                case Key.F2:
                    FocusScanner();
                    break;
                case Key.F4:
                    CustomerBox.Focus();
                    CustomerBox.IsDropDownOpen = true;
                    break;
                case Key.F5:
                    if (!_checkoutInProgress) _ = CreateNewBillAsync();
                    break;
                case Key.F6:
                    DiscountValueBox.Focus();
                    DiscountValueBox.SelectAll();
                    break;
                case Key.F7:
                    PartialAmountBox.Focus();
                    PartialAmountBox.SelectAll();
                    break;
                case Key.F8:
                    PaymentModeBox.Focus();
                    PaymentModeBox.IsDropDownOpen = true;
                    break;
                case Key.F9:
                    if (!_checkoutInProgress) SaveAndPrint_Click(this, new RoutedEventArgs());
                    break;
                case Key.F10:
                    if (!_checkoutInProgress) Checkout_Click(this, new RoutedEventArgs());
                    break;
                case Key.F11:
                case Key.F12:
                    if (CartGrid.SelectedItem is CartLine selectedLine)
                    {
                        selectedLine.Quantity = Math.Clamp(
                            selectedLine.Quantity + (key == Key.F11 ? 1 : -1),
                            1, Math.Max(1, selectedLine.AvailableStock));
                    }
                    else
                    {
                        SearchStatusText.Text = "Quantity change ke liye pehle cart mein item select karein.";
                    }
                    break;
                case Key.Escape:
                    if (!SuggestionsList.IsKeyboardFocusWithin) return;
                    FocusScanner();
                    break;
                default:
                    return;
            }

            e.Handled = true;
            return;
        }

        // Delete shortcuts must not erase the cashier's search, discount or amount.
        if (!textEntryFocused &&
            modifiers == (ModifierKeys.Control | ModifierKeys.Shift) &&
            key == Key.Delete)
        {
            ClearBill_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (!textEntryFocused && modifiers == ModifierKeys.Control && key == Key.Delete)
        {
            RemoveSelected_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void ScannerBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchTimer.Stop();
        _searchCts?.Cancel();
        SuggestionsPopup.IsOpen = false;
        SuggestionsList.ItemsSource = null;
        if (string.IsNullOrWhiteSpace(ScannerBox.Text))
        {
            SearchStatusText.Text = "Ready for barcode scan.";
            return;
        }
        SearchStatusText.Text = "Searching products…";
        _searchTimer.Start();
    }

    private async Task SearchProductsAsync(string query)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        try
        {
            var results = await _products.SearchAsync(query, token);
            if (token.IsCancellationRequested || !string.Equals(query, ScannerBox.Text.Trim(), StringComparison.Ordinal))
                return;
            SuggestionsList.ItemsSource = results;
            SuggestionsPopup.IsOpen = results.Count > 0;
            SearchStatusText.Text = results.Count == 0
                ? "No matching product found."
                : $"{results.Count} matching product(s). Press Enter to add the highlighted result.";
            if (results.Count > 0) SuggestionsList.SelectedIndex = 0;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { SearchStatusText.Text = "Product search failed: " + ex.Message; }
    }

    private async void ScannerBox_KeyDown(object sender, KeyEventArgs e)
    {
        if ((e.Key == Key.Down || e.Key == Key.Up) && SuggestionsList.Items.Count > 0)
        {
            SuggestionsPopup.IsOpen = true;
            SuggestionsList.SelectedIndex = e.Key == Key.Down
                ? Math.Clamp(SuggestionsList.SelectedIndex < 0 ? 0 : SuggestionsList.SelectedIndex, 0, SuggestionsList.Items.Count - 1)
                : SuggestionsList.Items.Count - 1;
            SuggestionsList.Focus();
            SuggestionsList.ScrollIntoView(SuggestionsList.SelectedItem);
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        var query = ScannerBox.Text.Trim();
        if (query.Length == 0) return;
        try
        {
            var exact = await _products.FindExactBarcodeAsync(query);
            if (exact is not null)
            {
                AddProduct(exact);
                return;
            }
            if (SuggestionsList.SelectedItem is ProductLookup selected)
            {
                AddProduct(selected);
                return;
            }
            await SearchProductsAsync(query);
            if (SuggestionsList.Items.Count > 0 && SuggestionsList.Items[0] is ProductLookup first)
            {
                if (string.Equals(first.Barcode, query, StringComparison.OrdinalIgnoreCase))
                    AddProduct(first);
                else
                {
                    SuggestionsPopup.IsOpen = true;
                    SuggestionsList.Focus();
                    SearchStatusText.Text = "Exact barcode match nahi mila. List se sahi product select karein.";
                }
            }
            else
                await PromptAddUnknownProductAsync(query);
        }
        catch (Exception ex) { SearchStatusText.Text = "Scan lookup failed: " + ex.Message; }
    }

    private async Task PromptAddUnknownProductAsync(string barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode)) return;
        if (_session.Role != AccessRole.Admin)
        {
            SearchStatusText.Text = $"Barcode {barcode} inventory mein nahi mila. Add karne ke liye Admin login zaroori hai.";
            FocusScanner();
            return;
        }

        var answer = MessageBox.Show(
            $"Barcode '{barcode}' inventory mein nahi mila. Kya aap isay inventory mein add karna chahte hain?",
            "Unknown product", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            FocusScanner();
            return;
        }

        var editor = new ProductEditorWindow(initialBarcode: barcode) { Owner = this };
        if (editor.ShowDialog() != true || editor.Product is null)
        {
            FocusScanner();
            return;
        }

        try
        {
            await _inventory.CreateAsync(editor.Product);
            var created = await _products.FindExactBarcodeAsync(editor.Product.Barcode);
            if (created is not null && created.Quantity > 0)
                AddProduct(created);
            else
            {
                SearchStatusText.Text = $"{editor.Product.Name} inventory mein add ho gaya. Sale se pehle stock quantity enter karein.";
                FocusScanner();
            }
        }
        catch (Exception ex)
        {
            SearchStatusText.Text = "Product add nahi ho saka: " + ex.Message;
            FocusScanner();
        }
    }

    private void SuggestionsList_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

    private void SuggestionsList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SuggestionsList.SelectedItem is ProductLookup selected)
        {
            AddProduct(selected);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            FocusScanner();
            e.Handled = true;
        }
    }

    private void SuggestionsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SuggestionsList.SelectedItem is ProductLookup selected) AddProduct(selected);
    }

    private void CartLine_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshTotals();
        SchedulePendingSave();
    }

    private void AddProduct(ProductLookup product)
    {
        var existing = CartLines.FirstOrDefault(x => string.Equals(x.Barcode, product.Barcode, StringComparison.Ordinal));
        var inCart = existing?.Quantity ?? 0;
        if (product.Quantity <= inCart)
        {
            SearchStatusText.Text = $"Available stock is only {product.Quantity} {product.StockUnit}.";
            FocusScanner();
            return;
        }

        var safePrice = SalePricingPolicy.DefaultPrice(
            SaleTypeBox.SelectedItem?.ToString() ?? "Walk-in",
            product.Price,
            product.WholesalePrice,
            product.PurchasePrice);
        if (existing is null)
            CartLines.Add(new CartLine(product.Name, product.Barcode, safePrice, 1,
                product.PurchasePrice, product.StockUnit, product.Quantity));
        else
            existing.Quantity = Math.Min(existing.Quantity + 1, product.Quantity);

        ScannerBox.Clear();
        SuggestionsPopup.IsOpen = false;
        SuggestionsList.ItemsSource = null;
        SearchStatusText.Text = $"{product.Name} added. Scan the next item.";
        RefreshTotals();
        FocusScanner();
    }

    private double Subtotal => CartLines.Sum(x => x.LineTotal);
    private double DiscountValue => double.TryParse(DiscountValueBox.Text, NumberStyles.Number,
        CultureInfo.InvariantCulture, out var value) ? value : 0;
    private bool IsPercentageDiscount => DiscountModeBox.SelectedIndex == 1;
    private double CalculatedDiscount => IsPercentageDiscount ? Subtotal * DiscountValue / 100d : DiscountValue;
    private double FinalTotal => Math.Max(0d, Subtotal - CalculatedDiscount);

    private void RefreshTotals()
    {
        if (SubtotalText is null) return;
        SubtotalText.Text = $"Rs. {Subtotal:N2}";
        FinalTotalText.Text = $"Rs. {FinalTotal:N2}";
        DiscountPreviewText.Text = $"Discount: Rs. {CalculatedDiscount:N2}";
        var paymentMode = PaymentModeBox.SelectedItem?.ToString() ?? "Cash";
        var displayedReceived = paymentMode switch
        {
            "Cash" => FinalTotal,
            "Partial" when double.TryParse(PartialAmountBox.Text, NumberStyles.Number,
                CultureInfo.InvariantCulture, out var partial) && double.IsFinite(partial) && partial > 0 => partial,
            _ => 0d
        };
        ReceivedBalanceText.Text = $"Received Rs. {displayedReceived:N2}  •  Due Rs. {Math.Max(0d, FinalTotal - displayedReceived):N2}";
        CartCountText.Text = $"{CartLines.Sum(x => x.Quantity)} units • {CartLines.Count} lines";
        CheckoutButton.IsEnabled = CartLines.Count > 0 && !_checkoutInProgress;
        SaveAndPrintButton.IsEnabled = CartLines.Count > 0 && !_checkoutInProgress;
        var saleType = SaleTypeBox.SelectedItem?.ToString() ?? "Walk-in";
        var walkIn = saleType == "Walk-in";
        if (CartGrid.Columns.Count > 3)
            CartGrid.Columns[3].IsReadOnly = true;
        PaymentModeBox.IsEnabled = !walkIn;
        if (walkIn && PaymentModeBox.SelectedItem?.ToString() != "Cash")
            PaymentModeBox.SelectedItem = "Cash";
        PartialAmountBox.Visibility = PaymentModeBox.SelectedItem?.ToString() == "Partial"
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void CheckoutFields_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshTotals();
        SchedulePendingSave();
    }

    private void CheckoutFields_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshTotals();
        SchedulePendingSave();
    }

    private void CustomerBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshTotals();
        SchedulePendingSave();
    }

    private void PaymentModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshTotals();
        SchedulePendingSave();
    }

    private void SchedulePendingSave()
    {
        if (_suppressPersistence || _checkoutInProgress || !IsLoaded) return;
        _pendingSaveTimer.Stop();
        _pendingSaveTimer.Start();
    }

    private async Task PersistActiveBillAsync()
    {
        if (_suppressPersistence || _checkoutInProgress || !IsLoaded) return;
        try
        {
            if (CartLines.Count == 0)
            {
                await _pendingBills.DeleteAsync(_activeBillId);
            }
            else
            {
                var snapshot = new PendingBillSnapshot(
                    _activeBillId,
                    BillLabel(_activeBillId),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    CartLines.Select(x => new PendingBillLine(x.Barcode, x.Name, x.Price, x.Quantity,
                        x.PurchasePrice, x.StockUnit)).ToList(),
                    SelectedCustomerId,
                    SaleTypeBox.SelectedItem?.ToString() ?? "Walk-in",
                    PaymentModeBox.SelectedItem?.ToString() ?? "Cash",
                    DiscountValue,
                    IsPercentageDiscount,
                    PartialAmountBox.Text);
                await _pendingBills.SaveAsync(snapshot);
            }
            await RefreshPendingBillsAsync();
        }
        catch (Exception ex)
        {
            SearchStatusText.Text = "Pending bill save failed: " + ex.Message;
        }
    }

    private int? SelectedCustomerId
    {
        get
        {
            if (SaleTypeBox.SelectedItem?.ToString() != "Walk-in" && CustomerBox.SelectedValue is int id && id > 0) return id;
            return null;
        }
    }

    private string BillLabel(string billId) => "Bill #" +
        (billId.Length > 4 ? billId[^4..] : billId);

    private async Task RefreshPendingBillsAsync()
    {
        var selectedId = _activeBillId;
        var pending = await _pendingBills.GetAllAsync();
        _suppressPendingSelection = true;
        PendingBills.Clear();
        foreach (var bill in pending) PendingBills.Add(bill);
        PendingBillsBox.SelectedValue = selectedId;
        _suppressPendingSelection = false;
    }

    private void RestoreBill(PendingBillSnapshot bill)
    {
        _suppressPersistence = true;
        _activeBillId = bill.BillId;
        CartLines.Clear();
        foreach (var line in bill.Cart)
            CartLines.Add(new CartLine(line.Name, line.Barcode, line.SalePrice, line.Quantity,
                line.PurchasePrice, line.StockUnit, int.MaxValue));
        SaleTypeBox.SelectedValue = bill.SelectedSaleType;
        ApplyCustomerTypeFilter();
        CustomerBox.SelectedValue = bill.SelectedCustomerId ?? 0;
        PaymentModeBox.SelectedItem = bill.CustomerPaymentMode;
        DiscountModeBox.SelectedIndex = bill.IsPercentageDiscount ? 1 : 0;
        DiscountValueBox.Text = bill.OverallDiscount.ToString(CultureInfo.InvariantCulture);
        PartialAmountBox.Text = bill.ReceivedAmount;
        _suppressPersistence = false;
        _suppressPendingSelection = true;
        PendingBillsBox.SelectedValue = bill.BillId;
        _suppressPendingSelection = false;
        RefreshTotals();
        FocusScanner();
    }

    private async void PendingBillsBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressPendingSelection || PendingBillsBox.SelectedItem is not PendingBillSnapshot selected ||
            selected.BillId == _activeBillId) return;
        await PersistActiveBillAsync();
        RestoreBill(selected);
    }

    private async Task CyclePendingBillAsync(int direction)
    {
        if (_checkoutInProgress) return;
        await PersistActiveBillAsync();
        await RefreshPendingBillsAsync();
        if (PendingBills.Count == 0)
        {
            SearchStatusText.Text = "Koi pending bill mojood nahi.";
            FocusScanner();
            return;
        }

        var currentIndex = -1;
        for (var i = 0; i < PendingBills.Count; i++)
            if (PendingBills[i].BillId == _activeBillId) { currentIndex = i; break; }
        var nextIndex = currentIndex < 0
            ? (direction > 0 ? 0 : PendingBills.Count - 1)
            : (currentIndex + direction + PendingBills.Count) % PendingBills.Count;
        PendingBillsBox.SelectedIndex = nextIndex;
        if (PendingBillsBox.SelectedItem is PendingBillSnapshot selected && selected.BillId == _activeBillId)
            SearchStatusText.Text = "Yahi active pending bill hai.";
    }

    private async Task CreateNewBillAsync()
    {
        if (_checkoutInProgress) return;
        await PersistActiveBillAsync();
        _suppressPersistence = true;
        _activeBillId = Guid.NewGuid().ToString("N");
        _recalledSaleId = null;
        CartLines.Clear();
        SaleTypeBox.SelectedValue = "Walk-in";
        ApplyCustomerTypeFilter();
        CustomerBox.SelectedValue = 0;
        PaymentModeBox.SelectedItem = "Cash";
        DiscountModeBox.SelectedIndex = 0;
        DiscountValueBox.Text = "0";
        PartialAmountBox.Clear();
        _suppressPersistence = false;
        await RefreshPendingBillsAsync();
        SearchStatusText.Text = "New bill ready.";
        RefreshTotals();
        FocusScanner();
    }

    private async void NewSale_Click(object sender, RoutedEventArgs e) => await CreateNewBillAsync();

    private void CartGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (CartLines.Count == 0 || CartGrid.SelectedItem is not CartLine selected) return;

        if (e.Key is Key.Left or Key.Right)
        {
            if (Keyboard.FocusedElement is TextBox) return; // Keep caret navigation while editing a value.
            var editableColumns = CartGrid.Columns
                .Where(c => c.Header?.ToString() is "Qty (F11/F12)" or "Rate")
                .OrderBy(c => c.DisplayIndex).ToList();
            if (editableColumns.Count == 0) return;
            var current = editableColumns.FindIndex(c => c == CartGrid.CurrentCell.Column);
            var targetIndex = current < 0
                ? (e.Key == Key.Right ? editableColumns.Count - 1 : 0)
                : (current + (e.Key == Key.Right ? 1 : -1) + editableColumns.Count) % editableColumns.Count;
            CartGrid.CurrentCell = new DataGridCellInfo(selected, editableColumns[targetIndex]);
            CartGrid.BeginEdit();
            e.Handled = true;
            return;
        }

        if (e.Key is Key.Up or Key.Down)
        {
            if (Keyboard.FocusedElement is TextBox)
                CartGrid.CommitEdit(DataGridEditingUnit.Row, true);
            var index = CartLines.IndexOf(selected);
            var next = Math.Clamp(index + (e.Key == Key.Down ? 1 : -1), 0, CartLines.Count - 1);
            CartGrid.SelectedItem = CartLines[next];
            CartGrid.CurrentCell = new DataGridCellInfo(CartLines[next], CartGrid.Columns.First(c => c.Header?.ToString() == "Qty (F11/F12)"));
            CartGrid.ScrollIntoView(CartLines[next]);
            e.Handled = true;
        }
    }

    private void CartGrid_PreparingCellForEdit(object sender, DataGridPreparingCellForEditEventArgs e)
    {
        if (e.Column.Header?.ToString() == "Rate" && e.EditingElement is TextBox rateBox)
        {
            rateBox.Clear();
            rateBox.Focus();
            rateBox.CaretIndex = 0;
        }
    }

    private void CartGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit || e.Column.Header?.ToString() != "Rate" ||
            e.Row.Item is not CartLine line || e.EditingElement is not TextBox rateBox) return;
        if (string.IsNullOrWhiteSpace(rateBox.Text))
        {
            rateBox.Text = SalePricingPolicy.MinimumAllowedPrice(line.PurchasePrice).ToString("0.00", CultureInfo.InvariantCulture);
            rateBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }
    }

    private void DecreaseCartQuantity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CartLine line })
            line.Quantity = Math.Max(1, line.Quantity - 1);
        FocusScanner();
    }

    private void IncreaseCartQuantity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CartLine line })
        {
            if (line.Quantity >= line.AvailableStock)
            {
                MessageBox.Show("Available stock sirf " + line.AvailableStock + " " + line.StockUnit + " hai.",
                    "Stock limit", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            line.Quantity++;
        }
        FocusScanner();
    }

    private static MessageBoxResult ShowRecallBillChoice(Window owner, int saleId)
    {
        var dialog = new Window
        {
            Title = "Recalled bill action", Owner = owner, Width = 470, Height = 205,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White
        };
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock
        {
            Text = "Bill #" + saleId + " is recalled. Choose exactly what to do:",
            TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(0, 0, 0, 16)
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var update = new Button { Content = "Update Existing", MinWidth = 112, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(8, 6, 8, 6) };
        var saveNew = new Button { Content = "Save as New Bill", MinWidth = 112, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(8, 6, 8, 6) };
        var cancel = new Button { Content = "Cancel", MinWidth = 76, Padding = new Thickness(8, 6, 8, 6) };
        update.Click += (_, _) => { dialog.DialogResult = true; };
        saveNew.Click += (_, _) => { dialog.Tag = MessageBoxResult.No; dialog.DialogResult = true; };
        cancel.Click += (_, _) => { dialog.DialogResult = false; };
        buttons.Children.Add(update); buttons.Children.Add(saveNew); buttons.Children.Add(cancel);
        panel.Children.Add(buttons); dialog.Content = panel;
        var accepted = dialog.ShowDialog() == true;
        if (!accepted) return MessageBoxResult.Cancel;
        return dialog.Tag is MessageBoxResult choice ? choice : MessageBoxResult.Yes;
    }
    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        if (CartGrid.SelectedItem is CartLine selected) CartLines.Remove(selected);
        FocusScanner();
    }

    private void ClearBill_Click(object sender, RoutedEventArgs e)
    {
        CartLines.Clear();
        FocusScanner();
    }

    private async void PreviewDraft_Click(object sender, RoutedEventArgs e)
    {
        if (CartLines.Count == 0)
        {
            MessageBox.Show("Print/Preview ke liye pehle bill mein item add karein.",
                "Current Bill", MessageBoxButton.OK, MessageBoxImage.Information);
            FocusScanner();
            return;
        }

        if (!double.TryParse(DiscountValueBox.Text, NumberStyles.Number,
                CultureInfo.InvariantCulture, out var discountValue) ||
            !double.IsFinite(discountValue) || discountValue < 0 ||
            (IsPercentageDiscount && discountValue > 100) ||
            (!IsPercentageDiscount && discountValue > Subtotal))
        {
            MessageBox.Show("Bill discount ki value check karein.",
                "Current Bill", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var paymentMode = PaymentModeBox.SelectedItem?.ToString() ?? "Cash";
        var received = paymentMode switch
        {
            "Cash" => FinalTotal,
            "Partial" when double.TryParse(PartialAmountBox.Text, NumberStyles.Number,
                CultureInfo.InvariantCulture, out var partial) && double.IsFinite(partial) && partial >= 0 => partial,
            _ => 0d
        };
        if (paymentMode == "Partial" && (received <= 0 || received >= FinalTotal))
        {
            MessageBox.Show("Partial received amount zero se zyada aur net total se kam hona chahiye.",
                "Current Bill", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var selectedCustomer = CustomerBox.SelectedItem as CustomerLookup;
        var customerName = selectedCustomer?.Name ?? "Walk-in Customer";
        var sale = new SaleHistoryRecord(
            0,
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            customerName,
            SaleTypeBox.SelectedItem?.ToString() ?? "Walk-in",
            paymentMode,
            Subtotal,
            CalculatedDiscount,
            FinalTotal,
            received,
            Math.Max(0d, FinalTotal - received),
            _session.DisplayName,
            0,
            0,
            SelectedCustomerId,
            CustomerPhone: selectedCustomer?.Phone ?? string.Empty);
        var items = CartLines.Select((line, index) => new SaleHistoryItem(
            index + 1,
            line.Barcode,
            line.Name,
            line.Quantity,
            line.StockUnit,
            line.Price,
            line.PurchasePrice,
            line.LineTotal,
            line.PurchasePrice * line.Quantity)).ToList();

        // Keep the pending bill recoverable, but do not post or auto-print this preview.
        await PersistActiveBillAsync();
        new PrinterInvoiceWindow(sale, items, printImmediately: false) { Owner = this }.ShowDialog();
        FocusScanner();
    }


    private async void RecallBill_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _access.RequireRole(AccessRole.Admin, AccessRole.Salesman);
            // Preserve the active unsaved cart as a pending bill before replacing it with a recalled invoice.
            await PersistActiveBillAsync();
            var history = new SalesHistoryService();
            var records = await history.GetSalesForSessionAsync(_session);
            if (records.Count == 0)
            {
                MessageBox.Show("Abhi koi saved bill mojood nahi.", "Recall Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var grid = new DataGrid
            {
                ItemsSource = records,
                AutoGenerateColumns = true,
                IsReadOnly = true,
                SelectionMode = DataGridSelectionMode.Single,
                SelectionUnit = DataGridSelectionUnit.FullRow,
                Margin = new Thickness(10)
            };
            var dialog = new Window
            {
                Title = "Recall / Recent Bills",
                Width = 1050,
                Height = 620,
                MinWidth = 760,
                MinHeight = 420,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = Brushes.White
            };
            var panel = new DockPanel();
            var select = new Button { Content = "Recall Selected Bill", Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Right };
            select.Click += (_, _) =>
            {
                if (grid.SelectedItem is SaleHistoryRecord) dialog.DialogResult = true;
                else MessageBox.Show("Pehle bill select karein.", "Recall Bill", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            DockPanel.SetDock(select, Dock.Bottom);
            panel.Children.Add(select);
            panel.Children.Add(grid);
            dialog.Content = panel;
            if (dialog.ShowDialog() != true || grid.SelectedItem is not SaleHistoryRecord selected) return;

            var items = await history.GetSaleItemsAsync(selected.SaleId);
            if (items.Count == 0) throw new InvalidOperationException("Selected bill mein items nahi milay.");
            _activeBillId = Guid.NewGuid().ToString("N");
            _suppressPersistence = true;
            CartLines.Clear();
            foreach (var item in items)
                CartLines.Add(new CartLine(item.ProductName, item.Barcode, item.SalePrice, item.Quantity,
                    item.PurchasePrice, item.StockUnit, int.MaxValue));
            SaleTypeBox.SelectedValue = selected.CustomerType;
            ApplyCustomerTypeFilter();
            CustomerBox.SelectedValue = selected.CustomerId ?? 0;
            PaymentModeBox.SelectedItem = selected.PaymentType == "Khata" ? "Credit" :
                selected.PaymentType == "Partial" ? "Partial" : "Cash";
            PartialAmountBox.Text = selected.Received.ToString(CultureInfo.InvariantCulture);
            DiscountModeBox.SelectedItem = "Rupe";
            DiscountValueBox.Text = selected.Discount.ToString(CultureInfo.InvariantCulture);
            _recalledSaleId = selected.SaleId;
            _suppressPersistence = false;
            RefreshTotals();
            SearchStatusText.Text = $"Bill #{selected.SaleId} recalled. Checkout par Update Existing ya Save as New choose karein.";
            FocusScanner();
        }
        catch (Exception ex)
        {
            _suppressPersistence = false;
            MessageBox.Show(ex.Message, "Recall Bill", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void Checkout_Click(object sender, RoutedEventArgs e) =>
        await CompleteSaleAsync(printAfterSave: false);

    private async void SaveAndPrint_Click(object sender, RoutedEventArgs e) =>
        await CompleteSaleAsync(printAfterSave: true);

    private async Task CompleteSaleAsync(bool printAfterSave)
    {
        try { _access.RequireRole(AccessRole.Admin, AccessRole.Salesman); }
        catch (UnauthorizedAccessException ex)
        {
            MessageBox.Show(ex.Message, "Login required", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_checkoutInProgress || CartLines.Count == 0) return;

        SalePostingResult? postedResult = null;
        try
        {
            var subtotal = Subtotal;
            if (!double.TryParse(DiscountValueBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var discountValue) ||
                !double.IsFinite(discountValue) || discountValue < 0 ||
                (IsPercentageDiscount && discountValue > 100) ||
                (!IsPercentageDiscount && discountValue > subtotal))
                throw new InvalidOperationException(IsPercentageDiscount
                    ? "Discount 0 se 100 percent ke darmiyan hona chahiye."
                    : "Discount subtotal se zyada nahi ho sakta.");

            double? partial = null;
            if (PaymentModeBox.SelectedItem?.ToString() == "Partial")
            {
                if (!double.TryParse(PartialAmountBox.Text, NumberStyles.Number,
                        CultureInfo.InvariantCulture, out var parsed) ||
                    !double.IsFinite(parsed) || parsed <= 0 || parsed >= FinalTotal)
                    throw new InvalidOperationException(
                        "Partial received amount zero se zyada aur net total se kam hona chahiye.");
                partial = parsed;
            }

            _checkoutInProgress = true;
            MotionBehaviors.SetIsProgressActive(SaveAndPrintButton, true);
            MotionBehaviors.SetIsProgressActive(CheckoutButton, true);
            RefreshTotals();
            var request = new SaleCheckoutRequest(
                CartLines.Select(x => new SaleLineInput(x.Barcode, x.Quantity, x.Price)).ToList(),
                SelectedCustomerId,
                PaymentModeBox.SelectedItem?.ToString() ?? "Cash",
                partial,
                discountValue,
                IsPercentageDiscount,
                SaleTypeBox.SelectedItem?.ToString() ?? "Walk-in",
                _session.DisplayName,
                _session.UserId);

            SalePostingResult result;
            if (_recalledSaleId is not null)
            {
                var choice = ShowRecallBillChoice(this, _recalledSaleId.Value);
                if (choice == MessageBoxResult.Cancel) return;
                result = choice == MessageBoxResult.Yes
                    ? await _sales.UpdateSaleFromRecallAsync(_recalledSaleId.Value, request)
                    : await _sales.CompleteSaleAsync(request);
            }
            else
            {
                result = await _sales.CompleteSaleAsync(request);
            }

            // From this point the sale is committed. A later printer or draft-cleanup
            // error must never make the cashier believe checkout failed and retry it.
            postedResult = result;
            var completedBillId = _activeBillId;
            _suppressPersistence = true;
            try
            {
                CartLines.Clear();
                _recalledSaleId = null;
                _activeBillId = Guid.NewGuid().ToString("N");
                SaleTypeBox.SelectedValue = "Walk-in";
                ApplyCustomerTypeFilter();
                CustomerBox.SelectedValue = 0;
                PaymentModeBox.SelectedItem = "Cash";
                DiscountModeBox.SelectedIndex = 0;
                DiscountValueBox.Text = "0";
                PartialAmountBox.Clear();
            }
            finally
            {
                _suppressPersistence = false;
            }

            var postSaveWarning = string.Empty;
            try { await _pendingBills.DeleteAsync(completedBillId); }
            catch (Exception ex) { postSaveWarning = "Pending draft cleanup warning: " + ex.Message; }

            try { await RefreshPendingBillsAsync(); }
            catch (Exception ex)
            {
                postSaveWarning = string.IsNullOrWhiteSpace(postSaveWarning)
                    ? "Pending bills could not refresh: " + ex.Message
                    : postSaveWarning + "\nPending bills could not refresh: " + ex.Message;
            }

            var printStatus = string.Empty;
            if (printAfterSave)
            {
                try
                {
                    var sentToPreferredPrinter = await PrintSavedSaleAsync(result.SaleId);
                    printStatus = sentToPreferredPrinter
                        ? "\nReceipt data sent to the saved preferred printer."
                        : "\nPrinter window opened. Select/confirm a printer and print the saved invoice there.";
                }
                catch (Exception printError)
                {
                    printStatus = "\nSale save ho gayi, lekin printing nahi ho saki: " +
                                  printError.Message +
                                  "\nSaved invoice ko Sales History se dobara print kar sakte hain.";
                }
            }

            SearchStatusText.Text = $"Sale #{result.SaleId} saved successfully.";
            var message = $"Sale #{result.SaleId} successfully saved.\nNet total: Rs. {result.FinalAmount:N2}\nReceived: Rs. {result.ReceivedAmount:N2}\nBalance: Rs. {result.BalanceDue:N2}";
            if (!string.IsNullOrWhiteSpace(postSaveWarning)) message += "\n" + postSaveWarning;
            message += printStatus;
            MessageBox.Show(message, "Khan Baba POS", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            if (postedResult is null)
            {
                MessageBox.Show(ex.Message, "Sale could not be completed",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                SearchStatusText.Text = $"Sale #{postedResult.SaleId} saved; post-save action needs attention.";
                MessageBox.Show(
                    $"Sale #{postedResult.SaleId} pehle hi save ho chuki hai. Dobara Save na karein.\n\n{ex.Message}\n\nSales History se invoice verify karein.",
                    "Sale saved — follow-up required", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        finally
        {
            MotionBehaviors.SetIsProgressActive(SaveAndPrintButton, false);
            MotionBehaviors.SetIsProgressActive(CheckoutButton, false);
            _checkoutInProgress = false;
            RefreshTotals();
            FocusScanner();
        }
    }


    internal static IReadOnlyList<SaleTypeOption> SaleTypeOptions { get; } =
    [
        new SaleTypeOption("Walk-in", "Walk-in / Retail"),
        new SaleTypeOption("Khata", "Khata Customer"),
        new SaleTypeOption("Wholesale", "Wholesale Customer")
    ];
    internal static bool IsEscPosThermalPrinter(string? printerName) =>
        !string.IsNullOrWhiteSpace(printerName) &&
        (printerName.Contains("BC-86AC", StringComparison.OrdinalIgnoreCase) ||
         printerName.Contains("BC86-AC", StringComparison.OrdinalIgnoreCase));
    private async Task<bool> PrintSavedSaleAsync(int saleId)
    {
        var history = new SalesHistoryService();
        var savedSale = (await history.GetSalesAsync(saleId.ToString(CultureInfo.InvariantCulture)))
            .FirstOrDefault(x => x.SaleId == saleId)
            ?? throw new InvalidOperationException($"Saved invoice #{saleId} could not be loaded.");
        var items = await history.GetSaleItemsAsync(saleId);
        if (items.Count == 0)
            throw new InvalidOperationException($"Saved invoice #{saleId} has no printable items.");

        var printerService = new PrinterSettingsService();
        var preferences = await printerService.LoadAsync();
        if (IsEscPosThermalPrinter(preferences.PreferredPrinter))
        {
            var queues = await printerService.GetInstalledAsync();
            var queue = queues.FirstOrDefault(x => string.Equals(x.Name, preferences.PreferredPrinter, StringComparison.OrdinalIgnoreCase));
            if (queue is null) throw new InvalidOperationException("Preferred thermal printer '" + preferences.PreferredPrinter + "' is not installed.");
            if (!queue.IsAvailable) throw new InvalidOperationException("Preferred thermal printer is unavailable: " + queue.Status + ".");
            var receiptText = EscPosReceiptBuilder.BuildText(savedSale, items, preferences);
            await printerService.PrintRawAsync(queue.Name, EscPosReceiptBuilder.BuildBytes(receiptText, preferences));
            return true;
        }

        // Standard Windows-driver queues continue through the interactive print dialog.
        new PrinterInvoiceWindow(savedSale, items, printImmediately: true)
            { Owner = this }.ShowDialog();
        return false;
    }
    private void Khata_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var khata = new KhataWindow { Owner = this };
        khata.ShowDialog();
        FocusScanner();
    }

    private void SalesHistory_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var history = new SalesHistoryWindow { Owner = this };
        history.ShowDialog();
        FocusScanner();
    }

    private void Inventory_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var inventory = new InventoryWindow { Owner = this };
        inventory.ShowDialog();
        FocusScanner();
    }

    private void Reports_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var reports = new SalesReportsWindow { Owner = this };
        reports.ShowDialog();
        FocusScanner();
    }

    private void Expenses_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var expenses = new ExpensesWindow { Owner = this };
        expenses.ShowDialog();
        FocusScanner();
    }

    private void Reminders_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var reminders = new RemindersWindow { Owner = this };
        reminders.ShowDialog();
        FocusScanner();
    }

    private void Purchases_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var purchases = new PurchasesWindow { Owner = this };
        purchases.ShowDialog();
        FocusScanner();
    }

    private void ProfitLoss_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var report = new ProfitLossWindow { Owner = this };
        report.ShowDialog();
        FocusScanner();
    }

    private void Parties_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var parties = new PartiesWindow { Owner = this };
        parties.ShowDialog();
        FocusScanner();
    }

    private async Task FlushActiveBillBeforeRestoreAsync()
    {
        if (CartLines.Count == 0)
        {
            await _pendingBills.DeleteAsync(_activeBillId);
            return;
        }

        var snapshot = new PendingBillSnapshot(
            _activeBillId,
            BillLabel(_activeBillId),
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            CartLines.Select(x => new PendingBillLine(x.Barcode, x.Name, x.Price, x.Quantity,
                x.PurchasePrice, x.StockUnit)).ToList(),
            SelectedCustomerId,
            SaleTypeBox.SelectedItem?.ToString() ?? "Walk-in",
            PaymentModeBox.SelectedItem?.ToString() ?? "Cash",
            DiscountValue,
            IsPercentageDiscount,
            PartialAmountBox.Text);
        await _pendingBills.SaveAsync(snapshot);
    }

    private async void BackupRestore_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        try
        {
            await FlushActiveBillBeforeRestoreAsync();
            var window = new BackupRestoreWindow { Owner = this };
            window.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Backup & Restore", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        FocusScanner();
    }

    private async void Logout_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Logout karna hai? Current bill save kar diya jayega.", "Logout", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { await FlushActiveBillBeforeRestoreAsync(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Logout", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _access.Logout();
        var login = new LoginWindow(_access);
        if (login.ShowDialog() == true && login.Session is not null)
        {
            var next = new MainWindow(_access, login.Session);
            Application.Current.MainWindow = next;
            next.Show();
        }
        else Application.Current.Shutdown();
        Close();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        var updater = new NativeUpdateService();
        try
        {
            var installed = NativeUpdateService.GetInstalledVersion();
            var latest = await updater.GetLatestVersionAsync();
            if (latest <= installed)
            {
                UpdateStatusText.Text = $"Windows version: installed {installed} • latest {latest} (up to date)";
                MessageBox.Show($"Apka POS latest stable release par hai.\nInstalled version: {installed}\nLatest version: {latest}",
                    "Software Update", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var update = await updater.CheckForUpdateAsync()
                ?? throw new InvalidDataException("Latest release update details could not be loaded.");
            var message = $"Installed version: {installed}\nLatest version: {latest}\n\n{update.ReleaseNotes}";
            UpdateStatusText.Text = $"Update available: installed {installed} • latest {latest}";
            if (!updater.CanInstallSignedUpdates)
            {
                MessageBox.Show(message + "\n\nDownload/install filhal disabled hai jab tak production code-signing certificate aur trusted thumbprint configure nahi hota.",
                    "Update available — signing setup required", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(message + "\n\nVerified update download karna hai?", "Software Update",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            var progress = new Progress<NativeUpdateProgress>(value =>
            {
                UpdateStatusText.Text = $"Verified installer download: {value.Percentage:0}%";
            });
            UpdateButton.IsEnabled = false;
            try
            {
                var path = await updater.DownloadVerifiedInstallerAsync(update, progress);
                UpdateStatusText.Text = $"Update downloaded: {path}";
                var choice = MessageBox.Show(
                    $"Verified update download ho gaya.\n\nExact file location:\n{path}\n\nYes = Install now\nNo = Install later (file saved rahegi)",
                    "Update downloaded",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Information);
                if (choice == MessageBoxResult.Yes)
                {
                    updater.LaunchDownloadedInstaller(path);
                    Application.Current.Shutdown();
                }
                else if (choice == MessageBoxResult.No)
                {
                    MessageBox.Show($"Installer baad mein is location se chala sakte hain:\n{path}",
                        "Update saved for later", MessageBoxButton.OK, MessageBoxImage.Information);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        NativeUpdateService.GetUpdateDirectory()) { UseShellExecute = true });
                }
            }
            finally { UpdateButton.IsEnabled = true; }
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "Update check/download failed: " + ex.Message;
            MessageBox.Show(ex.Message, "Software Update", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void DriveSync_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        new DriveSyncWindow(_driveSync, _access) { Owner = this }.ShowDialog();
        FocusScanner();
    }

    private void Staff_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdminAccess()) return;
        new StaffManagementWindow(_access) { Owner = this }.ShowDialog();
        FocusScanner();
    }

    private bool EnsureAdminAccess()
    {
        try { _access.RequireAdmin(); return true; }
        catch (UnauthorizedAccessException ex)
        {
            MessageBox.Show(ex.Message, "Access denied", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void PrinterSettings_Click(object sender, RoutedEventArgs e)
    {
        // Printer selection and receipt preferences are also available before the first sale.
        new PrinterInvoiceWindow { Owner = this }.ShowDialog();
        _ = LoadPrinterStatusAsync();
        FocusScanner();
    }
}

public sealed class CartLine : INotifyPropertyChanged
{
    private int _quantity;
    public string Name { get; }
    public string Barcode { get; }
    private double _price;
    public double Price
    {
        get => _price;
        set
        {
            if (!double.IsFinite(value)) return;
            _price = SalePricingPolicy.EnforcePurchaseCostFloor(value, PurchasePrice);
            OnPropertyChanged();
            OnPropertyChanged(nameof(LineTotal));
        }
    }
    public double PurchasePrice { get; }
    public string StockUnit { get; }
    public int AvailableStock { get; }
    public int Quantity
    {
        get => _quantity;
        set
        {
            _quantity = Math.Clamp(value, 1, Math.Max(1, AvailableStock));
            OnPropertyChanged();
            OnPropertyChanged(nameof(LineTotal));
        }
    }
    public double LineTotal => Price * Quantity;

    public CartLine(string name, string barcode, double price, int quantity,
        double purchasePrice, string stockUnit, int availableStock)
    {
        Name = name;
        Barcode = barcode;
        _price = SalePricingPolicy.EnforcePurchaseCostFloor(price, purchasePrice);
        PurchasePrice = purchasePrice;
        StockUnit = stockUnit;
        AvailableStock = availableStock;
        _quantity = Math.Clamp(quantity, 1, Math.Max(1, availableStock));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}


internal sealed record SaleTypeOption(string Value, string Label)
{
    public override string ToString() => Value;
}
