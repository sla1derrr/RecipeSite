using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using RecipeSite.Data;
using RecipeSite.Models;
using RecipeSite.Services;

var builder = WebApplication.CreateBuilder(args);

// Увеличиваем общий размер заголовков на уровне Kestrel (защита от HTTP 431)
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestHeadersTotalSize = 64 * 1024; // 64 KB
});

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// Сжатие ответов (Brotli / Gzip) для максимально быстрой загрузки
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});

// Подключение к БД: PostgreSQL (Railway / production) или SQLite (локальная разработка)
var rawConnectionString = Environment.GetEnvironmentVariable("DATABASE_URL")
                        ?? Environment.GetEnvironmentVariable("DATABASE_PRIVATE_URL")
                        ?? builder.Configuration["DATABASE_URL"]
                        ?? builder.Configuration.GetConnectionString("DefaultConnection");

string connectionString = rawConnectionString ?? "DataSource=app.db;Cache=Shared";
bool usePostgres = !string.IsNullOrEmpty(rawConnectionString) && (
    rawConnectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
    rawConnectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase) ||
    rawConnectionString.Contains("Host=", StringComparison.OrdinalIgnoreCase));

if (usePostgres && (rawConnectionString!.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
                    rawConnectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)))
{
    var uri = new Uri(rawConnectionString);
    var userInfo = uri.UserInfo.Split(':');
    var user = Uri.UnescapeDataString(userInfo[0]);
    var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "";
    var port = uri.Port > 0 ? uri.Port : 5432;
    var database = uri.AbsolutePath.TrimStart('/');

    connectionString = $"Host={uri.Host};Port={port};Database={database};Username={user};Password={password};SSL Mode=Require;Include Error Detail=true";
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    if (usePostgres)
        options.UseNpgsql(connectionString);
    else
        options.UseSqlite(connectionString);
});
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// Персистентные ключи шифрования cookie в БД (защита от раздувания кук при деплоях)
builder.Services.AddDataProtection()
    .PersistKeysToDbContext<ApplicationDbContext>()
    .SetApplicationName("RecipeSite");

// Перенос TempData в сессию, чтобы не перегружать заголовки запроса
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>();

// Ограничиваем параметры и имя кук Identity, чтобы они не разрастались и не вызывали HTTP 431
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = ".RecipeSite.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
    options.SlidingExpiration = true;
});

builder.Services.AddControllersWithViews()
    .AddSessionStateTempDataProvider();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<MealDbService>();
builder.Services.AddHttpClient<SpoonacularService>();
builder.Services.AddHttpClient<EdamamService>();
builder.Services.AddHttpClient<FactsService>();
builder.Services.AddHttpClient<TextTranslationService>();
builder.Services.AddSingleton<SimpleRecipeService>();
builder.Services.AddSingleton<SiteLocalizer>();
builder.Services.AddLocalization();

// Автоматическое определение языка браузера (Accept-Language) + переключение через cookie
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var supportedCultures = new[]
    {
        new CultureInfo("en"),
        new CultureInfo("ru"),
        new CultureInfo("uk"),
        new CultureInfo("pl")
    };

    options.DefaultRequestCulture = new RequestCulture("en");
    options.SupportedCultures = supportedCultures;
    options.SupportedUICultures = supportedCultures;
    options.RequestCultureProviders = new List<IRequestCultureProvider>
    {
        new QueryStringRequestCultureProvider(),
        new CookieRequestCultureProvider(),
        new AcceptLanguageHeaderRequestCultureProvider()
    };
});

var app = builder.Build();

// Настройка для корректной работы за обратным прокси (Caddy / Docker / Railway / Render)
var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                       Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
};
forwardedOptions.KnownIPNetworks.Clear();
forwardedOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOptions);

app.UseResponseCompression();

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Блок для аватарок
var webRoot = app.Environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
var avatarsFolder = Path.Combine(webRoot, "avatars");
Directory.CreateDirectory(avatarsFolder);

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(avatarsFolder),
    RequestPath = "/avatars"
});

app.UseRouting();
app.UseRequestLocalization();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (usePostgres)
        db.Database.Migrate();
    else
        db.Database.EnsureCreated();
}

app.Run();
