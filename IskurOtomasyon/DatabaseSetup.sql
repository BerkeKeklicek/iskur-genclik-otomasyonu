-- =====================================================================================
-- TEKNOLOJİ FAKÜLTESİ İŞKUR OTOMASYONU - TAM SÜRÜM VERİTABANI BETİĞİ (İDEMPOTENT)
-- Hem sıfırdan kurulum hem de mevcut veritabanını güncelleme için tekrar tekrar çalıştırılabilir.
-- Çalıştırma: sqlcmd -S .\SQLEXPRESS -f 65001 -i DatabaseSetup.sql
-- =====================================================================================

IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'IskurOtomasyonDB')
    CREATE DATABASE IskurOtomasyonDB;
GO
USE IskurOtomasyonDB;
GO
-- sqlcmd varsayılan olarak kapalı başlatır; filtreli benzersiz indeksler için açık olmalıdır
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- ============================== 1. TEMEL TABLOLAR ====================================
IF OBJECT_ID('Roles') IS NULL
CREATE TABLE Roles (
    RoleId INT IDENTITY(1,1) PRIMARY KEY,
    RoleName NVARCHAR(50) NOT NULL UNIQUE
);

IF OBJECT_ID('Departments') IS NULL
CREATE TABLE Departments (
    DepartmentId INT IDENTITY(1,1) PRIMARY KEY,
    DepartmentName NVARCHAR(100) NOT NULL
);

IF OBJECT_ID('Units') IS NULL
CREATE TABLE Units (
    UnitId INT IDENTITY(1,1) PRIMARY KEY,
    UnitName NVARCHAR(100) NOT NULL
);

IF OBJECT_ID('Users') IS NULL
CREATE TABLE Users (
    UserId INT IDENTITY(1,1) PRIMARY KEY,
    RoleId INT NOT NULL FOREIGN KEY REFERENCES Roles(RoleId),
    Email NVARCHAR(150) NOT NULL UNIQUE,
    PasswordHash NVARCHAR(255) NOT NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);

IF OBJECT_ID('Advisors') IS NULL
CREATE TABLE Advisors (
    AdvisorId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    DepartmentId INT NOT NULL FOREIGN KEY REFERENCES Departments(DepartmentId),
    Title NVARCHAR(50) NULL,
    FullName NVARCHAR(100) NOT NULL
);

IF OBJECT_ID('Students') IS NULL
CREATE TABLE Students (
    StudentId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    DepartmentId INT NOT NULL FOREIGN KEY REFERENCES Departments(DepartmentId),
    UnitId INT NULL FOREIGN KEY REFERENCES Units(UnitId),
    TcNo CHAR(11) NOT NULL UNIQUE,
    StudentNumber NVARCHAR(20) NOT NULL UNIQUE,
    FirstName NVARCHAR(50) NOT NULL,
    LastName NVARCHAR(50) NOT NULL,
    Iban NVARCHAR(50) NOT NULL,
    PhoneNumber NVARCHAR(30) NOT NULL,
    RegistrationYear INT NOT NULL,
    StartDate DATE NOT NULL,
    EndDate DATE NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    TotalLeaveEntitlement INT NOT NULL DEFAULT 10,
    UsedLeaveDays INT NOT NULL DEFAULT 0
);

IF OBJECT_ID('AdvisorAssignments') IS NULL
CREATE TABLE AdvisorAssignments (
    AssignmentId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    AdvisorId INT NOT NULL FOREIGN KEY REFERENCES Advisors(AdvisorId),
    AssignedDate DATETIME NOT NULL DEFAULT GETDATE(),
    IsActive BIT NOT NULL DEFAULT 1
);

IF OBJECT_ID('WorkPlans') IS NULL
CREATE TABLE WorkPlans (
    WorkPlanId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    Year INT NOT NULL,
    Month INT NOT NULL,
    Status NVARCHAR(50) NOT NULL DEFAULT 'Taslak',
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    UpdatedAt DATETIME NULL
);

IF OBJECT_ID('WorkPlanDays') IS NULL
CREATE TABLE WorkPlanDays (
    WorkPlanDayId INT IDENTITY(1,1) PRIMARY KEY,
    WorkPlanId INT NOT NULL FOREIGN KEY REFERENCES WorkPlans(WorkPlanId) ON DELETE CASCADE,
    WorkDate DATE NOT NULL,
    IsHalfDay BIT NOT NULL DEFAULT 0,
    HalfDaySlot NVARCHAR(50) NULL,
    ReasonNote NVARCHAR(500) NULL
);

IF OBJECT_ID('LeaveRequests') IS NULL
CREATE TABLE LeaveRequests (
    LeaveRequestId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    StartDate DATE NOT NULL,
    EndDate DATE NOT NULL,
    LeaveType NVARCHAR(100) NOT NULL,
    Reason NVARCHAR(500) NOT NULL,
    Status NVARCHAR(50) NOT NULL DEFAULT 'Bekliyor',
    RequestedAt DATETIME NOT NULL DEFAULT GETDATE(),
    ApprovedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId),
    ApprovalDate DATETIME NULL
);

