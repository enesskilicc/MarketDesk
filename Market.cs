using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using Npgsql;

namespace MarketDesk;

internal record Product(int Id, string Name, string Barcode, decimal Price, int Stock);

internal record CartLine(Product Product, int Quantity)
{
    public decimal Amount => Product.Price * Quantity;
}

internal record Sale(long Id, DateTime Time, string Payment, decimal Total, bool Cancelled);

internal record SaleLine(string Name, decimal Price, int Quantity)
{
    public decimal Amount => Price * Quantity;
}

internal record SaleDetail(Sale Sale, decimal? Received, List<SaleLine> Lines);

internal record SoldItem(string Name, long Quantity, decimal Revenue);

internal record Report(List<Sale> Sales, List<SoldItem> Items)
{
    public IEnumerable<Sale> Completed => Sales.Where(sale => !sale.Cancelled);
    public decimal Total => Completed.Sum(sale => sale.Total);
    public decimal Cash => Completed.Where(sale => sale.Payment == Market.Cash).Sum(sale => sale.Total);
    public decimal Card => Completed.Where(sale => sale.Payment == Market.Card).Sum(sale => sale.Total);
    public int Count => Completed.Count();
    public int CancelledCount => Sales.Count(sale => sale.Cancelled);
    public decimal Average => Count == 0 ? 0 : decimal.Round(Total / Count, 2);
}

internal enum ReportPeriod { Today, Yesterday, ThisWeek, ThisMonth, LastMonth }

internal record ImportRow(int Line, string Name, string Barcode, decimal Price, int? Stock);

internal enum ImportAction { Add, Update, Same, Error }

internal record ImportItem(int Line, string Name, string Barcode, decimal? Price, int? Stock, ImportAction Action, string Note, int ProductId = 0);

internal record DayEnd(DateTime Day, DateTime ClosedAt, int Sales, int Cancelled, decimal Total, decimal Cash, decimal Card,
                       int Items, DateTime? FirstSale, DateTime? LastSale)
{
    public decimal Average => Sales == 0 ? 0 : decimal.Round(Total / Sales, 2);
    public bool Late => TimeZoneInfo.ConvertTimeFromUtc(ClosedAt, Market.Zone) > Day.AddDays(1).AddMinutes(10);
}

internal record DayEndItem(string Name, int Quantity, decimal Revenue);

internal record ProductStat(Product Product, long Quantity, decimal Revenue);

internal sealed class Market(NpgsqlDataSource source)
{
    public const string Cash = "Nakit";
    public const string Card = "Kart / POS";
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static NpgsqlCommand Command(NpgsqlConnection db, NpgsqlTransaction? tx, string sql, params object?[] values)
    {
        var cmd = new NpgsqlCommand(sql, db, tx);
        for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue($"p{i}", values[i] ?? DBNull.Value);
        return cmd;
    }

