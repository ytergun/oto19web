using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.WebUtilities;
using Npgsql;

using oto19web.Models;

namespace oto19web.Data;

public sealed class Store(NpgsqlDataSource database, IConfiguration configuration)
{
    public const int ImageLimit = 5 * 1024 * 1024;
    private string DefaultWhatsapp => PhoneDigits(configuration["WHATSAPP"], "905469193354");
    private Dictionary<string, string> Defaults => new()
    {
        ["company_name"] = "Oto19 Otomotiv",
        ["tagline"] = "Porsche, BMW ve Volkswagen Grubu Yedek Parçaları",
        ["about_title"] = "Orijinal ve Yan Sanayi Yedek Parçalar",
        ["about_text"] = string.Join(", ", Catalogue.Brands) + " marka araçlar için orijinal ve yan sanayi yedek parça tedarik ediyoruz.",
        ["address"] = "Oto Sanayi Sitesi, Merkez Depo",
        ["phone"] = "+90 546 919 33 54",
        ["email"] = "siparis@oto19.com",
        ["hours"] = "Pazartesi – Cumartesi: 08:30 – 18:30",
        ["whatsapp"] = DefaultWhatsapp,
        ["notice"] = "Fiyatlar onaylı bayilerimize WhatsApp sipariş hattımız üzerinden iletilmektedir."
    };

