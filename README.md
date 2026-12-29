<div align="center">

# Teknoloji Fakültesi İŞKUR Gençlik Programı Otomasyonu

**İŞKUR Gençlik Programı kapsamında fakültede görev alan öğrencilerin kayıt, aylık çalışma planı, dinamik karekodlu devam takibi, izin yönetimi, görevlendirme ve resmi puantaj süreçlerini tek merkezden yöneten rol tabanlı web uygulaması.**

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core-MVC-0078D4?style=flat-square&logo=dotnet&logoColor=white)](https://learn.microsoft.com/aspnet/core/)
[![EF Core](https://img.shields.io/badge/EF_Core-10.0-68217A?style=flat-square)](https://learn.microsoft.com/ef/core/)
[![SQL Server](https://img.shields.io/badge/SQL_Server-Express-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/sql-server/)
[![Bootstrap](https://img.shields.io/badge/Bootstrap-5.3-7952B3?style=flat-square&logo=bootstrap&logoColor=white)](https://getbootstrap.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981?style=flat-square)](LICENSE)

[Özellikler](#özellikler) •
[Mimari](#mimari) •
[Kurulum](#kurulum) •
[Roller](#kullanıcı-rolleri-ve-yetkiler) •
[İş Kuralları](#iş-kuralları-ve-parametreler) •
[Güvenlik](#güvenlik-ve-kişisel-verilerin-korunması) •
[Test](#test-senaryoları)

</div>

---

## İçindekiler

- [Proje Hakkında](#proje-hakkında)
- [Özellikler](#özellikler)
- [Mimari](#mimari)
- [Veritabanı Tasarımı](#veritabanı-tasarımı)
- [Kullanıcı Rolleri ve Yetkiler](#kullanıcı-rolleri-ve-yetkiler)
- [İş Kuralları ve Parametreler](#iş-kuralları-ve-parametreler)
- [Kurulum](#kurulum)
- [Yapılandırma](#yapılandırma)
- [Güvenlik ve Kişisel Verilerin Korunması](#güvenlik-ve-kişisel-verilerin-korunması)
- [Yedekleme ve Geri Yükleme](#yedekleme-ve-geri-yükleme)
- [Test Senaryoları](#test-senaryoları)
- [Proje Yapısı](#proje-yapısı)
- [Bilinen Sınırlamalar ve Yol Haritası](#bilinen-sınırlamalar-ve-yol-haritası)
- [Lisans](#lisans)

---

## Proje Hakkında

Fakültelerde İŞKUR Gençlik Programı süreçleri çoğunlukla kâğıt çizelgeler, imza föyleri ve elle tutulan izin listeleriyle yürütülür. Bu durum ay sonu puantajında hata riskini artırır, geçmiş dönem kayıtlarına erişimi zorlaştırır ve izin hakkı takibini kişilere bağımlı hâle getirir.

Bu proje, söz konusu süreçleri ilişkisel bir veritabanı üzerinde dijitalleştirir:

- Dekanlık, fakülte sekreterliği, bölüm başkanlığı (başkan ve yardımcıları), danışman öğretim elemanı ve öğrenci için **rol tabanlı ayrı ekranlar** sunar.
- Tüm kayıtları **yıl / ay bazında ayrıştırarak** saklar; geçmiş dönemler silinmez ve üzerine yazılmaz.
- İzin hakkı, devamsızlık ve çalışma saatlerini **otomatik hesaplar**, sınıra yaklaşan öğrenciler için uyarı üretir.
- Nihai idari kararları (izin onayı, ilişik kesme) **yetkili kullanıcıya bırakır**; sistem yalnızca hesaplar ve uyarır.

---

## Özellikler

### Öğrenci Kayıt ve Profil
- Programdan onay alan öğrenci için ilk giriş ekranından **öz-kayıt**: ad-soyad, T.C. kimlik no, IBAN, bölüm, öğrenci no, iletişim bilgileri, kayıt yılı.
- Görev birimi dekanlık, danışman bölüm başkanlığı tarafından sonradan atanır ve profilde görüntülenir.
- Programa katılım dönemleri (`ProgramPeriods`) ayrı tutulur; farklı dönemlerde katılan öğrencinin geçmişi korunur.

### Çoklu Rol ve Bölüm Yöneticileri
- Bir öğretim elemanı aynı zamanda **bölüm başkanı** veya **bölüm başkan yardımcısı** olabilir; tek hesapla giriş yapar ve üst çubuktaki **Rol Değiştir** menüsünden geçiş yapar.
- Her rolde farklı ekran, veri kapsamı ve yetkiler açılır; rol geçişleri denetim kaydına yazılır.
- Bölüm başkanını Dekanlık / Sekreterlik; yardımcıları Dekanlık / Sekreterlik veya bölümün başkanı belirler. Adaylar yalnızca o bölümün öğretim elemanlarıdır.
- Bir bölümde aynı anda bir başkan ve en fazla iki yardımcı bulunur; biten görevler tarihçede saklanır (`DepartmentManagers`).

### Aylık Çalışma Planı
- 7 sütunlu, renk kodlu takvim:

  | Renk | Anlamı |
  | :--- | :--- |
  | Yeşil | Seçilmiş çalışma günü (tam gün veya yarım gün) |
  | Sarı | Ders bulunan / açıklama gerektiren gün (not zorunlu) |
  | Kırmızı | Hafta sonu veya resmî tatil (seçilemez) |
  | Gri | Henüz belirlenmemiş gün |

- Haftada **en az 1, en fazla 3 gün** kuralı; vize/final dönemindeki günler isteğe bağlı olarak plan dışı bırakılabilir.
- **Tam gün (7,5 saat)** ve **yarım gün (öğleden önce / öğleden sonra, 3,75 saat)** seçenekleri.
- Plan girişi yalnızca belirlenen dönemde açıktır; geçmiş aylara ait planlar değiştirilemez.
- Plan onay durumu, onaylayan kullanıcı ve değişiklik tarihi kayıt altındadır.

### Dinamik Karekod ile Devam Takibi
- Yetkili terminalinde **30 saniyede bir yenilenen**, gizli anahtarlı HMAC tabanlı kod (`ISK-XXXXXX`).
- Kod yalnızca yetkili kullanıcıların ekranında görünür; öğrenci kendi hesabıyla giriş yapıp kodu okutur.
- Sistem; öğrenciyi, tarihi, kodun geçerlilik penceresini, öğrencinin o günkü planını ve onaylı izin durumunu kontrol eder.
- Aynı gün için mükerrer kayıt engellenir; devam kaydı ilgili plan günüyle ilişkilendirilir.
- Hatalı kayıtların düzeltilmesinde **düzeltme nedeni, düzeltmeyi yapan kullanıcı, tarih ve ilk giriş saati** saklanır.

### İzin ve Devamsızlık
- Sağlık raporu, sınav/ders mazereti ve idari/kişisel mazeret türlerinde izin talebi.
- Hafta sonu ve resmî tatiller hariç **otomatik iş günü hesabı**; onay bekleyen talepler kalan hak hesabına dahil edilir.
- Çakışan talepler ve yalnızca tatile denk gelen talepler engellenir.
- `Bekliyor → Onaylandı / Reddedildi` akışı; her durum değişikliği `LeaveRequestHistory` tablosunda saklanır.
- Sağlık raporu istisnası parametriktir (izin hakkından düşülüp düşülmeyeceği ayarlanabilir).
- Devamsızlık bildirim zinciri: **Danışman → Bölüm Başkanlığı → Dekanlık**.

### Görev ve Danışman Değerlendirmesi
- Öğrenciye hedef tarihli görev atama, "Tamamlandı / Tamamlanmadı" işaretleme.
- Değerlendirme notları ve durum değişiklikleri tarih damgasıyla birikimli olarak saklanır.

### Raporlama ve Dışa Aktarma
Çok kriterli filtreleme (yıl, ay, bölüm, danışman, öğrenci, program tarihleri, aktif/pasif, izin riski, görev durumu) ve UTF-8 BOM destekli **Excel / CSV** çıktısı ile 11 rapor şablonu:

| # | Rapor | # | Rapor |
| :-: | :--- | :-: | :--- |
| 1 | Öğrenci bazında aylık çalışma | 7 | İzin ve devamsızlık |
| 2 | Bölüm bazında aylık çalışma | 8 | Danışman bazında öğrenci ve görev |
| 3 | Fakülte genelinde aylık çalışma | 9 | Aktif ve pasif öğrenciler |
| 4 | Öğrenci bazında yıllık çalışma | 10 | İzin hakkı sınırına yaklaşanlar |
| 5 | Planlanan / gerçekleşen gün karşılaştırması | 11 | İlişik kesme değerlendirmesi gerekenler |
| 6 | Toplam çalışma saati | | |

Aylık dökümde T.C. kimlik no, ad-soyad, IBAN, bölüm, çalıştığı birim, ilgili ay/yıl, planlanan ve gerçekleşen günler, toplam çalışma saati ve dönemdeki izinli gün sayısı yer alır.

---

## Mimari

| Katman | Teknoloji |
| :--- | :--- |
| Sunum | ASP.NET Core MVC (Razor Views), Bootstrap 5.3, Bootstrap Icons, Vanilla JS |
| Uygulama | Controller tabanlı iş mantığı, oturum (Session) ile rol yönetimi |
| Veri Erişimi | Entity Framework Core 10 (SQL Server sağlayıcısı) |
| Veritabanı | Microsoft SQL Server Express (`IskurOtomasyonDB`) |
| Güvenlik | SHA-256 parola özeti, HMAC-SHA256 dinamik karekod, anti-forgery (CSRF), hesap kilitleme |

```mermaid
flowchart LR
    U[Kullanıcı / Tarayıcı] -->|HTTPS| C[MVC Controllers]
    C --> A[AccountController<br/>Giriş, rol değişimi, öz-kayıt]
    C --> S[StudentController<br/>Plan, QR yoklama, izin]
    C --> M[AdminController<br/>Yönetim, onay, rapor, yedek]
    A & S & M --> R[SystemRulesAndSecurity<br/>İş kuralları ve parametreler]
    A & S & M --> D[(AppDbContext / EF Core)]
    D --> DB[(SQL Server<br/>IskurOtomasyonDB)]
    R -->|SystemSettings| DB
```

---

## Veritabanı Tasarımı

Veritabanı; benzersizlik kısıtları (`UX_WorkPlans_Student_Year_Month`, `UX_Attendances_Student_Date`, `UX_WorkPlanDays_Plan_Date`, `UX_DepartmentManagers_ActiveChair`), kontrol kısıtları (T.C. kimlik no biçimi, ay aralığı, izin tarih sırası) ve geçmiş kayıt koruması gözetilerek tasarlanmıştır. Kurulum betiği **idempotenttir**: hem sıfırdan kurulum hem de mevcut veritabanının güncellenmesi için tekrar tekrar çalıştırılabilir.

```mermaid
erDiagram
    Roles ||--o{ Users : "RoleId"
    Departments ||--o{ DepartmentManagers : "DepartmentId"
    Users ||--o{ DepartmentManagers : "UserId"
    Departments ||--o{ Advisors : "DepartmentId"
    Departments ||--o{ Students : "DepartmentId"
    Units ||--o{ Students : "UnitId"
    Users ||--o| Advisors : "UserId"
    Users ||--o| Students : "UserId"
    Students ||--o{ AdvisorAssignments : "StudentId"
    Advisors ||--o{ AdvisorAssignments : "AdvisorId"
    Students ||--o{ ProgramPeriods : "StudentId"
    Students ||--o{ WorkPlans : "StudentId"
    WorkPlans ||--o{ WorkPlanDays : "WorkPlanId"
    Students ||--o{ Attendances : "StudentId"
    WorkPlanDays ||--o{ Attendances : "WorkPlanDayId"
    Students ||--o{ LeaveRequests : "StudentId"
    LeaveRequests ||--o{ LeaveRequestHistory : "LeaveRequestId"
    Students ||--o{ Tasks : "StudentId"
    Advisors ||--o{ Tasks : "AdvisorId"
    Users ||--o{ AuditLogs : "UserId"
```

Ek tablolar: `SystemSettings` (parametreler), `Holidays` (resmî tatiller), `ExamPeriods` (vize/final dönemleri).

---

## Kullanıcı Rolleri ve Yetkiler

| Yetki | Dekanlık | Fakülte Sekreterliği | Bölüm Başkanı / Yardımcısı | Danışman | Öğrenci |
| :--- | :-: | :-: | :-: | :-: | :-: |
| Veri kapsamı | Tüm fakülte | Tüm fakülte | Kendi bölümü | Atanan öğrenciler | Yalnızca kendisi |
| Öğrenci kaydı oluşturma | ✓ | ✓ | ✓ (kendi bölümü) | – | Öz-kayıt |
| Birim ataması | ✓ | ✓ | – | – | – |
| Danışman ataması | ✓ | ✓ | ✓ (kendi bölümü) | – | – |
| Çalışma planı onayı | ✓ | ✓ | ✓ | ✓ | – |
| İzin talebi onay / ret | ✓ | ✓ | – | – | Talep oluşturur |
| Devamsızlık bildirimi | ✓ | ✓ | Dekanlığa sevk eder | Oluşturur | – |
| Görev atama / değerlendirme | ✓ | ✓ | ✓ | ✓ | Görüntüler |
| Devam kaydı düzeltme | ✓ | ✓ | ✓ | ✓ | – |
| İlişik kesme / yeniden aktifleştirme | ✓ | ✓ | – | – | – |
| Parametreler, bölüm/birim/danışman tanımı | ✓ | ✓ | – | – | – |
| Bölüm başkanı / yardımcısı belirleme | ✓ | ✓ | Yalnızca başkan, yardımcıları | – | – |
| Rapor ve CSV dışa aktarma | ✓ | ✓ | ✓ (kendi bölümü) | ✓ (kendi öğrencileri) | – |
| Veritabanı yedeği | ✓ | ✓ | – | – | – |

Yetki sınırları yalnızca arayüzde değil, **her sunucu işleminde** ayrıca denetlenir. Kullanıcının rolleri veritabanından hesaplanır; görevi sona eren bölüm yöneticisi, oturumu açık olsa bile bu yetkiyi hemen kaybeder.

---

## İş Kuralları ve Parametreler

Kurallar `SystemSettings` tablosunda tutulur ve **kod değiştirmeden** güncellenebilir. İzin hakkı ve uyarı eşiği yönetim panelinden de değiştirilebilir.

| Anahtar | Varsayılan | Açıklama |
| :--- | :-: | :--- |
| `LeaveQuota` | 10 | Öğrenci başına toplam izin hakkı (gün) |
| `LeaveWarningThreshold` | 7 | Bu gün sayısına ulaşınca izin hakkı uyarısı verilir |
| `HealthReportCountsTowardQuota` | 0 | 1: sağlık raporu izin hakkından düşer, 0: düşmez |
| `AbsenceReviewThreshold` | 3 | Bu sayıda devamsızlık bildirimi ilişik kesme değerlendirmesine düşer |
| `FullDayHours` / `HalfDayHours` | 7.5 / 3.75 | Tam gün ve yarım gün çalışma saati |
| `MinDaysPerWeek` / `MaxDaysPerWeek` | 1 / 3 | Haftalık çalışma günü sınırları |
| `PlanDeadlineDay` | 15 | İçinde bulunulan ayın planı en geç bu güne kadar kaydedilip düzeltilebilir |
| `PlanOpenMonthsBefore` | 1 | Plan girişinin kaç ay önceden açılacağı |
| `MaxFailedLogins` / `LockoutMinutes` | 5 / 15 | Hesap kilitleme eşiği ve süresi |

> İzin ve devamsızlık sınırları, sağlık raporu istisnaları ve ilişik kesme koşulları güncel İŞKUR mevzuatına ve üniversitenin uygulama esaslarına göre yetkili birimlerce kesinleştirilmelidir. Yazılım bu kuralları hesaplar ve uyarı üretir; nihai idari kararı kendiliğinden vermez.

---

## Kurulum

### Gereksinimler
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Microsoft SQL Server Express](https://www.microsoft.com/sql-server/sql-server-downloads) (varsayılan örnek: `.\SQLEXPRESS`)
- Visual Studio 2022/2026 veya VS Code

### 1. Depoyu klonlayın
```powershell
git clone https://github.com/BerkeKeklicek/iskur-genclik-otomasyonu.git
cd iskur-genclik-otomasyonu
```

### 2. Veritabanını oluşturun
```powershell
sqlcmd -S .\SQLEXPRESS -f 65001 -i IskurOtomasyon\DatabaseSetup.sql
```
Betik tabloları, kısıtları, rolleri, örnek bölüm/birimleri, 2025–2027 resmî tatillerini, sınav dönemlerini, sistem parametrelerini ve demo kullanıcıları oluşturur.

> **Eski sürümden güncelleme:** Rol değişimi yeni `DepartmentManagers` tablosunu kullanır. Uygulamayı çalıştırmadan önce aynı komutu bir kez daha çalıştırın; mevcut veriler korunur, bölüm başkanı hesapları yeni tabloya aktarılır.

**İsteğe bağlı demo verisi:** 7 öğretim elemanı ve 28 öğrenciyi Ekim 2026 – Ocak 2027 planları, yoklama, izin ve görev kayıtlarıyla ekler. Kişilerin tamamı hayalidir; T.C. kimlik, IBAN ve telefon değerleri bilerek geçersizdir. Tekrar çalıştırıldığında kayıtlar çoğalmaz.
```powershell
sqlcmd -S .\SQLEXPRESS -b -f 65001 -i IskurOtomasyon\DemoVerisi.sql
```

### 3. Uygulamayı çalıştırın
```powershell
dotnet run --project IskurOtomasyon/IskurOtomasyon.csproj
```
Alternatif olarak `IskurOtomasyon.slnx` dosyasını Visual Studio ile açıp **F5** ile başlatabilirsiniz.

### Demo hesapları

Tüm demo hesaplarının şifresi `123456`'dır. Giriş ekranındaki rol rozetleriyle hızlıca seçilebilir.

| Rol | E-posta |
| :--- | :--- |
| Dekanlık | `dekanlik@fakulte.edu.tr` |
| Fakülte Sekreterliği | `sekreterlik@fakulte.edu.tr` |
| Bölüm Başkanı + Öğretim Elemanı (Bilgisayar Müh.) | `bolumbaskani@fakulte.edu.tr` |
| Bölüm Başkanı + Öğretim Elemanı (Elektrik-Elektronik Müh.) | `eem.baskan@fakulte.edu.tr` |
| Öğretim Elemanı + Bölüm Başkan Yardımcısı (Bilgisayar Müh.) | `ahmet.hoca@fakulte.edu.tr` |
| Öğretim Elemanı (tek rol) | `mert.hoca@fakulte.edu.tr` |
| Öğrenci | `ali.yilmaz@ogr.fakulte.edu.tr` |

> Demo hesapları yalnızca geliştirme ve test amaçlıdır. Gerçek kullanımda varsayılan şifreler değiştirilmelidir.

---

## Yapılandırma

`IskurOtomasyon/appsettings.json`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.\\SQLEXPRESS;Database=IskurOtomasyonDB;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
  },
  "Qr": {
    "Secret": "uzun-ve-tahmin-edilemez-bir-anahtar"
  }
}
```

| Ayar | Açıklama |
| :--- | :--- |
| `ConnectionStrings:DefaultConnection` | SQL Server bağlantı dizesi |
| `Qr:Secret` | Dinamik karekod gizli anahtarı. Tanımlanmazsa uygulama her başlangıçta rastgele üretir. Gerçek ortamda kaynak koda değil, ortam değişkenine veya User Secrets'a yazılmalıdır. |

---

## Güvenlik ve Kişisel Verilerin Korunması

Sistem T.C. kimlik no, IBAN ve iletişim bilgileri gibi kişisel veriler içerdiğinden güvenlik tasarımın temel parçasıdır:

- **Rol ve kapsam denetimi:** Her işlemde kullanıcının rolü ve erişebileceği öğrenciler sunucu tarafında yeniden doğrulanır.
- **Veri izolasyonu:** Öğrenci yalnızca kendi kayıtlarını görür; danışman ve bölüm başkanı yalnızca kapsamındaki öğrencilere ait verilere ve dışa aktarımlara erişir.
- **Parola güvenliği:** Parolalar açık metin yerine SHA-256 özeti olarak saklanır; art arda hatalı girişte hesap geçici olarak kilitlenir.
- **CSRF koruması:** Tüm POST formları anti-forgery belirteciyle doğrulanır.
- **Dinamik karekod:** Kod gizli anahtarla üretilir, 30 saniyede geçersiz olur ve öğrenci ekranına gönderilmez.
- **Denetim izi:** Giriş, rol değiştirme, bölüm yöneticisi görevlendirme, kişisel veri güncelleme, onay, düzeltme, dışa aktarma ve yedekleme işlemleri `AuditLogs` tablosuna kaydedilir. Tüm kayıtları yalnızca Dekanlık ve Sekreterlik görür.
- **Veri doğrulama:** T.C. kimlik no, IBAN, telefon ve tarih alanları sunucu tarafında doğrulanır; mükerrer kayıtlar benzersizlik kısıtlarıyla engellenir.

---

## Yedekleme ve Geri Yükleme

Yönetim panelinden JSON biçiminde **veri yedeği** indirilebilir ve yüklenen yedek dosyasının **bütünlüğü doğrulanabilir**. Bu doğrulama mevcut verilerin üzerine yazmaz.

Tam yedekleme ve geri yükleme SQL Server ile yapılır:

```sql
BACKUP DATABASE IskurOtomasyonDB TO DISK = N'IskurOtomasyonDB.bak' WITH INIT;
RESTORE DATABASE IskurOtomasyonDB FROM DISK = N'IskurOtomasyonDB.bak' WITH REPLACE;
```

---

## Test Senaryoları

| No | Senaryo | Beklenen davranış |
| :-: | :--- | :--- |
| TS-01 | Rol bazlı giriş | Her kullanıcı yalnızca yetkili olduğu ekranı ve veri kapsamını görür |
| TS-02 | Öğrenci öz-kaydı | Geçersiz T.C./IBAN/telefon reddedilir; geçerli kayıtta birim ve danışman ataması beklenir |
| TS-03 | Tatil ve hafta sonu | Kırmızı günler plana eklenemez |
| TS-04 | Haftalık 1–3 gün kuralı | 3 günden fazla seçilen hafta ve hiç gün seçilmeyen hafta reddedilir |
| TS-05 | Plan dönemi | Geçmiş aylar ve henüz açılmamış dönemler için plan kaydedilemez |
| TS-06 | Yarım gün saati | Yarım gün çalışılan günler 3,75 saat olarak hesaplanır |
| TS-07 | Dinamik karekod | Hatalı/eski kod, plan dışı gün ve aynı gün ikinci kayıt reddedilir |
| TS-08 | Devam düzeltme | Düzeltme nedeni, düzelten kullanıcı ve ilk saat saklanır |
| TS-09 | İzin kotası | Kalan hakkı aşan, çakışan veya yalnızca tatile denk gelen talep reddedilir; bekleyen talepler kotaya dahildir |
| TS-10 | Sağlık raporu istisnası | Parametreye göre onaylanan sağlık raporu izin hakkından düşülmez |
| TS-11 | Parametre güncelleme | İzin sınırı `SystemSettings` tablosuna kaydedilir ve yeniden başlatmada korunur |
| TS-12 | Yetkisiz erişim | Danışman başka öğrenciye işlem yapamaz; CSRF belirteci olmayan istek reddedilir |
| TS-13 | Hesap kilitleme | 5 hatalı girişten sonra hesap 15 dakika kilitlenir |
| TS-14 | Raporlar | Seçilen rapor türü yetki kapsamındaki öğrencilerle CSV olarak indirilir |
| TS-15 | Arşiv koruması | İlişik kesme ve yeniden aktifleştirmede geçmiş kayıtlar ve katılım dönemleri korunur |
| TS-16 | Rol değişimi | Kullanıcı yalnızca sahip olduğu rollere geçebilir; her rolde kendi ekranını ve veri kapsamını görür |
| TS-17 | Bölüm yöneticisi belirleme | Yetkisiz atama, başka bölümden aday ve üçüncü yardımcı reddedilir; başkan değişince eski yetki hemen kalkar |

---

## Proje Yapısı

```text
iskur-genclik-otomasyonu/
├── IskurOtomasyon.slnx                  # Visual Studio çözüm dosyası
├── IskurOtomasyon/
│   ├── Controllers/
│   │   ├── AccountController.cs         # Giriş, hesap kilitleme, rol değiştirme, öğrenci öz-kaydı
│   │   ├── StudentController.cs         # Çalışma planı, karekod yoklama, izin talepleri
│   │   ├── AdminController.cs           # Yönetim paneli, onaylar, raporlar, yedekleme
│   │   └── HomeController.cs
│   ├── Models/
│   │   ├── AppDbContext.cs              # EF Core varlıkları ve iş kuralları (SystemRulesAndSecurity)
│   │   └── UserRoles.cs                 # Çoklu rol hesaplama ve rol geçişi
│   ├── Views/
│   │   ├── Account/Login.cshtml         # Giriş ve öğrenci başvuru ekranı
│   │   ├── Student/Index.cshtml         # Öğrenci paneli ve renkli takvim
│   │   └── Admin/Index.cshtml           # Rol bazlı yönetim paneli
│   ├── wwwroot/                         # CSS, JS ve statik dosyalar
│   ├── DatabaseSetup.sql                # İdempotent veritabanı kurulum betiği
│   ├── DemoVerisi.sql                   # İsteğe bağlı sentetik demo verisi
│   ├── Program.cs                       # Servis yapılandırması ve başlangıç
│   └── appsettings.json                 # Bağlantı dizesi ve uygulama ayarları
├── LICENSE
└── README.md
```

---

## Bilinen Sınırlamalar ve Yol Haritası

- Ders programı otomatik alınmaz; ders çakışması kontrolü öğrenci beyanına dayanır.
- Resmî tatiller 2025–2027 için tanımlıdır; sonraki yıllar `Holidays` tablosuna ve kurallara eklenmelidir.
- Parolalar tuzsuz SHA-256 ile özetlenir; üretim ortamı için PBKDF2 / ASP.NET Core Identity'ye geçiş önerilir.
- Karekod kamera ile okutma yerine kod girişiyle doğrulanır; mobil kamera entegrasyonu planlanmaktadır.
- Raporlar CSV olarak dışa aktarılır; doğrudan `.xlsx` ve PDF çıktı desteği eklenebilir.

---

## Lisans

Bu proje [MIT Lisansı](LICENSE) ile lisanslanmıştır.

<div align="center">
<sub>Geliştiren: <b>Şükrü Berke Keklicek</b> • 2026</sub>
</div>
