using System.Drawing.Drawing2D;
using static MarketDesk.Theme;

namespace MarketDesk;

internal static class Kit
{
    public static void Compose(Control parent, params Control[] outerToInner)
    {
        parent.SuspendLayout();
        for (int i = outerToInner.Length - 1; i >= 0; i--) parent.Controls.Add(outerToInner[i]);
        parent.ResumeLayout(true);
    }

    public static void StockPill(Graphics g, Rectangle content, int stock, TextFormatFlags align = TextFormatFlags.Right)
    {
        if (stock == 0) SmoothGrid.Pill(g, content, "Tükendi", Danger, DangerSoft, align);
        else if (stock <= LowStock) SmoothGrid.Pill(g, content, $"{Theme.Count(stock)} adet", Warning, WarningSoft, align);
        else Write(g, $"{Theme.Count(stock)} adet", Num(10), Theme.Text, content with { Width = content.Width - S(9) }, align | TextFormatFlags.VerticalCenter);
    }

    public static string Fold(string text) => Market.Fold(text);

    public static int Rank(Product product, string query)
    {
        if (query.Length == 0) return 0;
        if (product.Barcode.Length > 0 && product.Barcode == query) return 0;
        string name = Fold(product.Name), folded = Fold(query);
        if (name.StartsWith(folded, StringComparison.Ordinal)) return 1;
        if (name.Contains(folded, StringComparison.Ordinal)) return 2;
        if (product.Barcode.Contains(query, StringComparison.OrdinalIgnoreCase)) return 3;
        var words = folded.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 1 && words.All(word => name.Contains(word, StringComparison.Ordinal))) return 4;
        return -1;
    }

    public static void Zigzag(Graphics g, int left, int right, int y, Color color)
    {
        int step = S(7), depth = S(4);
        var points = new List<PointF>();
        for (int x = left, i = 0; x <= right; x += step, i++) points.Add(new(x, y + (i % 2 == 0 ? 0 : depth)));
        if (points.Count < 2) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1);
        g.DrawLines(pen, points.ToArray());
    }
}

internal sealed class CardHeader : Panel
{
    private string title, detail = "";

    public CardHeader(string title)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        this.title = title;
        Dock = DockStyle.Top;
        Height = S(50);
        Margin = Padding.Empty;
    }

    public string Title { get => title; set { title = value; Invalidate(); } }
    public string Detail { get => detail; set { detail = value; Invalidate(); } }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        int x = Width - S(6);
        foreach (Control child in Controls)
        {
            if (!child.Visible) continue;
            var size = child.AutoSize ? child.GetPreferredSize(Size.Empty) : child.Size;
            x -= size.Width;
            child.SetBounds(x, (Height - size.Height) / 2, size.Width, size.Height);
            x -= S(8);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int x = S(14);
        if (title.Length > 0)
        {
            var text = title.ToUpper(Turkish);
            Write(g, text, Head(10.5f), Ink, new Rectangle(x, 0, Width, Height));
            x += Measure(text, Head(10.5f)).Width + S(10);
        }
        Write(g, detail, Body(9.5f), Muted, new Rectangle(x, S(1), Width - x, Height));
    }
}

internal sealed class TotalBar : Control
{
    private decimal amount;
    private string detail = "";

