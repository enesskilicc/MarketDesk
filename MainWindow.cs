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

        var sidebar = new Panel { Dock = DockStyle.Left, Width = S(252), BackColor = Surface, Padding = Pad(16, 22, 17, 18) };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Line);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };
        var menu = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Height = S(3 * 52), Margin = Padding.Empty, Padding = Padding.Empty
        };
        var settings = new RoundButton("Bağlantı ayarları", Tone.Ghost, Glyphs.Settings)
        {
            Dock = DockStyle.Bottom, AutoSize = false, Height = S(42), AlignLeft = true, Font = Body(9.5f),
            GlyphSize = 10.5f, Focusable = false
        };
        settings.Click += (_, _) => ChangeConnection();
        Kit.Compose(sidebar, new Logo(), Ui.Gap(30), settings, Ui.Gap(10, DockStyle.Bottom), today, menu);

        Sales = new SalesView(this);
        Inventory = new InventoryView(this);
        Reports = new ReportsView(this);
        foreach (var (view, glyph, name) in new (View, string, string)[]
                 {
                     (Sales, Glyphs.Cart, "nav-sales"), (Inventory, Glyphs.Box, "nav-inventory"), (Reports, Glyphs.Chart, "nav-reports")
                 })
        {
            var button = new RoundButton(view.Heading, Tone.Nav, glyph)
            {
                AutoSize = false, Width = S(219), Height = S(46), Tall = S(46), AlignLeft = true, Font = Semi(10.5f),
                GlyphSize = 12, Margin = new(0, 0, 0, S(6)), Name = name, Focusable = false
            };
            button.Click += (_, _) => Navigate(view);
            nav.Add((button, view));
            menu.Controls.Add(button);
        }

        var content = new Panel { Dock = DockStyle.Fill, Padding = Pad(32, 24, 32, 28), BackColor = Canvas };
        var header = new Panel { Dock = DockStyle.Top, Height = S(78) };
        heading = Ui.Label("", Semi(21), Ink);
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
        host.Controls.Add(Sales);
        host.Controls.Add(Inventory);
        host.Controls.Add(Reports);
        Kit.Compose(content, header, host);
        Controls.Add(content);
        Controls.Add(sidebar);
        Load += (_, _) => Navigate(Sales);
    }

    public Market Market { get; }
    public SalesView Sales { get; }
    public InventoryView Inventory { get; }
    public ReportsView Reports { get; }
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

    private void ChangeConnection()
    {
        using var dialog = new ConnectionDialog(Settings.Load()) { ShowInTaskbar = false };
        if (Dialog.Present(dialog, this) != DialogResult.OK) return;
        using var confirm = new ConfirmDialog("Bağlantı kaydedildi", "Yeni bağlantının kullanılması için MarketDesk yeniden başlatılacak.",
                                              "Şimdi yeniden başlat", Tone.Primary, "Sonra");
        if (Dialog.Present(confirm, this) == DialogResult.OK) Application.Restart();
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
        if (disposing) toast.Dispose();
        base.Dispose(disposing);
    }
}
