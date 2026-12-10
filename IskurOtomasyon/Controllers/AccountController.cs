using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IskurOtomasyon.Models;

namespace IskurOtomasyon.Controllers
{
    public class AccountController : Controller
    {
        private readonly AppDbContext _context;

        public AccountController(AppDbContext context)
        {
            _context = context;
        }

        // 1. Giriş Sayfasını Gösterme (GET)
        [HttpGet]
        public async Task<IActionResult> Login()
        {
            var role = HttpContext.Session.GetString("RoleName");
            if (!string.IsNullOrEmpty(role))
            {
                if (role == "Ogrenci") return RedirectToAction("Index", "Student");
                return RedirectToAction("Index", "Admin");
            }

            ViewBag.Departments = await _context.Departments.OrderBy(d => d.DepartmentName).ToListAsync();
            return View();
        }

        // 2. Giriş Butonuna Basıldığında Çalışan İşlem (POST)
        [HttpPost]
        public async Task<IActionResult> Login(string email, string password)
        {
            ViewBag.Departments = await _context.Departments.OrderBy(d => d.DepartmentName).ToListAsync();

            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ViewBag.Error = "Lütfen e-posta ve şifrenizi giriniz.";
                return View();
            }

            string cleanEmail = email.Trim();
            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == cleanEmail && u.IsActive);

            // Hesap kilitleme: art arda hatalı girişlerde hesap geçici olarak kilitlenir (Madde 11)
            if (user != null && user.LockoutUntil.HasValue && user.LockoutUntil.Value > DateTime.Now)
            {
                int kalanDk = (int)Math.Ceiling((user.LockoutUntil.Value - DateTime.Now).TotalMinutes);
                ViewBag.Error = $"Çok sayıda hatalı giriş denemesi nedeniyle hesabınız geçici olarak kilitlendi. Lütfen {kalanDk} dakika sonra tekrar deneyiniz.";
                return View();
            }

            if (user == null || user.Role == null || !SystemRulesAndSecurity.VerifyPassword(password, user.PasswordHash))
            {
                if (user != null)
                {
                    user.FailedLoginCount++;
                    if (user.FailedLoginCount >= SystemRulesAndSecurity.MaxFailedLogins)
                    {
                        user.LockoutUntil = DateTime.Now.AddMinutes(SystemRulesAndSecurity.LockoutMinutes);
                        user.FailedLoginCount = 0;
                        _context.AuditLogs.Add(new AuditLog
                        {
                            UserId = user.UserId,
                            Action = "Hesap Kilitleme",
                            Details = $"{user.Email} hesabı art arda {SystemRulesAndSecurity.MaxFailedLogins} hatalı giriş denemesi nedeniyle {SystemRulesAndSecurity.LockoutMinutes} dakika kilitlendi.",
                            CreatedAt = DateTime.Now
                        });
                    }
                    await _context.SaveChangesAsync();
                }
                ViewBag.Error = "Geçersiz kurumsal e-posta veya şifre!";
                return View();
            }

            user.FailedLoginCount = 0;
            user.LockoutUntil = null;
            user.LastLoginAt = DateTime.Now;

            // Eğer veritabanında parola henüz SHA-256 özetine dönüştürülmemişse otomatik SHA-256 olarak güncelle (Madde 11)
            string sha256Hash = SystemRulesAndSecurity.ComputeSha256(password);
            if (!string.Equals(user.PasswordHash, sha256Hash, StringComparison.OrdinalIgnoreCase))
            {
                user.PasswordHash = sha256Hash;
            }

            // Oturum (Session) bilgilerini kaydet
            HttpContext.Session.SetInt32("UserId", user.UserId);
            HttpContext.Session.SetString("Email", user.Email);
            HttpContext.Session.SetString("RoleName", user.Role.RoleName);

            // Denetim kaydı (Audit Log) ekle
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = user.UserId,
                Action = "Kullanıcı Girişi",
                Details = $"{user.Email} ({user.Role.RoleName}) sisteme güvenli oturum ile giriş yaptı.",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();

