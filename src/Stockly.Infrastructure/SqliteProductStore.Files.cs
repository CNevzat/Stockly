using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Stockly.Application;
using Stockly.Domain;
namespace Stockly.Infrastructure;

public sealed partial class SqliteProductStore
{
    private static readonly string[] FileHeaders = ["Kod", "Ad", "Kategori", "Konum", "Adet", "Not"];
    private static readonly CsvConfiguration CsvSettings = new(CultureInfo.InvariantCulture) { Delimiter = ";", DetectColumnCountChanges = true };
    private static string CsvSafe(string value) => value.Length > 0 && ("=+-@\t\r".Contains(value[0]) || value[0] == '\'') ? "'" + value : value;
    private static string CsvOriginal(string value) => value.Length > 1 && value[0] == '\'' && "'=+-@\t\r".Contains(value[1]) ? value[1..] : value;
    private static void WriteTable(string path, string[] headers, IReadOnlyList<string[]> rows)
    {
        if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            using var writer = new StreamWriter(path, false, new UTF8Encoding(true)); using var csv = new CsvWriter(writer, CsvSettings);
            foreach (var header in headers) csv.WriteField(CsvSafe(header)); csv.NextRecord();
            foreach (var row in rows) { foreach (var cell in row) csv.WriteField(CsvSafe(cell)); csv.NextRecord(); }
        }
        else if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            using var workbook = new XLWorkbook(); var sheet = workbook.AddWorksheet("Envanter");
            for (var i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
            for (var r = 0; r < rows.Count; r++) for (var c = 0; c < headers.Length; c++) sheet.Cell(r + 2, c + 1).Value = rows[r][c];
            sheet.Row(1).Style.Font.Bold = true; sheet.SheetView.FreezeRows(1); sheet.Columns().Width = 24;
            workbook.SaveAs(path);
        }
        else throw new ArgumentException("CSV veya XLSX uzantısını seçin.");
    }
    public Task WriteTemplateAsync(string path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested(); WriteTable(path, [.. FileHeaders, "Nitelik:Cins"], []); return Task.CompletedTask;
    }
    private static string TreePath(Guid? id, IReadOnlyDictionary<Guid, (string Name, Guid? Parent)> map)
    {
        var parts = new List<string>(); var visited = new HashSet<Guid>();
        while (id.HasValue && map.TryGetValue(id.Value, out var node) && visited.Add(id.Value)) { parts.Add(node.Name); id = node.Parent; }
        parts.Reverse(); return string.Join(" / ", parts);
    }
    public async Task ExportAsync(string path, IReadOnlyCollection<Guid> productIds, CancellationToken ct = default)
    {
        var destination = path;
        path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, ".stockly-" + Guid.NewGuid().ToString("N") + Path.GetExtension(path));
        try
        {
            var state = await GetSnapshotAsync(ct);
            var products = state.Products.Where(x => productIds.Contains(x.Id)).ToList();
            var categories = state.Categories.ToDictionary(x => x.Id, x => (x.Name, x.ParentId));
            var locations = state.Locations.ToDictionary(x => x.Id, x => (x.Name, x.ParentId));
            var attributeIds = state.Values.Where(x => productIds.Contains(x.ProductId)).Select(x => x.AttributeId).ToHashSet();
            var attributes = state.Attributes.Where(x => attributeIds.Contains(x.Id)).ToList();
            string[] headers = [.. FileHeaders, .. attributes.Select(x => "Nitelik:" + x.Name)];
            var rows = new List<string[]>();
            foreach (var product in products)
            {
                var balances = state.Balances.Where(x => x.ProductId == product.Id).ToList();
                if (balances.Count == 0) balances.Add(new StockBalance { LocationId = Location.UnspecifiedId });
                foreach (var balance in balances)
                    rows.Add([product.Code, product.Name, TreePath(product.CategoryId, categories), balance.LocationId == Location.UnspecifiedId ? "" : TreePath(balance.LocationId, locations), balance.Quantity.ToString(CultureInfo.InvariantCulture), product.Note ?? "", .. attributes.Select(a => state.Values.FirstOrDefault(v => v.ProductId == product.Id && v.AttributeId == a.Id)?.Value ?? "")]);
            }
            if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                QuestPDF.Settings.License = LicenseType.Community;
                Document.Create(document => document.Page(page =>
                {
                    page.Size(PageSizes.A4); page.Margin(28); page.DefaultTextStyle(x => x.FontSize(10));
                    page.Header().Text($"Stockly — Envanter ({products.Count} ürün)").FontSize(18).SemiBold();
                    page.Content().PaddingVertical(16).Column(column =>
                    {
                        foreach (var row in rows)
                            column.Item().PaddingBottom(12).Column(item =>
                            {
                                item.Item().Text($"{row[1]} • {row[4]} adet").SemiBold();
                                item.Item().Text($"Kod: {row[0]}\nKategori: {(row[2].Length == 0 ? "Kategorisiz" : row[2])}\nKonum: {(row[3].Length == 0 ? "Konumu belirtilmemiş" : row[3])}");
                                if (row[5].Length > 0) item.Item().Text("Not: " + row[5]);
                                for (var index = 6; index < headers.Length; index++) if (row[index].Length > 0) item.Item().Text($"{headers[index][8..]}: {row[index]}");
                            });
                    });
                    page.Footer().AlignRight().Text(text => { text.Span("Sayfa "); text.CurrentPageNumber(); });
                })).GeneratePdf(path);
            }
            else WriteTable(path, headers, rows);
            ct.ThrowIfCancellationRequested();
            File.Move(path, destination, true);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    public async Task<ImportPreview> PreviewImportAsync(string path, CancellationToken ct = default)
    {
        var errors = new List<string>(); var rows = new List<ImportRow>();
        var raw = new List<string[]>(); string[] headers;
        try
        {
            if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            {
                using var reader = new StreamReader(path, Encoding.UTF8); using var csv = new CsvReader(reader, CsvSettings);
                if (!csv.Read()) return new([], ["Dosya boş."], []);
                csv.ReadHeader(); headers = csv.HeaderRecord!.Select(CsvOriginal).ToArray();
                while (csv.Read()) { ct.ThrowIfCancellationRequested(); raw.Add(Enumerable.Range(0, headers.Length).Select(i => CsvOriginal(csv.GetField(i) ?? "")).ToArray()); }
            }
            else if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                using var book = new XLWorkbook(path); var sheet = book.Worksheets.First(); var last = sheet.LastCellUsed();
                if (last is null) return new([], ["Dosya boş."], []);
                headers = Enumerable.Range(1, last.Address.ColumnNumber).Select(c => sheet.Cell(1, c).GetString()).ToArray();
                for (var r = 2; r <= last.Address.RowNumber; r++)
                {
                    ct.ThrowIfCancellationRequested();
                    if (Enumerable.Range(1, headers.Length).Any(c => sheet.Cell(r, c).HasFormula)) errors.Add($"Satır {r}: Formül yerine sabit değer kullanın.");
                    raw.Add(Enumerable.Range(1, headers.Length).Select(c => sheet.Cell(r, c).GetString()).ToArray());
                }
            }
            else return new([], ["Yalnız CSV veya XLSX dosyaları desteklenir."], []);
        }
        catch (CsvHelperException) { return new([], ["CSV biçimi geçersiz. Standart noktalı virgül ayrımlı şablonu kullanın."], []); }
        if (headers.Distinct(StringComparer.Ordinal).Count() != headers.Length || FileHeaders.Any(h => !headers.Contains(h)) || headers.Any(h => !FileHeaders.Contains(h) && (!h.StartsWith("Nitelik:", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(h[8..]))))
            return new([], ["Başlıklar şablonla uyuşmuyor veya yineleniyor. Kod, Ad, Kategori, Konum, Adet, Not ve Nitelik:Ad sütunlarını kullanın."], []);
        for (var i = 0; i < raw.Count; i++)
        {
            var values = raw[i]; if (values.All(string.IsNullOrWhiteSpace)) continue;
            string Get(string name) => values[Array.IndexOf(headers, name)].Trim();
            if (!int.TryParse(Get("Adet"), NumberStyles.None, CultureInfo.InvariantCulture, out var quantity)) { errors.Add($"Satır {i + 2}: Adet sıfır veya pozitif tam sayı olmalıdır."); continue; }
            var attributes = new Dictionary<string, string>();
            foreach (var (header, index) in headers.Select((h, index) => (h, index)).Where(x => x.h.StartsWith("Nitelik:", StringComparison.Ordinal)))
            {
                var key = header[8..].Trim();
                if (attributes.Keys.Any(x => Normalize(x) == Normalize(key))) errors.Add($"Satır {i + 2}: Nitelik adı yineleniyor: {key}");
                else attributes.Add(key, values[index].Trim());
            }
            rows.Add(new(i + 2, Get("Kod").ToUpperInvariant(), Get("Ad"), Get("Kategori"), Get("Konum"), quantity, Get("Not"), attributes));
        }
        var state = await GetSnapshotAsync(ct);
        errors.AddRange(ValidateImport(rows, state));
        var additions = new List<string>();
        var categoryPaths = state.Categories.Select(x => TreePath(x.Id, state.Categories.ToDictionary(c => c.Id, c => (c.Name, c.ParentId)))).Select(Normalize).ToHashSet();
        var locationPaths = state.Locations.Select(x => TreePath(x.Id, state.Locations.ToDictionary(c => c.Id, c => (c.Name, c.ParentId)))).Select(Normalize).ToHashSet();
        foreach (var row in rows)
        {
            if (row.Category.Length > 0 && !categoryPaths.Contains(Normalize(CanonicalPath(row.Category)))) additions.Add("Kategori: " + CanonicalPath(row.Category));
            if (row.Location.Length > 0 && !locationPaths.Contains(Normalize(CanonicalPath(row.Location)))) additions.Add("Konum: " + CanonicalPath(row.Location));
            foreach (var name in row.Attributes.Keys) if (!state.Attributes.Any(x => x.NormalizedName == Normalize(name))) additions.Add("Nitelik: " + name);
        }
        return new(rows, errors.Distinct().ToList(), additions.Distinct().ToList());
    }
    private static string CanonicalPath(string path) => string.Join(" / ", path.Split('/').Select(x => x.Trim()));
    private static List<string> ValidateImport(IReadOnlyList<ImportRow> rows, InventorySnapshot state)
    {
        var errors = new List<string>();
        if (rows.Count == 0) errors.Add("Aktarılacak ürün satırı yok.");
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Name) || row.Name.Length > 200) errors.Add($"Satır {row.Line}: Ürün adı 1–200 karakter olmalıdır.");
            if (row.Code.Length > 100) errors.Add($"Satır {row.Line}: Kod en fazla 100 karakter olabilir.");
            if (row.Quantity < 0) errors.Add($"Satır {row.Line}: Adet negatif olamaz.");
            if (row.Code.Length > 0 && state.Products.Any(x => string.Equals(x.Code, row.Code, StringComparison.OrdinalIgnoreCase))) errors.Add($"Satır {row.Line}: Ürün kodu zaten kayıtlı: {row.Code}");
            foreach (var path in new[] { row.Category, row.Location }.Where(x => x.Length > 0)) if (path.Split('/').Any(x => string.IsNullOrWhiteSpace(x) || x.Trim().Length > 200)) errors.Add($"Satır {row.Line}: Kategori veya konum yolu geçersiz.");
            if (row.Attributes.Keys.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 200)) errors.Add($"Satır {row.Line}: Nitelik adı geçersiz.");
            if (row.Location.Split('/').Any(x => Normalize(x.Trim()) == Normalize("Konumu belirtilmemiş"))) errors.Add($"Satır {row.Line}: Belirtilmemiş konum için Konum hücresini boş bırakın.");
        }
        foreach (var group in rows.Where(x => x.Code.Length > 0).GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            if (group.Select(x => Normalize(CanonicalPath(x.Location))).Distinct().Count() != group.Count()) errors.Add($"Kod {group.Key}: Aynı ürün ve konum yineleniyor.");
            foreach (var row in group.Skip(1))
                if (row.Name != first.Name || CanonicalPath(row.Category) != CanonicalPath(first.Category) || row.Note != first.Note || row.Attributes.Count != first.Attributes.Count || row.Attributes.Any(x => !first.Attributes.TryGetValue(x.Key, out var value) || value != x.Value))
                    errors.Add($"Satır {row.Line}: Aynı kodun ürün adı, kategorisi, notu ve nitelikleri eşleşmelidir.");
        }
        return errors;
    }
    public async Task ImportAsync(IReadOnlyList<ImportRow> rows, CancellationToken ct = default)
    {
        var state = await GetSnapshotAsync(ct);
        var errors = ValidateImport(rows, state);
        if (errors.Count > 0) throw new ArgumentException(string.Join("\n", errors));
        await using var db = CreateContext(); await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Recheck inside the write transaction: preview never authorizes overwriting existing products.
        var codes = rows.Where(x => x.Code.Length > 0).Select(x => x.Code.ToUpperInvariant()).ToList();
        if (await db.Products.AnyAsync(x => codes.Contains(x.Code.ToUpper()), ct)) throw new ArgumentException("Önizlemeden sonra kaydedilmiş ürün kodları var. Dosyayı yeniden kontrol edin.");
        var categories = await db.Categories.ToListAsync(ct); var locations = await db.Locations.ToListAsync(ct); var attributes = await db.Attributes.ToListAsync(ct);
        Guid? CategoryFor(string path)
        {
            Guid? parent = null; if (path.Length == 0) return null;
            foreach (var segment in path.Split('/').Select(x => x.Trim()))
            {
                var item = categories.FirstOrDefault(x => x.ParentId == parent && Normalize(x.Name) == Normalize(segment));
                if (item is null) { item = new Category { Name = segment, ParentId = parent }; categories.Add(item); db.Categories.Add(item); }
                parent = item.Id;
            }
            return parent;
        }
        Guid LocationFor(string path)
        {
            if (path.Length == 0) return Location.UnspecifiedId;
            Guid? parent = null;
            foreach (var segment in path.Split('/').Select(x => x.Trim()))
            {
                var item = locations.FirstOrDefault(x => x.ParentId == parent && Normalize(x.Name) == Normalize(segment));
                if (item is null) { item = new Location { Name = segment, ParentId = parent }; locations.Add(item); db.Locations.Add(item); }
                parent = item.Id;
            }
            return parent!.Value;
        }
        var products = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var key = row.Code.Length == 0 ? Guid.NewGuid().ToString() : row.Code;
            if (!products.TryGetValue(key, out var product))
            {
                product = Product.CreateImported(row.Name, row.Note, row.Code); product.Update(row.Name, row.Note, CategoryFor(row.Category));
                products.Add(key, product); db.Products.Add(product);
                foreach (var (name, value) in row.Attributes)
                {
                    var attribute = attributes.FirstOrDefault(x => x.NormalizedName == Normalize(name));
                    if (attribute is null) { attribute = new AttributeDefinition { Name = name, NormalizedName = Normalize(name) }; attributes.Add(attribute); db.Attributes.Add(attribute); }
                    db.ProductAttributes.Add(new ProductAttribute { ProductId = product.Id, AttributeId = attribute.Id, Value = value });
                }
            }
            var locationId = LocationFor(row.Location);
            db.Balances.Add(new StockBalance { ProductId = product.Id, LocationId = locationId, Quantity = row.Quantity });
            if (row.Quantity > 0) db.Movements.Add(new StockMovement { ProductId = product.Id, LocationId = locationId, Operation = StockOperation.Add, Quantity = row.Quantity, ResultQuantity = row.Quantity, Note = "Dosyadan ilk envanter aktarımı" });
        }
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
}
