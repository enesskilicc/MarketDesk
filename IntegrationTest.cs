using Npgsql;

namespace MarketDesk;

internal static class IntegrationTest
{
    public static string Run(NpgsqlDataSource source)
    {
        var market = new Market(source);
        market.Initialize();
        market.Initialize();
        Check(market.Products().Count == 0, "Expected an empty dedicated test database.");
        int bread = market.Save(null, "Ekmek", "001234", 12.75m, 10);
        int milk = market.Save(null, "Süt", "004567", 30.25m, 4);
        ExpectFailure(() => market.Save(null, "Duplicate", "001234", 2, 1), "duplicate barcode");
        ExpectFailure(() => market.Save(null, "   ", "", 2, 1), "empty name");
        ExpectFailure(() => market.Save(null, "Kuruş", "", 1.234m, 1), "three decimal price");
        market.Count(bread, 8);
        using (var audit = source.CreateCommand("SELECT counted - previous FROM stock_counts"))
            Check((int?)audit.ExecuteScalar() == -2, "Inventory audit");
        Product ProductById(int id) => market.Products().Single(product => product.Id == id);
        market.Sell([new(ProductById(bread), 2), new(ProductById(milk), 1)], Market.Cash, 100m);
        market.Sell([new(ProductById(bread), 1)], Market.Card, 500m);
        Check(ProductById(bread).Stock == 5 && ProductById(milk).Stock == 3, "Stock after checkout");
        ExpectFailure(() => market.Sell([new(ProductById(bread), 1), new(ProductById(milk), 4)], Market.Cash), "insufficient stock");
        ExpectFailure(() => market.Sell([new(ProductById(milk), 1)], Market.Cash, 10m), "cash below total");
        ExpectFailure(() => market.Sell([new(ProductById(milk), 1), new(ProductById(milk), 1)], Market.Cash), "duplicate cart lines");
        Check(ProductById(bread).Stock == 5 && ProductById(milk).Stock == 3, "Failed sale leaves stock intact");
        var oldPrice = ProductById(bread);
        market.Save(bread, "Tam Buğday Ekmeği", "001234", 14m, 0);
        ExpectFailure(() => market.Sell([new(oldPrice, 1)], Market.Cash), "stale cart price");

        var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Market.Zone);
        var (start, end) = Market.Period(ReportPeriod.ThisWeek, today);
        var report = market.Reports(start, end);
        Check(report.Sales.Count == 2, "Failed sales are excluded");
        Check(report.Cash == 55.75m && report.Card == 12.75m && report.Total == 68.50m, "Cash and card totals");
        Check(report.Items[0] == new SoldItem("Tam Buğday Ekmeği", 3, 38.25m), "Product ranking and historical prices");
        Check(ProductById(bread).Stock == 5, "Product edit preserves stock");
        var cashSale = report.Sales.Single(sale => sale.Payment == Market.Cash);
        var cardSale = report.Sales.Single(sale => sale.Payment == Market.Card);
        var detail = market.Detail(cashSale.Id);
        Check(detail.Received == 100m && detail.Lines.Count == 2 && detail.Lines.Sum(line => line.Amount) == 55.75m, "Sale detail and cash received");
        Check(market.Detail(cardSale.Id).Received is null, "Card sale stores no cash amount");

        Check(market.Receive(milk, 6) == 9 && ProductById(milk).Stock == 9, "Stock receipt adds quantity");
        ExpectFailure(() => market.Receive(milk, 0), "zero stock receipt");
        using (var receipts = source.CreateCommand("SELECT count(*) FROM stock_receipts"))
            Check((long?)receipts.ExecuteScalar() == 1, "Stock receipt audit");
        Check(market.TopSellers(DateTime.UtcNow.AddDays(-30), 8).First().Id == bread, "Top sellers");

        market.Cancel(cashSale.Id);
        Check(ProductById(bread).Stock == 7 && ProductById(milk).Stock == 10, "Cancel restores stock");
        ExpectFailure(() => market.Cancel(cashSale.Id), "double cancel");
        var afterCancel = market.Reports(start, end);
        Check(afterCancel.Sales.Count == 2 && afterCancel.CancelledCount == 1 && afterCancel.Count == 1, "Cancelled sale stays visible");
        Check(afterCancel.Total == 12.75m && afterCancel.Cash == 0, "Cancelled sale excluded from totals");
        Check(afterCancel.Items.Single() == new SoldItem("Tam Buğday Ekmeği", 1, 12.75m), "Cancelled sale excluded from ranking");
        Check(market.Revenue(start, end) == (12.75m, 1), "Revenue comparison query");
        Check(market.Detail(cashSale.Id).Sale.Cancelled, "Sale detail shows cancellation");

        var archived = ProductById(milk);
        market.Archive(milk);
        Check(market.Products().All(product => product.Id != milk), "Archived product hidden");
        ExpectFailure(() => market.Sell([new(archived, 1)], Market.Cash), "archived product cannot be sold");
        ExpectFailure(() => market.Archive(milk), "double archive");
        int milk2 = market.Save(null, "Süt 1 L", "004567", 32.5m, 12);
        Check(ProductById(milk2).Barcode == "004567", "Archived barcode can be reused");
        Check(market.Reports(start, end).Items.Count == 1, "Archived product keeps history");

