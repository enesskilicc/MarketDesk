using static MarketDesk.Theme;

namespace MarketDesk;

internal sealed class ImportDialog : Dialog
{
    private readonly Market market;
    private readonly SmoothGrid grid;
    private readonly Label file;
    private readonly Label summary;
    private readonly Toggle stock;
    private readonly RoundButton run;
    private readonly Control[] preview;
    private List<ImportRow> rows = [];
    private List<ImportItem> errors = [];
    private List<ImportItem> items = [];

    public ImportDialog(Market market)
        : base("Excel'den ürün yükle",
               "Ürünlerinizi Excel'de hazırlayın, tek seferde yükleyin. Barkodu (barkod yoksa adı) aynı olan ürünler güncellenir, diğerleri yeni ürün olarak eklenir.", 880)
    {
        this.market = market;
        AllowDrop = true;
        var products = market.Products();

        var guide = new Card { BackColor = Hex(0xF7F2E8), Border = null, Radius = S(6), Width = ContentWidth, Height = S(84), Margin = new(0, 0, 0, S(16)) };
        guide.Paint += (_, e) =>
        {
            var g = e.Graphics;
            int column = (guide.Width - S(36)) / 3;
            string[] steps =
            [
                products.Count > 0 ? "Ürün listenizi indirin" : "Şablonu indirin",
                "Ürün adı ve satış fiyatı zorunlu; barkod ve stok isteğe bağlı",
                "Dosyayı seçin, önizlemeyi kontrol edip yükleyin"
            ];
            for (int i = 0; i < steps.Length; i++)
            {
                int x = S(18) + i * column;
                var badge = new Rectangle(x, S(18), S(24), S(24));
                Theme.Fill(g, badge, S(4), Charcoal);
                Write(g, (i + 1).ToString(), Head(10), Surface, badge, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, steps[i], Body(9.5f), new Rectangle(x + S(34), S(16), column - S(44), S(54)), Theme.Text,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        };
        Stack.Controls.Add(guide);

        var buttons = new FlowLayoutPanel { Width = ContentWidth, Height = S(44), WrapContents = false, Margin = new(0, 0, 0, S(14)) };
        var pick = new RoundButton("Dosya seç", Tone.Primary, Glyphs.Folder) { Tall = S(42), Margin = new(0, 0, S(10), 0), Name = "import-pick" };
        var download = new RoundButton(products.Count > 0 ? "Ürün listesini indir" : "Şablonu indir", Tone.Outline, Glyphs.Export)
        {
            Tall = S(42), Margin = new(0, 0, S(14), 0), Focusable = false
        };
        file = Ui.Label(".xlsx veya .csv dosyasını seçin ya da bu pencereye sürükleyin", Body(9.5f), Muted);
        file.Margin = new(0, S(12), 0, 0);
        buttons.Controls.AddRange([pick, download, file]);
        Stack.Controls.Add(buttons);
        pick.Click += (_, _) => Choose();
        download.Click += (_, _) => Download(products);

        summary = Ui.Label("", Head(11), Ink);
        summary.Margin = new(0, S(2), 0, S(10));
        grid = new SmoothGrid { Dock = DockStyle.None, Width = ContentWidth, Height = Room(S(330), S(580)), Margin = new(0, 0, 0, S(12)), Name = "import-grid" };
        grid.Add("Satır", 0, 70);
        grid.Add("Ürün", 160);
        grid.Add("Barkod", 0, 150);
        grid.Add("Fiyat", 0, 110, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Stok", 0, 80, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Durum", 150);
        grid.RowTemplate.Height = S(40);
        grid.PaintContent = PaintRow;
        stock = new Toggle("Mevcut ürünlerin stoğunu dosyadaki adetle değiştir (sayım olarak kaydedilir)") { Margin = new(0, 0, 0, S(4)) };
        stock.Changed += (_, _) => Replan();
        var note = Ui.Label("Kapalıyken mevcut ürünlerde yalnızca ad, barkod ve fiyat güncellenir; stok adetleri değişmez. Hatalı satırlar atlanır.", Body(9), Muted);
        note.MaximumSize = new(ContentWidth, 0);
        note.Margin = new(0, 0, 0, S(4));
        preview = [summary, grid, stock, note];
        foreach (var part in preview)
        {
            part.Visible = false;
            Stack.Controls.Add(part);
        }

        run = Action("Yükle", Tone.Primary, Commit, Glyphs.Upload);
        run.Enabled = false;
        run.Name = "import-run";
        Dismiss();
        DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) LoadFile(paths[0]);
        };
    }

    public int Added { get; private set; }
    public int Updated { get; private set; }
    public IReadOnlyList<ImportItem> Items => items;
    public bool UpdateStock { get => stock.On; set => stock.On = value; }

