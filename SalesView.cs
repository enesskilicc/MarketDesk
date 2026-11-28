using System.Text.RegularExpressions;
using static MarketDesk.Theme;

namespace MarketDesk;

internal sealed partial class SalesView : View
{
    private readonly List<CartLine> cart = [];
    private List<Product> products = [];
    private List<Product> shown = [];
    private readonly InputField search;
    private readonly SmoothGrid catalog;
    private readonly SmoothGrid lines;
    private readonly TileStrip quick;
    private readonly Control[] quickParts;
    private readonly CardHeader catalogHeader = new("Ürünler");
    private readonly CardHeader cartHeader = new("Sepet");
    private readonly Banner banner = new() { Dock = DockStyle.Bottom };
    private readonly TotalBar totals = new();
    private readonly RoundButton cash;
    private readonly RoundButton card;
    private readonly RoundButton clear;

    [GeneratedRegex(@"^\s*(\d{1,4})\s*[*xX×]\s*(.*)$")]
    private static partial Regex Multiplier();

    public SalesView(MainWindow shell) : base(shell)
    {
        search = new InputField("Barkod okutun veya ürün adı yazın", Glyphs.Search, 12.5f)
        {
            Dock = DockStyle.Top, Name = "sales-search", Hint = "Enter: sepete ekle   ·   3*barkod: 3 adet   ·   ↓↑: listede gez"
        };
        search.Box.TextChanged += (_, _) => Filter();
        search.Box.KeyDown += SearchKey;

        var quickLabel = Ui.Label("SIK SATILANLAR", Head(8.5f), Muted);
        quickLabel.Dock = DockStyle.Top;
        quickLabel.Padding = new(S(2), 0, 0, S(8));
        quick = new TileStrip { Dock = DockStyle.Top };
        quick.Picked += item => Shell.Run(() =>
        {
            if (item is Product product) Add(product);
            search.Box.Focus();
        });
        var quickGap = Ui.Gap(18);
        quickParts = [quickLabel, quick, quickGap];

        catalog = new SmoothGrid
        {
            Name = "sales-catalog", EmptyGlyph = Glyphs.Search,
            EmptyText = "Eşleşen ürün yok\nBarkod kayıtlı değilse Enter'a basın, yeni ürün olarak ekleyin."
        };
        catalog.Add("Ürün", 100);
        catalog.Add("Fiyat", 0, 130, DataGridViewContentAlignment.MiddleRight);
        catalog.Add("Stok", 0, 130, DataGridViewContentAlignment.MiddleRight);
        catalog.RowTemplate.Height = S(56);
        catalog.PaintContent = PaintCatalog;
        catalog.RowChosen += row => Shell.Run(() =>
        {
            if (row < shown.Count) Add(shown[row]);
            search.Box.Focus();
        });
        var catalogCard = new Card { Dock = DockStyle.Fill, Padding = Pad(10, 6, 10, 10) };
        Kit.Compose(catalogCard, catalogHeader, catalog);

        var left = new Panel { Dock = DockStyle.Fill };
        Kit.Compose(left, search, Ui.Gap(18), quickLabel, quick, quickGap, catalogCard);

        lines = new SmoothGrid
        {
            Name = "sales-cart", ColumnHeadersVisible = false, EmptyGlyph = Glyphs.Cart, Dashed = true,
            EmptyText = "Sepet boş\nBarkod okutun ya da listeden ürüne çift tıklayın."
        };
        lines.Add("Ürün", 100);
        lines.Add("Adet", 0, 128, DataGridViewContentAlignment.MiddleCenter);
        lines.Add("Tutar", 0, 112, DataGridViewContentAlignment.MiddleRight);
        lines.Add("", 0, 40, DataGridViewContentAlignment.MiddleCenter);
        lines.RowTemplate.Height = S(62);
        lines.PaintContent = PaintLine;
        lines.CellMouseClick += LineClick;
        lines.CellMouseMove += (_, e) =>
        {
            bool hot = e.RowIndex >= 0 && (e.ColumnIndex == 3 || (e.ColumnIndex == 1 && StepperHit(e.RowIndex, e.Location) != 0));
            lines.Cursor = hot ? Cursors.Hand : Cursors.Default;
        };

        clear = new RoundButton("Temizle", Tone.Ghost, Glyphs.Delete) { Tall = S(34), Font = Semi(9.5f), GlyphSize = 9.5f, Focusable = false, Visible = false };
        clear.Click += (_, _) => Shell.Run(ClearCart);
        cartHeader.Controls.Add(clear);

        cash = new RoundButton("Nakit", Tone.Success, Glyphs.Lira, "F2")
        {
            AutoSize = false, Dock = DockStyle.Fill, Font = Head(13), GlyphSize = 13, Radius = S(6),
            Margin = new(0, 0, S(6), 0), Focusable = false, Name = "pay-cash"
        };
        card = new RoundButton("Kart / POS", Tone.Dark, Glyphs.Card, "F3")
        {
            AutoSize = false, Dock = DockStyle.Fill, Font = Head(13), GlyphSize = 13, Radius = S(6),
            Margin = new(S(6), 0, 0, 0), Focusable = false, Name = "pay-card"
        };
        cash.Click += (_, _) => Shell.Run(() => Pay(Market.Cash));
        card.Click += (_, _) => Shell.Run(() => Pay(Market.Card));
        var pay = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = S(64), ColumnCount = 2, RowCount = 1, Padding = Pad(6, 0, 6, 0) };
        pay.ColumnStyles.Add(new(SizeType.Percent, 50));
        pay.ColumnStyles.Add(new(SizeType.Percent, 50));
        pay.RowStyles.Add(new(SizeType.Percent, 100));
        pay.Controls.Add(cash, 0, 0);
        pay.Controls.Add(card, 1, 0);

