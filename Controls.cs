using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static MarketDesk.Theme;

namespace MarketDesk;

internal enum Tone { Primary, Secondary, Success, Danger, DangerSoft, Ghost, Outline, Nav, Dark, Accent }

internal static class Native
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void RoundCorners(IntPtr window)
    {
        int round = 2;
        try { DwmSetWindowAttribute(window, 33, ref round, sizeof(int)); }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { }
    }
}

internal static class Ui
{
    public static Label Label(string text, Font font, Color color) => new()
    {
        Text = text, AutoSize = true, Font = font, ForeColor = color, Margin = Padding.Empty, UseMnemonic = false
    };

    public static Panel Gap(int size, DockStyle dock = DockStyle.Top) => new()
    {
        Dock = dock, Height = S(size), Width = S(size), Margin = Padding.Empty
    };

    public static Color Mix(Color a, Color b, float amount) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));

    public static Color Behind(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
            if (parent.BackColor.A == 255) return parent.BackColor;
        return Canvas;
    }
}

internal class RoundButton : Button
{
    private bool hover, down;
    private Tone tone;
    private bool selected;

    public RoundButton(string text, Tone tone = Tone.Secondary, string glyph = "", string shortcut = "")
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        Text = text;
        this.tone = tone;
        Glyph = glyph;
        Shortcut = shortcut;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Font = Semi(10);
        Margin = Pad(0, 0, 8, 0);
        Tall = S(40);
        Size = new(S(100), Tall);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
    }

    public string Glyph { get; set; }
    public string Shortcut { get; set; }
    public float GlyphSize { get; set; } = 11;
    public int Radius { get; set; } = S(6);
    public int Tall { get; set; }
    public int Indent { get; set; } = S(14);
    public bool AlignLeft { get; set; }
    public Tone Tone { get => tone; set { tone = value; Invalidate(); } }
    public bool Selected { get => selected; set { selected = value; Invalidate(); } }

    public bool Focusable
    {
        set { SetStyle(ControlStyles.Selectable, value); TabStop = value; }
    }

    public new void PerformClick()
    {
        if (Enabled && Visible) OnClick(EventArgs.Empty);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var (glyph, text, chip, gap) = Parts();
        if (text == 0 && chip == 0) return new(Tall, Tall);
        int content = glyph + text + chip + (glyph > 0 && text > 0 ? gap : 0) + (chip > 0 ? gap : 0);
        int horizontal = S(18);
        return new(Math.Max(Tall, content + horizontal * 2), Tall);
    }

    private (int Glyph, int Text, int Chip, int Gap) Parts()
    {
        int glyph = Glyph.Length > 0 ? S(GlyphSize * 1.7f) : 0;
        int text = Text.Length > 0 ? Measure(Text, Font).Width : 0;
        int chip = Shortcut.Length > 0 ? Measure(Shortcut, Semi(8.5f)).Width + S(12) : 0;
        return (glyph, text, chip, S(8));
    }

    private (Color Fill, Color Fore, Color? Border) Colors()
    {
        var behind = Ui.Behind(this);
        if (!Enabled) return tone is Tone.Ghost or Tone.Nav ? (behind, Subtle, null) : (Hover, Subtle, null);
        Color Shade(Color normal, Color hot) => down ? Ui.Mix(hot, Color.Black, 0.12f) : hover ? hot : normal;
        return tone switch
        {
            Tone.Primary => (Shade(Primary, PrimaryDark), Surface, null),
            Tone.Success => (Shade(Success, SuccessDark), Surface, null),
            Tone.Danger => (Shade(Danger, DangerDark), Surface, null),
            Tone.Dark => (Shade(Charcoal, Hex(0x3D3730)), Surface, null),
            Tone.Accent => (Shade(Accent, AccentDark), Ink, null),
            Tone.DangerSoft => (Shade(DangerSoft, Hex(0xF6D9D4)), Danger, null),
            Tone.Ghost => (down ? Pressed : hover ? Hover : behind, Theme.Text, null),
            Tone.Outline => (down ? Pressed : hover ? Hover : Surface, Ink, Line),
            Tone.Nav => selected ? (NightSoft, Color.White, null) : (down ? NightLine : hover ? NightSoft : behind, NightText, null),
            _ => (down ? Pressed : hover ? Hex(0xEAE3D7) : Hover, Ink, null)
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        var (fill, fore, border) = Colors();
        Theme.Fill(g, new RectangleF(0, 0, Width, Height), Radius, fill, border);
        if (tone == Tone.Nav && selected)
            Theme.Fill(g, new RectangleF(0, S(10), S(3), Height - S(20)), S(1.5f), Accent);
        if (Focused && ShowFocusCues)
        {
            bool solid = tone is Tone.Primary or Tone.Success or Tone.Danger or Tone.Dark;
            using var pen = new Pen(solid ? Color.FromArgb(170, Color.White) : Primary, S(2));
            using var ring = Round(new RectangleF(S(2), S(2), Width - S(4) - 1, Height - S(4) - 1), Math.Max(1, Radius - S(2)));
            g.DrawPath(pen, ring);
        }
        var (glyph, text, chip, gap) = Parts();
        int total = glyph + text + (glyph > 0 && text > 0 ? gap : 0);
        int x = AlignLeft ? Indent : (Width - total - (chip > 0 ? chip + gap : 0)) / 2;
        if (glyph > 0)
        {
            Theme.Glyph(g, Glyph, GlyphSize, fore, new Rectangle(x, 0, glyph, Height));
            x += glyph + (text > 0 ? gap : 0);
        }
        if (text > 0)
        {
            int room = (chip > 0 ? Width - chip - gap - S(12) : Width - S(8)) - x;
            Write(g, Text, Font, fore, new Rectangle(x, 0, Math.Max(room, S(10)), Height));
        }
        if (chip > 0)
        {
            int cx = AlignLeft ? Width - chip - S(12) : x + text + gap;
            var box = new Rectangle(cx, (Height - S(22)) / 2, chip, S(22));
            var chipFill = tone is Tone.Primary or Tone.Success or Tone.Danger or Tone.Dark ? Color.FromArgb(46, Color.White) : Color.FromArgb(18, Ink);
            Theme.Fill(g, box, S(4), chipFill);
            Write(g, Shortcut, Num(8.5f), fore, box, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
}

internal class Card : Panel
{
    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Surface;
        Padding = Pad(18);
    }

    public int Radius { get; set; } = S(8);
    public Color? Border { get; set; } = Line;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.Behind(this));
        Theme.Fill(e.Graphics, new RectangleF(0, 0, Width, Height), Radius, BackColor, Border);
    }
}

