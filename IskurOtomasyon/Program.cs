using IskurOtomasyon.Models;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Bağlantı adresini al, eğer appsettings'ten okuyamazsa doğrudan bu adresi kullan:
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=.\\SQLEXPRESS;Database=IskurOtomasyonDB;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

// 1. Veritabanı Bağlantısı
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString));

// 2. MVC ve Session (Oturum Yönetimi) Servisleri
// Tüm POST formlarında CSRF (sahte istek) koruması: formlar asp-action ile oluşturulduğu için belirteç otomatik eklenir (Madde 11)
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

// Dinamik karekod gizli anahtarı (appsettings.json -> "Qr:Secret"); tanımlı değilse her başlangıçta rastgele üretilir
var qrSecret = builder.Configuration["Qr:Secret"];
if (!string.IsNullOrWhiteSpace(qrSecret))
    SystemRulesAndSecurity.QrSecret = qrSecret;

// Parametrik kuralları (izin hakkı, uyarı eşiği, plan kuralları vb.) SystemSettings tablosundan yükle (Madde 5.1)
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SystemRulesAndSecurity.LoadSettingsAsync(db);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "SystemSettings tablosu okunamadı; varsayılan parametreler kullanılacak. DatabaseSetup.sql betiğinin çalıştırıldığından emin olun.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseSession();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}");

app.Run();