IF OBJECT_ID('Attendances') IS NULL
CREATE TABLE Attendances (
    AttendanceId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    AttendanceDate DATE NOT NULL,
    CheckInTime TIME NOT NULL,
    VerificationMethod NVARCHAR(100) NULL,
    RecordedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId)
);

IF OBJECT_ID('Tasks') IS NULL
CREATE TABLE Tasks (
    TaskId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    AdvisorId INT NOT NULL FOREIGN KEY REFERENCES Advisors(AdvisorId),
    TaskDescription NVARCHAR(500) NOT NULL,
    AssignedDate DATE NOT NULL DEFAULT GETDATE(),
    DueDate DATE NOT NULL,
    IsCompleted BIT NOT NULL DEFAULT 0,
    AdvisorNote NVARCHAR(500) NULL,
    CompletedDate DATE NULL
);

IF OBJECT_ID('AuditLogs') IS NULL
CREATE TABLE AuditLogs (
    LogId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NULL FOREIGN KEY REFERENCES Users(UserId),
    Action NVARCHAR(200) NOT NULL,
    Details NVARCHAR(MAX) NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);
GO

-- ============================== 2. ALAN GENİŞLETME / YENİ ALANLAR =====================
ALTER TABLE Students ALTER COLUMN PhoneNumber NVARCHAR(30) NOT NULL;
ALTER TABLE Students ALTER COLUMN Iban NVARCHAR(50) NOT NULL;
ALTER TABLE Attendances ALTER COLUMN VerificationMethod NVARCHAR(200) NULL;
ALTER TABLE LeaveRequests ALTER COLUMN LeaveType NVARCHAR(100) NOT NULL;
ALTER TABLE LeaveRequests ALTER COLUMN Status NVARCHAR(50) NOT NULL;
ALTER TABLE LeaveRequests ALTER COLUMN Reason NVARCHAR(1000) NOT NULL;
ALTER TABLE WorkPlans ALTER COLUMN Status NVARCHAR(50) NOT NULL;
ALTER TABLE WorkPlanDays ALTER COLUMN HalfDaySlot NVARCHAR(50) NULL;
ALTER TABLE WorkPlanDays ALTER COLUMN ReasonNote NVARCHAR(500) NULL;
ALTER TABLE Tasks ALTER COLUMN AdvisorNote NVARCHAR(MAX) NULL;
GO

-- Kullanıcı: bölüm başkanının bölümü, hatalı giriş sayacı ve kilitleme (Madde 2.2, 11)
IF COL_LENGTH('Users', 'DepartmentId') IS NULL ALTER TABLE Users ADD DepartmentId INT NULL FOREIGN KEY REFERENCES Departments(DepartmentId);
IF COL_LENGTH('Users', 'FailedLoginCount') IS NULL ALTER TABLE Users ADD FailedLoginCount INT NOT NULL DEFAULT 0;
IF COL_LENGTH('Users', 'LockoutUntil') IS NULL ALTER TABLE Users ADD LockoutUntil DATETIME NULL;
IF COL_LENGTH('Users', 'LastLoginAt') IS NULL ALTER TABLE Users ADD LastLoginAt DATETIME NULL;

-- Çalışma planı onay bilgisi ve revizyon notu (Madde 4)
IF COL_LENGTH('WorkPlans', 'ApprovedByUserId') IS NULL ALTER TABLE WorkPlans ADD ApprovedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId);
IF COL_LENGTH('WorkPlans', 'ApprovedAt') IS NULL ALTER TABLE WorkPlans ADD ApprovedAt DATETIME NULL;
IF COL_LENGTH('WorkPlans', 'ReviewNote') IS NULL ALTER TABLE WorkPlans ADD ReviewNote NVARCHAR(500) NULL;
IF COL_LENGTH('WorkPlans', 'StudentNote') IS NULL ALTER TABLE WorkPlans ADD StudentNote NVARCHAR(500) NULL;

-- İzin: süre (gün/saat), belge, açıklama (Madde 5)
IF COL_LENGTH('LeaveRequests', 'DurationDays') IS NULL ALTER TABLE LeaveRequests ADD DurationDays DECIMAL(5,2) NOT NULL DEFAULT 0;
IF COL_LENGTH('LeaveRequests', 'DurationHours') IS NULL ALTER TABLE LeaveRequests ADD DurationHours DECIMAL(6,2) NOT NULL DEFAULT 0;
IF COL_LENGTH('LeaveRequests', 'Description') IS NULL ALTER TABLE LeaveRequests ADD Description NVARCHAR(500) NULL;
IF COL_LENGTH('LeaveRequests', 'DocumentPath') IS NULL ALTER TABLE LeaveRequests ADD DocumentPath NVARCHAR(300) NULL;
IF COL_LENGTH('LeaveRequests', 'DecisionNote') IS NULL ALTER TABLE LeaveRequests ADD DecisionNote NVARCHAR(500) NULL;

