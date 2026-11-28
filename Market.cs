using System.Data;
using Npgsql;

namespace MarketDesk;

internal record Product(int Id, string Name, string Barcode, decimal Price, int Stock);
internal record CartLine(Product Product, int Quantity);
internal record Sale(long Id, DateTime Time, string Payment, decimal Total);
internal record SoldItem(string Name, long Quantity, decimal Revenue);
internal record Report(List<Sale> Sales, List<SoldItem> Items);

internal sealed class Market(NpgsqlDataSource source)
{
    private static NpgsqlCommand Command(NpgsqlConnection db, NpgsqlTransaction? tx, string sql, params object[] values)
    {
        var cmd = new NpgsqlCommand(sql, db, tx);
        for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue($"p{i}", values[i]);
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
            CREATE TABLE IF NOT EXISTS sales (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                sold_at timestamptz NOT NULL DEFAULT now(),
                payment text NOT NULL CHECK(payment IN ('Nakit', 'Kart / POS')),
                total numeric(18,2) NOT NULL CHECK(total >= 0));
            CREATE INDEX IF NOT EXISTS sales_sold_at ON sales(sold_at);
            CREATE TABLE IF NOT EXISTS sale_lines (
                sale_id bigint NOT NULL REFERENCES sales,
                product_id integer NOT NULL REFERENCES products,
                name text NOT NULL, price numeric(12,2) NOT NULL,
                quantity integer NOT NULL CHECK(quantity > 0),
                PRIMARY KEY(sale_id, product_id));
            CREATE TABLE IF NOT EXISTS stock_counts (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                product_id integer NOT NULL REFERENCES products,
                counted_at timestamptz NOT NULL DEFAULT now(),
                previous integer NOT NULL, counted integer NOT NULL CHECK(counted >= 0));
            """);
        cmd.ExecuteNonQuery();
    }

    private static Product ReadProduct(NpgsqlDataReader row) =>
        new(row.GetInt32(0), row.GetString(1), row.GetString(2), row.GetDecimal(3), row.GetInt32(4));

    public List<Product> Products()
    {
        using var cmd = source.CreateCommand("SELECT id,name,coalesce(barcode,''),price,stock FROM products ORDER BY name,id");
        using var row = cmd.ExecuteReader();
        List<Product> result = [];
        while (row.Read()) result.Add(ReadProduct(row));
        return result;
    }

    public int Save(int? id, string name, string barcode, decimal price, int initialStock)
    {
        name = name.Trim();
        if (name.Length is 0 or > 150 || barcode.Trim().Length > 64 || price < 0 ||
            price > 999999999.99m || decimal.Round(price, 2) != price || initialStock < 0)
            throw new ArgumentException("Ürün adı, barkod, fiyat ve stok adedini kontrol edin.");
        using var db = source.OpenConnection();
        using var cmd = id is null
            ? Command(db, null, "INSERT INTO products(name,barcode,price,stock) VALUES(@p0,nullif(@p1,''),@p2,@p3) RETURNING id",
                      name, barcode.Trim(), price, initialStock)
            : Command(db, null, "UPDATE products SET name=@p0,barcode=nullif(@p1,''),price=@p2 WHERE id=@p3 RETURNING id",
                      name, barcode.Trim(), price, id.Value);
        try { return (int)(cmd.ExecuteScalar() ?? throw new InvalidOperationException("Ürün bulunamadı.")); }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
        { throw new InvalidOperationException("Bu barkod başka bir üründe kayıtlı.", error); }
    }

    private static Product LockProduct(NpgsqlConnection db, NpgsqlTransaction tx, int id)
    {
        using var cmd = Command(db, tx,
            "SELECT id,name,coalesce(barcode,''),price,stock FROM products WHERE id=@p0 FOR UPDATE", id);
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

    public long Sell(IReadOnlyCollection<CartLine> cart, string payment)
    {
        if (cart.Count == 0 || payment is not ("Nakit" or "Kart / POS"))
            throw new ArgumentException("Sepete ürün ekleyin ve ödeme türü seçin.");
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
        decimal total = confirmed.Sum(line => line.Product.Price * line.Quantity);
        using var sale = Command(db, tx, "INSERT INTO sales(payment,total) VALUES(@p0,@p1) RETURNING id", payment, total);
        long id = (long)sale.ExecuteScalar()!;
        foreach (var line in confirmed)
        {
            using var insert = Command(db, tx, "INSERT INTO sale_lines VALUES(@p0,@p1,@p2,@p3,@p4)",
                id, line.Product.Id, line.Product.Name, line.Product.Price, line.Quantity);
            insert.ExecuteNonQuery();
            using var stock = Command(db, tx, "UPDATE products SET stock=stock-@p0 WHERE id=@p1",
                line.Quantity, line.Product.Id);
            stock.ExecuteNonQuery();
        }
        tx.Commit();
        return id;
    }

    public static (DateTime Start, DateTime End) Period(int period, DateTime today)
    {
        var start = period switch
        {
            1 => today.Date.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            2 => new DateTime(today.Year, today.Month, 1),
            _ => today.Date
        };
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");
        return (TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(start, DateTimeKind.Unspecified), zone),
                TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(today.Date.AddDays(1), DateTimeKind.Unspecified), zone));
    }

    public Report Reports(DateTime start, DateTime end)
    {
        using var db = source.OpenConnection();
        using var tx = db.BeginTransaction(IsolationLevel.RepeatableRead);
        List<Sale> sales = [];
        List<SoldItem> items = [];
        using (var cmd = Command(db, tx, """
            SELECT id,sold_at,payment,total FROM sales WHERE sold_at>=@p0 AND sold_at<@p1
            ORDER BY sold_at DESC,id DESC
            """, start, end))
        using (var row = cmd.ExecuteReader())
            while (row.Read()) sales.Add(new(row.GetInt64(0), row.GetDateTime(1), row.GetString(2), row.GetDecimal(3)));
        using (var cmd = Command(db, tx, """
            SELECT p.name,sum(l.quantity),sum(l.quantity*l.price)
            FROM sale_lines l JOIN sales s ON s.id=l.sale_id JOIN products p ON p.id=l.product_id
            WHERE s.sold_at>=@p0 AND s.sold_at<@p1 GROUP BY p.id,p.name
            ORDER BY sum(l.quantity) DESC,p.name,p.id
            """, start, end))
        using (var row = cmd.ExecuteReader())
            while (row.Read()) items.Add(new(row.GetString(0), row.GetInt64(1), row.GetDecimal(2)));
        tx.Commit();
        return new(sales, items);
    }
}
