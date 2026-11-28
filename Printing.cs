using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using static MarketDesk.Theme;

namespace MarketDesk;

internal enum RowKind { Title, Subtitle, Text, Strong, Total, Rule, Gap, Note }

internal record ReceiptRow(string Left, string Right = "", RowKind Kind = RowKind.Text);

internal static class Receipts
{
    private const float PaperWidth = 72f;

    private static ReceiptRow Rule => new("", "", RowKind.Rule);
    private static ReceiptRow Gap => new("", "", RowKind.Gap);

    private static List<ReceiptRow> Head(string subtitle, string left, string right) =>
    [
        new("MarketDesk", "", RowKind.Title),
        new(subtitle, "", RowKind.Subtitle),
        Gap,
        new(left, right),
        Rule
    ];

    public static List<ReceiptRow> Sale(SaleDetail detail)
    {
        var sale = detail.Sale;
        var rows = Head("Bilgi fişi", Local(sale.Time).ToString("dd.MM.yyyy HH:mm", Turkish), $"Fiş #{sale.Id}");
        foreach (var line in detail.Lines)
            rows.Add(new($"{Theme.Count(line.Quantity)} x {line.Name}", Money(line.Amount)));
        rows.Add(Rule);
        if (sale.Discount > 0)
        {
            rows.Add(new("Ara toplam", Money(detail.Subtotal)));
            rows.Add(new("İndirim", "-" + Money(sale.Discount)));
        }
        rows.Add(new("TOPLAM", Money(sale.Total), RowKind.Total));
        rows.Add(new("Ödeme", sale.Payment == Market.Credit && sale.Customer.Length > 0 ? $"Veresiye · {sale.Customer}" : sale.Payment));
        if (detail.Received is { } received)
        {
            rows.Add(new("Alınan", Money(received)));
            rows.Add(new("Para üstü", Money(received - sale.Total)));
        }
        if (sale.Cancelled) rows.Add(new("İPTAL EDİLDİ", "", RowKind.Strong));
        rows.Add(Gap);
        rows.Add(new("Mali değeri yoktur. Teşekkür ederiz.", "", RowKind.Note));
        return rows;
    }

    public static List<ReceiptRow> DayEnd(DayEnd day, IReadOnlyList<DayEndItem> items)
    {
        var rows = Head("Gün sonu raporu", day.Day.ToString("dd.MM.yyyy dddd", Turkish), $"Alındı {Local(day.ClosedAt):dd.MM HH:mm}");
        rows.Add(new("Satış adedi", Theme.Count(day.Sales)));
        rows.Add(new("İptal edilen", Theme.Count(day.Cancelled)));
        rows.Add(new("Satılan ürün", $"{Theme.Count(day.Items)} adet"));
        rows.Add(Rule);
        rows.Add(new("Nakit satış", Money(day.Cash)));
        rows.Add(new("Kart / POS", Money(day.Card)));
        rows.Add(new("Veresiye", Money(day.Credit)));
        if (day.Discount > 0) rows.Add(new("Verilen indirim", Money(day.Discount)));
        rows.Add(new("TOPLAM CİRO", Money(day.Total), RowKind.Total));
        rows.Add(Rule);
        rows.Add(new("Veresiye tahsilatı", Money(day.Collected)));
        rows.Add(new("Kasadaki nakit", Money(day.Drawer), RowKind.Strong));
        if (day.Profit is { } profit) rows.Add(new("Brüt kâr", Money(profit), RowKind.Strong));
        if (items.Count > 0)
        {
            rows.Add(Rule);
            foreach (var item in items) rows.Add(new($"{Theme.Count(item.Quantity)} x {item.Name}", Money(item.Revenue)));
        }
        rows.Add(Gap);
        rows.Add(new("Mali değeri yoktur.", "", RowKind.Note));
        return rows;
    }

    public static List<ReceiptRow> Statement(Customer customer, IReadOnlyList<CustomerEntry> entries, decimal balance)
    {
        var rows = Head("Hesap dökümü", customer.Name, Now.ToString("dd.MM.yyyy", Turkish));
        foreach (var entry in entries.Reverse())
        {
            string what = entry.Kind == Market.Purchase ? $"Satış #{entry.SaleId}" : $"Tahsilat ({entry.Method})";
            rows.Add(new($"{Local(entry.At):dd.MM.yy} {what}", (entry.Kind == Market.Purchase ? "+" : "-") + Money(entry.Amount)));
        }
        rows.Add(Rule);
        rows.Add(new("GÜNCEL BORÇ", Money(balance), RowKind.Total));
        rows.Add(Gap);
        rows.Add(new("Mali değeri yoktur.", "", RowKind.Note));
        return rows;
    }

