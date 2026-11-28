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
        else SmoothGrid.Pill(g, content, $"{Theme.Count(stock)} adet", Theme.Text, Hex(0xF1F2F5), align);
    }

    public static string Fold(string text)
    {
        var chars = text.ToLower(Turkish).ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            chars[i] = chars[i] switch
            {
                'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u', 'â' => 'a', 'î' => 'i', 'û' => 'u',
                _ => chars[i]
            };
        return new string(chars);
    }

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
            Write(g, title, Semi(11.5f), Ink, new Rectangle(x, 0, Width, Height));
            x += Measure(title, Semi(11.5f)).Width + S(10);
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
        Height = S(84);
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
        using (var pen = new Pen(Line) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
            g.DrawLine(pen, S(14), 0, Width - S(14), 0);
        Write(g, "Toplam", Semi(11.5f), Ink, new Rectangle(S(14), S(18), Width / 2, S(24)));
        Write(g, detail, Body(9.5f), Muted, new Rectangle(S(14), S(44), Width / 2, S(20)));
        Write(g, Money(amount), Semi(25), Ink, new Rectangle(Width / 3, 0, Width * 2 / 3 - S(14), Height),
              TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}

internal sealed class TodayCard : Card
{
    private decimal total;
    private int sales;

    public TodayCard()
    {
        BackColor = Hex(0xF5F6FF);
        Border = Hex(0xE4E7FD);
        Height = S(108);
        Dock = DockStyle.Bottom;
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
        Write(g, "BUGÜN", Semi(8.5f), Primary, new Rectangle(pad, pad, Width, S(18)));
        Theme.Glyph(g, Glyphs.Trend, 11, Primary, new Rectangle(Width - pad - S(22), pad - S(2), S(22), S(22)));
        Write(g, Money(total), Semi(16), Ink, new Rectangle(pad, pad + S(22), Width - pad * 2, S(32)));
        Write(g, sales == 0 ? "Henüz satış yok" : $"{Theme.Count(sales)} satış", Body(9.5f), Muted,
              new Rectangle(pad, Height - pad - S(18), Width - pad * 2, S(18)));
    }
}

internal sealed class Logo : Control
{
    public Logo()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        Height = S(48);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        var mark = new Rectangle(S(6), (Height - S(40)) / 2, S(40), S(40));
        Theme.Fill(g, mark, S(12), Primary);
        Theme.Glyph(g, Glyphs.Cart, 14, Color.White, mark);
        int x = mark.Right + S(12);
        Write(g, "MarketDesk", Semi(14), Ink, new Rectangle(x, mark.Top - S(2), Width - x, S(26)));
        Write(g, "Kasa · Stok · Rapor", Body(8.5f), Muted, new Rectangle(x, mark.Top + S(24), Width - x, S(16)));
    }
}
