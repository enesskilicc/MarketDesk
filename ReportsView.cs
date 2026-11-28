using System.Text;
using static MarketDesk.Theme;

namespace MarketDesk;

internal static class Csv
{
    private static string Cell(string value) =>
        value.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    private static string Amount(decimal value) => value.ToString("0.00", Turkish);

    public static string Sales(IEnumerable<Sale> sales)
    {
        var text = new StringBuilder("Satış no;Tarih;Saat;Ödeme;Müşteri;İndirim;Tutar;Durum\r\n");
        foreach (var sale in sales)
        {
            var time = Local(sale.Time);
            text.Append($"{sale.Id};{time:dd.MM.yyyy};{time:HH:mm};{Cell(sale.Payment)};{Cell(sale.Customer)};{Amount(sale.Discount)};{Amount(sale.Total)};{(sale.Cancelled ? "İptal" : "Tamamlandı")}\r\n");
        }
        return text.ToString();
    }

    public static string Items(IEnumerable<SoldItem> items)
    {
        var text = new StringBuilder("Sıra;Ürün;Satılan adet;Tutar\r\n");
        int rank = 1;
        foreach (var item in items)
            text.Append($"{rank++};{Cell(item.Name)};{item.Quantity};{Amount(item.Revenue)}\r\n");
        return text.ToString();
    }
}

internal sealed class ReportsView : View
{
    private static readonly string[] PeriodNames = ["Bugün", "Dün", "Bu hafta", "Bu ay", "Geçen ay"];
    private readonly Segmented period = new(PeriodNames) { Name = "report-period" };
    private readonly RoundButton export;
    private readonly KpiTile revenue = new("Toplam ciro", Glyphs.Trend, Primary, PrimarySoft);
    private readonly KpiTile cash = new("Nakit", Glyphs.Lira, Success, SuccessSoft);
    private readonly KpiTile card = new("Kart / POS", Glyphs.Card, Charcoal, Hover);
    private readonly KpiTile credit = new("Veresiye", Glyphs.People, Danger, DangerSoft);
    private readonly KpiTile profit = new("Brüt kâr", Glyphs.Tag, Accent, AccentSoft);
    private readonly BarChart chart = new() { Dock = DockStyle.Fill };
    private readonly CardHeader chartHeader = new("Satış grafiği");
    private readonly Card chartCard;
    private readonly Segmented tabs = new("En çok satanlar", "Satış geçmişi") { Dock = DockStyle.Left, Name = "report-tabs" };
    private readonly Label hint = Ui.Label("", Body(9.5f), Muted);
    private readonly SmoothGrid ranking = new() { Name = "report-ranking" };
    private readonly SmoothGrid history = new() { Name = "report-history", Visible = false };
    private Report report = new([], []);
    private (DateTime From, DateTime To) range;
    private string subheading = "";

