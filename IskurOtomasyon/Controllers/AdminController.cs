using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using IskurOtomasyon.Models;

namespace IskurOtomasyon.Controllers
{
    public class AdminController : Controller
    {
        private readonly AppDbContext _context;

        public AdminController(AppDbContext context)
        {
            _context = context;
        }

        private static readonly string[] AdminRoles = { "Dekanlik", "FakulteSekreterligi", UserRoles.Chair, UserRoles.DeputyChair, UserRoles.Advisor };
        private static bool IsAdminRole(string? role) => role != null && AdminRoles.Contains(role);
        private static bool IsDeanOrSec(string? role) => role == "Dekanlik" || role == "FakulteSekreterligi";

        // Bölüm başkanlığı / yardımcılığı görevi oturum açıkken sona erdirilirse o rol hemen düşer;
        // kullanıcı kalan rolüyle devam eder, başka rolü yoksa oturumu kapatılır.
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var userId = HttpContext.Session.GetInt32("UserId");
            if (UserRoles.IsDepartmentManager(role) && userId.HasValue)
            {
                var deptId = HttpContext.Session.GetInt32("DepartmentId");
                var roles = await UserRoles.GetForUserAsync(_context, userId.Value);
                if (!roles.Any(r => r.RoleName == role && r.DepartmentId == deptId))
                {
                    if (roles.Count == 0)
                    {
                        HttpContext.Session.Clear();
                    }
                    else
                    {
                        UserRoles.Activate(HttpContext.Session, roles[0]);
                        TempData["AdminError"] = $"{UserRoles.Label(role)} göreviniz sona erdiği için {roles[0].Label} rolüne geçirildiniz.";
                    }
                    context.Result = RedirectToAction("Login", "Account");
                    return;
                }
            }
            await next();
        }

        // Rol bazlı veri erişim sınırı (Madde 2 & 11): Dekanlık/Sekreterlik tüm öğrenciler, Bölüm Başkanı ve Yardımcısı kendi bölümü,
        // Danışman yalnızca kendisine aktif olarak atanmış öğrenciler. Kapsam belirlenemezse hiçbir kayıt döndürülmez.
        private async Task<IQueryable<Student>> ScopedStudentsAsync(string? role)
        {
            var q = _context.Students.AsQueryable();
            if (IsDeanOrSec(role)) return q;

            if (UserRoles.IsDepartmentManager(role))
            {
                var deptId = HttpContext.Session.GetInt32("DepartmentId");
                return deptId.HasValue ? q.Where(s => s.DepartmentId == deptId.Value) : q.Where(s => false);
            }

            if (role == "Danisman")
            {
                var advId = HttpContext.Session.GetInt32("AdvisorId");
                if (!advId.HasValue) return q.Where(s => false);
                var ids = await _context.AdvisorAssignments
                    .Where(a => a.AdvisorId == advId.Value && a.IsActive)
                    .Select(a => a.StudentId)
                    .ToListAsync();
                return q.Where(s => ids.Contains(s.StudentId));
            }

            return q.Where(s => false);
        }

        private async Task<bool> CanAccessStudentAsync(string? role, int studentId) =>
            await (await ScopedStudentsAsync(role)).AnyAsync(s => s.StudentId == studentId);

        private IActionResult Forbidden(string message)
        {
            TempData["AdminError"] = message;
            return RedirectToAction("Index");
        }