-- Devam: oturum, plan ilişkisi, düzeltme bilgisi (Madde 6)
IF COL_LENGTH('Attendances', 'QrSessionId') IS NULL ALTER TABLE Attendances ADD QrSessionId INT NULL;
IF COL_LENGTH('Attendances', 'WorkPlanDayId') IS NULL ALTER TABLE Attendances ADD WorkPlanDayId INT NULL;
IF COL_LENGTH('Attendances', 'IsCorrected') IS NULL ALTER TABLE Attendances ADD IsCorrected BIT NOT NULL DEFAULT 0;
IF COL_LENGTH('Attendances', 'CorrectionReason') IS NULL ALTER TABLE Attendances ADD CorrectionReason NVARCHAR(300) NULL;
IF COL_LENGTH('Attendances', 'CorrectedByUserId') IS NULL ALTER TABLE Attendances ADD CorrectedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId);
IF COL_LENGTH('Attendances', 'CorrectedAt') IS NULL ALTER TABLE Attendances ADD CorrectedAt DATETIME NULL;
IF COL_LENGTH('Attendances', 'OriginalCheckInTime') IS NULL ALTER TABLE Attendances ADD OriginalCheckInTime TIME NULL;
GO

-- ============================== 3. YENİ TABLOLAR =====================================
-- Sistem parametreleri: 10 gün izin sınırı vb. kod değiştirmeden güncellenir (Madde 5.1)
IF OBJECT_ID('SystemSettings') IS NULL
CREATE TABLE SystemSettings (
    SettingKey NVARCHAR(60) PRIMARY KEY,
    SettingValue NVARCHAR(200) NOT NULL,
    Description NVARCHAR(300) NULL,
    UpdatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    UpdatedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId)
);

-- Resmî tatiller (sabit + dini bayramlar, yarım gün arifeler) (Madde 4.1)
IF OBJECT_ID('Holidays') IS NULL
CREATE TABLE Holidays (
    HolidayId INT IDENTITY(1,1) PRIMARY KEY,
    HolidayDate DATE NOT NULL UNIQUE,
    Name NVARCHAR(120) NOT NULL,
    IsHalfDay BIT NOT NULL DEFAULT 0
);

-- Vize / final dönemleri (Madde 4.1: günler isteğe bağlı plan dışı bırakılabilir)
IF OBJECT_ID('ExamPeriods') IS NULL
CREATE TABLE ExamPeriods (
    ExamPeriodId INT IDENTITY(1,1) PRIMARY KEY,
    Name NVARCHAR(120) NOT NULL,
    StartDate DATE NOT NULL,
    EndDate DATE NOT NULL
);

-- İŞKUR programı katılım dönemleri (Madde 3 & 9)
IF OBJECT_ID('ProgramPeriods') IS NULL
CREATE TABLE ProgramPeriods (
    ProgramPeriodId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    StartDate DATE NOT NULL,
    EndDate DATE NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    EndReason NVARCHAR(500) NULL,
    DecisionByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId),
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);

-- Bölüm başkanı ve başkan yardımcısı görevlendirmeleri. Bir öğretim elemanı aynı hesapla hem danışman hem
-- bölüm yöneticisi olabilir; biten görevler silinmez, EndDate ile kapatılır (Madde 2.2 & 9)
IF OBJECT_ID('DepartmentManagers') IS NULL
CREATE TABLE DepartmentManagers (
    DepartmentManagerId INT IDENTITY(1,1) PRIMARY KEY,
    DepartmentId INT NOT NULL FOREIGN KEY REFERENCES Departments(DepartmentId),
    UserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    ManagerRole NVARCHAR(50) NOT NULL CONSTRAINT CK_DepartmentManagers_Role CHECK (ManagerRole IN (N'BolumBaskani', N'BolumBaskanYardimcisi')),
    StartDate DATETIME NOT NULL DEFAULT GETDATE(),
    EndDate DATETIME NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    AssignedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId)
);

-- Dinamik karekod oturumları: yetkilinin belirlediği gün ve saat aralığı (Madde 6)
IF OBJECT_ID('QrSessions') IS NULL
CREATE TABLE QrSessions (
    QrSessionId INT IDENTITY(1,1) PRIMARY KEY,
    SessionDate DATE NOT NULL,
    StartTime TIME NOT NULL,
    EndTime TIME NOT NULL,
    UnitId INT NULL FOREIGN KEY REFERENCES Units(UnitId),
    SecretKey NVARCHAR(100) NOT NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedByUserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);

