using System.Globalization;
using Npgsql;

namespace MarketDesk;

internal sealed class MainWindow : Form
{
    private static readonly Color Ink = Color.FromArgb(25, 34, 56);
    private static readonly Color Muted = Color.FromArgb(85, 99, 124);
    private static readonly Color Canvas = Color.FromArgb(239, 243, 251);
    private static readonly Color Indigo = Color.FromArgb(82, 65, 210);
    private static readonly Color Navy = Color.FromArgb(21, 27, 54);
    private static readonly Color Green = Color.FromArgb(12, 119, 93);
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly Market market;
    private readonly Panel body = new() { Dock = DockStyle.Fill, Padding = new(26, 18, 26, 22), BackColor = Canvas };
    private readonly Label title = new() { AutoSize = true, ForeColor = Ink, Font = new("Segoe UI", 23, FontStyle.Bold) };
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 34, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted };
    private readonly Dictionary<int, CartLine> cart = [];
    private List<Product> products = [];

    public MainWindow(Market market)
    {
        this.market = market;
        Text = "MarketDesk";
        Font = new("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Canvas;
        MinimumSize = new(980, 680);
        Size = new(1220, 800);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        layout.ColumnStyles.Add(new(SizeType.Absolute, 205));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        var sidebar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Navy, Padding = new(15, 24, 15, 10)
        };
        sidebar.Controls.Add(new Label
        {
            Text = "MarketDesk", ForeColor = Color.White, Width = 175, Height = 61,
            Font = new("Segoe UI", 19, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter
        });
        var nav = new List<Button>();
        void Navigation(string label, Action open)
        {
            var button = Button(label, () => { }, Color.FromArgb(39, 47, 80), Color.White);
            button.Size = new(168, 49);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Padding = new(12, 0, 0, 0);
            button.Click += (_, _) => Run(() =>
            {
                open();
                foreach (var item in nav) item.BackColor = item == button ? Indigo : Color.FromArgb(39, 47, 80);
            });
            nav.Add(button);
            sidebar.Controls.Add(button);
        }
        Navigation("▣   Satış", ShowSales);
        Navigation("▤   Ürünler ve Stok", ShowInventory);
        Navigation("▥   Raporlar", ShowReports);
        var main = new Panel { Dock = DockStyle.Fill, Padding = new(24, 8, 24, 8) };
        var header = new Panel { Dock = DockStyle.Top, Height = 77, Padding = new(25, 15, 0, 0) };
        title.Dock = DockStyle.Left;
        header.Controls.Add(title);
        main.Controls.Add(body);
        main.Controls.Add(header);
        main.Controls.Add(status);
        layout.Controls.Add(sidebar, 0, 0);
        layout.Controls.Add(main, 1, 0);
        Controls.Add(layout);
        nav[0].PerformClick();
        Shown += (_, _) => { if (body.Controls.Count == 0) nav[0].PerformClick(); };
    }

    private static string Money(decimal value) => $"{value.ToString("N2", Turkish)} ₺";
    private static DateTime InTurkey(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time"));

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NpgsqlException or OverflowException)
        {
            string message = error is NpgsqlException ? "Veritabanı işlemi tamamlanamadı. Bağlantıyı kontrol edin." : error.Message;
            MessageBox.Show(this, message, "MarketDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Screen(string heading)
    {
        title.Text = heading;
        status.Text = "";
        foreach (Control control in body.Controls.Cast<Control>().ToArray()) control.Dispose();
    }

    private Button Button(string caption, Action click, Color? background = null, Color? foreground = null)
    {
        var button = new Button
        {
            Text = caption, AutoSize = true, Height = 38, MinimumSize = new(92, 38), Cursor = Cursors.Hand,
            Padding = new(9, 1, 9, 1), Margin = new(3, 3, 6, 6), FlatStyle = FlatStyle.Flat,
            BackColor = background ?? Color.FromArgb(228, 232, 250), ForeColor = foreground ?? Ink,
            Font = new("Segoe UI", 10, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => Run(click);
        return button;
    }

    private static FlowLayoutPanel Toolbar(int height = 50) =>
        new() { Dock = DockStyle.Top, Height = height, WrapContents = false, BackColor = Color.White };

    private static Panel Card() => new() { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new(15) };

    private static Label LabelFor(string caption, float size = 11, bool bold = false) => new()
    {
        Text = caption, AutoSize = true, ForeColor = Ink,
        Font = new("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
    };

    private static DataGridView Grid(params (string Header, float Weight)[] columns)
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BorderStyle = BorderStyle.None,
            BackgroundColor = Color.White, GridColor = Canvas, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            EnableHeadersVisualStyles = false, ColumnHeadersHeight = 38
        };
        grid.RowTemplate.Height = 37;
        grid.DefaultCellStyle.ForeColor = Ink;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 215, 255);
        grid.DefaultCellStyle.SelectionForeColor = Ink;
        grid.DefaultCellStyle.Padding = new(5, 0, 5, 0);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 249, 254);
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(229, 234, 249);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        grid.ColumnHeadersDefaultCellStyle.Font = new("Segoe UI", 10, FontStyle.Bold);
        foreach (var column in columns)
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = column.Header, FillWeight = column.Weight, SortMode = DataGridViewColumnSortMode.NotSortable
            });
        return grid;
    }

    private static T? Selected<T>(DataGridView grid) where T : class => grid.CurrentRow?.Tag as T;

    private void FillProducts(DataGridView grid, string filter)
    {
        int? previous = Selected<Product>(grid)?.Id;
        grid.Rows.Clear();
        foreach (var product in products.Where(product =>
                     Turkish.CompareInfo.IndexOf(product.Name, filter, CompareOptions.IgnoreCase) >= 0 ||
                     product.Barcode.Contains(filter, StringComparison.OrdinalIgnoreCase)))
        {
            var row = grid.Rows[grid.Rows.Add(product.Name, product.Barcode, Money(product.Price), product.Stock)];
            row.Tag = product;
            if (product.Stock == 0) row.Cells[3].Style.ForeColor = Color.Maroon;
            if (product.Id == previous) grid.CurrentCell = row.Cells[0];
        }
    }

    private static TextBox SearchBox() => new()
    {
        Width = 240, PlaceholderText = "Ürün adı veya barkod", Margin = new(3, 8, 8, 4)
    };

    private void ShowSales()
    {
        products = market.Products();
        Screen("Satış");
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new(SizeType.Percent, 54));
        split.ColumnStyles.Add(new(SizeType.Percent, 46));
        var catalog = Card();
        var basket = Card();
        var items = Grid(("Ürün", 150), ("Barkod", 95), ("Fiyat", 90), ("Stok", 54));
        var lines = Grid(("Sepetteki ürün", 135), ("Adet", 55), ("Tutar", 90));
        var search = SearchBox();
        search.Width = 200;
        var top = Toolbar();
        var actions = Toolbar();
        var checkout = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 52, BackColor = Color.FromArgb(239, 237, 255), Padding = new(5, 3, 0, 0)
        };
        var total = LabelFor("", 21, true);
        total.Dock = DockStyle.Bottom;
        total.Height = 55;
        total.AutoSize = false;
        total.TextAlign = ContentAlignment.MiddleLeft;
        total.ForeColor = Indigo;

        void RefreshCart()
        {
            int? selected = Selected<CartLine>(lines)?.Product.Id;
            lines.Rows.Clear();
            foreach (var line in cart.Values)
            {
                var row = lines.Rows[lines.Rows.Add(line.Product.Name, line.Quantity, Money(line.Product.Price * line.Quantity))];
                row.Tag = line;
                if (line.Product.Id == selected) lines.CurrentCell = row.Cells[0];
            }
            total.Text = $"Toplam  {Money(cart.Values.Sum(line => line.Product.Price * line.Quantity))}";
        }
        void Add(Product? product)
        {
            if (product is null) return;
            int quantity = cart.GetValueOrDefault(product.Id)?.Quantity ?? 0;
            if (quantity >= product.Stock) throw new InvalidOperationException($"{product.Name} için yeterli stok yok.");
            cart[product.Id] = new(cart.GetValueOrDefault(product.Id)?.Product ?? product, quantity + 1);
            RefreshCart();
        }
        void Change(bool remove)
        {
            if (Selected<CartLine>(lines) is not { } line) return;
            if (remove || line.Quantity == 1) cart.Remove(line.Product.Id);
            else cart[line.Product.Id] = line with { Quantity = line.Quantity - 1 };
            RefreshCart();
        }
        void Pay(string payment)
        {
            if (cart.Count == 0) throw new InvalidOperationException("Sepete ürün ekleyin.");
            string prompt = payment == "Nakit" ? "Nakit tahsil edildi mi?" : "Harici POS cihazında kart ödemesi onaylandı mı?";
            if (MessageBox.Show(this, $"{total.Text}\n\n{prompt}", payment, MessageBoxButtons.YesNo,
                                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            decimal amount = cart.Values.Sum(line => line.Product.Price * line.Quantity);
            long id = market.Sell(cart.Values, payment);
            cart.Clear();
            RefreshCart();
            status.Text = $"Satış #{id} kaydedildi • {payment} • {Money(amount)}";
            products = market.Products();
            FillProducts(items, search.Text.Trim());
            search.Focus();
        }

        top.Controls.Add(search);
        top.Controls.Add(Button("Sepete ekle", () => Add(Selected<Product>(items)), Indigo, Color.White));
        actions.Controls.Add(Button("+ Adet", () =>
        {
            if (Selected<CartLine>(lines) is { } line) Add(products.FirstOrDefault(p => p.Id == line.Product.Id));
        }));
        actions.Controls.Add(Button("− Adet", () => Change(false)));
        actions.Controls.Add(Button("Çıkar", () => Change(true)));
        checkout.Controls.Add(Button("Nakit", () => Pay("Nakit"), Green, Color.White));
        checkout.Controls.Add(Button("Kart / POS", () => Pay("Kart / POS"), Indigo, Color.White));
        catalog.Controls.Add(items);
        catalog.Controls.Add(top);
        basket.Controls.Add(lines);
        basket.Controls.Add(actions);
        basket.Controls.Add(total);
        basket.Controls.Add(checkout);
        split.Controls.Add(catalog, 0, 0);
        split.Controls.Add(basket, 1, 0);
        body.Controls.Add(split);
        search.TextChanged += (_, _) => FillProducts(items, search.Text.Trim());
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || search.Text.Trim().Length == 0) return;
            e.SuppressKeyPress = true;
            Run(() =>
            {
                string query = search.Text.Trim();
                var product = products.FirstOrDefault(item => item.Barcode == query);
                if (product is null && items.Rows.Count == 1) product = Selected<Product>(items);
                if (product is null) return;
                Add(product);
                search.Clear();
            });
        };
        items.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Run(() => Add(items.Rows[e.RowIndex].Tag as Product)); };
        FillProducts(items, "");
        RefreshCart();
    }

    private void ShowInventory()
    {
        products = market.Products();
        Screen("Ürünler ve Stok");
        var card = Card();
        var grid = Grid(("Ürün", 160), ("Barkod", 110), ("Satış fiyatı", 85), ("Kalan adet", 70));
        var tools = Toolbar();
        var search = SearchBox();
        void Reload()
        {
            products = market.Products();
            FillProducts(grid, search.Text.Trim());
        }
        void Edit(Product? product)
        {
            using var dialog = new EntryDialog(product is null ? "Yeni ürün" : "Ürünü düzenle");
            var name = dialog.TextField("Ürün adı", product?.Name ?? "", 150);
            var barcode = dialog.TextField("Barkod (isteğe bağlı)", product?.Barcode ?? "", 64);
            var price = dialog.NumberField("Satış fiyatı (₺)", product?.Price ?? 0, 2);
            var starting = product is null ? dialog.NumberField("Başlangıç stoku", 0, 0) : null;
            dialog.Save(() =>
            {
                market.Save(product?.Id, name.Text, barcode.Text, price.Value, (int)(starting?.Value ?? 0));
            });
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            Reload();
            status.Text = "Ürün kaydedildi.";
        }
        void Count()
        {
            if (Selected<Product>(grid) is not { } product) return;
            using var dialog = new EntryDialog($"{product.Name} • Stok sayımı");
            var count = dialog.NumberField("Fiziksel sayım sonucu (adet)", product.Stock, 0);
            dialog.Save(() => market.Count(product.Id, (int)count.Value));
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            Reload();
            status.Text = $"{product.Name} • Kalan stok {count.Value:N0} adet olarak kaydedildi.";
        }
        tools.Controls.Add(search);
        tools.Controls.Add(Button("Yeni ürün", () => Edit(null), Indigo, Color.White));
        tools.Controls.Add(Button("Düzenle", () => { if (Selected<Product>(grid) is { } product) Edit(product); }));
        tools.Controls.Add(Button("Stok sayımı", Count, Green, Color.White));
        tools.Controls.Add(Button("Yenile", Reload));
        search.TextChanged += (_, _) => FillProducts(grid, search.Text.Trim());
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && grid.Rows[e.RowIndex].Tag is Product product) Run(() => Edit(product)); };
        card.Controls.Add(grid);
        card.Controls.Add(tools);
        body.Controls.Add(card);
        FillProducts(grid, "");
    }

    private void ShowReports()
    {
        Screen("Raporlar");
        var card = Card();
        var toolbar = Toolbar();
        var period = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Margin = new(3, 7, 8, 3) };
        period.Items.AddRange(["Bugün", "Bu hafta", "Bu ay"]);
        period.SelectedIndex = 1;
        var summary = new TableLayoutPanel { Dock = DockStyle.Top, Height = 94, ColumnCount = 4 };
        var metrics = new Label[4];
        string[] names = ["Toplam satış", "Nakit", "Kart / POS", "İşlem sayısı"];
        for (int i = 0; i < metrics.Length; i++)
        {
            summary.ColumnStyles.Add(new(SizeType.Percent, 25));
            var tile = new Panel { Dock = DockStyle.Fill, BackColor = i == 0 ? Indigo : Canvas, Padding = new(10), Margin = new(3, 3, 6, 10) };
            var metricName = LabelFor(names[i]);
            metricName.Dock = DockStyle.Top;
            metrics[i] = LabelFor("", 15, true);
            metrics[i].Dock = DockStyle.Bottom;
            if (i == 0) metricName.ForeColor = metrics[i].ForeColor = Color.White;
            tile.Controls.Add(metrics[i]);
            tile.Controls.Add(metricName);
            summary.Controls.Add(tile, i, 0);
        }
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var ranking = Grid(("Ürün", 155), ("Satılan adet", 75), ("Satış tutarı", 100));
        var stock = Grid(("Ürün", 155), ("Barkod", 100), ("Fiyat", 85), ("Kalan adet", 70));
        var sales = Grid(("Satış no", 62), ("Tarih ve saat", 132), ("Ödeme", 90), ("Tutar", 85));
        foreach (var (caption, grid) in new[] { ("En çok satanlar", ranking), ("Güncel stok", stock), ("Satış geçmişi", sales) })
        {
            var page = new TabPage(caption) { Padding = new(8), BackColor = Color.White };
            page.Controls.Add(grid);
            tabs.TabPages.Add(page);
        }
        void RefreshReport()
        {
            var (start, end) = Market.Period(period.SelectedIndex, InTurkey(DateTime.UtcNow));
            var report = market.Reports(start, end);
            products = market.Products();
            metrics[0].Text = Money(report.Sales.Sum(sale => sale.Total));
            metrics[1].Text = Money(report.Sales.Where(sale => sale.Payment == "Nakit").Sum(sale => sale.Total));
            metrics[2].Text = Money(report.Sales.Where(sale => sale.Payment == "Kart / POS").Sum(sale => sale.Total));
            metrics[3].Text = report.Sales.Count.ToString("N0", Turkish);
            ranking.Rows.Clear();
            sales.Rows.Clear();
            foreach (var item in report.Items) ranking.Rows.Add(item.Name, item.Quantity, Money(item.Revenue));
            foreach (var sale in report.Sales) sales.Rows.Add(sale.Id, InTurkey(sale.Time).ToString("dd.MM.yyyy HH:mm"), sale.Payment, Money(sale.Total));
            FillProducts(stock, "");
        }
        toolbar.Controls.Add(period);
        toolbar.Controls.Add(Button("Yenile", RefreshReport, Indigo, Color.White));
        period.SelectedIndexChanged += (_, _) => Run(RefreshReport);
        card.Controls.Add(tabs);
        card.Controls.Add(summary);
        card.Controls.Add(toolbar);
        body.Controls.Add(card);
        RefreshReport();
    }
}
