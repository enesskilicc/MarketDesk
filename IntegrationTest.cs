using Npgsql;

namespace MarketDesk;

internal static class IntegrationTest
{
    public static string Run(NpgsqlDataSource source)
    {
        var market = new Market(source);
        market.Initialize();
        Check(market.Products().Count == 0, "Expected an empty dedicated test database.");
        int bread = market.Save(null, "Ekmek", "001234", 12.75m, 10);
        int milk = market.Save(null, "Süt", "004567", 30.25m, 4);
        ExpectFailure(() => market.Save(null, "Duplicate", "001234", 2, 1), "duplicate barcode");
        market.Count(bread, 8);
        using (var audit = source.CreateCommand("SELECT counted - previous FROM stock_counts"))
            Check((int?)audit.ExecuteScalar() == -2, "Inventory audit");
        Product ProductById(int id) => market.Products().Single(product => product.Id == id);
        market.Sell([new(ProductById(bread), 2), new(ProductById(milk), 1)], "Nakit");
        market.Sell([new(ProductById(bread), 1)], "Kart / POS");
        Check(ProductById(bread).Stock == 5 && ProductById(milk).Stock == 3, "Stock after checkout");
        ExpectFailure(() => market.Sell([new(ProductById(bread), 1), new(ProductById(milk), 4)], "Nakit"), "insufficient stock");
        Check(ProductById(bread).Stock == 5 && ProductById(milk).Stock == 3, "Failed sale leaves stock intact");
        var oldPrice = ProductById(bread);
        market.Save(bread, "Tam Buğday Ekmeği", "001234", 14m, 0);
        ExpectFailure(() => market.Sell([new(oldPrice, 1)], "Nakit"), "stale cart price");
        var turkey = TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");
        var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, turkey);
        var (start, end) = Market.Period(1, today);
        var report = market.Reports(start, end);
        Check(report.Sales.Count == 2, "Failed sales are excluded");
        Check(report.Sales.Where(sale => sale.Payment == "Nakit").Sum(sale => sale.Total) == 55.75m, "Cash total");
        Check(report.Sales.Where(sale => sale.Payment == "Kart / POS").Sum(sale => sale.Total) == 12.75m, "Card total");
        Check(report.Items[0] == new SoldItem("Tam Buğday Ekmeği", 3, 38.25m), "Product ranking and historical prices");
        Check(ProductById(bread).Stock == 5, "Product edit preserves stock");
        var boundary = Market.Period(1, new DateTime(2026, 11, 30));
        Check(boundary.Start == new DateTime(2026, 11, 29, 21, 0, 0, DateTimeKind.Utc), "Monday cutoff");
        Check(market.Reports(start.AddDays(-7), start).Sales.Count == 0, "Previous period excluded");

        using var window = new MainWindow(market);
        window.Show();
        Application.DoEvents();
        foreach (var screen in new[] { "Satış", "Ürünler ve Stok", "Raporlar" })
        {
            var nav = Descendants(window).OfType<Button>().Single(button => button.Text.EndsWith("   " + screen));
            nav.PerformClick();
            Application.DoEvents();
            Check(Descendants(window).OfType<DataGridView>().Any(grid => grid.Rows.Count > 0), $"{screen} UI renders data");
        }
        window.Close();
        return "PASS: PostgreSQL schema, product CRUD paths, barcode uniqueness, inventory count audit, cash/card checkout, atomic stock, stale price, period boundaries, ranking and three WinForms screens.";
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException($"Failed: {name}");
    }

    private static void ExpectFailure(Action action, string name)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException($"Expected rejection: {name}");
    }
}