        private static string CsvCell(string? value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";

        // Excel uzun numaraları 9E+10 biçiminde göstermesin diye yalnızca rakamdan oluşan değer metin olarak yazılır
        private static string CsvNumberText(string? value) =>
            !string.IsNullOrEmpty(value) && value.All(char.IsDigit) ? CsvCell($"=\"{value}\"") : CsvCell(value);

        // 1. Yönetim Paneli Ana Ekranı (Rol Bazlı Yetki Sınırları, Çok Kriterli Filtreleme ve Tüm Modüller)
        [HttpGet]
        public async Task<IActionResult> Index(
            int? departmentId,
            int? advisorId,
            int? studentId,
            int? year,
            int? month,
            DateTime? startDateFilter,
            DateTime? endDateFilter,
            string? statusFilter,
            string? leaveRiskFilter,
            string? taskStatusFilter,
            int? reportType,
            string? search)
        {
            var role = HttpContext.Session.GetString("RoleName");
            if (!IsAdminRole(role))
            {
                return RedirectToAction("Login", "Account");
            }

            var currentUserId = HttpContext.Session.GetInt32("UserId");
            var sessionDepartmentId = HttpContext.Session.GetInt32("DepartmentId");

            // ROL BAZLI VERİ ERİŞİM SINIRLARI (Madde 2.1, 2.2, 2.3): Danışman yalnızca kendi öğrencileri,
            // Bölüm Başkanı yalnızca kendi bölümü, Dekanlık/Sekreterlik tüm fakülte
            var query = (await ScopedStudentsAsync(role))
                .Include(s => s.Department)
                .Include(s => s.Unit)
                .Include(s => s.User)
                .AsQueryable();

            if (UserRoles.IsDepartmentManager(role) && sessionDepartmentId.HasValue)
            {
                departmentId = sessionDepartmentId.Value;
            }

            // ÇOK KRİTERLİ SORGULAMA VE FİLTRELEME (Madde 10)
            // 1. Bölüm Filtresi
            if (departmentId.HasValue && departmentId.Value > 0)
            {
                query = query.Where(s => s.DepartmentId == departmentId.Value);
            }

            // 2. Danışman Filtresi
            if (advisorId.HasValue && advisorId.Value > 0)
            {
                var advStudentIds = await _context.AdvisorAssignments
                    .Where(a => a.AdvisorId == advisorId.Value && a.IsActive)
                    .Select(a => a.StudentId)
                    .ToListAsync();

                query = query.Where(s => advStudentIds.Contains(s.StudentId));
            }

            // 2b. Öğrenci Seçimi Filtresi (Madde 10)
            if (studentId.HasValue && studentId.Value > 0)
            {
                query = query.Where(s => s.StudentId == studentId.Value);
            }

            // 2c. Programa Başlama / Ayrılma Tarihi Filtresi (Madde 10)
            if (startDateFilter.HasValue)
            {
                query = query.Where(s => s.StartDate >= startDateFilter.Value.Date);
            }
            if (endDateFilter.HasValue)
            {
                query = query.Where(s => (s.EndDate ?? DateTime.Today) <= endDateFilter.Value.Date);
            }

            // 3. Yıl ve Ay Filtresi
            if ((year.HasValue && year.Value > 0) || (month.HasValue && month.Value > 0))
            {
                var wpQuery = _context.WorkPlans.AsQueryable();
                if (year.HasValue && year.Value > 0)
                    wpQuery = wpQuery.Where(wp => wp.Year == year.Value);
                if (month.HasValue && month.Value > 0)
                    wpQuery = wpQuery.Where(wp => wp.Month == month.Value);

                var planStudentIds = await wpQuery.Select(wp => wp.StudentId).Distinct().ToListAsync();
                query = query.Where(s => planStudentIds.Contains(s.StudentId));
            }

            // 4. Aktif / Pasif Program Durumu Filtresi (Madde 10)
            if (!string.IsNullOrWhiteSpace(statusFilter))
            {
                if (statusFilter == "Aktif")
                    query = query.Where(s => s.IsActive);
                else if (statusFilter == "Pasif")
                    query = query.Where(s => !s.IsActive);
            }

            // 5. İzin Hakkı ve Devamsızlık Sınırı Filtresi (Madde 5.1 & 10)
            if (!string.IsNullOrWhiteSpace(leaveRiskFilter))
            {
                int warnThreshold = SystemRulesAndSecurity.LeaveWarningThreshold;
                if (leaveRiskFilter == "SiniraYaklasan")
                    query = query.Where(s => s.UsedLeaveDays >= warnThreshold);
                else if (leaveRiskFilter == "SiniriAsan")
                    query = query.Where(s => s.UsedLeaveDays >= s.TotalLeaveEntitlement);
            }

            // 6. Görev Tamamlama Durumu Filtresi (Madde 10)
            if (!string.IsNullOrWhiteSpace(taskStatusFilter))
            {
                if (taskStatusFilter == "TamamlanmamisGorev")
                {
                    var incompleteTaskStudents = await _context.Tasks
                        .Where(t => !t.IsCompleted)
                        .Select(t => t.StudentId)
                        .Distinct()
                        .ToListAsync();
                    query = query.Where(s => incompleteTaskStudents.Contains(s.StudentId));
                }
                else if (taskStatusFilter == "TamamlanmisGorev")
                {
                    var completedTaskStudents = await _context.Tasks
                        .Where(t => t.IsCompleted)
                        .Select(t => t.StudentId)
                        .Distinct()
                        .ToListAsync();
                    query = query.Where(s => completedTaskStudents.Contains(s.StudentId));
                }
            }

            // 7. Arama (Ad, Soyad, Öğrenci No, T.C. Kimlik No)
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(s =>
                    s.FirstName.Contains(term) ||
                    s.LastName.Contains(term) ||
                    s.StudentNumber.Contains(term) ||
                    s.TcNo.Contains(term));
            }

            var students = await query
                .OrderByDescending(s => s.IsActive)
                .ThenBy(s => s.DepartmentId)
                .ThenBy(s => s.FirstName)
                .ToListAsync();

            var visibleStudentIds = students.Select(s => s.StudentId).ToList();

            // Aktif ve geçmiş danışman atamaları (Madde 9: Geçmiş danışmanlık kayıtlarının korunması)
            var activeAssignments = await _context.AdvisorAssignments
                .Include(a => a.Advisor)
                .Where(a => a.IsActive)
                .ToListAsync();

            var allAssignmentHistory = await _context.AdvisorAssignments
                .Include(a => a.Advisor)
                .Include(a => a.Student)
                .Where(a => visibleStudentIds.Contains(a.StudentId))
                .OrderByDescending(a => a.AssignedDate)
                .ToListAsync();

            // Çalışma planları (yalnızca yetki kapsamındaki öğrenciler)
            var workPlans = await _context.WorkPlans
                .Include(wp => wp.Days)
                .Where(wp => visibleStudentIds.Contains(wp.StudentId))
                .OrderByDescending(wp => wp.Year)
                .ThenByDescending(wp => wp.Month)
                .ToListAsync();

            // Karekod devam kayıtları (Madde 6)
            var attendances = await _context.Attendances
                .Include(a => a.Student)
                .Include(a => a.RecordedByUser)
                .Where(a => visibleStudentIds.Contains(a.StudentId))
                .OrderByDescending(a => a.AttendanceDate)
                .ThenByDescending(a => a.CheckInTime)
                .ToListAsync();

            // İzin talepleri (Madde 5)
            var leaveRequests = await _context.LeaveRequests
                .Include(l => l.Student)
                .Include(l => l.ApprovedByUser)
                .Where(l => visibleStudentIds.Contains(l.StudentId) && l.LeaveType != "Devamsızlık Bildirimi")
                .OrderBy(l => l.Status == "Bekliyor" ? 0 : 1)
                .ThenByDescending(l => l.RequestedAt)
                .ToListAsync();

            // Danışmanlardan gelen devamsızlık bildirimleri (Madde 2.2, 2.3 & 8)
            var absenceReports = await _context.LeaveRequests
                .Include(l => l.Student)
                .Include(l => l.ApprovedByUser)
                .Where(l => visibleStudentIds.Contains(l.StudentId) && l.LeaveType == "Devamsızlık Bildirimi")
                .OrderByDescending(l => l.RequestedAt)
                .ToListAsync();

            // Görevler ve danışman değerlendirmeleri (Madde 8)
            var tasks = await _context.Tasks
                .Include(t => t.Student)
                .Include(t => t.Advisor)
                .Where(t => visibleStudentIds.Contains(t.StudentId))
                .OrderBy(t => t.IsCompleted)
                .ThenByDescending(t => t.AssignedDate)
                .ToListAsync();

            // Son denetim kayıtları (AuditLog): kişisel veri içerdiğinden tüm kayıtlar yalnızca Dekanlık/Sekreterliğe,
            // diğer rollere yalnızca kendi işlemleri gösterilir (Madde 11)
            var logsQuery = _context.AuditLogs.Include(l => l.User).AsQueryable();
            if (!IsDeanOrSec(role))
                logsQuery = logsQuery.Where(l => l.UserId == currentUserId);
            var recentLogs = await logsQuery
                .OrderByDescending(l => l.CreatedAt)
                .Take(12)
                .ToListAsync();

            ViewBag.Departments = await _context.Departments.OrderBy(d => d.DepartmentName).ToListAsync();
            ViewBag.Units = await _context.Units.OrderBy(u => u.UnitName).ToListAsync();
            var advisorsQuery = _context.Advisors.Include(a => a.Department).AsQueryable();
            if (UserRoles.IsDepartmentManager(role) && sessionDepartmentId.HasValue)
                advisorsQuery = advisorsQuery.Where(a => a.DepartmentId == sessionDepartmentId.Value);
            ViewBag.Advisors = await advisorsQuery.OrderBy(a => a.FullName).ToListAsync();
            ViewBag.Assignments = activeAssignments;
            ViewBag.AllAssignmentHistory = allAssignmentHistory;
            ViewBag.WorkPlans = workPlans;
            ViewBag.Attendances = attendances;
            ViewBag.LeaveRequests = leaveRequests;
            ViewBag.AbsenceReports = absenceReports;
            ViewBag.Tasks = tasks;
            ViewBag.RecentLogs = recentLogs;

            ViewBag.SelectedDepartmentId = departmentId;
            ViewBag.SelectedAdvisorId = advisorId;
            ViewBag.SelectedStudentId = studentId;
            ViewBag.SelectedYear = year;
            ViewBag.SelectedMonth = month;
            ViewBag.SelectedStartDateFilter = startDateFilter?.ToString("yyyy-MM-dd");
            ViewBag.SelectedEndDateFilter = endDateFilter?.ToString("yyyy-MM-dd");
            ViewBag.SelectedStatusFilter = statusFilter;
            ViewBag.SelectedLeaveRiskFilter = leaveRiskFilter;
            ViewBag.SelectedTaskStatusFilter = taskStatusFilter;
            ViewBag.SelectedReportType = reportType ?? 1;
            ViewBag.Search = search;

            ViewBag.RoleName = role;
            ViewBag.UserRoles = await UserRoles.GetForUserAsync(_context, currentUserId ?? 0);

            // Bölüm başkanı ve yardımcıları: bölüm yöneticileri yalnızca kendi bölümünün kayıtlarını görür
            if (role != UserRoles.Advisor)
            {
                var managersQuery = _context.DepartmentManagers.Include(m => m.User).Include(m => m.Department).AsQueryable();
                if (!IsDeanOrSec(role))
                    managersQuery = managersQuery.Where(m => m.DepartmentId == sessionDepartmentId);
                ViewBag.DepartmentManagers = await managersQuery
                    .OrderByDescending(m => m.IsActive).ThenByDescending(m => m.StartDate).ToListAsync();
            }
            ViewBag.Email = HttpContext.Session.GetString("Email");
            ViewBag.SessionDepartmentId = sessionDepartmentId;
            ViewBag.ActiveQrToken = SystemRulesAndSecurity.GetDynamicQrToken();
            ViewBag.QrRemainingSeconds = SystemRulesAndSecurity.GetRemainingSecondsInSlot();
            ViewBag.ParametricLeaveQuota = SystemRulesAndSecurity.ParametricLeaveEntitlement;
            ViewBag.LeaveWarningThreshold = SystemRulesAndSecurity.LeaveWarningThreshold;
            ViewBag.AbsenceReviewThreshold = SystemRulesAndSecurity.AbsenceReviewThreshold;

            return View(students);
        }

        // 2. Öğrenci Çalışma Planını Onaylama (POST)
        [HttpPost]
        public async Task<IActionResult> ApprovePlan(int workPlanId)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var userId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");

            var plan = await _context.WorkPlans
                .Include(wp => wp.Student)
                .FirstOrDefaultAsync(wp => wp.WorkPlanId == workPlanId);

            if (plan != null && !await CanAccessStudentAsync(role, plan.StudentId))
                return Forbidden("Bu öğrencinin çalışma planını onaylama yetkiniz bulunmuyor.");

