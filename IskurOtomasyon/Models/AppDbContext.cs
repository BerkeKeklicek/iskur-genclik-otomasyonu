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
    }

    // 2. Güvenlik, 30 Saniyelik Dinamik Karekod (TOTP) ve Sistem Parametreleri Yardımcı Sınıfı
    public static class SystemRulesAndSecurity
    {
        // Yetkili kullanıcılarca kod değiştirmeden güncellenebilen parametrik izin ve saat sınırları (Madde 5.1)
        public static int ParametricLeaveEntitlement { get; set; } = 10;
        public static int LeaveWarningThreshold { get; set; } = 7;
        public static double FullDayHours { get; set; } = 7.5;
        public static double HalfDayHours { get; set; } = 3.75;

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

            return string.Equals(storedHashOrPlain, sha256, StringComparison.OrdinalIgnoreCase)
                || string.Equals(storedHashOrPlain, enteredTrimmed, StringComparison.Ordinal);
        }

        // 30 Saniyede Bir Yenilenen Dinamik Karekod Üretici (Madde 6)
        public static string GetDynamicQrToken(long? customSlot = null)
        {
            long slot = customSlot ?? (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
            string payload = $"ISKUR_TEKNOLOJI_QR_SECRET_2026_SLOT_{slot}";
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(payload));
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
            return Math.Max(days, 1);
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
}
