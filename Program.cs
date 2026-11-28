using System.Globalization;
using System.Net.Sockets;
using Npgsql;

namespace MarketDesk;

internal static class Settings
{
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarketDesk");
    public static string FilePath => Path.Combine(Folder, "connection.txt");
    public static string LegacyPath => Path.Combine(AppContext.BaseDirectory, "connection.txt");

    public static string? Load()
    {
        var variable = Environment.GetEnvironmentVariable("MARKETDESK_CONNECTION");
        if (!string.IsNullOrWhiteSpace(variable)) return variable.Trim();
        foreach (var path in new[] { FilePath, LegacyPath })
        {
            if (!File.Exists(path)) continue;
            var text = File.ReadAllText(path).Trim();
            if (text.Length > 0) return text;
        }
        return null;
    }

    public static void Save(string connection)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, connection);
    }

    public static string Prepare(NpgsqlConnectionStringBuilder target)
    {
        try
        {
            using var probe = new NpgsqlConnection(target.ConnectionString);
            probe.Open();
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            var admin = new NpgsqlConnectionStringBuilder(target.ConnectionString) { Database = "postgres" };
            using (var db = new NpgsqlConnection(admin.ConnectionString))
            {
                db.Open();
                using var create = new NpgsqlCommand($"CREATE DATABASE \"{target.Database!.Replace("\"", "\"\"")}\"", db);
                create.ExecuteNonQuery();
            }
            using var check = new NpgsqlConnection(target.ConnectionString);
            check.Open();
        }
        return target.ConnectionString;
    }

    public static string Explain(Exception error) => error switch
    {
        PostgresException { SqlState: "28P01" } => "Kullanıcı adı veya şifre hatalı.",
        PostgresException { SqlState: "28000" } => "Bu kullanıcının sunucuya bağlanma izni yok.",
        PostgresException { SqlState: "42501" } => "Kullanıcının bu işlem için yetkisi yok. Veritabanını önceden oluşturun veya yetki verin.",
        PostgresException { SqlState: "3D000" } => "Veritabanı bulunamadı.",
        NpgsqlException { InnerException: SocketException or TimeoutException } or TimeoutException =>
            "Sunucuya ulaşılamadı. Sunucu adını, portu ve PostgreSQL servisinin çalıştığını kontrol edin.",
        IOException or UnauthorizedAccessException => "Ayar dosyası kaydedilemedi.",
        ArgumentException => "Bağlantı bilgileri geçersiz.",
        _ => "Bağlanılamadı: " + error.Message
    };
}

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
        ApplicationConfiguration.Initialize();
        using (var screen = Graphics.FromHwnd(IntPtr.Zero)) Theme.Dpi = screen.DpiX;
        if (args is ["--integration-test", var output])
        {
            try
            {
                using var testSource = NpgsqlDataSource.Create(
                    Environment.GetEnvironmentVariable("MARKETDESK_TEST_CONNECTION") ??
                    throw new InvalidOperationException("MARKETDESK_TEST_CONNECTION is required."));
                File.WriteAllText(output, IntegrationTest.Run(testSource));
            }
            catch (Exception error)
            {
                File.WriteAllText(output, error.ToString());
                Environment.ExitCode = 1;
            }
            return;
        }
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show("Beklenmeyen bir hata oluştu. İşleminizi tekrar deneyin.\n\n" + e.Exception.Message,
                            "MarketDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        string? connection = Settings.Load();
        string? problem = null;
        while (true)
        {
            if (connection is null || problem is not null)
            {
                using var dialog = new ConnectionDialog(connection, problem);
                if (dialog.ShowDialog() != DialogResult.OK) return;
                connection = dialog.Connection;
            }
            Market market;
            NpgsqlDataSource? source = null;
            try
            {
                source = NpgsqlDataSource.Create(connection);
                market = new Market(source);
                market.Initialize();
            }
            catch (Exception error) when (error is NpgsqlException or ArgumentException or TimeoutException)
            {
                source?.Dispose();
                problem = Settings.Explain(error);
                continue;
            }
            using (source)
            {
                using (Form gate = market.HasPassword() ? new LoginDialog(market) : new PasswordDialog(market, false))
                    if (gate.ShowDialog() != DialogResult.OK) return;
                using var window = new MainWindow(market);
                Application.Run(window);
            }
            return;
        }
    }
}
