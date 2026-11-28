using Npgsql;

namespace MarketDesk;

internal sealed class EntryDialog : Form
{
    private readonly FlowLayoutPanel fields = new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = true, Padding = new(20)
    };

    public EntryDialog(string title)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        Font = new("Segoe UI", 11);
        ClientSize = new(440, 120);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Controls.Add(fields);
    }

    private void Add(string label, Control field)
    {
        fields.Controls.Add(new Label { Text = label, AutoSize = true });
        field.Width = 382;
        field.Margin = new(3, 4, 3, 11);
        fields.Controls.Add(field);
        ClientSize = new(440, ClientSize.Height + 59);
    }

    public TextBox TextField(string label, string value, int length)
    {
        var field = new TextBox { Text = value, MaxLength = length };
        Add(label, field);
        return field;
    }

    public NumericUpDown NumberField(string label, decimal value, int decimals)
    {
        var field = new NumericUpDown
        {
            Maximum = decimals == 0 ? int.MaxValue : 999999999.99m,
            DecimalPlaces = decimals, Value = value, ThousandsSeparator = true
        };
        Add(label, field);
        return field;
    }

    public void Save(Action action)
    {
        var buttons = new FlowLayoutPanel { AutoSize = true };
        var save = new Button
        {
            Text = "Kaydet", AutoSize = true, BackColor = Color.FromArgb(82, 65, 210),
            ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Padding = new(7, 2, 7, 2)
        };
        var cancel = new Button { Text = "Vazgeç", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            try { action(); DialogResult = DialogResult.OK; }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NpgsqlException)
            {
                var message = error is NpgsqlException ? "Veritabanına kaydedilemedi." : error.Message;
                MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        fields.Controls.Add(buttons);
        AcceptButton = save;
        CancelButton = cancel;
    }
}
