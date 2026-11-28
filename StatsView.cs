using static MarketDesk.Theme;

namespace MarketDesk;

internal sealed class StatsView : View
{
    private static readonly string[] Ranges = ["Son 7 gün", "Son 30 gün", "Son 90 gün", "Bu yıl"];
    private static readonly string[] Weekdays = ["Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz"];
    private readonly Segmented range = new(Ranges) { Name = "stats-range" };
    private readonly KpiTile daily = new("Günlük ortalama ciro", Glyphs.Trend, Primary, PrimarySoft);
    private readonly KpiTile best = new("En iyi gün", Glyphs.Calendar, Accent, AccentSoft);
    private readonly KpiTile basket = new("Sepet başına ürün", Glyphs.Bag, Charcoal, Hover);
    private readonly KpiTile margin = new("Brüt kâr", Glyphs.Tag, Success, SuccessSoft);
    private readonly RankList byProfit = new() { Name = "stats-profit", BarColor = Success, EmptyText = "Alış fiyatı girilen ürün satışı yok" };
    private readonly RankList payments = new() { Name = "stats-payments", BarColor = Charcoal };
    private readonly CardHeader profitHeader = new("En çok kâr getirenler");
    private readonly KpiTile cancel = new("İptal oranı", Glyphs.Close, Danger, DangerSoft);
    private readonly RankList byQuantity = new() { Name = "stats-quantity" };
    private readonly RankList byRevenue = new() { Name = "stats-revenue", BarColor = Accent };
    private readonly BarChart hours = new() { Dock = DockStyle.Fill };
    private readonly BarChart weekdays = new() { Dock = DockStyle.Fill };
    private readonly RankList runningOut = new() { Name = "stats-running-out", BarColor = Danger, EmptyText = "Yakında tükenecek ürün görünmüyor" };
    private readonly RankList idle = new() { Name = "stats-idle", BarColor = Subtle, EmptyText = "Bu dönemde satılmayan ürün yok" };
    private readonly CardHeader quantityHeader = new("En çok satanlar");
    private readonly CardHeader revenueHeader = new("En çok ciro getirenler");
    private readonly CardHeader runningHeader = new("Yakında tükenecekler");
    private readonly CardHeader idleHeader = new("Satılmayan ürünler");
    private readonly Panel body = new() { Location = Point.Empty };
    private string subheading = "";

    public StatsView(MainWindow shell) : base(shell)
    {
        range.Selected = 1;
        range.Changed += (_, _) => Shell.Run(Reload);
        var hourHeader = new CardHeader("Saatlere göre satış") { Detail = "Toplam ciro" };
        var dayHeader = new CardHeader("Haftanın günleri") { Detail = "Gün başına ortalama ciro" };
        hours.EmptyText = weekdays.EmptyText = "Bu dönemde satış yok";
        quantityHeader.Detail = "Satış adedine göre";
        revenueHeader.Detail = "Tutara göre";
        runningHeader.Detail = "Mevcut stok ÷ günlük satış hızı";
        idleHeader.Detail = "Stok değerine göre";
        profitHeader.Detail = "Satış fiyatı − alış fiyatı";
        var paymentHeader = new CardHeader("Ödeme türleri") { Detail = "Ciro dağılımı" };
        Kit.Compose(body,
            Tiles.Row(daily, best, margin, basket, cancel), Ui.Gap(20),
            Pair(Section(quantityHeader, byQuantity), Section(revenueHeader, byRevenue), 420), Ui.Gap(20),
            Pair(Section(profitHeader, byProfit), Section(runningHeader, runningOut), 420), Ui.Gap(20),
            Pair(Section(hourHeader, hours), Section(dayHeader, weekdays), 330), Ui.Gap(20),
            Pair(Section(idleHeader, idle), Section(paymentHeader, payments), 420));
        body.Height = S(112 + 20 + 420 + 20 + 420 + 20 + 330 + 20 + 420) + S(8);
        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(body);
        scroller.Resize += (_, _) => body.Width = Math.Max(S(600), scroller.ClientSize.Width);
        Controls.Add(scroller);
    }