    public void Initialize()
    {
        using var cmd = source.CreateCommand("""
            CREATE TABLE IF NOT EXISTS products (
                id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                name text NOT NULL, barcode text UNIQUE,
                price numeric(12,2) NOT NULL CHECK(price >= 0),
                stock integer NOT NULL CHECK(stock >= 0));
            ALTER TABLE products ADD COLUMN IF NOT EXISTS active boolean NOT NULL DEFAULT true;
            CREATE TABLE IF NOT EXISTS sales (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                sold_at timestamptz NOT NULL DEFAULT now(),
                payment text NOT NULL CHECK(payment IN ('Nakit', 'Kart / POS')),
                total numeric(18,2) NOT NULL CHECK(total >= 0));
            ALTER TABLE sales ADD COLUMN IF NOT EXISTS received numeric(18,2);
            ALTER TABLE sales ADD COLUMN IF NOT EXISTS cancelled_at timestamptz;
            CREATE INDEX IF NOT EXISTS sales_sold_at ON sales(sold_at);
            CREATE TABLE IF NOT EXISTS sale_lines (
                sale_id bigint NOT NULL REFERENCES sales,
                product_id integer NOT NULL REFERENCES products,
                name text NOT NULL, price numeric(12,2) NOT NULL,
                quantity integer NOT NULL CHECK(quantity > 0),
                PRIMARY KEY(sale_id, product_id));
            CREATE INDEX IF NOT EXISTS sale_lines_product ON sale_lines(product_id);
            CREATE TABLE IF NOT EXISTS stock_counts (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                product_id integer NOT NULL REFERENCES products,
                counted_at timestamptz NOT NULL DEFAULT now(),
                previous integer NOT NULL, counted integer NOT NULL CHECK(counted >= 0));
            CREATE TABLE IF NOT EXISTS stock_receipts (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                product_id integer NOT NULL REFERENCES products,
                received_at timestamptz NOT NULL DEFAULT now(),
                quantity integer NOT NULL CHECK(quantity > 0));
            CREATE TABLE IF NOT EXISTS settings (key text PRIMARY KEY, value text NOT NULL);
            CREATE TABLE IF NOT EXISTS day_ends (
                day date PRIMARY KEY,
                closed_at timestamptz NOT NULL DEFAULT now(),
                sales integer NOT NULL, cancelled integer NOT NULL,
                total numeric(18,2) NOT NULL, cash numeric(18,2) NOT NULL, card numeric(18,2) NOT NULL,
                items integer NOT NULL, first_sale timestamptz, last_sale timestamptz);
            CREATE TABLE IF NOT EXISTS day_end_items (
                day date NOT NULL REFERENCES day_ends ON DELETE CASCADE,
                product_id integer NOT NULL REFERENCES products,
                name text NOT NULL, quantity integer NOT NULL, revenue numeric(18,2) NOT NULL,
                PRIMARY KEY(day, product_id));
            """);
        cmd.ExecuteNonQuery();
    }

    public static string Fold(string text)
    {
        var chars = text.Trim().ToLower(Turkish).ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            chars[i] = chars[i] switch
            {
                'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u', 'â' => 'a', 'î' => 'i', 'û' => 'u',
                _ => chars[i]
            };
        return new string(chars);
    }

    private const string PasswordKey = "password";