            // Role göre yönlendirme yap
            if (user.Role.RoleName == "Ogrenci")
            {
                var student = await _context.Students.FirstOrDefaultAsync(s => s.UserId == user.UserId);
                if (student == null)
                {
                    HttpContext.Session.Clear();
                    ViewBag.Error = "Bu kullanıcıya bağlı öğrenci kaydı bulunamadı. Lütfen Fakülte Sekreterliği ile iletişime geçiniz.";
                    return View();
                }
                if (!student.IsActive)
                {
                    HttpContext.Session.Clear();
                    ViewBag.Error = "İŞKUR program kaydınız pasif durumdadır (İlişik kesilmiş veya dönem sona ermiştir). Lütfen Fakülte Sekreterliği ile iletişime geçiniz.";
                    return View();
                }
                HttpContext.Session.SetInt32("StudentId", student.StudentId);
                HttpContext.Session.SetString("StudentName", $"{student.FirstName} {student.LastName}");
                return RedirectToAction("Index", "Student");
            }
            else
            {
                if (user.Role.RoleName == "Danisman")
                {
                    var advisor = await _context.Advisors.FirstOrDefaultAsync(a => a.UserId == user.UserId);
                    if (advisor != null)
                    {
                        HttpContext.Session.SetInt32("AdvisorId", advisor.AdvisorId);
                        HttpContext.Session.SetInt32("DepartmentId", advisor.DepartmentId);
                    }
                }
                else if (user.Role.RoleName == "BolumBaskani")
                {
                    // Bölüm Başkanı kendi bölümündeki öğrencileri yönetir (Madde 2.2).
                    // Bölüm bilgisi Users.DepartmentId alanından, yoksa (başkan aynı zamanda danışmansa) Advisors kaydından alınır.
                    int? deptId = user.DepartmentId;
                    if (!deptId.HasValue)
                    {
                        var advisorDept = await _context.Advisors.FirstOrDefaultAsync(a => a.UserId == user.UserId);
                        deptId = advisorDept?.DepartmentId;
                    }
                    if (!deptId.HasValue)
                    {
                        HttpContext.Session.Clear();
                        ViewBag.Error = "Bölüm başkanı hesabınıza bağlı bir bölüm tanımlı değil. Lütfen Dekanlık ile iletişime geçiniz.";
                        return View();
                    }
                    HttpContext.Session.SetInt32("DepartmentId", deptId.Value);
                }

                return RedirectToAction("Index", "Admin");
            }
        }

        // 3. Öğrenci İlk Kayıt Başvuru Modülü (Madde 3: İlk girişte kayıt oluşturma; Birim ve Danışman sonradan atanır)
        [HttpPost]
        public async Task<IActionResult> RegisterStudent(
            string firstName,
            string lastName,
            string tcNo,
            string studentNumber,
            int departmentId,
            string email,
            string phoneNumber,
            string iban,
            string password,
            int registrationYear)
        {
            ViewBag.Departments = await _context.Departments.OrderBy(d => d.DepartmentName).ToListAsync();

            email = (email ?? "").Trim();
            tcNo = (tcNo ?? "").Replace(" ", "").Trim();
            studentNumber = (studentNumber ?? "").Trim();
            phoneNumber = (phoneNumber ?? "").Trim();
            iban = (iban ?? "").Trim();

            // Sunucu tarafı veri doğrulama (Madde 3 & 11)
            string? validationError = null;
            if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
                validationError = "Ad ve soyad alanları zorunludur.";
            else if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
                validationError = "Geçerli bir e-posta adresi giriniz.";
            else if (!SystemRulesAndSecurity.IsValidTcNo(tcNo))
                validationError = "T.C. Kimlik Numarası 11 haneli olmalı, yalnızca rakam içermeli ve 0 ile başlamamalıdır.";
            else if (studentNumber.Length < 5 || !studentNumber.All(char.IsDigit))
                validationError = "Öğrenci numarası yalnızca rakamlardan oluşmalıdır.";
            else if (!SystemRulesAndSecurity.IsValidPhone(phoneNumber))
                validationError = "Telefon numarası 05XX XXX XX XX biçiminde 11 haneli olmalıdır.";
            else if (!SystemRulesAndSecurity.IsValidIban(iban))
                validationError = "IBAN, TR ile başlayan 26 karakterlik (TR + 24 rakam) bir numara olmalıdır.";
            else if (string.IsNullOrWhiteSpace(password) || password.Trim().Length < 6)
                validationError = "Şifre en az 6 karakter olmalıdır.";
            else if (!await _context.Departments.AnyAsync(d => d.DepartmentId == departmentId))
                validationError = "Lütfen geçerli bir bölüm seçiniz.";

            if (validationError != null)
            {
                ViewBag.Error = validationError;
                return View("Login");
            }

            if (await _context.Users.AnyAsync(u => u.Email == email))
            {
                ViewBag.Error = "Bu e-posta adresiyle kayıtlı bir kullanıcı zaten mevcut!";
                return View("Login");
            }

            if (await _context.Students.AnyAsync(s => s.TcNo == tcNo))
            {
                ViewBag.Error = "Bu T.C. Kimlik Numarası ile kayıtlı bir öğrenci zaten mevcut!";
                return View("Login");
            }

            if (await _context.Students.AnyAsync(s => s.StudentNumber == studentNumber))
            {
                ViewBag.Error = "Bu Öğrenci Numarası ile kayıtlı bir öğrenci zaten mevcut!";
                return View("Login");
            }

            var ogrenciRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == "Ogrenci");
            if (ogrenciRole == null)
            {
                ViewBag.Error = "Sistemde Öğrenci rolü tanımlı değil.";
                return View("Login");
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var newUser = new User
                {
                    RoleId = ogrenciRole.RoleId,
                    Email = email,
                    PasswordHash = SystemRulesAndSecurity.ComputeSha256(password),
                    IsActive = true,
                    CreatedAt = DateTime.Now
                };
                _context.Users.Add(newUser);
                await _context.SaveChangesAsync();

                // Madde 3 gereği ilk kayıtta Görev Yeri (UnitId) ve Danışman boştur; Dekanlık ve Bölüm Başkanlığı tarafından atanır
                var newStudent = new Student
                {
                    UserId = newUser.UserId,
                    DepartmentId = departmentId,
                    UnitId = null,
                    TcNo = tcNo,
                    StudentNumber = studentNumber,
                    FirstName = (firstName ?? "").Trim(),
                    LastName = (lastName ?? "").Trim(),
                    Iban = iban,
                    PhoneNumber = phoneNumber,
                    RegistrationYear = registrationYear > 2000 ? registrationYear : DateTime.Now.Year,
                    StartDate = DateTime.Now.Date,
                    EndDate = null,
                    IsActive = true,
                    TotalLeaveEntitlement = SystemRulesAndSecurity.ParametricLeaveEntitlement,
                    UsedLeaveDays = 0
                };
                _context.Students.Add(newStudent);
                await _context.SaveChangesAsync();

                // Programa katılım dönemi kaydı (Madde 3 & 9)
                _context.ProgramPeriods.Add(new ProgramPeriod
                {
                    StudentId = newStudent.StudentId,
                    StartDate = newStudent.StartDate,
                    IsActive = true,
                    CreatedAt = DateTime.Now
                });

                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = newUser.UserId,
                    Action = "Öğrenci İlk Kayıt (Self-Kayıt)",
                    Details = $"{newStudent.FirstName} {newStudent.LastName} ({newStudent.StudentNumber}) ilk kayıt formunu doldurarak sisteme kaydoldu. Birim (Dekanlık) ve Danışman (Bölüm Bşk.) ataması bekleniyor.",
                    CreatedAt = DateTime.Now
                });
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["RegisterSuccess"] = $"Sayın {newStudent.FirstName} {newStudent.LastName}, İŞKUR öğrenci kaydınız başarıyla oluşturuldu! Şimdi e-posta ve şifrenizle giriş yapabilirsiniz.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ViewBag.Error = "Kayıt sırasında hata oluştu: " + (ex.InnerException?.Message ?? ex.Message);
                return View("Login");
            }
        }

        // 4. Çıkış Yapma İşlemi
        [IgnoreAntiforgeryToken]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }
    }
}
