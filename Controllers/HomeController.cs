using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;

using oto19web.Models;
using oto19web.Data;

namespace oto19web.Controllers;

public sealed class HomeController(Store store) : Controller
{
    [HttpGet("/"), HttpHead("/")]
    public async Task<IActionResult> Index() => await ShopView("Index", "Ana Sayfa", await store.Home());

    [HttpGet("/katalog"), HttpHead("/katalog")]
    public async Task<IActionResult> Catalog(string? q, string? kat, string? marka, string? stok, string? sirala)
    {
        var filter = new PartFilter(q?.Trim() ?? "", kat?.Trim() ?? "",
            Catalogue.Brands.Contains(marka) ? marka! : "", stok?.Trim() ?? "", sirala?.Trim() ?? "");
        return await ShopView("Catalog", "Parça Kataloğu", new CatalogPage(await store.Parts(filter), filter));
    }

    [HttpGet("/iletisim"), HttpHead("/iletisim")]
    public async Task<IActionResult> Contact() => await ShopView("Contact", "Hakkımızda ve İletişim");

    [HttpGet("/liste"), HttpHead("/liste")]
    public async Task<IActionResult> List() => await ShopView("List", "Sipariş Listem");

    [HttpGet("/api/parca/{id:int}"), HttpHead("/api/parca/{id:int}")]
    public async Task<IActionResult> Product(int id)
    {
        var part = await store.Part(id);
        if (part is null) return NotFound(new { ok = false, error = "Parça bulunamadı" });
        return Json(new { ok = true, part });
    }

    [HttpGet("/media/{filename}"), HttpHead("/media/{filename}")]
    public async Task<IActionResult> Image(string filename)
    {
        if (!Regex.IsMatch(filename, "^[a-zA-Z0-9_.-]{1,200}$")) return NotFound();
        var media = await store.ReadImage(filename);
        if (media is null || media.Mime is not ("image/jpeg" or "image/png" or "image/webp" or "image/gif"))
            return NotFound("Görsel bulunamadı");
        Response.Headers.CacheControl = "public, max-age=86400";
        return File(media.Data, media.Mime);
    }

    [HttpPost("/api/siparis"), RequestSizeLimit(128 * 1024)]
    public async Task<IActionResult> Order([FromBody] OrderRequest? request)
    {
        var firm = request?.Firm?.Trim() ?? "";
        var phone = request?.Phone?.Trim() ?? "";
        var note = request?.Note?.Trim() ?? "";
        if (firm.Length is 0 or > 200) return OrderError("Firma unvanı 1–200 karakter olmalıdır.");
        if (!Regex.IsMatch(phone, "^[0-9+ ()-]{10,18}$")) return OrderError("Lütfen geçerli bir iletişim telefonu girin.");
        if (note.Length > 2000) return OrderError("Sipariş notu en fazla 2000 karakter olabilir.");
        if (request?.Items is not { Length: > 0 }) return OrderError("Sipariş listenizde en az bir parça olmalıdır.");

        var (code, items) = await store.SubmitOrder(request with { Firm = firm, Phone = phone, Note = note });
        if (code is null) return OrderError("Geçerli ürün bulunamadı.");
        var settings = await store.Settings();
        var lines = items.Select(x => $"• {x.Name}{(x.Oem.Length == 0 ? "" : $" ({x.Oem})")} x{x.Qty}");
        var message = $"Merhaba, toptan sipariş talebi ({code})\nFirma: {firm}\nTelefon: {phone}\n\n"
            + string.Join('\n', lines) + (note.Length == 0 ? "" : $"\n\nNot: {note}");
        return Json(new { ok = true, orderCode = code, waUrl = $"https://wa.me/{settings["whatsapp"]}?text={Uri.EscapeDataString(message)}" });
    }

    private BadRequestObjectResult OrderError(string error) => BadRequest(new { ok = false, error });

    [HttpGet("/bayi-basvuru"), HttpHead("/bayi-basvuru")]
    public async Task<IActionResult> Apply() => await ShopView("Apply", "Bayi Başvurusu", new DealerForm(new(), []));

    [HttpPost("/bayi-basvuru"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplyPost([FromForm] string? firm, [FromForm(Name = "tax_no")] string? taxNo,
        [FromForm] string? person, [FromForm] string? phone, [FromForm] string? email, [FromForm] string? city, [FromForm] string? note)
    {
        var input = new Dealer
        {
            Firm = firm?.Trim(), TaxNo = taxNo?.Trim(), Person = person?.Trim(), Phone = phone?.Trim(),
            Email = email?.Trim(), City = city?.Trim(), Note = note?.Trim()
        };
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(input.Firm)) errors["firm"] = "Firma unvanı zorunlu.";
        if (!Regex.IsMatch(input.TaxNo ?? "", "^[0-9]{10}$")) errors["tax_no"] = "Vergi numarası 10 haneli olmalı.";
        if (string.IsNullOrEmpty(input.Person)) errors["person"] = "Yetkili adı zorunlu.";
        if (!Regex.IsMatch(input.Phone ?? "", "^[0-9+ ()-]{10,18}$")) errors["phone"] = "Geçerli telefon girin.";
        if (string.IsNullOrEmpty(input.Email) || !new EmailAddressAttribute().IsValid(input.Email)) errors["email"] = "Geçerli e-posta girin.";
        if (string.IsNullOrEmpty(input.City)) errors["city"] = "Şehir zorunlu.";
        if (errors.Count > 0)
        {
            Response.StatusCode = 400;
            return await ShopView("Apply", "Bayi Başvurusu", new DealerForm(input, errors));
        }
        await store.AddApplication(input);
        return await ShopView("Thanks", "Başvuru Alındı");
    }

    [HttpGet("/saglik"), HttpHead("/saglik")]
    public async Task<IActionResult> Health()
    {
        await store.CheckConnection();
        return Json(new { status = "ok", runtime = "aspnetcore-mvc" });
    }

    [Route("/hata")]
    public IActionResult Error() => StatusCode(500, "Beklenmeyen bir sunucu hatası oluştu.");

    private async Task<ViewResult> ShopView(string view, string title, object? model = null)
    {
        ViewData["Title"] = title;
        ViewData["Settings"] = await store.Settings();
        return View(view, model);
    }
}
