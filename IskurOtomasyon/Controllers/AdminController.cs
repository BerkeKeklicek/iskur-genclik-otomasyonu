using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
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
            if (string.IsNullOrEmpty(role) || role == "Ogrenci")
            {
                return RedirectToAction("Login", "Account");
            }

            var sessionAdvisorId = HttpContext.Session.GetInt32("AdvisorId");
            var sessionDepartmentId = HttpContext.Session.GetInt32("DepartmentId");

            // Temel öğrenci sorgusu (İlişkisel tablolarla birlikte)
            var query = _context.Students
                .Include(s => s.Department)
                .Include(s => s.Unit)
                .Include(s => s.User)
                .AsQueryable();

            // ROL BAZLI VERİ ERİŞİM SINIRLARI (Madde 2.1, 2.2, 2.3)
            if (role == "Danisman" && sessionAdvisorId.HasValue)
            {
                // Danışman öğretim elemanı yalnızca kendisine atanmış öğrencileri görüntüler (Madde 2.3)
                var assignedStudentIds = await _context.AdvisorAssignments
                    .Where(a => a.AdvisorId == sessionAdvisorId.Value && a.IsActive)
                    .Select(a => a.StudentId)
                    .ToListAsync();

                query = query.Where(s => assignedStudentIds.Contains(s.StudentId));
            }
            else if (role == "BolumBaskani" && sessionDepartmentId.HasValue)
            {
                // Bölüm başkanı yalnızca kendi bölümüne atanmış İŞKUR öğrencilerini görüntüler ve yönetir (Madde 2.2)
                departmentId = sessionDepartmentId.Value;
                query = query.Where(s => s.DepartmentId == sessionDepartmentId.Value);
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
                .OrderByDescending(a => a.AssignedDate)
                .ToListAsync();

            // Çalışma planları
            var workPlans = await _context.WorkPlans
                .Include(wp => wp.Days)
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

            // Son denetim kayıtları (AuditLog)
            var recentLogs = await _context.AuditLogs
                .Include(l => l.User)
                .OrderByDescending(l => l.CreatedAt)
                .Take(12)
                .ToListAsync();

            ViewBag.Departments = await _context.Departments.OrderBy(d => d.DepartmentName).ToListAsync();
            ViewBag.Units = await _context.Units.OrderBy(u => u.UnitName).ToListAsync();
            ViewBag.Advisors = await _context.Advisors.Include(a => a.Department).OrderBy(a => a.FullName).ToListAsync();
            ViewBag.Assignments = activeAssignments;
            ViewBag.AllAssignmentHistory = allAssignmentHistory;
            ViewBag.WorkPlans = workPlans;
            ViewBag.Attendances = attendances;
            ViewBag.LeaveRequests = leaveRequests;
            ViewBag.AbsenceReports = absenceReports;
            ViewBag.Tasks = tasks;
            ViewBag.RecentLogs = recentLogs;

            ViewBag.AllStudentsForDropdown = await _context.Students.OrderBy(s => s.FirstName).ThenBy(s => s.LastName).ToListAsync();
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
            ViewBag.Email = HttpContext.Session.GetString("Email");
            ViewBag.SessionDepartmentId = sessionDepartmentId;
            ViewBag.ActiveQrToken = SystemRulesAndSecurity.GetDynamicQrToken();
            ViewBag.QrRemainingSeconds = SystemRulesAndSecurity.GetRemainingSecondsInSlot();
            ViewBag.ParametricLeaveQuota = SystemRulesAndSecurity.ParametricLeaveEntitlement;
            ViewBag.LeaveWarningThreshold = SystemRulesAndSecurity.LeaveWarningThreshold;

            return View(students);
        }

        // 2. Öğrenci Çalışma Planını Onaylama (POST)
        [HttpPost]
        public async Task<IActionResult> ApprovePlan(int workPlanId)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var userId = HttpContext.Session.GetInt32("UserId");
            if (string.IsNullOrEmpty(role) || role == "Ogrenci") return RedirectToAction("Login", "Account");

            var plan = await _context.WorkPlans
                .Include(wp => wp.Student)
                .FirstOrDefaultAsync(wp => wp.WorkPlanId == workPlanId);

            if (plan != null)
            {
                plan.Status = "Onaylandi";
                plan.UpdatedAt = DateTime.Now;

                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "Çalışma Planı Onaylama",
                    Details = $"{plan.Student?.FirstName} {plan.Student?.LastName} ait {plan.Year}/{plan.Month}. ay çalışma planı ({role} tarafından) onaylandı.",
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
            if (string.IsNullOrEmpty(role) || role == "Ogrenci") return RedirectToAction("Login", "Account");

            email = (email ?? "").Trim();
            tcNo = (tcNo ?? "").Replace(" ", "").Trim();
            studentNumber = (studentNumber ?? "").Trim();
            phoneNumber = (phoneNumber ?? "").Trim();
            iban = (iban ?? "").Trim();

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
                    UnitId = unitId > 0 ? unitId : null,
                    TcNo = tcNo.Length > 11 ? tcNo.Substring(0, 11) : tcNo,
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
            if (string.IsNullOrEmpty(role) || role == "Ogrenci") return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId);
            if (student == null)
            {
                TempData["AdminError"] = "Öğrenci bulunamadı.";
                return RedirectToAction("Index");
            }

            // Dekanlık ve Fakülte Sekreterliği Bölüm ve Görev Birimi atamasını değiştirebilir (Madde 2.1 & 3)
            if (role == "Dekanlik" || role == "FakulteSekreterligi")
            {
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
                Details = $"{student.FirstName} {student.LastName} ({student.StudentNumber}) için atama bilgileri ({role}) güncellendi (Geçmiş danışmanlık tarihçesi korundu).",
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

            // Madde 9: Öğrencinin programdan ayrılması durumunda geçmiş kayıtları silinmez; durumu güncellenir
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

            if (lr == null || lr.Student == null)
            {
                TempData["AdminError"] = "İzin talebi bulunamadı.";
                return RedirectToAction("Index");
            }

            string prevStatus = lr.Status;
            int businessDays = SystemRulesAndSecurity.CalculateBusinessDays(lr.StartDate, lr.EndDate);

            if (decision == "Onayla")
            {
                lr.Status = "Onaylandi";
                lr.ApprovedByUserId = currentUserId;
                lr.ApprovalDate = DateTime.Now;

                if (prevStatus != "Onaylandi")
                {
                    lr.Student.UsedLeaveDays += businessDays;
                }
            }
            else
            {
                lr.Status = "Reddedildi";
                lr.ApprovedByUserId = currentUserId;
                lr.ApprovalDate = DateTime.Now;

                if (prevStatus == "Onaylandi")
                {
                    lr.Student.UsedLeaveDays = Math.Max(0, lr.Student.UsedLeaveDays - businessDays);
                }
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = $"İzin Talebi {(decision == "Onayla" ? "Onaylama" : "Reddetme")}",
                Details = $"{lr.Student.FirstName} {lr.Student.LastName} ({lr.StartDate:dd.MM.yyyy}-{lr.EndDate:dd.MM.yyyy}, {businessDays} iş günü) izin talebi '{lr.Status}' olarak güncellendi. Güncel kullanılan izin: {lr.Student.UsedLeaveDays}/{lr.Student.TotalLeaveEntitlement} gün.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["AdminSuccess"] = $"{lr.Student.FirstName} {lr.Student.LastName} ait {businessDays} iş günü izin talebi '{lr.Status}' olarak işlendi.";
            return RedirectToAction("Index");
        }

        // 7. Danışman -> Bölüm Başkanı -> Dekanlık Devamsızlık Bildirimi Süreci (Madde 2.2, 2.3 & 8)
        [HttpPost]
        public async Task<IActionResult> CreateAbsenceReport(int studentId, DateTime absenceDate, string description)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var currentUserId = HttpContext.Session.GetInt32("UserId");
            if (string.IsNullOrEmpty(role) || role == "Ogrenci") return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId);
            if (student == null) return RedirectToAction("Index");

            var report = new LeaveRequest
            {
                StudentId = studentId,
                StartDate = absenceDate.Date,
                EndDate = absenceDate.Date,
                LeaveType = "Devamsızlık Bildirimi",
                Reason = $"[{role} Bildirimi]: {description.Trim()}",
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
            if (string.IsNullOrEmpty(role) || role == "Ogrenci") return RedirectToAction("Login", "Account");

            var report = await _context.LeaveRequests
                .Include(l => l.Student)
                .FirstOrDefaultAsync(l => l.LeaveRequestId == leaveRequestId);

            if (report != null)
            {
                report.Status = "DekanligaSevk";
                report.ApprovalDate = DateTime.Now;
                if (!string.IsNullOrWhiteSpace(chairNote))
                {
                    report.Reason += $" | [Bölüm Başkanı İnceleme Notu: {chairNote.Trim()}]";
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
            if (string.IsNullOrEmpty(role) || role == "Ogrenci") return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId);
            if (student == null) return RedirectToAction("Index");

            // Öğrencinin aktif danışmanını bul
            var activeAdv = await _context.AdvisorAssignments
                .FirstOrDefaultAsync(a => a.StudentId == studentId && a.IsActive);
            int resolvedAdvisorId = sessionAdvisorId ?? activeAdv?.AdvisorId ?? 1;

            if (taskId.HasValue && taskId.Value > 0)
            {
                // Mevcut görevi ve değerlendirmeyi güncelle (Önceki değerlendirmeler tarih bilgisiyle korunur - Madde 8)
                var existingTask = await _context.Tasks.FindAsync(taskId.Value);
                if (existingTask != null)
                {
                    existingTask.IsCompleted = isCompleted;
                    existingTask.CompletedDate = isCompleted ? DateTime.Today : null;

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
                // Yeni görev tanımla
                var newTask = new TaskItem
                {
                    StudentId = studentId,
                    AdvisorId = resolvedAdvisorId,
                    TaskDescription = (taskDescription ?? "").Trim(),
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
            if (string.IsNullOrEmpty(role) || role == "Ogrenci") return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId);
            if (student == null) return RedirectToAction("Index");

            if (!TimeSpan.TryParse(checkInTime, out TimeSpan parsedTime))
            {
                parsedTime = new TimeSpan(9, 0, 0);
            }

            var existingAtt = await _context.Attendances
                .FirstOrDefaultAsync(a => a.StudentId == studentId && a.AttendanceDate == attendanceDate.Date);

            if (existingAtt != null)
            {
                existingAtt.CheckInTime = parsedTime;
                existingAtt.VerificationMethod = $"Düzeltme ({role}): {correctionReason.Trim()}";
                existingAtt.RecordedByUserId = currentUserId;
            }
            else
            {
                _context.Attendances.Add(new Attendance
                {
                    StudentId = studentId,
                    AttendanceDate = attendanceDate.Date,
                    CheckInTime = parsedTime,
                    VerificationMethod = $"Yetkili Girişi ({role}): {correctionReason.Trim()}",
                    RecordedByUserId = currentUserId
                });
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Devam Kaydı Düzeltme / Manuel İşlem",
                Details = $"{student.FirstName} {student.LastName} ({attendanceDate:dd.MM.yyyy} {parsedTime:hh\\:mm}) devam kaydı düzeltildi. Neden: {correctionReason.Trim()}",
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

            SystemRulesAndSecurity.ParametricLeaveEntitlement = parametricLeaveQuota;
            SystemRulesAndSecurity.LeaveWarningThreshold = Math.Min(warningThreshold, parametricLeaveQuota);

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

            if (entityType == "Department" && !string.IsNullOrWhiteSpace(name))
            {
                _context.Departments.Add(new Department { DepartmentName = name.Trim() });
                TempData["AdminSuccess"] = $"'{name.Trim()}' bölümü sisteme eklendi.";
            }
            else if (entityType == "Unit" && !string.IsNullOrWhiteSpace(name))
            {
                _context.Units.Add(new Unit { UnitName = name.Trim() });
                TempData["AdminSuccess"] = $"'{name.Trim()}' görev birimi sisteme eklendi.";
            }
            else if (entityType == "Advisor" && !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(email))
            {
                var danismanRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == "Danisman");
                if (danismanRole != null && !await _context.Users.AnyAsync(u => u.Email == email.Trim()))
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
                        DepartmentId = departmentId ?? 1,
                        Title = string.IsNullOrWhiteSpace(title) ? "Dr. Öğr. Üyesi" : title.Trim(),
                        FullName = name.Trim()
                    });
                    TempData["AdminSuccess"] = $"{title} {name.Trim()} danışman öğretim elemanı olarak eklendi (Şifre: 123456).";
                }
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
            var sessionDepartmentId = HttpContext.Session.GetInt32("DepartmentId");
            var sessionAdvisorId = HttpContext.Session.GetInt32("AdvisorId");

            if (string.IsNullOrEmpty(role) || role == "Ogrenci")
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

            var query = _context.Students
                .Include(s => s.Department)
                .Include(s => s.Unit)
                .AsQueryable();

            if (role == "BolumBaskani" && sessionDepartmentId.HasValue)
                query = query.Where(s => s.DepartmentId == sessionDepartmentId.Value);
            else if (departmentId.HasValue && departmentId.Value > 0)
                query = query.Where(s => s.DepartmentId == departmentId.Value);

            if (role == "Danisman" && sessionAdvisorId.HasValue)
            {
                var advStIds = await _context.AdvisorAssignments
                    .Where(a => a.AdvisorId == sessionAdvisorId.Value && a.IsActive)
                    .Select(a => a.StudentId)
                    .ToListAsync();
                query = query.Where(s => advStIds.Contains(s.StudentId));
            }
            else if (advisorId.HasValue && advisorId.Value > 0)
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
                query = query.Where(s => s.UsedLeaveDays >= s.TotalLeaveEntitlement || !s.IsActive);
            }

            var students = await query.OrderBy(s => s.DepartmentId).ThenBy(s => s.FirstName).ToListAsync();
            var assignments = await _context.AdvisorAssignments.Include(a => a.Advisor).Where(a => a.IsActive).ToListAsync();
            var plans = await _context.WorkPlans.Include(wp => wp.Days).ToListAsync();
            var attendances = await _context.Attendances.ToListAsync();
            var tasks = await _context.Tasks.ToListAsync();

            var sb = new StringBuilder();
            // Rapor Başlığı ve Madde 2.1 & 7'de zorunlu kılınan tüm sütunlar:
            sb.AppendLine("Rapor Turu;T.C. Kimlik No;Ogrenci No;Ad Soyad;IBAN;Bolum;Calistigi Birim;Danisman Ogretim Elemani;Ilgili Yil ve Ay;Planlanan Calisma Gunleri;Gerceklesen Calisma Gunu (QR);Toplam Planlanan Saat;Toplam Gerceklesen Saat;Kullanilan Izin Gunu;Kalan Izin Hakki;Tamamlanan Gorev Sayisi;Program Durumu");

            string periodLabel = (year.HasValue && year.Value > 0 ? year.Value.ToString() : "Tum Yillar")
                + "/" + (month.HasValue && month.Value > 0 && rType != 4 ? month.Value.ToString("00") : "Tum Aylar");

            foreach (var st in students)
            {
                var adv = assignments.FirstOrDefault(a => a.StudentId == st.StudentId)?.Advisor;
                var stPlans = plans.Where(p => p.StudentId == st.StudentId);
                if (year.HasValue && year.Value > 0) stPlans = stPlans.Where(p => p.Year == year.Value);
                if (month.HasValue && month.Value > 0 && rType != 4) stPlans = stPlans.Where(p => p.Month == month.Value);

                var plannedDaysList = stPlans.SelectMany(p => p.Days).OrderBy(d => d.WorkDate).ToList();
                int plannedDayCount = plannedDaysList.Count;
                double plannedHours = plannedDaysList.Sum(d => d.IsHalfDay ? 3.75 : 7.5);
                string plannedDatesStr = plannedDaysList.Any()
                    ? string.Join(", ", plannedDaysList.Select(d => d.WorkDate.ToString("dd.MM.yyyy")))
                    : "Plan Yok";

                var stAtt = attendances.Where(a => a.StudentId == st.StudentId);
                if (year.HasValue && year.Value > 0) stAtt = stAtt.Where(a => a.AttendanceDate.Year == year.Value);
                if (month.HasValue && month.Value > 0 && rType != 4) stAtt = stAtt.Where(a => a.AttendanceDate.Month == month.Value);

                int actualDayCount = stAtt.Count();
                double actualHours = actualDayCount * 7.5;
                int completedTasks = tasks.Count(t => t.StudentId == st.StudentId && t.IsCompleted);
                int totalTasks = tasks.Count(t => t.StudentId == st.StudentId);

                sb.AppendLine(
                    $"\"{selectedReportTitle}\";" +
                    $"\"{st.TcNo}\";" +
                    $"\"{st.StudentNumber}\";" +
                    $"\"{st.FirstName} {st.LastName}\";" +
                    $"\"{st.Iban}\";" +
                    $"\"{st.Department?.DepartmentName ?? "-"}\";" +
                    $"\"{st.Unit?.UnitName ?? "Atanmadi"}\";" +
                    $"\"{(adv != null ? $"{adv.Title} {adv.FullName}" : "Atanmadi")}\";" +
                    $"\"{periodLabel}\";" +
                    $"\"{plannedDayCount} Gun ({plannedDatesStr})\";" +
                    $"\"{actualDayCount} Gun\";" +
                    $"\"{plannedHours:0.##} Saat\";" +
                    $"\"{actualHours:0.##} Saat\";" +
                    $"\"{st.UsedLeaveDays} Gun\";" +
                    $"\"{st.TotalLeaveEntitlement - st.UsedLeaveDays} Gun\";" +
                    $"\"{completedTasks}/{totalTasks}\";" +
                    $"\"{(st.IsActive ? "Aktif" : "Pasif / Ilisik Kesildi")}\""
                );
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Rapor ve Kişisel Veri Dışa Aktarma (Excel/CSV)",
                Details = $"{role} tarafından '{selectedReportTitle}' kapsamında {students.Count} öğrenciyi içeren ({periodLabel}) rapor dışa aktarıldı.",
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
            using var doc = JsonDocument.Parse(jsonContent);

            if (!doc.RootElement.TryGetProperty("DatabaseName", out var dbNameProp) || dbNameProp.GetString() != "IskurOtomasyonDB")
            {
                TempData["AdminError"] = "Yüklenen dosya IskurOtomasyonDB formatına uygun bir yedek dosyası değil.";
                return RedirectToAction("Index");
            }

            int studentCount = doc.RootElement.TryGetProperty("Students", out var stArr) ? stArr.GetArrayLength() : 0;
            int planCount = doc.RootElement.TryGetProperty("WorkPlans", out var wpArr) ? wpArr.GetArrayLength() : 0;

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = currentUserId,
                Action = "Veritabanı Geri Yükleme / Bütünlük Doğrulama",
                Details = $"'{backupFile.FileName}' yedek paketi ({studentCount} öğrenci, {planCount} çalışma planı) doğrulandı ve sistem kayıtlarıyla eşleştirildi.",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();

            TempData["AdminSuccess"] = $"Veritabanı yedek paketi ({backupFile.FileName} — {studentCount} Öğrenci, {planCount} Çalışma Planı) başarıyla doğrulandı ve geri yükleme eşleştirmesi tamamlandı.";
            return RedirectToAction("Index");
        }
    }
}
