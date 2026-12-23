using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrderQuality.Models;
using OrderQuality.Services;

var builder = WebApplication.CreateBuilder(args);
var connection = new SqliteConnectionStringBuilder(builder.Configuration.GetConnectionString("OrderQuality"));
if (string.IsNullOrWhiteSpace(connection.DataSource))
{
    var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrderQuality");
    Directory.CreateDirectory(dataFolder);
    connection.DataSource = Path.Combine(dataFolder, "checks.db");
}

builder.Services.AddDbContext<OrderQualityContext>(options => options.UseSqlite(connection.ConnectionString));
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<ImportService>();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var database = scope.ServiceProvider.GetRequiredService<OrderQualityContext>();
    database.Database.EnsureCreated();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();
app.Run();
