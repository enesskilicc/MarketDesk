using static MarketDesk.Theme;

namespace MarketDesk;

internal sealed class CustomersView : View
{
    private List<Customer> customers = [];
    private List<Customer> shown = [];
    private readonly KpiTile owed = new("Toplam alacak", Glyphs.Lira, Danger, DangerSoft);
    private readonly KpiTile debtors = new("Borçlu müşteri", Glyphs.People, Accent, AccentSoft);
    private readonly KpiTile monthCredit = new("Bu ay veresiye", Glyphs.Receipt, Charcoal, Hover);
    private readonly KpiTile monthCollected = new("Bu ay tahsilat", Glyphs.Check, Success, SuccessSoft);
    private readonly InputField search = new("Müşteri adı veya telefon ara", Glyphs.Search) { Dock = DockStyle.Fill, Name = "customer-search" };
    private readonly Segmented filter = new("Tümü", "Borçlular") { Dock = DockStyle.Left };
    private readonly SmoothGrid grid = new() { Name = "customer-grid" };
    private readonly CardHeader header = new("Müşteriler");
    private readonly RoundButton collect, statement, edit, remove, create;

    public CustomersView(MainWindow shell) : base(shell)
    {
        create = new RoundButton("Yeni müşteri", Tone.Primary, Glyphs.Add) { Name = "customer-new", Focusable = false, Margin = Padding.Empty };
        create.Click += (_, _) => Shell.Run(() => Edit(null));
        collect = Tool("Tahsilat al", Glyphs.Lira, Tone.Success, () => { if (Pick() is { } c) Collect(c); });
        statement = Tool("Hesap dökümü", Glyphs.List, Tone.Secondary, () => { if (Pick() is { } c) Open(c); });
        edit = Tool("Düzenle", Glyphs.Edit, Tone.Secondary, () => { if (Pick() is { } c) Edit(c); });
        remove = Tool("", Glyphs.Delete, Tone.DangerSoft, Archive);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
        tools.Controls.AddRange([collect, statement, edit, remove]);
        var toolbar = new Panel { Dock = DockStyle.Top, Height = S(42), Padding = Pad(4, 0, 4, 0) };
        Kit.Compose(toolbar, tools, filter, Ui.Gap(12, DockStyle.Left), Ui.Gap(16, DockStyle.Right), search);
        grid.Add("Müşteri", 200);
        grid.Add("Son işlem", 120);
        grid.Add("Borç", 0, 170, DataGridViewContentAlignment.MiddleRight);
        grid.RowTemplate.Height = S(54);
        grid.EmptyGlyph = Glyphs.People;
        grid.PaintContent = PaintRow;
        grid.RowChosen += row => Shell.Run(() => { if (row < shown.Count) Open(shown[row]); });
        grid.SelectionChanged += (_, _) => UpdateTools();
        var card = new Card { Dock = DockStyle.Fill, Padding = Pad(10, 14, 10, 10) };
        Kit.Compose(card, toolbar, Ui.Gap(6), header, grid);
        Kit.Compose(this, Tiles.Row(owed, debtors, monthCredit, monthCollected), Ui.Gap(20), card);
        search.Box.TextChanged += (_, _) => Filter(Pick()?.Id);
        filter.Changed += (_, _) => Filter(Pick()?.Id);
    }

    public override string Heading => "Veresiye defteri";
    public override string Subheading => "Müşteri hesaplarını tutun, veresiye satışları ve tahsilatları takip edin.";
    public override Control[] Actions => [create];
    public IReadOnlyList<Customer> Shown => shown;

    public override void Activate()
    {
        Reload();
        BeginInvoke(() => search.Box.Focus());
    }

    private RoundButton Tool(string text, string glyph, Tone tone, Action action)
    {
        var button = new RoundButton(text, tone, glyph) { Tall = S(40), Font = Semi(9.5f), GlyphSize = 10, Margin = new(S(8), 0, 0, 0), Focusable = false };
        button.Click += (_, _) => Shell.Run(action);
        return button;
    }

    private Customer? Pick() => grid.Selected >= 0 && grid.Selected < shown.Count ? shown[grid.Selected] : null;

