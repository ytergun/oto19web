using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Npgsql;
using oto19web.Data;

var builder = WebApplication.CreateBuilder(args);
LoadLocalEnv(builder.Configuration, Path.Combine(builder.Environment.ContentRootPath, ".env"));
var databaseUrl = builder.Configuration["ConnectionStrings:Postgres"] ?? builder.Configuration["DATABASE_URL"];
if (string.IsNullOrWhiteSpace(databaseUrl))
    throw new InvalidOperationException("DATABASE_URL veya ConnectionStrings:Postgres ayarlanmalı.");
if (string.IsNullOrEmpty(builder.Configuration["ADMIN_PASSWORD"]))
    throw new InvalidOperationException("ADMIN_PASSWORD ayarlanmalı.");
if (int.TryParse(builder.Configuration["PORT"], out var port) && port is > 0 and <= 65535)
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
else if (string.IsNullOrEmpty(builder.Configuration["ASPNETCORE_URLS"]))
    builder.WebHost.UseUrls("http://127.0.0.1:3000");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(Store.ConnectionString(databaseUrl)));
builder.Services.AddSingleton<Store>();
Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;
builder.Services.AddControllersWithViews();
var protectionDirectory = builder.Configuration["DATA_PROTECTION_DIRECTORY"]
    ?? Path.Combine(builder.Environment.ContentRootPath, ".keys");
var keyDirectory = OperatingSystem.IsWindows()
    ? Directory.CreateDirectory(protectionDirectory)
    : Directory.CreateDirectory(protectionDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
var protection = builder.Services.AddDataProtection().SetApplicationName("Oto19").PersistKeysToFileSystem(keyDirectory);
if (OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi();
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/admin/giris";
    options.Cookie.Name = "oto19.mvc.admin";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase))
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else
            context.Response.Redirect("/admin/giris");
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("admin-login", context =>
        System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new() { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
// Railway terminates HTTPS; only use forwarded scheme when running there.
if (!string.IsNullOrWhiteSpace(app.Configuration["RAILWAY_SERVICE_ID"]))
{
    var forwarding = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedFor };
    forwarding.KnownIPNetworks.Clear();
    forwarding.KnownProxies.Clear();
    app.UseForwardedHeaders(forwarding);
}
app.UseExceptionHandler("/hata");
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
await app.Services.GetRequiredService<Store>().Initialize();
await app.RunAsync();

static void LoadLocalEnv(ConfigurationManager config, string file)
{
    if (!File.Exists(file)) return;
    foreach (var line in File.ReadLines(file))
    {
        var position = line.IndexOf('=');
        if (position <= 0 || line.TrimStart().StartsWith('#')) continue;
        var key = line[..position].Trim();
        var value = line[(position + 1)..].Trim();
        if (value.Length >= 2 && value[0] == value[^1] && value[0] is '\'' or '"') value = value[1..^1];
        if (config[key] is null) config[key] = value;
    }
}
