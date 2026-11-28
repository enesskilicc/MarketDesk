using Npgsql;
using static MarketDesk.Theme;

namespace MarketDesk;

internal class Dialog : Form
{
    private readonly Label error;
    private bool ready;

    public Dialog(string title, string subtitle = "", int width = 460)
    {
        ContentWidth = S(width) - S(56);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Surface;
        ForeColor = Ink;
        Font = Body(10);
        KeyPreview = true;
        ResizeRedraw = true;
        Text = title;
        Stack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Location = new(S(28), S(24)),
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Surface
        };
        Controls.Add(Stack);
        var heading = Ui.Label(title, Head(16), Ink);
        heading.MaximumSize = new(ContentWidth - S(44), 0);
        heading.Margin = new(0, 0, 0, S(subtitle.Length > 0 ? 4 : 16));
        Stack.Controls.Add(heading);
        if (subtitle.Length > 0)
        {
            var sub = Ui.Label(subtitle, Body(10), Muted);
            sub.MaximumSize = new(ContentWidth, 0);
            sub.Margin = new(0, 0, 0, S(18));
            Stack.Controls.Add(sub);
        }
        var close = new RoundButton("", Tone.Ghost, Glyphs.Close) { Tall = S(34), GlyphSize = 10, Focusable = false };
        close.Location = new(S(width) - S(16) - S(34), S(16));
        close.Click += (_, _) => { DialogResult = DialogResult.Cancel; };
        Controls.Add(close);
        close.BringToFront();
        Footer = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Width = ContentWidth, Height = S(44),
            Margin = new(0, S(12), 0, 0), Padding = Padding.Empty
        };
        error = Ui.Label("", Semi(9.5f), Danger);
        error.MaximumSize = new(ContentWidth, 0);
        error.Margin = new(0, S(2), 0, S(4));
        error.Visible = false;
    }

    protected FlowLayoutPanel Stack { get; }
    protected FlowLayoutPanel Footer { get; }
    protected int ContentWidth { get; }
    public string ErrorText => error.Visible ? error.Text : "";

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.RoundCorners(Handle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Line);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnLoad(EventArgs e)
    {
        if (!ready)
        {
            ready = true;
            Stack.Controls.Add(error);
            Stack.Controls.Add(Footer);
        }
        Fit();
        var anchor = Owner is { } owner ? owner.Bounds : Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new(anchor.Left + (anchor.Width - Width) / 2, anchor.Top + Math.Max(0, (anchor.Height - Height) / 2));
        base.OnLoad(e);
    }

    protected void Fit()
    {
        var size = Stack.GetPreferredSize(new Size(ContentWidth, 0));
        Stack.Size = new(ContentWidth, size.Height);
        ClientSize = new(ContentWidth + S(56), size.Height + S(48));
    }

    protected static int Room(int preferred, int reserved) =>
        Math.Clamp((Screen.PrimaryScreen?.WorkingArea.Height ?? 900) - reserved, Math.Min(S(160), preferred), preferred);

    protected void Recenter()
    {
        var anchor = Owner is { } owner ? owner.Bounds : Screen.FromControl(this).WorkingArea;
        Location = new(anchor.Left + (anchor.Width - Width) / 2, anchor.Top + Math.Max(0, (anchor.Height - Height) / 2));
    }

    protected void Fail(string message, params InputField[] fields)
    {
        error.Text = message;
        error.Visible = true;
        foreach (var field in fields) field.Invalid = true;
        if (fields.Length > 0) fields[0].Box.Focus();
        if (ready) Fit();
    }

    protected void ClearError()
    {
        if (!error.Visible) return;
        error.Visible = false;
        if (ready) Fit();
    }

    protected Label Caption(string text, int top = 0)
    {
        var label = Ui.Label(text, Semi(9.5f), Theme.Text);
        label.Margin = new(0, S(top), 0, 0);
        Stack.Controls.Add(label);
        return label;
    }

    protected Label Note(string text, Color? color = null, float size = 9)
    {
        var label = Ui.Label(text, Body(size), color ?? Muted);
        label.MaximumSize = new(ContentWidth, 0);
        label.Margin = new(0, S(4), 0, S(14));
        Stack.Controls.Add(label);
        return label;
    }

    protected InputField Field(string caption, string value = "", string hint = "", string placeholder = "", float size = 10.5f)
    {
        Caption(caption);
        var input = new InputField(placeholder, "", size) { Width = ContentWidth };
        input.Margin = new(0, S(6), 0, hint.Length > 0 ? 0 : S(16));
        input.Value = value;
        input.Box.TextChanged += (_, _) => ClearError();
        Stack.Controls.Add(input);
        if (hint.Length > 0) Note(hint);
        return input;
    }

    protected RoundButton Action(string text, Tone tone, Func<bool> run, string glyph = "")
    {
        var button = new RoundButton(text, tone, glyph) { Margin = new(S(10), 0, 0, 0), Tall = S(42) };
        button.Click += (_, _) =>
        {
            try { if (run()) DialogResult = DialogResult.OK; }
            catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or NpgsqlException)
            {
                Fail(failure is NpgsqlException ? "Veritabanına kaydedilemedi. Bağlantıyı kontrol edin." : failure.Message);
            }
        };
        Footer.Controls.Add(button);
        AcceptButton = button;
        return button;
    }

    protected RoundButton Dismiss(string text = "Vazgeç")
    {
        var button = new RoundButton(text, Tone.Secondary) { Margin = new(S(10), 0, 0, 0), Tall = S(42), DialogResult = DialogResult.Cancel };
        Footer.Controls.Add(button);
        CancelButton = button;
        return button;
    }

    protected static void NextOnEnter(InputField field, Control next)
    {
        field.Box.PreviewKeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) e.IsInputKey = true; };
        field.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            next.Focus();
        };
    }

    public static DialogResult Present(Form dialog, Form? owner)
    {
        if (owner is null || !owner.Visible) return dialog.ShowDialog();
        if (owner is Dialog || owner.Modal) return dialog.ShowDialog(owner);
        using var scrim = new Form
        {
            FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            BackColor = Night, Opacity = 0.42, Bounds = owner.RectangleToScreen(owner.ClientRectangle)
        };
        scrim.Show(owner);
        var result = dialog.ShowDialog(scrim);
        owner.Activate();
        return result;
    }
}