-- İzin hareketleri / onay geçmişi (Madde 5 & 9)
IF OBJECT_ID('LeaveRequestHistory') IS NULL
CREATE TABLE LeaveRequestHistory (
    HistoryId INT IDENTITY(1,1) PRIMARY KEY,
    LeaveRequestId INT NOT NULL FOREIGN KEY REFERENCES LeaveRequests(LeaveRequestId),
    OldStatus NVARCHAR(50) NULL,
    NewStatus NVARCHAR(50) NOT NULL,
    DaysEffect DECIMAL(5,2) NOT NULL DEFAULT 0,
    Note NVARCHAR(500) NULL,
    ChangedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId),
    ChangedAt DATETIME NOT NULL DEFAULT GETDATE()
);

-- Görev değerlendirme geçmişi (Madde 2.3 & 8)
IF OBJECT_ID('TaskEvaluations') IS NULL
CREATE TABLE TaskEvaluations (
    EvaluationId INT IDENTITY(1,1) PRIMARY KEY,
    TaskId INT NOT NULL FOREIGN KEY REFERENCES Tasks(TaskId),
    UserId INT NULL FOREIGN KEY REFERENCES Users(UserId),
    Note NVARCHAR(1000) NULL,
    StatusAfter NVARCHAR(30) NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);

-- Öğrenci hakkında danışman açıklama notları (Madde 2.3)
IF OBJECT_ID('StudentNotes') IS NULL
CREATE TABLE StudentNotes (
    NoteId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    AuthorUserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    NoteText NVARCHAR(1000) NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);

-- Devamsızlık bildirimleri: Danışman -> Bölüm Başkanı -> Dekanlık (Madde 2.2, 2.3, 8)
IF OBJECT_ID('AbsenceReports') IS NULL
CREATE TABLE AbsenceReports (
    AbsenceReportId INT IDENTITY(1,1) PRIMARY KEY,
    StudentId INT NOT NULL FOREIGN KEY REFERENCES Students(StudentId),
    AbsenceDate DATE NOT NULL,
    Description NVARCHAR(500) NOT NULL,
    ReportedByUserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    ReportedAt DATETIME NOT NULL DEFAULT GETDATE(),
    Status NVARCHAR(40) NOT NULL DEFAULT 'BolumBaskaninda',
    ChairNote NVARCHAR(500) NULL,
    ForwardedByUserId INT NULL FOREIGN KEY REFERENCES Users(UserId),
    ForwardedAt DATETIME NULL,
    DeanNote NVARCHAR(500) NULL,
    ClosedAt DATETIME NULL
);
GO

-- ============================== 4. İLİŞKİ VE BENZERSİZLİK KISITLARI ====================
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Attendances_QrSessions')
    ALTER TABLE Attendances ADD CONSTRAINT FK_Attendances_QrSessions FOREIGN KEY (QrSessionId) REFERENCES QrSessions(QrSessionId);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Attendances_WorkPlanDays')
    ALTER TABLE Attendances ADD CONSTRAINT FK_Attendances_WorkPlanDays FOREIGN KEY (WorkPlanDayId) REFERENCES WorkPlanDays(WorkPlanDayId) ON DELETE SET NULL;
-- Aynı öğrenci aynı gün birden fazla devam kaydı oluşturamaz (Madde 6)
;WITH DupAtt AS (
    SELECT AttendanceId, ROW_NUMBER() OVER (PARTITION BY StudentId, AttendanceDate ORDER BY AttendanceId) AS rn
    FROM Attendances
)
DELETE FROM DupAtt WHERE rn > 1;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Attendances_Student_Date')
    CREATE UNIQUE INDEX UX_Attendances_Student_Date ON Attendances(StudentId, AttendanceDate);
-- Bir öğrencinin aynı yıl/ay için tek planı olur; önceki aylar korunur (Madde 4 & 9)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_WorkPlans_Student_Year_Month')
    CREATE UNIQUE INDEX UX_WorkPlans_Student_Year_Month ON WorkPlans(StudentId, Year, Month);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_WorkPlanDays_Plan_Date')
    CREATE UNIQUE INDEX UX_WorkPlanDays_Plan_Date ON WorkPlanDays(WorkPlanId, WorkDate);
-- Bir bölümün aynı anda tek başkanı olur; bir kişi aynı anda tek bir yöneticilik görevi üstlenir
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_DepartmentManagers_ActiveChair')
    CREATE UNIQUE INDEX UX_DepartmentManagers_ActiveChair ON DepartmentManagers(DepartmentId) WHERE IsActive = 1 AND ManagerRole = N'BolumBaskani';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_DepartmentManagers_ActiveUser')
    CREATE UNIQUE INDEX UX_DepartmentManagers_ActiveUser ON DepartmentManagers(UserId) WHERE IsActive = 1;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_WorkPlans_Month')
    ALTER TABLE WorkPlans ADD CONSTRAINT CK_WorkPlans_Month CHECK (Month BETWEEN 1 AND 12);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Students_TcNo')
    ALTER TABLE Students ADD CONSTRAINT CK_Students_TcNo CHECK (TcNo NOT LIKE '%[^0-9]%' AND LEN(TcNo) = 11);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Leave_Dates')
    ALTER TABLE LeaveRequests ADD CONSTRAINT CK_Leave_Dates CHECK (EndDate >= StartDate);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Attendances_Date')
    CREATE INDEX IX_Attendances_Date ON Attendances(AttendanceDate);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditLogs_CreatedAt')
    CREATE INDEX IX_AuditLogs_CreatedAt ON AuditLogs(CreatedAt DESC);