    public static string ConnectionString(string value)
    {
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            && !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)) return value;
        var uri = new Uri(value);
        var auth = uri.UserInfo.Split(':', 2);
        var options = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Username = Uri.UnescapeDataString(auth[0]),
            Password = auth.Length == 2 ? Uri.UnescapeDataString(auth[1]) : "",
            Database = uri.AbsolutePath.Length > 1 ? Uri.UnescapeDataString(uri.AbsolutePath[1..]) : Uri.UnescapeDataString(auth[0]),
            GssEncryptionMode = GssEncryptionMode.Disable
        };
        var sqlOptions = QueryHelpers.ParseQuery(uri.Query);
        if (sqlOptions.TryGetValue("sslmode", out var ssl))
        {
            if (!Enum.TryParse<SslMode>(ssl.ToString().Replace("-", ""), true, out var mode))
                throw new InvalidOperationException("Geçersiz sslmode değeri.");
            options.SslMode = mode;
        }
        if (sqlOptions.TryGetValue("sslrootcert", out var root)) options.RootCertificate = root.ToString();
        return options.ConnectionString;
    }

    public async Task CheckConnection()
    {
        await using var conn = await database.OpenConnectionAsync();
        await conn.ExecuteScalarAsync<int>("SELECT 1");
    }

    public async Task Initialize()
    {
        await using var conn = await database.OpenConnectionAsync();
        await using var transaction = await conn.BeginTransactionAsync();
        await conn.ExecuteAsync("SELECT pg_advisory_xact_lock(1919001);", transaction: transaction);
        await conn.ExecuteAsync("""
        CREATE TABLE IF NOT EXISTS parts (
          id SERIAL PRIMARY KEY,
          name TEXT NOT NULL,
          oem TEXT,
          brand TEXT,
          category TEXT NOT NULL,
          vehicle TEXT,
          stock TEXT DEFAULT 'Var',
          image TEXT,
          description TEXT,
          updated_at TIMESTAMPTZ DEFAULT CURRENT_TIMESTAMP
        );
        CREATE TABLE IF NOT EXISTS applications (
          id SERIAL PRIMARY KEY,
          firm TEXT,
          tax_no TEXT,
          person TEXT,
          phone TEXT,
          email TEXT,
          city TEXT,
          note TEXT,
          status TEXT DEFAULT 'Bekliyor',
          created TIMESTAMPTZ DEFAULT CURRENT_TIMESTAMP
        );
        CREATE TABLE IF NOT EXISTS orders (
          id SERIAL PRIMARY KEY,
          order_code TEXT UNIQUE,
          firm TEXT NOT NULL,
          phone TEXT,
          note TEXT,
          items_json TEXT NOT NULL,
          total_items INTEGER NOT NULL DEFAULT 0,
          total_qty INTEGER NOT NULL DEFAULT 0,
          status TEXT DEFAULT 'Yeni',
          created TIMESTAMPTZ DEFAULT CURRENT_TIMESTAMP
        );
        CREATE TABLE IF NOT EXISTS settings (
          key TEXT PRIMARY KEY,
          value TEXT
        );
        CREATE TABLE IF NOT EXISTS media (
          filename TEXT PRIMARY KEY,
          mime TEXT NOT NULL,
          data BYTEA NOT NULL,
          created TIMESTAMPTZ DEFAULT CURRENT_TIMESTAMP
        );
        """, transaction: transaction);
        foreach (var (key, value) in Defaults)
            await conn.ExecuteAsync("INSERT INTO settings(key,value) VALUES (@key,@value) ON CONFLICT (key) DO NOTHING",
                new { key, value }, transaction);
        await transaction.CommitAsync();
    }

    public async Task<Dictionary<string, string>> Settings()
    {
        var settings = Defaults;
        await using var conn = await database.OpenConnectionAsync();
        foreach (var entry in await conn.QueryAsync<Setting>("SELECT key,value FROM settings"))
            if (settings.ContainsKey(entry.Key) && entry.Value is not null) settings[entry.Key] = entry.Value;
        settings["whatsapp"] = PhoneDigits(settings["whatsapp"], DefaultWhatsapp);
        return settings;
    }

    public async Task SaveSettings(IFormCollection form)
    {
        await using var conn = await database.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        foreach (var key in Defaults.Keys)
        {
            if (!form.TryGetValue(key, out var input)) continue;
            var value = input.ToString().Trim();
            if (key == "whatsapp") value = PhoneDigits(value, DefaultWhatsapp);
            await conn.ExecuteAsync("""
                INSERT INTO settings(key,value) VALUES (@key,@value)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value
                """, new { key, value }, tx);
        }
        await tx.CommitAsync();
    }

    private sealed record Setting(string Key, string? Value);

    public async Task<HomePage> Home()
    {
        await using var conn = await database.OpenConnectionAsync();
        using var results = await conn.QueryMultipleAsync("""
            SELECT * FROM parts WHERE brand = ANY(@brands) ORDER BY id DESC LIMIT 8;
            SELECT category, COUNT(*) AS total FROM parts WHERE brand = ANY(@brands) GROUP BY category;
            """, new { brands = Catalogue.Brands });
        return new((await results.ReadAsync<Part>()).AsList(), (await results.ReadAsync<CategoryTotal>()).AsList());
    }

    public async Task<IReadOnlyList<Part>> Parts(PartFilter filter, bool admin = false)
    {
        var clauses = new List<string>();
        if (!admin) clauses.Add("brand = ANY(@brands)");
        if (filter.Kat.Length > 0) clauses.Add("category = @Kat");
        if (filter.Marka.Length > 0) clauses.Add("brand = @Marka");
        if (Catalogue.Stocks.Contains(filter.Stok)) clauses.Add("stock = @Stok");
        if (filter.Gorsel == "var") clauses.Add("NULLIF(TRIM(image), '') IS NOT NULL");
        if (filter.Gorsel == "yok") clauses.Add("NULLIF(TRIM(image), '') IS NULL");
        if (filter.Q.Length > 0)
            clauses.Add("(name ILIKE @q OR oem ILIKE @q OR brand ILIKE @q OR vehicle ILIKE @q OR description ILIKE @q)");
        var sort = filter.Sirala switch
        {
            "ad_asc" => "LOWER(name) ASC, id DESC",
            "ad_desc" => "LOWER(name) DESC, id DESC",
            _ => "id DESC"
        };
        var where = clauses.Count > 0 ? " WHERE " + string.Join(" AND ", clauses) : "";
        await using var conn = await database.OpenConnectionAsync();
        return (await conn.QueryAsync<Part>("SELECT * FROM parts" + where + " ORDER BY " + sort,
            new { filter.Kat, filter.Marka, filter.Stok, q = $"%{filter.Q}%", brands = Catalogue.Brands })).AsList();
    }

    public async Task<Part?> Part(int id, bool admin = false)
    {
        await using var conn = await database.OpenConnectionAsync();
        return await conn.QuerySingleOrDefaultAsync<Part>(
            "SELECT * FROM parts WHERE id = @id AND (@admin OR brand = ANY(@brands))",
            new { id, admin, brands = Catalogue.Brands });
    }

    public async Task<Summary> Stats()
    {
        await using var conn = await database.OpenConnectionAsync();
        return await conn.QuerySingleAsync<Summary>("""
            SELECT (SELECT COUNT(*) FROM parts) AS total_parts,
                   (SELECT COUNT(*) FROM parts WHERE NULLIF(TRIM(image),'') IS NULL) AS missing_images,
                   (SELECT COUNT(*) FROM parts WHERE stock='Yok') AS out_of_stock,
                   (SELECT COUNT(*) FROM orders WHERE status='Yeni') AS new_orders,
                   (SELECT COUNT(*) FROM orders) AS total_orders,
                   (SELECT COUNT(*) FROM applications WHERE status='Bekliyor') AS pending_apps,
                   (SELECT COUNT(*) FROM applications) AS total_apps
            """);
    }

    public async Task SavePart(Part part, Media? upload, bool replaceImage)
    {
        await using var conn = await database.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var existing = part.Id == 0 ? null : await conn.QuerySingleOrDefaultAsync<Part>(
            "SELECT * FROM parts WHERE id=@Id FOR UPDATE", part, tx);
        if (part.Id != 0 && existing is null) throw new KeyNotFoundException();
        if (upload is not null)
            await conn.ExecuteAsync("INSERT INTO media(filename,mime,data) VALUES (@Filename,@Mime,@Data)", upload, tx);
        var target = part with { Image = upload is not null ? "/media/" + upload.Filename : replaceImage ? part.Image : existing?.Image };
        if (part.Id == 0)
            await conn.ExecuteAsync("""
                INSERT INTO parts(name,oem,brand,category,vehicle,stock,image,description)
                VALUES (@Name,@Oem,@Brand,@Category,@Vehicle,@Stock,@Image,@Description)
                """, target, tx);
        else
            await conn.ExecuteAsync("""
                UPDATE parts SET name=@Name,oem=@Oem,brand=@Brand,category=@Category,vehicle=@Vehicle,
                    stock=@Stock,image=@Image,description=@Description,updated_at=CURRENT_TIMESTAMP WHERE id=@Id
                """, target, tx);
        if (existing?.Image != target.Image) await RemoveUnusedImage(conn, tx, existing?.Image);
        await tx.CommitAsync();
    }

    public async Task<bool> ReplaceImage(int id, Media upload)
    {
        await using var conn = await database.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var existing = await conn.QuerySingleOrDefaultAsync<Part>("SELECT * FROM parts WHERE id=@id FOR UPDATE", new { id }, tx);
        if (existing is null) return false;
        await conn.ExecuteAsync("INSERT INTO media(filename,mime,data) VALUES (@Filename,@Mime,@Data)", upload, tx);
        await conn.ExecuteAsync("UPDATE parts SET image=@image, updated_at=CURRENT_TIMESTAMP WHERE id=@id",
            new { id, image = "/media/" + upload.Filename }, tx);
        await RemoveUnusedImage(conn, tx, existing.Image);
        await tx.CommitAsync();
        return true;
    }

    public async Task DeletePart(int id)
    {
        await using var conn = await database.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var previous = await conn.QuerySingleOrDefaultAsync<string>(
            "DELETE FROM parts WHERE id=@id RETURNING image", new { id }, tx);
        await RemoveUnusedImage(conn, tx, previous);
        await tx.CommitAsync();
    }

    private static Task RemoveUnusedImage(NpgsqlConnection conn, DbTransaction tx, string? image)
    {
        if (image?.StartsWith("/media/", StringComparison.Ordinal) != true) return Task.CompletedTask;
        return conn.ExecuteAsync("""
            DELETE FROM media WHERE filename=@filename AND NOT EXISTS (SELECT 1 FROM parts WHERE image=@image)
            """, new { filename = image[7..], image }, tx);
    }

    public async Task<Media?> ReadImage(string filename)
    {
        await using var conn = await database.OpenConnectionAsync();
        return await conn.QuerySingleOrDefaultAsync<Media>("SELECT filename,mime,data FROM media WHERE filename=@filename", new { filename });
    }

    public async Task Stock(int id, string stock)
    {
        if (!Catalogue.Stocks.Contains(stock)) return;
        await using var conn = await database.OpenConnectionAsync();
        await conn.ExecuteAsync("UPDATE parts SET stock=@stock,updated_at=CURRENT_TIMESTAMP WHERE id=@id", new { id, stock });
    }

    public async Task<(string? Code, OrderItem[] Items)> SubmitOrder(OrderRequest request)
    {
        var input = (request.Items ?? []).OfType<OrderInput>().Take(100).Where(item => item.Id > 0).ToArray();
        if (input.Length == 0) return (null, []);
        await using var conn = await database.OpenConnectionAsync();
        var parts = (await conn.QueryAsync<Part>(
            "SELECT * FROM parts WHERE id=ANY(@ids) AND brand=ANY(@brands)",
            new { ids = input.Select(item => item.Id).Distinct().ToArray(), brands = Catalogue.Brands })).ToDictionary(x => x.Id);
        var items = input.Where(item => parts.ContainsKey(item.Id)).Select(item =>
        {
            var part = parts[item.Id];
            return new OrderItem(item.Id, part.Name, part.Oem ?? "", part.Brand ?? "", Math.Clamp(item.Qty, 1, 9999));
        }).ToArray();
        if (items.Length == 0) return (null, []);
        var code = await conn.QuerySingleAsync<string>("""
            WITH next_order AS (SELECT nextval(pg_get_serial_sequence('orders','id')) AS id)
            INSERT INTO orders(id,order_code,firm,phone,note,items_json,total_items,total_qty)
            SELECT id,'SIP-' || (1000 + id),@firm,@phone,@note,@items,@count,@qty FROM next_order
            RETURNING order_code
            """, new { request.Firm, request.Phone, request.Note,
                        items = JsonSerializer.Serialize(items, JsonDefaults.Options), count = items.Length, qty = items.Sum(x => x.Qty) });
        return (code, items);
    }

    public async Task<IReadOnlyList<OrderRow>> Orders(string query, string status)
    {
        await using var conn = await database.OpenConnectionAsync();
        return (await conn.QueryAsync<OrderRow>("""
            SELECT * FROM orders WHERE (@status='' OR status=@status)
            AND (@query='' OR order_code ILIKE @pattern OR firm ILIKE @pattern OR phone ILIKE @pattern) ORDER BY id DESC
            """, new { query, status, pattern = $"%{query}%" })).AsList();
    }

    public async Task<IReadOnlyList<Dealer>> Applications(string query, string status)
    {
        await using var conn = await database.OpenConnectionAsync();
        return (await conn.QueryAsync<Dealer>("""
            SELECT * FROM applications WHERE (@status='' OR status=@status)
            AND (@query='' OR firm ILIKE @pattern OR tax_no ILIKE @pattern OR person ILIKE @pattern OR city ILIKE @pattern)
            ORDER BY id DESC
            """, new { query, status, pattern = $"%{query}%" })).AsList();
    }

    public async Task AddApplication(Dealer application)
    {
        await using var conn = await database.OpenConnectionAsync();
        await conn.ExecuteAsync("""
            INSERT INTO applications(firm,tax_no,person,phone,email,city,note) VALUES (@Firm,@TaxNo,@Person,@Phone,@Email,@City,@Note)
            """, application);
    }

    public async Task UpdateRecord(bool order, int id, string? status)
    {
        if (status is not null && !(order ? Catalogue.OrderStates : Catalogue.ApplicationStates).Contains(status)) return;
        var table = order ? "orders" : "applications";
        await using var conn = await database.OpenConnectionAsync();
        var sql = status is null ? $"DELETE FROM {table} WHERE id=@id" : $"UPDATE {table} SET status=@status WHERE id=@id";
        await conn.ExecuteAsync(sql, new { id, status });
    }

    public static string PhoneDigits(string? raw, string fallback = "")
    {
        var clean = Regex.Replace(raw ?? "", "[^0-9]", "");
        return clean.Length > 0 ? clean : fallback;
    }

    public static string? SafeImage(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Any(char.IsControl)) return null;
        if (input.StartsWith("/media/", StringComparison.Ordinal) || input.StartsWith("/uploads/", StringComparison.Ordinal))
            return Regex.IsMatch(input, "^/(media|uploads)/[a-zA-Z0-9_.-]+$") && !input.Contains("..") ? input : null;
        return Uri.TryCreate(input, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;
    }

    public static async Task<Media?> Upload(IFormFile? file)
    {
        if (file is null) return null;
        if (file.Length is < 1 or > ImageLimit) throw new ArgumentException("Görsel en fazla 5 MB olabilir.");
        await using var mem = new MemoryStream();
        await file.CopyToAsync(mem);
        var bytes = mem.ToArray();
        (string ext, string mime) = FileFormat(bytes);
        return new($"part-{Guid.NewGuid():N}.{ext}", mime, bytes);
    }

    private static (string, string) FileFormat(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 255,216,255 })) return ("jpg", "image/jpeg");
        if (bytes.StartsWith(new byte[] { 137,80,78,71,13,10,26,10 })) return ("png", "image/png");
        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)) return ("gif", "image/gif");
        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8)) return ("webp", "image/webp");
        throw new ArgumentException("Yalnızca JPG, PNG, WebP veya GIF görselleri yüklenebilir.");
    }
}
