using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;
using KhanBabaPos.Wpf.Services;

namespace KhanBabaPos.Wpf;

/// <summary>
/// Customer-linked bill composer launched from the customer's own Khata ledger.
/// Uses the same SalePostingService transaction as the cashier New Sale screen.
/// </summary>
public sealed class CustomerBillEntryWindow : Window
{
    private readonly KhataCustomer _customer;
    private readonly AccessSession _session;
    private readonly ProductLookupService _products = new();
    private readonly SalePostingService _posting;
    private readonly TextBox _search = new();
    private readonly ListBox _matches = new();
    private readonly TextBox _quantity = new() { Text = "1" };
    private readonly TextBox _rate = new();
    private readonly ComboBox _payment = new();
    private readonly TextBox _partial = new();
    private readonly ObservableCollection<CustomerBillLine> _cart = [];
    private readonly ListBox _cartList = new();
    private readonly TextBlock _total = new();
    private bool _busy;

    public CustomerBillEntryWindow(KhataCustomer customer, AccessService access, AccessSession session)
    {
        _customer = customer ?? throw new ArgumentNullException(nameof(customer));
        ArgumentNullException.ThrowIfNull(access);
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _posting = new SalePostingService(access);
        Title = $"Add Items to Khata | {customer.Name}";
        Width = 900; Height = 700; MinWidth = 760; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = System.Windows.Media.Brushes.WhiteSmoke;
        Content = BuildLayout();
        Loaded += async (_, _) =>
        {
            try { await _products.VerifyDatabaseAsync(); await SearchAsync(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Inventory unavailable", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        _search.TextChanged += async (_, _) => await SearchAsync();
        _matches.SelectionChanged += (_, _) => SelectProduct();
        _cart.CollectionChanged += (_, _) => RefreshCart();
    }

    private UIElement BuildLayout()
    {
        var root = new DockPanel { Margin = new Thickness(18) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(new TextBlock { Text = $"Customer: {_customer.Name}", FontSize = 23, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock { Text = $"Phone: {_customer.Phone}   |   Customer type: {_customer.CustomerType}   |   Current balance: Rs. {_customer.Balance:N2}", Margin = new Thickness(0, 5, 0, 0) });
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);

        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var paymentRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        paymentRow.Children.Add(new TextBlock { Text = "Payment", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        foreach (var mode in new[] { "Credit", "Cash", "Partial" }) _payment.Items.Add(mode);
        _payment.SelectedItem = "Credit"; _payment.Width = 130; _payment.Height = 34; paymentRow.Children.Add(_payment);
        paymentRow.Children.Add(new TextBlock { Text = "Partial received (Rs.)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        _partial.Width = 130; _partial.Height = 34; _partial.Padding = new Thickness(6); paymentRow.Children.Add(_partial);
        footer.Children.Add(paymentRow);
        var actionRow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => Close(); actionRow.Children.Add(cancel);
        var save = new Button { Content = "Save Bill to Khata", Padding = new Thickness(14, 8, 14, 8), FontWeight = FontWeights.Bold };
        save.Click += async (_, _) => await PostBillAsync(); actionRow.Children.Add(save);
        footer.Children.Add(actionRow);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new DockPanel { Margin = new Thickness(0, 0, 8, 0) };
        _search.Height = 36; _search.Padding = new Thickness(8); _search.ToolTip = "Search item name or scan exact barcode; stock and retail/wholesale rates are shown";
        DockPanel.SetDock(_search, Dock.Top); left.Children.Add(_search);
        var addNewProduct = new Button { Content = "Add New Inventory Item", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        addNewProduct.Click += async (_, _) => { try { new InventoryWindow { Owner = this }.ShowDialog(); await SearchAsync(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Inventory", MessageBoxButton.OK, MessageBoxImage.Warning); } };
        DockPanel.SetDock(addNewProduct, Dock.Top); left.Children.Add(addNewProduct);
        _matches.Margin = new Thickness(0, 8, 0, 0);
        var template = new DataTemplate();
        var itemPanel = new FrameworkElementFactory(typeof(StackPanel));
        itemPanel.SetValue(StackPanel.MarginProperty, new Thickness(4));
        var productName = new FrameworkElementFactory(typeof(TextBlock));
        productName.SetBinding(TextBlock.TextProperty, new Binding(nameof(ProductLookup.Name)));
        productName.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        itemPanel.AppendChild(productName);
        var details = new FrameworkElementFactory(typeof(TextBlock));
        details.SetValue(TextBlock.FontSizeProperty, 11d);
        var detailsBinding = new MultiBinding { StringFormat = "Barcode: {0}  •  Stock: {1} {2}  •  Retail Rs. {3:N2}  •  Wholesale Rs. {4:N2}" };
        detailsBinding.Bindings.Add(new Binding(nameof(ProductLookup.Barcode)));
        detailsBinding.Bindings.Add(new Binding(nameof(ProductLookup.Quantity)));
        detailsBinding.Bindings.Add(new Binding(nameof(ProductLookup.StockUnit)));
        detailsBinding.Bindings.Add(new Binding(nameof(ProductLookup.Price)));
        detailsBinding.Bindings.Add(new Binding(nameof(ProductLookup.WholesalePrice)));
        details.SetBinding(TextBlock.TextProperty, detailsBinding);
        itemPanel.AppendChild(details);
        template.VisualTree = itemPanel;
        _matches.ItemTemplate = template;
        left.Children.Add(_matches); Grid.SetColumn(left, 0); body.Children.Add(left);

        var right = new DockPanel { Margin = new Thickness(8, 0, 0, 0) };
        var controls = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        controls.Children.Add(new TextBlock { Text = "Selected item / available stock", FontWeight = FontWeights.SemiBold });
        var fields = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        fields.Children.Add(new TextBlock { Text = "Qty", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        _quantity.Width = 70; _quantity.Height = 32; _quantity.Padding = new Thickness(5); fields.Children.Add(_quantity);
        fields.Children.Add(new TextBlock { Text = "Rate Rs.", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) });
        _rate.Width = 100; _rate.Height = 32; _rate.Padding = new Thickness(5); fields.Children.Add(_rate);
        var add = new Button { Content = "Add Item", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(10, 0, 0, 0) };
        add.Click += (_, _) => AddSelectedItem(); fields.Children.Add(add);
        controls.Children.Add(fields); DockPanel.SetDock(controls, Dock.Top); right.Children.Add(controls);
        _cartList.Margin = new Thickness(0, 4, 0, 0); _cartList.ItemsSource = _cart; right.Children.Add(_cartList);
        var cartActions = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var remove = new Button { Content = "Remove selected item", Padding = new Thickness(10, 6, 10, 6), HorizontalAlignment = HorizontalAlignment.Left };
        remove.Click += (_, _) => { if (_cartList.SelectedItem is CustomerBillLine line) _cart.Remove(line); };
        cartActions.Children.Add(remove);
        _total.FontSize = 18; _total.FontWeight = FontWeights.Bold; _total.Margin = new Thickness(0, 8, 0, 0); cartActions.Children.Add(_total);
        DockPanel.SetDock(cartActions, Dock.Bottom); right.Children.Add(cartActions);
        Grid.SetColumn(right, 1); body.Children.Add(right);
        root.Children.Add(body);
        return root;
    }

    private async Task SearchAsync()
    {
        if (!IsLoaded) return;
        try
        {
            var results = await _products.SearchAsync(_search.Text.Trim());
            _matches.ItemsSource = results;
            if (results.Count > 0 && _matches.SelectedIndex < 0) _matches.SelectedIndex = 0;
        }
        catch (Exception ex) { _total.Text = "Search failed: " + ex.Message; }
    }

    private void SelectProduct()
    {
        if (_matches.SelectedItem is not ProductLookup product) return;
        var defaultRate = SalePricingPolicy.DefaultPrice(_customer.CustomerType, product.Price, product.WholesalePrice, product.PurchasePrice);
        _rate.Text = defaultRate.ToString("0.00", CultureInfo.InvariantCulture);
        _quantity.Text = "1";
    }

    private void AddSelectedItem()
    {
        if (_matches.SelectedItem is not ProductLookup product) { MessageBox.Show(this, "Pehle inventory item select karein."); return; }
        if (!int.TryParse(_quantity.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var qty) || qty <= 0)
        { MessageBox.Show(this, "Quantity zero se zyada honi chahiye."); return; }
        if (!double.TryParse(_rate.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var rate) || !double.IsFinite(rate) || rate < 0)
        { MessageBox.Show(this, "Valid sale rate enter karein."); return; }
        rate = SalePricingPolicy.EnforcePurchaseCostFloor(rate, product.PurchasePrice);
        var already = _cart.Where(x => x.Product.Barcode == product.Barcode).Sum(x => x.Quantity);
        if (already + qty > product.Quantity)
        { MessageBox.Show(this, $"Available stock: {product.Quantity} {product.StockUnit}."); return; }
        var existing = _cart.FirstOrDefault(x => x.Product.Barcode == product.Barcode && Math.Abs(x.SalePrice - rate) < 0.000001);
        if (existing is not null) existing.Quantity += qty;
        else _cart.Add(new CustomerBillLine(product, qty, rate));
        RefreshCart();
    }

    private void RefreshCart()
    {
        _cartList.Items.Refresh();
        _total.Text = $"Bill Total: Rs. {_cart.Sum(x => x.Quantity * x.SalePrice):N2}";
    }

    private async Task PostBillAsync()
    {
        if (_busy || _cart.Count == 0) { if (_cart.Count == 0) MessageBox.Show(this, "Bill mein item add karein."); return; }
        var mode = _payment.SelectedItem?.ToString() ?? "Credit";
        double? partial = null;
        if (mode == "Partial")
        {
            if (!double.TryParse(_partial.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var received) ||
                !double.IsFinite(received) || received <= 0 || received >= _cart.Sum(x => x.Quantity * x.SalePrice))
            { MessageBox.Show(this, "Partial received amount zero se zyada aur bill total se kam hona chahiye."); return; }
            partial = received;
        }
        try
        {
            _busy = true;
            var request = new SaleCheckoutRequest(
                _cart.Select(x => new SaleLineInput(x.Product.Barcode, x.Quantity, x.SalePrice)).ToList(),
                _customer.Id, mode, partial, 0, false, _customer.CustomerType,
                _session.DisplayName, _session.UserId);
            var result = await _posting.CompleteSaleAsync(request);
            MessageBox.Show(this, $"Bill #{result.SaleId} customer Khata mein save ho gaya.\nNet: Rs. {result.FinalAmount:N2}\nBalance due: Rs. {result.BalanceDue:N2}",
                "Khata Bill Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Bill could not be saved", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { _busy = false; }
    }

    private sealed class CustomerBillLine(ProductLookup product, int quantity, double salePrice)
    {
        public ProductLookup Product { get; } = product;
        public int Quantity { get; set; } = quantity;
        public double SalePrice { get; } = salePrice;
        public override string ToString() => $"{Product.Name}  •  {Quantity} {Product.StockUnit} × Rs. {SalePrice:N2} = Rs. {Quantity * SalePrice:N2}  |  Stock: {Product.Quantity}";
    }
}
