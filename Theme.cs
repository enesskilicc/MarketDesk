using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace MarketDesk;

internal static class Theme
{
    public static float Dpi { get; set; } = 96;
    public static int S(float value) => (int)Math.Round(value * Dpi / 96f);
    public static Padding Pad(int all) => new(S(all));
    public static Padding Pad(int horizontal, int vertical) => new(S(horizontal), S(vertical), S(horizontal), S(vertical));
    public static Padding Pad(int left, int top, int right, int bottom) => new(S(left), S(top), S(right), S(bottom));

    public static readonly Color Canvas = Hex(0xF2EEE6);
    public static readonly Color Surface = Hex(0xFFFDF9);
    public static readonly Color Hover = Hex(0xF3EEE5);
    public static readonly Color Pressed = Hex(0xE8E1D4);
    public static readonly Color Line = Hex(0xE2DACB);
    public static readonly Color LineSoft = Hex(0xEDE7DC);
    public static readonly Color Ink = Hex(0x1E1B17);
    public static readonly Color Text = Hex(0x3D3830);
    public static readonly Color Muted = Hex(0x7A7268);
    public static readonly Color Subtle = Hex(0xA69E93);
    public static readonly Color Primary = Hex(0x1D6B48);
    public static readonly Color PrimaryDark = Hex(0x15553A);
    public static readonly Color PrimarySoft = Hex(0xE6F0E9);
    public static readonly Color PrimarySelect = Hex(0xD4E7DA);
    public static readonly Color Accent = Hex(0xE9A21B);
    public static readonly Color AccentDark = Hex(0xB97C06);
    public static readonly Color AccentSoft = Hex(0xFBF0D5);
    public static readonly Color Success = Hex(0x1F7A4C);
    public static readonly Color SuccessDark = Hex(0x17603B);
    public static readonly Color SuccessSoft = Hex(0xE5F2EA);
    public static readonly Color Danger = Hex(0xC0392B);
    public static readonly Color DangerDark = Hex(0xA12F23);
    public static readonly Color DangerSoft = Hex(0xFAE9E6);
    public static readonly Color Warning = Hex(0xA86300);
    public static readonly Color WarningSoft = Hex(0xFCEFD6);
    public static readonly Color Night = Hex(0x1F1C18);
    public static readonly Color NightSoft = Hex(0x2D2924);
    public static readonly Color NightLine = Hex(0x3A352E);
    public static readonly Color NightText = Hex(0xD9D1C3);
    public static readonly Color NightMuted = Hex(0x958C7F);
    public static readonly Color Charcoal = Hex(0x2B2722);
    public static readonly Color Selection = Hex(0xFAF0D9);
    public static readonly Color RowHover = Hex(0xF8F4EC);

    public static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    public static TimeZoneInfo Zone => Market.Zone;
    public const int LowStock = 5;