    private void UpdateTools()
    {
        var customer = Pick();
        statement.Enabled = edit.Enabled = remove.Enabled = customer is not null;
        collect.Enabled = customer is { Balance: > 0 };
    }

    public void Reload(int? select = null)
    {
        int? keep = select ?? Pick()?.Id;
        customers = Market.Customers();
        decimal total = customers.Sum(c => c.Balance);
        owed.Value = Money(total);
        owed.Note = total > 0 ? "Müşterilerden alınacak" : "Açık hesap yok";
        int count = customers.Count(c => c.Balance > 0);
        debtors.Value = Theme.Count(count);
        debtors.Note = $"{Theme.Count(customers.Count)} kayıtlı müşteri";
        var (from, to) = Market.Period(ReportPeriod.ThisMonth, Now);
        var report = Market.Reports(from, to);
        monthCredit.Value = Money(report.Credit);
        monthCredit.Note = $"{Theme.Count(report.Completed.Count(s => s.Payment == Market.Credit))} satış hesaba yazıldı";
        var (collected, cash) = Market.Collections(from, to);
        monthCollected.Value = Money(collected);
        monthCollected.Note = $"Nakit {Money(cash)}  ·  Kart {Money(collected - cash)}";
        Filter(keep);
    }

    private void Filter(int? keep)
    {
        string query = Market.Fold(search.Value);
        shown = customers.Where(c => (filter.Selected == 0 || c.Balance > 0) &&
                                     (query.Length == 0 || Market.Fold(c.Name).Contains(query, StringComparison.Ordinal) ||
                                      c.Phone.Contains(search.Value.Trim(), StringComparison.Ordinal))).ToList();
        int index = keep is { } id ? shown.FindIndex(c => c.Id == id) : -1;
        grid.Reload(shown.Count, index >= 0 ? index : shown.Count > 0 ? 0 : -1);
        header.Detail = $"{Theme.Count(shown.Count)} müşteri";
        grid.EmptyText = customers.Count == 0
            ? "Henüz müşteri yok\nSağ üstten \"Yeni müşteri\" ekleyin ya da satışta \"Veresiye\" ile müşteri oluşturun."
            : "Bu aramaya uyan müşteri yok";
        UpdateTools();
    }

    private void Edit(Customer? customer)
    {
        using var dialog = new CustomerEditDialog(Market, customer);
        if (Present(dialog) != DialogResult.OK) return;
        Reload(dialog.SavedId);
        Shell.Notify(customer is null ? "Müşteri eklendi." : "Müşteri güncellendi.");
    }

    private void Collect(Customer customer)
    {
        using var dialog = new CollectDialog(Market, customer);
        if (Present(dialog) != DialogResult.OK) return;
        Reload(customer.Id);
        Shell.RefreshToday();
        Shell.Notify($"{customer.Name}: {Money(dialog.Amount)} tahsil edildi. Kalan borç {Money(dialog.Remaining)}.");
    }

    private void Open(Customer customer)
    {
        using var dialog = new CustomerDialog(Market, customer);
        Present(dialog);
        Reload(customer.Id);
    }

    private void Archive()
    {
        if (Pick() is not { } customer) return;
        using var confirm = new ConfirmDialog("Müşteri silinsin mi?", $"{customer.Name} listeden kaldırılacak. Geçmiş satışlar korunur.",
                                              "Müşteriyi sil", Tone.Danger);
        if (Present(confirm) != DialogResult.OK) return;
        Market.ArchiveCustomer(customer.Id);
        Reload();
        Shell.Notify($"{customer.Name} silindi.");
    }

    private bool PaintRow(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= shown.Count || e.Graphics is not { } g) return false;
        var customer = shown[e.RowIndex];
        switch (e.ColumnIndex)
        {
            case 0:
                SmoothGrid.TwoLines(g, content, customer.Name, customer.Phone.Length > 0 ? customer.Phone : "Telefon yok", Subtle);
                return true;
            case 1:
                Write(g, customer.Last is { } last ? Local(last).ToString("d MMMM yyyy, HH:mm", Turkish) : "—", Body(10),
                      customer.Last is null ? Subtle : Theme.Text, content);
                return true;
            default:
                if (customer.Balance > 0) Write(g, Money(customer.Balance), Head(11), Danger, content, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                else SmoothGrid.Pill(g, content, "Borcu yok", Success, SuccessSoft, TextFormatFlags.Right);
                return true;
        }
    }
}