    private static Font FontOf(RowKind kind) => kind switch
    {
        RowKind.Title => Theme.Head(14),
        RowKind.Subtitle => Body(8.5f),
        RowKind.Strong => Theme.Head(9.5f),
        RowKind.Total => Theme.Head(12),
        RowKind.Note => Body(7.5f),
        _ => Body(8.5f)
    };

    private static float Height(Graphics g, ReceiptRow row) => row.Kind switch
    {
        RowKind.Rule => 4f,
        RowKind.Gap => 2.5f,
        _ => FontOf(row.Kind).GetHeight(g) + (row.Kind == RowKind.Total ? 1.5f : 0.6f)
    };

    public static int Draw(Graphics g, IReadOnlyList<ReceiptRow> rows, int start, RectangleF area)
    {
        g.PageUnit = GraphicsUnit.Millimeter;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float width = Math.Min(PaperWidth, area.Width), y = area.Top;
        using var left = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
        using var right = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far };
        using var center = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        using var pen = new Pen(Color.Black, 0.2f) { DashStyle = DashStyle.Dash };
        int index = start;
        for (; index < rows.Count; index++)
        {
            var row = rows[index];
            float height = Height(g, row);
            if (y + height > area.Bottom && index > start) break;
            var font = FontOf(row.Kind);
            switch (row.Kind)
            {
                case RowKind.Rule:
                    g.DrawLine(pen, area.Left, y + height / 2, area.Left + width, y + height / 2);
                    break;
                case RowKind.Gap:
                    break;
                case RowKind.Title or RowKind.Subtitle or RowKind.Note:
                    g.DrawString(row.Left, font, Brushes.Black, new RectangleF(area.Left, y, width, height), center);
                    break;
                default:
                    float rightWidth = row.Right.Length > 0 ? g.MeasureString(row.Right, font).Width + 0.5f : 0;
                    g.DrawString(row.Left, font, Brushes.Black, new RectangleF(area.Left, y, Math.Max(5, width - rightWidth - 2), height), left);
                    if (rightWidth > 0) g.DrawString(row.Right, font, Brushes.Black, new RectangleF(area.Left, y, width, height), right);
                    break;
            }
            y += height;
        }
        return index;
    }

    public static Bitmap Render(IReadOnlyList<ReceiptRow> rows, float dpi = 203)
    {
        using var probe = new Bitmap(1, 1);
        probe.SetResolution(dpi, dpi);
        float heightMm;
        using (var g = Graphics.FromImage(probe))
        {
            g.PageUnit = GraphicsUnit.Millimeter;
            heightMm = rows.Sum(row => Height(g, row)) + 8;
        }
        var bitmap = new Bitmap((int)Math.Ceiling((PaperWidth + 8) / 25.4f * dpi), (int)Math.Ceiling(heightMm / 25.4f * dpi));
        bitmap.SetResolution(dpi, dpi);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            Draw(g, rows, 0, new RectangleF(4, 4, PaperWidth, heightMm));
        }
        return bitmap;
    }

    public static bool Print(IWin32Window? owner, string title, IReadOnlyList<ReceiptRow> rows, PrinterSettings? settings = null)
    {
        using var document = new PrintDocument { DocumentName = title };
        if (settings is not null) document.PrinterSettings = settings;
        else
        {
            using var dialog = new PrintDialog { Document = document, UseEXDialog = true, AllowSomePages = false, AllowSelection = false };
            if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != DialogResult.OK) return false;
        }
        document.DefaultPageSettings.Margins = new Margins(16, 16, 16, 16);
        int next = 0;
        document.PrintPage += (_, e) =>
        {
            if (e.Graphics is not { } g) return;
            var bounds = e.MarginBounds;
            var area = new RectangleF(bounds.Left * 0.254f, bounds.Top * 0.254f, bounds.Width * 0.254f, bounds.Height * 0.254f);
            next = Draw(g, rows, next, area);
            e.HasMorePages = next < rows.Count;
        };
        document.Print();
        return true;
    }
}
