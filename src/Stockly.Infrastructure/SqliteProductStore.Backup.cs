using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
namespace Stockly.Infrastructure;

public sealed partial class SqliteProductStore
{
    private const long MaximumBackupDatabaseBytes = 8L * 1024 * 1024 * 1024;
    private sealed record BackupManifest(int FormatVersion, string AppVersion, DateTime CreatedUtc, string DatabaseFile, string Sha256, string[] Migrations);
    private static SqliteConnection OpenDatabase(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open(); return connection;
    }
    private static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }
    public async Task BackupAsync(string path, CancellationToken ct = default)
    {
        if (Path.GetFullPath(path) == Path.GetFullPath(databasePath)) throw new ArgumentException("Yedek hedefi canlı veritabanı olamaz.");
        var work = Path.Combine(Path.GetTempPath(), "Stockly", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work);
        var output = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var copy = Path.Combine(work, "database.db");
            using (var source = OpenDatabase(databasePath)) using (var target = OpenDatabase(copy)) source.BackupDatabase(target);
            if (new FileInfo(copy).Length > MaximumBackupDatabaseBytes) throw new ArgumentException("Yedek veritabanı 8 GB sınırını aşıyor.");
            await using var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite($"Data Source={copy};Pooling=False").Options);
            var manifest = new BackupManifest(1, "0.1.0", DateTime.UtcNow, "database.db", await HashAsync(copy, ct), (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray());
            using (var zip = ZipFile.Open(output, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(copy, "database.db", CompressionLevel.Optimal);
                await using var stream = zip.CreateEntry("manifest.json").Open();
                await JsonSerializer.SerializeAsync(stream, manifest, cancellationToken: ct);
            }
            ct.ThrowIfCancellationRequested(); File.Move(output, path, true);
        }
        finally { if (File.Exists(output)) File.Delete(output); Directory.Delete(work, true); }
    }
    public async Task RestoreAsync(string path, CancellationToken ct = default)
    {
        var work = Path.Combine(Path.GetTempPath(), "Stockly", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work);
        try
        {
            var copy = Path.Combine(work, "database.db");
            BackupManifest manifest;
            using (var zip = ZipFile.OpenRead(path))
            {
                if (zip.Entries.Count != 2 || zip.Entries.Count(x => x.FullName == "database.db") != 1 || zip.Entries.Count(x => x.FullName == "manifest.json") != 1)
                    throw new ArgumentException("Geçersiz Stockly yedek içeriği.");
                var manifestEntry = zip.GetEntry("manifest.json")!;
                if (manifestEntry.Length > 65536) throw new ArgumentException("Yedek manifesti geçersiz.");
                await using var stream = manifestEntry.Open();
                manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(stream, cancellationToken: ct) ?? throw new ArgumentException("Yedek manifesti okunamadı.");
                if (manifest.FormatVersion != 1 || manifest.DatabaseFile != "database.db" || manifest.Migrations is null)
                    throw new ArgumentException("Yedek biçimi bu sürümle uyumlu değil.");
                var entry = zip.GetEntry("database.db")!;
                if (entry.Length > MaximumBackupDatabaseBytes) throw new ArgumentException("Yedek veritabanı 8 GB sınırını aşıyor.");
                entry.ExtractToFile(copy);
            }
            if (!string.Equals(await HashAsync(copy, ct), manifest.Sha256, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Yedeğin bütünlük kontrolü başarısız.");
            using (var connection = OpenDatabase(copy))
            {
                using var command = connection.CreateCommand(); command.CommandText = "PRAGMA integrity_check";
                if ((string?)await command.ExecuteScalarAsync(ct) != "ok") throw new ArgumentException("Yedekteki veritabanı bozuk.");
                command.CommandText = "PRAGMA foreign_key_check";
                using var reader = await command.ExecuteReaderAsync(ct);
                if (await reader.ReadAsync(ct)) throw new ArgumentException("Yedekteki veri ilişkileri tutarsız.");
            }
            await using (var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite($"Data Source={copy};Pooling=False").Options))
            {
                var known = db.Database.GetMigrations().ToArray();
                var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray();
                if (applied.Length == 0 || !applied.SequenceEqual(manifest.Migrations) || !applied.SequenceEqual(known.Take(applied.Length)))
                    throw new ArgumentException("Yedek şeması bu uygulamayla uyumlu değil.");
                await db.Database.MigrateAsync(ct);
                // Read photo metadata without loading all full-resolution images into memory.
                _ = await db.ProductImages.Select(x => new { x.Id, x.ProductId, x.IsCover, DataSize = x.Data.Length, ThumbSize = x.Thumbnail.Length }).ToListAsync(ct);
                // Read every mapped table/column before the live database is touched.
                var staged = await new SqliteProductStore(copy).GetSnapshotAsync(ct);
                if (!staged.Locations.Any(x => x.Id == Stockly.Domain.Location.UnspecifiedId))
                    throw new ArgumentException("Yedekte belirtilmemiş konum kaydı bulunamadı.");
            }
            ct.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
            // SQLite performs the destination copy in a transaction. No filesystem swap or automatic backup.
            using var source = OpenDatabase(copy); using var target = OpenDatabase(databasePath); source.BackupDatabase(target);
        }
        catch (InvalidDataException) { throw new ArgumentException("Dosya geçerli bir .stocklybackup yedeği değil."); }
        catch (JsonException) { throw new ArgumentException("Yedek manifesti okunamadı."); }
        catch (SqliteException exception) when (exception.SqliteErrorCode is 1 or 11 or 26)
        { throw new ArgumentException("Yedekteki veritabanı şeması eksik veya bozuk.", exception); }
        finally { Directory.Delete(work, true); }
    }
}
