using static MarketDesk.Theme;

namespace MarketDesk;

internal sealed class InventoryView : View
{
    private List<Product> products = [];
    private List<Product> shown = [];
    private readonly KpiTile kinds = new("Ürün çeşidi", Glyphs.Box, Primary, PrimarySoft);
    private readonly KpiTile worth = new("Stok değeri", Glyphs.Lira, Success, SuccessSoft);
    private readonly KpiTile low = new("Azalan stok", Glyphs.Warning, Warning, WarningSoft);
    private readonly KpiTile empty = new("Tükenen", Glyphs.Close, Danger, DangerSoft);
    private readonly InputField search = new("Ürün adı veya barkod ara", Glyphs.Search) { Dock = DockStyle.Fill, Name = "inventory-search" };
    private readonly Segmented filter = new("Tümü", "Azalan", "Tükenen") { Dock = DockStyle.Left };
    private readonly SmoothGrid grid = new() { Name = "inventory-grid" };
    private readonly CardHeader header = new("Ürün listesi");
    private readonly RoundButton receive, count, edit, remove, create, excel, order;

    public InventoryView(MainWindow shell) : base(shell)
    {
        create = new RoundButton("Yeni ürün", Tone.Primary, Glyphs.Add) { Name = "inventory-new", Focusable = false, Margin = Padding.Empty };
        create.Click += (_, _) => Shell.Run(() => Edit(null));
        excel = new RoundButton("Excel'den yükle", Tone.Outline, Glyphs.Upload) { Name = "inventory-excel", Focusable = false, Margin = new(0, 0, S(10), 0) };
        excel.Click += (_, _) => Shell.Run(Import);
        order = new RoundButton("Sipariş listesi", Tone.Outline, Glyphs.List) { Name = "inventory-order", Focusable = false, Margin = new(0, 0, S(10), 0) };
        order.Click += (_, _) => Shell.Run(OrderList);

        var tiles = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(112), ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < 4; i++) tiles.ColumnStyles.Add(new(SizeType.Percent, 25));
        tiles.RowStyles.Add(new(SizeType.Percent, 100));
        KpiTile[] all = [kinds, worth, low, empty];
        for (int i = 0; i < all.Length; i++)
        {
            all[i].Dock = DockStyle.Fill;
            all[i].Margin = new(i == 0 ? 0 : S(8), 0, i == all.Length - 1 ? 0 : S(8), 0);
            tiles.Controls.Add(all[i], i, 0);
        }
        low.Cursor = empty.Cursor = Cursors.Hand;
        low.Click += (_, _) => filter.Selected = 1;
        empty.Click += (_, _) => filter.Selected = 2;