        var cartCard = new Card { Dock = DockStyle.Fill, Padding = Pad(10, 6, 10, 16) };
        Kit.Compose(cartCard, cartHeader, pay, Ui.Gap(14, DockStyle.Bottom), totals, banner, lines);

        var right = new Panel { Dock = DockStyle.Right, Width = S(460) };
        right.Controls.Add(cartCard);
        Kit.Compose(this, right, Ui.Gap(20, DockStyle.Right), left);
        RefreshCart();
    }

    public override string Heading => "Satış";
    public override string Subheading => "Barkodu okutun, sepeti kontrol edin, ödemeyi alın.";
    public IReadOnlyList<CartLine> Cart => cart;
    public Banner Notice => banner;
    public IReadOnlyList<Product> Shown => shown;
    public decimal Total => cart.Sum(line => line.Amount);
    public string SearchText { get => search.Value; set => search.Value = value; }
    public bool SearchSelected => search.Value.Length > 0 && search.Box.SelectionLength == search.Value.Length;
    public int QuickCount => quick.Visible ? quick.Count : 0;

    public override void Activate()
    {
        Reload();
        BeginInvoke(() => search.Box.Focus());
    }

    private void Reload()
    {
        products = Market.Products();
        var top = Market.TopSellers(Market.Utc(Now.Date.AddDays(-30)), 8);
        quick.SetTiles(top.Select(p => (p.Name, p.Stock == 0 ? "Stokta yok" : Money(p.Price), p.Stock == 0, (object)p)));
        foreach (var part in quickParts) part.Visible = quick.Count > 0;
        for (int i = 0; i < cart.Count; i++)
            if (products.FirstOrDefault(p => p.Id == cart[i].Product.Id) is { } fresh && fresh.Price == cart[i].Product.Price)
                cart[i] = cart[i] with { Product = fresh };
        Filter();
        RefreshCart();
    }

    private (int Quantity, string Query) Parse()
    {
        var match = Multiplier().Match(search.Value);
        return match.Success && int.TryParse(match.Groups[1].Value, out int quantity) && quantity > 0
            ? (quantity, match.Groups[2].Value.Trim())
            : (1, search.Value.Trim());
    }

    private static bool LooksLikeBarcode(string query) => query.Length >= 8 && query.All(char.IsAsciiDigit);

    private void Filter()
    {
        var (_, query) = Parse();
        shown = query.Length == 0
            ? products.Take(500).ToList()
            : LooksLikeBarcode(query)
                ? products.Where(p => p.Barcode == query).ToList()
                : products.Select(p => (Product: p, Rank: Kit.Rank(p, query)))
                          .Where(item => item.Rank >= 0).OrderBy(item => item.Rank)
                          .Select(item => item.Product).Take(500).ToList();
        catalog.Reload(shown.Count, shown.Count > 0 ? 0 : -1);
        catalogHeader.Detail = query.Length == 0 ? $"{Theme.Count(products.Count)} ürün" : $"{Theme.Count(shown.Count)} sonuç";
        catalog.EmptyText = products.Count == 0
            ? "Henüz ürün yok\nBarkod okutup Enter'a basın ya da Ürünler ekranından Excel ile toplu yükleyin."
            : "Eşleşen ürün yok\nBarkod kayıtlı değilse Enter'a basın, yeni ürün olarak ekleyin.";
    }

    private void SearchKey(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:
                e.SuppressKeyPress = true;
                Shell.Run(Submit);
                break;
            case Keys.Down or Keys.Up or Keys.PageDown or Keys.PageUp when shown.Count > 0:
                int step = e.KeyCode switch { Keys.Down => 1, Keys.Up => -1, Keys.PageDown => 8, _ => -8 };
                catalog.Pick(Math.Clamp(catalog.Selected + step, 0, shown.Count - 1));
                e.Handled = e.SuppressKeyPress = true;
                break;
            case Keys.Escape when search.Value.Length > 0:
                search.Value = "";
                e.Handled = e.SuppressKeyPress = true;
                break;
        }
    }

    public void Submit()
    {
        try { Scan(); }
        finally
        {
            if (search.Value.Length > 0)
            {
                search.Box.Focus();
                search.Box.SelectAll();
            }
        }
    }

    private void Scan()
    {
        var (quantity, query) = Parse();
        if (query.Length == 0) return;
        var exact = products.FirstOrDefault(p => p.Barcode.Length > 0 && p.Barcode == query);
        var pick = exact ?? (!LooksLikeBarcode(query) && catalog.Selected >= 0 && catalog.Selected < shown.Count ? shown[catalog.Selected] : null);
        if (pick is not null)
        {
            if (Add(pick, quantity)) search.Value = "";
            return;
        }
        if (query.All(char.IsAsciiDigit) && query.Length >= 4)
        {
            CreateFromBarcode(query, quantity);
            return;
        }
        Shell.Notify($"\"{query}\" ile eşleşen ürün yok.", true);
    }

    private void CreateFromBarcode(string barcode, int quantity)
    {
        using var dialog = new ProductDialog(Market, null, barcode,
            $"{barcode} barkodu henüz kayıtlı değil. Ürünü kaydedin, sepete eklensin.", quantity);
        if (Present(dialog) != DialogResult.OK) return;
        search.Value = "";
        Reload();
        Shell.Notify("Ürün kaydedildi.");
        if (products.FirstOrDefault(p => p.Id == dialog.SavedId) is { } product) Add(product, quantity);
    }

    public bool Add(Product product, int quantity = 1)
    {
        var current = products.FirstOrDefault(p => p.Id == product.Id) ?? product;
        int index = cart.FindIndex(line => line.Product.Id == current.Id);
        int existing = index >= 0 ? cart[index].Quantity : 0;
        if (existing + quantity > current.Stock) return OfferStock(current, existing + quantity, quantity);
        if (index >= 0) cart[index] = cart[index] with { Quantity = existing + quantity };
        else
        {
            cart.Add(new(current, quantity));
            index = cart.Count - 1;
        }
        banner.Visible = false;
        RefreshCart(index);
        return true;
    }

    private bool OfferStock(Product product, int needed, int quantity)
    {
        string message = product.Stock == 0
            ? $"Sistemde {product.Name} stoğu 0 görünüyor."
            : $"Sistemde {product.Name} için {Theme.Count(product.Stock)} adet görünüyor, sepette {Theme.Count(needed)} adet olacak.";
        using var confirm = new ConfirmDialog("Stok yetersiz", message + " Ürün raftaysa stok girişi yapıp satışa devam edin.", "Stok girişi yap");
        if (Present(confirm) != DialogResult.OK) return false;
        using var dialog = new StockDialog(Market, product, false, needed - product.Stock);
        if (Present(dialog) != DialogResult.OK) return false;
        Reload();
        var updated = products.FirstOrDefault(p => p.Id == product.Id);
        return updated is not null && Add(updated, quantity);
    }

    private void Step(int row, int delta)
    {
        if (row < 0 || row >= cart.Count) return;
        var line = cart[row];
        if (delta > 0)
        {
            Add(line.Product, delta);
            return;
        }
        if (line.Quantity + delta <= 0) Remove(row);
        else
        {
            cart[row] = line with { Quantity = line.Quantity + delta };
            RefreshCart(row);
        }
    }

    private void Remove(int row)
    {
        if (row < 0 || row >= cart.Count) return;
        cart.RemoveAt(row);
        RefreshCart(Math.Min(row, cart.Count - 1));
    }

    private void ClearCart()
    {
        if (cart.Count == 0) return;
        if (cart.Count > 1)
        {
            using var confirm = new ConfirmDialog("Sepet temizlensin mi?", $"Sepetteki {cart.Count} kalem ürün kaldırılacak.", "Sepeti temizle", Tone.Danger);
            if (Present(confirm) != DialogResult.OK) return;
        }
        cart.Clear();
        RefreshCart();
        search.Box.Focus();
    }

    private void RefreshCart(int select = -1)
    {
        lines.Reload(cart.Count, select);
        int pieces = cart.Sum(line => line.Quantity);
        cartHeader.Detail = cart.Count == 0 ? "" : $"{Theme.Count(cart.Count)} kalem";
        totals.Set(Total, cart.Count == 0 ? "Sepet boş" : $"{Theme.Count(pieces)} adet ürün");
        cash.Enabled = card.Enabled = cart.Count > 0;
        clear.Visible = cart.Count > 0;
        cartHeader.PerformLayout();
    }

    private bool Reconcile()
    {
        products = Market.Products();
        List<string> changes = [];
        for (int i = cart.Count - 1; i >= 0; i--)
        {
            var line = cart[i];
            var fresh = products.FirstOrDefault(p => p.Id == line.Product.Id);
            if (fresh is null)
            {
                cart.RemoveAt(i);
                changes.Add($"{line.Product.Name} artık satışta değil, sepetten çıkarıldı.");
                continue;
            }
            if (fresh.Price != line.Product.Price)
                changes.Add($"{fresh.Name} fiyatı {Money(fresh.Price)} olarak güncellendi.");
            cart[i] = line with { Product = fresh };
        }
        Filter();
        RefreshCart(lines.Selected);
        if (changes.Count == 0) return true;
        Shell.Notify(changes[0] + (changes.Count > 1 ? $" (+{changes.Count - 1} değişiklik)" : "") + " Toplamı kontrol edin.", true);
        return false;
    }

    public void Pay(string payment)
    {
        if (cart.Count == 0)
        {
            Shell.Notify("Sepet boş. Önce ürün ekleyin.", true);
            return;
        }
        if (!Reconcile()) return;
        decimal total = Total;
        decimal? received = null;
        if (payment == Market.Cash)
        {
            using var dialog = new CashDialog(total);
            if (Present(dialog) != DialogResult.OK) return;
            received = dialog.Received;
        }
        else
        {
            using var confirm = new ConfirmDialog("Kart ile ödeme",
                $"{Money(total)} tutarını POS cihazından çekin. Ödeme onaylandıktan sonra satışı tamamlayın.", "Ödeme alındı");
            if (Present(confirm) != DialogResult.OK) return;
        }
        Complete(payment, received);
    }

    public long Complete(string payment, decimal? received)
    {
        decimal total = Total;
        long id = Market.Sell(cart, payment, received);
        cart.Clear();
        Reload();
        banner.Display($"Satış #{id} tamamlandı",
            payment == Market.Cash
                ? received > total ? $"Para üstü: {Money(received.Value - total)}" : "Para üstü yok"
                : $"Kartla {Money(total)} tahsil edildi");
        Shell.RefreshToday();
        search.Box.Focus();
        return id;
    }

    public override bool HandleKey(Keys key)
    {
        switch (key)
        {
            case Keys.F2:
                Shell.Run(() => Pay(Market.Cash));
                return true;
            case Keys.F3:
                Shell.Run(() => Pay(Market.Card));
                return true;
            case Keys.F1:
                search.Box.Focus();
                search.Box.SelectAll();
                return true;
        }
        if (search.Value.Length > 0 || cart.Count == 0) return false;
        int row = lines.Selected >= 0 ? lines.Selected : cart.Count - 1;
        switch (key)
        {
            case Keys.Add or Keys.Oemplus:
                Shell.Run(() => Step(row, 1));
                return true;
            case Keys.Subtract or Keys.OemMinus:
                Shell.Run(() => Step(row, -1));
                return true;
            case Keys.Delete:
                Remove(row);
                return true;
        }
        return false;
    }

    private bool PaintCatalog(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= shown.Count || e.Graphics is not { } g) return false;
        var product = shown[e.RowIndex];
        switch (e.ColumnIndex)
        {
            case 0:
                SmoothGrid.TwoLines(g, content, product.Name, product.Barcode.Length > 0 ? product.Barcode : "Barkodsuz", Subtle);
                return true;
            case 1:
                Write(g, Money(product.Price), Num(11), Ink, content, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                return true;
            default:
                Kit.StockPill(g, content, product.Stock);
                return true;
        }
    }

    private Rectangle[] Stepper(Rectangle content)
    {
        int button = S(32), width = S(112);
        int x = content.X + (content.Width - width) / 2, y = content.Y + (content.Height - button) / 2;
        return [new(x, y, button, button), new(x + width - button, y, button, button), new(x + button, y, width - button * 2, button)];
    }

    private int StepperHit(int row, Point location)
    {
        var parts = Stepper(new Rectangle(S(14), 0, lines.Columns[1].Width - S(28), lines.Rows[row].Height));
        return parts[0].Contains(location) ? -1 : parts[1].Contains(location) ? 1 : 0;
    }

    private void LineClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.RowIndex < 0 || e.Button != MouseButtons.Left) return;
        Shell.Run(() =>
        {
            if (e.ColumnIndex == 3) Remove(e.RowIndex);
            else if (e.ColumnIndex == 1 && StepperHit(e.RowIndex, e.Location) is var delta and not 0) Step(e.RowIndex, delta);
        });
        search.Box.Focus();
    }

    private bool PaintLine(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= cart.Count || e.Graphics is not { } g) return false;
        var line = cart[e.RowIndex];
        bool hover = lines.IsHover(e.RowIndex);
        switch (e.ColumnIndex)
        {
            case 0:
                SmoothGrid.TwoLines(g, content, line.Product.Name, $"{Money(line.Product.Price)} / adet", Muted);
                return true;
            case 1:
                var parts = Stepper(content);
                var knob = hover ? Hex(0xE6DFD2) : Hex(0xF1ECE3);
                Theme.Fill(g, parts[0], parts[0].Width / 2f, knob);
                Theme.Fill(g, parts[1], parts[1].Width / 2f, knob);
                Theme.Glyph(g, Glyphs.Minus, 8.5f, Ink, parts[0]);
                Theme.Glyph(g, Glyphs.Add, 8.5f, Ink, parts[1]);
                Write(g, Theme.Count(line.Quantity), Head(12), Ink, parts[2], TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return true;
            case 2:
                Write(g, Money(line.Amount), Num(11), Ink, content, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                return true;
            default:
                Theme.Glyph(g, Glyphs.Close, 9, hover ? Danger : Subtle, e.CellBounds);
                return true;
        }
    }
}