GO

-- ============================== 5. BAŞLANGIÇ VERİLERİ =================================
-- Roller
MERGE Roles AS t USING (VALUES (N'Dekanlik'),(N'BolumBaskani'),(N'BolumBaskanYardimcisi'),(N'Danisman'),(N'Ogrenci'),(N'FakulteSekreterligi')) AS s(RoleName)
ON t.RoleName = s.RoleName WHEN NOT MATCHED THEN INSERT (RoleName) VALUES (s.RoleName);

IF NOT EXISTS (SELECT 1 FROM Departments)
    INSERT INTO Departments (DepartmentName) VALUES (N'Bilgisayar Mühendisliği'),(N'Elektrik-Elektronik Mühendisliği'),(N'Makine Mühendisliği'),(N'Mekatronik Mühendisliği');
IF NOT EXISTS (SELECT 1 FROM Units)
    INSERT INTO Units (UnitName) VALUES (N'Fakülte Kütüphanesi'),(N'Bilgisayar Laboratuvarı'),(N'Fakülte Sekreterliği / Öğrenci İşleri'),(N'Bölüm Laboratuvarları');

-- Sistem parametreleri
MERGE SystemSettings AS t USING (VALUES
    (N'LeaveQuota', N'10', N'Öğrenci başına toplam izin hakkı (gün)'),
    (N'LeaveWarningThreshold', N'7', N'Bu gün sayısına ulaşınca izin hakkı uyarısı verilir'),
    (N'HealthReportCountsTowardQuota', N'0', N'1: Sağlık raporu izin hakkından düşer, 0: düşmez (istisna)'),
    (N'AbsenceReviewThreshold', N'3', N'Mazeretsiz devamsızlık bu sayıya ulaşınca ilişik kesme değerlendirme listesine girer'),
    (N'FullDayHours', N'7.5', N'Tam gün çalışma saati'),
    (N'HalfDayHours', N'3.75', N'Yarım gün çalışma saati'),
    (N'MinDaysPerWeek', N'1', N'Haftalık en az çalışma günü'),
    (N'MaxDaysPerWeek', N'3', N'Haftalık en fazla çalışma günü'),
    (N'PlanDeadlineDay', N'15', N'Öğrenci M ayının planını en geç M ayının bu gününe kadar kaydedip düzeltebilir'),
    (N'PlanOpenMonthsBefore', N'1', N'Plan girişi kaç ay önceden açılır'),
    (N'QrSlotSeconds', N'30', N'Dinamik karekod yenilenme süresi (saniye)'),
    (N'MaxFailedLogins', N'5', N'Hesap kilitlenmeden önceki hatalı giriş sayısı'),
    (N'LockoutMinutes', N'15', N'Hesap kilitleme süresi (dakika)')
) AS s(k, v, d) ON t.SettingKey = s.k
WHEN NOT MATCHED THEN INSERT (SettingKey, SettingValue, Description) VALUES (s.k, s.v, s.d);

-- Resmî tatiller 2025-2027 (sabit tatiller + Ramazan ve Kurban Bayramları, arifeler yarım gün)
DECLARE @y INT = 2025;
WHILE @y <= 2027
BEGIN
    INSERT INTO Holidays (HolidayDate, Name, IsHalfDay)
    SELECT d, n, h FROM (VALUES
        (DATEFROMPARTS(@y,1,1),  N'Yılbaşı', 0),
        (DATEFROMPARTS(@y,4,23), N'Ulusal Egemenlik ve Çocuk Bayramı', 0),
        (DATEFROMPARTS(@y,5,1),  N'Emek ve Dayanışma Günü', 0),
        (DATEFROMPARTS(@y,5,19), N'Atatürk''ü Anma, Gençlik ve Spor Bayramı', 0),
        (DATEFROMPARTS(@y,7,15), N'Demokrasi ve Millî Birlik Günü', 0),
        (DATEFROMPARTS(@y,8,30), N'Zafer Bayramı', 0),
        (DATEFROMPARTS(@y,10,28), N'Cumhuriyet Bayramı Arifesi (Yarım Gün)', 1),
        (DATEFROMPARTS(@y,10,29), N'Cumhuriyet Bayramı', 0)
    ) AS x(d, n, h) WHERE NOT EXISTS (SELECT 1 FROM Holidays WHERE HolidayDate = x.d);
    SET @y = @y + 1;
END;