    public ReportsView(MainWindow shell) : base(shell)
    {
        export = new RoundButton("Dışa aktar", Tone.Outline, Glyphs.Export) { Focusable = false, Margin = new(S(12), 0, 0, 0) };
        export.Click += (_, _) => Shell.Run(Export);
        period.Changed += (_, _) => Shell.Run(Reload);

        var tiles = Tiles.Row(revenue, profit, cash, card, credit);

        chartCard = new Card { Dock = DockStyle.Top, Height = S(280), Padding = Pad(10, 6, 18, 12) };
        Kit.Compose(chartCard, chartHeader, chart);

        ranking.Add("#", 0, 64, DataGridViewContentAlignment.MiddleCenter);
        ranking.Add("Ürün", 130);
        ranking.Add("Satılan adet", 100);
        ranking.Add("Tutar", 0, 150, DataGridViewContentAlignment.MiddleRight);
        ranking.PaintContent = PaintRanking;
        ranking.EmptyText = "Bu dönemde satılan ürün yok";
        ranking.EmptyGlyph = Glyphs.Chart;

        history.Add("Satış", 0, 110);
        history.Add("Zaman", 100);
        history.Add("Ödeme", 90);
        history.Add("Durum", 90);
        history.Add("Tutar", 0, 150, DataGridViewContentAlignment.MiddleRight);
        history.PaintContent = PaintHistory;
        history.EmptyText = "Bu dönemde satış yok";
        history.EmptyGlyph = Glyphs.Receipt;
        history.RowChosen += row => Shell.Run(() => OpenSale(row));

        hint.Dock = DockStyle.Right;
        hint.AutoSize = false;
        hint.Width = S(320);
        hint.TextAlign = ContentAlignment.MiddleRight;
        hint.Padding = new(0, 0, S(8), 0);
        var toolbar = new Panel { Dock = DockStyle.Top, Height = S(40), Padding = Pad(4, 0, 4, 0) };
        Kit.Compose(toolbar, tabs, hint);
        tabs.Changed += (_, _) => ShowTab();

        var listCard = new Card { Dock = DockStyle.Fill, Padding = Pad(10, 14, 10, 10) };
        Kit.Compose(listCard, toolbar, Ui.Gap(10), ranking, history);
        Kit.Compose(this, tiles, Ui.Gap(20), chartCard, Ui.Gap(20), listCard);
        Resize += (_, _) => chartCard.Height = Math.Clamp((Height - S(132)) * 42 / 100, S(190), S(320));
        ShowTab();
    }

    public override string Heading => "Satış raporu";
    public override string Subheading => subheading;
    public override Control[] Actions => [period, export];
    public Report Current => report;
    public int PeriodIndex { get => period.Selected; set => period.Selected = value; }
    public int Tab { get => tabs.Selected; set => tabs.Selected = value; }

    public override void Activate() => Reload();

    private void ShowTab()
    {
        ranking.Visible = tabs.Selected == 0;
        history.Visible = tabs.Selected == 1;
        hint.Text = tabs.Selected == 1 ? "Ayrıntı ve iptal için satışa çift tıklayın" : "Satış adedine göre sıralı";
    }

    public void Reload()
    {
        var selected = (ReportPeriod)period.Selected;
        var now = Now;
        range = Market.Days(selected, now);
        report = Market.Reports(Market.Utc(range.From), Market.Utc(range.To));
        var (previousFrom, previousTo, comparison) = Previous(selected, now);
        var (previousTotal, _) = Market.Revenue(Market.Utc(previousFrom), Market.Utc(previousTo));

        revenue.Value = Money(report.Total);
        if (previousTotal > 0)
        {
            decimal change = (report.Total - previousTotal) / previousTotal * 100;
            revenue.Note = $"{(change >= 0 ? "▲" : "▼")} %{Math.Abs(change).ToString("0", Turkish)}  {comparison}";
            revenue.NoteColor = change >= 0 ? Success : Danger;
        }
        else
        {
            revenue.Note = $"{Theme.Count(report.Count)} satış  ·  ort. sepet {Money(report.Average)}";
            revenue.NoteColor = Muted;
        }
        string Share(decimal part) => report.Total > 0 ? $"Ciro payı %{(part / report.Total * 100).ToString("0", Turkish)}" : "Ciro payı —";
        cash.Value = Money(report.Cash);
        cash.Note = Share(report.Cash);
        card.Value = Money(report.Card);
        card.Note = Share(report.Card);
        credit.Value = Money(report.Credit);
        credit.Note = Share(report.Credit);
        if (report.HasProfit)
        {
            profit.Value = Money(report.Profit);
            profit.Note = report.Total > 0
                ? $"Marj %{(report.Profit / report.Total * 100).ToString("0.#", Turkish)}" + (report.Coverage < 0.999 ? $"  ·  alış fiyatı bilinen satış %{report.Coverage * 100:0}" : "")
                : "";
            profit.NoteColor = report.Profit >= 0 ? Success : Danger;
        }
        else
        {
            profit.Value = "—";
            profit.Note = "Ürünlere alış fiyatı girilince hesaplanır";
            profit.NoteColor = Muted;
        }

        bool hourly = selected is ReportPeriod.Today or ReportPeriod.Yesterday;
        chartHeader.Detail = hourly ? "Saatlik ciro" : "Günlük ciro";
        chart.SetBars(hourly ? Hourly() : Daily(selected == ReportPeriod.ThisWeek));
        ranking.Reload(report.Items.Count, report.Items.Count > 0 ? 0 : -1);
        history.Reload(report.Sales.Count, report.Sales.Count > 0 ? 0 : -1);
        subheading = Describe(selected);
        Shell.UpdateHeader(this);
    }