    private static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256$120000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    private static bool Verify(string password, string stored)
    {
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], out int rounds)) return false;
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(parts[2]), rounds, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public bool HasPassword()
    {
        using var cmd = source.CreateCommand($"SELECT count(*) FROM settings WHERE key='{PasswordKey}'");
        return (long)cmd.ExecuteScalar()! > 0;
    }

    public void SetPassword(string password)
    {
        if (password.Length < 4) throw new ArgumentException("Şifre en az 4 karakter olmalı.");
        if (password.Length > 64) throw new ArgumentException("Şifre en fazla 64 karakter olabilir.");
        using var db = source.OpenConnection();
        using var cmd = Command(db, null,
            "INSERT INTO settings(key,value) VALUES(@p0,@p1) ON CONFLICT(key) DO UPDATE SET value=EXCLUDED.value", PasswordKey, Hash(password));
        cmd.ExecuteNonQuery();
    }

    public bool CheckPassword(string password)
    {
        using var db = source.OpenConnection();
        using var cmd = Command(db, null, "SELECT value FROM settings WHERE key=@p0", PasswordKey);
        return cmd.ExecuteScalar() is string stored && Verify(password, stored);
    }

    public void ChangePassword(string current, string next)
    {
        if (!CheckPassword(current)) throw new InvalidOperationException("Mevcut şifre hatalı.");
        SetPassword(next);
    }

    private static Product ReadProduct(NpgsqlDataReader row) =>
        new(row.GetInt32(0), row.GetString(1), row.GetString(2), row.GetDecimal(3), row.GetInt32(4));

    private static List<Product> ReadProducts(NpgsqlCommand cmd)
    {
        using var row = cmd.ExecuteReader();
        List<Product> result = [];
        while (row.Read()) result.Add(ReadProduct(row));
        return result;
    }

    public List<Product> Products()
    {
        using var cmd = source.CreateCommand("SELECT id,name,coalesce(barcode,''),price,stock FROM products WHERE active");
        var result = ReadProducts(cmd);
        result.Sort((a, b) =>
        {
            int order = Turkish.CompareInfo.Compare(a.Name, b.Name, CompareOptions.IgnoreCase);
            return order != 0 ? order : a.Id.CompareTo(b.Id);
        });
        return result;
    }

    public List<Product> TopSellers(DateTime sinceUtc, int limit)
    {
        using var db = source.OpenConnection();
        using var cmd = Command(db, null, """
            SELECT p.id,p.name,coalesce(p.barcode,''),p.price,p.stock
            FROM sale_lines l JOIN sales s ON s.id=l.sale_id JOIN products p ON p.id=l.product_id
            WHERE s.sold_at>=@p0 AND s.cancelled_at IS NULL AND p.active
            GROUP BY p.id ORDER BY sum(l.quantity) DESC, p.name, p.id LIMIT @p1
            """, sinceUtc, limit);
        return ReadProducts(cmd);
    }

    public int Save(int? id, string name, string barcode, decimal price, int initialStock)
    {
        name = name.Trim();
        barcode = barcode.Trim();
        if (name.Length == 0) throw new ArgumentException("Ürün adını yazın.");
        if (name.Length > 150) throw new ArgumentException("Ürün adı en fazla 150 karakter olabilir.");
        if (barcode.Length > 64) throw new ArgumentException("Barkod en fazla 64 karakter olabilir.");
        if (price < 0 || price > 999999999.99m || decimal.Round(price, 2) != price)
            throw new ArgumentException("Geçerli bir satış fiyatı girin.");
        if (initialStock < 0) throw new ArgumentException("Stok adedi sıfır veya daha büyük olmalı.");
        using var db = source.OpenConnection();
        using var cmd = id is null
            ? Command(db, null, "INSERT INTO products(name,barcode,price,stock) VALUES(@p0,nullif(@p1,''),@p2,@p3) RETURNING id",
                      name, barcode, price, initialStock)
            : Command(db, null, "UPDATE products SET name=@p0,barcode=nullif(@p1,''),price=@p2 WHERE id=@p3 AND active RETURNING id",
                      name, barcode, price, id.Value);
        try { return (int)(cmd.ExecuteScalar() ?? throw new InvalidOperationException("Ürün bulunamadı.")); }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
        { throw new InvalidOperationException("Bu barkod başka bir üründe kayıtlı.", error); }
    }

    public void Archive(int id)
    {
        using var db = source.OpenConnection();
        using var cmd = Command(db, null, "UPDATE products SET active=false, barcode=NULL WHERE id=@p0 AND active", id);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Ürün bulunamadı.");
    }

    private static Product LockProduct(NpgsqlConnection db, NpgsqlTransaction tx, int id)
    {
        using var cmd = Command(db, tx,
            "SELECT id,name,coalesce(barcode,''),price,stock FROM products WHERE id=@p0 AND active FOR UPDATE", id);
        using var row = cmd.ExecuteReader();
        return row.Read() ? ReadProduct(row) : throw new InvalidOperationException("Ürün bulunamadı.");
    }

    public void Count(int id, int quantity)
    {
        if (quantity < 0) throw new ArgumentException("Stok adedi sıfır veya daha büyük olmalı.");
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction();
        var product = LockProduct(db, tx, id);
        using var audit = Command(db, tx,
            "INSERT INTO stock_counts(product_id,previous,counted) VALUES(@p0,@p1,@p2)", id, product.Stock, quantity);
        audit.ExecuteNonQuery();
        using var update = Command(db, tx, "UPDATE products SET stock=@p0 WHERE id=@p1", quantity, id);
        update.ExecuteNonQuery();
        tx.Commit();
    }

    public int Receive(int id, int quantity)
    {
        if (quantity <= 0 || quantity > 1_000_000) throw new ArgumentException("Gelen adet 1 ile 1.000.000 arasında olmalı.");
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction();
        var product = LockProduct(db, tx, id);
        if ((long)product.Stock + quantity > int.MaxValue) throw new ArgumentException("Stok adedi çok büyük.");
        using var receipt = Command(db, tx, "INSERT INTO stock_receipts(product_id,quantity) VALUES(@p0,@p1)", id, quantity);
        receipt.ExecuteNonQuery();
        using var update = Command(db, tx, "UPDATE products SET stock=stock+@p0 WHERE id=@p1", quantity, id);
        update.ExecuteNonQuery();
        tx.Commit();
        return product.Stock + quantity;
    }

    public long Sell(IReadOnlyCollection<CartLine> cart, string payment, decimal? received = null)
    {
        if (cart.Count == 0 || payment is not (Cash or Card))
            throw new ArgumentException("Sepete ürün ekleyin ve ödeme türü seçin.");
        if (cart.Select(line => line.Product.Id).Distinct().Count() != cart.Count)
            throw new ArgumentException("Sepette aynı ürün birden fazla satırda olamaz.");
        if (payment != Cash) received = null;
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction();
        List<CartLine> confirmed = [];
        foreach (var line in cart.OrderBy(line => line.Product.Id))
        {
            var current = LockProduct(db, tx, line.Product.Id);
            if (line.Quantity <= 0 || current.Stock < line.Quantity)
                throw new InvalidOperationException($"{current.Name} için yeterli stok yok. Kalan: {current.Stock}.");
            if (current.Price != line.Product.Price)
                throw new InvalidOperationException($"{current.Name} fiyatı değişti. Ürünü sepetten çıkarıp yeniden ekleyin.");
            confirmed.Add(new(current, line.Quantity));
        }
        decimal total = confirmed.Sum(line => line.Amount);
        if (received is { } cash && cash < total)
            throw new InvalidOperationException("Alınan tutar sepet toplamından az.");
        using var sale = Command(db, tx, "INSERT INTO sales(payment,total,received) VALUES(@p0,@p1,@p2) RETURNING id",
                                 payment, total, received);
        long id = (long)sale.ExecuteScalar()!;
        foreach (var line in confirmed)
        {
            using var insert = Command(db, tx, "INSERT INTO sale_lines(sale_id,product_id,name,price,quantity) VALUES(@p0,@p1,@p2,@p3,@p4)",
                id, line.Product.Id, line.Product.Name, line.Product.Price, line.Quantity);
            insert.ExecuteNonQuery();
            using var stock = Command(db, tx, "UPDATE products SET stock=stock-@p0 WHERE id=@p1",
                line.Quantity, line.Product.Id);
            stock.ExecuteNonQuery();
        }
        tx.Commit();
        return id;
    }

    public void Cancel(long saleId)
    {
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction();
        using (var check = Command(db, tx, "SELECT cancelled_at IS NOT NULL FROM sales WHERE id=@p0 FOR UPDATE", saleId))
        {
            var cancelled = check.ExecuteScalar() ?? throw new InvalidOperationException("Satış bulunamadı.");
            if ((bool)cancelled) throw new InvalidOperationException("Bu satış zaten iptal edilmiş.");
        }
        using (var lockRows = Command(db, tx, """
            SELECT p.id FROM products p JOIN sale_lines l ON l.product_id=p.id
            WHERE l.sale_id=@p0 ORDER BY p.id FOR UPDATE OF p
            """, saleId))
            lockRows.ExecuteNonQuery();
        using (var restore = Command(db, tx, """
            UPDATE products p SET stock=p.stock+l.quantity FROM sale_lines l
            WHERE l.sale_id=@p0 AND p.id=l.product_id
            """, saleId))
            restore.ExecuteNonQuery();
        using (var mark = Command(db, tx, "UPDATE sales SET cancelled_at=now() WHERE id=@p0", saleId))
            mark.ExecuteNonQuery();
        tx.Commit();
    }

    public SaleDetail Detail(long saleId)
    {
        using var db = source.OpenConnection();
        Sale sale;
        decimal? received;
        using (var cmd = Command(db, null,
                   "SELECT id,sold_at,payment,total,cancelled_at IS NOT NULL,received FROM sales WHERE id=@p0", saleId))
        using (var row = cmd.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidOperationException("Satış bulunamadı.");
            sale = new(row.GetInt64(0), row.GetDateTime(1), row.GetString(2), row.GetDecimal(3), row.GetBoolean(4));
            received = row.IsDBNull(5) ? null : row.GetDecimal(5);
        }
        List<SaleLine> lines = [];
        using (var cmd = Command(db, null, "SELECT name,price,quantity FROM sale_lines WHERE sale_id=@p0 ORDER BY name", saleId))
        using (var row = cmd.ExecuteReader())
            while (row.Read()) lines.Add(new(row.GetString(0), row.GetDecimal(1), row.GetInt32(2)));
        return new(sale, received, lines);
    }

    public static (DateTime From, DateTime To) Days(ReportPeriod period, DateTime today)
    {
        var day = today.Date;
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var month = new DateTime(day.Year, day.Month, 1);
        return period switch
        {
            ReportPeriod.Yesterday => (day.AddDays(-1), day),
            ReportPeriod.ThisWeek => (monday, monday.AddDays(7)),
            ReportPeriod.ThisMonth => (month, month.AddMonths(1)),
            ReportPeriod.LastMonth => (month.AddMonths(-1), month),
            _ => (day, day.AddDays(1))
        };
    }

    public static DateTime Utc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);

    public static (DateTime Start, DateTime End) Period(ReportPeriod period, DateTime today)
    {
        var (from, to) = Days(period, today);
        return (Utc(from), Utc(to));
    }

    public (decimal Total, int Count) Revenue(DateTime start, DateTime end)
    {
        using var db = source.OpenConnection();
        using var cmd = Command(db, null, """
            SELECT coalesce(sum(total),0), count(*)::int FROM sales
            WHERE sold_at>=@p0 AND sold_at<@p1 AND cancelled_at IS NULL
            """, start, end);
        using var row = cmd.ExecuteReader();
        row.Read();
        return (row.GetDecimal(0), row.GetInt32(1));
    }

    public Report Reports(DateTime start, DateTime end)
    {
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction(IsolationLevel.RepeatableRead);
        List<Sale> sales = [];
        List<SoldItem> items = [];
        using (var cmd = Command(db, tx, """
            SELECT id,sold_at,payment,total,cancelled_at IS NOT NULL FROM sales WHERE sold_at>=@p0 AND sold_at<@p1
            ORDER BY sold_at DESC,id DESC
            """, start, end))
        using (var row = cmd.ExecuteReader())
            while (row.Read())
                sales.Add(new(row.GetInt64(0), row.GetDateTime(1), row.GetString(2), row.GetDecimal(3), row.GetBoolean(4)));
        using (var cmd = Command(db, tx, """
            SELECT p.name,sum(l.quantity),sum(l.quantity*l.price)
            FROM sale_lines l JOIN sales s ON s.id=l.sale_id JOIN products p ON p.id=l.product_id
            WHERE s.sold_at>=@p0 AND s.sold_at<@p1 AND s.cancelled_at IS NULL GROUP BY p.id,p.name
            ORDER BY sum(l.quantity) DESC,p.name,p.id
            """, start, end))
        using (var row = cmd.ExecuteReader())
            while (row.Read()) items.Add(new(row.GetString(0), row.GetInt64(1), row.GetDecimal(2)));
        tx.Commit();
        return new(sales, items);
    }

    public List<ProductStat> ProductStats(DateTime start, DateTime end)
    {
        using var db = source.OpenConnection();
        using var cmd = Command(db, null, """
            SELECT p.id,p.name,coalesce(p.barcode,''),p.price,p.stock,
                   coalesce(sum(x.quantity),0)::bigint, coalesce(sum(x.quantity*x.price),0)
            FROM products p
            LEFT JOIN (sale_lines x JOIN sales s ON s.id=x.sale_id AND s.sold_at>=@p0 AND s.sold_at<@p1 AND s.cancelled_at IS NULL)
                   ON x.product_id=p.id
            WHERE p.active GROUP BY p.id
            """, start, end);
        using var row = cmd.ExecuteReader();
        List<ProductStat> result = [];
        while (row.Read()) result.Add(new(ReadProduct(row), row.GetInt64(5), row.GetDecimal(6)));
        return result;
    }

    public static List<ImportItem> Plan(IReadOnlyList<ImportRow> rows, IReadOnlyList<Product> products, bool updateStock)
    {
        var byBarcode = products.Where(p => p.Barcode.Length > 0).GroupBy(p => p.Barcode).ToDictionary(g => g.Key, g => g.First());
        var byName = products.GroupBy(p => Fold(p.Name)).ToDictionary(g => g.Key, g => g.First());
        HashSet<string> barcodes = [], names = [];
        HashSet<int> used = [];
        List<ImportItem> plan = [];
        foreach (var row in rows)
        {
            ImportItem Item(ImportAction action, string note, int id = 0) => new(row.Line, row.Name, row.Barcode, row.Price, row.Stock, action, note, id);
            string key = Fold(row.Name);
            if (row.Barcode.Length > 0 ? !barcodes.Add(row.Barcode) : !names.Add(key))
            {
                plan.Add(Item(ImportAction.Error, row.Barcode.Length > 0 ? "Barkod dosyada tekrar ediyor" : "Ürün adı dosyada tekrar ediyor"));
                continue;
            }
            var match = row.Barcode.Length > 0
                ? byBarcode.GetValueOrDefault(row.Barcode) ?? (byName.GetValueOrDefault(key) is { Barcode.Length: 0 } named ? named : null)
                : byName.GetValueOrDefault(key);
            if (match is null)
            {
                plan.Add(Item(ImportAction.Add, "Yeni ürün"));
                continue;
            }
            if (!used.Add(match.Id))
            {
                plan.Add(Item(ImportAction.Error, "Aynı ürün dosyada birden fazla satırda"));
                continue;
            }
            List<string> changes = [];
            if (match.Name != row.Name) changes.Add("ad");
            if (row.Barcode.Length > 0 && row.Barcode != match.Barcode) changes.Add(match.Barcode.Length == 0 ? "barkod eklenir" : "barkod");
            if (match.Price != row.Price)
                changes.Add($"fiyat {match.Price.ToString("N2", Turkish)} → {row.Price.ToString("N2", Turkish)}");
            if (updateStock && row.Stock is { } stock && stock != match.Stock) changes.Add($"stok {match.Stock} → {stock}");
            plan.Add(changes.Count == 0
                ? Item(ImportAction.Same, "Değişiklik yok", match.Id)
                : Item(ImportAction.Update, char.ToUpper(changes[0][0], Turkish) + string.Join(", ", changes)[1..], match.Id));
        }
        return plan;
    }

    public (int Added, int Updated) Import(IReadOnlyList<ImportRow> rows, bool updateStock)
    {
        foreach (var row in rows)
            if (row.Name.Trim().Length is 0 or > 150 || row.Barcode.Length > 64 || row.Price < 0 || row.Price > 999999999.99m || row.Stock < 0)
                throw new ArgumentException($"{row.Line}. satırdaki ürün bilgileri geçersiz.");
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction();
        List<Product> current;
        using (var cmd = Command(db, tx, "SELECT id,name,coalesce(barcode,''),price,stock FROM products WHERE active FOR UPDATE"))
            current = ReadProducts(cmd);
        var plan = Plan(rows, current, updateStock);
        var byId = current.ToDictionary(p => p.Id);
        int added = 0, updated = 0;
        try
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var item = plan[i];
                if (item.Action == ImportAction.Add)
                {
                    using var insert = Command(db, tx, "INSERT INTO products(name,barcode,price,stock) VALUES(@p0,nullif(@p1,''),@p2,@p3)",
                                               row.Name.Trim(), row.Barcode, row.Price, row.Stock ?? 0);
                    insert.ExecuteNonQuery();
                    added++;
                }
                else if (item.Action == ImportAction.Update)
                {
                    var match = byId[item.ProductId];
                    using var update = Command(db, tx,
                        "UPDATE products SET name=@p0, barcode=CASE WHEN @p1='' THEN barcode ELSE @p1 END, price=@p2 WHERE id=@p3",
                        row.Name.Trim(), row.Barcode, row.Price, match.Id);
                    update.ExecuteNonQuery();
                    if (updateStock && row.Stock is { } stock && stock != match.Stock)
                    {
                        using var audit = Command(db, tx, "INSERT INTO stock_counts(product_id,previous,counted) VALUES(@p0,@p1,@p2)",
                                                  match.Id, match.Stock, stock);
                        audit.ExecuteNonQuery();
                        using var set = Command(db, tx, "UPDATE products SET stock=@p0 WHERE id=@p1", stock, match.Id);
                        set.ExecuteNonQuery();
                    }
                    updated++;
                }
            }
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new InvalidOperationException("Dosyadaki bir barkod başka bir üründe kayıtlı. Önizlemeyi yenileyip tekrar deneyin.", error);
        }
        tx.Commit();
        return (added, updated);
    }

    public int CloseDays(DateTime nowLocal)
    {
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction();
        using (var guard = Command(db, tx, "SELECT pg_advisory_xact_lock(7342001)")) guard.ExecuteNonQuery();
        DateTime? start;
        using (var last = Command(db, tx, "SELECT max(day) FROM day_ends"))
            start = last.ExecuteScalar() switch
            {
                DateOnly day => day.ToDateTime(TimeOnly.MinValue).AddDays(1),
                DateTime day => day.Date.AddDays(1),
                _ => null
            };
        if (start is null)
            using (var first = Command(db, tx, "SELECT min(sold_at) FROM sales"))
                start = first.ExecuteScalar() is DateTime sold ? TimeZoneInfo.ConvertTimeFromUtc(sold, Zone).Date : null;
        int closed = 0;
        for (var day = start ?? nowLocal.Date; day < nowLocal.Date; day = day.AddDays(1))
        {
            var (from, to) = (Utc(day), Utc(day.AddDays(1)));
            var date = DateOnly.FromDateTime(day);
            using (var summary = Command(db, tx, """
                INSERT INTO day_ends(day,sales,cancelled,total,cash,card,items,first_sale,last_sale)
                SELECT @p0,
                       count(*) FILTER (WHERE cancelled_at IS NULL),
                       count(*) FILTER (WHERE cancelled_at IS NOT NULL),
                       coalesce(sum(total) FILTER (WHERE cancelled_at IS NULL),0),
                       coalesce(sum(total) FILTER (WHERE cancelled_at IS NULL AND payment='Nakit'),0),
                       coalesce(sum(total) FILTER (WHERE cancelled_at IS NULL AND payment='Kart / POS'),0),
                       coalesce((SELECT sum(l.quantity) FROM sale_lines l JOIN sales x ON x.id=l.sale_id
                                 WHERE x.sold_at>=@p1 AND x.sold_at<@p2 AND x.cancelled_at IS NULL),0),
                       min(sold_at) FILTER (WHERE cancelled_at IS NULL),
                       max(sold_at) FILTER (WHERE cancelled_at IS NULL)
                FROM sales WHERE sold_at>=@p1 AND sold_at<@p2
                ON CONFLICT(day) DO NOTHING
                """, date, from, to))
                if (summary.ExecuteNonQuery() == 0) continue;
            using (var items = Command(db, tx, """
                INSERT INTO day_end_items(day,product_id,name,quantity,revenue)
                SELECT @p0,p.id,p.name,sum(l.quantity),sum(l.quantity*l.price)
                FROM sale_lines l JOIN sales s ON s.id=l.sale_id JOIN products p ON p.id=l.product_id
                WHERE s.sold_at>=@p1 AND s.sold_at<@p2 AND s.cancelled_at IS NULL GROUP BY p.id,p.name
                ON CONFLICT DO NOTHING
                """, date, from, to))
                items.ExecuteNonQuery();
            closed++;
        }
        tx.Commit();
        return closed;
    }

    public List<DayEnd> DayEnds()
    {
        using var cmd = source.CreateCommand("""
            SELECT day,closed_at,sales,cancelled,total,cash,card,items,first_sale,last_sale FROM day_ends ORDER BY day DESC
            """);
        using var row = cmd.ExecuteReader();
        List<DayEnd> result = [];
        while (row.Read())
            result.Add(new(row.GetDateTime(0), row.GetDateTime(1), row.GetInt32(2), row.GetInt32(3), row.GetDecimal(4),
                           row.GetDecimal(5), row.GetDecimal(6), row.GetInt32(7),
                           row.IsDBNull(8) ? null : row.GetDateTime(8), row.IsDBNull(9) ? null : row.GetDateTime(9)));
        return result;
    }

    public bool DayClosed(DateTime day)
    {
        using var db = source.OpenConnection();
        using var cmd = Command(db, null, "SELECT count(*) FROM day_ends WHERE day=@p0", DateOnly.FromDateTime(day));
        return (long)cmd.ExecuteScalar()! > 0;
    }

    public List<DayEndItem> DayEndItems(DateTime day)
    {
        using var db = source.OpenConnection();
        using var cmd = Command(db, null,
            "SELECT name,quantity,revenue FROM day_end_items WHERE day=@p0 ORDER BY quantity DESC,revenue DESC,name", DateOnly.FromDateTime(day));
        using var row = cmd.ExecuteReader();
        List<DayEndItem> result = [];
        while (row.Read()) result.Add(new(row.GetString(0), row.GetInt32(1), row.GetDecimal(2)));
        return result;
    }
}
