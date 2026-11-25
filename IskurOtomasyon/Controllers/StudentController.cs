using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IskurOtomasyon.Models;

namespace IskurOtomasyon.Controllers
{
    public class StudentController : Controller
    {
        private readonly AppDbContext _context;

        public StudentController(AppDbContext context)
        {
            _context = context;
        }

        // 1. Öğrenci Ana Paneli (Profil, Renkli Takvim Planlama, QR Yoklama, İzin Talebi, Danışman Görevleri)
        [HttpGet]
        public async Task<IActionResult> Index(int? filterYear, int? filterMonth)
        {
            var role = HttpContext.Session.GetString("RoleName");
            var userId = HttpContext.Session.GetInt32("UserId");

            if (string.IsNullOrEmpty(role) || role != "Ogrenci" || userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // Öğrenciler yalnızca kendi kişisel bilgilerini ve kayıtlarını görüntüleyebilir (Madde 2.4 & 11)
            var student = await _context.Students
                .Include(s => s.Department)
                .Include(s => s.Unit)
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.UserId == userId.Value);

            if (student == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // Aktif danışman bilgisini çek
            var activeAssignment = await _context.AdvisorAssignments
                .Include(a => a.Advisor)
                .FirstOrDefaultAsync(a => a.StudentId == student.StudentId && a.IsActive);

            ViewBag.AdvisorName = activeAssignment?.Advisor != null
                ? $"{activeAssignment.Advisor.Title} {activeAssignment.Advisor.FullName}"
                : "Bölüm Başkanlığı Ataması Bekleniyor";

            // Çalışma planlarını (Yıl ve Ay filtreli olarak) çek
            var plansQuery = _context.WorkPlans
                .Include(wp => wp.Days)
                .Where(wp => wp.StudentId == student.StudentId)
                .AsQueryable();

            if (filterYear.HasValue && filterYear.Value > 0)
            {
                plansQuery = plansQuery.Where(wp => wp.Year == filterYear.Value);
            }
            if (filterMonth.HasValue && filterMonth.Value > 0)
            {
                plansQuery = plansQuery.Where(wp => wp.Month == filterMonth.Value);
            }

            var workPlans = await plansQuery
                .OrderByDescending(wp => wp.Year)
                .ThenByDescending(wp => wp.Month)
                .ToListAsync();

            // Tüm çalışma planları (saat istatistikleri için)
            var allStudentPlans = await _context.WorkPlans
                .Include(wp => wp.Days)
                .Where(wp => wp.StudentId == student.StudentId)
                .ToListAsync();

            // Karekod devam kayıtlarını çek (Madde 6)
            var attendances = await _context.Attendances
                .Where(a => a.StudentId == student.StudentId)
                .OrderByDescending(a => a.AttendanceDate)
                .ThenByDescending(a => a.CheckInTime)
                .ToListAsync();

            // İzin taleplerini çek (Madde 5)
            var leaveRequests = await _context.LeaveRequests
                .Include(l => l.ApprovedByUser)
                .Where(l => l.StudentId == student.StudentId && l.LeaveType != "Devamsızlık Bildirimi")
                .OrderByDescending(l => l.RequestedAt)
                .ToListAsync();

            // Devamsızlık kayıtları (Madde 5.1)
            var absenceReports = await _context.LeaveRequests
                .Where(l => l.StudentId == student.StudentId && l.LeaveType == "Devamsızlık Bildirimi")
                .OrderByDescending(l => l.RequestedAt)
                .ToListAsync();

            // Danışman tarafından verilen görevler ve değerlendirmeler (Madde 8)
            var tasks = await _context.Tasks
                .Include(t => t.Advisor)
                .Where(t => t.StudentId == student.StudentId)
                .OrderBy(t => t.IsCompleted)
                .ThenByDescending(t => t.AssignedDate)
                .ToListAsync();

            // Planlanan ve gerçekleşen çalışma saatlerini hesapla (Tam gün = 7.5 saat, Yarım gün = 3.75 saat)
            double totalPlannedHours = 0;
            foreach (var wp in allStudentPlans)
            {
                foreach (var d in wp.Days)
                {
                    totalPlannedHours += d.IsHalfDay ? SystemRulesAndSecurity.HalfDayHours : SystemRulesAndSecurity.FullDayHours;
                }
            }

            double totalCompletedHours = attendances.Count * SystemRulesAndSecurity.FullDayHours;

            // Bekleyen izin gün sayısı (Madde 5.1)
            int pendingLeaveDays = 0;
            foreach (var lr in leaveRequests.Where(x => x.Status == "Bekliyor"))
            {
                pendingLeaveDays += SystemRulesAndSecurity.CalculateBusinessDays(lr.StartDate, lr.EndDate);
            }

            ViewBag.WorkPlans = workPlans;
            ViewBag.Attendances = attendances;
            ViewBag.LeaveRequests = leaveRequests;
            ViewBag.AbsenceReports = absenceReports;
            ViewBag.Tasks = tasks;
            ViewBag.TotalPlannedHours = totalPlannedHours;
            ViewBag.TotalCompletedHours = totalCompletedHours;
            ViewBag.PendingLeaveDays = pendingLeaveDays;
            ViewBag.FilterYear = filterYear;
            ViewBag.FilterMonth = filterMonth;
            ViewBag.ActiveQrToken = SystemRulesAndSecurity.GetDynamicQrToken();
            ViewBag.QrRemainingSeconds = SystemRulesAndSecurity.GetRemainingSecondsInSlot();

            return View(student);
        }

        // 2. Öğrenci Profil Bilgilerini Güncelleme (POST)
        [HttpPost]
        public async Task<IActionResult> UpdateProfile(string phoneNumber, string iban)
        {
            var studentId = HttpContext.Session.GetInt32("StudentId");
            var userId = HttpContext.Session.GetInt32("UserId");
            if (studentId == null) return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId.Value);
            if (student == null) return RedirectToAction("Login", "Account");

            if (!string.IsNullOrWhiteSpace(phoneNumber))
                student.PhoneNumber = phoneNumber.Trim();

            if (!string.IsNullOrWhiteSpace(iban))
                student.Iban = iban.Trim();

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "Profil Güncelleme",
                Details = $"{student.FirstName} {student.LastName} kişisel iletişim/IBAN bilgilerini güncelledi.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["Success"] = "Kişisel iletişim ve banka (IBAN) bilgileriniz başarıyla güncellendi.";
            return RedirectToAction("Index");
        }

