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
            var allPlanDays = allStudentPlans.SelectMany(wp => wp.Days).ToList();
            double totalPlannedHours = allPlanDays.Sum(d => SystemRulesAndSecurity.HoursForPlanDay(d));

            // Gerçekleşen saat: devam kaydının bağlı olduğu plan günü yarım günse 3.75, değilse tam gün saati sayılır
            double totalCompletedHours = attendances.Sum(a => SystemRulesAndSecurity.HoursForPlanDay(
                allPlanDays.FirstOrDefault(d => d.WorkPlanDayId == a.WorkPlanDayId)
                ?? allPlanDays.FirstOrDefault(d => d.WorkDate.Date == a.AttendanceDate.Date)));

            // Bekleyen izin gün sayısı (Madde 5.1)
            int pendingLeaveDays = leaveRequests
                .Where(x => x.Status == "Bekliyor" && SystemRulesAndSecurity.CountsTowardQuota(x.LeaveType))
                .Sum(x => SystemRulesAndSecurity.CalculateBusinessDays(x.StartDate, x.EndDate));

            // Plan girişine açık ilk dönem (Madde 4.1: "belirlenen vakitlerde")
            var today = DateTime.Today;
            var firstOpenMonth = new DateTime(today.Year, today.Month, 1);
            if (today.Day > SystemRulesAndSecurity.PlanDeadlineDay)
                firstOpenMonth = firstOpenMonth.AddMonths(1);
            var lastOpenMonth = new DateTime(today.Year, today.Month, 1).AddMonths(Math.Max(SystemRulesAndSecurity.PlanOpenMonthsBefore, 0));
            if (lastOpenMonth < firstOpenMonth) lastOpenMonth = firstOpenMonth;
            ViewBag.FirstOpenPlanMonth = firstOpenMonth;
            ViewBag.LastOpenPlanMonth = lastOpenMonth;

            // Vize / final dönemleri (takvimde bilgilendirme amaçlı gösterilir)
            ViewBag.ExamPeriods = await _context.ExamPeriods.AsNoTracking().OrderBy(e => e.StartDate).ToListAsync();
            // Kayıtlı planlar (takvimde düzeltme için önceden işaretlenir)
            ViewBag.AllStudentPlans = allStudentPlans;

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
            // Not: Güncel karekod öğrenci ekranına GÖNDERİLMEZ; kod yalnızca yetkili/birim terminalinde görüntülenir (Madde 6)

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

            if (!string.IsNullOrWhiteSpace(phoneNumber) && !SystemRulesAndSecurity.IsValidPhone(phoneNumber))
            {
                TempData["Error"] = "Telefon numarası 05XX XXX XX XX biçiminde 11 haneli olmalıdır.";
                return RedirectToAction("Index");
            }
            if (!string.IsNullOrWhiteSpace(iban) && !SystemRulesAndSecurity.IsValidIban(iban))
            {
                TempData["Error"] = "IBAN, TR ile başlayan 26 karakterlik (TR + 24 rakam) bir numara olmalıdır.";
                return RedirectToAction("Index");
            }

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

            if (month < 1 || month > 12 || year < 2000 || year > 2100)
            {
                TempData["Error"] = "Geçersiz plan dönemi.";
                return RedirectToAction("Index");
            }

            var planStudent = await _context.Students.FindAsync(studentId.Value);
            if (planStudent == null || !planStudent.IsActive)
            {
                TempData["Error"] = "Pasif durumdaki öğrenci kaydı için çalışma planı oluşturulamaz.";
                return RedirectToAction("Index");
            }

            // Plan girişi yalnızca belirlenen vakitlerde yapılabilir; önceki aylara ait planlar korunur (Madde 4 & 4.1 & 9)
            var today = DateTime.Today;
            var currentMonth = new DateTime(today.Year, today.Month, 1);
            var targetMonth = new DateTime(year, month, 1);
            if (targetMonth < currentMonth)
            {
                TempData["Error"] = $"Geçmiş aylara ait çalışma planları değiştirilemez ({month:00}/{year}). Önceki aylara ait planlar arşivde korunur.";
                return RedirectToAction("Index");
            }
            if (targetMonth == currentMonth && today.Day > SystemRulesAndSecurity.PlanDeadlineDay)
            {
                TempData["Error"] = $"{month:00}/{year} dönemi için plan kaydetme/düzeltme süresi ayın {SystemRulesAndSecurity.PlanDeadlineDay}. günü sona ermiştir.";
                return RedirectToAction("Index");
            }
            if (targetMonth > currentMonth.AddMonths(Math.Max(SystemRulesAndSecurity.PlanOpenMonthsBefore, 0)))
            {
                TempData["Error"] = $"{month:00}/{year} dönemi için plan girişi henüz açılmamıştır (en fazla {SystemRulesAndSecurity.PlanOpenMonthsBefore} ay önceden plan girilebilir).";
                return RedirectToAction("Index");
            }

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
            int maxPerWeek = SystemRulesAndSecurity.MaxDaysPerWeek;
            int minPerWeek = SystemRulesAndSecurity.MinDaysPerWeek;
            var weeksGroup = validDates.GroupBy(SystemRulesAndSecurity.WeekStart);

            foreach (var week in weeksGroup)
            {
                if (week.Count() > maxPerWeek)
                {
                    TempData["Error"] = $"Mevzuat Kuralı (Madde 4.1): Bir haftada en fazla {maxPerWeek} gün çalışma planlayabilirsiniz! ({week.Key:dd.MM.yyyy} haftasında {week.Count()} gün seçildi).";
                    return RedirectToAction("Index");
                }
            }

            // En az gün kontrolü: Vize/final dönemine denk gelen günler isteğe bağlı olarak plan dışı bırakılabildiği için
            // bu günler hesaba katılmaz. Ay başı/sonundaki 3 iş gününden kısa parça haftalar kontrol dışıdır.
            var examPeriods = await _context.ExamPeriods.AsNoTracking().ToListAsync();
            bool IsExamDay(DateTime d) => examPeriods.Any(e => d >= e.StartDate.Date && d <= e.EndDate.Date);
            var monthStart = new DateTime(year, month, 1);
            var workableWeeks = Enumerable.Range(0, DateTime.DaysInMonth(year, month))
                .Select(i => monthStart.AddDays(i))
                .Where(d => d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday
                            && !SystemRulesAndSecurity.CheckOfficialHoliday(d).IsHoliday && !IsExamDay(d))
                .GroupBy(SystemRulesAndSecurity.WeekStart)
                .Where(g => g.Count() >= 3);

            foreach (var week in workableWeeks)
            {
                int selectedInWeek = validDates.Count(d => SystemRulesAndSecurity.WeekStart(d) == week.Key);
                if (selectedInWeek < minPerWeek)
                {
                    TempData["Error"] = $"Mevzuat Kuralı (Madde 4.1): Haftada en az {minPerWeek} gün çalışma planlamalısınız! ({week.Key:dd.MM.yyyy} haftası için gün seçilmedi). Uygun boş gününüz yoksa ilgili günü \"Ders Bulunan Gün\" seçeneğiyle açıklama yazarak seçebilirsiniz.";
                    return RedirectToAction("Index");
                }
            }

            bool isHalfDay = defaultSlotType == "OgledenOnce" || defaultSlotType == "OgledenSonra";
            string slotName = defaultSlotType is "OgledenOnce" or "OgledenSonra" or "DersUyarisi" ? defaultSlotType : "TamGun";
            reasonNote = string.IsNullOrWhiteSpace(reasonNote) ? null : reasonNote.Trim();
            if (reasonNote != null && reasonNote.Length > 500) reasonNote = reasonNote.Substring(0, 500);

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
                // Plan güncellenirken korunan günler yerinde güncellenir (bağlı devam kayıtları kopmaz), çıkarılanlar silinir
                foreach (var oldDay in existingPlan.Days.Where(d => !validDates.Contains(d.WorkDate.Date)).ToList())
                {
                    _context.WorkPlanDays.Remove(oldDay);
                }
                foreach (var date in validDates)
                {
                    var day = existingPlan.Days.FirstOrDefault(d => d.WorkDate.Date == date);
                    if (day == null)
                    {
                        day = new WorkPlanDay { WorkDate = date };
                        existingPlan.Days.Add(day);
                    }
                    day.IsHalfDay = isHalfDay;
                    day.HalfDaySlot = slotName;
                    day.ReasonNote = reasonNote;
                }

                // Değişen plan yeniden onaya düşer; değişiklik tarihi tutulur (Madde 4)
                existingPlan.UpdatedAt = DateTime.Now;
                existingPlan.Status = "OnayBekliyor";
                existingPlan.ApprovedByUserId = null;
                existingPlan.ApprovedAt = null;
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

            leaveType = string.IsNullOrWhiteSpace(leaveType) ? "İdari / Kişisel Mazeret" : leaveType.Trim();
            reason = (reason ?? "").Trim();

            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "İzin gerekçesi zorunludur.";
                return RedirectToAction("Index");
            }

            if (leaveType == SystemRulesAndSecurity.AbsenceReportLeaveType)
            {
                TempData["Error"] = "Geçersiz izin türü.";
                return RedirectToAction("Index");
            }

            if (endDate.Date < startDate.Date)
            {
                TempData["Error"] = "İzin bitiş tarihi başlangıç tarihinden önce olamaz!";
                return RedirectToAction("Index");
            }

            int requestedDays = SystemRulesAndSecurity.CalculateBusinessDays(startDate, endDate);
            if (requestedDays == 0)
            {
                TempData["Error"] = "Seçtiğiniz tarih aralığı yalnızca hafta sonu / resmî tatil günlerine denk geldiği için izin talebi oluşturulamaz.";
                return RedirectToAction("Index");
            }

            // Aynı tarihlerle çakışan bekleyen veya onaylı izin talebi var mı? (mükerrer talep engeli)
            bool overlaps = await _context.LeaveRequests.AnyAsync(l =>
                l.StudentId == student.StudentId &&
                l.LeaveType != SystemRulesAndSecurity.AbsenceReportLeaveType &&
                (l.Status == "Bekliyor" || l.Status == "Onaylandi") &&
                l.StartDate <= endDate.Date && l.EndDate >= startDate.Date);
            if (overlaps)
            {
                TempData["Error"] = "Bu tarih aralığıyla çakışan bekleyen veya onaylanmış bir izin talebiniz zaten bulunuyor.";
                return RedirectToAction("Index");
            }

            // Kalan hak hesaplanırken onay bekleyen talepler de dikkate alınır (Madde 5.1)
            var pendingRequests = await _context.LeaveRequests
                .Where(l => l.StudentId == student.StudentId && l.Status == "Bekliyor" && l.LeaveType != SystemRulesAndSecurity.AbsenceReportLeaveType)
                .ToListAsync();
            int pendingDays = pendingRequests
                .Where(l => SystemRulesAndSecurity.CountsTowardQuota(l.LeaveType))
                .Sum(l => SystemRulesAndSecurity.CalculateBusinessDays(l.StartDate, l.EndDate));
            int remainingDays = student.TotalLeaveEntitlement - student.UsedLeaveDays - pendingDays;

            if (SystemRulesAndSecurity.CountsTowardQuota(leaveType) && requestedDays > remainingDays)
            {
                TempData["Error"] = $"Talep ettiğiniz izin süresi ({requestedDays} iş günü), kalan izin hakkınızı ({Math.Max(remainingDays, 0)} gün{(pendingDays > 0 ? $", onay bekleyen {pendingDays} gün düşüldükten sonra" : "")}) aşmaktadır! (Sağlık raporu istisnaları dışında izin kotası aşılamaz).";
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
                LeaveType = leaveType,
                Reason = fullReason.Length > 1000 ? fullReason.Substring(0, 1000) : fullReason,
                Status = "Bekliyor",
                RequestedAt = DateTime.Now,
                DurationDays = requestedDays,
                DurationHours = (decimal)(requestedDays * SystemRulesAndSecurity.FullDayHours)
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

            if (!student.IsActive)
            {
                TempData["Error"] = "Pasif durumdaki öğrenci kaydı için devam kaydı oluşturulamaz.";
                return RedirectToAction("Index");
            }

            // 1. Karekodun 30 saniyelik geçerlilik kontrolü
            if (!SystemRulesAndSecurity.VerifyDynamicQrToken(qrToken))
            {
                TempData["Error"] = "Karekod Doğrulama Hatası (Madde 6): Girdiğiniz kodun 30 saniyelik geçerlilik süresi dolmuş veya kod hatalıdır! Lütfen terminaldeki güncel kodu giriniz.";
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

            // 4. Çalışma planı kontrolü: Bugün öğrencinin planında çalışma günü olarak yer almalıdır (Madde 6)
            var plannedDay = await _context.WorkPlanDays
                .Include(d => d.WorkPlan)
                .FirstOrDefaultAsync(d => d.WorkDate == today && d.WorkPlan != null && d.WorkPlan.StudentId == student.StudentId);

            if (plannedDay == null)
            {
                TempData["Error"] = $"Bugün ({today:dd.MM.yyyy}) çalışma planınızda yer almıyor. Plan dışı çalışma için devam kaydı yetkili kullanıcı tarafından düzeltme gerekçesiyle girilmelidir (Madde 6).";
                return RedirectToAction("Index");
            }

            string cleanToken = qrToken.Trim().ToUpperInvariant();
            var attendance = new Attendance
            {
                StudentId = student.StudentId,
                AttendanceDate = today,
                CheckInTime = DateTime.Now.TimeOfDay,
                VerificationMethod = plannedDay.WorkPlan!.Status == "Onaylandi"
                    ? $"Karekod ({cleanToken})"
                    : $"Karekod ({cleanToken}) - Plan onay bekliyor",
                RecordedByUserId = userId,
                WorkPlanDayId = plannedDay.WorkPlanDayId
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

        // Not: Canlı karekod servisi (GetLiveQrToken) yalnızca yetkili kullanıcıların erişebildiği AdminController içindedir.
    }
}