    public override string Heading => "İstatistikler";
    public override string Subheading => subheading;
    public override Control[] Actions => [range];
    public int RangeIndex { get => range.Selected; set => range.Selected = value; }
    public RankList TopByQuantity => byQuantity;
    public RankList TopByRevenue => byRevenue;
    public RankList RunningOut => runningOut;
    public RankList Idle => idle;
    public RankList TopByProfit => byProfit;
    public RankList Payments => payments;

    private static Card Section(CardHeader header, Control content)
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = Pad(10, 6, 12, 14) };
        Kit.Compose(card, header, Ui.Gap(4), content);
        return card;
    }

    private static TableLayoutPanel Pair(Control left, Control right, int height)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(height), ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        row.ColumnStyles.Add(new(SizeType.Percent, 50));
        row.ColumnStyles.Add(new(SizeType.Percent, 50));
        row.RowStyles.Add(new(SizeType.Percent, 100));
        left.Margin = new(0, 0, S(10), 0);
        right.Margin = new(S(10), 0, 0, 0);
        row.Controls.Add(left, 0, 0);
        row.Controls.Add(right, 1, 0);
        return row;
    }

    public override void Activate() => Reload();

    public void Reload()
    {
        var today = Now.Date;
        var to = today.AddDays(1);
        var from = range.Selected switch
        {
            0 => to.AddDays(-7),
            2 => to.AddDays(-90),
            3 => new DateTime(today.Year, 1, 1),
            _ => to.AddDays(-30)
        };
        int span = Math.Max(1, (int)(to - from).TotalDays);
        var report = Market.Reports(Market.Utc(from), Market.Utc(to));
        var stats = Market.ProductStats(Market.Utc(from), Market.Utc(to));
        var sales = report.Completed.Select(s => (Time: Local(s.Time), s.Total)).ToList();
        subheading = $"{from.ToString("d MMMM yyyy", Turkish)} – {today.ToString("d MMMM yyyy", Turkish)}  ·  {Theme.Count(report.Count)} satış, {Money(report.Total)} ciro";
        Shell.UpdateHeader(this);

        daily.Value = Money(decimal.Round(report.Total / span, 2));
        daily.Note = $"{Theme.Count(span)} günde toplam {Money(report.Total)}";
        var bestDay = sales.GroupBy(s => s.Time.Date).Select(g => (Day: g.Key, Total: g.Sum(s => s.Total))).OrderByDescending(d => d.Total).FirstOrDefault();
        best.Value = sales.Count == 0 ? "—" : Money(bestDay.Total);
        best.Note = sales.Count == 0 ? "Bu dönemde satış yok" : bestDay.Day.ToString("d MMMM dddd", Turkish);
        long pieces = stats.Sum(s => s.Quantity);
        basket.Value = report.Count == 0 ? "—" : (pieces / (decimal)report.Count).ToString("0.0", Turkish) + " adet";
        basket.Note = $"Ortalama sepet {Money(report.Average)}";
        int all = report.Sales.Count;
        cancel.Value = all == 0 ? "—" : "%" + (report.CancelledCount * 100m / all).ToString("0.0", Turkish);
        cancel.Note = $"{Theme.Count(report.CancelledCount)} iptal / {Theme.Count(all)} satış";
        cancel.NoteColor = report.CancelledCount > 0 ? Danger : Muted;
        if (report.HasProfit)
        {
            margin.Value = Money(report.Profit);
            margin.Note = report.Total > 0 ? $"Marj %{(report.Profit / report.Total * 100).ToString("0.#", Turkish)}" : "";
            margin.NoteColor = report.Profit >= 0 ? Success : Danger;
        }
        else
        {
            margin.Value = "—";
            margin.Note = "Alış fiyatı girilince hesaplanır";
            margin.NoteColor = Muted;
        }
        var earners = stats.Where(s => s.Profit is > 0).OrderByDescending(s => s.Profit).Take(8).ToList();
        decimal topProfit = earners.Count == 0 ? 1 : earners.Max(s => s.Profit!.Value);
        byProfit.SetRows(earners.Select(s => (s.Product.Name,
            $"{Money(s.Profit!.Value)}  ·  %{(s.Revenue > 0 ? s.Profit.Value / s.Revenue * 100 : 0).ToString("0", Turkish)}",
            (double)(s.Profit.Value / topProfit))));
        payments.SetRows(new[] { (Market.Cash, report.Cash), (Market.Card, report.Card), (Market.Credit, report.Credit) }
            .Where(p => report.Total > 0)
            .Select(p => (p.Item1, $"{Money(p.Item2)}  ·  %{(p.Item2 / report.Total * 100).ToString("0", Turkish)}", (double)(p.Item2 / report.Total))));

        var sold = stats.Where(s => s.Quantity > 0).ToList();
        long topQuantity = sold.Count == 0 ? 1 : sold.Max(s => s.Quantity);
        decimal topRevenue = sold.Count == 0 ? 1 : Math.Max(0.01m, sold.Max(s => s.Revenue));
        byQuantity.SetRows(sold.OrderByDescending(s => s.Quantity).ThenByDescending(s => s.Revenue).Take(8)
            .Select(s => (s.Product.Name, $"{Theme.Count(s.Quantity)} adet", s.Quantity / (double)topQuantity)));
        byRevenue.SetRows(sold.OrderByDescending(s => s.Revenue).Take(8)
            .Select(s => (s.Product.Name, Money(s.Revenue), (double)(s.Revenue / topRevenue))));

        int firstHour = sales.Count == 0 ? 8 : Math.Min(8, sales.Min(s => s.Time.Hour));
        int lastHour = sales.Count == 0 ? 22 : Math.Max(22, sales.Max(s => s.Time.Hour));
        hours.SetBars(Enumerable.Range(firstHour, lastHour - firstHour + 1).Select(hour =>
        {
            var slice = sales.Where(s => s.Time.Hour == hour).ToList();
            decimal sum = slice.Sum(s => s.Total);
            return ($"{hour:00}", $"{hour:00}:00 – {(hour + 1) % 24:00}:00  ·  {Money(sum)}  ·  {slice.Count} satış", sum);
        }));
        var weekdayCounts = Enumerable.Range(0, span).Select(i => from.AddDays(i)).GroupBy(d => ((int)d.DayOfWeek + 6) % 7)
            .ToDictionary(g => g.Key, g => g.Count());
        weekdays.SetBars(Enumerable.Range(0, 7).Select(index =>
        {
            var slice = sales.Where(s => ((int)s.Time.DayOfWeek + 6) % 7 == index).ToList();
            int occurrences = Math.Max(1, weekdayCounts.GetValueOrDefault(index));
            decimal average = decimal.Round(slice.Sum(s => s.Total) / occurrences, 2);
            return (Weekdays[index], $"{Weekdays[index]}  ·  ortalama {Money(average)}  ·  {slice.Count} satış", average);
        }));

        var forecast = sold.Where(s => s.Product.Stock > 0)
            .Select(s => (Stat: s, Days: s.Product.Stock / (s.Quantity / (double)span)))
            .Where(item => item.Days <= 30)
            .OrderBy(item => item.Days).Take(8).ToList();
        runningOut.SetRows(forecast.Select(item => (item.Stat.Product.Name,
            item.Days < 1 ? "1 günden az" : $"≈ {Math.Floor(item.Days):0} gün  ·  {Theme.Count(item.Stat.Product.Stock)} adet",
            1 - Math.Min(item.Days, 30) / 30)));
        var unsold = stats.Where(s => s.Quantity == 0).OrderByDescending(s => s.Product.Price * s.Product.Stock).ThenBy(s => s.Product.Name).Take(8).ToList();
        decimal topValue = unsold.Count == 0 ? 1 : Math.Max(0.01m, unsold.Max(s => s.Product.Price * s.Product.Stock));
        idle.SetRows(unsold.Select(s => (s.Product.Name,
            s.Product.Stock == 0 ? "Stok yok" : $"{Theme.Count(s.Product.Stock)} adet  ·  {Money(s.Product.Price * s.Product.Stock)}",
            (double)(s.Product.Price * s.Product.Stock / topValue))));
    }
}