        // 3. Aylık Çalışma Planı Kaydetme / Güncelleme (Madde 4 & 4.1: Haftada 1-3 gün, Resmi tatil kontrolü, Yarım gün ve Ders durumu)
        [HttpPost]
        public async Task<IActionResult> CreateWorkPlan(
            int year,
            int month,
            List<DateTime> workDates,
            string? defaultSlotType,
            string? reasonNote)
        {
            var studentId = HttpContext.Session.GetInt32("StudentId");
            var userId = HttpContext.Session.GetInt32("UserId");
            if (studentId == null) return RedirectToAction("Login", "Account");

            if (workDates == null || !workDates.Any())
            {
                TempData["Error"] = "Lütfen takvim üzerinden en az 1 çalışma günü seçiniz.";
                return RedirectToAction("Index");
            }

            // Seçilen günleri doğrula: Hafta sonu ve Resmî Tatil günleri seçilemez (Madde 4.1)
            var validDates = new List<DateTime>();
            foreach (var dt in workDates.Where(d => d.Year == year && d.Month == month).Select(d => d.Date).Distinct().OrderBy(d => d))
            {
                if (dt.DayOfWeek == DayOfWeek.Saturday || dt.DayOfWeek == DayOfWeek.Sunday)
                {
                    TempData["Error"] = $"{dt:dd.MM.yyyy} tarihi hafta sonuna denk geldiği için çalışma günü olarak seçilemez.";
                    return RedirectToAction("Index");
                }

                var holidayCheck = SystemRulesAndSecurity.CheckOfficialHoliday(dt);
                if (holidayCheck.IsHoliday)
                {
                    TempData["Error"] = $"{dt:dd.MM.yyyy} tarihi Resmî Tatil ({holidayCheck.HolidayName}) olduğu için çalışma günü olarak seçilemez (Madde 4.1).";
                    return RedirectToAction("Index");
                }

                validDates.Add(dt);
            }

            if (!validDates.Any())
            {
                TempData["Error"] = "Seçilen günler belirtilen ay ve yıl dönemiyle uyuşmuyor.";
                return RedirectToAction("Index");
            }

            // Madde 4.1: Öğrenci haftada en az 1 gün, en fazla 3 gün çalışma planlamalıdır kontrolü
            var weeksGroup = validDates.GroupBy(d =>
            {
                // Pazartesi bazlı hafta başlangıcı
                int diff = (7 + (d.DayOfWeek - DayOfWeek.Monday)) % 7;
                return d.AddDays(-1 * diff).Date;
            });

            foreach (var week in weeksGroup)
            {
                if (week.Count() > 3)
                {
                    TempData["Error"] = $"Mevzuat Kuralı (Madde 4.1): Bir haftada en fazla 3 gün çalışma planlayabilirsiniz! ({week.Key:dd.MM.yyyy} haftasında {week.Count()} gün seçildi).";
                    return RedirectToAction("Index");
                }
            }

            bool isHalfDay = defaultSlotType == "OgledenOnce" || defaultSlotType == "OgledenSonra";
            string slotName = string.IsNullOrWhiteSpace(defaultSlotType) ? "TamGun" : defaultSlotType.Trim();

            // Eğer öğrenci ders bulunan/dolu gün seçimi yaptıysa açıklama notu kontrolü (Madde 4.1)
            if (slotName == "DersUyarisi" && string.IsNullOrWhiteSpace(reasonNote))
            {
                TempData["Error"] = "Ders bulunan / çakışan gün seçimi yaptığınızda değerlendirilmesi için açıklama notu girmeniz zorunludur (Madde 4.1).";
                return RedirectToAction("Index");
            }

            var existingPlan = await _context.WorkPlans
                .Include(wp => wp.Days)
                .FirstOrDefaultAsync(wp => wp.StudentId == studentId.Value && wp.Year == year && wp.Month == month);

            bool isUpdate = existingPlan != null;

            if (existingPlan != null)
            {
                _context.WorkPlanDays.RemoveRange(existingPlan.Days);
                existingPlan.UpdatedAt = DateTime.Now;
                existingPlan.Status = "OnayBekliyor";

                foreach (var date in validDates)
                {
                    existingPlan.Days.Add(new WorkPlanDay
                    {
                        WorkDate = date,
                        IsHalfDay = isHalfDay,
                        HalfDaySlot = slotName,
                        ReasonNote = reasonNote
                    });
                }
            }
            else
            {
                var newPlan = new WorkPlan
                {
                    StudentId = studentId.Value,
                    Year = year,
                    Month = month,
                    Status = "OnayBekliyor",
                    CreatedAt = DateTime.Now
                };

                foreach (var date in validDates)
                {
                    newPlan.Days.Add(new WorkPlanDay
                    {
                        WorkDate = date,
                        IsHalfDay = isHalfDay,
                        HalfDaySlot = slotName,
                        ReasonNote = reasonNote
                    });
                }

                _context.WorkPlans.Add(newPlan);
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = isUpdate ? "Çalışma Planı Güncelleme" : "Yeni Çalışma Planı Oluşturma",
                Details = $"{year}/{month} dönemi için {validDates.Count} günlük ({slotName}) çalışma planı kaydedildi.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["Success"] = $"{year} / {month}. ay çalışma planınız ({validDates.Count} gün - {slotName}) başarıyla kaydedildi ve danışman onayına sunuldu.";
            return RedirectToAction("Index");
        }

        // 4. İzin Talep Formu Oluşturma (Madde 5 & 5.1: 10 gün izin hakkı takibi ve talep oluşturma)
        [HttpPost]
        public async Task<IActionResult> CreateLeaveRequest(
            DateTime startDate,
            DateTime endDate,
            string leaveType,
            string reason,
            string? documentNote)
        {
            var studentId = HttpContext.Session.GetInt32("StudentId");
            var userId = HttpContext.Session.GetInt32("UserId");
            if (studentId == null) return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId.Value);
            if (student == null) return RedirectToAction("Login", "Account");

            if (endDate.Date < startDate.Date)
            {
                TempData["Error"] = "İzin bitiş tarihi başlangıç tarihinden önce olamaz!";
                return RedirectToAction("Index");
            }

            int requestedDays = SystemRulesAndSecurity.CalculateBusinessDays(startDate, endDate);
            int remainingDays = student.TotalLeaveEntitlement - student.UsedLeaveDays;

            if (requestedDays > remainingDays && leaveType != "Sağlık Raporu")
            {
                TempData["Error"] = $"Talep ettiğiniz izin süresi ({requestedDays} iş günü), kalan izin hakkınızı ({remainingDays} gün) aşmaktadır! (Sağlık raporu istisnaları dışında izin kotası aşılamaz).";
                return RedirectToAction("Index");
            }

            string fullReason = string.IsNullOrWhiteSpace(documentNote)
                ? $"{reason.Trim()} (Süre: {requestedDays} İş Günü)"
                : $"{reason.Trim()} [Belge/Açıklama: {documentNote.Trim()}] (Süre: {requestedDays} İş Günü)";

            var leaveReq = new LeaveRequest
            {
                StudentId = student.StudentId,
                StartDate = startDate.Date,
                EndDate = endDate.Date,
                LeaveType = (leaveType ?? "Mazeret İzni").Trim(),
                Reason = fullReason,
                Status = "Bekliyor",
                RequestedAt = DateTime.Now
            };

            _context.LeaveRequests.Add(leaveReq);
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "İzin Talebi Oluşturma",
                Details = $"{student.FirstName} {student.LastName}, {startDate:dd.MM.yyyy}-{endDate:dd.MM.yyyy} ({requestedDays} iş günü, {leaveReq.LeaveType}) için izin talebi oluşturdu.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["Success"] = $"{startDate:dd.MM.yyyy} - {endDate:dd.MM.yyyy} ({requestedDays} iş günü) izin talebiniz oluşturuldu ve Dekanlık / Fakülte Sekreterliği onayına iletildi.";
            return RedirectToAction("Index");
        }

