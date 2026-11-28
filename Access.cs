using static MarketDesk.Theme;

namespace MarketDesk;

internal sealed class LoginDialog : Dialog
{
    private int attempts;

    public LoginDialog(Market market) : base("Hoş geldiniz", "Kasayı açmak için şifrenizi girin.", 420)
    {
        Text = "MarketDesk";
        ShowInTaskbar = true;
        Icon = AppIcon();
        var logo = new Logo(false) { Dock = DockStyle.None, Width = ContentWidth, Height = S(52), Margin = new(0, 0, 0, S(22)) };
        Stack.Controls.Add(logo);
        Stack.Controls.SetChildIndex(logo, 0);
        var password = Field("Şifre", "", size: 13);
        password.Box.UseSystemPasswordChar = true;
        password.Name = "login-password";
        Action("Giriş yap", Tone.Primary, () =>
        {
            if (market.CheckPassword(password.Value)) return true;
            attempts++;
            Thread.Sleep(Math.Min(2000, 250 * attempts));
            password.Value = "";
            Fail("Şifre hatalı. Tekrar deneyin.", password);
            return false;
        });
        Dismiss("Çıkış");
        var change = new RoundButton("Şifreyi değiştir", Tone.Ghost) { Tall = S(42), Margin = Padding.Empty, Focusable = false, Font = Semi(9.5f) };
        change.Click += (_, _) =>
        {
            using var dialog = new PasswordDialog(market, true);
            if (Present(dialog, this) != DialogResult.OK) return;
            Fail("Şifre değiştirildi. Yeni şifrenizle giriş yapın.");
            password.Box.Focus();
        };
        Footer.Controls.Add(change);
        Shown += (_, _) => { Activate(); password.Box.Focus(); };
    }
}

internal sealed class PasswordDialog : Dialog
{
    public PasswordDialog(Market market, bool change)
        : base(change ? "Şifreyi değiştir" : "Kasa şifresi belirleyin",
               change ? "Mevcut şifrenizi ve yeni şifrenizi girin." : "MarketDesk her açılışta bu şifreyi soracak. En az 4 karakter olmalı.", 420)
    {
        Text = "MarketDesk";
        if (!change)
        {
            ShowInTaskbar = true;
            Icon = AppIcon();
        }
        InputField Secret(string caption)
        {
            var field = Field(caption);
            field.Box.UseSystemPasswordChar = true;
            return field;
        }
        var current = change ? Secret("Mevcut şifre") : null;
        var next = Secret("Yeni şifre");
        var repeat = Secret("Yeni şifre (tekrar)");
        Action("Şifreyi kaydet", Tone.Primary, () =>
        {
            if (next.Value.Length < 4) { Fail("Şifre en az 4 karakter olmalı.", next); return false; }
            if (next.Value != repeat.Value) { Fail("Şifreler aynı değil.", repeat); return false; }
            if (current is not null)
            {
                if (!market.CheckPassword(current.Value)) { Fail("Mevcut şifre hatalı.", current); return false; }
                market.SetPassword(next.Value);
            }
            else market.SetPassword(next.Value);
            return true;
        }, Glyphs.Check);
        Dismiss();
        Shown += (_, _) => { Activate(); (current ?? next).Box.Focus(); };
    }
}