internal sealed class ConfirmDialog : Dialog
{
    public ConfirmDialog(string title, string message, string confirm, Tone tone = Tone.Primary, string cancel = "Vazgeç")
        : base(title, message, 440)
    {
        Action(confirm, tone, () => true);
        Dismiss(cancel);
    }
}

internal sealed class ProductDialog : Dialog
{
    public ProductDialog(Market market, Product? product, string barcode = "", string subtitle = "", int initial = 0)
        : base(product is null ? "Yeni ürün" : "Ürünü düzenle",
               subtitle.Length > 0 ? subtitle : product is null ? "Ürünü kaydedin, hemen satışa hazır olsun." : product.Name)
    {
        var name = Field("Ürün adı", product?.Name ?? "", placeholder: "Örn. Ekmek, Süt 1 L");
        var code = Field("Barkod", product?.Barcode ?? barcode, "İsteğe bağlı. Barkod okuyucuyla okutabilirsiniz.", "Barkod yoksa boş bırakın");
        var price = Field("Satış fiyatı (₺)", product is null ? "" : product.Price.ToString("N2", Turkish), placeholder: "0,00");
        var cost = Field("Alış fiyatı (₺)", product?.Cost is { } known ? known.ToString("N2", Turkish) : "", "", "İsteğe bağlı, kâr hesabı için");
        cost.Margin = new(0, S(6), 0, 0);
        var margin = Note("", Muted);
        void UpdateMargin()
        {
            if (cost.Value.Trim().Length == 0) { margin.Text = "Boş bırakılabilir. Girilirse raporlarda kâr gösterilir."; margin.ForeColor = Muted; return; }
            if (!TryMoney(price.Value, out var sell) || !TryMoney(cost.Value, out var buy)) { margin.Text = "Fiyatları kontrol edin."; margin.ForeColor = Muted; return; }
            decimal gain = sell - buy;
            margin.Text = $"Birim kâr: {Money(gain)}" + (sell > 0 ? $"  ·  Marj %{(gain / sell * 100).ToString("0.#", Turkish)}" : "");
            margin.ForeColor = gain > 0 ? Success : gain == 0 ? Muted : Danger;
        }
        price.Box.TextChanged += (_, _) => UpdateMargin();
        cost.Box.TextChanged += (_, _) => UpdateMargin();
        UpdateMargin();
        var stock = product is null ? Field("Başlangıç stoku (adet)", initial.ToString(), "Rafta şu an kaç adet var?") : null;
        name.Box.MaxLength = 150;
        code.Box.MaxLength = 64;
        NextOnEnter(code, price.Box);
        Action(product is null ? "Ürünü kaydet" : "Değişiklikleri kaydet", Tone.Primary, () =>
        {
            if (name.Value.Trim().Length == 0) { Fail("Ürün adını yazın.", name); return false; }
            if (!TryMoney(price.Value, out var amount)) { Fail("Geçerli bir satış fiyatı girin. Örn. 12,50", price); return false; }
            decimal? buy = null;
            if (cost.Value.Trim().Length > 0)
            {
                if (!TryMoney(cost.Value, out var parsed)) { Fail("Geçerli bir alış fiyatı girin ya da boş bırakın.", cost); return false; }
                buy = parsed;
            }
            int opening = 0;
            if (stock is not null && !TryQuantity(stock.Value, out opening)) { Fail("Stok adedi 0 veya daha büyük bir tam sayı olmalı.", stock); return false; }
            SavedId = market.Save(product?.Id, name.Value, code.Value, amount, opening, buy);
            return true;
        });
        Dismiss();
        Shown += (_, _) => name.Box.Focus();
    }

    public int SavedId { get; private set; }
}

internal sealed class StockDialog : Dialog
{
    public StockDialog(Market market, Product product, bool count, int suggest = 0)
        : base(count ? "Stok sayımı" : "Stok girişi", product.Name, 420)
    {
        var current = Ui.Label($"Sistemdeki stok: {Theme.Count(product.Stock)} adet", Semi(10.5f), Ink);
        current.Margin = new(0, 0, 0, S(16));
        Stack.Controls.Add(current);
        var input = Field(count ? "Saydığınız adet" : "Gelen adet", count ? product.Stock.ToString() : suggest > 0 ? suggest.ToString() : "",
                          placeholder: count ? "" : "Örn. 24", size: 13);
        var preview = Note("", Muted, 10);
        preview.Margin = new(0, 0, 0, S(6));
        void Update()
        {
            if (!TryQuantity(input.Value, out int value)) { preview.Text = count ? "Rafta saydığınız toplam adedi girin." : "Tedarikçiden gelen adedi girin."; preview.ForeColor = Muted; return; }
            if (count)
            {
                int diff = value - product.Stock;
                preview.Text = diff == 0 ? "Fark yok, stok doğru." : $"Fark: {(diff > 0 ? "+" : "−")}{Theme.Count(Math.Abs(diff))} adet";
                preview.ForeColor = diff == 0 ? Success : diff > 0 ? Primary : Warning;
            }
            else
            {
                preview.Text = $"Yeni stok: {Theme.Count(product.Stock + (long)value)} adet";
                preview.ForeColor = value > 0 ? Success : Muted;
            }
        }
        input.Box.TextChanged += (_, _) => Update();
        Update();
        Action(count ? "Sayımı kaydet" : "Stoğa ekle", count ? Tone.Primary : Tone.Success, () =>
        {
            if (!TryQuantity(input.Value, out int value) || (!count && value == 0))
            {
                Fail(count ? "Sayım sonucu 0 veya daha büyük bir tam sayı olmalı." : "Gelen adet 1 veya daha büyük olmalı.", input);
                return false;
            }
            if (count) { market.Count(product.Id, value); NewStock = value; }
            else NewStock = market.Receive(product.Id, value);
            return true;
        }, count ? Glyphs.Check : Glyphs.Add);
        Dismiss();
        Shown += (_, _) => { input.Box.Focus(); input.Box.SelectAll(); };
    }