        receive = Tool("Stok girişi", Glyphs.Add, () => Stock(false));
        count = Tool("Sayım", Glyphs.Count, () => Stock(true));
        edit = Tool("Düzenle", Glyphs.Edit, () => { if (Pick() is { } product) Edit(product); });
        remove = Tool("", Glyphs.Delete, Archive);
        remove.Tone = Tone.DangerSoft;
        var tools = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
            Padding = Padding.Empty, Margin = Padding.Empty
        };
        tools.Controls.AddRange([receive, count, edit, remove]);
        var toolbar = new Panel { Dock = DockStyle.Top, Height = S(42), Padding = Pad(4, 0, 4, 0) };
        Kit.Compose(toolbar, tools, filter, Ui.Gap(12, DockStyle.Left), Ui.Gap(16, DockStyle.Right), search);

        grid.Add("Ürün", 200);
        grid.Add("Barkod", 120);
        grid.Add("Alış", 0, 120, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Satış fiyatı", 0, 140, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Stok", 0, 140, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Stok değeri", 0, 150, DataGridViewContentAlignment.MiddleRight);
        grid.EmptyGlyph = Glyphs.Box;
        grid.PaintContent = PaintRow;
        grid.RowChosen += row => Shell.Run(() => { if (row < shown.Count) Edit(shown[row]); });
        grid.SelectionChanged += (_, _) => UpdateTools();

        var card = new Card { Dock = DockStyle.Fill, Padding = Pad(10, 14, 10, 10) };
        Kit.Compose(card, toolbar, Ui.Gap(6), header, grid);
        Kit.Compose(this, tiles, Ui.Gap(20), card);

        search.Box.TextChanged += (_, _) => Filter();
        filter.Changed += (_, _) => Filter();
    }

    public override string Heading => "Ürünler ve Stok";
    public override string Subheading => "Ürün ekleyin, gelen malı stoğa işleyin, raf sayımlarını kaydedin.";
    public override Control[] Actions => [order, excel, create];
    public IReadOnlyList<Product> Shown => shown;
    public int FilterIndex { get => filter.Selected; set => filter.Selected = value; }

    public override void Activate()
    {
        Reload();
        BeginInvoke(() => search.Box.Focus());
    }

    private RoundButton Tool(string text, string glyph, Action action)
    {
        var button = new RoundButton(text, Tone.Secondary, glyph)
        {
            Tall = S(40), Font = Semi(9.5f), GlyphSize = 10, Margin = new(S(8), 0, 0, 0), Focusable = false
        };
        button.Click += (_, _) => Shell.Run(action);
        return button;
    }

    private Product? Pick() => grid.Selected >= 0 && grid.Selected < shown.Count ? shown[grid.Selected] : null;

    private void UpdateTools()
    {
        bool any = Pick() is not null;
        receive.Enabled = count.Enabled = edit.Enabled = remove.Enabled = any;
    }

    public void Reload(int? select = null)
    {
        int? keep = select ?? Pick()?.Id;
        products = Market.Products();
        kinds.Value = Theme.Count(products.Count);
        kinds.Note = "Satıştaki ürünler";
        worth.Value = Money(products.Sum(p => p.Price * p.Stock));
        worth.Note = "Satış fiyatıyla, " + Theme.Count(products.Sum(p => (long)p.Stock)) + " adet";
        int lowCount = products.Count(p => p.Stock > 0 && p.Stock <= LowStock);
        int emptyCount = products.Count(p => p.Stock == 0);
        low.Value = Theme.Count(lowCount);
        low.Note = lowCount > 0 ? "Listeyi görmek için tıklayın" : $"{LowStock} adet ve altı";
        low.NoteColor = lowCount > 0 ? Warning : Muted;
        empty.Value = Theme.Count(emptyCount);
        empty.Note = emptyCount > 0 ? "Listeyi görmek için tıklayın" : "Tükenen ürün yok";
        empty.NoteColor = emptyCount > 0 ? Danger : Muted;
        Filter(keep);
    }

    private void Filter() => Filter(Pick()?.Id);

    private void Filter(int? keep)
    {
        string query = search.Value.Trim();
        shown = products
            .Where(p => filter.Selected switch { 1 => p.Stock > 0 && p.Stock <= LowStock, 2 => p.Stock == 0, _ => true })
            .Select(p => (Product: p, Rank: Kit.Rank(p, query)))
            .Where(item => item.Rank >= 0)
            .OrderBy(item => query.Length == 0 ? 0 : item.Rank)
            .Select(item => item.Product)
            .ToList();
        int index = keep is { } id ? shown.FindIndex(p => p.Id == id) : -1;
        grid.Reload(shown.Count, index >= 0 ? index : shown.Count > 0 ? 0 : -1);
        header.Detail = shown.Count == products.Count ? $"{Theme.Count(products.Count)} ürün" : $"{Theme.Count(shown.Count)} / {Theme.Count(products.Count)} ürün";
        grid.EmptyText = products.Count == 0
            ? "Henüz ürün yok\nSağ üstten \"Yeni ürün\" ile tek tek ya da \"Excel'den yükle\" ile toplu ekleyin."
            : "Bu filtreye uyan ürün yok\nAramayı veya filtreyi değiştirin.";
        UpdateTools();
    }

    private void Edit(Product? product)
    {
        using var dialog = new ProductDialog(Market, product);
        if (Present(dialog) != DialogResult.OK) return;
        Reload(dialog.SavedId);
        Shell.Notify(product is null ? "Ürün eklendi." : "Ürün güncellendi.");
    }

    private void Import()
    {
        using var dialog = new ImportDialog(Market);
        if (Present(dialog) != DialogResult.OK) return;
        Reload();
        List<string> parts = [];
        if (dialog.Added > 0) parts.Add($"{Theme.Count(dialog.Added)} ürün eklendi");
        if (dialog.Updated > 0) parts.Add($"{Theme.Count(dialog.Updated)} ürün güncellendi");
        Shell.Notify(parts.Count > 0 ? string.Join(", ", parts) + "." : "Değişiklik yapılmadı.");
    }

    private void OrderList()
    {
        var now = Now;
        var stats = Market.ProductStats(Market.Utc(now.Date.AddDays(-29)), Market.Utc(now.Date.AddDays(1)));
        var plan = OrderPlan.Build(stats);
        if (plan.Count == 0)
        {
            Shell.Notify("Şu an sipariş verilmesi gereken ürün görünmüyor.");
            return;
        }
        using var dialog = new SaveFileDialog
        {
            Filter = "Excel çalışma kitabı (*.xlsx)|*.xlsx", FileName = $"MarketDesk-siparis-{now:yyyy-MM-dd}.xlsx",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(Shell) != DialogResult.OK) return;
        OrderPlan.Write(dialog.FileName, plan);
        Shell.Notify($"{Theme.Count(plan.Count)} ürünlük sipariş listesi kaydedildi: {Path.GetFileName(dialog.FileName)}");
    }

    private void Stock(bool isCount)
    {
        if (Pick() is not { } product) return;
        using var dialog = new StockDialog(Market, product, isCount);
        if (Present(dialog) != DialogResult.OK) return;
        Reload(product.Id);
        Shell.Notify(isCount
            ? $"{product.Name}: sayım kaydedildi, stok {Theme.Count(dialog.NewStock)} adet."
            : $"{product.Name}: stok {Theme.Count(dialog.NewStock)} adede çıktı.");
    }

    private void Archive()
    {
        if (Pick() is not { } product) return;
        using var confirm = new ConfirmDialog("Ürün silinsin mi?",
            $"{product.Name} ürün listesinden kaldırılacak. Geçmiş satışlar ve raporlar korunur.", "Ürünü sil", Tone.Danger);
        if (Present(confirm) != DialogResult.OK) return;
        Market.Archive(product.Id);
        Reload();
        Shell.Notify($"{product.Name} silindi.");
    }

    public override bool HandleKey(Keys key)
    {
        if (key == (Keys.Control | Keys.N))
        {
            Shell.Run(() => Edit(null));
            return true;
        }
        if (key == Keys.F1)
        {
            search.Box.Focus();
            search.Box.SelectAll();
            return true;
        }
        return false;
    }

    private bool PaintRow(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= shown.Count || e.Graphics is not { } g) return false;
        var product = shown[e.RowIndex];
        var right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
        switch (e.ColumnIndex)
        {
            case 0:
                Write(g, product.Name, Semi(10), Ink, content);
                return true;
            case 1:
                Write(g, product.Barcode.Length > 0 ? product.Barcode : "—", Num(10), product.Barcode.Length > 0 ? Theme.Text : Subtle, content);
                return true;
            case 2:
                Write(g, product.Cost is { } cost ? Money(cost) : "—", Num(10), product.Cost is null ? Subtle : Theme.Text, content, right);
                return true;
            case 3:
                Write(g, Money(product.Price), Num(10.5f), Ink, content, right);
                return true;
            case 4:
                Kit.StockPill(g, content, product.Stock);
                return true;
            default:
                Write(g, Money(product.Price * product.Stock), Num(10), Theme.Text, content, right);
                return true;
        }
    }
}
