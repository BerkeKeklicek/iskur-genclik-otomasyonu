using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace IskurOtomasyon.Models
{
    // 1. Veritabanı Yönetim Sınıfı (DbContext)
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Role> Roles { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Unit> Units { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Advisor> Advisors { get; set; }
        public DbSet<Student> Students { get; set; }
        public DbSet<AdvisorAssignment> AdvisorAssignments { get; set; }
        public DbSet<WorkPlan> WorkPlans { get; set; }
        public DbSet<WorkPlanDay> WorkPlanDays { get; set; }
        public DbSet<LeaveRequest> LeaveRequests { get; set; }
        public DbSet<Attendance> Attendances { get; set; }
        public DbSet<TaskItem> Tasks { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }

        // DatabaseSetup.sql ile oluşturulan ek tablolar (Madde 3, 4.1, 5, 5.1, 9)
        public DbSet<SystemSetting> SystemSettings { get; set; }
        public DbSet<ExamPeriod> ExamPeriods { get; set; }
        public DbSet<ProgramPeriod> ProgramPeriods { get; set; }
        public DbSet<LeaveRequestHistory> LeaveRequestHistories { get; set; }
        public DbSet<DepartmentManager> DepartmentManagers { get; set; }
    }

    // 2. Güvenlik, 30 Saniyelik Dinamik Karekod (TOTP) ve Sistem Parametreleri Yardımcı Sınıfı
    public static class SystemRulesAndSecurity
    {
        // Yetkili kullanıcılarca kod değiştirmeden güncellenebilen parametrik izin ve saat sınırları (Madde 5.1)
        // Değerler SystemSettings tablosundan okunur (LoadSettingsAsync); uygulama yeniden başlasa da korunur.
        public static int ParametricLeaveEntitlement { get; set; } = 10;
        public static int LeaveWarningThreshold { get; set; } = 7;
        public static double FullDayHours { get; set; } = 7.5;
        public static double HalfDayHours { get; set; } = 3.75;
        public static bool HealthReportCountsTowardQuota { get; set; } = false;
        public static int AbsenceReviewThreshold { get; set; } = 3;
        public static int MinDaysPerWeek { get; set; } = 1;
        public static int MaxDaysPerWeek { get; set; } = 3;
        public static int PlanDeadlineDay { get; set; } = 15;
        public static int PlanOpenMonthsBefore { get; set; } = 1;
        public static int MaxFailedLogins { get; set; } = 5;
        public static int LockoutMinutes { get; set; } = 15;

        public const string HealthReportLeaveType = "Sağlık Raporu";
        public const string AbsenceReportLeaveType = "Devamsızlık Bildirimi";

        // Karekod gizli anahtarı: appsettings.json içindeki "Qr:Secret" değeri, yoksa uygulama başlangıcında rastgele üretilir.
        // (Anahtar kaynak kodda sabit tutulursa herkes geçerli kodu hesaplayabilir.)
        public static string QrSecret { get; set; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        public static async Task LoadSettingsAsync(AppDbContext context)
        {
            var settings = await context.SystemSettings.AsNoTracking().ToDictionaryAsync(s => s.SettingKey, s => s.SettingValue);

            int GetInt(string key, int fallback) =>
                settings.TryGetValue(key, out var v) && int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : fallback;
            double GetDouble(string key, double fallback) =>
                settings.TryGetValue(key, out var v) && double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : fallback;

            ParametricLeaveEntitlement = GetInt("LeaveQuota", ParametricLeaveEntitlement);
            LeaveWarningThreshold = GetInt("LeaveWarningThreshold", LeaveWarningThreshold);
            HealthReportCountsTowardQuota = GetInt("HealthReportCountsTowardQuota", HealthReportCountsTowardQuota ? 1 : 0) == 1;
            AbsenceReviewThreshold = GetInt("AbsenceReviewThreshold", AbsenceReviewThreshold);
            FullDayHours = GetDouble("FullDayHours", FullDayHours);
            HalfDayHours = GetDouble("HalfDayHours", HalfDayHours);
            MinDaysPerWeek = GetInt("MinDaysPerWeek", MinDaysPerWeek);
            MaxDaysPerWeek = GetInt("MaxDaysPerWeek", MaxDaysPerWeek);
            PlanDeadlineDay = GetInt("PlanDeadlineDay", PlanDeadlineDay);
            PlanOpenMonthsBefore = GetInt("PlanOpenMonthsBefore", PlanOpenMonthsBefore);
            MaxFailedLogins = GetInt("MaxFailedLogins", MaxFailedLogins);
            LockoutMinutes = GetInt("LockoutMinutes", LockoutMinutes);
        }

        public static async Task SaveSettingAsync(AppDbContext context, string key, string value, int? userId)
        {
            var setting = await context.SystemSettings.FirstOrDefaultAsync(s => s.SettingKey == key);
            if (setting == null)
            {
                setting = new SystemSetting { SettingKey = key };
                context.SystemSettings.Add(setting);
            }
            setting.SettingValue = value;
            setting.UpdatedAt = DateTime.Now;
            setting.UpdatedByUserId = userId;
        }

        // Plan günü için saat karşılığı (Tam gün / Yarım gün)
        public static double HoursForPlanDay(WorkPlanDay? day) =>
            day != null && day.IsHalfDay ? HalfDayHours : FullDayHours;

        // İzin talebinin izin hakkından düşülüp düşülmeyeceği (Sağlık raporu istisnası - Madde 5.1)
        public static bool CountsTowardQuota(string? leaveType) =>
            leaveType != HealthReportLeaveType || HealthReportCountsTowardQuota;

        // Basit biçim doğrulamaları (Madde 3 & 11: veri doğrulama)
        public static bool IsValidTcNo(string? tc) =>
            !string.IsNullOrEmpty(tc) && tc.Length == 11 && tc.All(char.IsDigit) && tc[0] != '0';

        public static string NormalizeIban(string? iban) =>
            new string((iban ?? "").ToUpperInvariant().Where(c => !char.IsWhiteSpace(c)).ToArray());

        public static bool IsValidIban(string? iban)
        {
            var n = NormalizeIban(iban);
            return n.Length == 26 && n.StartsWith("TR") && n.Substring(2).All(char.IsDigit);
        }

        public static bool IsValidPhone(string? phone)
        {
            var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
            return digits.Length == 11 && digits[0] == '0';
        }

        // Gerçekleşen çalışma saati: her devam kaydı, bağlı olduğu plan günü yarım günse yarım gün saati, değilse tam gün saati sayılır
        public static double CalculateActualHours(IEnumerable<Attendance> attendances, IEnumerable<WorkPlan> plans)
        {
            var planDays = plans.SelectMany(p => p.Days.Select(d => (p.StudentId, Day: d))).ToList();
            return attendances.Sum(a => HoursForPlanDay(
                planDays.FirstOrDefault(x => a.WorkPlanDayId.HasValue && x.Day.WorkPlanDayId == a.WorkPlanDayId).Day
                ?? planDays.FirstOrDefault(x => x.StudentId == a.StudentId && x.Day.WorkDate.Date == a.AttendanceDate.Date).Day));
        }

        // Seçilen dönem (yıl/ay) içinde onaylanmış izinli iş günü sayısı (Madde 2.1: aylık dökümde "İzinli gün sayısı")
        public static int CountApprovedLeaveDaysInPeriod(IEnumerable<LeaveRequest> leaves, int? year, int? month)
        {
            int total = 0;
            foreach (var l in leaves.Where(x => x.Status == "Onaylandi" && x.LeaveType != AbsenceReportLeaveType))
            {
                for (var d = l.StartDate.Date; d <= l.EndDate.Date; d = d.AddDays(1))
                {
                    if (year.HasValue && year.Value > 0 && d.Year != year.Value) continue;
                    if (month.HasValue && month.Value > 0 && d.Month != month.Value) continue;
                    if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday || CheckOfficialHoliday(d).IsHoliday) continue;
                    total++;
                }
            }
            return total;
        }

        // Hafta anahtarı (Pazartesi başlangıçlı)
        public static DateTime WeekStart(DateTime d)
        {
            int diff = (7 + (d.DayOfWeek - DayOfWeek.Monday)) % 7;
            return d.Date.AddDays(-diff);
        }

        // Parolaların açık metin yerine SHA-256 özetiyle saklanması (Madde 11)
        public static string ComputeSha256(string rawPassword)
        {
            if (string.IsNullOrEmpty(rawPassword)) return string.Empty;
            using var sha256 = SHA256.Create();
            byte[] bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(rawPassword.Trim()));
            var sb = new StringBuilder();
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("x2"));
            }
            return sb.ToString();
        }

        public static bool VerifyPassword(string enteredPassword, string storedHashOrPlain)
        {
            if (string.IsNullOrEmpty(enteredPassword) || string.IsNullOrEmpty(storedHashOrPlain))
                return false;

            string enteredTrimmed = enteredPassword.Trim();
            string sha256 = ComputeSha256(enteredTrimmed);

            if (string.Equals(storedHashOrPlain, sha256, StringComparison.OrdinalIgnoreCase))
                return true;

            // Eski (henüz özetlenmemiş) açık metin kayıtlar için geçiş desteği. Saklanan değer zaten bir SHA-256 özeti ise
            // özetin kendisinin parola olarak girilmesiyle giriş yapılamaz.
            bool storedLooksHashed = storedHashOrPlain.Length == 64 && storedHashOrPlain.All(Uri.IsHexDigit);
            return !storedLooksHashed && string.Equals(storedHashOrPlain, enteredTrimmed, StringComparison.Ordinal);
        }

        // 30 Saniyede Bir Yenilenen Dinamik Karekod Üretici (Madde 6) - gizli anahtarlı HMAC-SHA256
        public static string GetDynamicQrToken(long? customSlot = null)
        {
            long slot = customSlot ?? (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(QrSecret));
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"ISKUR_QR_SLOT_{slot}"));
            string hex = Convert.ToHexString(hash).Substring(0, 6).ToUpperInvariant();
            return $"ISK-{hex}";
        }

        public static int GetRemainingSecondsInSlot()
        {
            long nowSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return (int)(30 - (nowSec % 30));
        }

        public static bool VerifyDynamicQrToken(string? enteredToken)
        {
            if (string.IsNullOrWhiteSpace(enteredToken)) return false;
            string clean = enteredToken.Trim().ToUpperInvariant();
            long currentSlot = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;

            // Aktif 30 saniyelik pencereyi (ve ağ gecikmesi için sadece 1 önceki pencereyi) kabul et; eski kodları reddet
            string activeToken = GetDynamicQrToken(currentSlot);
            string prevToken = GetDynamicQrToken(currentSlot - 1);

            return clean == activeToken || clean == prevToken;
        }

        // Resmî Tatil Günleri Kontrolü (Madde 4.1 - Ulusal ve Dinî Bayramlar 2025-2027)
        private static readonly Dictionary<string, string> ReligiousHolidays = new()
        {
            ["2025-03-30"] = "Ramazan Bayramı 1. Gün",
            ["2025-03-31"] = "Ramazan Bayramı 2. Gün",
            ["2025-04-01"] = "Ramazan Bayramı 3. Gün",
            ["2025-06-06"] = "Kurban Bayramı 1. Gün",
            ["2025-06-07"] = "Kurban Bayramı 2. Gün",
            ["2025-06-08"] = "Kurban Bayramı 3. Gün",
            ["2025-06-09"] = "Kurban Bayramı 4. Gün",
            ["2026-03-20"] = "Ramazan Bayramı 1. Gün",
            ["2026-03-21"] = "Ramazan Bayramı 2. Gün",
            ["2026-03-22"] = "Ramazan Bayramı 3. Gün",
            ["2026-05-27"] = "Kurban Bayramı 1. Gün",
            ["2026-05-28"] = "Kurban Bayramı 2. Gün",
            ["2026-05-29"] = "Kurban Bayramı 3. Gün",
            ["2026-05-30"] = "Kurban Bayramı 4. Gün",
            ["2027-03-09"] = "Ramazan Bayramı 1. Gün",
            ["2027-03-10"] = "Ramazan Bayramı 2. Gün",
            ["2027-03-11"] = "Ramazan Bayramı 3. Gün",
            ["2027-05-16"] = "Kurban Bayramı 1. Gün",
            ["2027-05-17"] = "Kurban Bayramı 2. Gün",
            ["2027-05-18"] = "Kurban Bayramı 3. Gün",
            ["2027-05-19"] = "Kurban Bayramı 4. Gün"
        };

        public static (bool IsHoliday, string HolidayName) CheckOfficialHoliday(DateTime date)
        {
            int m = date.Month;
            int d = date.Day;

            if (m == 1 && d == 1) return (true, "Yılbaşı Tatili");
            if (m == 4 && d == 23) return (true, "23 Nisan Ulusal Egemenlik ve Çocuk Bayramı");
            if (m == 5 && d == 1) return (true, "1 Mayıs Emek ve Dayanışma Günü");
            if (m == 5 && d == 19) return (true, "19 Mayıs Atatürk'ü Anma, Gençlik ve Spor Bayramı");
            if (m == 7 && d == 15) return (true, "15 Temmuz Demokrasi ve Millî Birlik Günü");
            if (m == 8 && d == 30) return (true, "30 Ağustos Zafer Bayramı");
            if (m == 10 && d == 29) return (true, "29 Ekim Cumhuriyet Bayramı");

            string key = date.ToString("yyyy-MM-dd");
            if (ReligiousHolidays.TryGetValue(key, out string? relName))
                return (true, relName);

            return (false, string.Empty);
        }

        // İki tarih arasındaki hafta içi iş günü sayısını hesaplama (İzin süresi hesabı)
        public static int CalculateBusinessDays(DateTime start, DateTime end)
        {
            if (end.Date < start.Date) return 0;
            int days = 0;
            for (DateTime dt = start.Date; dt <= end.Date; dt = dt.AddDays(1))
            {
                if (dt.DayOfWeek != DayOfWeek.Saturday && dt.DayOfWeek != DayOfWeek.Sunday && !CheckOfficialHoliday(dt).IsHoliday)
                {
                    days++;
                }
            }
            // Yalnızca hafta sonu / resmî tatile denk gelen aralık 0 iş günü sayılır (izin hakkından düşülmez)
            return days;
        }
    }

    // 3. Tablo Karşılıkları (Varlıklar / Entities)
    [Table("Roles")]
    public class Role
    {
        [Key]
        public int RoleId { get; set; }
        public string RoleName { get; set; } = string.Empty;
    }

    [Table("Departments")]
    public class Department
    {
        [Key]
        public int DepartmentId { get; set; }
        public string DepartmentName { get; set; } = string.Empty;
    }

    [Table("Units")]
    public class Unit
    {
        [Key]
        public int UnitId { get; set; }
        public string UnitName { get; set; } = string.Empty;
    }

    [Table("Users")]
    public class User
    {
        [Key]
        public int UserId { get; set; }
        public int RoleId { get; set; }
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public int? DepartmentId { get; set; }          // Eski kurulumlardaki bölüm başkanı bilgisi; güncel kayıt DepartmentManagers tablosundadır
        public int FailedLoginCount { get; set; } = 0;  // Hatalı giriş sayacı (Madde 11)
        public DateTime? LockoutUntil { get; set; }     // Hesap kilit süresi (Madde 11)
        public DateTime? LastLoginAt { get; set; }

        [ForeignKey("RoleId")]
        public virtual Role? Role { get; set; }
    }

    [Table("Advisors")]
    public class Advisor
    {
        [Key]
        public int AdvisorId { get; set; }
        public int UserId { get; set; }
        public int DepartmentId { get; set; }
        public string? Title { get; set; }
        public string FullName { get; set; } = string.Empty;

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        [ForeignKey("DepartmentId")]
        public virtual Department? Department { get; set; }
    }

    // Bölüm başkanı ve başkan yardımcısı görevlendirmeleri; biten görevler silinmez, tarihçe olarak korunur
    [Table("DepartmentManagers")]
    public class DepartmentManager
    {
        [Key]
        public int DepartmentManagerId { get; set; }
        public int DepartmentId { get; set; }
        public int UserId { get; set; }
        public string ManagerRole { get; set; } = UserRoles.Chair;
        public DateTime StartDate { get; set; } = DateTime.Now;
        public DateTime? EndDate { get; set; }
        public bool IsActive { get; set; } = true;
        public int? AssignedByUserId { get; set; }

        [ForeignKey("DepartmentId")]
        public virtual Department? Department { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }

    [Table("Students")]
    public class Student
    {
        [Key]
        public int StudentId { get; set; }
        public int UserId { get; set; }
        public int DepartmentId { get; set; }
        public int? UnitId { get; set; }
        public string TcNo { get; set; } = string.Empty;
        public string StudentNumber { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string Iban { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public int RegistrationYear { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool IsActive { get; set; } = true;
        public int TotalLeaveEntitlement { get; set; } = 10;
        public int UsedLeaveDays { get; set; } = 0;

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        [ForeignKey("DepartmentId")]
        public virtual Department? Department { get; set; }

        [ForeignKey("UnitId")]
        public virtual Unit? Unit { get; set; }
    }

    [Table("AdvisorAssignments")]
    public class AdvisorAssignment
    {
        [Key]
        public int AssignmentId { get; set; }
        public int StudentId { get; set; }
        public int AdvisorId { get; set; }
        public DateTime AssignedDate { get; set; } = DateTime.Now;
        public bool IsActive { get; set; } = true;

        [ForeignKey("StudentId")]
        public virtual Student? Student { get; set; }

        [ForeignKey("AdvisorId")]
        public virtual Advisor? Advisor { get; set; }
    }

    [Table("WorkPlans")]
    public class WorkPlan
    {
        [Key]
        public int WorkPlanId { get; set; }
        public int StudentId { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public string Status { get; set; } = "Taslak";
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? UpdatedAt { get; set; }
        public int? ApprovedByUserId { get; set; }  // Planı onaylayan kullanıcı (Madde 4)
        public DateTime? ApprovedAt { get; set; }    // Onay tarihi (Madde 4)

        [ForeignKey("StudentId")]
        public virtual Student? Student { get; set; }
        public virtual ICollection<WorkPlanDay> Days { get; set; } = new List<WorkPlanDay>();
    }

    [Table("WorkPlanDays")]
    public class WorkPlanDay
    {
        [Key]
        public int WorkPlanDayId { get; set; }
        public int WorkPlanId { get; set; }
        public DateTime WorkDate { get; set; }
        public bool IsHalfDay { get; set; } = false;
        public string? HalfDaySlot { get; set; }
        public string? ReasonNote { get; set; }

        [ForeignKey("WorkPlanId")]
        public virtual WorkPlan? WorkPlan { get; set; }
    }

    [Table("LeaveRequests")]
    public class LeaveRequest
    {
        [Key]
        public int LeaveRequestId { get; set; }
        public int StudentId { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string LeaveType { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = "Bekliyor";
        public DateTime RequestedAt { get; set; } = DateTime.Now;
        public int? ApprovedByUserId { get; set; }
        public DateTime? ApprovalDate { get; set; }
        public decimal DurationDays { get; set; }   // İzin süresinin gün karşılığı (Madde 5)
        public decimal DurationHours { get; set; }  // İzin süresinin saat karşılığı (Madde 5)
        public string? DecisionNote { get; set; }

        [ForeignKey("StudentId")]
        public virtual Student? Student { get; set; }

        [ForeignKey("ApprovedByUserId")]
        public virtual User? ApprovedByUser { get; set; }
    }

    [Table("Attendances")]
    public class Attendance
    {
        [Key]
        public int AttendanceId { get; set; }
        public int StudentId { get; set; }
        public DateTime AttendanceDate { get; set; }
        public TimeSpan CheckInTime { get; set; }
        public string? VerificationMethod { get; set; } = "Karekod";
        public int? RecordedByUserId { get; set; }
        public int? WorkPlanDayId { get; set; }            // Planlanan çalışma günüyle ilişki (Madde 6)
        public bool IsCorrected { get; set; } = false;     // Yetkili düzeltmesi yapıldı mı (Madde 6)
        public string? CorrectionReason { get; set; }
        public int? CorrectedByUserId { get; set; }
        public DateTime? CorrectedAt { get; set; }
        public TimeSpan? OriginalCheckInTime { get; set; }

        [ForeignKey("StudentId")]
        public virtual Student? Student { get; set; }

        [ForeignKey("RecordedByUserId")]
        public virtual User? RecordedByUser { get; set; }
    }

    [Table("Tasks")]
    public class TaskItem
    {
        [Key]
        public int TaskId { get; set; }
        public int StudentId { get; set; }
        public int AdvisorId { get; set; }
        public string TaskDescription { get; set; } = string.Empty;
        public DateTime AssignedDate { get; set; } = DateTime.Now;
        public DateTime DueDate { get; set; }
        public bool IsCompleted { get; set; } = false;
        public string? AdvisorNote { get; set; }
        public DateTime? CompletedDate { get; set; }

        [ForeignKey("StudentId")]
        public virtual Student? Student { get; set; }

        [ForeignKey("AdvisorId")]
        public virtual Advisor? Advisor { get; set; }
    }

    [Table("AuditLogs")]
    public class AuditLog
    {
        [Key]
        public int LogId { get; set; }
        public int? UserId { get; set; }
        public string Action { get; set; } = string.Empty;
        public string? Details { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }

    [Table("SystemSettings")]
    public class SystemSetting
    {
        [Key]
        public string SettingKey { get; set; } = string.Empty;
        public string SettingValue { get; set; } = string.Empty;
        public string? Description { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
        public int? UpdatedByUserId { get; set; }
    }

    [Table("ExamPeriods")]
    public class ExamPeriod
    {
        [Key]
        public int ExamPeriodId { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
    }

    [Table("ProgramPeriods")]
    public class ProgramPeriod
    {
        [Key]
        public int ProgramPeriodId { get; set; }
        public int StudentId { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool IsActive { get; set; } = true;
        public string? EndReason { get; set; }
        public int? DecisionByUserId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    [Table("LeaveRequestHistory")]
    public class LeaveRequestHistory
    {
        [Key]
        public int HistoryId { get; set; }
        public int LeaveRequestId { get; set; }
        public string? OldStatus { get; set; }
        public string NewStatus { get; set; } = string.Empty;
        public decimal DaysEffect { get; set; }
        public string? Note { get; set; }
        public int? ChangedByUserId { get; set; }
        public DateTime ChangedAt { get; set; } = DateTime.Now;
    }
}