    public TotalBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Bottom;
        Height = S(88);
        BackColor = Surface;
    }

    public void Set(decimal total, string text)
    {
        amount = total;
        detail = text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Kit.Zigzag(g, S(10), Width - S(10), S(2), Line);
        Write(g, "TOPLAM", Head(10.5f), Muted, new Rectangle(S(14), S(24), Width / 2, S(22)));
        Write(g, detail, Body(9.5f), Muted, new Rectangle(S(14), S(48), Width * 3 / 5, S(20)));
        Write(g, Money(amount), Head(27), Ink, new Rectangle(Width / 3, S(8), Width * 2 / 3 - S(14), Height - S(8)),
              TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}

internal sealed class TodayCard : Card
{
    private readonly System.Windows.Forms.Timer clock = new() { Interval = 15000 };
    private decimal total;
    private int sales;

    public TodayCard()
    {
        BackColor = NightSoft;
        Border = null;
        Radius = S(6);
        Height = S(112);
        Dock = DockStyle.Bottom;
        clock.Tick += (_, _) => Invalidate();
        clock.Start();
    }

    public void Set(decimal amount, int count)
    {
        total = amount;
        sales = count;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int pad = S(16);
        var now = Now;
        Write(g, "BUGÜN", Head(8.5f), Accent, new Rectangle(pad, pad, Width, S(18)));
        Write(g, now.ToString("HH:mm", Turkish), Num(9.5f), NightMuted, new Rectangle(0, pad, Width - pad, S(18)),
              TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        Write(g, Money(total), Head(17), Hex(0xF6F1E7), new Rectangle(pad, pad + S(22), Width - pad * 2, S(34)));
        string line = (sales == 0 ? "Henüz satış yok" : $"{Theme.Count(sales)} satış") + "  ·  " + now.ToString("d MMMM ddd", Turkish);
        Write(g, line, Body(9), NightMuted, new Rectangle(pad, Height - pad - S(18), Width - pad * 2, S(18)));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) clock.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class Logo : Control
{
    public Logo(bool dark = true)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        Dark = dark;
        Dock = DockStyle.Top;
        Height = S(48);
    }

    public bool Dark { get; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        var mark = new Rectangle(S(4), (Height - S(40)) / 2, S(40), S(40));
        Theme.Mark(g, mark);
        int x = mark.Right + S(12);
        Write(g, "MarketDesk", Head(15), Dark ? Hex(0xF6F1E7) : Ink, new Rectangle(x, mark.Top - S(3), Width - x, S(28)));
        Write(g, "kasa · stok · rapor", Body(8.5f), Dark ? NightMuted : Muted, new Rectangle(x, mark.Top + S(24), Width - x, S(16)));
    }
}

internal sealed class Toggle : Control
{
    private bool on;

    public Toggle(string text)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        Text = text;
        Font = Body(10);
        Cursor = Cursors.Hand;
        Height = S(30);
        Width = S(54) + Measure(text, Font).Width + S(8);
        AccessibleRole = AccessibleRole.CheckButton;
        AccessibleName = text;
    }

    public event EventHandler? Changed;

    public bool On
    {
        get => on;
        set
        {
            if (on == value) return;
            on = value;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnClick(EventArgs e)
    {
        On = !On;
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) On = !On;
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        var track = new Rectangle(0, (Height - S(22)) / 2, S(42), S(22));
        Theme.Fill(g, track, S(11), on ? Primary : Hex(0xCFC6B8));
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(Accent, S(1.5f));
            using var ring = Round(Rectangle.Inflate(track, S(2), S(2)), S(13));
            g.DrawPath(pen, ring);
        }
        int knob = S(16);
        var dot = new Rectangle(on ? track.Right - knob - S(3) : track.Left + S(3), track.Top + (track.Height - knob) / 2, knob, knob);
        Theme.Fill(g, dot, knob / 2f, Surface);
        Write(g, Text, Font, Ink, new Rectangle(track.Right + S(12), 0, Width - track.Right - S(12), Height));
    }
}

internal sealed class RankList : Control
{
    private List<(string Name, string Value, double Share)> rows = [];

    public RankList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Surface;
        Dock = DockStyle.Fill;
    }

    public string EmptyText { get; set; } = "Bu dönemde veri yok";
    public Color BarColor { get; set; } = Primary;
    public int Count => rows.Count;
    public IReadOnlyList<(string Name, string Value, double Share)> Rows => rows;

    public void SetRows(IEnumerable<(string Name, string Value, double Share)> items)
    {
        rows = items.ToList();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (rows.Count == 0)
        {
            Write(g, EmptyText, Semi(10), Subtle, ClientRectangle, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        int height = S(42), left = S(40), pad = S(14);
        for (int i = 0; i < rows.Count && (i + 1) * height <= Height + S(4); i++)
        {
            var (name, value, share) = rows[i];
            int y = i * height;
            var badge = new Rectangle(pad, y + S(6), S(20), S(20));
            Theme.Fill(g, badge, S(4), i < 3 ? AccentSoft : Hex(0xF1ECE3));
            Write(g, (i + 1).ToString(), Head(8.5f), i < 3 ? AccentDark : Muted, badge, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            int valueWidth = Measure(value, Num(10)).Width + S(4);
            Write(g, name, Semi(9.5f), Ink, new Rectangle(left, y + S(5), Width - left - valueWidth - pad - S(10), S(22)));
            Write(g, value, Num(10), Ink, new Rectangle(Width - pad - valueWidth, y + S(5), valueWidth, S(22)),
                  TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            var track = new Rectangle(left, y + S(31), Width - left - pad, S(4));
            Theme.Fill(g, track, S(2), Hex(0xEFE9DF));
            if (share > 0)
                Theme.Fill(g, track with { Width = Math.Max(S(4), (int)(track.Width * Math.Min(1, share))) }, S(2), BarColor);
        }
    }
}
