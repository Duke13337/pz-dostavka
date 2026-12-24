using System.Net;
using Delivery.Core.Data;
using Delivery.Core.Import;
using Delivery.Core.Services;
using Delivery.Web.Infrastructure;
using Delivery.Web.Security;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews(options => options.Filters.AddService<IpAccessFilter>());

builder.Services.AddScoped<ClientContext>();
builder.Services.AddScoped<IpAccessFilter>();

// За прокси (nginx) реальный IP клиента приходит в X-Forwarded-For / X-Forwarded-Proto.
// Заголовкам доверяем только от явно перечисленных прокси (ReverseProxy:KnownProxies).
// Важно: если KnownProxies и KnownIPNetworks пусты, ForwardedHeadersMiddleware ASP.NET
// считает доверенным любой адрес, поэтому без списка прокси middleware не подключаем вовсе.
var knownProxies = (builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
    .Select(value => IPAddress.TryParse(value?.Trim(), out var address) ? address : null)
    .Where(address => address is not null)
    .Select(address => address!)
    .ToArray();

if (knownProxies.Length > 0)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var address in knownProxies)
        {
            options.KnownProxies.Add(address);
        }
    });
}

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:Default.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

builder.Services.AddSingleton<ExcelImportParser>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<ConflictService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<DispatchService>();
builder.Services.AddScoped<IpAccessAdminService>();

var app = builder.Build();

await DbInitializer.InitializeAsync(app.Services);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

if (knownProxies.Length > 0)
{
    app.UseForwardedHeaders();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseMiddleware<IpAccessMiddleware>();
app.UseMiddleware<AuditLogMiddleware>();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

/// <summary>Точка входа приложения, доступная интеграционным тестам (WebApplicationFactory&lt;Program&gt;).</summary>
public partial class Program
{
}
