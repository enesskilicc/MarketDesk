using System.Text;
using static MarketDesk.Theme;

namespace MarketDesk;

internal sealed class DayEndsView : View
{
    private List<DayEnd> days = [];
    private readonly KpiTile last = new("Son gün sonu", Glyphs.Receipt, Primary, PrimarySoft);
    private readonly KpiTile month = new("Bu ay", Glyphs.Calendar, Accent, AccentSoft);
    private readonly KpiTile average = new("Günlük ortalama", Glyphs.Trend, Charcoal, Hover);
    private readonly KpiTile best = new("En iyi gün", Glyphs.Chart, Success, SuccessSoft);
    private readonly SmoothGrid grid = new() { Name = "dayend-grid" };
    private readonly CardHeader header = new("Gün sonu kayıtları");
    private readonly RoundButton export;

    public DayEndsView(MainWindow shell) : base(shell)
    {
        export = new RoundButton("Dışa aktar", Tone.Outline, Glyphs.Export) { Focusable = false, Margin = Padding.Empty };
        export.Click += (_, _) => Shell.Run(Export);
        var tiles = Tiles.Row(last, month, average, best);
        grid.Add("Tarih", 150);
        grid.Add("Satış", 0, 80, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Nakit", 0, 130, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Kart / POS", 0, 130, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Veresiye", 0, 120, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Toplam", 0, 140, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Brüt kâr", 0, 120, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Alındı", 0, 200, DataGridViewContentAlignment.MiddleRight);
        grid.EmptyGlyph = Glyphs.Receipt;
        grid.EmptyText = "Henüz gün sonu yok\nİlk gün sonu bu gece 00:00'da otomatik alınacak.";
        grid.PaintContent = PaintRow;
        grid.RowChosen += row => Shell.Run(() => Open(row));
        var hint = Ui.Label("Fiş ayrıntısı için güne çift tıklayın", Body(9.5f), Muted);
        header.Controls.Add(hint);
        var card = new Card { Dock = DockStyle.Fill, Padding = Pad(10, 6, 10, 10) };
        Kit.Compose(card, header, grid);
        Kit.Compose(this, tiles, Ui.Gap(20), card);
    }

    public override string Heading => "Gün sonları";
    public override string Subheading => "Her gece 00:00'da otomatik alınır. Uygulama kapalıysa ilk açılışta eksik günler tamamlanır.";
    public override Control[] Actions => [export];
    public IReadOnlyList<DayEnd> Days => days;

    public override void Activate() => Reload();

    public void Reload()
    {
        days = Market.DayEnds();
        grid.Reload(days.Count, days.Count > 0 ? 0 : -1);
        header.Detail = days.Count == 0 ? "" : $"{Theme.Count(days.Count)} gün";
        if (days.Count == 0)
        {
            foreach (var tile in new[] { last, month, average, best }) { tile.Value = "—"; tile.Note = ""; }
            last.Note = "Bu gece 00:00'da alınacak";
            return;
        }
        var latest = days[0];
        last.Value = latest.Day.ToString("d MMMM ddd", Turkish);
        last.Note = $"{Money(latest.Total)}  ·  {(latest.Late ? "açılışta alındı" : "00:00'da alındı")}";
        var now = Now;
        var thisMonth = days.Where(d => d.Day.Year == now.Year && d.Day.Month == now.Month).ToList();
        month.Value = Money(thisMonth.Sum(d => d.Total));
        month.Note = $"{Theme.Count(thisMonth.Count)} gün sonu, {Theme.Count(thisMonth.Sum(d => d.Sales))} satış";
        var recent = days.Take(30).ToList();
        average.Value = Money(decimal.Round(recent.Average(d => d.Total), 2));
        average.Note = $"Son {recent.Count} gün sonuna göre";
        var top = days.MaxBy(d => d.Total)!;
        best.Value = Money(top.Total);
        best.Note = top.Day.ToString("d MMMM yyyy, dddd", Turkish);
    }

    private void Open(int row)
    {
        if (row >= days.Count) return;
        using var dialog = new DayEndDialog(Market, days[row]);
        Present(dialog);
    }