    private static readonly string BodyFamily = Installed("Segoe UI") ? "Segoe UI" : SystemFonts.DefaultFont.FontFamily.Name;
    private static readonly string SemiFamily = Installed("Segoe UI Semibold") ? "Segoe UI Semibold" : BodyFamily;
    private static readonly string IconFamily = Installed("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    private static readonly string HeadFamily = Installed("Bahnschrift SemiBold") ? "Bahnschrift SemiBold" : SemiFamily;
    private static readonly string NumFamily = Installed("Bahnschrift") ? "Bahnschrift" : BodyFamily;
    private static readonly Dictionary<(string, float, FontStyle), Font> Fonts = [];

    public static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    private static bool Installed(string family)
    {
        using var collection = new InstalledFontCollection();
        return collection.Families.Any(item => item.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
    }

    private static Font Get(string family, float size, FontStyle style = FontStyle.Regular)
    {
        if (!Fonts.TryGetValue((family, size, style), out var font))
            Fonts[(family, size, style)] = font = new Font(family, size, style);
        return font;
    }

    public static Font Body(float size = 10) => Get(BodyFamily, size);
    public static Font Semi(float size = 10) => Get(SemiFamily, size);
    public static Font Bold(float size = 10) => Get(BodyFamily, size, FontStyle.Bold);
    public static Font Strike(float size = 10) => Get(BodyFamily, size, FontStyle.Strikeout);
    public static Font Icon(float size = 11) => Get(IconFamily, size);
    public static Font Head(float size = 10) => Get(HeadFamily, size);
    public static Font Num(float size = 10) => Get(NumFamily, size);

    public static string Money(decimal value) => $"{value.ToString("N2", Turkish)} ₺";
    public static string Count(long value) => value.ToString("N0", Turkish);
    public static string Compact(decimal value) => Math.Abs(value) switch
    {
        >= 1_000_000 => $"{(value / 1_000_000m).ToString("0.#", Turkish)} mn",
        >= 1_000 => $"{(value / 1_000m).ToString("0.#", Turkish)} bin",
        _ => value.ToString("0", Turkish)
    };

    public static DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
    public static DateTime Now => Local(DateTime.UtcNow);

    public static bool TryMoney(string text, out decimal value)
    {
        text = text.Replace("₺", "").Replace(" ", "").Trim();
        value = 0;
        if (text.Length == 0) return false;
        bool ok = text.Contains(',')
            ? decimal.TryParse(text, NumberStyles.Number, Turkish, out value)
            : text.Count(c => c == '.') == 1 && text.Length - text.IndexOf('.') - 1 <= 2
                ? decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
                : decimal.TryParse(text, NumberStyles.Number, Turkish, out value);
        return ok && value >= 0 && value <= 999_999_999.99m && decimal.Round(value, 2) == value;
    }

    public static bool TryQuantity(string text, out int value) =>
        int.TryParse(text.Replace(".", "").Trim(), NumberStyles.Integer, Turkish, out value) && value >= 0 && value <= 10_000_000;

    public static GraphicsPath Round(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d <= 1)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Fill(Graphics g, RectangleF bounds, float radius, Color fill, Color? border = null, float width = 1)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var inner = border is null ? bounds : RectangleF.Inflate(bounds, -width / 2f, -width / 2f);
        using var path = Round(inner, radius);
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        if (border is { } line)
        {
            using var pen = new Pen(line, width);
            g.DrawPath(pen, path);
        }
    }

    public static void Write(Graphics g, string text, Font font, Color color, Rectangle bounds,
                             TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter)
    {
        TextRenderer.DrawText(g, text, font, bounds, color,
            flags | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    public static void Glyph(Graphics g, string glyph, float size, Color color, Rectangle bounds)
    {
        var font = glyph.Length > 0 && glyph[0] >= '' ? Icon(size) : Semi(size);
        TextRenderer.DrawText(g, glyph, font, bounds, color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }

    public static Size Measure(string text, Font font) =>
        TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

    public static void Mark(Graphics g, RectangleF r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        Fill(g, r, r.Width * 0.22f, Accent);
        float stripe = r.Width * 0.14f, left = r.X + (r.Width - stripe * 5) / 2, top = r.Y + r.Height * 0.17f, depth = r.Height * 0.17f;
        float body = r.Y + r.Height * 0.5f, bottom = r.Y + r.Height * 0.84f, wall = Math.Max(1.5f, r.Width * 0.065f);
        using (var pen = new Pen(Night, wall))
            g.DrawRectangle(pen, left + stripe * 0.7f, body, stripe * 3.6f, bottom - body);
        using (var door = new SolidBrush(Night))
            g.FillRectangle(door, left + stripe * 2.05f, body + (bottom - body) * 0.38f, stripe * 0.9f, (bottom - body) * 0.62f + wall / 2);
        for (int i = 0; i < 5; i++)
        {
            using var brush = new SolidBrush(i % 2 == 0 ? Night : Surface);
            g.FillRectangle(brush, left + i * stripe, top, stripe + 0.5f, depth);
            g.FillEllipse(brush, left + i * stripe, top + depth - stripe / 2, stripe, stripe);
        }
    }

    public static Icon AppIcon()
    {
        int size = 64;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            Mark(g, new RectangleF(1, 1, size - 2, size - 2));
        }
        return System.Drawing.Icon.FromHandle(bitmap.GetHicon());
    }
}

internal static class Glyphs
{
    public const string Cart = "";
    public const string Box = "";
    public const string Chart = "";
    public const string Trend = "";
    public const string Card = "";
    public const string Search = "";
    public const string Add = "";
    public const string Minus = "";
    public const string Close = "";
    public const string Delete = "";
    public const string Edit = "";
    public const string Refresh = "";
    public const string Check = "";
    public const string Warning = "";
    public const string Info = "";
    public const string Export = "";
    public const string Settings = "";
    public const string Calendar = "";
    public const string Receipt = "";
    public const string Count = "";
    public const string Tag = "";
    public const string Bag = "";
    public const string History = "";
    public const string Lira = "₺";
    public const string Upload = "";
    public const string Folder = "";
    public const string Grid = "";
    public const string Lock = "";
    public const string Pie = "";
    public const string Clock = "";
    public const string List = "";
    public const string Print = "";
    public const string People = "";
    public const string Pause = "";
    public const string Percent = "%";
}