internal sealed class CustomerEditDialog : Dialog
{
    public CustomerEditDialog(Market market, Customer? customer, string name = "")
        : base(customer is null ? "Yeni müşteri" : "Müşteriyi düzenle", "Veresiye hesabı açılacak müşterinin bilgileri.", 420)
    {
        var fullName = Field("Ad soyad", customer?.Name ?? name, placeholder: "Örn. Ahmet Yılmaz");
        var phone = Field("Telefon", customer?.Phone ?? "", "İsteğe bağlı", "05xx xxx xx xx");
        fullName.Box.MaxLength = 100;
        phone.Box.MaxLength = 30;
        Action(customer is null ? "Müşteriyi kaydet" : "Kaydet", Tone.Primary, () =>
        {
            if (fullName.Value.Trim().Length == 0) { Fail("Müşteri adını yazın.", fullName); return false; }
            SavedId = market.SaveCustomer(customer?.Id, fullName.Value, phone.Value);
            return true;
        });
        Dismiss();
        Shown += (_, _) => fullName.Box.Focus();
    }

    public int SavedId { get; private set; }
}

internal sealed class CollectDialog : Dialog
{
    public CollectDialog(Market market, Customer customer)
        : base("Tahsilat al", customer.Name, 460)
    {
        var balance = market.Balance(customer.Id);
        var due = new Card { BackColor = DangerSoft, Border = null, Radius = S(6), Width = ContentWidth, Height = S(74), Margin = new(0, 0, 0, S(16)) };
        due.Paint += (_, e) =>
        {
            Write(e.Graphics, "GÜNCEL BORÇ", Head(9.5f), Danger, new Rectangle(S(18), 0, due.Width, due.Height));
            Write(e.Graphics, Money(balance), Head(20), Danger, new Rectangle(0, 0, due.Width - S(18), due.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };
        Stack.Controls.Add(due);
        var amount = Field("Alınan tutar (₺)", balance.ToString("N2", Turkish), size: 14);
        amount.Margin = new(0, S(6), 0, S(10));
        var quick = new FlowLayoutPanel { Width = ContentWidth, Height = S(40), WrapContents = false, Margin = new(0, 0, 0, S(14)) };
        foreach (var value in new[] { balance, 50m, 100m, 200m, 500m }.Where(v => v <= balance).Distinct().Take(5))
        {
            var button = new RoundButton(value == balance ? "Borcun tamamı" : Money(value).Replace(",00", ""), Tone.Outline)
            {
                Tall = S(36), Margin = new(0, 0, S(8), 0), Focusable = false, Font = Semi(9.5f)
            };
            button.Click += (_, _) => { amount.Value = value.ToString("N2", Turkish); amount.Box.Focus(); amount.Box.SelectAll(); };
            quick.Controls.Add(button);
        }
        Stack.Controls.Add(quick);
        Caption("Ödeme şekli");
        var method = new Segmented("Nakit", "Kart / POS") { Margin = new(0, S(6), 0, S(8)) };
        Stack.Controls.Add(method);
        var left = Note("", Muted, 10);
        void Update()
        {
            if (!TryMoney(amount.Value, out var paid)) { left.Text = "Tutarı kontrol edin."; left.ForeColor = Muted; return; }
            left.Text = paid > balance ? "Tutar borçtan fazla olamaz." : $"Kalan borç: {Money(balance - paid)}";
            left.ForeColor = paid > balance ? Danger : balance - paid == 0 ? Success : Theme.Text;
        }
        amount.Box.TextChanged += (_, _) => Update();
        Update();
        Action("Tahsilatı kaydet", Tone.Success, () =>
        {
            if (!TryMoney(amount.Value, out var paid) || paid <= 0) { Fail("Geçerli bir tutar girin.", amount); return false; }
            Remaining = market.Collect(customer.Id, paid, method.Selected == 0 ? Market.Cash : Market.Card);
            Amount = paid;
            return true;
        }, Glyphs.Check);
        Dismiss();
        Shown += (_, _) => { amount.Box.Focus(); amount.Box.SelectAll(); };
    }

    public decimal Amount { get; private set; }
    public decimal Remaining { get; private set; }
}

internal sealed class CustomerDialog : Dialog
{
    private readonly Market market;
    private readonly Customer customer;
    private readonly SmoothGrid grid;
    private readonly Label balanceLabel;
    private List<CustomerEntry> entries = [];

    public CustomerDialog(Market market, Customer customer)
        : base(customer.Name, customer.Phone.Length > 0 ? customer.Phone : "Hesap dökümü", 780)
    {
        this.market = market;
        this.customer = customer;
        balanceLabel = Ui.Label("", Head(13), Danger);
        balanceLabel.Margin = new(0, 0, 0, S(12));
        Stack.Controls.Add(balanceLabel);
        grid = new SmoothGrid { Dock = DockStyle.None, Width = ContentWidth, Height = Room(S(380), S(330)), Margin = new(0, 0, 0, S(8)), Passive = true, Name = "ledger-grid" };
        grid.Add("Tarih", 0, 160);
        grid.Add("İşlem", 150);
        grid.Add("Borç", 0, 110, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Ödeme", 0, 110, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Bakiye", 0, 120, DataGridViewContentAlignment.MiddleRight);
        grid.RowTemplate.Height = S(42);
        grid.EmptyText = "Henüz hareket yok";
        grid.PaintContent = PaintRow;
        Stack.Controls.Add(grid);
        var collect = new RoundButton("Tahsilat al", Tone.Success, Glyphs.Lira) { Tall = S(42), Margin = new(S(10), 0, 0, 0) };
        collect.Click += (_, _) =>
        {
            using var dialog = new CollectDialog(market, customer);
            if (Present(dialog, this) == DialogResult.OK) Reload();
        };
        var print = new RoundButton("Yazdır", Tone.Outline, Glyphs.Print) { Tall = S(42), Margin = new(S(10), 0, 0, 0), Focusable = false };
        print.Click += (_, _) => Receipts.Print(this, $"Hesap dökümü - {customer.Name}", Receipts.Statement(customer, entries, market.Balance(customer.Id)));
        Footer.Controls.Add(collect);
        Footer.Controls.Add(print);
        Dismiss("Kapat");
        Reload();
    }

    private void Reload()
    {
        entries = market.Entries(customer.Id);
        var balance = market.Balance(customer.Id);
        balanceLabel.Text = balance > 0 ? $"Güncel borç: {Money(balance)}" : "Borcu yok";
        balanceLabel.ForeColor = balance > 0 ? Danger : Success;
        grid.Reload(entries.Count);
    }

    private bool PaintRow(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= entries.Count || e.Graphics is not { } g) return false;
        var entry = entries[e.RowIndex];
        bool purchase = entry.Kind == Market.Purchase;
        var right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
        switch (e.ColumnIndex)
        {
            case 0:
                Write(g, Local(entry.At).ToString("d MMM yyyy, HH:mm", Turkish), Num(10), Theme.Text, content);
                return true;
            case 1:
                Write(g, purchase ? $"Satış #{entry.SaleId}" : $"Tahsilat ({entry.Method})", Semi(10), Ink, content);
                return true;
            case 2:
                Write(g, purchase ? Money(entry.Amount) : "", Num(10.5f), Danger, content, right);
                return true;
            case 3:
                Write(g, purchase ? "" : Money(entry.Amount), Num(10.5f), Success, content, right);
                return true;
            default:
                Write(g, Money(entry.Balance), Head(10.5f), Ink, content, right);
                return true;
        }
    }
}

internal sealed class CustomerPickDialog : Dialog
{
    private readonly Market market;
    private readonly InputField search;
    private readonly SmoothGrid grid;
    private readonly Label preview;
    private readonly decimal total;
    private List<Customer> customers = [];
    private List<Customer> shown = [];