    private void Export()
    {
        if (days.Count == 0)
        {
            Shell.Notify("Dışa aktarılacak gün sonu yok.", true);
            return;
        }
        using var dialog = new SaveFileDialog
        {
            Filter = "Excel için CSV (*.csv)|*.csv", FileName = $"MarketDesk-gun-sonlari-{Now:yyyy-MM-dd}.csv",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(Shell) != DialogResult.OK) return;
        string A(decimal value) => value.ToString("0.00", Turkish);
        var text = new StringBuilder("Tarih;Satış;İptal;Satılan ürün;Nakit;Kart / POS;Veresiye;İndirim;Toplam;Veresiye tahsilatı;Kasadaki nakit;Brüt kâr;Alınma zamanı\r\n");
        foreach (var d in days)
            text.Append($"{d.Day:dd.MM.yyyy};{d.Sales};{d.Cancelled};{d.Items};{A(d.Cash)};{A(d.Card)};{A(d.Credit)};{A(d.Discount)};" +
                        $"{A(d.Total)};{A(d.Collected)};{A(d.Drawer)};{(d.Profit is { } p ? A(p) : "")};{Local(d.ClosedAt):dd.MM.yyyy HH:mm}\r\n");
        File.WriteAllText(dialog.FileName, text.ToString(), new UTF8Encoding(true));
        Shell.Notify($"{Path.GetFileName(dialog.FileName)} kaydedildi.");
    }

    private bool PaintRow(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= days.Count || e.Graphics is not { } g) return false;
        var day = days[e.RowIndex];
        var right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
        bool empty = day.Sales == 0;
        switch (e.ColumnIndex)
        {
            case 0:
                Write(g, day.Day.ToString("d MMMM yyyy", Turkish), Semi(10), Ink, content with { Width = S(150) });
                Write(g, day.Day.ToString("dddd", Turkish), Body(9.5f), Muted, content with { X = content.X + S(150), Width = content.Width - S(150) });
                return true;
            case 1:
                Write(g, Theme.Count(day.Sales), Num(10.5f), empty ? Subtle : Ink, content, right);
                return true;
            case 2:
                Write(g, Money(day.Cash), Num(10.5f), empty ? Subtle : Theme.Text, content, right);
                return true;
            case 3:
                Write(g, Money(day.Card), Num(10.5f), empty ? Subtle : Theme.Text, content, right);
                return true;
            case 4:
                Write(g, day.Credit == 0 ? "—" : Money(day.Credit), Num(10.5f), day.Credit == 0 ? Subtle : Danger, content, right);
                return true;
            case 5:
                Write(g, Money(day.Total), Head(10.5f), empty ? Subtle : Ink, content, right);
                return true;
            case 6:
                Write(g, day.Profit is { } gain ? Money(gain) : "—", Num(10.5f), day.Profit is null ? Subtle : Success, content, right);
                return true;
            default:
                if (day.Late) SmoothGrid.Pill(g, content, $"Açılışta · {Local(day.ClosedAt):d MMM HH:mm}", Warning, WarningSoft, TextFormatFlags.Right);
                else SmoothGrid.Pill(g, content, "00:00 otomatik", Success, SuccessSoft, TextFormatFlags.Right);
                return true;
        }
    }
}

