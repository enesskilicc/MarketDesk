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

        int cocoa = market.Save(null, "Kakao 250 g", "869777", 80m, 50, 50m);
        Check(ProductById(cocoa).Cost == 50m, "Cost price saved");
        ExpectFailure(() => market.Save(null, "Hatalı", "", 10m, 1, 1.234m), "invalid cost price");
        long discounted = market.Sell([new(ProductById(cocoa), 2)], Market.Cash, 200m, 15m);
        var discountedDetail = market.Detail(discounted);
        Check(discountedDetail.Sale.Total == 145m && discountedDetail.Sale.Discount == 15m && discountedDetail.Subtotal == 160m, "Discounted sale");
        ExpectFailure(() => market.Sell([new(ProductById(cocoa), 1)], Market.Cash, null, 81m), "discount above subtotal");
        ExpectFailure(() => market.Sell([new(ProductById(cocoa), 1)], Market.Credit), "credit sale needs a customer");
        int ali = market.SaveCustomer(null, "Ali Veli", "0555 000 00 00");
        int ayse = market.SaveCustomer(null, "Ayşe Kaya", "");
        ExpectFailure(() => market.SaveCustomer(null, " ", ""), "empty customer name");
        long credit1 = market.Sell([new(ProductById(cocoa), 3)], Market.Credit, 500m, 0, ali);
        Check(market.Balance(ali) == 240m && market.Detail(credit1).Received is null && market.Detail(credit1).Sale.Customer == "Ali Veli",
              "Credit sale adds debt");
        long credit2 = market.Sell([new(ProductById(cocoa), 1)], Market.Credit, null, 0, ali);
        Check(market.Balance(ali) == 320m, "Second credit sale");
        market.Cancel(credit2);
        Check(market.Balance(ali) == 240m && ProductById(cocoa).Stock == 45, "Cancelled credit sale removes debt and restores stock");
        ExpectFailure(() => market.Collect(ali, 241m, Market.Cash), "collection above balance");
        ExpectFailure(() => market.Collect(ali, 10m, Market.Credit), "collection needs cash or card");
        Check(market.Collect(ali, 100m, Market.Cash) == 140m && market.Collect(ali, 40m, Market.Card) == 100m, "Collections reduce debt");
        var ledger = market.Entries(ali);
        Check(ledger.Count == 3 && ledger[0].Balance == 100m && ledger[^1].Kind == Market.Purchase && ledger[^1].Balance == 240m, "Ledger running balance");
        ExpectFailure(() => market.ArchiveCustomer(ali), "customer with debt cannot be removed");
        market.ArchiveCustomer(ayse);
        var customers = market.Customers();
        Check(customers.Count == 1 && customers[0].Name == "Ali Veli" && customers[0].Balance == 100m, "Customer list with balances");
        Check(market.Collections(start, end) == (140m, 100m), "Collections summary");
        var withCredit = market.Reports(start, end);
        Check(withCredit.Credit == 240m && withCredit.Discount == 15m, "Report credit and discount");
        Check(withCredit.HasProfit && withCredit.Profit == 60m + 90m - 15m, "Report profit uses cost snapshot and discount");
        var orderPlan = OrderPlan.Build(
        [
            new(new Product(1, "A", "", 1, 0), 0, 0), new(new Product(2, "B", "", 1, 3), 30, 30),
            new(new Product(3, "C", "", 1, 100), 30, 30), new(new Product(4, "D", "", 1, 20), 120, 120)
        ]);
        Check(orderPlan.Select(line => (line.Product.Name, line.Suggested)).SequenceEqual([("A", 10), ("B", 11), ("D", 36)]), "Order suggestions");
        using (var bitmap = Receipts.Render(Receipts.Sale(discountedDetail)))
        {
            Check(bitmap.Width > 500 && bitmap.Height > 400, "Receipt renders");
            if (Environment.GetEnvironmentVariable("MARKETDESK_TEST_RECEIPT_PNG") is { Length: > 0 } png) bitmap.Save(png);
        }

        Check(!market.HasPassword(), "No password before setup");
        ExpectFailure(() => market.SetPassword("12"), "short password");
        market.SetPassword("1234");
        Check(market.HasPassword() && market.CheckPassword("1234") && !market.CheckPassword("4321"), "Password check");
        ExpectFailure(() => market.ChangePassword("0000", "5678"), "wrong current password");
        market.ChangePassword("1234", "kasa-5678");
        Check(market.CheckPassword("kasa-5678") && !market.CheckPassword("1234"), "Password change");
        using (var stored = source.CreateCommand("SELECT value FROM settings WHERE key='password'"))
            Check(stored.ExecuteScalar() is string hash && hash.StartsWith("pbkdf2-sha256$") && !hash.Contains("kasa-5678"), "Password stored as hash");

        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Market.Zone);
        Check(market.CloseDays(now) == 0, "Running day is not closed early");
        Check(market.CloseDays(now.AddDays(2)) == 2, "Missed days are closed on catch-up");
        Check(market.CloseDays(now.AddDays(2)) == 0, "Day end is taken once");
        var dayEnds = market.DayEnds();
        var todayEnd = dayEnds.Single(day => day.Day == now.Date);
        var (todayStart, todayFinish) = Market.Period(ReportPeriod.Today, now);
        var todayReport = market.Reports(todayStart, todayFinish);
        Check(todayEnd.Total == todayReport.Total && todayEnd.Sales == todayReport.Count &&
              todayEnd.Cancelled == todayReport.CancelledCount && todayEnd.Cash == todayReport.Cash, "Day end totals");
        Check(todayEnd.Credit == todayReport.Credit && todayEnd.Discount == todayReport.Discount && todayEnd.Collected == 140m &&
              todayEnd.CollectedCash == 100m && todayEnd.Drawer == todayReport.Cash + 100m && todayEnd.Profit == todayReport.Profit,
              "Day end credit, collections, drawer and profit");
        Check(Receipts.DayEnd(todayEnd, market.DayEndItems(now.Date)).Any(row => row.Left == "Kasadaki nakit" && row.Right == Theme.Money(todayEnd.Drawer)),
              "Day end receipt");
        if (Environment.GetEnvironmentVariable("MARKETDESK_TEST_PRINT_PDF") is { Length: > 0 } pdf &&
            System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>().Contains("Microsoft Print to PDF"))
        {
            Receipts.Print(null, "Gün sonu", Receipts.DayEnd(todayEnd, market.DayEndItems(now.Date)), new System.Drawing.Printing.PrinterSettings
            {
                PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = pdf
            });
            Check(File.Exists(pdf) && new FileInfo(pdf).Length > 1000, "Printed to PDF");
        }
        Check(dayEnds.Single(day => day.Day == now.Date.AddDays(1)).Sales == 0, "Day without sales is recorded");
        Check(market.DayEndItems(now.Date).Sum(item => item.Revenue) == todayEnd.Total + todayEnd.Discount, "Day end product lines");
        Check(market.DayClosed(now.Date) && !market.DayClosed(now.Date.AddDays(5)), "Closed day lookup");

        var stats = market.ProductStats(start, end);
        Check(stats.Count == market.Products().Count && stats.Single(s => s.Product.Id == bread).Quantity == 1 &&
              stats.Single(s => s.Product.Id == milk2).Quantity == 0, "Product statistics");

        using var window = new MainWindow(market);
        window.WindowState = FormWindowState.Normal;
        window.Show();
        Application.DoEvents();
        Check(window.ClosedOnStart == 0, "Startup catch-up after manual close");
        foreach (var name in new[] { "nav-sales", "nav-inventory", "nav-customers", "nav-reports", "nav-dayends" })
        {
            var nav = Descendants(window).OfType<RoundButton>().Single(button => button.Name == name);
            nav.PerformClick();
            Application.DoEvents();
            Check(Descendants(window.Current!).OfType<DataGridView>().Any(grid => grid.Visible && grid.RowCount > 0), $"{name} renders data");
        }
        Descendants(window).OfType<RoundButton>().Single(button => button.Name == "nav-stats").PerformClick();
        Application.DoEvents();
        Check(window.Current == window.Stats && window.Stats.TopByQuantity.Count > 0 && window.Stats.Idle.Count > 0 &&
              window.Stats.TopByProfit.Count == 1 && window.Stats.Payments.Count == 3,
              $"Statistics screen ({window.Stats.TopByQuantity.Count}/{window.Stats.Idle.Count}) {window.LastMessage}");
        Check(window.DayEnds.Days.Count == 2, "Day ends screen");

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
        sales.SearchText = "869777";
        sales.Submit();
        sales.SetDiscount(10m, true);
        Check(sales.Discount == 8m && sales.Total == 72m, "Percent discount in cart");
        sales.Hold();
        Check(sales.Cart.Count == 0 && sales.HeldCount == 1 && sales.Discount == 0, "Hold cart");
        sales.SearchText = "001234";
        sales.Submit();
        sales.Resume(0);
        Check(sales.HeldCount == 1 && sales.Cart.Single().Product.Id == cocoa && sales.Discount == 8m, "Resume swaps the held cart");
        long creditUi = sales.Complete(Market.Credit, null, ali, "Ali Veli");
        Application.DoEvents();
        Check(market.Balance(ali) == 172m && sales.Notice.Detail == "Güncel borç: 172,00 ₺" && sales.LastSale == creditUi &&
              market.Detail(creditUi).Sale.Discount == 8m && sales.Discount == 0, "UI credit sale with discount");

        window.Navigate(window.Inventory);
        window.Inventory.FilterIndex = 1;
        Check(window.Inventory.Shown.All(p => p.Stock is > 0 and <= Theme.LowStock) && window.Inventory.Shown.Count == 1, "Low stock filter");
        window.Inventory.FilterIndex = 0;

        window.Navigate(window.Reports);
        window.Reports.PeriodIndex = (int)ReportPeriod.ThisMonth;
        Check(window.Reports.Current.Count == 5, "Report period switch");
        window.Reports.Tab = 1;
        Application.DoEvents();
        Check(Descendants(window.Reports).OfType<SmoothGrid>().Single(grid => grid.Name == "report-history").RowCount == 7, "Sales history tab");

        var folder = Path.Combine(Path.GetTempPath(), "marketdesk-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var export = Path.Combine(folder, "urunler.xlsx");
        ProductSheet.Template(export, market.Products());
        var exported = ProductSheet.Parse(Sheets.Read(export));
        Check(exported.Errors.Count == 0 && exported.Rows.Count == market.Products().Count &&
              exported.Rows.Any(row => row.Barcode == "001234" && row.Price == 14m), "Excel export round trip");
        Check(Market.Plan(exported.Rows, market.Products(), true).All(item => item.Action == ImportAction.Same), "Unchanged list imports nothing");

        var upload = Path.Combine(folder, "yukle.xlsx");
        Sheets.Write(upload, "Sayfa1", ["Ürün", "Barkod no", "Fiyat", "Adet"],
        [
            ["Tam Buğday Ekmeği", "001234", 15.5m, 40],
            ["Yeni Ürün A", "869111", 7.25m, 10],
            ["Yeni Ürün A", "869111", 7.25m, 10],
            [null, "123", 5m, 1],
            ["Fiyatsız", null, null, null],
            ["Çay 1 kg", null, "12,5", "3"],
            ["Bozuk", null, "abc", null],
            ["Numaralı", 8690000000999L, 3m, null]
        ], [30, 18, 12, 8], 1);
        var parsed = ProductSheet.Parse(Sheets.Read(upload));
        var plan = Market.Plan(parsed.Rows, market.Products(), true);
        Check(parsed.Errors.Count == 3 && plan.Count(item => item.Action == ImportAction.Error) == 1, "Import validation errors");
        Check(plan.Count(item => item.Action == ImportAction.Add) == 3 && plan.Single(item => item.Action == ImportAction.Update).Line == 2,
              "Import plan adds and updates");
        Check(parsed.Rows.Any(row => row.Barcode == "8690000000999") && parsed.Rows.Any(row => row.Name == "Çay 1 kg" && row.Price == 12.5m),
              "Numeric barcode and text price cells");
        var importer = new ImportDialog(market);
        importer.Show(window);
        importer.LoadFile(upload);
        Application.DoEvents();
        Check(importer.Items.Count == 8 && importer.Items.Take(4).All(item => item.Action == ImportAction.Error), "Import preview lists errors first");
        importer.Close();
        importer.Dispose();
        var valid = parsed.Rows.Where(row => plan.Any(item => item.Line == row.Line && item.Action is ImportAction.Add or ImportAction.Update)).ToList();
        Check(market.Import(valid, false) == (3, 1), "Import result");
        Check(ProductById(bread).Price == 15.5m && ProductById(bread).Stock == 3, "Import keeps stock when switched off");
        Check(market.Products().Single(p => p.Name == "Yeni Ürün A").Stock == 10, "Imported product gets opening stock");
        var restock = ProductSheet.Parse(Sheets.Read(upload)).Rows.Where(row => row.Line == 2).ToList();
        Check(market.Import(restock, true) == (0, 1) && ProductById(bread).Stock == 40, "Import can replace stock as a count");
        var csv = Path.Combine(folder, "liste.csv");
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        File.WriteAllText(csv, "Ürün adı;Barkod;Satış fiyatı;Stok\r\nŞeker 1 kg;869222;44,90;5\r\n\"Un; 2 kg\";;61,5;\r\n", System.Text.Encoding.GetEncoding(1254));
        var csvRows = ProductSheet.Parse(Sheets.Read(csv)).Rows;
        Check(csvRows.Count == 2 && csvRows[0].Name == "Şeker 1 kg" && csvRows[0].Price == 44.90m && csvRows[1].Name == "Un; 2 kg" && csvRows[1].Stock is null,
              "Turkish CSV import");
        Directory.Delete(folder, true);
        if (Environment.GetEnvironmentVariable("MARKETDESK_TEST_TEMPLATE_OUT") is { Length: > 0 } templateOut)
            ProductSheet.Template(templateOut, market.Products());
        if (Environment.GetEnvironmentVariable("MARKETDESK_TEST_EXCEL_FILE") is { Length: > 0 } excelFile)
        {
            var made = ProductSheet.Parse(Sheets.Read(excelFile)).Rows;
            Check(made.Count == 3 && made[0] == new ImportRow(2, "Şeker 1 kg", "8690000000110", 44.9m, 12) &&
                  made[1] == new ImportRow(3, "Ayran", "000123", 15m, 30) && made[2] == new ImportRow(4, "Simit", "", 15m, null),
                  "Workbook saved by Excel: " + string.Join(" | ", made));
        }

        foreach (var dialog in new Form[]
                 {
                     new ProductDialog(market, null, "869000"), new ProductDialog(market, ProductById(bread)),
                     new StockDialog(market, ProductById(bread), false), new StockDialog(market, ProductById(bread), true),
                     new CashDialog(56m), new ConfirmDialog("Başlık", "Mesaj", "Tamam"),
                     new SaleDialog(market, market.Detail(id)), new ConnectionDialog("Host=localhost;Database=x;Username=y"),
                     new ImportDialog(market), new LoginDialog(market), new PasswordDialog(market, true), new PasswordDialog(market, false),
                     new DayEndDialog(market, market.DayEnds().Single(day => day.Day == now.Date)),
                     new DiscountDialog(160m, 0, false), new DiscountDialog(160m, 10m, true), new CustomerEditDialog(market, null),
                     new CollectDialog(market, market.Customers()[0]), new CustomerDialog(market, market.Customers()[0]),
                     new CustomerPickDialog(market, 50m)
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
               "period boundaries, revenue comparison, ranking, CSV export, money parsing, password hashing, Excel/CSV product import, " +
               "automatic day ends with catch-up, statistics, all screens and dialogs.";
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