internal sealed class InputField : Panel
{
    private readonly string glyph;
    private bool invalid;

    public InputField(string placeholder = "", string glyph = "", float size = 10.5f)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        this.glyph = glyph;
        BackColor = Surface;
        Box = new TextBox
        {
            BorderStyle = BorderStyle.None, PlaceholderText = placeholder, Font = Body(size),
            BackColor = Surface, ForeColor = Ink
        };
        Controls.Add(Box);
        Height = S(size >= 12 ? 54 : 42);
        Margin = Padding.Empty;
        Cursor = Cursors.IBeam;
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Box.TextChanged += (_, _) => Invalid = false;
        Click += (_, _) => Box.Focus();
    }

    public TextBox Box { get; }
    public string Value { get => Box.Text; set => Box.Text = value; }
    public bool Invalid { get => invalid; set { if (invalid == value) return; invalid = value; Invalidate(); } }
    public string Hint { get; set; } = "";

    private int HintWidth => Hint.Length > 0 && Width > S(560) ? Measure(Hint, Body(9)).Width + S(24) : 0;

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int left = glyph.Length > 0 ? Height - S(4) : S(14);
        Box.SetBounds(left, (Height - Box.Height) / 2, Math.Max(S(20), Width - left - S(14) - HintWidth), Box.Height);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        bool focus = Box.Focused;
        var border = invalid ? Danger : focus ? Primary : Line;
        Theme.Fill(g, new RectangleF(0, 0, Width, Height), S(6), Surface, border, focus || invalid ? S(1.6f) : 1);
        if (glyph.Length > 0)
            Theme.Glyph(g, glyph, Height > S(48) ? 13 : 11, focus ? Primary : Subtle, new Rectangle(S(4), 0, Height - S(8), Height));
        if (HintWidth > 0)
            Write(g, Hint, Body(9), Subtle, new Rectangle(Width - HintWidth, 0, HintWidth - S(16), Height),
                  TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}

