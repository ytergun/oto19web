using System.Text.Json.Serialization;

namespace oto19web.Models;

public static class Catalogue
{
    public static readonly string[] Brands = ["Porsche", "BMW", "Volkswagen", "Audi", "SEAT", "CUPRA", "Škoda"];
    public static readonly string[] Categories = ["Fren", "Filtre", "Motor", "Süspansiyon", "Elektrik", "Aksesuar"];
    public static readonly string[] Stocks = ["Var", "Yok"];
    public static readonly string[] OrderStates = ["Yeni", "Hazırlanıyor", "Teklif İletildi", "Tamamlandı", "İptal"];
    public static readonly string[] ApplicationStates = ["Bekliyor", "Onaylandı", "Reddedildi"];
    public static string Css(string? status) => status switch
    {
        "Var" or "Onaylandı" or "Tamamlandı" => "ok",
        "Yok" or "Reddedildi" or "İptal" => "err",
        "Yeni" or "Bekliyor" => "warn",
        _ => "info"
    };
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    public static string Date(DateTime? value) => value is { } date
        ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(date, DateTimeKind.Utc), Istanbul).ToString("dd.MM.yyyy HH:mm")
        : "–";
}

public sealed record Part
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string? Oem { get; init; }
    public string? Brand { get; init; }
    public string Category { get; init; } = "Fren";
    public string? Vehicle { get; init; }
    public string? Stock { get; init; } = "Var";
    public string? Image { get; init; }
    public string? Description { get; init; }
    [JsonPropertyName("updated_at")] public DateTime? UpdatedAt { get; init; }
}
public sealed record PartFilter(string Q = "", string Kat = "", string Marka = "", string Stok = "", string Sirala = "", string Gorsel = "");
public sealed record CatalogPage(IReadOnlyList<Part> Rows, PartFilter Filter);
public sealed record CategoryTotal(string Category, long Total);
public sealed record HomePage(IReadOnlyList<Part> Featured, IReadOnlyList<CategoryTotal> Categories);
public sealed record Media(string Filename, string Mime, byte[] Data);
public sealed record Summary(long TotalParts, long MissingImages, long OutOfStock, long NewOrders, long TotalOrders, long PendingApps, long TotalApps);

public sealed record OrderRow
{
    public int Id { get; init; }
    public string? OrderCode { get; init; }
    public string Firm { get; init; } = "";
    public string? Phone { get; init; }
    public string? Note { get; init; }
    public string ItemsJson { get; init; } = "[]";
    public int TotalItems { get; init; }
    public int TotalQty { get; init; }
    public string? Status { get; init; }
    public DateTime? Created { get; init; }
    public OrderItem[] Items()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<OrderItem[]>(ItemsJson, JsonDefaults.Options) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }
}
public sealed record OrderItem(int Id, string Name, string Oem, string Brand, int Qty);
public sealed record OrderRequest(string? Firm, string? Phone, string? Note, OrderInput?[]? Items);
public sealed record OrderInput(
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] int Id,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] int Qty);
public static class JsonDefaults
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web);
}

public sealed record Dealer
{
    public int Id { get; init; }
    public string? Firm { get; init; }
    public string? TaxNo { get; init; }
    public string? Person { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? City { get; init; }
    public string? Note { get; init; }
    public string? Status { get; init; }
    public DateTime? Created { get; init; }
}
public sealed record DealerForm(Dealer Input, Dictionary<string, string> Errors);
public sealed record ListPage<T>(IReadOnlyList<T> Rows, string Query, string Status);
