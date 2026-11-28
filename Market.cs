using System.Data;
using System.Globalization;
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
            """);
        cmd.ExecuteNonQuery();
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
}