internal sealed class Segmented : Control
{
    private readonly string[] items;
    private int selected, hover = -1;

    public Segmented(params string[] items)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        this.items = items;
        AccessibleRole = AccessibleRole.PageTabList;
        AccessibleName = string.Join(", ", items);
        Font = Head(9.5f);
        Cursor = Cursors.Hand;
        Height = S(38);
        Width = Slots().Sum(slot => slot.Width) + S(8);
        Margin = Padding.Empty;
    }

    public event EventHandler? Changed;
    public string[] Items => items;

    public int Selected
    {
        get => selected;
        set
        {
            if (value == selected || value < 0 || value >= items.Length) return;
            selected = value;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private Rectangle[] Slots()
    {
        var slots = new Rectangle[items.Length];
        int x = S(4);
        for (int i = 0; i < items.Length; i++)
        {
            int width = Measure(items[i], Font).Width + S(28);
            slots[i] = new(x, S(4), width, Height - S(8));
            x += width;
        }
        return slots;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        Theme.Fill(g, new RectangleF(0, 0, Width, Height), S(6), Hex(0xE7E1D5));
        var slots = Slots();
        for (int i = 0; i < slots.Length; i++)
        {
            if (i == selected) Theme.Fill(g, slots[i], S(4), Charcoal);
            else if (i == hover) Theme.Fill(g, slots[i], S(4), Hex(0xDDD5C7));
            var color = i == selected ? Surface : i == hover ? Ink : Theme.Text;
            Write(g, items[i], Font, color, slots[i], TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    private int HitTest(Point point) => Array.FindIndex(Slots(), slot => slot.Contains(point));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = HitTest(e.Location);
        if (index != hover) { hover = index; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int index = HitTest(e.Location);
        if (index >= 0) Selected = index;
        base.OnMouseDown(e);
    }
}

internal sealed class KpiTile : Card
{
    private string value = "–", note = "";

    public KpiTile(string caption, string glyph, Color accent, Color accentSoft)
    {
        Caption = caption;
        Glyph = glyph;
        Accent = accent;
        AccentSoft = accentSoft;
        Height = S(112);
        Margin = Padding.Empty;
    }

    public string Caption { get; }
    public string Glyph { get; }
    public Color Accent { get; }
    public Color AccentSoft { get; }
    public string Value { get => value; set { this.value = value; Invalidate(); } }
    public string Note { get => note; set { note = value; Invalidate(); } }
    public Color NoteColor { get; set; } = Muted;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int pad = S(18), left = S(22);
        Theme.Fill(g, new RectangleF(S(8), S(16), S(4), Height - S(32)), S(2), Accent);
        Theme.Glyph(g, Glyph, 10, Subtle, new Rectangle(Width - pad - S(18), pad - S(1), S(18), S(18)));
        Write(g, Caption.ToUpper(Turkish), Head(8.5f), Muted, new Rectangle(left, pad, Width - left - pad - S(24), S(18)));
        Write(g, value, Head(19), Ink, new Rectangle(left - S(1), pad + S(22), Width - left - pad, S(38)));
        Write(g, note, Body(9), NoteColor, new Rectangle(left, Height - pad - S(18), Width - left - pad, S(18)));
    }
}

internal sealed class Banner : Control
{
    private string title = "", detail = "", glyph = Glyphs.Check;
    private Color accent = Success, fill = SuccessSoft;

    public Banner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Height = S(78);
        Visible = false;
    }

    public Padding Inset { get; set; } = Pad(6, 0, 6, 14);
    public string Title => title;
    public string Detail => detail;

    public void Display(string title, string detail, bool success = true)
    {
        this.title = title;
        this.detail = detail;
        glyph = success ? Glyphs.Check : Glyphs.Info;
        accent = success ? Success : Primary;
        fill = success ? SuccessSoft : PrimarySoft;
        Visible = true;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        var box = new Rectangle(Inset.Left, Inset.Top, Width - Inset.Horizontal, Height - Inset.Vertical);
        Theme.Fill(g, box, S(8), fill);
        int pad = S(14), chip = S(34), middle = box.Top + box.Height / 2;
        var circle = new Rectangle(box.Left + pad, middle - chip / 2, chip, chip);
        Theme.Fill(g, circle, chip / 2f, accent);
        Theme.Glyph(g, glyph, 11, Color.White, circle);
        int x = circle.Right + S(12), room = box.Right - x - pad;
        Write(g, title, Semi(10), Ink, new Rectangle(x, middle - S(21), room, S(20)));
        Write(g, detail, Semi(11.5f), accent, new Rectangle(x, middle, room, S(22)));
    }
}

internal sealed class TileStrip : Control
{
    private List<(string Title, string Detail, bool Warn, object Item)> tiles = [];
    private int hover = -1;

    public TileStrip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Height = S(68);
        Cursor = Cursors.Hand;
    }

    public event Action<object>? Picked;
    public int Count => tiles.Count;

    public void SetTiles(IEnumerable<(string Title, string Detail, bool Warn, object Item)> items)
    {
        tiles = items.ToList();
        hover = -1;
        Invalidate();
    }

    private Rectangle[] Slots()
    {
        int gap = S(10), min = S(150);
        int count = Math.Min(tiles.Count, Math.Max(1, (Width + gap) / (min + gap)));
        if (count == 0) return [];
        int width = (Width - gap * (count - 1)) / count;
        return Enumerable.Range(0, count).Select(i => new Rectangle(i * (width + gap), 0, width, Height - 1)).ToArray();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Behind(this));
        var slots = Slots();
        for (int i = 0; i < slots.Length; i++)
        {
            var tile = tiles[i];
            bool hot = i == hover;
            Theme.Fill(g, slots[i], S(6), hot ? AccentSoft : Surface, hot ? Accent : Line);
            var inner = Rectangle.Inflate(slots[i], -S(14), 0);
            Write(g, tile.Title, Semi(10), Ink, new Rectangle(inner.X, slots[i].Y + S(12), inner.Width, S(22)));
            Write(g, tile.Detail, Num(10), tile.Warn ? Danger : hot ? Ink : Muted,
                  new Rectangle(inner.X, slots[i].Bottom - S(30), inner.Width, S(20)));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = Array.FindIndex(Slots(), slot => slot.Contains(e.Location));
        if (index != hover) { hover = index; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int index = Array.FindIndex(Slots(), slot => slot.Contains(e.Location));
        if (index >= 0 && e.Button == MouseButtons.Left) Picked?.Invoke(tiles[index].Item);
        base.OnMouseClick(e);
    }

    public void Pick(int index) => Picked?.Invoke(tiles[index].Item);
}

internal sealed class BarChart : Control
{
    private List<(string Label, string Tip, decimal Value)> bars = [];
    private int hover = -1;

    public BarChart()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Surface;
    }

    public string EmptyText { get; set; } = "Bu dönemde satış yok";

    public void SetBars(IEnumerable<(string Label, string Tip, decimal Value)> data)
    {
        bars = data.ToList();
        hover = -1;
        Invalidate();
    }

    private static decimal Nice(decimal raw)
    {
        if (raw <= 0) return 1;
        double exponent = Math.Floor(Math.Log10((double)raw));
        double fraction = (double)raw / Math.Pow(10, exponent);
        double nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10;
        return (decimal)(nice * Math.Pow(10, exponent));
    }

    private Rectangle Plot() => new(S(52), S(34), Math.Max(1, Width - S(60)), Math.Max(1, Height - S(34) - S(28)));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var plot = Plot();
        decimal max = bars.Count == 0 ? 0 : bars.Max(bar => bar.Value);
        if (bars.Count == 0 || max == 0)
        {
            using (var axis = new Pen(Line)) g.DrawLine(axis, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
            Write(g, EmptyText, Semi(10), Subtle, plot, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        decimal step = Nice(max / 4);
        decimal top = step * 4;
        using var grid = new Pen(LineSoft, 1) { DashStyle = DashStyle.Dash };
        for (int i = 0; i <= 4; i++)
        {
            int y = plot.Bottom - (int)(plot.Height * i / 4f);
            using (var axis = new Pen(Line)) g.DrawLine(i == 0 ? axis : grid, plot.Left, y, plot.Right, y);
            Write(g, Compact(step * i), Num(8.5f), Subtle, new Rectangle(0, y - S(9), plot.Left - S(10), S(18)),
                  TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        float slot = plot.Width / (float)bars.Count;
        float width = Math.Min(slot * 0.62f, S(38));
        int labelWidth = bars.Max(bar => Measure(bar.Label, Body(8.5f)).Width) + S(8);
        int every = Math.Max(1, (int)Math.Ceiling(labelWidth / slot));
        for (int i = 0; i < bars.Count; i++)
        {
            float center = plot.Left + slot * i + slot / 2;
            float height = (float)(bars[i].Value / top) * plot.Height;
            if (bars[i].Value > 0) height = Math.Max(height, S(3));
            var rect = new RectangleF(center - width / 2, plot.Bottom - height, width, height);
            if (height > 0)
                Theme.Fill(g, rect, Math.Min(S(3), width / 2), i == hover ? Accent : hover >= 0 ? Hex(0x9FC2AE) : Primary);
            if (i % every == 0 || i == hover)
                Write(g, bars[i].Label, i == hover ? Head(8.5f) : Num(8.5f), i == hover ? Ink : Muted,
                      new Rectangle((int)(center - labelWidth / 2f), plot.Bottom + S(6), labelWidth, S(18)),
                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (hover >= 0)
        {
            var tip = bars[hover].Tip;
            var size = Measure(tip, Semi(9));
            float center = plot.Left + slot * hover + slot / 2;
            float barTop = plot.Bottom - Math.Max((float)(bars[hover].Value / top) * plot.Height, 0);
            var box = new Rectangle(0, 0, size.Width + S(20), S(28));
            box.X = (int)Math.Clamp(center - box.Width / 2f, 0, Width - box.Width);
            box.Y = (int)Math.Max(0, barTop - box.Height - S(6));
            Theme.Fill(g, box, S(7), Night);
            Write(g, tip, Semi(9), Color.White, box, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var plot = Plot();
        int index = -1;
        if (bars.Count > 0 && e.X >= plot.Left && e.X < plot.Right)
            index = Math.Min(bars.Count - 1, (int)((e.X - plot.Left) / (plot.Width / (float)bars.Count)));
        if (index != hover) { hover = index; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
}

internal sealed class SmoothGrid : DataGridView
{
    private int hoverRow = -1;

    public SmoothGrid()
    {
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        ReadOnly = true;
        MultiSelect = false;
        VirtualMode = true;
        AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToResizeRows = AllowUserToResizeColumns = false;
        AllowUserToOrderColumns = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        RowHeadersVisible = false;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.None;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        EnableHeadersVisualStyles = false;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = S(42);
        RowTemplate.Height = S(48);
        BackgroundColor = Surface;
        GridColor = LineSoft;
        DefaultCellStyle.Font = Body(10);
        DefaultCellStyle.ForeColor = Ink;
        DefaultCellStyle.BackColor = Surface;
        DefaultCellStyle.SelectionBackColor = Selection;
        DefaultCellStyle.SelectionForeColor = Ink;
        ColumnHeadersDefaultCellStyle.BackColor = Surface;
        ColumnHeadersDefaultCellStyle.Font = Head(8.5f);
        ColumnHeadersDefaultCellStyle.ForeColor = Muted;
        ScrollBars = ScrollBars.Vertical;
        ShowCellToolTips = false;
        StandardTab = true;
        Margin = Padding.Empty;
    }

    public event Action<int>? RowChosen;
    public Func<DataGridViewCellPaintingEventArgs, Rectangle, bool>? PaintContent;
    public string EmptyText { get; set; } = "";
    public bool Dashed { get; set; }
    public bool Passive { get; set; }
    public int Selected => CurrentCell?.RowIndex ?? -1;

    public DataGridViewTextBoxColumn Add(string header, float weight = 100, int width = 0,
                                         DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
    {
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = header, FillWeight = Math.Max(1, weight), SortMode = DataGridViewColumnSortMode.NotSortable,
            AutoSizeMode = width > 0 ? DataGridViewAutoSizeColumnMode.None : DataGridViewAutoSizeColumnMode.Fill
        };
        if (width > 0) column.Width = S(width);
        column.DefaultCellStyle.Alignment = align;
        Columns.Add(column);
        return column;
    }

    public void Reload(int count, int select = -1)
    {
        int keep = select >= 0 ? select : Selected;
        if (RowCount != count)
        {
            RowCount = 0;
            RowCount = count;
        }
        if (count > 0 && keep >= 0)
        {
            keep = Math.Min(keep, count - 1);
            CurrentCell = Rows[keep].Cells[0];
            if (select >= 0 && !Rows[keep].Displayed) FirstDisplayedScrollingRowIndex = keep;
        }
        Invalidate();
    }

    public void Pick(int row)
    {
        if (row < 0 || row >= RowCount) return;
        CurrentCell = Rows[row].Cells[0];
        if (!Rows[row].Displayed) FirstDisplayedScrollingRowIndex = row;
    }

    public void Choose(int row) { if (row >= 0 && row < RowCount) RowChosen?.Invoke(row); }

    protected override void OnCellDoubleClick(DataGridViewCellEventArgs e)
    {
        base.OnCellDoubleClick(e);
        if (e.RowIndex >= 0) RowChosen?.Invoke(e.RowIndex);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Enter && Selected >= 0) { RowChosen?.Invoke(Selected); return true; }
        return base.ProcessDialogKey(keyData);
    }

    protected override bool ProcessDataGridViewKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None && Selected >= 0) { RowChosen?.Invoke(Selected); return true; }
        return base.ProcessDataGridViewKey(e);
    }

    protected override void OnCellMouseEnter(DataGridViewCellEventArgs e)
    {
        base.OnCellMouseEnter(e);
        if (e.RowIndex == hoverRow) return;
        int old = hoverRow;
        hoverRow = e.RowIndex;
        if (old >= 0 && old < RowCount) InvalidateRow(old);
        if (hoverRow >= 0) InvalidateRow(hoverRow);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        int old = hoverRow;
        hoverRow = -1;
        if (old >= 0 && old < RowCount) InvalidateRow(old);
    }

    public bool IsHover(int row) => row == hoverRow;

    protected override void OnRowPrePaint(DataGridViewRowPrePaintEventArgs e)
    {
        e.PaintParts &= ~DataGridViewPaintParts.Focus;
        base.OnRowPrePaint(e);
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.Handled || e.Graphics is not { } g) return;
        var bounds = e.CellBounds;
        int pad = S(14);
        var alignment = e.ColumnIndex >= 0 ? Columns[e.ColumnIndex].DefaultCellStyle.Alignment : DataGridViewContentAlignment.MiddleLeft;
        var flags = alignment switch
        {
            DataGridViewContentAlignment.MiddleRight => TextFormatFlags.Right,
            DataGridViewContentAlignment.MiddleCenter => TextFormatFlags.HorizontalCenter,
            _ => TextFormatFlags.Left
        } | TextFormatFlags.VerticalCenter;
        if (e.RowIndex < 0)
        {
            using (var brush = new SolidBrush(Surface)) g.FillRectangle(brush, bounds);
            using (var pen = new Pen(Line)) g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            if (e.ColumnIndex >= 0)
                Write(g, Columns[e.ColumnIndex].HeaderText.ToUpper(Turkish), Head(8.5f), Muted,
                      Rectangle.Inflate(bounds, -pad, 0), flags);
            e.Handled = true;
            return;
        }
        bool selected = !Passive && (e.State & DataGridViewElementStates.Selected) != 0;
        var back = selected ? Selection : e.RowIndex == hoverRow ? RowHover : Surface;
        using (var brush = new SolidBrush(back)) g.FillRectangle(brush, bounds);
        using (var pen = new Pen(Dashed ? Line : LineSoft) { DashStyle = Dashed ? DashStyle.Dash : DashStyle.Solid })
            g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        if (selected && e.ColumnIndex == 0)
            using (var marker = new SolidBrush(Accent)) g.FillRectangle(marker, bounds.Left, bounds.Top + S(8), S(3), bounds.Height - S(16));
        var content = Rectangle.Inflate(bounds, -pad, 0);
        if (PaintContent?.Invoke(e, content) != true)
            Write(g, e.FormattedValue?.ToString() ?? "", e.CellStyle?.Font ?? Font, e.CellStyle?.ForeColor ?? Ink, content, flags);
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (RowCount > 0 || EmptyText.Length == 0) return;
        var g = e.Graphics;
        int top = ColumnHeadersVisible ? ColumnHeadersHeight : 0;
        var parts = EmptyText.Split('\n');
        int icon = EmptyGlyph.Length > 0 ? S(64) : 0, line = S(24);
        int y = top + (Height - top - icon - line * parts.Length) / 2;
        var center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
        if (icon > 0)
        {
            var circle = new Rectangle((Width - S(52)) / 2, y, S(52), S(52));
            Theme.Fill(g, circle, S(26), Hex(0xEFE9DF));
            Theme.Glyph(g, EmptyGlyph, 16, Subtle, circle);
            y += icon;
        }
        for (int i = 0; i < parts.Length; i++)
            Write(g, parts[i], i == 0 ? Semi(10.5f) : Body(9.5f), i == 0 ? Muted : Subtle,
                  new Rectangle(S(16), y + i * line, Width - S(32), line), center);
    }

    public string EmptyGlyph { get; set; } = "";

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (RowCount == 0) Invalidate();
    }

    public static void Pill(Graphics g, Rectangle content, string text, Color fore, Color back, TextFormatFlags align)
    {
        var size = Measure(text, Head(9));
        int width = Math.Min(size.Width + S(18), content.Width), height = S(24);
        int x = (align & TextFormatFlags.Right) != 0 ? content.Right - width
              : (align & TextFormatFlags.HorizontalCenter) != 0 ? content.Left + (content.Width - width) / 2
              : content.Left;
        var box = new Rectangle(x, content.Top + (content.Height - height) / 2, width, height);
        Theme.Fill(g, box, S(4), back);
        Write(g, text, Head(9), fore, box, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    public static void TwoLines(Graphics g, Rectangle content, string first, string second, Color secondColor)
    {
        int half = content.Height / 2;
        Write(g, first, Semi(10), Ink, new Rectangle(content.X, content.Y + half - S(20), content.Width, S(20)));
        Write(g, second, Num(9), secondColor, new Rectangle(content.X, content.Y + half + S(1), content.Width, S(18)));
    }
}

internal sealed class Toast : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 3600 };
    private string message = "";
    private bool error;

    public Toast()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Night;
        Font = Semi(10);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        timer.Tick += (_, _) => { timer.Stop(); Hide(); };
        Click += (_, _) => Hide();
    }

    public string Message => message;
    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000080;
            return parameters;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.RoundCorners(Handle);
    }

    public void Pop(Form owner, Rectangle area, string text, bool isError)
    {
        message = text;
        error = isError;
        if (!owner.Visible || owner.WindowState == FormWindowState.Minimized) return;
        int width = Math.Min(area.Width - S(80), Measure(text, Font).Width + S(76));
        Size = new(width, S(52));
        Location = new(area.Left + (area.Width - width) / 2, area.Bottom - Height - S(28));
        if (Owner != owner) Owner = owner;
        if (!Visible) Show();
        Invalidate();
        timer.Stop();
        timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Night);
        int chip = S(26);
        var circle = new Rectangle(S(14), (Height - chip) / 2, chip, chip);
        Theme.Fill(g, circle, S(6), error ? Hex(0xE5735F) : Accent);
        Theme.Glyph(g, error ? "!" : Glyphs.Check, error ? 11 : 9, Night, circle);
        Write(g, message, Font, Hex(0xF6F1E7), new Rectangle(circle.Right + S(12), 0, Width - circle.Right - S(26), Height));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
