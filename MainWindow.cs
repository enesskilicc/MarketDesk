using Npgsql;
using static MarketDesk.Theme;

namespace MarketDesk;

internal abstract class View : UserControl
{
    protected View(MainWindow shell)
    {
        Shell = shell;
        Dock = DockStyle.Fill;
        BackColor = Canvas;
        Margin = Padding.Empty;
        Visible = false;
    }

    protected MainWindow Shell { get; }
    protected Market Market => Shell.Market;
    public abstract string Heading { get; }
    public virtual string Subheading => "";
    public virtual Control[] Actions => [];
    public virtual void Activate() { }
    public virtual bool HandleKey(Keys key) => false;
    protected DialogResult Present(Form dialog) => Dialog.Present(dialog, Shell);
}

internal sealed class MainWindow : Form
{
    private readonly Panel host;
    private readonly FlowLayoutPanel actions;
    private readonly Label heading;
    private readonly Label subheading;
    private readonly TodayCard today = new();
    private readonly Toast toast = new();
    private readonly List<(RoundButton Button, View View)> nav = [];
    private View? current;

    public MainWindow(Market market)
    {
        Market = market;
        Text = "MarketDesk";
        Icon = (Environment.ProcessPath is { } exe ? System.Drawing.Icon.ExtractAssociatedIcon(exe) : null) ?? AppIcon();
        Font = Body(10);
        ForeColor = Ink;
        BackColor = Canvas;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new(S(1180), S(720));
        Size = new(S(1380), S(880));
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;

        var sidebar = new Panel { Dock = DockStyle.Left, Width = S(252), BackColor = Night, Padding = Pad(16, 22, 16, 18) };
        var menu = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Night
        };
        Kit.Compose(sidebar, new Logo(), Ui.Gap(30), today, Ui.Gap(12, DockStyle.Bottom), menu);

        Sales = new SalesView(this);
        Inventory = new InventoryView(this);
        Customers = new CustomersView(this);
        Reports = new ReportsView(this);
        Stats = new StatsView(this);
        DayEnds = new DayEndsView(this);
        void Item(View view, string label, string glyph, string name)
        {
            var button = new RoundButton(label, Tone.Nav, glyph)
            {
                AutoSize = false, Width = S(220), Height = S(44), Tall = S(44), AlignLeft = true, Font = Head(10.5f),
                GlyphSize = 11.5f, Margin = new(0, 0, 0, S(4)), Name = name, Focusable = false, Indent = S(16)
            };
            button.Click += (_, _) => Navigate(view);
            nav.Add((button, view));
            menu.Controls.Add(button);
        }
        Item(Sales, "Satış", Glyphs.Cart, "nav-sales");
        Item(Inventory, "Ürünler ve Stok", Glyphs.Box, "nav-inventory");
        Item(Customers, "Veresiye defteri", Glyphs.People, "nav-customers");
        var group = Ui.Label("RAPORLAR", Head(8.5f), NightMuted);
        group.Margin = new(S(16), S(22), 0, S(10));
        menu.Controls.Add(group);
        Item(Reports, "Satış raporu", Glyphs.Chart, "nav-reports");
        Item(Stats, "İstatistikler", Glyphs.Pie, "nav-stats");
        Item(DayEnds, "Gün sonları", Glyphs.Receipt, "nav-dayends");

        var content = new Panel { Dock = DockStyle.Fill, Padding = Pad(32, 24, 32, 28), BackColor = Canvas };
        var header = new Panel { Dock = DockStyle.Top, Height = S(78) };
        heading = Ui.Label("", Head(22), Ink);
        heading.Location = new(0, 0);
        subheading = Ui.Label("", Body(10), Muted);
        subheading.Location = new(S(2), S(44));
        actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new(0, S(4), 0, 0)
        };
        header.Controls.Add(actions);
        header.Controls.Add(heading);
        header.Controls.Add(subheading);
        host = new Panel { Dock = DockStyle.Fill };
        host.Controls.AddRange([Sales, Inventory, Customers, Reports, Stats, DayEnds]);
        Kit.Compose(content, header, host);
        Controls.Add(content);
        Controls.Add(sidebar);
        dayClock.Tick += (_, _) => CloseDays();
        Load += (_, _) =>
        {
            Navigate(Sales);
            CloseDays();
            dayClock.Start();
        };
    }

    private readonly System.Windows.Forms.Timer dayClock = new() { Interval = 20_000 };
    private DateTime checkedDay;

    public Market Market { get; }
    public SalesView Sales { get; }
    public InventoryView Inventory { get; }
    public CustomersView Customers { get; }
    public ReportsView Reports { get; }
    public StatsView Stats { get; }
    public DayEndsView DayEnds { get; }
    public int ClosedOnStart { get; private set; } = -1;

    public void CloseDays()
    {
        var now = Now;
        if (now.Date == checkedDay) return;
        Run(() =>
        {
            int closed = Market.CloseDays(now);
            checkedDay = now.Date;
            if (ClosedOnStart < 0) ClosedOnStart = closed;
            if (closed == 0) return;
            var day = now.Date.AddDays(-1).ToString("d MMMM", Turkish);
            Notify(closed == 1 ? $"{day} gün sonu alındı." : $"Eksik {closed} günün gün sonu alındı (son: {day}).");
            if (current == DayEnds) DayEnds.Reload();
            RefreshToday();
        });
    }
    public View? Current => current;
    public string LastMessage { get; private set; } = "";

    public void Navigate(View view)
    {
        if (current != view)
        {
            SuspendLayout();
            if (current is not null) current.Visible = false;
            current = view;
            view.Visible = true;
            actions.Controls.Clear();
            actions.Controls.AddRange(view.Actions);
            foreach (var item in nav) item.Button.Selected = item.View == view;
            ResumeLayout(true);
        }
        UpdateHeader(view);
        Run(view.Activate);
        Run(RefreshToday);
    }

    public void UpdateHeader(View view)
    {
        if (view != current) return;
        heading.Text = view.Heading;
        subheading.Text = view.Subheading;
    }

    public void RefreshToday()
    {
        var (start, end) = Market.Period(ReportPeriod.Today, Now);
        var report = Market.Reports(start, end);
        today.Set(report.Total, report.Count);
    }

    public void Notify(string message, bool error = false)
    {
        LastMessage = message;
        if (!Visible) return;
        toast.Pop(this, host.RectangleToScreen(host.ClientRectangle), message, error);
    }

    public bool Run(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NpgsqlException or OverflowException or IOException)
        {
            Notify(error is NpgsqlException ? "Veritabanı işlemi tamamlanamadı. Bağlantıyı kontrol edin." : error.Message, true);
            return false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (current is not null && ActiveForm == this && current.HandleKey(keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMove(EventArgs e)
    {
        base.OnMove(e);
        if (toast.Visible) toast.Hide();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            toast.Dispose();
            dayClock.Dispose();
        }
        base.Dispose(disposing);
    }
}