INSERT INTO Holidays (HolidayDate, Name, IsHalfDay)
SELECT d, n, h FROM (VALUES
    ('2025-03-29', N'Ramazan Bayramı Arifesi (Yarım Gün)', 1), ('2025-03-30', N'Ramazan Bayramı 1. Gün', 0), ('2025-03-31', N'Ramazan Bayramı 2. Gün', 0), ('2025-04-01', N'Ramazan Bayramı 3. Gün', 0),
    ('2025-06-05', N'Kurban Bayramı Arifesi (Yarım Gün)', 1), ('2025-06-06', N'Kurban Bayramı 1. Gün', 0), ('2025-06-07', N'Kurban Bayramı 2. Gün', 0), ('2025-06-08', N'Kurban Bayramı 3. Gün', 0), ('2025-06-09', N'Kurban Bayramı 4. Gün', 0),
    ('2026-03-19', N'Ramazan Bayramı Arifesi (Yarım Gün)', 1), ('2026-03-20', N'Ramazan Bayramı 1. Gün', 0), ('2026-03-21', N'Ramazan Bayramı 2. Gün', 0), ('2026-03-22', N'Ramazan Bayramı 3. Gün', 0),
    ('2026-05-26', N'Kurban Bayramı Arifesi (Yarım Gün)', 1), ('2026-05-27', N'Kurban Bayramı 1. Gün', 0), ('2026-05-28', N'Kurban Bayramı 2. Gün', 0), ('2026-05-29', N'Kurban Bayramı 3. Gün', 0), ('2026-05-30', N'Kurban Bayramı 4. Gün', 0),
    ('2027-03-08', N'Ramazan Bayramı Arifesi (Yarım Gün)', 1), ('2027-03-09', N'Ramazan Bayramı 1. Gün', 0), ('2027-03-10', N'Ramazan Bayramı 2. Gün', 0), ('2027-03-11', N'Ramazan Bayramı 3. Gün', 0),
    ('2027-05-15', N'Kurban Bayramı Arifesi (Yarım Gün)', 1), ('2027-05-16', N'Kurban Bayramı 1. Gün', 0), ('2027-05-17', N'Kurban Bayramı 2. Gün', 0), ('2027-05-18', N'Kurban Bayramı 3. Gün', 0), ('2027-05-19', N'Kurban Bayramı 4. Gün', 0)
) AS x(d, n, h) WHERE NOT EXISTS (SELECT 1 FROM Holidays WHERE HolidayDate = x.d);

-- Sınav dönemleri
IF NOT EXISTS (SELECT 1 FROM ExamPeriods)
    INSERT INTO ExamPeriods (Name, StartDate, EndDate) VALUES
        (N'2025-2026 Bahar Vize', '2026-04-06', '2026-04-17'),
        (N'2025-2026 Bahar Final', '2026-06-08', '2026-06-19'),
        (N'2026-2027 Güz Vize', '2026-11-09', '2026-11-20'),
        (N'2026-2027 Güz Final', '2027-01-04', '2027-01-15'),
        (N'2026-2027 Bahar Vize', '2027-04-05', '2027-04-16'),
        (N'2026-2027 Bahar Final', '2027-06-07', '2027-06-18');
GO

-- Varsayılan kullanıcılar (parola: 123456 -> SHA-256)
DECLARE @pw NVARCHAR(255) = N'8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92';
DECLARE @rDekan INT = (SELECT RoleId FROM Roles WHERE RoleName = N'Dekanlik');
DECLARE @rSek INT = (SELECT RoleId FROM Roles WHERE RoleName = N'FakulteSekreterligi');
DECLARE @rBas INT = (SELECT RoleId FROM Roles WHERE RoleName = N'BolumBaskani');
DECLARE @rDan INT = (SELECT RoleId FROM Roles WHERE RoleName = N'Danisman');
DECLARE @rOgr INT = (SELECT RoleId FROM Roles WHERE RoleName = N'Ogrenci');

IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'dekanlik@fakulte.edu.tr')
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rDekan, N'dekanlik@fakulte.edu.tr', @pw);
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'sekreterlik@fakulte.edu.tr')
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rSek, N'sekreterlik@fakulte.edu.tr', @pw);
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'bolumbaskani@fakulte.edu.tr')
    INSERT INTO Users (RoleId, Email, PasswordHash, DepartmentId) VALUES (@rBas, N'bolumbaskani@fakulte.edu.tr', @pw, 1);
UPDATE Users SET DepartmentId = 1 WHERE Email = N'bolumbaskani@fakulte.edu.tr' AND DepartmentId IS NULL;
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'eem.baskan@fakulte.edu.tr')
    INSERT INTO Users (RoleId, Email, PasswordHash, DepartmentId) VALUES (@rBas, N'eem.baskan@fakulte.edu.tr', @pw, 2);

IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'ahmet.hoca@fakulte.edu.tr')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rDan, N'ahmet.hoca@fakulte.edu.tr', @pw);
    INSERT INTO Advisors (UserId, DepartmentId, Title, FullName) VALUES (SCOPE_IDENTITY(), 1, N'Dr. Öğr. Üyesi', N'Ahmet Yılmaz');