        // 5. Dinamik Karekod (30 sn) Okutarak Devam Kaydı Oluşturma (Madde 6)
        [HttpPost]
        public async Task<IActionResult> CheckInWithQr(string qrToken)
        {
            var studentId = HttpContext.Session.GetInt32("StudentId");
            var userId = HttpContext.Session.GetInt32("UserId");
            if (studentId == null) return RedirectToAction("Login", "Account");

            var student = await _context.Students.FindAsync(studentId.Value);
            if (student == null) return RedirectToAction("Login", "Account");

            // 1. Karekodun 30 saniyelik geçerlilik kontrolü
            if (!SystemRulesAndSecurity.VerifyDynamicQrToken(qrToken))
            {
                TempData["Error"] = "Karekod Doğrulama Hatası (Madde 6): Okuttuğunuz karekodun 30 saniyelik geçerlilik süresi dolmuş veya kod hatalıdır! Lütfen güncel karekodu okutunuz.";
                return RedirectToAction("Index");
            }

            // 2. Aynı gün içinde mükerrer kayıt kontrolü (Madde 6)
            DateTime today = DateTime.Today;
            bool alreadyCheckedIn = await _context.Attendances
                .AnyAsync(a => a.StudentId == student.StudentId && a.AttendanceDate == today);

            if (alreadyCheckedIn)
            {
                TempData["Error"] = $"Bugün ({today:dd.MM.yyyy}) için zaten doğrulanmış bir devam kaydınız bulunmaktadır. Aynı gün içinde mükerrer yoklama oluşturulamaz (Madde 6).";
                return RedirectToAction("Index");
            }

            // 3. Bugün öğrencinin onaylı izin kaydı var mı kontrolü (İzin ve çalışma planı ilişkilendirmesi)
            bool onLeaveToday = await _context.LeaveRequests
                .AnyAsync(l => l.StudentId == student.StudentId && l.Status == "Onaylandi" && l.StartDate <= today && l.EndDate >= today);

            if (onLeaveToday)
            {
                TempData["Error"] = $"Bugün ({today:dd.MM.yyyy}) onaylı izinli göründüğünüz için devam yoklaması açılamaz.";
                return RedirectToAction("Index");
            }

            string cleanToken = qrToken.Trim().ToUpperInvariant();
            var attendance = new Attendance
            {
                StudentId = student.StudentId,
                AttendanceDate = today,
                CheckInTime = DateTime.Now.TimeOfDay,
                VerificationMethod = $"Karekod ({cleanToken})",
                RecordedByUserId = userId
            };

            _context.Attendances.Add(attendance);
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "Dinamik Karekod Yoklama",
                Details = $"{student.FirstName} {student.LastName} ({student.StudentNumber}), {cleanToken} dinamik karekodu ile {DateTime.Now:HH:mm:ss} saatinde devam kaydı oluşturdu.",
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["Success"] = $"Dinamik Karekod ({cleanToken}) doğrulandı! {today:dd.MM.yyyy} Saat {DateTime.Now:HH:mm:ss} itibarıyla günlük devam kaydınız veritabanına işlendi.";
            return RedirectToAction("Index");
        }

        // 6. Canlı 30 Saniyelik Karekod Anahtarı JSON Servisi (AJAX Yenileme İçin)
        [HttpGet]
        public IActionResult GetLiveQrToken()
        {
            return Json(new
            {
                token = SystemRulesAndSecurity.GetDynamicQrToken(),
                remainingSeconds = SystemRulesAndSecurity.GetRemainingSecondsInSlot(),
                serverTime = DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss")
            });
        }
    }
}