            if (plan != null && plan.Status != "Onaylandi")
            {
                // Onaylayan kullanıcı ve onay tarihi saklanır (Madde 4)
                plan.Status = "Onaylandi";
                plan.ApprovedByUserId = userId;
                plan.ApprovedAt = DateTime.Now;

                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "Çalışma Planı Onaylama",
                    Details = $"{plan.Student?.FirstName} {plan.Student?.LastName} ait {plan.Year}/{plan.Month}. ay çalışma planı ({UserRoles.ShortLabel(role)} tarafından) onaylandı.",
                    CreatedAt = DateTime.Now
                });

                await _context.SaveChangesAsync();
                TempData["AdminSuccess"] = $"{plan.Student?.FirstName} {plan.Student?.LastName} isimli öğrencinin {plan.Year}/{plan.Month} çalışma planı başarıyla onaylandı.";
            }

            return RedirectToAction("Index");
        }

        // 3. Yeni Öğrenci Kaydı ve İlk Atama Ekleme (Dekanlık / Sekreterlik / Bölüm Bşk.)
        [HttpPost]
        public async Task<IActionResult> CreateStudent(
            string firstName,
            string lastName,
            string studentNumber,
            string tcNo,
            string email,
            string phoneNumber,
            string iban,
            int departmentId,
            int? unitId,
            int? advisorId)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");
            if (!IsDeanOrSec(role) && !UserRoles.IsDepartmentManager(role))
                return Forbidden("Öğrenci kaydı oluşturma yetkisi Dekanlık, Fakülte Sekreterliği ve Bölüm Başkanlığına aittir.");

            // Bölüm başkanı yalnızca kendi bölümüne öğrenci ekleyebilir; birim ataması Dekanlık yetkisindedir (Madde 2.1 & 2.2)
            if (UserRoles.IsDepartmentManager(role))
            {
                departmentId = HttpContext.Session.GetInt32("DepartmentId") ?? 0;
                unitId = null;
            }

            email = (email ?? "").Trim();
            tcNo = (tcNo ?? "").Replace(" ", "").Trim();
            studentNumber = (studentNumber ?? "").Trim();
            phoneNumber = (phoneNumber ?? "").Trim();
            iban = (iban ?? "").Trim();
            if (advisorId.HasValue && advisorId.Value <= 0) advisorId = null;
            if (unitId.HasValue && unitId.Value <= 0) unitId = null;

            // Sunucu tarafı veri doğrulama (Madde 3, 9 & 11)
            if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
                return Forbidden("Ad ve soyad alanları zorunludur.");
            if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
                return Forbidden("Geçerli bir e-posta adresi giriniz.");
            if (!SystemRulesAndSecurity.IsValidTcNo(tcNo))
                return Forbidden("T.C. Kimlik Numarası 11 haneli olmalı, yalnızca rakam içermeli ve 0 ile başlamamalıdır.");
            if (studentNumber.Length < 5 || !studentNumber.All(char.IsDigit))
                return Forbidden("Öğrenci numarası yalnızca rakamlardan oluşmalıdır.");
            if (!SystemRulesAndSecurity.IsValidPhone(phoneNumber))
                return Forbidden("Telefon numarası 05XX XXX XX XX biçiminde 11 haneli olmalıdır.");
            if (!SystemRulesAndSecurity.IsValidIban(iban))
                return Forbidden("IBAN, TR ile başlayan 26 karakterlik (TR + 24 rakam) bir numara olmalıdır.");
            if (!await _context.Departments.AnyAsync(d => d.DepartmentId == departmentId))
                return Forbidden("Lütfen geçerli bir bölüm seçiniz.");
            if (unitId.HasValue && !await _context.Units.AnyAsync(u => u.UnitId == unitId.Value))
                return Forbidden("Seçilen görev birimi bulunamadı.");
            if (advisorId.HasValue)
            {
                var adv = await _context.Advisors.FindAsync(advisorId.Value);
                if (adv == null)
                    return Forbidden("Seçilen danışman bulunamadı.");
                if (UserRoles.IsDepartmentManager(role) && adv.DepartmentId != departmentId)
                    return Forbidden("Bölüm başkanı yalnızca kendi bölümündeki danışmanları atayabilir.");
            }

            if (await _context.Users.AnyAsync(u => u.Email == email))
            {
                TempData["AdminError"] = "Bu e-posta adresiyle kayıtlı bir kullanıcı zaten mevcut!";
                return RedirectToAction("Index");
            }

            if (await _context.Students.AnyAsync(s => s.TcNo == tcNo))
            {
                TempData["AdminError"] = "Bu T.C. Kimlik Numarası ile kayıtlı bir öğrenci zaten mevcut!";
                return RedirectToAction("Index");
            }

            if (await _context.Students.AnyAsync(s => s.StudentNumber == studentNumber))
            {
                TempData["AdminError"] = "Bu Öğrenci Numarası ile kayıtlı bir öğrenci zaten mevcut!";
                return RedirectToAction("Index");
            }

            var ogrenciRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == "Ogrenci");
            if (ogrenciRole == null)
            {
                TempData["AdminError"] = "Öğrenci rolü veritabanında bulunamadı!";
                return RedirectToAction("Index");
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var newUser = new User
                {
                    RoleId = ogrenciRole.RoleId,
                    Email = email,
                    PasswordHash = SystemRulesAndSecurity.ComputeSha256("123456"),
                    IsActive = true,
                    CreatedAt = DateTime.Now
                };
                _context.Users.Add(newUser);
                await _context.SaveChangesAsync();

                var newStudent = new Student
                {
                    UserId = newUser.UserId,
                    DepartmentId = departmentId,
                    UnitId = unitId,
                    TcNo = tcNo,
                    StudentNumber = studentNumber,
                    FirstName = (firstName ?? "").Trim(),
                    LastName = (lastName ?? "").Trim(),
                    Iban = iban,
                    PhoneNumber = phoneNumber,
                    RegistrationYear = DateTime.Now.Year,
                    StartDate = DateTime.Now.Date,
                    IsActive = true,
                    TotalLeaveEntitlement = SystemRulesAndSecurity.ParametricLeaveEntitlement,
                    UsedLeaveDays = 0
                };
                _context.Students.Add(newStudent);
                await _context.SaveChangesAsync();

                if (advisorId.HasValue && advisorId.Value > 0)
                {
                    _context.AdvisorAssignments.Add(new AdvisorAssignment
                    {
                        StudentId = newStudent.StudentId,
                        AdvisorId = advisorId.Value,
                        AssignedDate = DateTime.Now,
                        IsActive = true
                    });
                }

                // Programa katılım dönemi kaydı (Madde 3 & 9)
                _context.ProgramPeriods.Add(new ProgramPeriod
                {
                    StudentId = newStudent.StudentId,
                    StartDate = newStudent.StartDate,
                    IsActive = true,
                    DecisionByUserId = currentUserId,
                    CreatedAt = DateTime.Now
                });

                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = currentUserId,
                    Action = "Yeni Öğrenci Ekleme",
                    Details = $"{newStudent.FirstName} {newStudent.LastName} ({newStudent.StudentNumber}) sisteme eklendi.",
                    CreatedAt = DateTime.Now
                });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["AdminSuccess"] = $"{newStudent.FirstName} {newStudent.LastName} isimli öğrenci başarıyla eklendi (Varsayılan Şifre: 123456).";
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                TempData["AdminError"] = "Öğrenci kaydedilirken bir hata oluştu: " + (ex.InnerException?.Message ?? ex.Message);
            }

            return RedirectToAction("Index");
        }

        // 4. Öğrenci Birim (Dekanlık) ve Danışman (Bölüm Başkanlığı) Atamasını Güncelleme (Tarihçe Korumalı - Madde 2.1, 2.2, 9)
        [HttpPost]
        public async Task<IActionResult> UpdateStudentAssignment(int studentId, int departmentId, int? unitId, int? advisorId)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");
            if (!IsDeanOrSec(role) && !UserRoles.IsDepartmentManager(role))
                return Forbidden("Birim ve danışman atama yetkisi Dekanlık/Fakülte Sekreterliği ve Bölüm Başkanlığına aittir (Madde 2.1 & 2.2).");

            var student = await _context.Students.FindAsync(studentId);
            if (student == null)
            {
                TempData["AdminError"] = "Öğrenci bulunamadı.";
                return RedirectToAction("Index");
            }
            if (!await CanAccessStudentAsync(role, studentId))
                return Forbidden("Bu öğrencinin atamasını değiştirme yetkiniz bulunmuyor.");

            if (advisorId.HasValue && advisorId.Value <= 0) advisorId = null;
            if (advisorId.HasValue)
            {
                var adv = await _context.Advisors.FindAsync(advisorId.Value);
                if (adv == null)
                    return Forbidden("Seçilen danışman bulunamadı.");
                if (UserRoles.IsDepartmentManager(role) && adv.DepartmentId != student.DepartmentId)
                    return Forbidden("Bölüm başkanı yalnızca kendi bölümündeki danışmanları atayabilir.");
            }

            // Dekanlık ve Fakülte Sekreterliği Bölüm ve Görev Birimi atamasını değiştirebilir (Madde 2.1 & 3)
            if (IsDeanOrSec(role))
            {
                if (!await _context.Departments.AnyAsync(d => d.DepartmentId == departmentId))
                    return Forbidden("Lütfen geçerli bir bölüm seçiniz.");
                if (unitId.HasValue && unitId.Value > 0 && !await _context.Units.AnyAsync(u => u.UnitId == unitId.Value))
                    return Forbidden("Seçilen görev birimi bulunamadı.");
                student.DepartmentId = departmentId;
                student.UnitId = unitId > 0 ? unitId : null;
            }

            // Danışman değiştiğinde geçmiş danışmanlık kayıtları silinmez; eski kayıt IsActive=false yapılır (Madde 9)
            var activeAssignments = await _context.AdvisorAssignments
                .Where(a => a.StudentId == studentId && a.IsActive)
                .ToListAsync();

            int? currentAdvisorId = activeAssignments.FirstOrDefault()?.AdvisorId;
            if (currentAdvisorId != advisorId)
            {
                foreach (var item in activeAssignments)
                {
                    item.IsActive = false;
                }

                if (advisorId.HasValue && advisorId.Value > 0)
                {
                    _context.AdvisorAssignments.Add(new AdvisorAssignment
                    {
                        StudentId = studentId,
                        AdvisorId = advisorId.Value,
                        AssignedDate = DateTime.Now,
                        IsActive = true
                    });
                }
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Birim / Danışman Atama Güncelleme",
                Details = $"{student.FirstName} {student.LastName} ({student.StudentNumber}) için atama bilgileri ({UserRoles.ShortLabel(role)}) güncellendi (Geçmiş danışmanlık tarihçesi korundu).",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = $"{student.FirstName} {student.LastName} için birim ve danışman ataması başarıyla güncellendi.";
            return RedirectToAction("Index");
        }

        // 5. İşten / Programdan İlişik Kesme ve Yeniden Aktifleştirme Süreci (Madde 2.1, 5.1 & 9)
        [HttpPost]
        public async Task<IActionResult> TerminateOrReactivateStudent(int studentId, string decisionReason, bool setActive)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (role != "Dekanlik" && role != "FakulteSekreterligi")
            {
                TempData["AdminError"] = "İlişik kesme ve program durumu değiştirme yetkisi yalnızca Dekanlık ve Fakülte Sekreterliğine aittir (Madde 2.1).";
                return RedirectToAction("Index");
            }

            var student = await _context.Students.FindAsync(studentId);
            if (student == null)
            {
                TempData["AdminError"] = "Öğrenci bulunamadı.";
                return RedirectToAction("Index");
            }

            decisionReason = (decisionReason ?? "").Trim();
            if (string.IsNullOrWhiteSpace(decisionReason))
                return Forbidden("Karar gerekçesi girilmesi zorunludur.");
            if (student.IsActive == setActive)
                return Forbidden(setActive ? "Öğrenci zaten aktif durumda." : "Öğrencinin ilişiği zaten kesilmiş.");

            // Madde 9: Öğrencinin programdan ayrılması durumunda geçmiş kayıtları silinmez; durumu güncellenir.
            // Her katılım dönemi ProgramPeriods tablosunda ayrı kayıt olarak saklanır (Madde 3).
            var openPeriods = await _context.ProgramPeriods.Where(p => p.StudentId == studentId && p.IsActive).ToListAsync();
            if (setActive)
            {
                foreach (var p in openPeriods) { p.IsActive = false; p.EndDate ??= DateTime.Today; }
                student.StartDate = DateTime.Today;
                _context.ProgramPeriods.Add(new ProgramPeriod
                {
                    StudentId = studentId,
                    StartDate = DateTime.Today,
                    IsActive = true,
                    DecisionByUserId = currentUserId,
                    CreatedAt = DateTime.Now
                });
            }
            else
            {
                if (!openPeriods.Any())
                {
                    openPeriods.Add(new ProgramPeriod { StudentId = studentId, StartDate = student.StartDate, CreatedAt = DateTime.Now });
                    _context.ProgramPeriods.Add(openPeriods[0]);
                }
                foreach (var p in openPeriods)
                {
                    p.IsActive = false;
                    p.EndDate = DateTime.Today;
                    p.EndReason = decisionReason.Length > 500 ? decisionReason.Substring(0, 500) : decisionReason;
                    p.DecisionByUserId = currentUserId;
                }
            }

            student.IsActive = setActive;
            student.EndDate = setActive ? null : DateTime.Today;

            string actionTitle = setActive ? "Programa Yeniden Aktifleştirme" : "Programdan İlişik Kesme Kararı";
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = actionTitle,
                Details = $"{student.FirstName} {student.LastName} ({student.StudentNumber}) durumu '{(setActive ? "Aktif" : "Pasif / İlişik Kesildi")}' olarak güncellendi. Karar Gerekçesi: {decisionReason}",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = setActive
                ? $"{student.FirstName} {student.LastName} yeniden aktif öğrenci statüsüne alındı."
                : $"{student.FirstName} {student.LastName} için programdan ilişik kesme kararı kaydedildi (Geçmiş çalışma ve devam kayıtları arşivde korundu).";

            return RedirectToAction("Index");
        }

        // 6. İzin Talebi Onaylama / Reddetme ve Otomatik İzin Hakkı Düşümü (Madde 2.1, 5 & 5.1)
        [HttpPost]
        public async Task<IActionResult> EvaluateLeaveRequest(int leaveRequestId, string decision)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");

            if (role != "Dekanlik" && role != "FakulteSekreterligi")
            {
                TempData["AdminError"] = "İzin taleplerini onaylama/reddetme işlemi Dekanlık ve Fakülte Sekreterliği yetkisindedir (Madde 2.1 & 5).";
                return RedirectToAction("Index");
            }

            var lr = await _context.LeaveRequests
                .Include(l => l.Student)
                .FirstOrDefaultAsync(l => l.LeaveRequestId == leaveRequestId);

            if (lr == null || lr.Student == null || lr.LeaveType == SystemRulesAndSecurity.AbsenceReportLeaveType)
            {
                TempData["AdminError"] = "İzin talebi bulunamadı.";
                return RedirectToAction("Index");
            }

            string prevStatus = lr.Status;
            string newStatus = decision == "Onayla" ? "Onaylandi" : "Reddedildi";
            if (prevStatus == newStatus)
                return Forbidden($"Bu izin talebi zaten '{prevStatus}' durumunda.");

            int businessDays = SystemRulesAndSecurity.CalculateBusinessDays(lr.StartDate, lr.EndDate);
            // Sağlık raporu istisnası: SystemSettings -> HealthReportCountsTowardQuota = 0 ise izin hakkından düşülmez (Madde 5.1)
            bool countsTowardQuota = SystemRulesAndSecurity.CountsTowardQuota(lr.LeaveType);
            int daysEffect = 0;

            lr.Status = newStatus;
            lr.ApprovedByUserId = currentUserId;
            lr.ApprovalDate = DateTime.Now;

            if (newStatus == "Onaylandi" && countsTowardQuota)
            {
                lr.Student.UsedLeaveDays += businessDays;
                daysEffect = businessDays;
            }
            else if (newStatus == "Reddedildi" && prevStatus == "Onaylandi" && countsTowardQuota)
            {
                lr.Student.UsedLeaveDays = Math.Max(0, lr.Student.UsedLeaveDays - businessDays);
                daysEffect = -businessDays;
            }

            // İzin hareketleri / onay geçmişi korunur (Madde 5 & 9)
            _context.LeaveRequestHistories.Add(new LeaveRequestHistory
            {
                LeaveRequestId = lr.LeaveRequestId,
                OldStatus = prevStatus,
                NewStatus = newStatus,
                DaysEffect = daysEffect,
                Note = countsTowardQuota ? null : "Sağlık raporu - izin hakkından düşülmedi",
                ChangedByUserId = currentUserId,
                ChangedAt = DateTime.Now
            });

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = $"İzin Talebi {(decision == "Onayla" ? "Onaylama" : "Reddetme")}",
                Details = $"{lr.Student.FirstName} {lr.Student.LastName} ({lr.StartDate:dd.MM.yyyy}-{lr.EndDate:dd.MM.yyyy}, {businessDays} iş günü) izin talebi '{lr.Status}' olarak güncellendi. Güncel kullanılan izin: {lr.Student.UsedLeaveDays}/{lr.Student.TotalLeaveEntitlement} gün.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            string quotaNote = !countsTowardQuota
                ? " (Sağlık raporu: izin hakkından düşülmedi.)"
                : lr.Student.UsedLeaveDays > lr.Student.TotalLeaveEntitlement
                    ? $" UYARI: Öğrencinin izin hakkı aşıldı ({lr.Student.UsedLeaveDays}/{lr.Student.TotalLeaveEntitlement} gün) - ilişik kesme değerlendirmesi gerekebilir."
                    : "";
            TempData["AdminSuccess"] = $"{lr.Student.FirstName} {lr.Student.LastName} ait {businessDays} iş günü izin talebi '{lr.Status}' olarak işlendi.{quotaNote}";
            return RedirectToAction("Index");
        }

        // 7. Danışman -> Bölüm Başkanı -> Dekanlık Devamsızlık Bildirimi Süreci (Madde 2.2, 2.3 & 8)
        [HttpPost]
        public async Task<IActionResult> CreateAbsenceReport(int studentId, DateTime absenceDate, string description)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId);
            if (student == null) return RedirectToAction("Index");
            if (!await CanAccessStudentAsync(role, studentId))
                return Forbidden("Bu öğrenci için devamsızlık bildirimi oluşturma yetkiniz bulunmuyor.");
            if (string.IsNullOrWhiteSpace(description))
                return Forbidden("Devamsızlık açıklaması zorunludur.");
            if (absenceDate.Date > DateTime.Today)
                return Forbidden("İleri tarihli devamsızlık bildirimi oluşturulamaz.");

            var report = new LeaveRequest
            {
                StudentId = studentId,
                StartDate = absenceDate.Date,
                EndDate = absenceDate.Date,
                LeaveType = SystemRulesAndSecurity.AbsenceReportLeaveType,
                Reason = $"[{UserRoles.ShortLabel(role)} Bildirimi]: {description.Trim()}",
                Status = role == "Danisman" ? "BolumBaskaninda" : "DekanligaSevk",
                RequestedAt = DateTime.Now,
                ApprovedByUserId = currentUserId
            };

            _context.LeaveRequests.Add(report);
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Devamsızlık Bildirimi Oluşturma",
                Details = $"{student.FirstName} {student.LastName} için {absenceDate:dd.MM.yyyy} tarihli devamsızlık bildirimi oluşturuldu ve üst birime iletildi.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = $"{student.FirstName} {student.LastName} için {absenceDate:dd.MM.yyyy} tarihli devamsızlık bildirimi kaydedildi.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> ForwardAbsenceToDean(int leaveRequestId, string? chairNote)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");
            if (!UserRoles.IsDepartmentManager(role) && !IsDeanOrSec(role))
                return Forbidden("Devamsızlık bildirimini Dekanlığa sevk etme yetkisi Bölüm Başkanlığına aittir (Madde 2.2).");

            var report = await _context.LeaveRequests
                .Include(l => l.Student)
                .FirstOrDefaultAsync(l => l.LeaveRequestId == leaveRequestId
                                          && l.LeaveType == SystemRulesAndSecurity.AbsenceReportLeaveType
                                          && l.Status == "BolumBaskaninda");

            if (report != null && !await CanAccessStudentAsync(role, report.StudentId))
                return Forbidden("Bu bildirimi sevk etme yetkiniz bulunmuyor.");

            if (report != null)
            {
                report.Status = "DekanligaSevk";
                report.ApprovalDate = DateTime.Now;
                if (!string.IsNullOrWhiteSpace(chairNote))
                {
                    report.Reason += $" | [{UserRoles.Label(role)} İnceleme Notu: {chairNote.Trim()}]";
                }

                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = currentUserId,
                    Action = "Devamsızlık Bildirimi Dekanlığa Sevk",
                    Details = $"{report.Student?.FirstName} {report.Student?.LastName} ({report.StartDate:dd.MM.yyyy}) devamsızlık bildirimi Bölüm Başkanlığınca incelenerek Dekanlığa sevk edildi.",
                    CreatedAt = DateTime.Now
                });

                await _context.SaveChangesAsync();
                TempData["AdminSuccess"] = "Devamsızlık bildirimi incelenerek Dekanlık ve Fakülte Sekreterliği ekranına sevk edildi.";
            }

            return RedirectToAction("Index");
        }

        // 8. Görev Atama ve Danışman Değerlendirme Modülü (Madde 2.3 & 8)
        [HttpPost]
        public async Task<IActionResult> SaveTaskAndEvaluation(
            int? taskId,
            int studentId,
            string taskDescription,
            DateTime dueDate,
            string? advisorNote,
            bool isCompleted)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            var sessionAdvisorId = HttpContext.Session.GetInt32("AdvisorId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");

            TaskItem? existingTask = null;
            if (taskId.HasValue && taskId.Value > 0)
            {
                existingTask = await _context.Tasks.FindAsync(taskId.Value);
                if (existingTask == null) return Forbidden("Görev bulunamadı.");
                studentId = existingTask.StudentId; // Güncellemede görev başka öğrenciye taşınamaz
            }

            var student = await _context.Students.FindAsync(studentId);
            if (student == null) return RedirectToAction("Index");
            if (!await CanAccessStudentAsync(role, studentId))
                return Forbidden("Bu öğrenci için görev atama / değerlendirme yetkiniz bulunmuyor.");

            if (existingTask != null)
            {
                // Mevcut görevi ve değerlendirmeyi güncelle (Önceki değerlendirmeler tarih bilgisiyle korunur - Madde 8)
                {
                    bool statusChanged = existingTask.IsCompleted != isCompleted;
                    if (isCompleted && !existingTask.IsCompleted)
                        existingTask.CompletedDate = DateTime.Today;
                    else if (!isCompleted)
                        existingTask.CompletedDate = null;
                    existingTask.IsCompleted = isCompleted;

                    // Durum değişikliği de tarihçeye işlenir (Madde 8: önceki değerlendirmeler ve değişiklikler korunmalı)
                    if (statusChanged)
                    {
                        string statusText = isCompleted ? "Durum: Tamamlandı olarak işaretlendi." : "Durum: Tamamlanmadı olarak işaretlendi.";
                        advisorNote = string.IsNullOrWhiteSpace(advisorNote) ? statusText : $"{advisorNote.Trim()} ({statusText})";
                    }

                    if (!string.IsNullOrWhiteSpace(advisorNote))
                    {
                        string datedNote = $"[{DateTime.Now:dd.MM.yyyy HH:mm}]: {advisorNote.Trim()}";
                        existingTask.AdvisorNote = string.IsNullOrWhiteSpace(existingTask.AdvisorNote)
                            ? datedNote
                            : $"{existingTask.AdvisorNote} | {datedNote}";
                    }
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(taskDescription))
                    return Forbidden("Görev açıklaması zorunludur.");

                // Görev, işlemi yapan danışmana; danışman dışı roller için öğrencinin aktif danışmanına bağlanır
                var activeAdv = await _context.AdvisorAssignments
                    .FirstOrDefaultAsync(a => a.StudentId == studentId && a.IsActive);
                int? resolvedAdvisorId = role == "Danisman" ? sessionAdvisorId : activeAdv?.AdvisorId;
                if (!resolvedAdvisorId.HasValue)
                    return Forbidden("Öğrencinin aktif bir danışmanı bulunmadığı için görev atanamadı. Önce danışman ataması yapınız.");

                // Yeni görev tanımla
                var newTask = new TaskItem
                {
                    StudentId = studentId,
                    AdvisorId = resolvedAdvisorId.Value,
                    TaskDescription = taskDescription.Trim(),
                    AssignedDate = DateTime.Today,
                    DueDate = dueDate.Date,
                    IsCompleted = isCompleted,
                    CompletedDate = isCompleted ? DateTime.Today : null,
                    AdvisorNote = string.IsNullOrWhiteSpace(advisorNote) ? null : $"[{DateTime.Now:dd.MM.yyyy}]: {advisorNote.Trim()}"
                };
                _context.Tasks.Add(newTask);
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = taskId.HasValue && taskId.Value > 0 ? "Görev ve Değerlendirme Güncelleme" : "Yeni Öğrenci Görevi Atama",
                Details = $"{student.FirstName} {student.LastName} için görev/değerlendirme kaydı işlendi (Durum: {(isCompleted ? "Tamamlandı" : "Devam Ediyor")}).",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = $"{student.FirstName} {student.LastName} için görev ve danışman değerlendirme kaydı başarıyla kaydedildi.";
            return RedirectToAction("Index");
        }

        // 9. Yetkili Manuel Yoklama / Hatalı Devam Kaydı Düzeltme (Madde 6: Düzeltme nedeni ve işlemi yapan kullanıcı kaydedilir)
        [HttpPost]
        public async Task<IActionResult> RecordManualAttendance(
            int studentId,
            DateTime attendanceDate,
            string checkInTime,
            string correctionReason)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId);
            if (student == null) return RedirectToAction("Index");
            if (!await CanAccessStudentAsync(role, studentId))
                return Forbidden("Bu öğrencinin devam kaydını düzeltme yetkiniz bulunmuyor.");

            correctionReason = (correctionReason ?? "").Trim();
            if (string.IsNullOrWhiteSpace(correctionReason))
                return Forbidden("Düzeltme nedeni girilmesi zorunludur (Madde 6).");
            if (correctionReason.Length > 300) correctionReason = correctionReason.Substring(0, 300);
            if (attendanceDate.Date > DateTime.Today)
                return Forbidden("İleri tarihli devam kaydı girilemez.");

            if (!TimeSpan.TryParse(checkInTime, out TimeSpan parsedTime))
            {
                parsedTime = new TimeSpan(9, 0, 0);
            }

            var existingAtt = await _context.Attendances
                .FirstOrDefaultAsync(a => a.StudentId == studentId && a.AttendanceDate == attendanceDate.Date);

            // Devam kaydını o günün plan günüyle ilişkilendir (Madde 6)
            var plannedDay = await _context.WorkPlanDays
                .Include(d => d.WorkPlan)
                .FirstOrDefaultAsync(d => d.WorkDate == attendanceDate.Date && d.WorkPlan != null && d.WorkPlan.StudentId == studentId);

            if (existingAtt != null)
            {
                // Düzeltme nedeni, düzeltmeyi yapan kullanıcı, tarih ve ilk giriş saati saklanır (Madde 6)
                existingAtt.OriginalCheckInTime ??= existingAtt.CheckInTime;
                existingAtt.CheckInTime = parsedTime;
                existingAtt.VerificationMethod = $"Düzeltme ({UserRoles.ShortLabel(role)}): {correctionReason}";
                existingAtt.IsCorrected = true;
                existingAtt.CorrectionReason = correctionReason;
                existingAtt.CorrectedByUserId = currentUserId;
                existingAtt.CorrectedAt = DateTime.Now;
                existingAtt.WorkPlanDayId ??= plannedDay?.WorkPlanDayId;
            }
            else
            {
                _context.Attendances.Add(new Attendance
                {
                    StudentId = studentId,
                    AttendanceDate = attendanceDate.Date,
                    CheckInTime = parsedTime,
                    VerificationMethod = $"Yetkili Girişi ({UserRoles.ShortLabel(role)}): {correctionReason}",
                    RecordedByUserId = currentUserId,
                    WorkPlanDayId = plannedDay?.WorkPlanDayId,
                    IsCorrected = true,
                    CorrectionReason = correctionReason,
                    CorrectedByUserId = currentUserId,
                    CorrectedAt = DateTime.Now
                });
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Devam Kaydı Düzeltme / Manuel İşlem",
                Details = $"{student.FirstName} {student.LastName} ({attendanceDate:dd.MM.yyyy} {parsedTime:hh\\:mm}) devam kaydı düzeltildi. Neden: {correctionReason}",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = $"{student.FirstName} {student.LastName} için {attendanceDate:dd.MM.yyyy} tarihli devam kaydı ve düzeltme gerekçesi kaydedildi.";
            return RedirectToAction("Index");
        }

        // 10. Parametrik İzin Sınırı Güncelleme (Madde 5.1: Yazılım kodunu değiştirmeden 10 günlük izin sınırını güncelleme)
        [HttpPost]
        public async Task<IActionResult> UpdateSystemParameters(int parametricLeaveQuota, int warningThreshold, bool applyToActiveStudents)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (role != "Dekanlik" && role != "FakulteSekreterligi")
            {
                TempData["AdminError"] = "Sistem parametrelerini güncelleme yetkisi yalnızca Dekanlık ve Fakülte Sekreterliğine aittir.";
                return RedirectToAction("Index");
            }

            if (parametricLeaveQuota < 1 || parametricLeaveQuota > 60)
            {
                TempData["AdminError"] = "İzin sınırı 1 ile 60 gün arasında olmalıdır.";
                return RedirectToAction("Index");
            }

            if (warningThreshold < 1)
            {
                TempData["AdminError"] = "Uyarı eşiği en az 1 gün olmalıdır.";
                return RedirectToAction("Index");
            }

            SystemRulesAndSecurity.ParametricLeaveEntitlement = parametricLeaveQuota;
            SystemRulesAndSecurity.LeaveWarningThreshold = Math.Min(warningThreshold, parametricLeaveQuota);

            // Parametreler veritabanına (SystemSettings) kaydedilir; uygulama yeniden başlatıldığında da korunur (Madde 5.1)
            await SystemRulesAndSecurity.SaveSettingAsync(_context, "LeaveQuota", parametricLeaveQuota.ToString(), currentUserId);
            await SystemRulesAndSecurity.SaveSettingAsync(_context, "LeaveWarningThreshold", SystemRulesAndSecurity.LeaveWarningThreshold.ToString(), currentUserId);

            if (applyToActiveStudents)
            {
                var activeStudents = await _context.Students.Where(s => s.IsActive).ToListAsync();
                foreach (var st in activeStudents)
                {
                    st.TotalLeaveEntitlement = parametricLeaveQuota;
                }
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Parametrik İzin Sınırı Güncelleme",
                Details = $"Kurumsal izin hakkı sınırı parametresi {parametricLeaveQuota} gün (Uyarı eşiği: {SystemRulesAndSecurity.LeaveWarningThreshold} gün) olarak güncellendi.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = $"Parametrik izin hakkı sınırı {parametricLeaveQuota} gün (Uyarı eşiği: {SystemRulesAndSecurity.LeaveWarningThreshold} gün) olarak güncellendi.";
            return RedirectToAction("Index");
        }

        // 11. Bölüm, Birim ve Danışman Öğretim Elemanı Tanımlama (Madde 2.1)
        [HttpPost]
        public async Task<IActionResult> CreateOrganizationalEntity(
            string entityType,
            string name,
            string? title,
            string? email,
            int? departmentId)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (role != "Dekanlik" && role != "FakulteSekreterligi")
            {
                TempData["AdminError"] = "Kurumsal birim, bölüm ve danışman tanımlama yetkisi Dekanlık ve Fakülte Sekreterliğine aittir.";
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(name))
                return Forbidden("Ad alanı zorunludur.");
            name = name.Trim();

            if (entityType == "Department")
            {
                if (await _context.Departments.AnyAsync(d => d.DepartmentName == name))
                    return Forbidden($"'{name}' adlı bölüm zaten tanımlı.");
                _context.Departments.Add(new Department { DepartmentName = name });
                TempData["AdminSuccess"] = $"'{name}' bölümü sisteme eklendi.";
            }
            else if (entityType == "Unit")
            {
                if (await _context.Units.AnyAsync(u => u.UnitName == name))
                    return Forbidden($"'{name}' adlı görev birimi zaten tanımlı.");
                _context.Units.Add(new Unit { UnitName = name });
                TempData["AdminSuccess"] = $"'{name}' görev birimi sisteme eklendi.";
            }
            else if (entityType == "Advisor")
            {
                if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
                    return Forbidden("Danışman için geçerli bir e-posta adresi giriniz.");
                if (await _context.Users.AnyAsync(u => u.Email == email.Trim()))
                    return Forbidden("Bu e-posta adresiyle kayıtlı bir kullanıcı zaten mevcut!");
                if (!departmentId.HasValue || !await _context.Departments.AnyAsync(d => d.DepartmentId == departmentId.Value))
                    return Forbidden("Danışman için geçerli bir bölüm seçiniz.");

                var danismanRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == "Danisman");
                if (danismanRole == null)
                    return Forbidden("Danışman rolü veritabanında bulunamadı.");
                {
                    var u = new User
                    {
                        RoleId = danismanRole.RoleId,
                        Email = email.Trim(),
                        PasswordHash = SystemRulesAndSecurity.ComputeSha256("123456"),
                        IsActive = true,
                        CreatedAt = DateTime.Now
                    };
                    _context.Users.Add(u);
                    await _context.SaveChangesAsync();

                    _context.Advisors.Add(new Advisor
                    {
                        UserId = u.UserId,
                        DepartmentId = departmentId.Value,
                        Title = string.IsNullOrWhiteSpace(title) ? "Dr. Öğr. Üyesi" : title.Trim(),
                        FullName = name.Trim()
                    });
                    TempData["AdminSuccess"] = $"{title} {name} danışman öğretim elemanı olarak eklendi (Şifre: 123456).";
                }
            }
            else
            {
                return Forbidden("Geçersiz kayıt türü.");
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Kurumsal Kayıt Tanımlama",
                Details = $"{entityType}: '{name}' sisteme tanımlandı.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            return RedirectToAction("Index");
        }

        // 11b. Bölüm Başkanı ve Yardımcılarını Belirleme: başkanı Dekanlık/Sekreterlik atar,
        // yardımcıları Dekanlık/Sekreterlik veya bölümün başkanı belirler. Eski görev kaydı tarihçede korunur.
        [HttpPost]
        public async Task<IActionResult> AssignDepartmentManager(int departmentId, int advisorId, string managerRole)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");
            if (!UserRoles.IsDepartmentManager(managerRole))
                return Forbidden("Geçersiz görev türü.");
            if (!CanManageDuty(role, departmentId, managerRole))
                return Forbidden("Bölüm başkanını yalnızca Dekanlık/Fakülte Sekreterliği, yardımcıları ise Dekanlık/Fakülte Sekreterliği veya bölümün başkanı belirleyebilir.");

            var department = await _context.Departments.FindAsync(departmentId);
            var advisor = await _context.Advisors.Include(a => a.User).FirstOrDefaultAsync(a => a.AdvisorId == advisorId);
            if (department == null || advisor?.User == null || !advisor.User.IsActive)
                return Forbidden("Lütfen geçerli bir bölüm ve öğretim elemanı seçiniz.");
            if (advisor.DepartmentId != departmentId)
                return Forbidden("Bölüm başkanı ve yardımcıları yalnızca o bölümün öğretim elemanları arasından seçilebilir.");

            string person = $"{advisor.Title} {advisor.FullName}".Trim();
            var activeDuties = await _context.DepartmentManagers
                .Where(m => m.IsActive && (m.DepartmentId == departmentId || m.UserId == advisor.UserId))
                .ToListAsync();
            var personDuty = activeDuties.FirstOrDefault(m => m.UserId == advisor.UserId);

            if (personDuty != null && personDuty.ManagerRole == managerRole && personDuty.DepartmentId == departmentId)
                return Forbidden($"{person} zaten bu bölümün {UserRoles.Label(managerRole).ToLower(TrCulture)} olarak görevli.");
            // Başkan kendini yardımcılığa düşürüp bölümü başkansız bırakamaz
            if (personDuty != null && personDuty.ManagerRole == UserRoles.Chair && managerRole == UserRoles.DeputyChair)
                return Forbidden($"{person} şu anda bölüm başkanı. Yardımcı olarak görevlendirmek için önce yeni bölüm başkanını atayınız.");
            if (managerRole == UserRoles.DeputyChair
                && activeDuties.Count(m => m.DepartmentId == departmentId && m.ManagerRole == UserRoles.DeputyChair) >= UserRoles.MaxDeputiesPerDepartment)
                return Forbidden($"Bir bölümde en fazla {UserRoles.MaxDeputiesPerDepartment} bölüm başkan yardımcısı görev yapabilir. Önce mevcut görevlerden birini sonlandırınız.");

            // Kişinin önceki görevi ve (başkan değişiyorsa) eski başkanın görevi sonlandırılır.
            // Benzersizlik kısıtı nedeniyle eski kayıtlar yeni kayıttan önce kapatılır; ikisi tek işlemde (transaction) yapılır.
            await using var tx = await _context.Database.BeginTransactionAsync();
            foreach (var duty in activeDuties.Where(m => m.UserId == advisor.UserId
                         || (managerRole == UserRoles.Chair && m.ManagerRole == UserRoles.Chair)))
            {
                duty.IsActive = false;
                duty.EndDate = DateTime.Now;
            }
            await _context.SaveChangesAsync();

            _context.DepartmentManagers.Add(new DepartmentManager
            {
                DepartmentId = departmentId,
                UserId = advisor.UserId,
                ManagerRole = managerRole,
                StartDate = DateTime.Now,
                AssignedByUserId = currentUserId
            });
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Bölüm Yöneticisi Atama",
                Details = $"{person}, {department.DepartmentName} için {UserRoles.Label(managerRole)} olarak görevlendirildi.",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            TempData["AdminSuccess"] = $"{person}, {department.DepartmentName} için {UserRoles.Label(managerRole)} olarak görevlendirildi.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> EndDepartmentManager(int departmentManagerId)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (!IsAdminRole(role)) return RedirectToAction("Login", "Account");

            var duty = await _context.DepartmentManagers
                .Include(m => m.User).Include(m => m.Department)
                .FirstOrDefaultAsync(m => m.DepartmentManagerId == departmentManagerId && m.IsActive);
            if (duty == null) return Forbidden("Aktif görev kaydı bulunamadı.");
            if (!CanManageDuty(role, duty.DepartmentId, duty.ManagerRole))
                return Forbidden("Bu görevi sonlandırma yetkiniz bulunmuyor.");

            duty.IsActive = false;
            duty.EndDate = DateTime.Now;
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Bölüm Yöneticisi Görev Sonu",
                Details = $"{duty.User?.Email} kullanıcısının {duty.Department?.DepartmentName} {UserRoles.Label(duty.ManagerRole)} görevi sonlandırıldı.",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = $"{duty.Department?.DepartmentName} {UserRoles.Label(duty.ManagerRole)} görevi sonlandırıldı; kayıt tarihçede korundu.";
            return RedirectToAction("Index");
        }

        private static readonly System.Globalization.CultureInfo TrCulture = new("tr-TR");

        private bool CanManageDuty(string? role, int departmentId, string managerRole) =>
            IsDeanOrSec(role)
            || (role == UserRoles.Chair && managerRole == UserRoles.DeputyChair
                && HttpContext.Session.GetInt32("DepartmentId") == departmentId);

        // 12. 11 Hazır Rapor Şablonu ile Aylık / Yıllık Çalışma Saati ve Puantaj Raporu Excel / CSV Dışa Aktarma (Madde 2.1, 7 & 10)
        [HttpGet]
        public async Task<IActionResult> ExportReportCsv(
            int? departmentId,
            int? advisorId,
            int? studentId,
            int? year,
            int? month,
            string? statusFilter,
            int? reportType)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");

            if (!IsAdminRole(role))
            {
                return RedirectToAction("Login", "Account");
            }

            int rType = reportType ?? 1;
            var reportTitles = new Dictionary<int, string>
            {
                [1] = "1 - Öğrenci Bazında Aylık Çalışma Raporu",
                [2] = "2 - Bölüm Bazında Aylık Çalışma Raporu",
                [3] = "3 - Fakülte Genelinde Aylık Çalışma Raporu",
                [4] = "4 - Öğrenci Bazında Yıllık Çalışma Raporu",
                [5] = "5 - Planlanan ve Gerçekleşen Çalışma Günleri Karşılaştırması",
                [6] = "6 - Toplam Çalışma Saati Raporu",
                [7] = "7 - İzin ve Devamsızlık Raporu",
                [8] = "8 - Danışman Bazında Öğrenci ve Görev Raporu",
                [9] = "9 - Aktif ve Pasif Öğrenciler Listesi",
                [10] = "10 - İzin Hakkı Sınırına Yaklaşan Öğrenciler Listesi",
                [11] = "11 - İlişik Kesme Değerlendirmesi Gerektiren Durumlar Listesi"
            };
            string selectedReportTitle = reportTitles.TryGetValue(rType, out var rt) ? rt : reportTitles[1];

            // Rol bazlı kapsam (Madde 2 & 11): kişisel veri içeren dışa aktarım yalnızca yetki kapsamındaki öğrencileri içerir
            var query = (await ScopedStudentsAsync(role))
                .Include(s => s.Department)
                .Include(s => s.Unit)
                .AsQueryable();

            if (departmentId.HasValue && departmentId.Value > 0)
                query = query.Where(s => s.DepartmentId == departmentId.Value);

            if (role != "Danisman" && advisorId.HasValue && advisorId.Value > 0)
            {
                var advStIds = await _context.AdvisorAssignments
                    .Where(a => a.AdvisorId == advisorId.Value && a.IsActive)
                    .Select(a => a.StudentId)
                    .ToListAsync();
                query = query.Where(s => advStIds.Contains(s.StudentId));
            }

            if (studentId.HasValue && studentId.Value > 0)
                query = query.Where(s => s.StudentId == studentId.Value);

            if (statusFilter == "Aktif")
                query = query.Where(s => s.IsActive);
            else if (statusFilter == "Pasif")
                query = query.Where(s => !s.IsActive);

            // Rapor Tipi 10 ve 11 için özel filtre (Madde 7)
            if (rType == 10)
            {
                int warnThreshold = SystemRulesAndSecurity.LeaveWarningThreshold;
                query = query.Where(s => s.UsedLeaveDays >= warnThreshold);
            }
            else if (rType == 11)
            {
                // İzin hakkını aşan, devamsızlık bildirimi eşiğe ulaşan veya pasif öğrenciler (Madde 2.1 & 7)
                int absThreshold = SystemRulesAndSecurity.AbsenceReviewThreshold;
                var absenceRiskIds = await _context.LeaveRequests
                    .Where(l => l.LeaveType == SystemRulesAndSecurity.AbsenceReportLeaveType)
                    .GroupBy(l => l.StudentId)
                    .Where(g => g.Count() >= absThreshold)
                    .Select(g => g.Key)
                    .ToListAsync();
                query = query.Where(s => s.UsedLeaveDays >= s.TotalLeaveEntitlement || !s.IsActive || absenceRiskIds.Contains(s.StudentId));
            }

            var students = await query.OrderBy(s => s.DepartmentId).ThenBy(s => s.FirstName).ToListAsync();
            var reportStudentIds = students.Select(s => s.StudentId).ToList();
            var assignments = await _context.AdvisorAssignments.Include(a => a.Advisor).Where(a => a.IsActive && reportStudentIds.Contains(a.StudentId)).ToListAsync();
            var plans = await _context.WorkPlans.Include(wp => wp.Days).Where(wp => reportStudentIds.Contains(wp.StudentId)).ToListAsync();
            var attendances = await _context.Attendances.Where(a => reportStudentIds.Contains(a.StudentId)).ToListAsync();
            var tasks = await _context.Tasks.Where(t => reportStudentIds.Contains(t.StudentId)).ToListAsync();
            var leaves = await _context.LeaveRequests.Where(l => reportStudentIds.Contains(l.StudentId)).ToListAsync();

            var sb = new StringBuilder();
            // Rapor Başlığı ve Madde 2.1 & 7'de zorunlu kılınan tüm sütunlar:
            sb.AppendLine("Rapor Türü;T.C. Kimlik No;Öğrenci No;Ad Soyad;IBAN;Bölüm;Çalıştığı Birim;Danışman Öğretim Elemanı;İlgili Yıl ve Ay;Planlanan Çalışma Günleri;Gerçekleşen Çalışma Günü (QR);Toplam Planlanan Saat;Toplam Gerçekleşen Saat;Kullanılan İzin Günü;Kalan İzin Hakkı;Tamamlanan Görev Sayısı;Program Durumu;Dönemdeki İzinli Gün Sayısı;Devamsızlık Bildirimi Sayısı");

            string periodLabel = (year.HasValue && year.Value > 0 ? year.Value.ToString() : "Tüm Yıllar")
                + "/" + (month.HasValue && month.Value > 0 && rType != 4 ? month.Value.ToString("00") : "Tüm Aylar");

            foreach (var st in students)
            {
                var adv = assignments.FirstOrDefault(a => a.StudentId == st.StudentId)?.Advisor;
                var stPlans = plans.Where(p => p.StudentId == st.StudentId);
                if (year.HasValue && year.Value > 0) stPlans = stPlans.Where(p => p.Year == year.Value);
                if (month.HasValue && month.Value > 0 && rType != 4) stPlans = stPlans.Where(p => p.Month == month.Value);

                var plannedDaysList = stPlans.SelectMany(p => p.Days).OrderBy(d => d.WorkDate).ToList();
                int plannedDayCount = plannedDaysList.Count;
                double plannedHours = plannedDaysList.Sum(d => SystemRulesAndSecurity.HoursForPlanDay(d));
                string plannedDatesStr = plannedDaysList.Any()
                    ? string.Join(", ", plannedDaysList.Select(d => d.WorkDate.ToString("dd.MM.yyyy")))
                    : "Plan Yok";

                var stAtt = attendances.Where(a => a.StudentId == st.StudentId);
                if (year.HasValue && year.Value > 0) stAtt = stAtt.Where(a => a.AttendanceDate.Year == year.Value);
                if (month.HasValue && month.Value > 0 && rType != 4) stAtt = stAtt.Where(a => a.AttendanceDate.Month == month.Value);

                var stAttList = stAtt.ToList();
                int actualDayCount = stAttList.Count;
                // Gerçekleşen saat, devam edilen günün plan türüne göre (tam/yarım gün) hesaplanır
                double actualHours = SystemRulesAndSecurity.CalculateActualHours(stAttList, plans.Where(p => p.StudentId == st.StudentId));
                int completedTasks = tasks.Count(t => t.StudentId == st.StudentId && t.IsCompleted);
                int totalTasks = tasks.Count(t => t.StudentId == st.StudentId);
                var stLeaves = leaves.Where(l => l.StudentId == st.StudentId).ToList();
                int leaveDaysInPeriod = SystemRulesAndSecurity.CountApprovedLeaveDaysInPeriod(stLeaves, year, rType != 4 ? month : null);
                int absenceCount = stLeaves.Count(l => l.LeaveType == SystemRulesAndSecurity.AbsenceReportLeaveType
                    && (!(year > 0) || l.StartDate.Year == year)
                    && (rType == 4 || !(month > 0) || l.StartDate.Month == month));

                sb.AppendLine(string.Join(";", new[]
                {
                    CsvCell(selectedReportTitle),
                    CsvNumberText(st.TcNo),
                    CsvNumberText(st.StudentNumber),
                    CsvCell($"{st.FirstName} {st.LastName}"),
                    CsvCell(st.Iban),
                    CsvCell(st.Department?.DepartmentName ?? "-"),
                    CsvCell(st.Unit?.UnitName ?? "Atanmadı"),
                    CsvCell(adv != null ? $"{adv.Title} {adv.FullName}" : "Atanmadı"),
                    CsvCell(periodLabel),
                    CsvCell($"{plannedDayCount} Gün ({plannedDatesStr})"),
                    CsvCell($"{actualDayCount} Gün"),
                    CsvCell($"{plannedHours:0.##} Saat"),
                    CsvCell($"{actualHours:0.##} Saat"),
                    CsvCell($"{st.UsedLeaveDays} Gün"),
                    CsvCell($"{st.TotalLeaveEntitlement - st.UsedLeaveDays} Gün"),
                    CsvCell($"{completedTasks}/{totalTasks}"),
                    CsvCell(st.IsActive ? "Aktif" : "Pasif / İlişik Kesildi"),
                    CsvCell($"{leaveDaysInPeriod} Gün"),
                    CsvCell(absenceCount.ToString())
                }));
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Rapor ve Kişisel Veri Dışa Aktarma (Excel/CSV)",
                Details = $"{UserRoles.ShortLabel(role)} tarafından '{selectedReportTitle}' kapsamında {students.Count} öğrenciyi içeren ({periodLabel}) rapor dışa aktarıldı.",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();

            // UTF-8 BOM ile Excel'de Türkçe karakterlerin kusursuz açılması sağlanır
            byte[] preamble = Encoding.UTF8.GetPreamble();
            byte[] body = Encoding.UTF8.GetBytes(sb.ToString());
            byte[] fullBytes = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, fullBytes, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, fullBytes, preamble.Length, body.Length);

            string fileName = $"ISKUR_Rapor_Tip{rType}_{DateTime.Now:yyyyMMdd_HHmm}.csv";
            return File(fullBytes, "text/csv; charset=utf-8", fileName);
        }

        // Canlı 30 Saniyelik Karekod Anahtarı JSON Servisi - yalnızca yetkili kullanıcıların terminal ekranı için (Madde 6)
        [HttpGet]
        public IActionResult GetLiveQrToken()
        {
            var role = HttpContext.Session.GetString("RoleName");
            if (!IsAdminRole(role)) return Unauthorized();

            return Json(new
            {
                token = SystemRulesAndSecurity.GetDynamicQrToken(),
                remainingSeconds = SystemRulesAndSecurity.GetRemainingSecondsInSlot(),
                serverTime = DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss")
            });
        }

        // 13. Veritabanı Yedekleme ve Kurtarma Paketi İndirme (Madde 9 & 11)
        [HttpGet]
        public async Task<IActionResult> ExportDatabaseBackup()
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (role != "Dekanlik" && role != "FakulteSekreterligi")
            {
                return RedirectToAction("Index");
            }

            var backupData = new
            {
                BackupTimestamp = DateTime.Now,
                DatabaseName = "IskurOtomasyonDB",
                Departments = await _context.Departments.ToListAsync(),
                Units = await _context.Units.ToListAsync(),
                Advisors = await _context.Advisors.ToListAsync(),
                DepartmentManagers = await _context.DepartmentManagers.ToListAsync(),
                Students = await _context.Students.ToListAsync(),
                AdvisorAssignments = await _context.AdvisorAssignments.ToListAsync(),
                WorkPlans = await _context.WorkPlans.Include(w => w.Days).ToListAsync(),
                Attendances = await _context.Attendances.ToListAsync(),
                LeaveRequests = await _context.LeaveRequests.ToListAsync(),
                Tasks = await _context.Tasks.ToListAsync()
            };

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Veritabanı Yedekleme (Backup)",
                Details = "IskurOtomasyonDB tam sistem veri yedeği (.json) indirildi.",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
            };
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(backupData, options));
            return File(bytes, "application/json", $"IskurOtomasyonDB_Backup_{DateTime.Now:yyyyMMdd_HHmm}.json");
        }

        // 14. Veritabanı Yedekten Geri Yükleme ve Bütünlük Doğrulama (Madde 11: Yedekleme ve Geri Yükleme Süreci)
        [HttpPost]
        public async Task<IActionResult> RestoreDatabaseBackup(IFormFile? backupFile)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (role != "Dekanlik" && role != "FakulteSekreterligi")
            {
                TempData["AdminError"] = "Veritabanı geri yükleme yetkisi yalnızca Dekanlık ve Fakülte Sekreterliğine aittir.";
                return RedirectToAction("Index");
            }

            if (backupFile == null || backupFile.Length == 0)
            {
                TempData["AdminError"] = "Lütfen geçerli bir .json veritabanı yedek dosyası seçiniz.";
                return RedirectToAction("Index");
            }

            using var reader = new StreamReader(backupFile.OpenReadStream(), Encoding.UTF8);
            string jsonContent = await reader.ReadToEndAsync();
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(jsonContent);
            }
            catch (JsonException)
            {
                TempData["AdminError"] = "Yüklenen dosya geçerli bir JSON yedek dosyası değil.";
                return RedirectToAction("Index");
            }
            using var _ = doc;

            if (!doc.RootElement.TryGetProperty("DatabaseName", out var dbNameProp) || dbNameProp.GetString() != "IskurOtomasyonDB")
            {
                TempData["AdminError"] = "Yüklenen dosya IskurOtomasyonDB formatına uygun bir yedek dosyası değil.";
                return RedirectToAction("Index");
            }

            int CountOf(string prop) =>
                doc.RootElement.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array ? arr.GetArrayLength() : 0;
            int studentCount = CountOf("Students");
            int planCount = CountOf("WorkPlans");
            int attendanceCount = CountOf("Attendances");
            int leaveCount = CountOf("LeaveRequests");

            // Yedekteki kayıtların mevcut veritabanında karşılığı olup olmadığı kontrol edilir (bütünlük doğrulaması).
            // Not: Bu işlem veritabanının üzerine yazmaz; tam geri yükleme SQL Server RESTORE ile yapılır (README).
            int missingStudents = 0;
            if (doc.RootElement.TryGetProperty("Students", out var stArr) && stArr.ValueKind == JsonValueKind.Array)
            {
                var existingIds = (await _context.Students.Select(s => s.StudentId).ToListAsync()).ToHashSet();
                foreach (var st in stArr.EnumerateArray())
                {
                    if (st.TryGetProperty("StudentId", out var idProp) && idProp.TryGetInt32(out int sid) && !existingIds.Contains(sid))
                        missingStudents++;
                }
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Veritabanı Yedeği Bütünlük Doğrulama",
                Details = $"'{backupFile.FileName}' yedek paketi doğrulandı ({studentCount} öğrenci, {planCount} çalışma planı, {attendanceCount} devam, {leaveCount} izin kaydı; mevcut veritabanında bulunmayan öğrenci: {missingStudents}).",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();

            TempData["AdminSuccess"] = $"Yedek paketi doğrulandı ({backupFile.FileName} — {studentCount} öğrenci, {planCount} çalışma planı, {attendanceCount} devam, {leaveCount} izin kaydı). "
                + (missingStudents == 0
                    ? "Yedekteki tüm öğrenci kayıtları mevcut veritabanında bulunuyor."
                    : $"Yedekteki {missingStudents} öğrenci kaydı mevcut veritabanında bulunmuyor.")
                + " (Bu işlem mevcut verilerin üzerine yazmaz; tam geri yükleme için SQL Server RESTORE kullanılır.)";
            return RedirectToAction("Index");
        }
    }
}
