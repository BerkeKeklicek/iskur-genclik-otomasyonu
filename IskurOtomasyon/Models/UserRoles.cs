using Microsoft.EntityFrameworkCore;

namespace IskurOtomasyon.Models
{
    // Kullanıcının üstlenebileceği tek bir rol: rol adı, (varsa) sorumlu olunan bölüm ve danışman kaydı
    public record RoleOption(string RoleName, int? DepartmentId, string? DepartmentName, int? AdvisorId)
    {
        public string Label => UserRoles.Label(RoleName);
    }

    // Çoklu rol yönetimi: bir öğretim elemanı aynı zamanda bölüm başkanı veya bölüm başkan yardımcısı olabilir.
    // Kullanıcının rolleri her zaman veritabanından hesaplanır; istemciden gelen rol bilgisine güvenilmez.
    public static class UserRoles
    {
        public const string Chair = "BolumBaskani";
        public const string DeputyChair = "BolumBaskanYardimcisi";
        public const string Advisor = "Danisman";

        // Bir bölümde aynı anda görev yapabilecek en fazla bölüm başkan yardımcısı sayısı
        public const int MaxDeputiesPerDepartment = 2;

        // Bölüm başkanı ve yardımcısı aynı bölüm kapsamında çalışır
        public static bool IsDepartmentManager(string? role) => role == Chair || role == DeputyChair;

        public static string Label(string? role) => role switch
        {
            "Dekanlik" => "Dekanlık",
            "FakulteSekreterligi" => "Fakülte Sekreterliği",
            Chair => "Bölüm Başkanı",
            DeputyChair => "Bölüm Başkan Yardımcısı",
            Advisor => "Öğretim Elemanı (Danışman)",
            "Ogrenci" => "Öğrenci",
            _ => role ?? "-"
        };

        // Kayıt metinlerinde kullanılan kısa ad
        public static string ShortLabel(string? role) => role == Advisor ? "Danışman" : Label(role);

        // Kullanıcının o an sahip olduğu tüm roller. Başkanlık ve yardımcılık yalnızca aktif DepartmentManagers
        // kaydından gelir; görev sona erdiğinde rol de kendiliğinden kalkar.
        public static async Task<List<RoleOption>> GetForUserAsync(AppDbContext db, int userId)
        {
            var roles = new List<RoleOption>();
            var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == userId && u.IsActive);
            if (user?.Role == null) return roles;

            string baseRole = user.Role.RoleName;
            if (baseRole != Advisor && !IsDepartmentManager(baseRole))
                roles.Add(new RoleOption(baseRole, null, null, null));
            if (baseRole == "Ogrenci") return roles;

            var managerDuties = await db.DepartmentManagers
                .Include(m => m.Department)
                .Where(m => m.UserId == userId && m.IsActive)
                .ToListAsync();
            foreach (var m in managerDuties)
                roles.Add(new RoleOption(m.ManagerRole, m.DepartmentId, m.Department?.DepartmentName, null));

            var advisor = await db.Advisors.Include(a => a.Department).FirstOrDefaultAsync(a => a.UserId == userId);
            if (advisor != null || baseRole == Advisor)
                roles.Add(new RoleOption(Advisor, advisor?.DepartmentId, advisor?.Department?.DepartmentName, advisor?.AdvisorId));

            // Girişte hesabın asıl rolü açılır; diğerleri "Rol Değiştir" menüsünde listelenir
            return roles.OrderBy(r => r.RoleName == baseRole ? 0 : 1).ToList();
        }

        // Seçilen rolü oturuma yazar; önceki role ait kapsam bilgileri temizlenir
        public static void Activate(ISession session, RoleOption option)
        {
            session.SetString("RoleName", option.RoleName);
            session.Remove("DepartmentId");
            session.Remove("AdvisorId");
            if (option.DepartmentId.HasValue) session.SetInt32("DepartmentId", option.DepartmentId.Value);
            if (option.AdvisorId.HasValue) session.SetInt32("AdvisorId", option.AdvisorId.Value);
        }
    }
}