internal sealed class DayEndDialog : Dialog
{
    public DayEndDialog(Market market, DayEnd day)
        : base($"Gün sonu · {day.Day.ToString("d MMMM yyyy", Turkish)}",
               day.Day.ToString("dddd", Turkish) + "  ·  " +
               (day.Late ? $"Uygulama kapalı olduğu için {Local(day.ClosedAt).ToString("d MMMM HH:mm", Turkish)} açılışında alındı" : "00:00'da otomatik alındı"), 960)
    {
        string Span() => day.FirstSale is { } first && day.LastSale is { } lastSale
            ? $"{Local(first):HH:mm} – {Local(lastSale):HH:mm}" : "—";
        (string Label, string Value, bool Strong)?[] lines =
        [
            ("Satış", Theme.Count(day.Sales), false),
            ("İptal edilen", Theme.Count(day.Cancelled), false),
            ("Satılan ürün", $"{Theme.Count(day.Items)} adet", false),
            ("İlk / son satış", Span(), false),
            null,
            ("Nakit", Money(day.Cash), false),
            ("Kart / POS", Money(day.Card), false),
            ("Veresiye", Money(day.Credit), false),
            ("Verilen indirim", Money(day.Discount), false),
            ("Ortalama sepet", Money(day.Average), false),
            null,
            ("TOPLAM CİRO", Money(day.Total), true),
            null,
            ("Veresiye tahsilatı", Money(day.Collected), false),
            ("Kasadaki nakit", Money(day.Drawer), false),
            ("Brüt kâr", day.Profit is { } gain ? Money(gain) : "Alış fiyatı yok", false)
        ];
        int line = S(28), height = S(36) + lines.Sum(item => item is null ? S(16) : item.Value.Strong ? S(42) : line);
        var body = new Panel { Width = ContentWidth, Height = height, Margin = new(0, 0, 0, S(8)) };
        var receipt = new Panel { Dock = DockStyle.Left, Width = S(400) };
        var side = new Panel { Dock = DockStyle.Fill, Padding = new(S(24), 0, 0, 0) };
        body.Controls.Add(side);
        body.Controls.Add(receipt);
        receipt.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.Clear(Surface);
            var paper = new Rectangle(0, 0, receipt.Width, receipt.Height);
            using (var brush = new SolidBrush(Hex(0xFBF6EC))) g.FillRectangle(brush, paper);
            Kit.Zigzag(g, paper.Left, paper.Right, 0, Line);
            Kit.Zigzag(g, paper.Left, paper.Right, paper.Bottom - S(5), Line);
            int y = S(18);
            foreach (var item in lines)
            {
                if (item is null)
                {
                    using var pen = new Pen(Line) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                    g.DrawLine(pen, paper.Left + S(20), y + S(8), paper.Right - S(20), y + S(8));
                    y += S(16);
                    continue;
                }
                var (label, value, strong) = item.Value;
                int h = strong ? S(42) : line;
                var row = new Rectangle(paper.Left + S(24), y, paper.Width - S(48), h);
                Write(g, label, strong ? Head(12) : Body(10), strong ? Ink : Theme.Text, row);
                Write(g, value, strong ? Head(17) : Num(10.5f), Ink, row, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                y += h;
            }
        };
        Stack.Controls.Add(body);
        var items = market.DayEndItems(day.Day);
        var caption = Ui.Label("ÜRÜN SATIŞLARI", Head(9.5f), Muted);
        caption.Dock = DockStyle.Top;
        caption.Padding = new(0, 0, 0, S(6));
        var grid = new SmoothGrid { Passive = true, EmptyText = "Bu gün satış yok" };
        grid.Add("Ürün", 160);
        grid.Add("Adet", 0, 80, DataGridViewContentAlignment.MiddleRight);
        grid.Add("Tutar", 0, 120, DataGridViewContentAlignment.MiddleRight);
        grid.RowTemplate.Height = S(36);
        grid.CellValueNeeded += (_, e) =>
        {
            var item = items[e.RowIndex];
            e.Value = e.ColumnIndex switch { 0 => item.Name, 1 => Theme.Count(item.Quantity), _ => Money(item.Revenue) };
        };
        Kit.Compose(side, caption, grid);
        grid.Reload(items.Count);
        grid.ClearSelection();
        var print = new RoundButton("Yazdır", Tone.Outline, Glyphs.Print) { Tall = S(42), Margin = new(S(10), 0, 0, 0), Focusable = false };
        print.Click += (_, _) => Receipts.Print(this, $"Gün sonu {day.Day:dd.MM.yyyy}", Receipts.DayEnd(day, items));
        Footer.Controls.Add(print);
        Dismiss("Kapat");
    }
}

internal static class Tiles
{
    public static TableLayoutPanel Row(params KpiTile[] tiles)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(112), ColumnCount = tiles.Length, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < tiles.Length; i++) row.ColumnStyles.Add(new(SizeType.Percent, 100f / tiles.Length));
        row.RowStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < tiles.Length; i++)
        {
            tiles[i].Dock = DockStyle.Fill;
            tiles[i].Margin = new(i == 0 ? 0 : S(8), 0, i == tiles.Length - 1 ? 0 : S(8), 0);
            row.Controls.Add(tiles[i], i, 0);
        }
        return row;
    }
}