    public CustomerPickDialog(Market market, decimal total)
        : base("Veresiyeye yaz", $"{Money(total)} tutarındaki satış seçtiğiniz müşterinin hesabına borç olarak yazılır.", 560)
    {
        this.market = market;
        this.total = total;
        search = new InputField("Müşteri ara", Glyphs.Search) { Width = ContentWidth, Margin = new(0, 0, 0, S(10)), Name = "pick-search" };
        Stack.Controls.Add(search);
        grid = new SmoothGrid { Dock = DockStyle.None, Width = ContentWidth, Height = Room(S(290), S(380)), Margin = new(0, 0, 0, S(10)), Name = "pick-grid" };
        grid.Add("Müşteri", 200);
        grid.Add("Borç", 0, 150, DataGridViewContentAlignment.MiddleRight);
        grid.ColumnHeadersVisible = false;
        grid.RowTemplate.Height = S(50);
        grid.EmptyGlyph = Glyphs.People;
        grid.PaintContent = PaintRow;
        grid.RowChosen += _ => AcceptButton?.PerformClick();
        grid.SelectionChanged += (_, _) => UpdatePreview();
        Stack.Controls.Add(grid);
        preview = Ui.Label("", Semi(10.5f), Ink);
        preview.MaximumSize = new(ContentWidth, 0);
        preview.Margin = new(0, 0, 0, S(4));
        Stack.Controls.Add(preview);
        Action("Hesaba yaz", Tone.Primary, () =>
        {
            if (Selected is not { } customer) { Fail("Listeden bir müşteri seçin ya da yeni müşteri ekleyin."); return false; }
            CustomerId = customer.Id;
            CustomerName = customer.Name;
            return true;
        }, Glyphs.Check);
        Dismiss();
        var add = new RoundButton("Yeni müşteri", Tone.Ghost, Glyphs.Add) { Tall = S(42), Margin = Padding.Empty, Focusable = false, Font = Semi(9.5f) };
        add.Click += (_, _) =>
        {
            using var dialog = new CustomerEditDialog(market, null, search.Value.Trim());
            if (Present(dialog, this) != DialogResult.OK) return;
            search.Value = "";
            Reload(dialog.SavedId);
        };
        Footer.Controls.Add(add);
        search.Box.TextChanged += (_, _) => Filter(Selected?.Id);
        search.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Down or Keys.Up) || shown.Count == 0) return;
            grid.Pick(Math.Clamp(grid.Selected + (e.KeyCode == Keys.Down ? 1 : -1), 0, shown.Count - 1));
            e.Handled = e.SuppressKeyPress = true;
        };
        Reload(null);
        Shown += (_, _) => search.Box.Focus();
    }

    public int CustomerId { get; private set; }
    public string CustomerName { get; private set; } = "";
    private Customer? Selected => grid.Selected >= 0 && grid.Selected < shown.Count ? shown[grid.Selected] : null;

    private void Reload(int? select)
    {
        customers = market.Customers();
        Filter(select);
    }

    private void Filter(int? keep)
    {
        string query = Market.Fold(search.Value);
        shown = customers.Where(c => query.Length == 0 || Market.Fold(c.Name).Contains(query, StringComparison.Ordinal) ||
                                     c.Phone.Contains(search.Value.Trim(), StringComparison.Ordinal))
                         .OrderBy(c => Market.Fold(c.Name).StartsWith(query, StringComparison.Ordinal) ? 0 : 1)
                         .ToList();
        int index = keep is { } id ? shown.FindIndex(c => c.Id == id) : -1;
        grid.Reload(shown.Count, index >= 0 ? index : shown.Count > 0 ? 0 : -1);
        grid.EmptyText = customers.Count == 0 ? "Henüz müşteri yok\n\"Yeni müşteri\" ile ekleyin." : "Bu isimde müşteri yok\n\"Yeni müşteri\" ile ekleyebilirsiniz.";
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        preview.Text = Selected is { } customer
            ? $"{customer.Name}  ·  borç {Money(customer.Balance)} → {Money(customer.Balance + total)}"
            : "Müşteri seçilmedi.";
        preview.ForeColor = Selected is null ? Muted : Ink;
    }

    private bool PaintRow(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= shown.Count || e.Graphics is not { } g) return false;
        var customer = shown[e.RowIndex];
        if (e.ColumnIndex == 0)
            SmoothGrid.TwoLines(g, content, customer.Name, customer.Phone.Length > 0 ? customer.Phone : "Telefon yok", Subtle);
        else if (customer.Balance > 0)
            Write(g, Money(customer.Balance), Num(10.5f), Danger, content, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        else
            Write(g, "Borcu yok", Body(9.5f), Success, content, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        return true;
    }
}
