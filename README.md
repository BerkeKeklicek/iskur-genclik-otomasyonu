<div align="center">

# 🏛️ Teknoloji Fakültesi — İŞKUR Gençlik Programı Otomasyonu

**Üniversite bünyesinde İŞKUR Gençlik Programı kapsamında görev alan öğrencilerin çalışma planlaması, dinamik karekodlu (30 sn) devam takibi, parametrik izin yönetimi, görevlendirme ve resmi puantaj süreçlerini tek merkezden yöneten kurumsal web otomasyonu.**

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core-MVC-0078D4?style=for-the-badge&logo=dotnet&logoColor=white)](https://learn.microsoft.com/aspnet/core/)
[![Entity Framework Core](https://img.shields.io/badge/EF_Core-10.0-68217A?style=for-the-badge)](https://learn.microsoft.com/ef/core/)
[![SQL Server](https://img.shields.io/badge/SQL_Server-Express-CC2927?style=for-the-badge&logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/sql-server/)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981?style=for-the-badge)](LICENSE)

</div>

---

## 📌 Proje Hakkında

**İŞKUR Gençlik Programı Otomasyonu**, fakülte yönetimi, bölüm başkanlıkları, danışman öğretim elemanları ve program kapsamında çalışan öğrenciler arasındaki tüm idari ve operasyonel iş akışlarını dijitalleştirmek amacıyla geliştirilmiştir.

Kağıt üzerinde takip edilen aylık çalışma çizelgeleri, manuel imza föyleri, izin kotası takibi ve ay sonu puantaj hesaplamaları; **rol bazlı erişim kontrolü (RBAC)**, **30 saniyede bir yenilenen TOTP tabanlı dinamik karekod yoklama sistemi** ve **11 farklı resmi rapor şablonu** ile hatasız ve denetlenebilir bir yapıya kavuşturulmuştur.

---

## ✨ Öne Çıkan Özellikler

### 🗓️ Renk Kodlu Aylık Çalışma Planı Takvimi
- **7 sütunlu etkileşimli takvim:**
  - 🟢 **Yeşil:** Seçilen çalışma günleri (`Tam Gün: 7.5 saat` / `Yarım Gün: Öğleden Önce veya Öğleden Sonra: 3.75 saat`)
  - 🟡 **Sarı:** Ders çakışması veya özel açıklama gerektiren günler (açıklama notu zorunlu)
  - 🔴 **Kırmızı:** Hafta sonları ile 2025–2027 ulusal ve dinî resmî tatiller (seçime kilitli)
  - ⚪ **Gri:** Çalışma planına dahil edilmeyen iş günleri
- Hem istemci (JS) hem sunucu (C#) tarafında **haftalık en az 1, en fazla 3 gün** kuralı doğrulaması.

### 📱 30 Saniyelik Dinamik Karekod (TOTP) ile Devam Takibi
- Her **30 saniyede bir** kriptografik olarak yenilenen (`ISK-XXXXXX`) canlı doğrulama kodu ve geri sayım göstergesi.
- Süresi geçmiş eski kodların ve aynı gün içinde mükerrer yoklama kayıtlarının otomatik engellenmesi.
- Yetkili tarafından yapılan manuel yoklama veya hatalı kayıt düzeltmelerinde **düzeltme gerekçesi ve işlemi yapan kullanıcı bilgisinin** denetim izine (`AuditLogs`) işlenmesi.

### 🧾 Parametrik İzin Yönetimi (10 Gün Kotası)
- `Sağlık Raporu`, `Sınav İzni`, `İdari İzin` ve `Mazeret İzni` türlerinde çevrimiçi talep oluşturma.
- Dekanlık/Sekreterlik onayıyla birlikte hafta sonu ve resmî tatiller hariç **otomatik iş günü hesaplama** ve öğrenci izin kotasından (`UsedLeaveDays`) otomatik düşüm.
- **Kod değiştirmeden** yönetim panelinden güncellenebilen parametrik izin hakkı sınırı ve risk uyarı eşiği.

### 🧭 Görevlendirme, Değerlendirme ve Devamsızlık Bildirim Zinciri
- Danışman öğretim elemanlarının öğrencilerine hedef tarihli görev tanımlaması ve tarih damgalı değerlendirme geçmişi tutması.
- Hiyerarşik devamsızlık bildirim süreci: **Danışman → Bölüm Başkanlığı İncelemesi → Dekanlığa Sevk**.

### 📊 11 Hazır Resmi Rapor Şablonu & Excel/CSV Puantaj Çıktısı
Tek tıkla UTF-8 BOM destekli (Türkçe karakter uyumlu) **Excel / CSV** dışa aktarma ve resmi yazdırma (`window.print()`):
1. Öğrenci bazında aylık çalışma raporu
2. Bölüm bazında aylık çalışma raporu
3. Fakülte genelinde aylık çalışma raporu
4. Öğrenci bazında yıllık çalışma raporu
5. Planlanan ve gerçekleşen çalışma günleri karşılaştırması
6. Toplam çalışma saati raporu
7. İzin ve devamsızlık raporu
8. Danışman bazında öğrenci ve görev raporu
9. Aktif ve pasif öğrenciler listesi
10. İzin hakkı sınırına yaklaşan öğrenciler listesi
11. İlişik kesme değerlendirmesi gerektiren durumlar listesi

### 🔐 Güvenlik, Arşiv Koruması ve Veritabanı Yedekleme
- Parolaların açık metin yerine **SHA-256** özet fonksiyonuyla saklanması.
- Danışman değişikliği veya programdan ilişik kesme durumlarında **geçmiş çalışma, yoklama ve danışmanlık kayıtlarının silinmeden arşivde korunması**.
- Tüm kritik işlemlerin `AuditLogs` tablosunda kayıt altına alınması.
- Yönetim panelinden tek tıkla tam **JSON Veritabanı Yedeği Alma** ve **Yedekten Geri Yükleme / Bütünlük Doğrulama**.

---

## 👥 Kullanıcı Rolleri ve Yetki Matrisi

| Rol | E-Posta (Demo) | Şifre | Yetki ve Veri Erişim Kapsamı |
| :--- | :--- | :---: | :--- |
| **Dekanlık** | `dekanlik@fakulte.edu.tr` | `123456` | Fakülte geneli tüm veriler, birim ataması, izin onayı, ilişik kesme, parametrik ayarlar, 11 rapor ve DB yedekleme/geri yükleme |
| **Fakülte Sekreterliği** | `sekreterlik@fakulte.edu.tr` | `123456` | İdari takip, birim/bölüm/danışman tanımlama, izin onaylama, aylık/yıllık resmi puantaj ve Excel/CSV dışa aktarma |
| **Bölüm Başkanlığı** | `bolumbaskani@fakulte.edu.tr` | `123456` | **Yalnızca kendi bölümündeki** öğrenciler, danışman atama, çalışma planı onayı, devamsızlık bildirimlerini Dekanlığa sevk etme |
| **Danışman Öğr. Elemanı** | `ahmet.hoca@fakulte.edu.tr` | `123456` | **Yalnızca kendisine atanmış** öğrenciler, görev atama, değerlendirme notu, plan onayı, devamsızlık bildirimi oluşturma |
| **İŞKUR Öğrencisi** | `ali.yilmaz@ogr.fakulte.edu.tr` | `123456` | Renkli takvimden çalışma planı hazırlama, 30 sn dinamik karekod ile yoklama verme, izin talebi ve görev takibi |

> 💡 Giriş ekranında yer alan **tek tıkla demo rol seçici rozetler** sayesinde tüm roller şifre yazmaya gerek kalmadan hızlıca test edilebilir. Ayrıca yeni kurada çıkan öğrenciler için giriş ekranında **Yeni Öğrenci Başvuru / Kayıt** penceresi mevcuttur.

---

## 🗄️ Veritabanı Mimarisi (ER Şeması)

Veritabanı (`IskurOtomasyonDB`) ilişkisel bütünlük, benzersizlik kısıtları (`UX_Attendances_Student_Date`, `UX_WorkPlans_Student_Year_Month`) ve geçmiş dönem arşivlemesi gözetilerek tasarlanmıştır:

```mermaid
erDiagram
    Roles ||--o{ Users : "RoleId"
    Departments ||--o{ Advisors : "DepartmentId"
    Departments ||--o{ Students : "DepartmentId"
    Units ||--o{ Students : "UnitId"
    Users ||--o| Advisors : "UserId"
    Users ||--o| Students : "UserId"
    Students ||--o{ AdvisorAssignments : "StudentId"
    Advisors ||--o{ AdvisorAssignments : "AdvisorId"
    Students ||--o{ WorkPlans : "StudentId"
    WorkPlans ||--o{ WorkPlanDays : "WorkPlanId"
    Students ||--o{ Attendances : "StudentId"
    Students ||--o{ LeaveRequests : "StudentId"
    Students ||--o{ Tasks : "StudentId"
    Advisors ||--o{ Tasks : "AdvisorId"
    Users ||--o{ AuditLogs : "UserId"
```

---

## 🏗️ Proje Dizin Yapısı

```text
IskurOtomasyon/
├── IskurOtomasyon.slnx              # Visual Studio çözüm dosyası
├── IskurOtomasyon/
│   ├── Controllers/
│   │   ├── AccountController.cs     # Giriş, SHA-256 doğrulama, öğrenci öz-kayıt
│   │   ├── AdminController.cs       # Yönetim paneli, filtreleme, 11 rapor, DB yedekleme
│   │   ├── StudentController.cs     # Çalışma planı, 30 sn QR yoklama, izin & görevler
│   │   └── HomeController.cs        # Varsayılan yönlendirme
│   ├── Models/
│   │   └── AppDbContext.cs          # EF Core varlıkları, SHA-256, TOTP QR ve tatil kuralları
│   ├── Views/
│   │   ├── Account/Login.cshtml     # Kurumsal giriş ve öğrenci başvuru ekranı
│   │   ├── Admin/Index.cshtml       # Rol bazlı yönetim, puantaj, QR terminal ve denetim paneli
│   │   └── Student/                 # Renkli takvimli öğrenci paneli ve görevler görünümü
│   ├── DatabaseSetup.sql            # İdempotent SQL Server kurulum ve örnek veri betiği
│   ├── Program.cs                   # Uygulama başlangıç ve oturum yapılandırması
│   └── appsettings.json             # Veritabanı bağlantı dizesi yapılandırması
├── LICENSE                          # MIT Lisansı
└── README.md
```

---

## 🚀 Kurulum ve Çalıştırma

### Gereksinimler
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Microsoft SQL Server Express](https://www.microsoft.com/sql-server/sql-server-downloads) (`.\SQLEXPRESS`)
- Visual Studio 2022/2026 veya VS Code

### Adım 1: Depoyu Klonlayın
```bash
git clone https://github.com/BerkeKeklicek/iskur-genclik-otomasyonu.git
cd iskur-genclik-otomasyonu
```

### Adım 2: Veritabanını Kurun
`IskurOtomasyon/DatabaseSetup.sql` betiğini SQL Server Management Studio (SSMS) üzerinden veya komut satırından çalıştırın:
```powershell
sqlcmd -S .\SQLEXPRESS -f 65001 -i IskurOtomasyon\DatabaseSetup.sql
```
> Farklı bir SQL Server örneği kullanıyorsanız `IskurOtomasyon/appsettings.json` içindeki `DefaultConnection` dizesini güncelleyebilirsiniz.

### Adım 3: Uygulamayı Derleyin ve Başlatın
```powershell
dotnet build IskurOtomasyon/IskurOtomasyon.csproj
dotnet run --project IskurOtomasyon/IskurOtomasyon.csproj
```
Alternatif olarak `IskurOtomasyon.slnx` dosyasını Visual Studio ile açıp **F5** tuşuyla doğrudan çalıştırabilirsiniz.

---

## ✅ Test ve Doğrulama Senaryoları

| Test No | Senaryo | Beklenen Davranış | Durum |
| :---: | :--- | :--- | :---: |
| **TS-01** | Rol bazlı oturum açma ve SHA-256 doğrulama | Her kullanıcı yalnızca yetkili olduğu kapsamı görür; yetkisiz erişimler engellenir | ✅ |
| **TS-02** | Yeni öğrenci öz-kayıt (`RegisterStudent`) | Öğrenci kaydolur; Birim ve Danışman sonradan atanmak üzere sisteme düşer | ✅ |
| **TS-03** | Hafta sonu / resmî tatil seçim engeli | Kırmızı günler kilitlidir; plan içine eklenemez | ✅ |
| **TS-04** | Haftalık 1–3 gün çalışma sınırı | Aynı haftada 3 günden fazla seçim istemci ve sunucu tarafında reddedilir | ✅ |
| **TS-05** | Tam gün (`7.5s`) / Yarım gün (`3.75s`) & Sarı gün notu | Saatler otomatik hesaplanır; ders uyarılı sarı günlerde not zorunludur | ✅ |
| **TS-06** | 30 sn dinamik karekod (`ISK-XXXXXX`) yoklama | Aktif pencere kodu onaylanır; eski kod ve aynı gün mükerrer yoklama reddedilir | ✅ |
| **TS-07** | Yetkili manuel yoklama düzeltme | Düzeltme gerekçesi ve yetkili kullanıcı `AuditLogs` kaydına işlenir | ✅ |
| **TS-08** | İzin talebi onayı ve otomatik kota düşümü | Onaylanan iş günleri `UsedLeaveDays` alanına eklenir | ✅ |
| **TS-09** | Parametrik izin sınırı güncelleme | 10 gün kotası ve uyarı eşiği kod değiştirmeden güncellenir | ✅ |
| **TS-10** | Görevlendirme ve devamsızlık zinciri | Değerlendirmeler tarihçeli saklanır; devamsızlık Bölüm Başkanı → Dekanlık hattında ilerler | ✅ |
| **TS-11** | 11 rapor şablonu ve Excel/CSV çıktısı | Seçili rapor türü UTF-8 BOM CSV olarak indirilir | ✅ |
| **TS-12** | Arşiv koruması ve DB yedekleme/geri yükleme | Geçmiş kayıtlar silinmez; `.json` yedek indirilir ve doğrulamayla geri yüklenir | ✅ |

---

## 📄 Lisans

Bu proje [MIT Lisansı](LICENSE) altında lisanslanmıştır.

<div align="center">
<sub>Geliştiren: <b>Şükrü Berke Keklicek</b> • 2026</sub>
</div>
