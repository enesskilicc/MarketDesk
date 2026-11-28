using System.Globalization;
using Npgsql;

namespace MarketDesk;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        ApplicationConfiguration.Initialize();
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
        try
        {
            string configPath = Path.Combine(AppContext.BaseDirectory, "connection.txt");
            string? connection = Environment.GetEnvironmentVariable("MARKETDESK_CONNECTION");
            if (string.IsNullOrWhiteSpace(connection) && File.Exists(configPath))
                connection = File.ReadAllText(configPath).Trim();
            if (string.IsNullOrWhiteSpace(connection))
            {
                MessageBox.Show("PostgreSQL bağlantısını ayarlamak için README.md içindeki kurulum adımlarını izleyin.",
                                "MarketDesk", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var dataSource = NpgsqlDataSource.Create(connection);
            var market = new Market(dataSource);
            market.Initialize();
            Application.Run(new MainWindow(market));
        }
        catch (Exception error) when (error is NpgsqlException or ArgumentException or IOException or InvalidOperationException)
        {
            MessageBox.Show("MarketDesk başlatılamadı. PostgreSQL ayarlarını ve veritabanına erişimi kontrol edin.",
                            "MarketDesk", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