END
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'selin.hoca@fakulte.edu.tr')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rDan, N'selin.hoca@fakulte.edu.tr', @pw);
    INSERT INTO Advisors (UserId, DepartmentId, Title, FullName) VALUES (SCOPE_IDENTITY(), 2, N'Doç. Dr.', N'Selin Erdem');
END
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'burak.hoca@fakulte.edu.tr')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rDan, N'burak.hoca@fakulte.edu.tr', @pw);
    INSERT INTO Advisors (UserId, DepartmentId, Title, FullName) VALUES (SCOPE_IDENTITY(), 3, N'Prof. Dr.', N'Burak Demir');
END
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'mert.hoca@fakulte.edu.tr')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rDan, N'mert.hoca@fakulte.edu.tr', @pw);
    INSERT INTO Advisors (UserId, DepartmentId, Title, FullName) VALUES (SCOPE_IDENTITY(), 1, N'Arş. Gör. Dr.', N'Mert Kaya');
END

-- Bölüm başkanları aynı zamanda öğretim elemanıdır: kendi danışmanlık kayıtları olur ve rol değiştirebilirler
INSERT INTO Advisors (UserId, DepartmentId, Title, FullName)
SELECT u.UserId, x.DepartmentId, x.Title, x.FullName
FROM (VALUES (N'bolumbaskani@fakulte.edu.tr', 1, N'Prof. Dr.', N'Zeynep Arslan'),
             (N'eem.baskan@fakulte.edu.tr', 2, N'Prof. Dr.', N'Kemal Aydın')) AS x(Email, DepartmentId, Title, FullName)
JOIN Users u ON u.Email = x.Email
WHERE NOT EXISTS (SELECT 1 FROM Advisors a WHERE a.UserId = u.UserId);

-- Eski kurulumlardaki bölüm başkanı hesapları görevlendirme tablosuna aktarılır (yalnızca hiç kaydı olmayan bölümler)
INSERT INTO DepartmentManagers (DepartmentId, UserId, ManagerRole)
SELECT u.DepartmentId, MIN(u.UserId), N'BolumBaskani'
FROM Users u
WHERE u.RoleId = @rBas AND u.DepartmentId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM DepartmentManagers m WHERE m.DepartmentId = u.DepartmentId)
GROUP BY u.DepartmentId;

-- Örnek bölüm başkan yardımcısı: Ahmet Yılmaz (öğretim elemanı + bölüm başkan yardımcısı)
INSERT INTO DepartmentManagers (DepartmentId, UserId, ManagerRole)
SELECT 1, u.UserId, N'BolumBaskanYardimcisi' FROM Users u
WHERE u.Email = N'ahmet.hoca@fakulte.edu.tr'
  AND NOT EXISTS (SELECT 1 FROM DepartmentManagers m WHERE m.UserId = u.UserId)
  AND NOT EXISTS (SELECT 1 FROM DepartmentManagers m WHERE m.DepartmentId = 1 AND m.ManagerRole = N'BolumBaskanYardimcisi');

-- Örnek öğrenciler (sıfırdan kurulumda)
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'ali.yilmaz@ogr.fakulte.edu.tr')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rOgr, N'ali.yilmaz@ogr.fakulte.edu.tr', @pw);
    INSERT INTO Students (UserId, DepartmentId, UnitId, TcNo, StudentNumber, FirstName, LastName, Iban, PhoneNumber, RegistrationYear, StartDate, TotalLeaveEntitlement, UsedLeaveDays)
    VALUES (SCOPE_IDENTITY(), 1, 2, '10000000146', '213301001', N'Ali', N'Yılmaz', N'TR33 0006 1005 1978 6457 8413 26', N'0555 111 22 33', 2026, '2026-10-01', 10, 0);
END
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'ayse.kaya@ogr.fakulte.edu.tr')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rOgr, N'ayse.kaya@ogr.fakulte.edu.tr', @pw);
    INSERT INTO Students (UserId, DepartmentId, UnitId, TcNo, StudentNumber, FirstName, LastName, Iban, PhoneNumber, RegistrationYear, StartDate, TotalLeaveEntitlement, UsedLeaveDays)
    VALUES (SCOPE_IDENTITY(), 1, 1, '22222222222', '213301002', N'Ayşe', N'Kaya', N'TR33 0006 1005 1978 6457 8413 27', N'0555 444 55 66', 2026, '2026-10-01', 10, 0);
END
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'can.ozturk@ogr.fakulte.edu.tr')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash) VALUES (@rOgr, N'can.ozturk@ogr.fakulte.edu.tr', @pw);
    INSERT INTO Students (UserId, DepartmentId, UnitId, TcNo, StudentNumber, FirstName, LastName, Iban, PhoneNumber, RegistrationYear, StartDate, TotalLeaveEntitlement, UsedLeaveDays)
    VALUES (SCOPE_IDENTITY(), 2, 4, '33333333334', '213302015', N'Can', N'Öztürk', N'TR12 0001 0012 3456 7890 1234 56', N'0532 765 43 21', 2025, '2025-03-01', 10, 0);