    public int NewStock { get; private set; }
}

internal sealed class CashDialog : Dialog
{
    public CashDialog(decimal total) : base("Nakit ödeme", "Müşteriden aldığınız tutarı girin; para üstü otomatik hesaplanır.", 480)
    {
        Total = total;
        var due = new Card { BackColor = Hex(0xF7F8FA), Border = null, Width = ContentWidth, Height = S(78), Margin = new(0, 0, 0, S(18)) };
        due.Paint += (_, e) =>
        {
            Write(e.Graphics, "Ödenecek tutar", Semi(9.5f), Muted, new Rectangle(S(18), 0, due.Width, due.Height));
            Write(e.Graphics, Money(total), Semi(20), Ink, new Rectangle(0, 0, due.Width - S(18), due.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };
        Stack.Controls.Add(due);
        var received = Field("Alınan tutar (₺)", "", placeholder: total.ToString("N2", Turkish), size: 14);
        received.Margin = new(0, S(6), 0, S(10));
        var quick = new FlowLayoutPanel { Width = ContentWidth, Height = S(40), WrapContents = false, Margin = new(0, 0, 0, S(16)) };
        foreach (var amount in Suggestions(total))
        {
            var label = amount == total ? "Tam tutar" : Money(amount).Replace(",00", "");
            var button = new RoundButton(label, Tone.Outline) { Tall = S(36), Margin = new(0, 0, S(8), 0), Focusable = false, Font = Semi(9.5f) };
            button.Click += (_, _) => { received.Value = amount.ToString("N2", Turkish); received.Box.Focus(); received.Box.SelectAll(); };
            quick.Controls.Add(button);
        }
        Stack.Controls.Add(quick);
        var change = new Card { BackColor = SuccessSoft, Border = null, Width = ContentWidth, Height = S(70), Margin = new(0, 0, 0, S(4)) };
        string changeTitle = "Para üstü", changeValue = Money(0);
        Color changeColor = Success;
        change.Paint += (_, e) =>
        {
            Write(e.Graphics, changeTitle, Semi(10.5f), changeColor, new Rectangle(S(18), 0, change.Width, change.Height));
            Write(e.Graphics, changeValue, Semi(20), changeColor, new Rectangle(0, 0, change.Width - S(18), change.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };
        Stack.Controls.Add(change);
        Received = total;
        bool Valid()
        {
            if (received.Value.Trim().Length == 0) { Received = total; return true; }
            if (!TryMoney(received.Value, out var value)) return false;
            Received = value;
            return value >= total;
        }
        void Update()
        {
            bool parsed = received.Value.Trim().Length == 0 || TryMoney(received.Value, out _);
            bool ok = Valid();
            changeTitle = !parsed ? "Tutarı kontrol edin" : ok ? "Para üstü" : "Eksik tutar";
            changeValue = !parsed ? "–" : Money(Math.Abs(Received - total));
            changeColor = ok ? Success : Danger;
            change.BackColor = ok ? SuccessSoft : DangerSoft;
            change.Invalidate();
        }
        received.Box.TextChanged += (_, _) => Update();
        Action("Satışı tamamla", Tone.Success, () =>
        {
            if (Valid()) return true;
            Fail(TryMoney(received.Value, out _) ? "Alınan tutar sepet toplamından az." : "Geçerli bir tutar girin. Örn. 200", received);
            return false;
        }, Glyphs.Check);
        Dismiss();
        Shown += (_, _) => received.Box.Focus();
    }

    public decimal Total { get; }
    public decimal Received { get; private set; }

    public static List<decimal> Suggestions(decimal total)
    {
        List<decimal> result = [total];
        foreach (var step in new[] { 10m, 20m, 50m, 100m, 200m, 500m })
        {
            var value = Math.Ceiling(total / step) * step;
            if (value > total && !result.Contains(value)) result.Add(value);
        }
        return result.Take(5).ToList();
    }
}

internal sealed class SaleDialog : Dialog
{
    public SaleDialog(Market market, SaleDetail detail)
        : base($"Satış #{detail.Sale.Id}",
               $"{Local(detail.Sale.Time).ToString("d MMMM yyyy, HH:mm", Turkish)}  ·  {detail.Sale.Payment}" +
               (detail.Sale.Customer.Length > 0 ? $" · {detail.Sale.Customer}" : "") +
               (detail.Sale.Cancelled ? "  ·  İptal edildi" : ""), 560)
    {
        var grid = new SmoothGrid { Dock = DockStyle.None, Width = ContentWidth, Margin = new(0, 0, 0, S(14)), Passive = true };
        grid.Add("Ürün", 160);
        grid.Add("Adet", 50, 0, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Birim", 80, 0, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Tutar", 90, 0, DataGridViewContentAlignment.MiddleRight);
        grid.RowTemplate.Height = S(42);
        grid.CellValueNeeded += (_, e) =>
        {
            var line = detail.Lines[e.RowIndex];
            e.Value = e.ColumnIndex switch
            {
                0 => line.Name,
                1 => Theme.Count(line.Quantity),
                2 => Money(line.Price),
                _ => Money(line.Amount)
            };
        };
        grid.Height = grid.ColumnHeadersHeight + grid.RowTemplate.Height * Math.Clamp(detail.Lines.Count, 1, 7) + 2;
        grid.Reload(detail.Lines.Count);
        grid.ClearSelection();
        Stack.Controls.Add(grid);
        void Row(string label, string value, Font font, Color color)
        {
            var row = new Panel { Width = ContentWidth, Height = S(30), Margin = Padding.Empty };
            row.Paint += (_, e) =>
            {
                Write(e.Graphics, label, Body(10), Muted, new Rectangle(S(14), 0, row.Width, row.Height));
                Write(e.Graphics, value, font, color, new Rectangle(0, 0, row.Width - S(14), row.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            };
            Stack.Controls.Add(row);
        }
        if (detail.Sale.Discount > 0)
        {
            Row("Ara toplam", Money(detail.Subtotal), Num(10.5f), Theme.Text);
            Row("İndirim", "−" + Money(detail.Sale.Discount), Num(10.5f), Danger);
        }
        Row("Toplam", Money(detail.Sale.Total), Head(15), detail.Sale.Cancelled ? Subtle : Ink);
        if (detail.Received is { } cash)
        {
            Row("Alınan", Money(cash), Num(10.5f), Theme.Text);
            Row("Para üstü", Money(cash - detail.Sale.Total), Num(10.5f), Theme.Text);
        }
        if (!detail.Sale.Cancelled)
        {
            var cancel = Action("Satışı iptal et", Tone.DangerSoft, () =>
            {
                using var confirm = new ConfirmDialog("Satış iptal edilsin mi?",
                    $"Satış #{detail.Sale.Id} iptal edilir, ürünler stoğa geri eklenir ve tutar raporlardan düşülür." +
                    (market.DayClosed(Local(detail.Sale.Time).Date) ? " Bu günün gün sonu alınmış; gün sonu kaydı değişmez." : ""),
                    "Evet, iptal et", Tone.Danger);
                if (Present(confirm, this) != DialogResult.OK) return false;
                market.Cancel(detail.Sale.Id);
                Cancelled = true;
                return true;
            }, Glyphs.Delete);
            AcceptButton = null;
        }
        var print = new RoundButton("Yazdır", Tone.Outline, Glyphs.Print) { Tall = S(42), Margin = new(S(10), 0, 0, 0), Focusable = false };
        print.Click += (_, _) => Receipts.Print(this, $"Fiş #{detail.Sale.Id}", Receipts.Sale(detail));
        Footer.Controls.Add(print);
        Dismiss("Kapat");
    }

    public bool Cancelled { get; private set; }
}

internal sealed class DiscountDialog : Dialog
{
    public DiscountDialog(decimal subtotal, decimal value, bool percent)
        : base("İndirim", $"Sepet tutarı {Money(subtotal)}. İndirimi tutar ya da yüzde olarak girin.", 440)
    {
        var mode = new Segmented("Tutar (₺)", "Yüzde (%)") { Margin = new(0, 0, 0, S(14)), Name = "discount-mode" };
        if (percent) mode.Selected = 1;
        Stack.Controls.Add(mode);
        var input = Field("İndirim", value > 0 ? value.ToString(percent ? "0.##" : "N2", Turkish) : "", size: 14);
        input.Margin = new(0, S(6), 0, S(10));
        var quick = new FlowLayoutPanel { Width = ContentWidth, Height = S(40), WrapContents = false, Margin = new(0, 0, 0, S(12)) };
        foreach (var rate in new[] { 5, 10, 15, 20, 25 })
        {
            var button = new RoundButton($"%{rate}", Tone.Outline) { Tall = S(36), Margin = new(0, 0, S(8), 0), Focusable = false, Font = Semi(9.5f) };
            button.Click += (_, _) => { mode.Selected = 1; input.Value = rate.ToString(); input.Box.Focus(); input.Box.SelectAll(); };
            quick.Controls.Add(button);
        }
        Stack.Controls.Add(quick);
        var preview = Note("", Muted, 10.5f);
        bool Read(out decimal amount, out decimal entered)
        {
            amount = 0;
            if (!TryMoney(input.Value, out entered) || entered <= 0) return false;
            if (mode.Selected == 1) { if (entered > 100) return false; amount = decimal.Round(subtotal * entered / 100, 2); }
            else { if (entered > subtotal) return false; amount = entered; }
            return true;
        }
        void Update()
        {
            if (input.Value.Trim().Length == 0) { preview.Text = "İndirim tutarını ya da yüzdesini yazın."; preview.ForeColor = Muted; return; }
            if (!Read(out var amount, out _)) { preview.Text = mode.Selected == 1 ? "Yüzde 1 ile 100 arasında olmalı." : "İndirim sepet tutarını aşamaz."; preview.ForeColor = Danger; return; }
            preview.Text = $"İndirim {Money(amount)}  ·  Yeni toplam {Money(subtotal - amount)}";
            preview.ForeColor = Success;
        }
        input.Box.TextChanged += (_, _) => Update();
        mode.Changed += (_, _) => Update();
        Update();
        Action("İndirimi uygula", Tone.Primary, () =>
        {
            if (!Read(out _, out var entered)) { Fail("Geçerli bir indirim girin.", input); return false; }
            Value = entered;
            Percent = mode.Selected == 1;
            return true;
        }, Glyphs.Check);
        Dismiss();
        if (value > 0)
        {
            var remove = new RoundButton("İndirimi kaldır", Tone.Ghost, Glyphs.Delete) { Tall = S(42), Margin = Padding.Empty, Focusable = false, Font = Semi(9.5f) };
            remove.Click += (_, _) => { Value = 0; Percent = false; DialogResult = DialogResult.OK; };
            Footer.Controls.Add(remove);
        }
        Shown += (_, _) => { input.Box.Focus(); input.Box.SelectAll(); };
    }

    public decimal Value { get; private set; }
    public bool Percent { get; private set; }
}

internal sealed class ConnectionDialog : Dialog
{
    public ConnectionDialog(string? current, string? problem = null)
        : base("Veritabanı bağlantısı",
               problem ?? "MarketDesk verileri PostgreSQL'de saklar. Bağlantı bilgilerini bir kez girmeniz yeterli.", 480)
    {
        var builder = new NpgsqlConnectionStringBuilder();
        try { if (!string.IsNullOrWhiteSpace(current)) builder.ConnectionString = current; }
        catch (ArgumentException) { }
        var host = Field("Sunucu", builder.Host ?? "localhost");
        var port = Field("Port", builder.Port.ToString());
        var database = Field("Veritabanı adı", builder.Database ?? "marketdesk", "Yoksa otomatik oluşturulur.");
        var user = Field("Kullanıcı adı", builder.Username ?? "postgres");
        var password = Field("Şifre", builder.Password ?? "");
        password.Box.UseSystemPasswordChar = true;
        Action("Bağlan ve kaydet", Tone.Primary, () =>
        {
            if (!int.TryParse(port.Value, out int number) || number is < 1 or > 65535) { Fail("Port 1 ile 65535 arasında olmalı.", port); return false; }
            if (host.Value.Trim().Length == 0 || database.Value.Trim().Length == 0 || user.Value.Trim().Length == 0)
            {
                Fail("Sunucu, veritabanı ve kullanıcı adı boş olamaz.");
                return false;
            }
            var target = new NpgsqlConnectionStringBuilder
            {
                Host = host.Value.Trim(), Port = number, Database = database.Value.Trim(),
                Username = user.Value.Trim(), Password = password.Value, Timeout = 5
            };
            Cursor = Cursors.WaitCursor;
            try
            {
                Connection = Settings.Prepare(target);
                Settings.Save(Connection);
                return true;
            }
            catch (Exception failure) when (failure is NpgsqlException or IOException or UnauthorizedAccessException or TimeoutException)
            {
                Fail(Settings.Explain(failure));
                return false;
            }
            finally { Cursor = Cursors.Default; }
        }, Glyphs.Check);
        Dismiss();
        ShowInTaskbar = true;
        Shown += (_, _) => (password.Value.Length == 0 ? password : host).Box.Focus();
    }

    public string Connection { get; private set; } = "";
}
