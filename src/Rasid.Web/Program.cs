using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.WebEncoders;
using Rasid.Application.Abstractions;
using Rasid.Application.Company;
using Rasid.Application.Customers;
using Rasid.Application.Dashboard;
using Rasid.Application.Invoices;
using Rasid.Application.Items;
using Rasid.Application.Stock;
using Rasid.Application.Warehouses;
using Rasid.Infrastructure;
using Rasid.Infrastructure.Persistence;
using Rasid.Infrastructure.Security;
using Rasid.Web;
using Rasid.Web.Infrastructure;
using Rasid.Web.Realtime;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture, outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}"));

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpCurrentTenant>();
builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<HttpCurrentTenant>());
builder.Services.AddScoped<ITenantScope>(sp => sp.GetRequiredService<HttpCurrentTenant>());
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddRasidAuthentication();
builder.Services.AddRasidLocalization();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddScoped<WarehouseService>();
builder.Services.AddScoped<ItemService>();
builder.Services.AddScoped<CustomerService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<CompanyService>();
builder.Services.AddScoped<DailySummaryWriter>();
builder.Services.AddScoped<StockQueries>();
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton<ILowStockNotifier, HubLowStockNotifier>();
builder.Services.AddRasidRateLimits(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddRasidApiDocs();
// Razor would otherwise write every Arabic letter as a numeric entity, doubling page size.
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
// Sign-in cookies and form tokens are encrypted with these keys; kept outside the container so a redeploy does not sign everyone out.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("rasid");
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
else if (builder.Configuration.GetValue<bool>("DataProtection:InDatabase"))
{
    // A host that starts fresh containers has no disk that lasts; the database does.
    builder.Services.AddSingleton<DatabaseKeyRepository>();
    builder.Services.AddOptions<KeyManagementOptions>()
        .Configure<DatabaseKeyRepository>((o, repository) => o.XmlRepository = repository);
}

// Behind a proxy that ends HTTPS (the demo's Container Apps ingress), trust its X-Forwarded-* headers so cookies
// are Secure, links are https and rate limits see the visitor. Only safe when nothing can reach the app directly.
var behindProxy = builder.Configuration.GetValue<bool>("ForwardedHeaders:Enabled");
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

builder.Services.AddAntiforgery(o => o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
builder.Services.AddSingleton<IConfigureOptions<MvcOptions>, TranslatedBindingMessages>();
builder.Services.AddControllersWithViews(o => o.ModelBinderProviders.Insert(0, new LocalizedDecimalBinderProvider()))
    .AddViewLocalization()
    .AddDataAnnotationsLocalization(o => o.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource)))
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

if (behindProxy)
{
    app.UseForwardedHeaders();
    // Behind the proxy every visitor reaches the app over https, so browsers can be told to never use http.
    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
    }
}

app.UseSecurityHeaders();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging();
// The API answers errors with problem JSON; the screens show an error page in the user's language.
app.UseWhen(c => c.Request.Path.StartsWithSegments("/api"), api => api.UseExceptionHandler().UseStatusCodePages());
app.UseWhen(c => !c.Request.Path.StartsWithSegments("/api"), screens => screens
    .UseExceptionHandler("/error/500")
    .UseStatusCodePagesWithReExecute("/error/{0}"));

app.UseRouting();
app.UseRequestLocalization();
app.UseLanguageCookie();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapStaticAssets().AllowAnonymous();
app.MapGet("/", (HttpContext context) =>
{
    var saved = CookieRequestCultureProvider.ParseCookieValue(context.Request.Cookies[CookieRequestCultureProvider.DefaultCookieName] ?? "");
    var culture = saved?.UICultures.FirstOrDefault().Value is { } c && Localization.Supported.Contains(c) ? c : Localization.Arabic;
    return Results.Redirect($"/{culture}/dashboard");
}).AllowAnonymous();
app.MapControllers();
app.MapHub<AlertsHub>(AlertsHub.Path);
if (app.Configuration.GetValue(ApiDocs.Enabled, app.Environment.IsDevelopment()))
{
    app.MapRasidApiDocs();
}

// Production databases get a reviewed migration script instead (see the README).
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<RasidDbContext>().Database.MigrateAsync();
}

await app.RunAsync();

public partial class Program;