END
GO

-- Bölüm başkanının danışmanlığını yaptığı örnek öğrenci (iki rolün farklı ekran gördüğünü göstermek için)
IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = N'elif.sahin@ogr.fakulte.edu.tr')
   AND NOT EXISTS (SELECT 1 FROM Students WHERE StudentNumber = '213301003' OR TcNo = '44444444440')
BEGIN
    INSERT INTO Users (RoleId, Email, PasswordHash)
    SELECT RoleId, N'elif.sahin@ogr.fakulte.edu.tr', N'8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92' FROM Roles WHERE RoleName = N'Ogrenci';
    INSERT INTO Students (UserId, DepartmentId, UnitId, TcNo, StudentNumber, FirstName, LastName, Iban, PhoneNumber, RegistrationYear, StartDate, TotalLeaveEntitlement, UsedLeaveDays)
    VALUES (SCOPE_IDENTITY(), 1, 2, '44444444440', '213301003', N'Elif', N'Şahin', N'TR45 0001 0012 3456 7890 1234 57', N'0541 222 33 44', 2026, '2026-10-01', 10, 0);
    INSERT INTO AdvisorAssignments (StudentId, AdvisorId, AssignedDate, IsActive)
    SELECT s.StudentId, a.AdvisorId, GETDATE(), 1
    FROM Students s CROSS JOIN Advisors a JOIN Users u ON u.UserId = a.UserId
    WHERE s.StudentNumber = '213301003' AND u.Email = N'bolumbaskani@fakulte.edu.tr';
END

-- Danışman ataması olmayan örnek öğrencilere atama
INSERT INTO AdvisorAssignments (StudentId, AdvisorId, AssignedDate, IsActive)
SELECT s.StudentId, a.AdvisorId, GETDATE(), 1
FROM Students s
JOIN Advisors a ON a.DepartmentId = s.DepartmentId
    AND a.AdvisorId = (SELECT MIN(AdvisorId) FROM Advisors WHERE DepartmentId = s.DepartmentId)
WHERE s.UnitId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM AdvisorAssignments x WHERE x.StudentId = s.StudentId);

-- Mevcut öğrenciler için katılım dönemi kaydı (Madde 3 & 9)
INSERT INTO ProgramPeriods (StudentId, StartDate, EndDate, IsActive)
SELECT s.StudentId, s.StartDate, s.EndDate, s.IsActive FROM Students s
WHERE NOT EXISTS (SELECT 1 FROM ProgramPeriods p WHERE p.StudentId = s.StudentId);

-- LeaveRequests içinde tutulan devamsızlık bildirimlerini koruyarak AbsenceReports tablosuyla senkronize et
IF EXISTS (SELECT 1 FROM LeaveRequests WHERE LeaveType = N'Devamsızlık Bildirimi')
BEGIN
    INSERT INTO AbsenceReports (StudentId, AbsenceDate, Description, ReportedByUserId, ReportedAt, Status)
    SELECT l.StudentId, l.StartDate, l.Reason, ISNULL(l.ApprovedByUserId, (SELECT TOP 1 UserId FROM Users WHERE Email = N'ahmet.hoca@fakulte.edu.tr')), l.RequestedAt,
           CASE WHEN l.Status = N'DekanligaSevk' THEN N'DekanligaSevk' ELSE N'BolumBaskaninda' END
    FROM LeaveRequests l
    WHERE l.LeaveType = N'Devamsızlık Bildirimi'
      AND NOT EXISTS (SELECT 1 FROM AbsenceReports ar WHERE ar.StudentId = l.StudentId AND ar.AbsenceDate = l.StartDate);
END

-- İzin sürelerini doldur ve kullanılan izin günlerini onaylı kayıtlardan yeniden hesapla
UPDATE LeaveRequests SET DurationDays = DATEDIFF(DAY, StartDate, EndDate) + 1, DurationHours = (DATEDIFF(DAY, StartDate, EndDate) + 1) * 7.5
WHERE DurationDays = 0;

-- Mevcut devam kayıtlarını çalışma planı günleriyle ilişkilendir (Madde 6)
UPDATE a SET a.WorkPlanDayId = d.WorkPlanDayId
FROM Attendances a
JOIN WorkPlans p ON p.StudentId = a.StudentId
JOIN WorkPlanDays d ON d.WorkPlanId = p.WorkPlanId AND d.WorkDate = a.AttendanceDate
WHERE a.WorkPlanDayId IS NULL;

-- Onaylı planların onay tarihini doldur
UPDATE WorkPlans SET ApprovedAt = ISNULL(UpdatedAt, CreatedAt) WHERE Status = N'Onaylandi' AND ApprovedAt IS NULL;
GO

PRINT N'IskurOtomasyonDB kurulumu / güncellemesi tamamlandı.';
