using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace MarketDesk;

internal readonly record struct Cell(string Text, bool Number);

internal static class Sheets
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static List<(int Line, Cell[] Cells)> Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase)) return ReadCsv(stream);
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            return ReadXlsx(zip);
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Dosya okunamadı. Excel'de \"Farklı kaydet → Excel Çalışma Kitabı (.xlsx)\" ile kaydedip tekrar deneyin.", error);
        }
    }

    private static XDocument Load(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name) ?? throw new InvalidDataException($"{name} bulunamadı.");
        using var part = entry.Open();
        return XDocument.Load(part);
    }

    private static string SheetPath(ZipArchive zip)
    {
        var workbook = Load(zip, "xl/workbook.xml");
        var id = workbook.Root?.Element(Main + "sheets")?.Elements(Main + "sheet").FirstOrDefault()?.Attribute(Relations + "id")?.Value;
        if (id is null || zip.GetEntry("xl/_rels/workbook.xml.rels") is null) return "xl/worksheets/sheet1.xml";
        var target = Load(zip, "xl/_rels/workbook.xml.rels").Root?.Elements(Package + "Relationship")
            .FirstOrDefault(item => item.Attribute("Id")?.Value == id)?.Attribute("Target")?.Value;
        if (target is null) return "xl/worksheets/sheet1.xml";
        return target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
    }

    private static string Flatten(XElement element) => string.Concat(element.Descendants(Main + "t")
        .Where(text => text.Ancestors(Main + "rPh").FirstOrDefault() is null).Select(text => text.Value));

    private static int Column(string reference)
    {
        int column = 0;
        foreach (char c in reference)
        {
            if (!char.IsAsciiLetter(c)) break;
            column = column * 26 + (char.ToUpperInvariant(c) - 'A' + 1);
        }
        return column - 1;
    }

    private static List<(int, Cell[])> ReadXlsx(ZipArchive zip)
    {
        List<string> shared = zip.GetEntry("xl/sharedStrings.xml") is null
            ? []
            : Load(zip, "xl/sharedStrings.xml").Root!.Elements(Main + "si").Select(Flatten).ToList();
        var sheet = Load(zip, SheetPath(zip));
        List<(int, Cell[])> rows = [];
        int next = 1;
        foreach (var row in sheet.Descendants(Main + "row"))
        {
            int line = int.TryParse(row.Attribute("r")?.Value, out int r) ? r : next;
            next = line + 1;
            List<Cell> cells = [];
            int position = 0;
            foreach (var cell in row.Elements(Main + "c"))
            {
                int column = cell.Attribute("r")?.Value is { } reference ? Column(reference) : position;
                position = column + 1;
                string type = cell.Attribute("t")?.Value ?? "n";
                string raw = cell.Element(Main + "v")?.Value ?? "";
                var value = type switch
                {
                    "s" => new Cell(int.TryParse(raw, out int index) && index < shared.Count ? shared[index] : "", false),
                    "inlineStr" => new Cell(cell.Element(Main + "is") is { } inline ? Flatten(inline) : "", false),
                    "str" or "e" => new Cell(raw, false),
                    "b" => new Cell(raw == "1" ? "DOĞRU" : "YANLIŞ", false),
                    _ => new Cell(raw, raw.Length > 0)
                };
                while (cells.Count < column) cells.Add(new("", false));
                if (column < cells.Count) cells[column] = value;
                else cells.Add(value);
            }
            rows.Add((line, cells.ToArray()));
        }
        return rows;
    }

    private static List<(int, Cell[])> ReadCsv(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            text = Encoding.GetEncoding(1254).GetString(bytes);
        }
        text = text.TrimStart('﻿');
        string firstLine = text.Split('\n')[0];
        char separator = new[] { ';', '\t', ',' }.OrderByDescending(c => firstLine.Count(x => x == c)).First();
        List<(int, Cell[])> rows = [];
        List<Cell> cells = [];
        var field = new StringBuilder();
        bool quoted = false;
        int line = 1, start = 1;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else
                {
                    if (c == '\n') line++;
                    field.Append(c);
                }
            }
            else if (c == '"') quoted = true;
            else if (c == separator) { cells.Add(new(field.ToString(), false)); field.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                cells.Add(new(field.ToString(), false));
                field.Clear();
                rows.Add((start, cells.ToArray()));
                cells = [];
                line++;
                start = line;
            }
            else field.Append(c);
        }
        if (field.Length > 0 || cells.Count > 0)
        {
            cells.Add(new(field.ToString(), false));
            rows.Add((start, cells.ToArray()));
        }
        return rows;
    }

    public static void Write(string path, string sheetName, string[] headers, IEnumerable<object?[]> rows, int[] widths, int textColumn)
    {
        var content = new XElement((XNamespace)"http://schemas.openxmlformats.org/package/2006/content-types" + "Types");
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        content.Add(new XElement(types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                    Override(types, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
                    Override(types, "/xl/worksheets/sheet1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"),
                    Override(types, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"));
        var rootRels = new XElement(Package + "Relationships",
            Relation("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml"));
        var workbook = new XElement(Main + "workbook", new XAttribute(XNamespace.Xmlns + "r", Relations),
            new XElement(Main + "sheets", new XElement(Main + "sheet", new XAttribute("name", sheetName),
                new XAttribute("sheetId", 1), new XAttribute(Relations + "id", "rId1"))));
        var workbookRels = new XElement(Package + "Relationships",
            Relation("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", "worksheets/sheet1.xml"),
            Relation("rId2", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml"));
        var styles = new XElement(Main + "styleSheet",
            new XElement(Main + "fonts", new XAttribute("count", 2),
                new XElement(Main + "font", new XElement(Main + "sz", new XAttribute("val", 11)), new XElement(Main + "name", new XAttribute("val", "Calibri"))),
                new XElement(Main + "font", new XElement(Main + "b"), new XElement(Main + "sz", new XAttribute("val", 11)), new XElement(Main + "name", new XAttribute("val", "Calibri")))),
            new XElement(Main + "fills", new XAttribute("count", 3),
                new XElement(Main + "fill", new XElement(Main + "patternFill", new XAttribute("patternType", "none"))),
                new XElement(Main + "fill", new XElement(Main + "patternFill", new XAttribute("patternType", "gray125"))),
                new XElement(Main + "fill", new XElement(Main + "patternFill", new XAttribute("patternType", "solid"),
                    new XElement(Main + "fgColor", new XAttribute("rgb", "FFFBF0D5")), new XElement(Main + "bgColor", new XAttribute("indexed", 64))))),
            new XElement(Main + "borders", new XAttribute("count", 1), new XElement(Main + "border")),
            new XElement(Main + "cellStyleXfs", new XAttribute("count", 1), new XElement(Main + "xf", new XAttribute("numFmtId", 0))),
            new XElement(Main + "cellXfs", new XAttribute("count", 4),
                new XElement(Main + "xf", new XAttribute("numFmtId", 0), new XAttribute("xfId", 0)),
                new XElement(Main + "xf", new XAttribute("numFmtId", 0), new XAttribute("fontId", 1), new XAttribute("fillId", 2),
                    new XAttribute("xfId", 0), new XAttribute("applyFont", 1), new XAttribute("applyFill", 1)),
                new XElement(Main + "xf", new XAttribute("numFmtId", 49), new XAttribute("xfId", 0), new XAttribute("applyNumberFormat", 1)),
                new XElement(Main + "xf", new XAttribute("numFmtId", 4), new XAttribute("xfId", 0), new XAttribute("applyNumberFormat", 1))));
        var data = new XElement(Main + "sheetData");
        int rowNumber = 1;
        data.Add(new XElement(Main + "row", new XAttribute("r", rowNumber),
            headers.Select((header, i) => TextCell(i, rowNumber, header, 1))));
        foreach (var values in rows)
        {
            rowNumber++;
            var row = new XElement(Main + "row", new XAttribute("r", rowNumber));
            for (int i = 0; i < values.Length; i++)
            {
                switch (values[i])
                {
                    case null:
                        break;
                    case string text:
                        row.Add(TextCell(i, rowNumber, text, i == textColumn ? 2 : 0));
                        break;
                    case decimal amount:
                        row.Add(NumberCell(i, rowNumber, amount.ToString(CultureInfo.InvariantCulture), 3));
                        break;
                    case IFormattable number:
                        row.Add(NumberCell(i, rowNumber, number.ToString(null, CultureInfo.InvariantCulture), 0));
                        break;
                }
            }
            data.Add(row);
        }
        var sheet = new XElement(Main + "worksheet", new XAttribute(XNamespace.Xmlns + "r", Relations),
            new XElement(Main + "sheetViews", new XElement(Main + "sheetView", new XAttribute("workbookViewId", 0),
                new XElement(Main + "pane", new XAttribute("ySplit", 1), new XAttribute("topLeftCell", "A2"),
                    new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")))),
            new XElement(Main + "cols", widths.Select((width, i) => new XElement(Main + "col",
                new XAttribute("min", i + 1), new XAttribute("max", i + 1), new XAttribute("width", width),
                new XAttribute("customWidth", 1), i == textColumn ? new XAttribute("style", 2) : null))),
            data);
        var temp = path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
        {
            Part(zip, "[Content_Types].xml", content);
            Part(zip, "_rels/.rels", rootRels);
            Part(zip, "xl/workbook.xml", workbook);
            Part(zip, "xl/_rels/workbook.xml.rels", workbookRels);
            Part(zip, "xl/styles.xml", styles);
            Part(zip, "xl/worksheets/sheet1.xml", sheet);
        }
        File.Move(temp, path, true);
    }

    private static XElement Override(XNamespace types, string part, string type) =>
        new(types + "Override", new XAttribute("PartName", part), new XAttribute("ContentType", type));

    private static XElement Relation(string id, string type, string target) =>
        new(Package + "Relationship", new XAttribute("Id", id), new XAttribute("Type", type), new XAttribute("Target", target));

    private static string Reference(int column, int row) => $"{(char)('A' + column)}{row}";

    private static XElement TextCell(int column, int row, string text, int style) =>
        new(Main + "c", new XAttribute("r", Reference(column, row)), new XAttribute("s", style), new XAttribute("t", "inlineStr"),
            new XElement(Main + "is", new XElement(Main + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));

    private static XElement NumberCell(int column, int row, string value, int style) =>
        new(Main + "c", new XAttribute("r", Reference(column, row)), new XAttribute("s", style), new XElement(Main + "v", value));

    private static void Part(ZipArchive zip, string name, XElement root)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root).Save(stream);
    }
}

internal static class ProductSheet
{
    public static readonly string[] Headers = ["Ürün adı", "Barkod", "Satış fiyatı", "Stok", "Alış fiyatı"];

    public static void Template(string path, IReadOnlyList<Product> products)
    {
        IEnumerable<object?[]> rows = products.Count > 0
            ? products.Select(p => new object?[] { p.Name, p.Barcode.Length > 0 ? p.Barcode : null, p.Price, p.Stock, p.Cost })
            :
            [
                ["Ekmek", null, 10m, 50, 7.5m],
                ["Süt 1 L", "8690000000011", 32.5m, 24, 26m],
                ["Kola 1 L", "8690000000165", 49.9m, 12, null]
            ];
        Sheets.Write(path, "Ürünler", Headers, rows, [38, 20, 14, 10, 14], 1);
    }

    private static int? Find(string[] headers, int? skip, params string[] names)
    {
        for (int i = 0; i < headers.Length; i++)
            if (i != skip && names.Any(name => headers[i] == name)) return i;
        for (int i = 0; i < headers.Length; i++)
            if (i != skip && names.Any(name => name.Length >= 4 && headers[i].Contains(name, StringComparison.Ordinal))) return i;
        return null;
    }

    private static string Barcode(Cell cell)
    {
        var text = cell.Text.Trim();
        if (cell.Number && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number == decimal.Truncate(number))
            return number.ToString("0", CultureInfo.InvariantCulture);
        return text;
    }

    private static bool Price(Cell cell, out decimal price)
    {
        if (cell.Number && double.TryParse(cell.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            price = decimal.Round((decimal)number, 2);
            return price >= 0 && price <= 999999999.99m;
        }
        return Theme.TryMoney(cell.Text, out price);
    }

    private static bool Stock(Cell cell, out int? stock)
    {
        stock = null;
        var text = cell.Text.Trim();
        if (text.Length == 0) return true;
        if (cell.Number && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            if (number < 0 || number > 10_000_000 || number != Math.Floor(number)) return false;
            stock = (int)number;
            return true;
        }
        if (!Theme.TryQuantity(text, out int parsed)) return false;
        stock = parsed;
        return true;
    }

    public static (List<ImportRow> Rows, List<ImportItem> Errors) Parse(List<(int Line, Cell[] Cells)> sheet)
    {
        var start = sheet.FindIndex(row => row.Cells.Any(cell => cell.Text.Trim().Length > 0));
        if (start < 0) throw new InvalidDataException("Dosya boş görünüyor.");
        var headers = sheet[start].Cells.Select(cell => Market.Fold(cell.Text)).ToArray();
        int? name = Find(headers, null, "urun adi", "urun", "ad", "adi", "isim", "urun ismi", "name", "product");
        int? code = Find(headers, null, "barkod", "barkod no", "barcode", "ean");
        int? cost = Find(headers, null, "alis fiyati", "alis", "maliyet", "cost");
        int? price = Find(headers, cost, "satis fiyati", "fiyat", "fiyati", "price", "tutar");
        int? stock = Find(headers, null, "stok", "adet", "miktar", "stock", "quantity");
        if (name is null || price is null)
            throw new InvalidDataException("İlk satırda \"Ürün adı\" ve \"Satış fiyatı\" başlıkları bulunamadı. Şablonu indirip kullanın.");
        List<ImportRow> rows = [];
        List<ImportItem> errors = [];
        foreach (var (line, cells) in sheet.Skip(start + 1))
        {
            Cell At(int? index) => index is { } i && i < cells.Length ? cells[i] : new("", false);
            var nameText = At(name).Text.Trim();
            var barcode = Barcode(At(code));
            if (nameText.Length == 0 && barcode.Length == 0 && At(price).Text.Trim().Length == 0) continue;
            ImportItem Error(string note) => new(line, nameText, barcode, null, null, ImportAction.Error, note);
            if (nameText.Length == 0) { errors.Add(Error("Ürün adı boş")); continue; }
            if (nameText.Length > 150) { errors.Add(Error("Ürün adı çok uzun")); continue; }
            if (barcode.Length > 64) { errors.Add(Error("Barkod çok uzun")); continue; }
            if (At(price).Text.Trim().Length == 0) { errors.Add(Error("Satış fiyatı boş")); continue; }
            if (!Price(At(price), out var amount)) { errors.Add(Error("Satış fiyatı geçersiz")); continue; }
            if (!Stock(At(stock), out var count)) { errors.Add(Error("Stok geçersiz")); continue; }
            decimal? buy = null;
            if (At(cost).Text.Trim().Length > 0)
            {
                if (!Price(At(cost), out var parsed)) { errors.Add(Error("Alış fiyatı geçersiz")); continue; }
                buy = parsed;
            }
            rows.Add(new(line, nameText, barcode, amount, count, buy));
        }
        return (rows, errors);
    }
}

internal record OrderLine(Product Product, long Sold, double Daily, double? DaysLeft, int Suggested);

internal static class OrderPlan
{
    public static List<OrderLine> Build(IEnumerable<ProductStat> stats, int days = 30, int cover = 14)
    {
        List<OrderLine> lines = [];
        foreach (var stat in stats)
        {
            var product = stat.Product;
            double daily = stat.Quantity / (double)days;
            double? left = daily > 0 ? product.Stock / daily : null;
            if (product.Stock > Theme.LowStock && left is not <= 7) continue;
            int target = Math.Max((int)Math.Ceiling(daily * cover), Theme.LowStock * 2);
            int suggested = Math.Max(0, target - product.Stock);
            if (suggested > 0) lines.Add(new(product, stat.Quantity, daily, left, suggested));
        }
        return lines.OrderBy(line => line.Product.Stock == 0 ? -1 : line.DaysLeft ?? double.MaxValue)
                    .ThenBy(line => line.Product.Name, StringComparer.Create(Theme.Turkish, true)).ToList();
    }

    public static void Write(string path, IReadOnlyList<OrderLine> lines)
    {
        string[] headers = ["Ürün", "Barkod", "Mevcut stok", "Son 30 gün satış", "Günlük ortalama", "Tahmini bitiş (gün)", "Önerilen sipariş", "Alış fiyatı", "Tahmini tutar"];
        var rows = lines.Select(line => new object?[]
        {
            line.Product.Name, line.Product.Barcode.Length > 0 ? line.Product.Barcode : null, line.Product.Stock, line.Sold,
            Math.Round(line.Daily, 1), line.DaysLeft is { } left ? Math.Round(left, 1) : null, line.Suggested,
            line.Product.Cost, line.Product.Cost is { } cost ? cost * line.Suggested : null
        });
        Sheets.Write(path, "Sipariş", headers, rows, [34, 18, 12, 16, 15, 18, 16, 13, 14], 1);
    }
}