    private void Choose()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Excel veya CSV (*.xlsx;*.csv)|*.xlsx;*.csv|Excel çalışma kitabı (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) LoadFile(dialog.FileName);
    }

    private void Download(IReadOnlyList<Product> products)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Excel çalışma kitabı (*.xlsx)|*.xlsx",
            FileName = products.Count > 0 ? $"MarketDesk-urunler-{Now:yyyy-MM-dd}.xlsx" : "MarketDesk-urun-sablonu.xlsx",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            ProductSheet.Template(dialog.FileName, products);
            file.Text = $"{Path.GetFileName(dialog.FileName)} kaydedildi. Düzenleyip buradan yükleyin.";
            file.ForeColor = Success;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Fail("Dosya kaydedilemedi. Excel'de açıksa kapatıp tekrar deneyin.");
        }
    }

    public void LoadFile(string path)
    {
        try
        {
            (rows, errors) = ProductSheet.Parse(Sheets.Read(path));
            file.Text = Path.GetFileName(path);
            file.ForeColor = Ink;
            ClearError();
            Replan();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException)
        {
            rows = [];
            errors = [];
            items = [];
            foreach (var part in preview) part.Visible = false;
            run.Enabled = false;
            Fail(error switch
            {
                InvalidDataException => error.Message,
                IOException => "Dosya açılamadı. Excel'de açıksa kapatıp tekrar deneyin.",
                _ => "Dosya okunamadı. .xlsx veya .csv dosyası seçin."
            });
            Recenter();
        }
    }

    private void Replan()
    {
        if (rows.Count == 0 && errors.Count == 0 && items.Count == 0) return;
        var plan = Market.Plan(rows, market.Products(), stock.On);
        items = errors.Concat(plan.Where(item => item.Action == ImportAction.Error))
                      .OrderBy(item => item.Line)
                      .Concat(plan.Where(item => item.Action != ImportAction.Error))
                      .ToList();
        int add = items.Count(i => i.Action == ImportAction.Add), update = items.Count(i => i.Action == ImportAction.Update),
            same = items.Count(i => i.Action == ImportAction.Same), bad = items.Count(i => i.Action == ImportAction.Error);
        List<string> parts = [];
        if (add > 0) parts.Add($"{Theme.Count(add)} yeni ürün");
        if (update > 0) parts.Add($"{Theme.Count(update)} güncelleme");
        if (same > 0) parts.Add($"{Theme.Count(same)} değişiklik yok");
        if (bad > 0) parts.Add($"{Theme.Count(bad)} hatalı satır");
        summary.Text = parts.Count == 0 ? "Dosyada ürün satırı bulunamadı." : string.Join("  ·  ", parts);
        grid.Reload(items.Count, items.Count > 0 ? 0 : -1);
        run.Text = add + update > 0 ? $"{Theme.Count(add + update)} ürünü yükle" : "Yükle";
        run.Enabled = add + update > 0;
        bool first = !summary.Visible;
        foreach (var part in preview) part.Visible = true;
        Fit();
        if (first) Recenter();
    }

    private bool Commit()
    {
        var valid = rows.Where(row => items.Any(item => item.Line == row.Line && item.Action is ImportAction.Add or ImportAction.Update)).ToList();
        if (valid.Count == 0) return false;
        Cursor = Cursors.WaitCursor;
        try { (Added, Updated) = market.Import(valid, stock.On); }
        finally { Cursor = Cursors.Default; }
        return true;
    }

    private bool PaintRow(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= items.Count || e.Graphics is not { } g) return false;
        var item = items[e.RowIndex];
        var muted = item.Action == ImportAction.Same ? Muted : Ink;
        var right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
        switch (e.ColumnIndex)
        {
            case 0:
                Write(g, item.Line.ToString(), Num(9.5f), Muted, content);
                return true;
            case 1:
                Write(g, item.Name.Length > 0 ? item.Name : "—", Semi(9.5f), muted, content);
                return true;
            case 2:
                Write(g, item.Barcode.Length > 0 ? item.Barcode : "—", Num(9.5f), item.Barcode.Length > 0 ? Theme.Text : Subtle, content);
                return true;
            case 3:
                Write(g, item.Price is { } price ? Money(price) : "—", Num(10), muted, content, right);
                return true;
            case 4:
                Write(g, item.Stock is { } count ? Theme.Count(count) : "—", Num(10), muted, content, right);
                return true;
            default:
                var (fore, back) = item.Action switch
                {
                    ImportAction.Add => (Success, SuccessSoft),
                    ImportAction.Update => (AccentDark, AccentSoft),
                    ImportAction.Error => (Danger, DangerSoft),
                    _ => (Muted, Hex(0xF1ECE3))
                };
                SmoothGrid.Pill(g, content, item.Note, fore, back, TextFormatFlags.Left);
                return true;
        }
    }
}
