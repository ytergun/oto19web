using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

using oto19web.Models;
using oto19web.Data;

namespace oto19web.Controllers;

[Authorize, Route("admin"), AutoValidateAntiforgeryToken]
public sealed class AdminController(Store store, IConfiguration configuration) : Controller
{
    [AllowAnonymous, HttpGet("giris")]
    public async Task<IActionResult> Login(bool? hata, string? error)
    {
        if (User.Identity?.IsAuthenticated == true) return Redirect("/admin");
        if (hata == true || error == "1" || Request.Query.ContainsKey("hata"))
            ViewData["Error"] = "Girilen şifre hatalı, lütfen tekrar deneyin.";
        return await AdminView("Login", "Yönetici Girişi", loadStats: false);
    }

    [AllowAnonymous, HttpPost("giris"), EnableRateLimiting("admin-login")]
    public async Task<IActionResult> SignIn([FromForm] string? pw)
    {
        var expected = configuration["ADMIN_PASSWORD"]!;
        var actual = pw ?? "";
        static byte[] Hash(string s) => SHA256.HashData(Encoding.UTF8.GetBytes(s));
        if (!CryptographicOperations.FixedTimeEquals(Hash(expected), Hash(actual)))
            return Redirect("/admin/giris?hata=1");
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin")], CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        return Redirect("/admin");
    }

    [HttpGet("cikis"), HttpPost("cikis")]
    public async Task<IActionResult> SignOutAdmin()
    {
        await HttpContext.SignOutAsync();
        return Redirect("/");
    }

    [HttpGet("")]
    public async Task<IActionResult> Dashboard(string? q, string? kat, string? gorsel, string? stok, string? msg)
    {
        var filter = new PartFilter(q?.Trim() ?? "", kat?.Trim() ?? "", Stok: stok?.Trim() ?? "", Gorsel: gorsel?.Trim() ?? "");
        ViewData["Notice"] = msg switch
        {
            "kayit" => "Parça bilgileri başarıyla kaydedildi.",
            "stok" => "Stok durumu güncellendi.",
            "sil" => "Parça kaydı silindi.",
            _ => null
        };
        return await AdminView("Dashboard", "Parça Yönetimi", new CatalogPage(await store.Parts(filter, admin: true), filter));
    }

    [HttpGet("parca"), HttpGet("parca/{id:int}")]
    public async Task<IActionResult> Edit(int? id)
    {
        var part = id is null ? new Part() : await store.Part(id.Value, admin: true);
        return part is null ? Redirect("/admin") : await AdminView("Part", id is null ? "Yeni Parça" : "Parça Düzenle", part);
    }