    private (DateTime From, DateTime To, string Label) Previous(ReportPeriod selected, DateTime now)
    {
        var (from, to) = range;
        var previous = selected switch
        {
            ReportPeriod.ThisWeek => from.AddDays(-7),
            ReportPeriod.ThisMonth or ReportPeriod.LastMonth => from.AddMonths(-1),
            _ => from.AddDays(-1)
        };
        bool running = now >= from && now < to;
        var end = running ? previous + (now - from) : from;
        string label = selected switch
        {
            ReportPeriod.Today => "dünün aynı saatine göre",
            ReportPeriod.Yesterday => "önceki güne göre",
            ReportPeriod.ThisWeek => "geçen haftanın aynı anına göre",
            ReportPeriod.ThisMonth => "geçen ayın aynı gününe göre",
            _ => "önceki aya göre"
        };
        return (previous, end, label);
    }

    private string Describe(ReportPeriod selected)
    {
        var (from, to) = range;
        var last = to.AddDays(-1);
        return selected switch
        {
            ReportPeriod.Today or ReportPeriod.Yesterday => from.ToString("d MMMM yyyy, dddd", Turkish),
            ReportPeriod.ThisWeek => from.Month == last.Month
                ? $"{from.Day} – {last.ToString("d MMMM yyyy", Turkish)}"
                : $"{from.ToString("d MMMM", Turkish)} – {last.ToString("d MMMM yyyy", Turkish)}",
            _ => from.ToString("MMMM yyyy", Turkish)
        };
    }

    private IEnumerable<(string, string, decimal)> Hourly()
    {
        var sales = report.Completed.Select(sale => (Time: Local(sale.Time), sale.Total)).ToList();
        int first = Math.Min(8, sales.Count > 0 ? sales.Min(sale => sale.Time.Hour) : 8);
        int last = Math.Max(22, sales.Count > 0 ? sales.Max(sale => sale.Time.Hour) : 22);
        for (int hour = first; hour <= last; hour++)
        {
            var slice = sales.Where(sale => sale.Time.Hour == hour).ToList();
            decimal sum = slice.Sum(sale => sale.Total);
            yield return ($"{hour:00}", $"{hour:00}:00 – {(hour + 1) % 24:00}:00  ·  {Money(sum)}  ·  {slice.Count} satış", sum);
        }
    }

    private IEnumerable<(string, string, decimal)> Daily(bool week)
    {
        var sales = report.Completed.Select(sale => (Day: Local(sale.Time).Date, sale.Total)).ToList();
        for (var day = range.From; day < range.To; day = day.AddDays(1))
        {
            var slice = sales.Where(sale => sale.Day == day).ToList();
            decimal sum = slice.Sum(sale => sale.Total);
            string label = week ? $"{day.ToString("ddd", Turkish)} {day.Day}" : day.Day.ToString();
            yield return (label, $"{day.ToString("d MMMM dddd", Turkish)}  ·  {Money(sum)}  ·  {slice.Count} satış", sum);
        }
    }

    private void OpenSale(int row)
    {
        if (row >= report.Sales.Count) return;
        var detail = Market.Detail(report.Sales[row].Id);
        using var dialog = new SaleDialog(Market, detail);
        if (Present(dialog) != DialogResult.OK || !dialog.Cancelled) return;
        Reload();
        Shell.RefreshToday();
        Shell.Notify($"Satış #{detail.Sale.Id} iptal edildi, ürünler stoğa geri eklendi.");
    }