        var boundary = Market.Period(ReportPeriod.ThisWeek, new DateTime(2026, 11, 30));
        Check(boundary.Start == new DateTime(2026, 11, 29, 21, 0, 0, DateTimeKind.Utc), "Monday cutoff");
        Check(boundary.End == new DateTime(2026, 12, 6, 21, 0, 0, DateTimeKind.Utc), "Week end");
        Check(Market.Days(ReportPeriod.Yesterday, new DateTime(2026, 3, 1, 10, 0, 0)) == (new DateTime(2026, 2, 28), new DateTime(2026, 3, 1)), "Yesterday");
        Check(Market.Days(ReportPeriod.LastMonth, new DateTime(2026, 1, 15)) == (new DateTime(2025, 12, 1), new DateTime(2026, 1, 1)), "Last month");
        Check(market.Reports(start.AddDays(-7), start).Sales.Count == 0, "Previous period excluded");

        Check(Theme.TryMoney("12,50", out var a) && a == 12.5m, "Money comma");
        Check(Theme.TryMoney("12.50", out var b) && b == 12.5m, "Money dot");
        Check(Theme.TryMoney("1.250,75 ₺", out var c) && c == 1250.75m, "Money thousands");
        Check(Theme.TryMoney("1.250", out var d) && d == 1250m, "Money Turkish thousands");
        Check(!Theme.TryMoney("abc", out _) && !Theme.TryMoney("-5", out _) && !Theme.TryMoney("1,999", out _), "Money rejects invalid");
        Check(CashDialog.Suggestions(37.5m).SequenceEqual([37.5m, 40m, 50m, 100m, 200m]), "Cash suggestions");
        Check(Csv.Items([new SoldItem("A;B", 2, 3.5m)]).Contains("1;\"A;B\";2;3,50"), "CSV escaping");
        Check(Kit.Rank(new Product(1, "Süt 1 L", "", 1, 1), "sut") == 1, "Search ignores Turkish accents");

        using var window = new MainWindow(market);
        window.WindowState = FormWindowState.Normal;
        window.Show();
        Application.DoEvents();
        foreach (var name in new[] { "nav-sales", "nav-inventory", "nav-reports" })
        {
            var nav = Descendants(window).OfType<RoundButton>().Single(button => button.Name == name);
            nav.PerformClick();
            Application.DoEvents();
            Check(Descendants(window.Current!).OfType<DataGridView>().Any(grid => grid.Visible && grid.RowCount > 0), $"{name} renders data");
        }

        window.Navigate(window.Sales);
        var sales = window.Sales;
        sales.SearchText = "001234";
        sales.Submit();
        Check(sales.Cart.Count == 1 && sales.Cart[0].Quantity == 1 && sales.SearchText == "", "Barcode scan adds to cart");
        sales.SearchText = "3*001234";
        sales.Submit();
        Check(sales.Cart.Single().Quantity == 4 && sales.Total == 56m, "Quantity prefix");
        sales.SearchText = "sut";
        Check(sales.Shown.Count == 1 && sales.Shown[0].Id == milk2, "Accent-insensitive search");
        sales.Submit();
        Check(sales.Cart.Count == 2, "Enter adds highlighted search result");
        Check(sales.QuickCount > 0, "Quick tiles show top sellers");
        sales.SearchText = "olmayan ürün";
        sales.Submit();
        Check(sales.SearchSelected && window.LastMessage.Contains("eşleşen ürün yok"), "Failed scan keeps text selected for the next scan");
        sales.SearchText = "";
        long id = sales.Complete(Market.Cash, 100m);
        Check(sales.Cart.Count == 0 && ProductById(bread).Stock == 3 && ProductById(milk2).Stock == 11, "UI checkout updates stock");
        Application.DoEvents();
        Check(sales.Notice.Visible && sales.Notice.Detail == "Para üstü: 11,50 ₺", "Change banner after cash sale");
        Check(market.Detail(id).Received == 100m, "UI checkout stores received cash");

        window.Navigate(window.Inventory);
        window.Inventory.FilterIndex = 1;
        Check(window.Inventory.Shown.All(p => p.Stock is > 0 and <= Theme.LowStock) && window.Inventory.Shown.Count == 1, "Low stock filter");
        window.Inventory.FilterIndex = 0;

        window.Navigate(window.Reports);
        window.Reports.PeriodIndex = (int)ReportPeriod.ThisMonth;
        Check(window.Reports.Current.Count == 2, "Report period switch");
        window.Reports.Tab = 1;
        Application.DoEvents();
        Check(Descendants(window.Reports).OfType<SmoothGrid>().Single(grid => grid.Name == "report-history").RowCount == 3, "Sales history tab");

        foreach (var dialog in new Form[]
                 {
                     new ProductDialog(market, null, "869000"), new ProductDialog(market, ProductById(bread)),
                     new StockDialog(market, ProductById(bread), false), new StockDialog(market, ProductById(bread), true),
                     new CashDialog(56m), new ConfirmDialog("Başlık", "Mesaj", "Tamam"),
                     new SaleDialog(market, market.Detail(id)), new ConnectionDialog("Host=localhost;Database=x;Username=y")
                 })
        {
            dialog.Show(window);
            Application.DoEvents();
            Check(dialog.Width > 0 && dialog.Height > Theme.S(120), $"{dialog.GetType().Name} lays out");
            dialog.Close();
            dialog.Dispose();
        }
        window.Close();
        return "PASS: schema migrations, product CRUD and validation, barcode uniqueness and reuse, stock count and receipt audits, " +
               "cash/card checkout with change, atomic stock, stale price, cancellation with stock restore, archive, " +
               "period boundaries, revenue comparison, ranking, CSV export, money parsing, sales/inventory/reports screens and dialogs.";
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
        catch (Exception error) when (error is InvalidOperationException or ArgumentException) { return; }
        throw new InvalidOperationException($"Expected rejection: {name}");
    }
}