    [HttpPost("parca"), HttpPost("parca/{id:int}"), RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> SavePart(int? id, IFormFile? img)
    {
        var form = await Request.ReadFormAsync();
        string Field(string key) => form[key].ToString().Trim();
        var existing = id is { } value ? await store.Part(value, admin: true) : null;
        if (id is not null && existing is null) return Redirect("/admin");
        var url = Field("image_url");
        var part = new Part
        {
            Id = id ?? 0, Name = Field("name"), Oem = Field("oem"), Brand = Field("brand"),
            Category = Catalogue.Categories.Contains(Field("category")) ? Field("category") : Catalogue.Categories[0],
            Vehicle = Field("vehicle"), Stock = Catalogue.Stocks.Contains(Field("stock")) ? Field("stock") : "Var",
            Description = Field("description"), Image = existing?.Image
        };
        if (part.Name.Length == 0) return await InvalidPart(part, "Parça adı zorunludur.");
        if (!Catalogue.Brands.Contains(part.Brand)) return await InvalidPart(part, "Geçerli bir araç markası seçin.");
        if (url.Length > 0 && Store.SafeImage(url) is null)
            return await InvalidPart(part, "Geçerli bir HTTP(S) görsel adresi girin.");
        Media? media;
        try { media = await Store.Upload(img); }
        catch (ArgumentException ex) { return await InvalidPart(part, ex.Message); }
        var remove = Field("remove_image") == "1";
        try
        {
            await store.SavePart(part with { Image = remove ? null : Store.SafeImage(url) }, media, remove || url.Length > 0);
        }
        catch (KeyNotFoundException) { return Redirect("/admin"); }
        return Redirect("/admin?msg=kayit");
    }

    private async Task<ViewResult> InvalidPart(Part part, string message)
    {
        Response.StatusCode = 400;
        ViewData["Error"] = message;
        return await AdminView("Part", part.Id == 0 ? "Yeni Parça" : "Parça Düzenle", part);
    }

    [HttpPost("parca/{id:int}/gorsel"), RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Image(int id, IFormFile? img)
    {
        Media? upload;
        try { upload = await Store.Upload(img); }
        catch (ArgumentException ex) { return BadRequest(new { ok = false, error = ex.Message }); }
        if (upload is null) return BadRequest(new { ok = false, error = "Bir görsel seçin." });
        if (!await store.ReplaceImage(id, upload)) return NotFound(new { ok = false, error = "Parça bulunamadı." });
        return Json(new { ok = true, image = "/media/" + upload.Filename, missingImages = (await store.Stats()).MissingImages });
    }

    [HttpPost("parca/{id:int}/stok")]
    public async Task<IActionResult> Stock(int id, [FromForm] string? stock)
    {
        await store.Stock(id, stock ?? "");
        return Redirect("/admin?msg=stok");
    }

    [HttpPost("parca/{id:int}/sil")]
    public async Task<IActionResult> DeletePart(int id)
    {
        await store.DeletePart(id);
        return Redirect("/admin?msg=sil");
    }

    [HttpGet("siparisler")]
    public async Task<IActionResult> Orders(string? q, string? durum)
    {
        var query = q?.Trim() ?? "";
        var status = durum?.Trim() ?? "";
        return await AdminView("Orders", "Siparişler", new ListPage<OrderRow>(await store.Orders(query, status), query, status));
    }

    [HttpPost("siparis/{id:int}/durum")]
    public async Task<IActionResult> OrderStatus(int id, [FromForm] string? status)
    {
        await store.UpdateRecord(true, id, status ?? "");
        return Redirect("/admin/siparisler");
    }

    [HttpPost("siparis/{id:int}/sil")]
    public async Task<IActionResult> DeleteOrder(int id)
    {
        await store.UpdateRecord(true, id, null);
        return Redirect("/admin/siparisler");
    }

    [HttpGet("basvurular")]
    public async Task<IActionResult> Applications(string? q, string? durum)
    {
        var query = q?.Trim() ?? "";
        var status = durum?.Trim() ?? "";
        return await AdminView("Applications", "Bayi Başvuruları", new ListPage<Dealer>(await store.Applications(query, status), query, status));
    }

    [HttpPost("basvuru/{id:int}/durum")]
    public async Task<IActionResult> ApplicationStatus(int id, [FromForm] string? status)
    {
        await store.UpdateRecord(false, id, status ?? "");
        return Redirect("/admin/basvurular");
    }

    [HttpPost("basvuru/{id:int}/sil")]
    public async Task<IActionResult> DeleteApplication(int id)
    {
        await store.UpdateRecord(false, id, null);
        return Redirect("/admin/basvurular");
    }

    [HttpGet("ayarlar")]
    public async Task<IActionResult> Settings(string? msg)
    {
        if (msg == "ayar") ViewData["Notice"] = "Site ve iletişim ayarları kaydedildi.";
        return await AdminView("Settings", "Site Ayarları");
    }

    [HttpPost("ayarlar")]
    public async Task<IActionResult> SaveSettings()
    {
        await store.SaveSettings(await Request.ReadFormAsync());
        return Redirect("/admin/ayarlar?msg=ayar");
    }

    private async Task<ViewResult> AdminView(string view, string title, object? model = null, bool loadStats = true)
    {
        ViewData["Title"] = title;
        ViewData["Settings"] = await store.Settings();
        if (loadStats) ViewData["Stats"] = await store.Stats();
        return View(view, model);
    }
}