    private void Export()
    {
        bool items = tabs.Selected == 0;
        if ((items ? report.Items.Count : report.Sales.Count) == 0)
        {
            Shell.Notify("Bu dönemde dışa aktarılacak kayıt yok.", true);
            return;
        }
        using var dialog = new SaveFileDialog
        {
            Filter = "Excel için CSV (*.csv)|*.csv",
            FileName = $"MarketDesk-{(items ? "en-cok-satanlar" : "satislar")}-{range.From:yyyy-MM-dd}.csv",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(Shell) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, items ? Csv.Items(report.Items) : Csv.Sales(report.Sales), new UTF8Encoding(true));
        Shell.Notify($"{Path.GetFileName(dialog.FileName)} kaydedildi.");
    }

    private bool PaintRanking(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= report.Items.Count || e.Graphics is not { } g) return false;
        var item = report.Items[e.RowIndex];
        switch (e.ColumnIndex)
        {
            case 0:
                var badge = new Rectangle(content.X + (content.Width - S(28)) / 2, content.Y + (content.Height - S(28)) / 2, S(28), S(28));
                Theme.Fill(g, badge, S(4), e.RowIndex < 3 ? AccentSoft : Hex(0xF1ECE3));
                Write(g, (e.RowIndex + 1).ToString(), Head(9.5f), e.RowIndex < 3 ? AccentDark : Muted, badge,
                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return true;
            case 1:
                Write(g, item.Name, Semi(10), Ink, content);
                return true;
            case 2:
                long max = Math.Max(1, report.Items.Max(i => i.Quantity));
                int label = S(84);
                var track = new Rectangle(content.X, content.Y + content.Height / 2 - S(4), Math.Max(S(20), content.Width - label - S(12)), S(8));
                Theme.Fill(g, track, S(4), Hex(0xEFE9DF));
                var bar = track with { Width = Math.Max(S(8), (int)(track.Width * (item.Quantity / (double)max))) };
                Theme.Fill(g, bar, S(4), Primary);
                Write(g, $"{Theme.Count(item.Quantity)} adet", Num(10), Theme.Text,
                      new Rectangle(content.Right - label, content.Y, label, content.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                return true;
            default:
                Write(g, Money(item.Revenue), Num(10.5f), Ink, content, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                return true;
        }
    }

    private bool PaintHistory(DataGridViewCellPaintingEventArgs e, Rectangle content)
    {
        if (e.RowIndex >= report.Sales.Count || e.Graphics is not { } g) return false;
        var sale = report.Sales[e.RowIndex];
        var fore = sale.Cancelled ? Subtle : Ink;
        bool sameDay = range.To - range.From <= TimeSpan.FromDays(1);
        switch (e.ColumnIndex)
        {
            case 0:
                Write(g, $"#{sale.Id}", Num(10.5f), fore, content);
                return true;
            case 1:
                Write(g, Local(sale.Time).ToString(sameDay ? "HH:mm" : "d MMM ddd, HH:mm", Turkish), Body(10), sale.Cancelled ? Subtle : Theme.Text, content);
                return true;
            case 2:
                var glyph = sale.Payment == Market.Cash ? Glyphs.Lira : sale.Payment == Market.Credit ? Glyphs.People : Glyphs.Card;
                Theme.Glyph(g, glyph, 10, sale.Cancelled ? Subtle : Muted, new Rectangle(content.X, content.Y, S(20), content.Height));
                Write(g, sale.Customer.Length > 0 ? $"{sale.Payment} · {sale.Customer}" : sale.Payment, Body(10), sale.Cancelled ? Subtle : Theme.Text, content with { X = content.X + S(28), Width = content.Width - S(28) });
                return true;
            case 3:
                if (sale.Cancelled) SmoothGrid.Pill(g, content, "İptal edildi", Danger, DangerSoft, TextFormatFlags.Left);
                else SmoothGrid.Pill(g, content, "Tamamlandı", Success, SuccessSoft, TextFormatFlags.Left);
                return true;
            default:
                Write(g, Money(sale.Total), sale.Cancelled ? Strike(10) : Num(10.5f), fore, content, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                return true;
        }
    }
}
