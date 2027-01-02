# Kiến trúc — BTH-DOP

> Cập nhật đến Sprint 6. Các sơ đồ dùng Mermaid (GitHub hiển thị trực tiếp).
> Tài liệu liên quan: [Yêu cầu nghiệp vụ](yeu-cau-nghiep-vu.md) · [Kế hoạch](KE_HOACH_TRIEN_KHAI.md) · [Tích hợp SmartCA](tich-hop-smartca.md)

---

## 1. Tổng quan

```mermaid
flowchart LR
    subgraph Client["Trình duyệt (máy tính bàn / máy tính bảng / điện thoại)"]
        SPA["SPA React + TypeScript + Ant Design"]
        CAM["Camera / máy quét QR 2D"]
    end
    subgraph Server["Máy chủ bệnh viện"]
        RP["Reverse proxy (nginx khi chạy Docker / IIS)<br/>TLS, phục vụ SPA"]
        API["ASP.NET Core .NET 10 Web API"]
        DB[("SQL Server")]
        FS[("Thư mục lưu PDF")]
    end
    SMARTCA["VNPT SmartCA<br/>(API SP769, tạm hoãn)"]
    HIS["HIS FPT eHospital<br/>(tạm chưa kết nối)"]

    CAM --> SPA
    SPA -- "HTTPS /api, /health" --> RP --> API
    API -- EF Core --> DB
    API --> FS
    API -. HTTPS .-> SMARTCA
    API -. "chỉ đọc" .-> HIS
```

- Trình duyệt chỉ gọi API của bệnh viện. **Không gọi trực tiếp** SmartCA hay HIS, nên bí mật kết nối chỉ nằm trên máy chủ. Ngoại lệ duy nhất (quyết định 130, tắt sẵn): trang kiosk trên kiosk Windows đã cài chương trình điểm chỉ gọi chương trình đó trên **chính máy kiosk** (`http://127.0.0.1:18130`) để lấy một ảnh dấu vân tay; không có bí mật nào trên kiosk (ADR-031).
- **Hiện tạm chưa kết nối HIS và SmartCA** (ADR-017, nét đứt trong sơ đồ): ứng dụng chạy độc lập; hai kết nối này bổ sung sau qua các interface đã có.
- Web và API chạy chung một domain qua reverse proxy, nên không cần CORS ở môi trường chính thức.

---

## 2. Công nghệ (phiên bản đang dùng)

| Thành phần | Công nghệ |
|---|---|
| Backend | ASP.NET Core .NET 10, EF Core 10.0.16 (SQL Server), JWT Bearer, FluentValidation 12, OpenAPI (`Microsoft.AspNetCore.OpenApi`), Health Checks, Rate Limiting |
| Cơ sở dữ liệu | Microsoft SQL Server (Docker dev: SQL Server 2025 Standard Developer) |
| Frontend | React 19.3, TypeScript 7.0, Vite 8.3, Ant Design 6.7 (locale `vi_VN`), React Router 8.5, TanStack Query 5, dayjs |
| Kiểm thử backend | xUnit 2.9, `Microsoft.AspNetCore.Mvc.Testing` (integration), Testcontainers (SQL Server thật trong Docker), test kiến trúc bằng reflection |
| Kiểm thử frontend | Vitest 5, Testing Library, jsdom |
| Lint frontend | oxlint (mặc định của template Vite hiện tại, cảnh báo bị coi là lỗi) |
| PDF | PDFsharp-MigraDoc **6.2.4** (MIT; không nâng lên 6.5 trở lên vì đã đổi sang AGPL, ADR-020), font Tinos nhúng sẵn (SIL OFL 1.1); font con DejaVu Sans chỉ gồm ☐ ☒ cho ô đánh dấu (giấy phép Bitstream Vera/Arev) |
| Hạ tầng | Docker Compose (dev/test), GitHub Actions (CI) |

Nguyên tắc chọn thư viện: chỉ thêm khi cần, ưu tiên giấy phép MIT/Apache. Không dùng MediatR, AutoMapper (đã chuyển sang giấy phép thương mại) và FluentAssertions 8+ (giấy phép thương mại).

---

## 3. Clean Architecture

```mermaid
flowchart TB
    Api["Consent.Api<br/>Controller, middleware, auth, DI"]
    Infra["Consent.Infrastructure<br/>SmartCA, HIS, PDF, đồng hồ, mã hóa"]
    Persist["Consent.Persistence<br/>EF Core, DbContext, migration"]
    App["Consent.Application<br/>Use case, DTO, validator, interface"]
    Domain["Consent.Domain<br/>Entity, value object, quy tắc"]
    Shared["Consent.Shared<br/>Result, Error, PagedResult"]

    Api --> App
    Api --> Infra
    Api --> Persist
    Api --> Shared
    Infra --> App
    Persist --> App
    App --> Domain
    App --> Shared
```

| Tầng | Được phụ thuộc vào | Không được phụ thuộc vào |
|---|---|---|
| Domain | (không gì) | mọi tầng khác |
| Shared | (không gì) | mọi tầng khác |
| Application | Domain, Shared | Persistence, Infrastructure, Api |
| Persistence | Application, Domain | Infrastructure, Api |
| Infrastructure | Application, Domain, Shared | Persistence, Api |
| Api | tất cả (composition root) | — |

Quy tắc này được **kiểm tra tự động** bởi `backend/tests/Consent.ArchitectureTests`. Vi phạm sẽ làm CI thất bại.

Chương trình điểm chỉ `KioskFingerprint.Helper` (quyết định 130, ADR-031) nằm ngoài các tầng trên: chạy trên kiosk Windows, chỉ dùng thư viện có sẵn của .NET và ASP.NET Core, không tham chiếu project `Consent.*` nào và không có gói NuGet (test `HygieneTests` của `KioskFingerprint.Helper.Tests` kiểm tra).

Quy ước code:
- Controller chỉ nhận request, gọi use case và trả kết quả, không chứa nghiệp vụ.
- API bất đồng bộ đều nhận `CancellationToken`.
- Nullable reference types bật; cảnh báo biên dịch bị coi là lỗi.
- Khóa chính là UUID; mã nghiệp vụ (ví dụ `PDT-2026-000123`) là cột riêng.
- Thời gian lưu UTC.

---

## 4. Cấu trúc thư mục

```
backend/
  ConsentManagement.slnx
  Directory.Build.props        # net10.0, nullable, warnings-as-errors, analyzers
  Directory.Packages.props     # quản lý phiên bản NuGet tập trung
  dotnet-tools.json            # dotnet-ef (công cụ migration)
  Dockerfile
  src/
    Consent.Domain/            # Common (Entity, IAuditableEntity, SensitiveData), Departments, Patients (Patient,
                               #   LegalRepresentative, CitizenIdNumber), Identity (User, Role,
                               #   RefreshToken, PasswordPolicy, SystemRoles), Authorization (Permissions), Auditing,
                               #   ConsentTemplates (mẫu, phiên bản), ConsentForms (phiếu, vòng đời)
    Consent.Shared/            # Result, Error (kèm lỗi theo trường), PagedResult
    Consent.Application/       # Abstractions (repository, IClock, ICurrentUser, ITokenService…), Auth, Users,
                               #   Departments, Roles, Auditing (service + validator FluentValidation),
                               #   ConsentTemplates (định nghĩa mẫu, kiểm tra, đánh giá dữ liệu, 4 mẫu của bệnh viện khởi tạo sẵn),
                               #   ConsentForms (lập/soạn/trình ký/hủy phiếu, ký tay và hoàn tất: ConsentSigningService,
                               #   kiểm tra ảnh chữ ký SignatureImage, IConsentPdfRenderer), IDocumentStore
    Consent.Persistence/       # ConsentDbContext, Configurations, Repositories, Auditing (interceptor),
                               #   Seeding, Migrations
    Consent.Infrastructure/    # Security (băm mật khẩu, JWT, mã hóa AES-GCM, chỉ mục mù), His (HIS giả lập), Time,
                               #   Pdf (MigraDoc, font Tinos + DejaVu Sans cho ô ☐/☒), Storage (lưu PDF đã ký, mã hóa)
    Consent.Api/               # Controllers, Authorization (HasPermission), Infrastructure (pipeline, lỗi,
                               #   security headers, correlation id, cookie, rate limiting)
    KioskFingerprint.Helper/   # Chương trình điểm chỉ chạy trên kiosk Windows (quyết định 130, ADR-031): nghe tại
                               #   127.0.0.1:18130, kiểm tra Host/Origin, máy đọc giả lập và phần gọi SecuGen; không tham
                               #   chiếu project Consent.* nào, không có gói NuGet
  tests/
    Consent.Domain.Tests/
    Consent.Application.Tests/       # service với repository giả trong bộ nhớ
    Consent.Api.IntegrationTests/    # pipeline/phân quyền (không CSDL) + luồng thật với SQL Server (Testcontainers)
    Consent.Infrastructure.Tests/    # mã hóa, chỉ mục mù, HIS giả lập, sinh PDF (font tiếng Việt, ảnh chữ ký), kho lưu PDF,
                                     #   token phiên ký
    Consent.ArchitectureTests/
    KioskFingerprint.Helper.Tests/   # chương trình điểm chỉ: Host/Origin, CORS, mã lỗi, máy đọc giả lập, cấu hình, mã thoát
frontend/
  src/
    app/                       # App (providers), routes, navigation (theo quyền), lazyPages, theme
    api/                       # http client (ProblemDetails → ApiError, tự làm mới phiên), auth, admin (TanStack Query)
    auth/                      # AuthProvider, guards (RequireAuth/RequirePermission), permissions, tokenStore
    components/                # layout chung, PageHeader, PagePlaceholder
    features/<module>/         # dashboard, account, admin (users, roles, departments), patients (QR CCCD, tiếp nhận,
                               #   danh sách, hồ sơ, người đại diện), consents (danh sách, lập phiếu, soạn phiếu
                               #   theo định nghĩa mẫu, xem PDF, xác nhận, thu hồi), templates (mẫu phiếu, phiên bản,
                               #   soạn JSON), signing (chế độ ký trên máy tính bảng, khung ký)
    pages/                     # đăng nhập, đổi mật khẩu bắt buộc, 403, 404, lỗi
    utils/                     # định dạng ngày, quy tắc mật khẩu, tìm kiếm không dấu, lỗi form
    test/                      # setup Vitest, giả lập API, dữ liệu mẫu
  plugins/userGuide.ts         # đưa docs/huong-dan-su-dung.md và ảnh vào bản build (trang Hỗ trợ, quyết định 79)
  nginx.conf, Dockerfile
docs/                          # kế hoạch, SRS, kiến trúc, tích hợp
scripts/run-checks.sh          # chạy mọi kiểm tra giống CI
docker-compose.yml, .env.example
```

---

## 5. Mô hình dữ liệu

Bảng được thêm dần theo sprint.

**Đã có:** Sprint 1 (migration `AddUsersRolesAndAudit`): `Departments`, `Users`, `UserRoles`, `Roles`, `RolePermissions`, `RefreshTokens`, `AuditLogs`. Sprint 2 (migration `AddPatients`): `Patients`, `LegalRepresentatives`. Sprint 3 (migration `AddConsentTemplatesAndForms`): `ConsentTemplates`, `ConsentTemplateVersions`, `ConsentForms` và sequence `ConsentFormNumbers`. Sprint 4 (migration `AddConsentSignatures`): `ConsentSignatures`; `ConsentForms` thêm quyết định, phiên ký, phiếu bị thay thế và thông tin PDF đã ký. Sprint 5 (migration `AddExportJobsAndReportIndexes`): `ExportJobs` (lịch sử xuất) và các chỉ mục phục vụ báo cáo/xuất dữ liệu trên `ConsentForms` (`CreatedAtUtc` kèm cột đếm, `CompletedAtUtc`, `RevokedAtUtc`, `CreatedByUserId + Status`). Sprint 6 (migration `AddSystemSettings`): `SystemSettings` (khóa/giá trị cấu hình do quản trị sửa: tên đơn vị in trên PDF; không chứa bí mật). Báo cáo điều dưỡng hằng ngày (quyết định 31, migration `AddNursingReports`): `NursingDailyReports` (báo cáo của khoa theo ngày, mỗi khoa một báo cáo mỗi ngày; số liệu và phần tick dạng JSON kèm phiên bản mẫu báo cáo lúc lưu, quyết định 44 (phiên bản 3 từ quyết định 46: Số NB hiện tại do máy chủ tính theo công thức của mẫu; phiên bản 4 từ quyết định 54: thêm Số NB bao phòng); phần nhập thêm mã hóa ở cột `NotesEncrypted`), `NursingReportDepartments` (khoa phải báo cáo, số giường thực kê, thứ tự trên bảng tổng hợp `SortOrder`, quyết định 45), `NursingDailyStatistics` (số liệu HIS của ngày cho bảng tổng hợp, lấy từ HIS; bản trước quyết định 35 còn có số Phòng Điều dưỡng nhập tay). Số liệu HIS khoa nhập khi HIS lỗi (quyết định 35, migration `AddNursingDepartmentStatistics`): `NursingDepartmentStatistics` (mỗi khoa một dòng mỗi ngày, số liệu dạng JSON cùng cấu trúc với `NursingDailyStatistics`; bảng tổng hợp dùng số HIS trước, ô HIS không có số mới dùng số khoa nhập). Khoa được giao nhập từng chỉ số mục B, D lưu ở `SystemSettings` (khóa `NursingReports.HisEntryDepartments`). Kế thừa phiếu (migration `AddConsentFormInheritedFrom`): `ConsentForms.InheritedFromFormId` (phiếu đã hoàn tất mà phiếu nháp được điền sẵn theo, để luôn nhắc kiểm tra lại). Ký trên điện thoại riêng của người bệnh qua mã QR (quyết định 32, migration `AddRemoteSigningLinks`): `RemoteSigningLinks` (mã băm SHA-256 của mã trong QR và của khóa thiết bị, phiên ký, các phiếu (JSON), hạn mở, lúc mở, số lần sai ngày sinh, hủy; có `RowVersion` để hai điện thoại không cùng mở một mã). Một tài khoản thuộc nhiều khoa (quyết định 41, migration `AddUserDepartments`): `UserDepartments` (khoa/phòng khác của tài khoản, khóa chính `UserId + DepartmentId`; xóa tài khoản thì xóa theo, khoa đang được gán thì không xóa được); khoa chính vẫn là `Users.DepartmentId`. Người bệnh theo khoa (quyết định 41, migration `AddPatientCreatedBy`): `Patients.CreatedByUserId` (tài khoản tạo hồ sơ; `null` với hồ sơ cũ). Thứ tự khoa và tên viết tắt trên bảng tổng hợp điều dưỡng (quyết định 45, migration `AddNursingDepartmentOrderAndShortName`): `NursingReportDepartments.SortOrder` (1 là đầu bảng, 0 là chưa xếp), `Departments.ShortName` (tối đa 20 ký tự, `null` thì in mã khoa; không đổi khi lấy danh mục khoa/phòng từ HIS). Ủy quyền báo cáo điều dưỡng khi vắng (quyết định 48, migration `AddNursingReportDelegations`): `NursingReportDelegations` (khoa, người ủy quyền, người được ủy quyền, từ ngày đến ngày tính cả hai ngày, nội dung dạng cờ `Scope` (1: báo cáo của khoa, 2: số liệu HIS khi HIS lỗi), lý do, người và lúc hủy; có `RowVersion`; chỉ mục theo người được ủy quyền, người ủy quyền, khoa và khoảng ngày), `NursingDailyReports.SubmittedDelegationId` và `NursingDepartmentStatistics.DelegationId` (ủy quyền đã dùng khi gửi báo cáo hoặc nhập số liệu HIS, `null` khi người của khoa tự làm; để bảng tổng hợp ghi "được … ủy quyền" cả sau khi ủy quyền hết hạn). Quyền làm theo ủy quyền kiểm tra ở tầng Application (`NursingReportService`): hôm nay và ngày báo cáo đều trong thời gian ủy quyền, đúng nội dung, chưa hủy. Phân công kiểm thử tính năng mới (quyết định 49, migration `AddTestAssignments`): `TestAssignments` (đợt kiểm thử, tính năng, nội dung kiểm thử, người được phân công, từ ngày, hạn báo cáo, người và lúc tạo, hủy; báo cáo: kết quả `Passed`/`PartiallyPassed`/`Failed`, lỗi phát hiện và đề xuất **mã hóa** ở cột `FindingsEncrypted`, `SuggestionsEncrypted` (nhật ký audit ghi `***`), lúc gửi và ngày gửi theo giờ bệnh viện để biết trễ hạn; hướng xử lý, người và lúc ghi; có `RowVersion`; chỉ mục theo người được phân công và theo đợt, lúc tạo). Quyền `testing.manage` (vai trò Quản trị tự có); người được phân công chỉ xem, báo cáo việc của mình (kiểm tra ở `TestAssignmentService`). Xóa tài khoản (quyết định 51, migration `AddUserDeletion`): `Users.DeletedAtUtc`, `Users.DeletedByUserId`; xóa là **xóa mềm** (chỉ tài khoản đã ngưng sử dụng; gỡ vai trò, khoa; dòng vẫn còn vì phiếu, chữ ký, báo cáo, nhật ký tham chiếu tới); tài khoản đã xóa không có trong danh sách quản trị, không đăng nhập (như tài khoản không tồn tại), giữ tên đăng nhập (chỉ mục duy nhất) để không tạo lại trùng tên. Kết quả nguy cấp (quyết định 60, migration `AddCriticalResults`): `CriticalTests` (danh mục do QLCL quản lý: tên, khoảng nguy cấp người lớn/trẻ em, đơn vị hoặc kết quả chữ, sổ ghi vào; ngưng dùng thay cho xóa), `CriticalResults` (hồ sơ: số `KQNC-yyyy-000001` từ sequence `CriticalResultNumbers`, khoa báo, khoa nhận, người bệnh chép lúc ghi kèm nguồn HIS/nhập tay, kết quả, hai thời hạn và ngưỡng ghi bù chép từ thông số lúc ghi, xác nhận, xử trí, hủy; giờ sự việc và giờ hệ thống lưu riêng để nhận biết ghi bù; có `RowVersion`), `CriticalNotifications` (từng lần báo: khoa nhận, cách báo, người nghe máy, số lần đọc lại sai, nhắc lại 2 lần, trả lại và lý do). Thông số vận hành ở `SystemSettings` khóa `Critical.*` (danh sách khóa cố định trong `SettingKeys.CriticalNames`). Quy tắc của quy trình (thứ tự bước, giờ hợp lệ, đọc lại chính xác, hủy khi đã báo) nằm ở thực thể `CriticalResult` (Domain); phạm vi khoa và quyền kiểm tra ở `CriticalResultService` (Application); màn hình theo dõi tại khoa và dải cảnh báo hỏi `GET /api/v1/critical-results/alerts` theo chu kỳ cấu hình (không dùng WebSocket để không phải cấu hình thêm IIS). Trạng thái đã xuất PDF phiếu ra thư mục (quyết định 114, migration `AddConsentFormPdfExports`): `ConsentFormPdfExports` (một dòng mỗi phiếu, khóa duy nhất `FormId`, xóa phiếu thì xóa theo; lần xuất đầu, lần gần nhất, người xuất gần nhất, nơi đã ghi file tính từ thư mục người dùng chọn (tối đa 1000 ký tự), số lần xuất; có `RowVersion`). Gửi mẫu cận lâm sàng (quyết định 118, migration `AddSampleRegistrations`): `SampleUnits` (danh mục đơn vị gửi mẫu: mã duy nhất viết hoa, tên, ghi chú, ngưng dùng thay cho xóa; có `RowVersion`), `SampleRegistrations` (phiếu đăng ký thông tin người bệnh: số `CLS-yyyy-000001` từ sequence `SampleRegistrationNumbers`, đơn vị gửi mẫu, 12 mục của mẫu, người lập và họ tên lúc lập, hủy có lý do; số căn cước, mã thẻ BHYT, số điện thoại lưu dạng bản mã ở cột hậu tố `Encrypted`, chỉ mục mù `CitizenIdHash` không duy nhất để tìm theo số căn cước, số hộ chiếu; chỉ mục `(SampleUnitId, CreatedAtUtc)` cho danh sách theo đơn vị; khóa ngoại không xóa dây chuyền; có `RowVersion`), cột `Users.SampleUnitId` (đơn vị gửi mẫu của tài khoản đơn vị, khóa ngoại không xóa dây chuyền). Phiếu không gắn với `Patients`: người bệnh không tới khám, dữ liệu do đơn vị bên ngoài nhập. Quy tắc của phiếu (mục bắt buộc, số căn cước khớp ngày sinh và giới tính, số hộ chiếu, số điện thoại, không sửa phiếu đã hủy) nằm ở thực thể `SampleRegistration` (Domain); phạm vi theo đơn vị và quyền kiểm tra ở `SampleRegistrationService` (Application). Quyết định 119 (migration `AddSampleReceipts`): cột `ReceivedAtUtc`, `ReceivedByUserId`, `ReceivedByName` của `SampleRegistrations` (bệnh viện nhận mẫu theo phiếu; hủy nhận mẫu ghi nhầm xóa ba cột, nhật ký giữ lần nhận trước). Trạng thái phiếu (chờ nhận mẫu, quá hạn, đã nhận mẫu, đã thu hồi) không lưu mà tính từ `IsCancelled`, `ReceivedAtUtc` và hạn nhận mẫu = `CreatedAtUtc` + `Samples.ValidHours` giờ (bảng `SystemSettings`, mặc định 24, từ 1 đến 720), nên đổi hạn có hiệu lực ngay với mọi phiếu chưa nhận mẫu; lọc theo trạng thái làm trong câu truy vấn. Quy tắc nhận mẫu (chỉ phiếu chưa thu hồi, chưa nhận, còn hạn; phiếu đã nhận mẫu không sửa, không thu hồi; phiếu quá hạn không sửa, chỉ thu hồi) nằm ở `SampleRegistration`; nhận mẫu cùng lúc hai lần thì `RowVersion` chặn lần sau. Điểm chỉ tại kiosk (quyết định 130, migration `AddFingerprintSignature`): cột `Finger` (tên ngón như `RightIndex`, tối đa 20 ký tự) và `FingerprintConsentVersion` (phiên bản câu đồng ý, tối đa 20 ký tự) của `ConsentSignatures`, cả hai `null` với chữ ký tay và chữ ký cũ; ảnh dấu vân tay nằm ở cột `ImagePngEncrypted` sẵn có (ADR-031). Migration chỉ thêm cột cho phép `null`, không sửa dữ liệu cũ. Quyết định 134 (migration `AddCriticalResultItems`): `CriticalResultItems` — các chỉ số ghi thêm của một hồ sơ kết quả nguy cấp (chỉ số đầu vẫn nằm trên `CriticalResults`; `CriticalResult.Indicators` gộp cả hai theo thứ tự ghi).

```mermaid
erDiagram
    Departments ||--o{ Users : "khoa chính"
    Users ||--o{ UserDepartments : "khoa khác"
    Departments ||--o{ UserDepartments : "gán cho"
    Users ||--o{ UserRoles : "có"
    Roles ||--o{ UserRoles : "gán cho"
    Roles ||--o{ RolePermissions : "có quyền"
    Users ||--o{ RefreshTokens : "phiên"

    Departments {
        uuid Id PK
        string Code UK "chữ hoa, duy nhất"
        string Name "Latin1_General_100_CI_AI"
        bool IsActive
        rowversion RowVersion
    }
    Users {
        uuid Id PK
        string UserName UK "chữ thường"
        string FullName "Latin1_General_100_CI_AI"
        uuid DepartmentId FK
        string SmartCaUserId
        string PasswordHash "PBKDF2 (ASP.NET Core Identity)"
        bool MustChangePassword
        bool IsActive
        int FailedLoginCount
        datetimeoffset LockoutEndUtc
        rowversion RowVersion
    }
    Roles {
        uuid Id PK
        string Code UK
        string Name
        bool IsSystem
    }
    RolePermissions {
        uuid RoleId PK
        string PermissionCode PK
    }
    UserRoles {
        uuid UserId PK
        uuid RoleId PK
    }
    UserDepartments {
        uuid UserId PK
        uuid DepartmentId PK
    }
    RefreshTokens {
        uuid Id PK
        char64 TokenHash UK "SHA-256, không lưu token gốc"
        uuid FamilyId "họ token (một thiết bị)"
        datetimeoffset ExpiresAtUtc
        datetimeoffset RevokedAtUtc
        string RevokedReason
        uuid ReplacedByTokenId
    }
```

```mermaid
erDiagram
    Patients ||--o{ LegalRepresentatives : "có người đại diện"

    Patients {
        uuid Id PK
        string PatientCode UK "mã HIS (lọc NULL)"
        string FullName "Latin1_General_100_CI_AI"
        date DateOfBirth
        string Gender
        string CitizenIdEncrypted "AES-256-GCM"
        char64 CitizenIdHash UK "HMAC, chỉ mục mù (lọc NULL)"
        string OldIdNumberEncrypted "AES-256-GCM"
        string PhoneNumberEncrypted "AES-256-GCM"
        string HealthInsuranceNumberEncrypted "AES-256-GCM"
        date CitizenIdIssueDate
        string PermanentAddress
        datetimeoffset HisVerifiedAtUtc "NULL = chưa đối chiếu HIS"
        uuid CreatedByUserId FK "người tạo hồ sơ (quyết định 41)"
        rowversion RowVersion
    }
    LegalRepresentatives {
        uuid Id PK
        uuid PatientId FK
        string FullName
        string Relationship
        string CitizenIdEncrypted "AES-256-GCM"
        char64 CitizenIdHash "HMAC"
        string PhoneNumberEncrypted "AES-256-GCM"
    }
```

```mermaid
erDiagram
    ConsentTemplates ||--o{ ConsentTemplateVersions : "có phiên bản"
    ConsentTemplates ||--o{ ConsentForms : "mẫu"
    ConsentTemplateVersions ||--o{ ConsentForms : "đúng phiên bản đã dùng"
    Patients ||--o{ ConsentForms : "của"
    Departments ||--o{ ConsentForms : "lập tại"
    Users ||--o{ ConsentForms : "người lập"
    ConsentForms ||--o{ ConsentSignatures : "có chữ ký"
    ConsentForms ||--o| ConsentForms : "thay thế phiếu đã thu hồi"

    ConsentTemplates {
        uuid Id PK
        string Code UK "chữ hoa, ví dụ CK-01"
        string Name
        string HospitalSignerRoleCode "vai trò xác nhận phía bệnh viện"
        uuid DepartmentId FK "NULL = toàn viện"
        bool IsActive
        rowversion RowVersion
    }
    ConsentTemplateVersions {
        uuid Id PK
        uuid TemplateId FK
        int VersionNo "duy nhất trong mẫu"
        string Status "Draft / Published / Retired"
        json ContentJson "định nghĩa mẫu"
        datetimeoffset PublishedAtUtc
        datetimeoffset RetiredAtUtc
    }
    ConsentForms {
        uuid Id PK
        string FormNo UK "PDT-yyyy-nnnnnn (sequence)"
        string Status "Draft / PendingSignature / Completed / Cancelled / Revoked"
        uuid PatientId FK
        uuid TemplateId FK
        uuid TemplateVersionId FK
        uuid DepartmentId FK
        string DataEncrypted "nội dung phiếu, AES-256-GCM"
        string SignerKind "Patient / Representative"
        uuid RepresentativeId
        string SnapshotEncrypted "thông tin đóng băng khi trình ký, AES-256-GCM"
        uuid CreatedByUserId FK
        datetimeoffset SubmittedAtUtc
        string CancelReason
        string RevokeReason
        string Decision "Agreed / Refused"
        uuid SigningSessionId "phiên ký đang mở (dùng một lần)"
        uuid ReplacesFormId FK "UK lọc NULL"
        string SignedPdfKey "khóa lưu file PDF đã ký"
        char64 SignedPdfSha256
        rowversion RowVersion
    }
    ConsentSignatures {
        uuid Id PK
        uuid FormId FK
        string Role "Patient / Representative / Hospital"
        string Method "Handwritten / AccountConfirmation / Fingerprint"
        string SignerName
        string SignerTitle "chức danh (phía bệnh viện)"
        uuid UserId FK "nhân viên"
        string ImagePngEncrypted "ảnh chữ ký hoặc ảnh dấu vân tay, AES-256-GCM"
        string Finger "ngón điểm chỉ (quyết định 130), NULL khi ký tay"
        string FingerprintConsentVersion "phiên bản câu đồng ý điểm chỉ, NULL khi ký tay"
        string Device "User-Agent khi ký"
        datetimeoffset SignedAtUtc
    }
```

Khóa ngoại của `ConsentForms` không xóa dây chuyền (phiếu là hồ sơ cần lưu trữ). Chỉ mục `(Status, DepartmentId, CreatedAtUtc)` phục vụ danh sách lọc theo trạng thái và khoa.

`AuditLogs` không có khóa ngoại (giữ nguyên lịch sử kể cả khi đối tượng bị xóa) và có trigger chặn UPDATE/DELETE.

**Dự kiến (khi bật lại SmartCA, quyết định 9):** `ConsentSignatures` có thêm phương thức `SmartCA`/`ProxySmartCA`, người chứng kiến, lý do (danh mục `SigningReasons`) và số sê-ri chứng thư; bảng `SignatureTransactions` theo dõi giao dịch ký SmartCA; mỗi lượt ký có thể lưu một bản PDF. Khi kết nối HIS, `ConsentForms` có thêm mã đợt khám và trạng thái đối chiếu HIS.

Danh mục quyền được định nghĩa trong mã nguồn (`PermissionCatalog`) và gán cho vai trò qua bảng `RolePermissions` (thay cho bảng `Permissions` dự kiến trong kế hoạch). Bảng `ExportJobs` (Sprint 5): `Id`, `Kind`, `RequestedByUserId`, `RequestedAtUtc`, `Format`, `FiltersJson`, `Columns`, `IncludesContent`, `IncludesSensitiveData`, `RowCount`, `FileName`, `FileSizeBytes`, `FileSha256`, `DurationMs`. Không lưu file đã xuất.

---

## 6. Vòng đời phiếu

**Đang áp dụng (ký tay trên máy tính bảng, quyết định 10):**

```mermaid
stateDiagram-v2
    [*] --> Draft: lập phiếu (theo phiên bản mẫu đang phát hành)
    Draft --> PendingSignature: trình ký (đủ thông tin, đóng băng người bệnh và người ký)
    PendingSignature --> Draft: trả về nháp
    Draft --> Cancelled: hủy (bắt buộc lý do)
    PendingSignature --> Cancelled: hủy (bắt buộc lý do)
    PendingSignature --> PendingSignature: người bệnh ký tay (chế độ ký)
    PendingSignature --> Completed: phía bệnh viện xác nhận bằng tài khoản
    Completed --> Revoked: thu hồi (bắt buộc lý do)
    Cancelled --> [*]
    Revoked --> [*]
```

- Quy tắc chuyển trạng thái nằm trong Domain (`ConsentForm.CanEdit/CanSubmit/CanReturnToDraft/CanCancel/CanComplete/CanRevoke`). Toàn bộ bảng chuyển đổi (5 trạng thái × 6 thao tác) có unit test. Chuyển sai quy tắc → API trả `409 consent_forms.invalid_status` kèm thông báo tiếng Việt.
- Trong "Chờ ký" có hai bước con: chờ người bệnh ký tay (mở phiên ký, `SignByPatient`), rồi chờ phía bệnh viện xác nhận (`Complete`, luật BR-02: người bệnh ký trước). Bảng chuyển đổi trong unit test tách hai bước này: 6 trạng thái × 8 thao tác.
- Trả về nháp sau khi người bệnh đã ký sẽ bỏ chữ ký (nội dung sẽ đổi); nhật ký audit vẫn giữ dấu vết. Phiếu hoàn tất chỉ có thể thu hồi, rồi lập phiếu thay thế (`ReplacesFormId`).
- API trả kèm `actions` (thao tác người dùng được làm với phiếu) để giao diện chỉ hiện nút hợp lệ; API vẫn kiểm tra lại.

**Khi bật lại SmartCA (tạm hoãn, quyết định 9):** bước chờ ký được tách theo từng người ký:

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> PendingPatientSignature: gửi ký
    Draft --> Cancelled: hủy
    PendingPatientSignature --> Draft: sửa lại
    PendingPatientSignature --> PatientSigning: PA1 / PA3 (SmartCA)
    PendingPatientSignature --> PendingWitnessSignature: PA2 (ký tay)
    PatientSigning --> PendingHospitalSignature: ký thành công
    PatientSigning --> PendingPatientSignature: từ chối / hết hạn / lỗi
    PendingWitnessSignature --> WitnessSigning: gửi yêu cầu SmartCA
    PendingWitnessSignature --> PendingPatientSignature: hủy chữ ký tay
    WitnessSigning --> PendingHospitalSignature: ký thành công
    WitnessSigning --> PendingWitnessSignature: từ chối / hết hạn / lỗi
    PendingHospitalSignature --> HospitalSigning: gửi yêu cầu SmartCA
    HospitalSigning --> Completed: ký thành công
    HospitalSigning --> PendingHospitalSignature: từ chối / hết hạn / lỗi
    Completed --> Revoked: thu hồi (bắt buộc lý do)
    Cancelled --> [*]
    Revoked --> [*]
```

`PendingHospitalSignature`/`HospitalSigning` tương ứng `PendingDoctorSignature`/`DoctorSigning` trong kế hoạch: người ký phía bệnh viện được cấu hình theo mẫu, không nhất thiết là bác sĩ.

---

## 7. Quy ước API

| Chủ đề | Quy ước |
|---|---|
| Đường dẫn | `/api/v1/<tài-nguyên>` (REST, danh từ số nhiều, kebab-case) |
| Định dạng | JSON camelCase; thời gian ISO 8601 UTC |
| Lỗi | ProblemDetails (RFC 9457), `title` tiếng Việt, có `traceId`; không lộ stack trace hay câu lệnh SQL |
| Phân trang | `?page=&pageSize=` (tối đa 100) → `{ items, page, pageSize, totalCount }` |
| Health | `GET /health` (liveness, không kiểm tra phụ thuộc), `GET /health/ready` (kiểm tra SQL Server) |
| Tài liệu | OpenAPI tại `/openapi/v1.json`, **chỉ bật ở môi trường Development** |
| Bảo mật | Security headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, CSP), HSTS ngoài Development, CORS chỉ cho origin cấu hình |

---

## 8. Xác thực, phân quyền và nhật ký audit

### 8.1. Phiên đăng nhập

```mermaid
sequenceDiagram
    participant B as Trình duyệt (SPA)
    participant A as API
    participant D as SQL Server
    B->>A: POST /auth/login {userName, password}
    A->>D: Kiểm tra mật khẩu (PBKDF2), khóa tạm sau 5 lần sai
    A->>D: Lưu băm refresh token (họ token mới) + audit Auth.LoginSucceeded
    A-->>B: accessToken (JWT 15 phút, giữ trong bộ nhớ) + Set-Cookie consent_rt (HttpOnly, SameSite=Strict)
    B->>A: GET /api/v1/... (Authorization: Bearer)
    Note over B,A: Access token sắp hết hạn hoặc trang được tải lại
    B->>A: POST /auth/refresh (cookie + X-Requested-With)
    A->>D: Thu hồi token cũ (rotated), cấp token mới cùng họ
    A-->>B: accessToken mới + cookie mới
    Note over A,D: Token đã bị thay thế mà bị dùng lại → thu hồi cả họ + audit
```

| Thành phần | Thiết kế |
|---|---|
| Mật khẩu | Băm bằng `PasswordHasher` của ASP.NET Core Identity (PBKDF2 có salt, tự nâng cấp tham số khi đăng nhập). Chính sách: ≥ 10 ký tự, chữ hoa, chữ thường, số, ký tự đặc biệt, không chứa tên đăng nhập |
| Chống dò tài khoản | Cùng thông báo cho sai tên và sai mật khẩu; vẫn băm mật khẩu khi tài khoản không tồn tại để thời gian phản hồi tương đương; trạng thái "bị khóa bởi quản trị" chỉ báo khi mật khẩu đúng |
| Khóa tạm | 5 lần sai liên tiếp → khóa 15 phút (cấu hình `Auth:*`) |
| Access token | JWT HMAC-SHA256, 15 phút, claim: `sub`, `name`, `full_name`, `dept`, `role`, `perm`. Khóa ký ≥ 32 byte; thiếu khóa thì API không khởi động |
| Refresh token | 32 byte ngẫu nhiên, chỉ lưu SHA-256; cookie `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/api/v1/auth`; hạn 12 giờ, xoay vòng mỗi lần dùng; phát hiện dùng lại → thu hồi cả họ token |
| CSRF | Cookie `SameSite=Strict` + bắt buộc header `X-Requested-With` ở endpoint dùng cookie |
| Giới hạn tần suất | Đăng nhập/đổi mật khẩu 10 lần/phút/IP, làm mới phiên 30 lần/phút/IP (cấu hình `RateLimiting:*`) |
| Phía trình duyệt | Access token chỉ trong bộ nhớ; tự làm mới trước khi hết hạn; khi gặp 401 thì làm mới một lần rồi gửi lại; đăng xuất chủ động không giữ lại đường dẫn cũ (máy dùng chung) |

### 8.2. Phân quyền

- **Mặc định an toàn:** `FallbackPolicy` yêu cầu đăng nhập cho mọi endpoint; chỉ endpoint đánh dấu `[AllowAnonymous]` (đăng nhập, làm mới, đăng xuất, health, ảnh nhận diện `/api/v1/branding/*`: khung chữ ký và logo bệnh viện, quyết định 61) mới mở.
- **Theo quyền:** `[HasPermission(Permissions.UsersManage)]` tạo policy động `perm:<mã>` kiểm tra claim `perm` trong access token. Ghi nhiều quyền trong một thuộc tính (`[HasPermission(A, B)]`) là có một trong các quyền đó thì được; nhiều thuộc tính là phải có đủ.
- **Quyền thuộc vai trò:** người dùng có nhiều vai trò; quyền hiệu lực là hợp các quyền. Vai trò `ADMIN` luôn có toàn bộ quyền và không sửa được. Quản trị thêm được vai trò (quyết định 40): mã do máy chủ sinh từ tên với tiền tố `VT_` (không trùng mã vai trò có sẵn, kể cả vai trò có sẵn thêm ở bản sau, vì bộ khởi tạo nhận vai trò theo mã), không đổi về sau; vai trò có sẵn (`IsSystem`) đổi được tên, mô tả nhưng không xóa được; vai trò tự tạo chỉ xóa được khi không còn tài khoản nào mang nó (khóa ngoại `UserRoles` cũng chặn) và không mẫu phiếu nào dùng mã đó trong cấu hình ký. Quyền `kiosk.use` chỉ thuộc vai trò `KIOSK`. Thay đổi quyền có hiệu lực ở lần làm mới token tiếp theo (≤ 15 phút); khóa tài khoản thu hồi refresh token ngay.
- **Phạm vi theo khoa:** access token chứa khoa chính của người dùng (`dept`), mỗi khoa/phòng khác một claim `dept_other` (quyết định 41) và quyền `scope.all_departments` cho vai trò toàn viện. `ICurrentUser.DepartmentIds` là mọi khoa của người dùng (khoa chính đứng đầu; token cấp trước khi có khoa khác chỉ có khoa chính), dùng để lọc phiếu, báo cáo, xuất dữ liệu và báo cáo điều dưỡng theo khoa (mục 8.6). Khoa chính là khoa mặc định khi lập phiếu, lập báo cáo điều dưỡng và là khoa của phiếu làm trên kiosk (tài khoản kiosk chỉ có một khoa). Tối đa 20 khoa khác để access token gọn. **Người bệnh** (quyết định 41): người không có `scope.all_departments` chỉ thấy trong danh sách, và khi tìm theo họ tên, người bệnh có phiếu ở các khoa của mình, có phiếu mình lập, hoặc hồ sơ mình tạo (`Patients.CreatedByUserId`); tìm đúng mã người bệnh hoặc đủ 12 số CCCD thì ra mọi người bệnh (lọc ở `PatientRepository.SearchAsync`, `EXISTS` trên `ConsentForms` theo chỉ mục `PatientId`). Xem hồ sơ theo mã định danh không lọc thêm, vì người bệnh khoa khác chuyển đến phải tìm ra được để lập phiếu; phiếu trong hồ sơ vẫn lọc theo khoa.
- **Giao diện:** menu và nút được ẩn/hiện theo quyền; trang không có quyền hiển thị 403. Đây chỉ là trải nghiệm người dùng, kiểm soát thật luôn nằm ở API.
- **Chế độ bảo trì (quyết định 53):** `MaintenanceModeMiddleware` chạy sau `UseAuthentication`, trước `UseAuthorization`. Đang bảo trì (`MaintenanceService`, trạng thái ở `SystemSettings` khóa `Maintenance.*`, giữ trong bộ nhớ 5 giây bằng `MaintenanceStateCache` dùng chung) thì yêu cầu không có claim `perm` = `system.maintenance` nhận `503` mã `system.maintenance`, trừ endpoint gắn `[AllowDuringMaintenance]` (health, nhãn môi trường, trạng thái bảo trì, đăng nhập/làm mới phiên/đăng xuất); token đăng nhập sai/hết hạn (không phải token phiên ký hợp lệ) vẫn trả `401` để giao diện làm mới phiên. `AuthService` từ chối đăng nhập (sau khi đúng mật khẩu) và làm mới phiên của tài khoản không có quyền mà không thu hồi refresh token. Giao diện: `http.ts` báo mọi phản hồi `503` cho `maintenanceStore`; `MaintenanceGate` (route gốc) che trang đang mở bằng màn hình bảo trì (trang vẫn giữ nguyên bên dưới), hỏi `GET /api/v1/maintenance` để biết lúc hết; `503` không có mã (IIS khi API dừng) thì hết là tải lại trang.
- **Truy cập theo mạng (quyết định 80):** `NetworkAccessMiddleware` chạy ngay sau `MaintenanceModeMiddleware`. Khi quản trị bật (`NetworkAccessService`, trạng thái ở `SystemSettings` khóa `NetworkAccess.*`, giữ trong bộ nhớ 5 giây bằng `NetworkAccessStateCache`), yêu cầu có access token hợp lệ mà không có claim `perm` = `access.remote` và địa chỉ máy (`Connection.RemoteIpAddress` sau `UseForwardedHeaders`; IPv4 viết dạng IPv6 được đổi về IPv4; không rõ địa chỉ là ở ngoài) không thuộc các dải mạng của bệnh viện (`InternalNetworks`, domain) nhận `403` mã `auth.outside_network`. Endpoint `[AllowAnonymous]` và token phiên ký (scheme riêng, không xác thực ở scheme mặc định) không bị chặn. `AuthService` chặn đăng nhập (một câu báo cho mọi trường hợp, không kiểm tra mật khẩu, không tính lần sai với tài khoản không được dùng từ ngoài) và làm mới phiên (không thu hồi). Quyền `access.remote` không thuộc toàn quyền của vai trò Quản trị hệ thống (`PermissionCatalog.AdministratorCodes`). Giao diện: `http.ts` báo `403 auth.outside_network` cho `networkAccessStore`; `AuthProvider` đóng phiên, trang đăng nhập hiện lý do.
- **Tài khoản đơn vị gửi mẫu (quyết định 118):** người ngoài bệnh viện, đăng nhập từ internet. `SampleUnitAccessMiddleware` chạy ngay sau `NetworkAccessMiddleware`, trước `UseAuthorization`: yêu cầu có claim `perm` = `samples.register` hoặc `role` = `SAMPLE_UNIT` (tài khoản còn phải đổi mật khẩu tạm chưa có quyền nào trong token) nhận `403` mã `samples.unit_scope` ở mọi endpoint, trừ endpoint `[AllowAnonymous]` và endpoint gắn `[AllowSampleUnit]` (phân hệ gửi mẫu `/api/v1/sample-registrations`, `GET /auth/me`, `POST /auth/change-password`, `GET /features`). Từ chối là mặc định, nên endpoint của phân hệ khác, kể cả endpoint thêm sau này và endpoint để dịch vụ tự kiểm tra quyền, không mở cho người ngoài. Endpoint chỉ dành cho bệnh viện của phân hệ gửi mẫu (quyết định 119: tra phiếu theo số `GET /sample-registrations/by-number`, nhận mẫu, hủy nhận mẫu, hạn nhận mẫu `/sample-settings`) đặt ở controller riêng không gắn `[AllowSampleUnit]`, dù chung tiền tố đường dẫn. Quyền `samples.register` chỉ thuộc vai trò `SAMPLE_UNIT` (quyền cố định `samples.register`, `access.remote`; `Role.SetPermissions` và `RoleService` từ chối gán cho vai trò khác, không nằm trong toàn quyền của Quản trị hệ thống); tài khoản mang vai trò này không có vai trò khác, không thuộc khoa/phòng nào và phải gắn với một đơn vị đang dùng (`UserAdminService`). `SampleRegistrationService` đọc đơn vị của tài khoản từ CSDL ở mỗi yêu cầu (không đưa vào token): đổi đơn vị, ngưng dùng đơn vị có hiệu lực ngay; tài khoản đơn vị chỉ thấy phiếu của đơn vị mình (phiếu đơn vị khác trả `404`). Truy cập theo mạng: tài khoản đơn vị không có máy nào trong mạng bệnh viện, nên `AuthService` (đăng nhập, làm mới phiên) và `NetworkAccessMiddleware` cho tài khoản mang vai trò `SAMPLE_UNIT` dùng từ ngoài cả khi còn phải đổi mật khẩu tạm (nhân viên thì lần đăng nhập đầu vẫn phải ở trong bệnh viện); lúc đó token chưa có quyền nào, chỉ đổi được mật khẩu. Tài khoản đơn vị không phải nhân viên (`PermissionCatalog.NonStaffCodes` gồm các quyền màn hình, `samples.register`, `access.remote`): giao diện không hiện *Tổng quan*, chấm công, phòng họp, trình ký; menu chỉ có *Gửi mẫu CLS* và *Hỗ trợ*, trang hướng dẫn chỉ hiện mục 18 (lọc hiển thị, không phải kiểm soát truy cập: tệp hướng dẫn là tệp tĩnh của giao diện).

### 8.3. Nhật ký audit

- `AuditSaveChangesInterceptor` (EF Core) ghi **trong cùng giao dịch** mọi thao tác tạo/sửa/xóa trên thực thể `IAuditableEntity` (khoa, người dùng, vai trò, gán vai trò, gán quyền, người bệnh, người đại diện, mẫu phiếu, phiên bản mẫu, phiếu): người thực hiện, IP, User-Agent, mã truy vết, giá trị trước/sau.
- Che dữ liệu nhạy cảm: `PasswordHash` luôn ghi `***`; bỏ qua thuộc tính kỹ thuật (`RowVersion`, bộ đếm đăng nhập sai…), vốn đã có sự kiện xác thực riêng.
- Sự kiện xác thực được ghi tường minh: đăng nhập thành công/thất bại, khóa tạm, đăng xuất, đổi mật khẩu, phát hiện dùng lại refresh token.
- **Chỉ ghi thêm:** không có API sửa/xóa; `ConsentDbContext` từ chối lưu nếu bản ghi audit bị sửa/xóa; trigger `TR_AuditLogs_AppendOnly` trong SQL Server chặn mọi `UPDATE`/`DELETE` (kể cả truy cập trực tiếp CSDL).

### 8.4. Bảo vệ dữ liệu người bệnh

| Biện pháp | Cách làm |
|---|---|
| Mã hóa cột | Số CCCD, số CMND cũ, số điện thoại, mã thẻ BHYT (người bệnh và người đại diện) mã hóa **AES-256-GCM** (có xác thực toàn vẹn, nonce ngẫu nhiên). Định dạng lưu `v1:` + Base64 để xoay vòng khóa sau này. Thực hiện trong suốt bằng EF Core value converter: Domain và Application làm việc với giá trị gốc |
| Chỉ mục mù | `CitizenIdHash` = HMAC-SHA256 (khóa bí mật riêng) của số CCCD, cập nhật tự động bằng `BlindIndexInterceptor`. Dùng để tìm chính xác và **chặn trùng bằng chỉ mục duy nhất trong CSDL**. Khác SHA-256 thường: không thể thử hết 10^12 số CCCD nếu không có khóa |
| Khóa | `DataProtection:FieldEncryptionKey` và `DataProtection:BlindIndexKey`, mỗi khóa 32 byte ngẫu nhiên, hai khóa phải khác nhau; thiếu khóa thì API không khởi động. **Mất khóa mã hóa = mất dữ liệu đã mã hóa**: phải sao lưu khóa an toàn, tách khỏi bản sao lưu CSDL |
| Không đưa vào URL | Tra cứu theo CCCD dùng `POST` với body; danh sách không bao giờ trả số đầy đủ |
| Che khi hiển thị | API danh sách che số CCCD (`0361******25`); giao diện che CCCD/SĐT/BHYT mặc định, bấm biểu tượng con mắt mới hiện số đầy đủ |
| Nhật ký truy cập | Mỗi lần xem hồ sơ (`Patients.Viewed`) và tra cứu CCCD (`Patients.LookedUp`) đều được ghi, không ghi số CCCD |
| Audit | Thuộc tính gắn `[SensitiveData]` luôn được che `***` trong nhật ký thay đổi |
| QR | Chuỗi QR gốc không được lưu; chỉ lưu các trường đã kiểm tra |
| Watermark (quyết định 115) | PDF tải ở trang *Xuất PDF* có watermark người xuất và giờ xuất (xem 8.9). Các trang có menu, màn hình theo dõi kết quả nguy cấp và cửa sổ nhỏ của khung chép thông tin phủ lớp `ScreenWatermark` (`position: fixed`, `pointer-events: none`, `aria-hidden`, ảnh nền SVG lặp ghi `<họ tên> · <tên đăng nhập>` và ngày giờ, cập nhật mỗi 30 giây, ẩn khi in). Không phủ ở đăng nhập, kiosk, trang người bệnh ký, màn hình có mã QR để quét và trang in. Watermark là biện pháp răn đe, truy vết ảnh chụp màn hình, không thay cho phân quyền |

### 8.5. Quét CCCD và tích hợp HIS

- **Bàn phím trên màn hình kiosk (quyết định 161):** `KioskKeyboards.tsx`, xếp như bàn phím điện thoại; Telex là hàm thuần `typeTelex` trong `vietnameseInput.ts`, có test.
- **Quét CCCD không gọi HIS (quyết định 160):** kiosk (`CitizenIdCard`) và màn hình tiếp nhận chỉ dùng dữ liệu trên mã QR và hồ sơ đã có trong phần mềm. `IPatientSource` chỉ được gọi khi người dùng chủ động nhập mã người bệnh hoặc số CCCD, và khi gắn lượt tiếp nhận.
- **Đọc QR:** phân tích ở trình duyệt (`cccdQrParser.ts`) để điền form ngay. Hỗ trợ máy quét 2D chế độ bàn phím (nội dung + Enter) và camera (`@zxing/browser`, chỉ tải khi mở camera, cần HTTPS). Màn hình nhân viên và kiosk dùng chung `QrCameraView`: camera bật khi khung hình được vẽ (đặt bên trong nội dung hộp thoại, vì Ant Design vẽ nội dung hộp thoại sau lần vẽ đầu) và tắt khi khung bị gỡ; cùng mã còn trong khung hình thì không báo lại. Mã QR trên thẻ CCCD nhỏ nên `QrCameraView` xin camera 1920×1080 và dùng bộ đọc riêng (`cccdQrReader.ts`, lớp con của `BrowserQRCodeReader`): luân phiên đọc cả khung hình và vùng giữa khung hình (62% cạnh ngắn, chứa trọn khung vuông hướng dẫn) phóng lên khoảng 960 điểm ảnh, chế độ dò kỹ `TRY_HARDER`, nghỉ 100 ms giữa hai lần đọc (quyết định 39). Hình được lật như soi gương, trừ khi trình duyệt ghi camera là camera sau (`facingMode: environment`). Kiosk dò camera bằng `enumerateDevices` và quyền camera của trang (`navigator.permissions`), đều không hỏi quyền; có camera và không bị chặn thì đọc từ camera song song với máy quét, không có, bị chặn hoặc lỗi thì chỉ dùng máy quét (quyết định 34). Máy quét chưa cài đọc tiếng Việt gõ mỗi byte UTF-8 thành một ký tự Windows-1252/1258 ("Ä‘Æ°á»ng"): bộ đọc đổi ngược từng trường thành byte rồi đọc lại UTF-8 (trước khi chuẩn hóa NFC; chữ tiếng Việt đúng không đổi ngược được nên không bị sửa nhầm). Địa chỉ vẫn còn ký tự lạ thì bị bỏ, kèm cảnh báo, để không lưu chữ hỏng vào hồ sơ và phiếu (quyết định 37). Máy quét bỏ hẳn chữ có dấu thì chuỗi không còn chữ có dấu nào và có chữ không nguyên âm ("ng", "Bnh"): địa chỉ bị bỏ, họ tên bị coi là không đáng tin (`isUnreliableName`); kiosk chỉ dùng tiếp khi bệnh viện đã có hồ sơ, không lập hồ sơ mới bằng họ tên hỏng. Có cảnh báo khi họ tên có ký tự lạ hoặc số CCCD không khớp ngày sinh/giới tính. Máy chủ kiểm tra lại mọi trường (`PatientRequestValidator`, `CitizenIdNumber`).
- **HIS — hiện chưa kết nối (ADR-017):** mặc định `His:Provider=None` → `DisabledHisGateway`: không gọi ra ngoài, tra cứu trả `hisStatus: "Disabled"`, không đối chiếu khi lưu; giao diện (qua `GET /api/v1/features`) ẩn mọi thông tin HIS và mã người bệnh được nhập tay.
- **Khi bật lại HIS:** `IHisGateway` (Application) có `FakeHisGateway` (Infrastructure, `His:Provider=Fake`) cho phát triển/kiểm thử; **API từ chối khởi động nếu dùng HIS giả lập ở Production** (để không sinh mã người bệnh/thẻ BHYT không có thật). Kết nối FPT eHospital sẽ là một cài đặt khác của cùng interface. Mọi lời gọi HIS có thời gian chờ (`His:TimeoutSeconds`); HIS lỗi không chặn việc tiếp nhận (cho nhập tay, đánh dấu "Chưa đối chiếu HIS").
- **Đối chiếu khi lưu (khi đã kết nối HIS):** máy chủ tự gọi HIS lúc tạo/cập nhật hồ sơ để đặt `HisVerifiedAtUtc`, không tin cờ do client gửi.
- **Danh mục khoa/phòng từ HIS (quyết định 42):** `IDepartmentSource` (Application) do `ApiDepartmentSource` (Infrastructure) cài đặt, gọi `GET api/v1/departments` của API thông tin người bệnh (câu truy vấn `PatientInfo:DepartmentQuery` do phòng CNTT viết, chỉ trả mã và tên khoa). Đã cấu hình `PatientSource:Provider = Api` thì `DepartmentService` chặn thêm, sửa, xóa khoa và chỉ cập nhật danh mục qua `SyncFromHisAsync`: ghép theo mã HIS, rồi theo tên với khoa nhập tay trước đây (giữ `Id` nên người dùng, phiếu, báo cáo đã gắn không đổi), thêm khoa mới, khoa không còn trên HIS thì ngừng sử dụng. HIS lỗi hoặc trả về rỗng thì không đổi gì. Chưa cấu hình API thì `DisabledDepartmentSource`: danh mục quản lý trong phần mềm như trước.
- **Nhập liệu bằng giọng nói (quyết định 136):** làm hoàn toàn ở giao diện bằng Web Speech API của trình duyệt (`components/dictation`): một nút micro nổi gắn ở `AppLayout` theo dõi ô nhập chữ đang có con trỏ và chèn lời nhận dạng (`vi-VN`) vào ô theo cách React nhận ra thay đổi; tự kiểm tra trình duyệt, https, `Permissions-Policy`, thiết bị `audioinput`, quyền micro và khóa nút kèm lý do. Máy chủ không nhận âm thanh hay lời đọc; chỉ có công tắc `Dictation.Enabled` (`DictationSettingsService`, mặc định tắt, `settings.manage`) và `GET api/v1/features/dictation` cho mọi tài khoản đã đăng nhập. Header `Permissions-Policy` của site giao diện đổi `microphone=()` thành `microphone=(self)`; API giữ `microphone=()`.
- **Tài khoản HIS (quyết định 149):** `IHisAccountSource` (Application) do `ApiHisAccountSource` gọi `PatientInfo.Api`; không có đường đọc thẳng CSDL. `PatientInfo.Api` dùng **chuỗi kết nối riêng** chỉ được `SELECT` vài cột và `EXECUTE` một thủ tục, nên tài khoản đọc thông tin người bệnh vẫn bị cấm `EXECUTE`. Mỗi lần xem quyền ghi audit.
- **Y lệnh điều trị từ HIS cho kết quả nguy cấp (quyết định 135):** `ITreatmentOrderSource` (Application) do `ApiTreatmentOrderSource` (gọi `POST api/v1/treatment-orders/search` của API thông tin người bệnh, câu truy vấn `PatientInfo:TreatmentOrderQuery`), `DatabaseTreatmentOrderSource` hoặc `DisabledTreatmentOrderSource` (Infrastructure) cài đặt, chọn theo `PatientSource:Provider` như các nguồn HIS khác. `CriticalResultService` chỉ nhận **mã y lệnh** từ trình duyệt rồi **đọc lại HIS** lúc kết thúc: nội dung, giờ, người ra y lệnh lấy từ HIS, giờ đổi từ giờ bệnh viện sang UTC; y lệnh trước giờ báo khoa nhận bị loại. Aggregate `CriticalResult` giữ bản chép (`CriticalResultOrder`, bảng `CriticalResultOrders`, migration `AddCriticalResultOrders`), tự tính hướng xử trí và giờ xử trí (giờ y lệnh sớm nhất); lưu tạm (`SaveActionDraft`) không đổi trạng thái. Chỉ đọc HIS.
- **Đẩy PDF phiếu đã ký lên HIS (quyết định 196):** đường ghi duy nhất sang HIS, tách khỏi đường đọc. `IEmrGateway` (Application) do Infrastructure cài đặt theo `EmrSend:Target`: chưa đặt là `DisabledEmrGateway`, `Simulated` là HIS giả lập trong bộ nhớ (không gọi mạng), `Test`/`Production` là `EmrGateway`. `EmrSendOptionsValidator` chặn khởi động khi máy chủ kiểm thử trỏ tới HIS thật hoặc ngược lại. `EmrGateway` tải tệp lên dịch vụ lưu tệp của HIS rồi `INSERT` một dòng đính kèm bằng **tài khoản SQL riêng** (không `UPDATE`, `DELETE`), đọc lại trong cùng giao dịch. Bảng `EmrSubmissions` giữ mỗi bản ký một dòng (duy nhất theo HIS, loại phiếu, phiếu, giờ ký) với mã đối chiếu tự sinh: nhận chỗ trước khi gọi HIS, hỏi HIS theo mã đó trước khi ghi lại, nên gửi đồng thời hay ngắt giữa chừng không sinh file trùng. PDF đã gửi lưu ở kho tệp kèm mã băm. Chỗ đã ghi (loại tài liệu, thư mục, cây) lưu theo từng lần gửi, nên đổi nơi lưu của mẫu không làm sai phiếu đã gửi. Câu hỏi "lượt này đã có file chưa" đếm theo loại tài liệu và thư mục, cả phía HIS lẫn phía phần mềm, vì nhiều mẫu có thể chung một loại (quyết định 207). `HisAccountLinks` chỉ có mã, tên nhân viên HIS; mật khẩu chỉ đi qua bộ nhớ một lần để HIS xác nhận. Danh mục loại tài liệu, cây bệnh án để chọn nơi lưu chỉ đọc được khi người đó đã được HIS xác nhận (quyết định 201). Nơi lưu ở cây nội trú (`EmrFilingPlaces.FolderInpatient`, quyết định 205) dùng ba câu SQL riêng để phần nội trú lỗi không kéo theo phiếu ngoại trú; máy chủ tra bệnh án nội trú của lượt trước khi nhận chỗ trong `EmrSubmissions`, HIS chưa có bệnh án thì không lưu gì. **Tự gửi (quyết định 206):** `EmrWorker` (Api) mỗi phút gọi `EmrQueueRunner` một lượt. Hàng chờ không có bảng riêng: phiếu tới lượt tìm bằng một câu SQL trên bảng phiếu và `EmrSubmissions` (`IEmrRepository.ListDueAsync`), nên không có gì phải đồng bộ khi phiếu bị thu hồi, mở lại hay đổi nơi lưu. Mỗi phiếu chạy trong một phạm vi DI riêng, trước khi gửi thì xét lại mọi điều kiện, và dùng chung `EmrSender` với nút gửi tay. Người đứng tên lưu cùng lần ghi vào HIS, nên lần sau HIS báo đã có file thì vẫn ghi đúng người của lần đó. Lần gửi lỗi ghi `NextAttemptAtUtc`; HIS lỗi thì cả hàng nghỉ (`EmrQueueState`, trong bộ nhớ: khởi động lại thì thử ngay). `EmrFormFacts.State` là một quy tắc duy nhất cho trạng thái phiếu ở danh sách, trang phiếu và bảng đối chiếu. `IEmrGateway` phân loại lỗi (`EmrFault`): tạm thời, sai cấu hình, chưa rõ. Hai máy chủ cùng chạy (lúc IIS khởi động lại pool) không gửi trùng vì chỗ trong `EmrSubmissions` là duy nhất và hỏi HIS theo mã đối chiếu trước khi ghi lại.
- **Đọc thẳng view trên CSDL chung (quyết định 103):** `PatientSource:Provider = Database` thay các nguồn `Api*Source` bằng `Database*Source` (Infrastructure, `DatabasePatientSources.cs`) cho cả bốn giao diện `IPatientSource`, `IEncounterSource`, `IDailyStatisticsSource`, `IDepartmentSource` (giao diện thứ năm, danh mục EMR, đã bỏ ở quyết định 113). `HisDatabaseReader` chạy câu truy vấn cấu hình (`PatientSource:Query`…, cùng quy tắc với `PatientInfo:*`) bằng `Microsoft.Data.SqlClient`, giá trị qua tham số, giới hạn số dòng; ánh xạ cột như PatientInfo.Api. Application không đổi. Lỗi SQL trả trạng thái `Unavailable`, nhật ký chỉ ghi mã lỗi.

### 8.6. Mẫu phiếu, phiếu đồng thuận và PDF

- **Mẫu là dữ liệu, không phải code (ADR-019):** mỗi phiên bản mẫu lưu một định nghĩa JSON gồm phần, khối nội dung và trường nhập liệu (10 kiểu khối, điều kiện hiển thị, câu hỏi tính điểm). Đặc tả ở mục 6b của [tài liệu API](api.md). `TemplateDefinitionValidator` kiểm tra định nghĩa khi lưu nháp và kiểm tra lại khi phát hành. Phiên bản đã phát hành không sửa được: muốn đổi thì tạo phiên bản mới. Phiếu lưu `TemplateVersionId` nên luôn hiển thị và in theo đúng phiên bản đã dùng.
- **Một logic, hai nơi chạy:** giao diện (`DynamicForm`, `templateLogic.ts`) dựng form từ định nghĩa và tính điều kiện hiển thị, tổng điểm ngay khi nhập. Máy chủ (`FormDataEvaluator`) là nơi quyết định: chuẩn hóa kiểu dữ liệu, bỏ trường lạ, kiểm tra bắt buộc/định dạng và tính điểm. Lưu nháp giữ cả giá trị của trường đang ẩn (ví dụ số thẻ BHYT điền sẵn) nhưng không kiểm tra. Trình ký bỏ các giá trị đó, để nội dung đem ký chỉ gồm những gì hiển thị trên phiếu.
- **Đóng băng khi trình ký (ADR-022):** thông tin người bệnh và người ký (người bệnh hoặc người đại diện) được chép vào phiếu. Sửa hồ sơ sau đó không làm đổi phiếu đang chờ ký; trả về nháp thì bỏ bản đóng băng.
- **Mã hóa:** nội dung phiếu (`DataEncrypted`) và bản đóng băng (`SnapshotEncrypted`) có dữ liệu cá nhân nên được mã hóa AES-256-GCM như các cột khác (mục 8.4). Hai thuộc tính này gắn `[SensitiveData]` nên nhật ký audit chỉ ghi `***`.
- **Phạm vi khoa:** người dùng thấy phiếu của các khoa của mình (khoa chính và khoa khác, quyết định 41), phiếu do mình lập, hoặc mọi phiếu nếu có `scope.all_departments`. Lọc ở câu truy vấn (danh sách: `DepartmentId IN (các khoa) OR CreatedByUserId = người dùng`) và ở từng thao tác (xem, sửa, PDF). Phiếu ngoài phạm vi trả `404`, không tiết lộ phiếu có tồn tại. Người lập chọn khoa của phiếu (quyết định 19, mặc định khoa chính), bằng mẫu đang phát hành dùng cho khoa đó.
- **Số phiếu:** `PDT-<năm>-<6 chữ số>`. Số thứ tự lấy từ sequence `ConsentFormNumbers` của SQL Server, nên không trùng khi nhiều quầy lập cùng lúc. Số tăng liên tục, không đặt lại theo năm. Năm theo giờ Việt Nam.
- **PDF (ADR-020):** `IConsentPdfRenderer` (Application) do `MigraDocConsentPdfRenderer` (Infrastructure) cài đặt. File A4 gồm tiêu đề hành chính (tên đơn vị lấy từ cấu hình `Hospital:*`), mã mẫu và số phiếu, tiêu đề, khối thông tin người bệnh, nội dung theo định nghĩa (chỉ trường đang hiển thị), khối chữ ký và số trang. Phiếu chưa hoàn tất in dòng "BẢN XEM TRƯỚC – CHƯA CÓ CHỮ KÝ". Sprint 3 sinh PDF mỗi lần xem, không lưu file. Từ Sprint 4, PDF đã ký được lưu kèm SHA-256. Mỗi lần xem chi tiết phiếu và mỗi lần tải PDF đều ghi nhật ký (`ConsentForms.Viewed`, `ConsentForms.PdfViewed`).
- **Xem PDF trên giao diện:** trình duyệt tải PDF qua API (có xác thực) rồi hiển thị trong khung bằng địa chỉ `blob:`. Vì vậy CSP của web có thêm `frame-src blob:`. Chỉ script của chính ứng dụng tạo được địa chỉ này. Khi triển khai bằng IIS phải đặt cùng CSP như `frontend/nginx.conf`.
- **Chép thông tin phiếu (quyết định 197):** `GET consent-forms/{id}/copy-info` trả định nghĩa mẫu, câu trả lời đang hiển thị và nhân thân trên phiếu; giao diện (`copyFields.ts`) xếp ô theo màn hình tiếp nhận của HIS, danh sách ô chỉ phụ thuộc mẫu nên hàng Excel của các phiếu cùng mẫu thẳng cột. Nhân thân người bệnh chỉ lấy từ hồ sơ hoặc trường có `prefill`; mẫu đặt trùng tên trường cho người khác (người nhận kết quả, cha mẹ) thì đó là ô riêng ở khối cuối, mang nhãn của mẫu. Riêng quốc tịch không có nguồn điền sẵn nên nhận theo tên trường và nhãn *Quốc tịch*. Bộ nhớ tạm ghi bằng sự kiện `copy` của trang chứa nút vừa bấm (giữ nguyên `text/html`), không được thì `navigator.clipboard` (`utils/clipboard.ts`). Cửa sổ nhỏ là Document Picture-in-Picture (`smallWindow.ts`): cùng một cây React vẽ sang trang khác bằng portal nên khung dùng thẻ HTML và lớp `.copy-*` thay cho Ant Design; cửa sổ nằm trên phần mềm khác nên tự ghi nhãn môi trường kiểm thử, đóng khi rời trang hoặc bảo trì. Dữ liệu của khung chỉ gọi một lần mỗi lần mở (mỗi lần gọi là một dòng nhật ký) và bỏ khỏi bộ nhớ khi đóng.
- **Phiếu nhận định ban đầu ngoại trú (quyết định 137):** phân hệ riêng `OutpatientAssessments` (Domain: aggregate `OutpatientAssessment` Nháp → Hoàn tất → Mở lại; Application: `OutpatientAssessmentService`; Persistence: bảng `OutpatientAssessments`, sequence số phiếu) **dùng lại bộ máy mẫu phiếu** thay vì viết form riêng: nội dung phiếu là một `TemplateDefinition` đóng kèm (tài nguyên nhúng `Definitions/QT-KNGT-BM10-v{n}.json`, có số phiên bản, phiếu ghi phiên bản lúc lập), `FormDataEvaluator` kiểm tra và tính điểm, `DynamicForm` dựng giao diện, `ConsentPdfDocument` với `StaffOnly = true` in phiếu chỉ có chữ ký nhân viên. Không đi qua vòng đời phiếu đồng thuận (không có người bệnh ký, không trình ký). Lượt tiếp nhận lấy qua `ConsentEncounterService` (máy chủ tự tra lại HIS khi lập); ràng buộc duy nhất (người bệnh, số lượt) bảo đảm một phiếu mỗi lượt. Kế thừa là sao chép một danh sách trường cố định (`OutpatientAssessmentDefinitions.InheritedKeys`) từ phiếu hoàn tất gần nhất vào bản nháp mới, ghi lại nguồn; không liên kết động giữa hai phiếu. **Bản in (quyết định 141)** có bố cục riêng theo bản giấy (`MigraDocConsentPdfRenderer.Assessment.cs`, dùng khi `StaffOnly`), không qua bộ dựng chung của phiếu đồng thuận. Nhóm bệnh nhi/người lớn do `AssessmentSettingsService` (số tháng trong `SystemSettings`) quyết định ở máy chủ; phiếu lưu số tháng lúc ký để bản in của phiếu đã ký không đổi. **Phiếu dành cho bác sĩ (quyết định 165)** là cùng aggregate với `Kind = Doctor`: định nghĩa riêng (`QT-KNGT-BM10-BS-v{n}.json`), quyền riêng, bố cục in riêng (`…Assessment.Doctor.cs`); mức nguy cơ gợi ý được suy ra từ phiếu điều dưỡng lúc đọc (`DoctorAssessmentDefinition`), chỉ ghi vào phiếu bác sĩ lúc lập hoặc khi bác sĩ bấm dùng.

### 8.7. Ký tay trên máy tính bảng

- **Chế độ ký do máy chủ kiểm soát (ADR-023):**
  - Nhân viên mở phiên ký, nhận *token phiên ký*: JWT cùng khóa ký nhưng đối tượng nhận riêng (`<Audience>:signing`), hạn `Jwt:SigningTokenMinutes` (mặc định 30 phút), chứa mã phiếu và mã phiên.
  - API có scheme xác thực riêng `SigningSession`; chỉ endpoint `patient-signature` dùng scheme này. Token phiên ký bị mọi API khác từ chối, và ngược lại.
  - Phiên lưu ở phiếu (`SigningSessionId`): mở phiên mới thì phiên cũ hết hiệu lực; ký xong thì phiên bị xóa (dùng một lần).
- **Giao diện:**
  - Lấy token xong, giao diện đóng phiên đăng nhập của nhân viên (thu hồi refresh token) rồi mở màn hình `/ky-phieu`: không menu, có nút toàn màn hình.
  - Khi đang có phiên ký, mọi trang cần đăng nhập đều quay về màn hình ký (kể cả nút "Quay lại" của trình duyệt).
  - Token phiên ký chỉ nằm trong bộ nhớ: tải lại trang là mất, và lúc đó máy không còn phiên nào. Thoát chế độ ký là đăng nhập lại (sai nhiều lần thì tài khoản bị khóa tạm như đăng nhập thường).
  - Khóa ở mức thiết bị (Guided Access trên iPad, Ghim màn hình trên Android) được khuyến nghị thêm.
- **Ảnh chữ ký (ADR-024):**
  - Khung ký dùng Pointer Events (ngón tay, bút, chuột), `touch-action: none`. Nét ký chỉ nằm trong bộ nhớ trình duyệt để vẽ lại khi xoay màn hình; thứ gửi đi chỉ là ảnh PNG nền trắng.
  - Máy chủ tự giải mã PNG bằng mã của dự án (`SignatureImage`, chỉ dùng `System.IO.Compression`). Các bước: kiểm tra CRC và kích thước trước khi giải nén (chặn "bom giải nén"); từ chối khung trống; cắt sát nét ký; mã hóa lại thành PNG xám 8 bit chỉ gồm điểm ảnh.
  - Ảnh lưu mã hóa (`ImagePngEncrypted`), bị che trong audit, không có API trả ảnh riêng.
  - **Điểm chỉ tại kiosk** (quyết định 130): cùng cột này giữ ảnh dấu vân tay xám khi người bệnh điểm chỉ thay chữ ký (`Method = Fingerprint`, thêm cột `Finger`, `FingerprintConsentVersion`). Ảnh được kiểm tra riêng (`FingerprintImage`: PNG xám 8 bit, không cắt, không tô màu), không trích mẫu, không đối chiếu. Luồng dữ liệu, mô hình đe dọa và lưu trữ: ADR-031.
- **Hoàn tất (ADR-025):**
  - Người xác nhận phải có vai trò ghi trong mẫu (BR-10, quyết định 11).
  - Máy chủ dựng PDF bản cuối (ảnh chữ ký, Đồng ý/Từ chối, người đại diện, họ tên, chức danh và thời điểm xác nhận phía bệnh viện), tính SHA-256, rồi lưu file qua `IDocumentStore`.
  - `EncryptedFileDocumentStore` mã hóa AES-256-GCM bằng khóa dẫn xuất (HKDF) từ khóa mã hóa cột, đưa khóa lưu trữ vào AAD nên tráo file giữa các phiếu cũng bị phát hiện. File được ghi ra file tạm rồi mới đổi tên.
  - Mỗi lần tải PDF đã ký, máy chủ đọc đúng file đã lưu và kiểm tra lại SHA-256. Ghi file trước, lưu CSDL sau: lỗi giữa chừng chỉ để lại một file thừa.

### 8.8. Cấu hình hệ thống và siết bảo mật (Sprint 6)

- Rà soát theo OWASP ASVS cơ bản: không có lỗ hổng đã biết trong thư viện (`dotnet list package --vulnerable`, `npm audit`); xác thực và phiên (mục 8.1), phân quyền mặc định an toàn (8.2), audit (8.3), mã hóa dữ liệu (8.4), header bảo mật và CSP (API và nginx/IIS), CORS chỉ origin cấu hình, lỗi không lộ chi tiết, log không chứa dữ liệu cá nhân, giới hạn tần suất, thuật toán JWT ghim HS256, container không chạy root.
- Bổ sung ở Sprint 6 (ADR-030): giới hạn thân yêu cầu 2 MB ở Kestrel (IIS: `maxAllowedContentLength`), từ chối `Seed:DemoData` ở Production, `Cache-Control: no-store` và `Permissions-Policy` cho mọi phản hồi API, hướng dẫn đặt `AllowedHosts`.
- Màn hình 19 (ADR-029): `SettingsService` đọc/ghi bảng `SystemSettings`; `ConsentFormService` lấy tên đơn vị từ đây khi dựng PDF (mặc định từ `Hospital:*`). Phần chỉ đọc hiển thị trạng thái HIS/SmartCA, giới hạn xuất, chính sách lưu trữ.
- Độ bao phủ test (`scripts/coverage.sh`): Domain 86,7%, Application 81,2% dòng lệnh (tiêu chí ≥ 80%).

### 8.9. Xuất dữ liệu, báo cáo và tổng quan

- **Xuất dữ liệu (ADR-026):** `ConsentFormExportService` (Application) lọc trong phạm vi khoa, chọn cột từ danh mục `ConsentFormExportColumns` (tiêu đề tiếng Việt, cờ `Sensitive`), đọc phiếu lần lượt qua `IConsentFormRepository.StreamForExportAsync` (không nạp hết vào bộ nhớ) và ghi file qua `ITabularFileWriter`. Hai bản cài đặt ở Infrastructure: `XlsxTabularFileWriter` (Office Open XML viết bằng `System.IO.Compression` + `XmlWriter`, không thêm thư viện; chuỗi ghi dạng inline string nên không bao giờ thành công thức; ngày/giờ là ô ngày của Excel; dòng tiêu đề cố định, có bộ lọc; trang "Thông tin xuất") và `CsvTabularFileWriter` (UTF-8 BOM, RFC 4180, chống chèn công thức). Cột nhạy cảm che bằng `SensitiveMask` trừ khi có `exports.sensitive` và người dùng chọn xuất đầy đủ. Nội dung theo mẫu (`TemplateContentColumns`) đọc từng phiếu theo đúng phiên bản mẫu của nó và chỉ lấy trường đang hiển thị (cùng quy tắc với PDF). Giới hạn 100.000 phiếu/lần và 10 lần/phút/người dùng. Mỗi lần xuất ghi `ExportJob` (SHA-256 của file) và audit `Exports.ConsentForms`; file trả thẳng cho người dùng, không lưu trên máy chủ. Thông tin người bệnh của phiếu đã trình ký lấy từ bản đóng băng (đúng như trên phiếu đem ký).
- **Xuất PDF ra thư mục (quyết định 113, 114, 115):** `PdfExportService` (Application) liệt kê phiếu hoàn tất trong phạm vi khoa qua `IPdfExportRepository` (sắp theo thời điểm hoàn tất trước khi dựng bản ghi để EF dịch được sang SQL; lọc đã xuất/chưa xuất bằng `EXISTS` trước khi giới hạn số phiếu; trạng thái đã xuất lấy bằng `LEFT JOIN`) và dựng tên file, tên thư mục con theo mã mẫu bằng `PdfFileNameRule` (`FolderName`) theo quy tắc lưu trong `SystemSettings` (`PdfExport.FileNameRule`; giá trị lưu sai thì dùng mặc định). Tải một file: kiểm tra phạm vi, trạng thái hoàn tất, đọc PDF đã ký từ `IDocumentStore`, so SHA-256 rồi mới ghi nhật ký `ConsentForms.PdfExported`. Ghi vào thư mục làm ở trình duyệt (`folderExport.ts`, File System Access API): tuần tự từng phiếu, mỗi mẫu một thư mục con (tạo khi chưa có), không ghi đè (so mã băm file đã có, tên trùng trong cùng thư mục con thì thêm `_2`…), lỗi quyền ghi thì dừng cả lượt. Ghi xong (hoặc thấy đúng file) trình duyệt gọi `MarkExportedAsync`: entity `ConsentFormPdfExport` (Domain; một dòng mỗi phiếu, `Record`/`RecordAgain`, kiểm tra nơi ghi) lưu lần đầu, lần gần nhất, người xuất, nơi ghi, số lần; khóa duy nhất theo phiếu và `RowVersion` chặn ghi nhận trùng khi hai người xuất cùng lúc (`409`, trang thử lại). Máy chủ không ghi file ra thư mục nào. Watermark (quyết định 115): sau khi so mã băm, `PdfExportService` gọi `IPdfWatermarker` (Application; cài đặt `PdfSharpWatermarker` ở Infrastructure, PDFsharp) đóng lên mọi trang chữ mờ, nghiêng, lặp khắp trang `<họ tên> · <tên đăng nhập>` của người xuất (đọc qua `IUserRepository`) và giờ xuất, ghi SHA-256 của PDF đã ký vào thông tin tài liệu (`/ConsentSignedPdfSha256`) rồi trả file; PDF lưu trữ không đổi, lỗi đóng watermark trả `409 pdf_export.watermark_failed`, không ghi nhật ký. Trình duyệt nhận dạng file bằng giá trị đó (không có thì bằng SHA-256 của cả file) nên vẫn nhận ra file đã xuất dù watermark khác nhau.
- **Xuất PDF phiếu nhận định ngoại trú (quyết định 142):** `AssessmentPdfExportService` dùng lại phần chung của `PdfExportService` (khoảng ngày, giới hạn, đặt tên, watermark, lấy mã y tế từ HIS), chỉ thay nguồn đọc phiếu (`IOutpatientAssessmentRepository.ListForExportAsync`) và kiểm tra quyền, phạm vi khoa qua `OutpatientAssessmentService`. PDF không lưu nên mã nhận dạng file tính từ mã phiếu và thời điểm ký; ký lại thì mã khác. Lần xuất ghi trên chính `OutpatientAssessment` (`RecordPdfExport`); phiếu là *đã xuất* khi `LastExportedAtUtc >= CompletedAtUtc`. Trang `/xuat-pdf` dùng chung, chọn loại phiếu bằng tham số `loai`.
- **Báo cáo (ADR-027):** `ReportService` dùng `IConsentStatisticsRepository`, trong đó mọi phép đếm/nhóm chạy trong SQL Server trên các cột không mã hóa (khoa, mẫu, trạng thái, quyết định, người ký, thời điểm); ngày tính theo giờ Việt Nam bằng số giờ kể từ mốc 00:00 chia 24. Thời gian hoàn tất lấy danh sách số giây rồi tính trung bình, trung vị, phân vị 90 trong ứng dụng. `DashboardService` dùng cùng repository cho trang tổng quan (việc chờ tôi xác nhận = phiếu người bệnh đã ký thuộc mẫu mà người dùng có vai trò xác nhận).
- **Nhật ký (màn hình 15):** dùng `GET /audit-logs` có từ Sprint 1; giao diện dịch tên hành động và loại đối tượng sang tiếng Việt, xem chi tiết JSON đã che dữ liệu nhạy cảm.
- **Tổng quan theo chức năng (quyết định 143):** `features/dashboard/overviewSections.ts` khai báo mỗi nhóm menu một thẻ (nhóm menu, quyền, trang mở từ thẻ, component số liệu ở `moduleFigures.tsx`). Trang chỉ dựng component khi tài khoản có quyền nên không gửi yêu cầu thừa; máy chủ vẫn là nơi quyết định quyền và phạm vi khoa. Thêm chức năng: thêm một component và một dòng khai báo; `ModuleOverview.test.tsx` báo lỗi khi menu có nhóm mới mà chưa có thẻ.
- **Biểu đồ:** vẽ bằng SVG trong ứng dụng (`BarChart`), không thêm thư viện biểu đồ; có bảng ẩn cho trình đọc màn hình.

### 8.10. Hướng dẫn sử dụng trong phần mềm (quyết định 79)

- **Một nguồn:** trang **Hỗ trợ** (`/ho-tro`) hiện chính `docs/huong-dan-su-dung.md`. Plugin Vite `frontend/plugins/userGuide.ts` đưa nội dung vào mô-đun ảo `virtual:user-guide` (chỉ chunk của trang Hỗ trợ tải) kèm kích thước từng ảnh PNG (đọc phần đầu file), và chép các ảnh được dùng vào `dist/huong-dan-su-dung/` (file tĩnh, máy chủ web phục vụ như các file khác). Không có API, không lưu gì trên máy chủ. Thiếu thư mục `docs` lúc build thì mô-đun rỗng, trang báo bản cài không kèm hướng dẫn; quy trình *Gói triển khai IIS* kiểm tra có ảnh trong `dist`; Docker nhận `docs` qua build context tên `docs` (`additional_contexts`).
- **Hiển thị an toàn:** `guideParser.ts` đọc phần Markdown mà hướng dẫn dùng (tiêu đề, đoạn, danh sách lồng, bảng, trích dẫn, ảnh, đậm, nghiêng, mã, liên kết) và vài thẻ HTML cố định (`<a id>`, `<img>`, `<p>` nhóm ảnh) thành khối dữ liệu; `GuideContent.tsx` dựng bằng thành phần React, không dùng `dangerouslySetInnerHTML`. Thẻ HTML khác hiện như chữ; ảnh chỉ lấy tên file trong thư mục ảnh hướng dẫn; liên kết chỉ là mốc trong hướng dẫn (mở trong trang Hỗ trợ) hoặc `http(s)` (thẻ mới, `noopener noreferrer`). Hợp với Content-Security-Policy hiện có (`img-src 'self'`).
- **Trang → mục hướng dẫn:** quyết định 140 bỏ nút Hướng dẫn ở thanh trên, vào trang Hỗ trợ từ menu; `/ho-tro?muc=<số mục>` vẫn mở đúng mục. Bảng trang → số mục nay chỉ dùng cho test (`src/test/pageHelpTopics.ts`): mọi mục trong bảng còn trong hướng dẫn, mọi trang có thanh trên đều có mục.
- **Tìm kiếm:** trong trình duyệt, không dấu, không phân biệt hoa thường, theo tiêu đề và nội dung từng mục; không gửi câu tìm lên máy chủ.
- **Theo quyền (quyết định 122):** `helpAccess.ts` ghi quyền đọc từng phần (`HELP_SECTION_ACCESS`) và từng mục hẹp hơn phần (`HELP_TOPIC_ACCESS`), cùng quyền với trang trên menu (`STAFF_ACCESS` là mọi nhân viên; `HOSPITAL_ACCOUNT_ACCESS` là mọi tài khoản của bệnh viện, kể cả tài khoản chưa có vai trò công việc, trừ tài khoản đơn vị gửi mẫu). `permittedGuide` bỏ phần, mục không được đọc cùng mốc trỏ tới chúng, liên kết tới chúng thành chữ thường, mục lục ở phần giới thiệu giữ đúng số phần; mục lục, tìm kiếm, `?muc=` dùng hướng dẫn đã lọc, mục bị chặn thì báo chưa được cấp quyền. Test đối chiếu quyền của từng trang trong `routes.tsx` (kể cả trang Tổng quan và trang không ghi quyền) với mục hướng dẫn của trang; ảnh chụp (`__snapshots__`) khóa số phần, số mục ghi quyền kèm tên và ma trận phần, mục đọc được với từng quyền. Lọc ở giao diện là đủ: hướng dẫn chỉ có dữ liệu giả lập và đã công khai cùng mã nguồn; dữ liệu của tính năng vẫn do API kiểm tra quyền.

### 8.11. Thông báo toàn hệ thống (quyết định 144)

- `AnnouncementPopup` nằm trong `AppLayout`, nên chỉ có trên các trang có menu; kiosk, màn hình treo, trang ký, trang in không có. Hỏi `GET /announcements/active` mỗi 2 phút; `useQuietMoment` chờ lúc người dùng không gõ phím, bấm chuột (15 giây; khung chép thông tin phiếu đang mở thì 60 giây, tính từ lúc quay lại trang, vì hộp hiện lúc họ đang dán ở phần mềm khác thì phím Enter kế tiếp chỉ đóng hộp mà không chép), không mở hộp thoại, không có khung ký, và nhường chỗ cho dải kết quả nguy cấp.
- **Nội dung không phải HTML:** `editorContent.ts` đọc khung soạn thành các dòng, đoạn chữ, kiểu trong danh sách cố định; `AnnouncementContent` ở máy chủ kiểm tra lại (kiểu, độ dài, số hình) rồi lưu JSON; `AnnouncementView` dựng bằng React. Không có liên kết, không dùng `dangerouslySetInnerHTML`.
- **Hình:** tải lên trước (PNG/JPG nhận dạng từ nội dung, tối đa 1 MB), gắn vào thông báo khi lưu; hình bỏ ra thì xóa, hình tải lên mà không lưu thì dọn sau 1 ngày. Người không quản lý chỉ tải được hình của thông báo đang hiện.
- **Nội dung cập nhật:** `releaseNotes.ts`, mỗi quyết định một mục viết cho người dùng.

### 8.12. Trao đổi nội bộ (quyết định 145)

- **Không thêm thành phần:** giao diện hỏi máy chủ định kỳ (đang mở cuộc trò chuyện 3 giây, số chưa đọc 15 giây), không dùng WebSocket, hợp với IIS và ARR hiện có. Mỗi cuộc trò chuyện có số phiên bản: không có gì mới thì máy chủ trả về rất ngắn.
- **Ai đọc được:** mọi lệnh kiểm tra người gọi là thành viên; không phải thành viên thì `404`. Nhóm khoa/phòng theo khoa/phòng của tài khoản tại lúc gọi. Không có API cho quản trị đọc tin.
- **Lưu trữ:** chữ, hình, câu trả lời nhanh mã hóa cột (tên nhóm lưu chữ thường) như dữ liệu phiếu. Thu hồi và hết hạn là xóa hẳn nội dung và hình. Nhật ký chỉ ghi việc lập, đổi tên, thêm, bớt, rời nhóm và thu hồi tin; không có nội dung.
- **Gửi lại an toàn:** mỗi tin có `clientId` do giao diện tạo; mạng lỗi gửi lại không thành hai tin.
- **Che hình:** `ImageMaskModal` vẽ vùng che màu đặc lên khung canvas rồi mới nén JPG gửi đi; với kiểu *Che hẳn* máy chủ không nhận hình gốc; thông tin ẩn trong file (vị trí, giờ chụp) không còn vì chỉ lấy điểm ảnh. Không làm nhòe, vì chữ nhòe có khi khôi phục được.
- **Che sẵn (quyết định 153):** `findPrivate` đọc chữ trong hình bằng tesseract.js (WebAssembly) ngay trên máy người gửi, `privateText` chọn chỗ che theo nhãn, ngày, dãy số và họ tên. Hình và chữ đọc được không gửi đi, không lưu, không ghi nhật ký. File của bộ đọc chữ nằm ở thư mục `nhan-chu` của giao diện, không tải từ Internet; chỉ tải khi có hình cần xem lại. Luồng đọc chữ cần `'wasm-unsafe-eval'` nên riêng thư mục này có Content-Security-Policy của nó, các trang thì không đổi. Đây chỉ là gợi ý: người gửi phải bấm xác nhận sau khi xem lại; máy không chạy được hoặc quá 25 giây thì báo và để người gửi tự che.
- **Mở phần che:** mặc định không có hình gốc trên máy chủ. Khi công tắc `Chat.AllowReveal` bật và người gửi chọn, hình gốc (cũng vẽ lại qua canvas nên không có thông tin ẩn) lưu ở `ChatImageOriginals`, tách khỏi đường tải hình thường. `POST …/reveal` kiểm tra thành viên, mật khẩu của người gọi, ghi nhật ký xong mới trả hình. `ChatRevealGuard` đếm lần sai trong bộ nhớ, tính trước khi kiểm tra mật khẩu nên gửi dồn cùng lúc không vượt được 5 lần; không khóa tài khoản. Giao diện chỉ giữ hình trong bộ nhớ của hộp thoại, 30 giây.
- **Thông báo đẩy:** tin nào cũng báo (quyết định 150), trừ người đang bật Không làm phiền hoặc đang xem. Tin ưu tiên luôn báo; `ChatPriorityWorker` nhắc mỗi 2 phút, tối đa 20 phút, dừng khi đã đọc hoặc thu hồi.
- **Người đang trực (quyết định 152):** `ChatDutyFinder` đọc lịch trực đã duyệt của hôm qua và hôm nay, `DutyShiftHours` đổi ký hiệu trực thành khoảng giờ; ký hiệu không rõ giờ thì bỏ qua, không đoán.
- **Tự chuyển tin ưu tiên (quyết định 152):** `ChatEscalationWorker` chạy `ChatEscalator` mỗi 30 giây. Bản chuyển là tin trong cuộc nhắn riêng giữa người gửi và người được chuyển, trỏ về tin gốc bằng `EscalatedFromId`; `clientId` tính từ tin gốc và người nhận nên chạy lại không gửi trùng.
- **Gọi nhóm cấp cứu (quyết định 152):** mỗi lần gọi là một cuộc trò chuyện `IsEmergency`, mã là `clientId` của lần gọi. Nơi cần hỗ trợ chỉ nằm trong tin (đã mã hóa), không có trong thông báo đẩy và nhật ký.
- **Trả lời trích dẫn (quyết định 154):** `ChatMessage.ReplyToId` chỉ giữ mã tin gốc, không có khóa ngoại vì hai tin hết hạn lưu, bị xóa riêng. Đoạn trích lấy từ tin gốc lúc xem: thu hồi, xóa thì mất theo; tin gốc trước lúc người xem vào nhóm thì không trích.
- **Hình đại diện (quyết định 157):** 70 hình vẽ SVG nằm trong giao diện (`components/avatars.tsx`), máy chủ chỉ lưu mã (`Users.AvatarCode`), không có đường nhận ảnh. Giao diện tải danh sách mã 5 phút một lần (`PersonAvatar`); không tải được hoặc mã lạ thì hiện chữ viết tắt. Không đổi mã đã có; thêm hình thì thêm mã mới.
- **Giao diện theo dịp lễ (quyết định 159):** ngày của từng dịp ở `Consent.Domain/Settings/FestiveCalendar.cs`, cấu hình và chọn dịp đang diễn ra ở `FestiveThemeService`; giao diện chỉ nhận mã dịp rồi lấy bộ màu, hình SVG ở `features/festive/festiveThemes.tsx`. Mã lạ hoặc không tải được thì dùng giao diện thường. Chỉ `Sidebar`, `AppLayout`, Tổng quan và trang đăng nhập đổi; trang ký, kiosk không dùng.
- **Tự báo kết quả nguy cấp (quyết định 156):** `CriticalChatWorker` chạy `CriticalChatAlerts` ngay khi hồ sơ đổi bước (`CriticalChatSignal` trong bộ nhớ) và mỗi 15 giây, tách khỏi việc lưu hồ sơ. Mỗi bước ghi một dòng `CriticalEscalations` bằng lệnh thẳng, không qua hồ sơ nên không gây xung đột phiên bản khi khoa bấm nhận; `clientId` tính từ lần báo, cuộc trò chuyện và nội dung nên chạy lại không gửi trùng. Tin mang `CriticalNotificationId`, không dùng chung bước chuyển và nhắc của tin ưu tiên thường; trạng thái dưới tin lấy từ hồ sơ lúc xem.
- **Báo bác sĩ chưa lập phiếu nhận định (quyết định 181):** `ExaminationAlertWorker` (30 giây một nhịp) chạy `ExaminationAlerts`; tới số phút đã đặt mới hỏi HIS. Danh sách chờ lấy từ CSDL của phần mềm: phiếu điều dưỡng trong ngày có số tiếp nhận, chưa có phiếu bác sĩ, chưa có dòng `ExaminationAlerts`; rỗng thì không gọi ra ngoài. `IExaminationSource` (Application) do `ApiExaminationSource` gọi `POST api/v1/examinations/search`, mỗi lần tối đa 100 số; không có đường đọc thẳng CSDL. `ExaminationAlertState` (bộ nhớ) giữ lần hỏi cuối và giãn 5, 15 phút khi HIS lỗi. Bác sĩ tìm **chỉ theo** `User.HisCode` (duy nhất). Mã của `ExaminationAlert` tính từ số tiếp nhận và cũng là `clientId` của tin nên chạy lại không gửi trùng. Tin mang `ExaminationAlertId`: không dùng chung bước chuyển và nhắc của tin ưu tiên; *đã có phiếu* tính lúc xem.
- **Đề xuất thời gian ký nhắn người duyệt (quyết định 182):** `SigningTimeService` gọi `ISigningTimeChat` (`SigningTimeChat`) sau khi đã lưu; lỗi khi nhắn không làm hỏng đề xuất. Hàm trả về người đã nhắn để thông báo đẩy cũ chỉ gửi cho người còn lại. Tin mang `SigningTimeRequestId`; trạng thái lấy từ đề xuất lúc xem. Tin này và tin nhắc bác sĩ (quyết định 181) đều gửi qua `ChatNotifier` như tin nhắn thường.
- **Nhắc điều dưỡng (quyết định 184):** cùng tiến trình nền, `NurseAssessmentAlerts` chỉ đọc CSDL của phần mềm. Mã `NurseAssessmentAlert` tính từ phiếu hoặc số tiếp nhận, mã tin tính từ lần nhắc và người nhận nên chạy lại không gửi trùng. Tin dùng chung cột `ExaminationAlertId`; *đã xong* tính lúc xem.
- **Thứ tự thời gian (quyết định 185):** `SigningOrderRules` so giờ ký với giờ tiếp nhận, giờ khám (`IExaminationSource`, hỏi đúng một lượt) và phiếu bác sĩ; `ApprovedSigningTimes` gọi lúc ký, đã có giờ được duyệt thì bỏ qua. Không lấy được giờ khám thì không chặn.
- **Cảnh báo hoặc chặn (quyết định 186):** `SigningOrderMode` cho từng quy định. `Warn` trả `409` riêng, giao diện hỏi rồi gửi lại `acceptOutOfOrder`; máy chủ kiểm tra lại, ghi audit cùng giao dịch ký, cờ này không bỏ qua `Block`.
- **Tìm tin (quyết định 154):** chữ mã hóa nên không tìm bằng SQL; máy chủ giải mã từng tin người gọi được xem trong một cuộc trò chuyện rồi so chữ đã bỏ dấu (`ChatTextSearch`), không lập chỉ mục chữ thường. Dùng `POST` để từ cần tìm không nằm trên địa chỉ, không vào nhật ký truy cập.
- **Báo có bản mới (quyết định 154):** `NewVersionBanner` so số gói đóng trong giao diện với `version.json` cạnh `index.html` trên máy chủ, 5 phút một lần và khi quay lại trang. Khác nhau thì hiện nút tải lại, không tự tải lại.

## 9. Cấu hình và bí mật

| Khóa cấu hình | Biến môi trường | Ghi chú |
|---|---|---|
| `ConnectionStrings:Default` | `ConnectionStrings__Default` | Bắt buộc; thiếu thì API dừng khởi động với thông báo rõ |
| `Database:ApplyMigrationsOnStartup` | `Database__ApplyMigrationsOnStartup` | Mặc định `false`; chỉ bật ở dev/test. Production chạy migration bằng script có kiểm soát |
| `Cors:AllowedOrigins` | `Cors__AllowedOrigins__0`… | Mặc định rỗng; Development cho phép `http://localhost:5173` |
| `Jwt:SigningKey` | `Jwt__SigningKey` | **Bí mật**, ≥ 32 ký tự ngẫu nhiên; thiếu thì API không khởi động |
| `Jwt:AccessTokenMinutes` | `Jwt__AccessTokenMinutes` | Mặc định 15 (1–60) |
| `Jwt:SigningTokenMinutes` | `Jwt__SigningTokenMinutes` | Thời hạn token phiên ký trên máy tính bảng. Mặc định 30 (5–120) |
| `Auth:MaxFailedAttempts`, `Auth:LockoutMinutes` | `Auth__…` | Mặc định 5 lần, 15 phút |
| `Auth:ChallengeAfterFailures`, `Auth:ChallengeAfterFailuresPerAddress` | `Auth__…` | Mặc định 3 lần theo tên đăng nhập, 10 lần theo địa chỉ máy (quyết định 175); giá trị đầu bằng 0 là tắt kiểm tra ngầm |
| `Auth:RefreshTokenLifetimeHours`, `Auth:RefreshReuseGraceSeconds` | `Auth__…` | Mặc định 12 giờ, 30 giây |
| `RateLimiting:AuthPermitLimit`, `RefreshPermitLimit`, `ExportPermitLimit`, `RemoteSigningPermitLimit`, `ChatPermitLimit`, `WindowSeconds` | `RateLimiting__…` | Mặc định 10, 30 lần / 60 giây / IP; xuất dữ liệu 10 lần / 60 giây / người dùng; mở mã QR ký trên điện thoại (không đăng nhập) 30 lần / 60 giây / IP; gửi tin Trao đổi nội bộ 60 tin / 60 giây / người dùng |
| `ReverseProxy:TrustAllProxies` | `ReverseProxy__TrustAllProxies` | Mặc định `false`. Chỉ bật khi API không mở cổng ra ngoài và chỉ nhận yêu cầu từ reverse proxy (để lấy đúng IP người dùng) |
| `Seed:Enabled` | `Seed__Enabled` | Tạo vai trò hệ thống và tài khoản quản trị đầu tiên khi khởi động |
| `Seed:AdminPassword` | `Seed__AdminPassword` | **Bí mật**; chỉ dùng khi chưa có người dùng nào. Tài khoản `admin` phải đổi mật khẩu ở lần đăng nhập đầu |
| `Seed:DemoData`, `Seed:DemoPassword` | `Seed__…` | Khoa và tài khoản demo, **chỉ cho môi trường phát triển/thử nghiệm** |
| `DataProtection:FieldEncryptionKey` | `DataProtection__FieldEncryptionKey` | **Bí mật**, Base64 của 32 byte ngẫu nhiên (`openssl rand -base64 32`); khóa mã hóa cột |
| `DataProtection:BlindIndexKey` | `DataProtection__BlindIndexKey` | **Bí mật**, Base64 của 32 byte, khác khóa mã hóa; khóa chỉ mục mù |
| `His:Provider` | `His__Provider` | `None` (mặc định: chưa kết nối HIS) hoặc `Fake` (HIS giả lập, chỉ dev/test; bị từ chối ở Production). Giá trị khác → API không khởi động |
| `His:TimeoutSeconds` | `His__TimeoutSeconds` | Mặc định 5 (1–60) |
| `Kiosk:Fingerprint:Enabled` | `Kiosk__Fingerprint__Enabled` | Điểm chỉ tại kiosk Windows (quyết định 130, ADR-031). Mặc định `false` (tắt). Chỉ nhận `true`/`false` (không phân biệt hoa thường); giá trị khác (ví dụ `1`, `yes`) → API không khởi động, log ghi tên khóa. Không phải bí mật |
| `SigningMode:Fingerprint:Enabled` | `SigningMode__Fingerprint__Enabled` | Điểm chỉ ở chế độ ký trên máy tính Windows của nhân viên (quyết định 132, ADR-031). Công tắc riêng, không phụ thuộc `Kiosk:Fingerprint:Enabled`. Mặc định `false` (tắt). Chỉ nhận `true`/`false`; giá trị khác → API không khởi động, log ghi tên khóa. Không phải bí mật |
| `Hospital:ParentAgency`, `Hospital:Name`, `Hospital:Place` | `Hospital__…` | Giá trị mặc định của tên đơn vị in ở đầu PDF; **từ Sprint 6 quản trị nhập tại màn hình Cấu hình hệ thống** (bảng `SystemSettings`), cấu hình này chỉ dùng khi chưa nhập |
| `AllowedHosts` | `AllowedHosts` | Tên máy chủ người dùng truy cập (chống giả mạo Host). Mặc định `*`; đặt tên thật ở môi trường chính thức |
| `Storage:DocumentsPath` | `Storage__DocumentsPath` | Thư mục lưu PDF đã ký (ổ đĩa hoặc thư mục mạng). Bắt buộc; mặc định `App_Data/documents`, Docker dùng volume `documents`. **Phải sao lưu cùng CSDL**; file được mã hóa bằng khóa dẫn xuất từ `FIELD_ENCRYPTION_KEY` nên mất khóa là mất cả PDF |
| `SmartCa:*` | `SmartCa__SpPassword`… | **Tạm hoãn** (chưa tích hợp SmartCA); thiết kế giữ trong [tich-hop-smartca.md](tich-hop-smartca.md) |

Không commit bí mật. File `.env` (Docker Compose) nằm trong `.gitignore`; chỉ commit `.env.example`.

---

## 10. Triển khai

**Phát triển/kiểm thử (Docker Compose):** `sqlserver` (SQL Server 2025 Standard Developer, có health check) → `api` (cổng nội bộ 8080, chạy user không phải root) → `web` (nginx không đặc quyền, cổng 8080, phục vụ SPA và chuyển tiếp `/api`, `/health` tới `api`).

**Chính thức (Windows Server tại bệnh viện):** hướng dẫn đầy đủ trong [trien-khai.md](trien-khai.md) cho cả hai hình thức **IIS + SQL Server có sẵn** và **Docker + SQL Server có sẵn** (`deploy/docker-compose.prod.yml`): HTTPS ở reverse proxy, tài khoản SQL quyền tối thiểu (`deploy/sql/01-create-login.sql`), migration bằng script SQL idempotent `cap-nhat-csdl.sql` chạy qua `deploy/iis/cap-nhat-csdl.ps1` (trước gói 124 là gói `efbundle`; quyết định 83), sao lưu/khôi phục CSDL và thư mục PDF (`deploy/sql/02-backup.sql`, `03-restore.sql`), xoay vòng khóa, giám sát, danh sách kiểm tra sau triển khai. Đã diễn tập triển khai sạch hình thức Docker trong CI nội bộ (SQL Server riêng, tài khoản `consent_app`, migration bằng gói, luồng ký và xuất chạy đúng).

---

## 11. Nhật ký quyết định kiến trúc (ADR)

| Mã | Quyết định | Lý do |
|---|---|---|
| ADR-001 | Clean Architecture 6 project, kiểm tra phụ thuộc bằng test | Tách nghiệp vụ khỏi hạ tầng; dễ thay SmartCA/HIS giả lập bằng bản thật |
| ADR-002 | SQL Server + EF Core, migration bằng `dotnet-ef` | Công nghệ bắt buộc; quản lý thay đổi schema có phiên bản |
| ADR-003 | Không dùng MediatR/AutoMapper; handler và mapping viết tay | Tránh phụ thuộc giấy phép thương mại; code tường minh |
| ADR-004 | VNPT SmartCA API SP769 (xác nhận trên app) cho mọi người ký | Định danh bằng CCCD, phù hợp người bệnh vãng lai; không giữ mật khẩu/OTP người ký |
| ADR-005 | Tích hợp HIS qua `IHisGateway`, giai đoạn 1 chỉ đọc, có bản giả lập | Không chặn tiến độ khi chưa có tài liệu API; giảm rủi ro ghi sai vào HIS |
| ADR-006 | Ký PDF 2 pha (deferred signing), PDFsharp + BouncyCastle | SmartCA chỉ ký hash và có thời gian chờ xác nhận; cần spike trên UAT |
| ADR-007 | Tự động migrate khi khởi động chỉ ở dev/test | An toàn cho production; tiện cho phát triển |
| ADR-008 | oxlint cho frontend | Mặc định của template Vite hiện tại, nhanh, ít phụ thuộc |
| ADR-009 | Mô hình người dùng/vai trò/quyền trong Domain; chỉ dùng `PasswordHasher` của ASP.NET Core Identity (không dùng Identity stores) | Quy tắc khóa tài khoản, vai trò, quản trị viên cuối cùng nằm trong Domain và kiểm thử được; không phát sinh bảng Identity không dùng; vẫn dùng thuật toán băm chuẩn của Identity |
| ADR-010 | Access token trong bộ nhớ + refresh token trong cookie HttpOnly, xoay vòng, phát hiện dùng lại | Giảm rủi ro XSS đánh cắp token dài hạn; thu hồi được phiên; phát hiện token bị lộ |
| ADR-011 | Quyền nằm trong access token (claim `perm`) | Phân quyền nhanh, không truy vấn CSDL mỗi yêu cầu; độ trễ tối đa 15 phút khi đổi quyền là chấp nhận được (khóa tài khoản có hiệu lực ngay với refresh token) |
| ADR-012 | Audit bằng EF Core interceptor + trigger chặn sửa/xóa | Không thể quên ghi audit ở từng service; ghi cùng giao dịch; bảo vệ cả khi truy cập CSDL trực tiếp |
| ADR-013 | Collation `Latin1_General_100_CI_AI` cho cột tên dùng để tìm kiếm | Tìm không dấu "nguyen van duc" khớp "Nguyễn Văn Đức" (kể cả Đ/D). Collation `Vietnamese_*` coi ư, ơ, ê, đ là chữ riêng nên không đáp ứng |
| ADR-014 | Mã hóa cột ở tầng ứng dụng (AES-256-GCM qua EF value converter) + chỉ mục mù HMAC, thay vì Always Encrypted/TDE | Bảo vệ cả khi lộ bản sao lưu/CSDL hoặc người quản trị CSDL xem trực tiếp; không phụ thuộc phiên bản/edition SQL Server và driver; vẫn tra cứu/chặn trùng được theo CCCD |
| ADR-015 | Đọc QR CCCD ở trình duyệt; máy chủ kiểm tra lại từng trường | Điền form tức thì, chạy được với cả máy quét 2D và camera; máy chủ không nhận chuỗi QR gốc nên không có nguy cơ lưu nhầm |
| ADR-016 | Máy chủ tự đối chiếu HIS khi lưu; HIS lỗi không chặn tiếp nhận | Trạng thái "đã đối chiếu HIS" đáng tin cậy; quầy tiếp đón vẫn làm việc được khi HIS gián đoạn |
| ADR-017 | Tạm chưa kết nối HIS và SmartCA (quyết định 11/11/2026): HIS tắt mặc định (`His:Provider=None`), giao diện ẩn theo `GET /api/v1/features`; HIS giả lập bị chặn ở Production; giữ interface để bật lại | Ứng dụng chạy độc lập, không hiển thị hay lưu dữ liệu HIS giả; khi bệnh viện cần, chỉ thêm cài đặt `IHisGateway`/dịch vụ ký số mà không sửa nghiệp vụ |
| ADR-018 | Khi chưa có SmartCA, phiếu được ký tay trên máy tính bảng. Chỉ lưu ảnh chữ ký (PNG, không lưu dữ liệu nét); ảnh được chèn vào PDF; PDF có mã băm SHA-256 và bị khóa sau khi ký; chế độ ký toàn màn hình phải nhập lại mật khẩu nhân viên mới thoát được. *Sửa theo quyết định 130:* trên kiosk Windows đã cài chương trình điểm chỉ, người bệnh có thể tự chọn điểm chỉ thay chữ ký; khi đó lưu một ảnh dấu vân tay xám thay ảnh chữ ký (ADR-031) | Đáp ứng quyết định của bệnh viện với ít thao tác nhất tại quầy. Không phát sinh dữ liệu sinh trắc học, trừ ảnh dấu vân tay khi người bệnh tự chọn điểm chỉ tại kiosk (quyết định 130: có đồng ý riêng, không trích mẫu, không đối chiếu, bảo vệ như ảnh chữ ký; ADR-031). Phát hiện được sửa file sau khi ký. Người bệnh cầm máy không vào được phần khác. Giới hạn: đây không phải chữ ký số, pháp chế cần xác nhận giá trị pháp lý |
| ADR-019 | Mẫu phiếu là định nghĩa JSON có phiên bản (Nháp → Đang phát hành → Ngừng dùng), máy chủ kiểm tra; giao diện quản trị soạn JSON kèm xem trước, chưa làm trình thiết kế kéo-thả | Thêm/sửa mẫu không cần sửa code hay triển khai lại; phiếu cũ giữ nguyên phiên bản. Chỉ vài người quản trị soạn mẫu, nên trình kéo-thả tốn công mà ít lợi; làm sau nếu bệnh viện cần |
| ADR-020 | Sinh PDF bằng PDFsharp-MigraDoc **6.2.4** (MIT, ghim phiên bản); font Tinos (SIL OFL 1.1) nhúng trong mã nguồn | Thư viện .NET thuần, không cần trình duyệt hay dịch vụ ngoài. Từ bản 6.5, thư viện đổi sang giấy phép AGPL nên không nâng cấp. Font nhúng sẵn nên PDF giống nhau trên Windows/Linux/Docker và đủ dấu tiếng Việt. Ô đánh dấu: Tinos không có ☐/☒ nên nhúng thêm font con DejaVu Sans chỉ gồm hai ký tự này (quyết định 30); ô đã chọn in ☒ (có dấu X) |
| ADR-021 | Ghim `System.Security.Cryptography.Pkcs` và `Microsoft.Bcl.Cryptography` 10.0.16 | PDFsharp kéo theo Pkcs 8.0.1 có lỗ hổng đã công bố (GHSA-846f-f764-76mx); gói phụ thuộc gián tiếp `Microsoft.Bcl.Cryptography` 10.0.2 có lỗ hổng GHSA-jhxf-6qff-p2jg. Ghim bản đã vá thay vì tắt cảnh báo NU1903 |
| ADR-022 | Đóng băng (mã hóa) thông tin người bệnh và người ký khi trình ký; phiếu ngoài phạm vi khoa trả 404 | Nội dung đem ký không đổi dù hồ sơ được sửa sau đó; không tiết lộ sự tồn tại của phiếu khoa khác |
| ADR-023 | Chế độ ký dùng token phiên ký riêng (đối tượng nhận riêng, gắn với một phiếu và một phiên, dùng một lần) và đóng phiên đăng nhập của nhân viên trên máy; thoát chế độ ký = đăng nhập lại | Máy chủ chặn được người bệnh cầm máy làm việc khác, không phụ thuộc vào việc giao diện bị vượt qua hay trang bị tải lại. Dùng lại cơ chế đăng nhập sẵn có (khóa tạm khi sai nhiều lần) thay vì thêm API kiểm tra mật khẩu riêng |
| ADR-024 | Tự giải mã và chuẩn hóa ảnh chữ ký ở máy chủ (không thêm thư viện xử lý ảnh) | Phát hiện khung trống và ảnh giả mạo/quá lớn ngay ở máy chủ; ảnh lưu lại chỉ còn điểm ảnh (loại dữ liệu kèm theo); không phát sinh phụ thuộc mới |
| ADR-026 | Tự ghi file Excel (Office Open XML) và CSV bằng thư viện chuẩn .NET, ghi lần lượt từng dòng; không dùng ClosedXML như kế hoạch | Không thêm phụ thuộc; bộ nhớ thấp khi xuất hàng chục nghìn phiếu; kiểm soát được việc không sinh công thức. File được kiểm tra bằng OpenXML SDK (chỉ trong test) |
| ADR-027 | Thống kê đếm/nhóm trong SQL trên cột không mã hóa, không dùng view `vw_ConsentFormExport` như kế hoạch | Dữ liệu cá nhân mã hóa ở tầng ứng dụng nên view SQL không đọc được; đếm theo khoa/mẫu/trạng thái/quyết định không cần giải mã nên nhanh và không lộ dữ liệu |
| ADR-028 | Không lưu file đã xuất trên máy chủ; chỉ lưu lịch sử xuất kèm SHA-256 và ghi audit | Giảm nơi lưu dữ liệu cá nhân; vẫn đối chiếu được file nào do ai xuất lúc nào khi cần điều tra |
| ADR-029 | Cấu hình nghiệp vụ không bí mật (tên đơn vị in trên PDF) lưu trong bảng `SystemSettings` và sửa trên giao diện; bí mật chỉ ở biến môi trường | Phòng CNTT không phải sửa file cấu hình và khởi động lại khi đổi tên đơn vị; mọi thay đổi có audit; tách bạch rõ cái gì là bí mật |
| ADR-030 | Siết Sprint 6: thân yêu cầu ≤ 2 MB, từ chối dữ liệu demo ở Production, `Cache-Control: no-store` và `Permissions-Policy` trên API, `AllowedHosts` theo tên máy chủ | Giảm bề mặt tấn công theo OWASP ASVS cơ bản; không ảnh hưởng tính năng (ảnh chữ ký ≤ 512 KB) |
| ADR-025 | PDF đã ký lưu thành file trên đĩa, mã hóa AES-256-GCM (khóa dẫn xuất HKDF, khóa lưu trữ làm AAD), kèm SHA-256 trong CSDL; trả đúng file đã lưu mỗi lần tải | Đúng giả định lưu file trên máy chủ của kế hoạch nhưng không để lộ dữ liệu cá nhân nếu thư mục bị sao chép; phát hiện được file bị sửa hoặc bị tráo; PDF đã ký không bị dựng lại khi mẫu hay phần mềm đổi |
| ADR-031 | Điểm chỉ tại kiosk Windows (quyết định 130, tắt sẵn): trang kiosk gọi chương trình `KioskFingerprint.Helper` chạy trên chính máy kiosk tại `http://127.0.0.1:18130` để lấy **một ảnh dấu vân tay xám**, rồi gửi ảnh cùng bộ phiếu; máy chủ lưu ảnh ở cột ảnh chữ ký. Chương trình kiểm `Host` và `Origin` của mọi yêu cầu, không dùng mã ghép nối; trình duyệt chỉ đặt chính sách `LoopbackNetworkAllowedForUrls`. Chi tiết ở mục ADR-031 dưới bảng | Trang web không gọi thẳng được thư viện của máy đọc. Nghe ở `127.0.0.1` nên không lộ ra mạng; `Origin` do trình duyệt đặt nên trang web khác không giả được. Không trích mẫu, không đối chiếu, không nhận dạng: dấu điểm chỉ có giá trị như chữ ký tay trên màn hình, được bảo vệ như ảnh chữ ký. Mọi lỗi của chương trình hay máy đọc chỉ làm mất nút điểm chỉ, ký tay vẫn dùng được |

### ADR-031. Điểm chỉ tại kiosk Windows qua chương trình cục bộ 127.0.0.1

**Trạng thái:** đã làm mã (quyết định 130), **tắt sẵn** (`Kiosk:Fingerprint:Enabled = false`). Cách cài và bật: [trien-khai.md](trien-khai.md) mục 5.56 và 9b; giao kèo API: [api.md](api.md) mục 6g và 6g1. Câu đồng ý phiên bản `1` là **bản nháp chờ pháp chế duyệt**. Mục này là phần kỹ thuật của hồ sơ đánh giá tác động xử lý dữ liệu cá nhân mà bệnh viện lập trước khi bật ở PROD.

**Bối cảnh**

- Bệnh viện đề nghị cho người bệnh điểm chỉ thay chữ ký khi tự làm phiếu tại kiosk Windows 11 (người không ký được, hoặc quen điểm chỉ).
- Trang kiosk chạy trong Chrome hoặc Edge. Trang web không đọc thẳng được máy đọc vân tay: thư viện của hãng (`sgfplib.dll` trong FDx SDK Pro for Windows của SecuGen) chỉ gọi được từ chương trình Windows. WebAuthn và Windows Hello chỉ trả kết quả xác thực, không trả ảnh.
- Chỉ cần một ảnh để in vào ô ký, như điểm chỉ bằng mực trên giấy. Không cần trích mẫu vân tay, đối chiếu hay nhận dạng.

**Quyết định**

- **Chương trình điểm chỉ** `KioskFingerprint.Helper` (ASP.NET Core, Kestrel; không thêm gói NuGet, không tham chiếu `Consent.*`) chạy trên từng kiosk có máy đọc, chỉ nghe `http://127.0.0.1:18130` (HTTP/1.1). Task Scheduler chạy `dotnet.exe KioskFingerprint.Helper.dll` bằng tài khoản `LOCAL SERVICE` khi bật máy và mỗi phút (đang chạy thì bỏ qua). Cài, gỡ bằng script `cai-dat-diem-chi.ps1` trong gói cài.
- **Trang kiosk** (trang hiện có, không thêm trang) gọi chương trình bằng `fetch` từ trình duyệt. Máy chủ không bao giờ gọi chương trình.
- **Máy chủ** chỉ thêm: cờ `Kiosk:Fingerprint:Enabled` (mặc định `false`, sai kiểu thì API không khởi động); khối `fingerprint` trong cấu hình kiosk (câu đồng ý có phiên bản) và trong yêu cầu lưu phiếu (ngón, phiên bản câu đồng ý, ảnh); phương thức ký `Fingerprint` cùng hai cột `Finger`, `FingerprintConsentVersion` của `ConsentSignatures`; nhãn trên PDF và trang phiếu.
- **Chưa làm** điểm chỉ cho người đại diện ký, cho phiếu nhân viên mời ký trên máy tính bảng hay điện thoại, và cho ký qua mã QR: các màn hình này giữ ký tay.

**Luồng dữ liệu**

```mermaid
sequenceDiagram
    actor NB as Người bệnh
    participant K as Trang kiosk (Chrome/Edge)
    participant H as Chương trình điểm chỉ (127.0.0.1:18130)
    participant M as Máy đọc và SDK SecuGen
    participant API as Consent.Api
    K->>API: GET /api/v1/kiosk/config (khối fingerprint gồm câu đồng ý, phiên bản)
    K->>H: GET /v1/status (Origin là địa chỉ trang kiosk)
    H-->>K: ready, reader (không chạm máy đọc nếu đang lấy dấu)
    NB->>K: Điểm chỉ thay chữ ký, đọc câu đồng ý, Tôi đồng ý
    NB->>K: Lấy dấu
    K->>H: POST /v1/capture
    H->>M: lấy một ảnh (chờ ngón tay tối đa 15 giây)
    M-->>H: ảnh xám thô
    H-->>K: PNG xám dạng base64 (chỉ trong bộ nhớ)
    NB->>K: Xác nhận bằng điểm chỉ
    K->>API: POST /api/v1/kiosk/submit (khối fingerprint gồm ngón, phiên bản, ảnh)
    API-->>K: số phiếu (ảnh và PDF đã ký lưu mã hóa)
```

1. Trang kiosk chỉ hiện nút **Điểm chỉ thay chữ ký** khi cả bốn điều đúng: máy chủ đã bật (khối `fingerprint` khác `null`), máy là Windows, trình duyệt đã được phép gọi `127.0.0.1` (trạng thái quyền là `granted`), và `GET /v1/status` trả `ready` trong 2 giây. Thiếu một điều thì chỉ có ký tay; người bệnh không gặp hộp hỏi quyền.
2. Người bệnh đọc câu đồng ý trên màn hình riêng rồi bấm **Tôi đồng ý** (hoặc **Ký tay thay**). Bỏ dở thì không lưu gì.
3. `POST /v1/capture` chờ ngón tay tối đa 15 giây, trả một ảnh PNG xám 8 bit. Ảnh chỉ ở trong bộ nhớ trình duyệt để xem lại, tới khi lưu xong hoặc người bệnh rời màn hình; lấy lại, đổi ngón hay lưu lỗi đều xóa ảnh.
4. Máy chủ kiểm tra lại toàn bộ (bật hay chưa, tên ngón, phiên bản câu đồng ý, ảnh PNG xám, ảnh không trống) rồi lưu như chữ ký tay: một chữ ký người bệnh cho cả bộ phiếu, phiếu chờ nhân viên xác nhận.

**Mô hình đe dọa**

- **Máy khác trong mạng:** chương trình chỉ nghe `127.0.0.1`, tự kiểm lại địa chỉ đang nghe sau khi chạy (sai thì dừng, mã thoát 3). Không mở cổng tường lửa.
- **Trang web lạ mở trong trình duyệt của kiosk:**
  - Mọi yêu cầu, kể cả `GET /v1/status` và `OPTIONS`, phải có header `Origin` đúng bằng địa chỉ trang kiosk khai lúc cài (`Helper:AllowedOrigin`, đã chuẩn hóa: chữ thường, bỏ `:443`, tên miền quốc tế dạng punycode). `Origin` do trình duyệt tự đặt, mã JavaScript của trang khác không sửa được. Thiếu hoặc khác thì trả `403`, không có header CORS, chưa chạm máy đọc.
  - CORS chỉ trả đúng địa chỉ đó (kèm `Vary: Origin`), không bao giờ `*`, không bao giờ `Access-Control-Allow-Credentials`; preflight chỉ cho `GET`, `POST` và header `Content-Type`.
  - Trình duyệt chỉ cho trang https gọi `127.0.0.1` không cần hỏi khi chính sách `LoopbackNetworkAllowedForUrls` có địa chỉ trang. Trang khác bị trình duyệt chặn hoặc phải hỏi người dùng; kể cả khi được phép, chương trình vẫn trả `403` vì `Origin` khác.
- **DNS rebinding** (tên miền lạ trỏ về `127.0.0.1` để vượt kiểm tra cùng nguồn): chương trình chỉ nhận đúng header `Host: 127.0.0.1:18130`, khác thì `403`.
- **Không dùng mã ghép nối (token):** trang web lạ đã bị chặn bằng `Origin` và `Host`. Mã ghép nối chỉ chặn thêm phần mềm chạy trên chính kiosk, nhưng phần mềm đó tự đặt được `Origin`, và gọi thẳng được thư viện SecuGen đã cài, nên mã không bảo vệ thêm được gì. Bỏ mã thì máy chủ không có thêm biến bí mật, trang kiosk (ai đứng trước máy cũng xem được) không chứa bí mật, và mỗi kiosk đỡ một bước cài.
- **Phần mềm lạ trên kiosk:** lớp bảo vệ là khóa máy kiosk: tài khoản Windows của kiosk là tài khoản thường, chỉ chạy trình duyệt, chặn cài tiện ích trình duyệt, không cài phần mềm khác. Phần mềm lạ đã chạy được trên kiosk thì có thể gọi thẳng máy đọc, với hay không có chương trình này.
- **Chỉ một chính sách trình duyệt:** script chỉ ghi `LoopbackNetworkAllowedForUrls` (Chrome và Edge từ bản 146), chỉ đúng địa chỉ trang kiosk. Không đặt `LocalNetworkAccessAllowedForUrls` (cho trang gọi được cả các máy khác trong mạng nội bộ), không đặt chính sách hay cờ nào tắt bảo vệ của trình duyệt. Trang kiosk hỏi trạng thái quyền bằng `navigator.permissions.query` tên `loopback-network` (trình duyệt chưa biết tên này thì `local-network-access`) và chỉ gọi chương trình khi là `granted`.
- **Trang kiosk bị chèn mã (XSS):** mã chèn có cùng `Origin` nên gọi được chương trình, nhưng lấy dấu vẫn cần người đặt ngón tay lên máy đọc, và CSP chỉ cho gửi dữ liệu tới chính máy chủ và `http://127.0.0.1:18130` (`connect-src`), `script-src 'self'`. Chặn chèn mã là việc của các lớp bảo vệ chung (React không dùng `dangerouslySetInnerHTML`, CSP).
- **Cookie và thông tin đăng nhập:** trang kiosk gọi chương trình với `credentials: 'omit'`, `referrerPolicy: 'no-referrer'`, `redirect: 'error'`, `cache: 'no-store'`. Chương trình trả `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, không có header `Server`.
- **Từ chối dịch vụ cục bộ:** tối đa 16 kết nối, thân yêu cầu tối đa 1 KB, header phải tới trong 5 giây; mỗi lúc một lượt lấy dấu (lượt khác nhận `409 busy`, hỏi trạng thái lúc đó trả `busy` mà không chạm máy đọc); chờ ngón tay tối đa 15 giây; máy đọc treo quá 30 giây thì chương trình tự thoát (mã 4) và Task Scheduler bật lại trong vòng 1 phút. Yêu cầu bị từ chối chỉ ghi nhật ký tối đa một dòng mỗi phút. Hậu quả xấu nhất là kiosk tạm chỉ ký tay.
- **Tài khoản chạy chương trình `LOCAL SERVICE`:** tài khoản có sẵn của Windows, không có quyền quản trị, không có mật khẩu, ra mạng bằng danh tính ẩn danh. Chương trình chạy không hiện cửa sổ, người dùng kiosk không tắt được. Thư mục cài `%ProgramFiles%\BTH-DOP\DiemChi` chỉ SYSTEM, Administrators và TrustedInstaller sửa được, các tài khoản khác (kể cả `LOCAL SERVICE`) chỉ đọc, chạy được: thư mục nhận quyền kế thừa của `%ProgramFiles%`. Script không đặt quyền cho thư mục cài (chỉ khóa riêng `appsettings.json`: bỏ kế thừa, Administrators và SYSTEM toàn quyền, `LOCAL SERVICE` chỉ đọc) mà kiểm tra quyền sau khi chép, theo quy tắc ở mục *Nạp nhầm thư viện* dưới đây. Nếu chạy thử thấy tài khoản này không mở được máy đọc thì chuyển sang chạy theo tài khoản kiosk lúc đăng nhập (người dùng kiosk khi đó tắt được chương trình, nhưng chỉ mất nút điểm chỉ).
- **Nạp nhầm thư viện:** `SecuGen:LibraryPath` phải là đường dẫn tuyệt đối trên ổ đĩa cục bộ (có ký tự ổ đĩa; không nhận đường dẫn mạng, `\\?\`, `\\.\`) tới file tên `sgfplib.dll`. Chương trình nạp đúng đường dẫn đó; thư viện phụ thuộc tìm trong thư mục SDK và System32 (và thư mục của `dotnet.exe`, `%ProgramFiles%\dotnet`, xem cuối mục), không theo thư mục làm việc hay `PATH`. Script chỉ cài khi chỉ SYSTEM, Administrators và TrustedInstaller sửa được `sgfplib.dll`, các DLL khác trong cùng thư mục, thư mục đó và mọi thư mục chứa nó tới gốc ổ đĩa. Từng file, thư mục đó phải: ở ổ đĩa trong của kiosk (không phải ổ mạng, ổ rời); không phải liên kết (symbolic link, junction, mount point); có chủ sở hữu là một trong ba tài khoản trên; không tài khoản nào khác có quyền ghi, thêm, xóa, đổi quyền hay chiếm quyền sở hữu (với các thư mục chứa chỉ xét xóa, đổi quyền, chiếm quyền sở hữu: thêm file, thư mục mới không thay được gì trên đường dẫn, như *Authenticated Users* trên `C:\`). Không tính quy tắc Deny, quy tắc chỉ áp cho file, thư mục con tạo sau, quy tắc của CREATOR OWNER và OWNER RIGHTS. Thư mục `KioskFingerprintHelper\` của gói trước khi chép và thư mục cài sau khi chép được kiểm tra cùng cách (mọi file, thư mục con, chính thư mục đó và mọi thư mục chứa nó tới gốc ổ đĩa); thư mục cài chưa đạt thì script dừng trước khi ghi cấu hình và đăng ký tác vụ, tác vụ chưa có hoặc vẫn tắt. `dotnet.exe` và .NET Runtime chạy chương trình nằm ở `%ProgramFiles%\dotnet`, mặc định chỉ quản trị sửa được (quyền kế thừa của `%ProgramFiles%`); script không kiểm tra quyền thư mục này.
- **Ảnh giả:** chương trình không ký ảnh, nên ai gửi được yêu cầu lưu phiếu của kiosk cũng gửi được ảnh bất kỳ. Máy chủ chỉ kiểm định dạng (PNG xám 8 bit, mỗi cạnh 100–1000 điểm ảnh, tối đa 512 KB) và từ chối ảnh trống. Vì vậy dấu điểm chỉ có giá trị như chữ ký tay trên màn hình: phần mềm không chứng minh ảnh đến từ máy đọc; nhân viên vẫn xác nhận danh tính khi hoàn tất phiếu như hiện nay.
- **Không giới hạn thêm theo vai trò:** lưu phiếu bằng điểm chỉ dùng đúng quyền `kiosk.use` như ký tay trên kiosk, không thêm điều kiện vai trò `KIOSK`. Dấu điểm chỉ có giá trị như chữ ký tay, và ai gửi được chữ ký tay thì cũng gửi được một ảnh bất kỳ, nên chặn thêm không tăng bảo vệ.
- **Ngón giả:** nếu SDK đã cài có chức năng chống ngón giả cho máy đọc thì đặt mức ở `SecuGen:FakeDetectionLevel` (mặc định `0` là tắt; mức chọn khi chạy thử). Máy đọc báo ngón giả thì kiosk chỉ báo chung *Máy đọc chưa nhận được dấu vân tay*, không nói lý do.
- **Nhật ký không có ảnh:** chương trình ghi Windows Application event log (nguồn `.NET Runtime`, mã sự kiện 1000), lời nhắn bắt đầu bằng `BTH-DOP DiemChi:`, chỉ có kết quả (mã lỗi, thời gian, kích thước, chất lượng ảnh), không có ảnh hay base64. Trình duyệt không lưu ảnh vào bộ nhớ của trang (localStorage, sessionStorage) hay ra đĩa.

**Lưu trữ**

- **Ảnh:** cột `ConsentSignatures.ImagePngEncrypted`, cùng cột ảnh chữ ký, mã hóa AES-256-GCM (ADR-014). Ảnh xám giữ độ phân giải của máy đọc, không cắt, không tô màu. Không có API hay trang xem riêng ảnh vân tay. Tên ngón (`Finger`) và phiên bản câu đồng ý (`FingerprintConsentVersion`) không mã hóa.
- **PDF đã ký:** in ảnh trong ô ký của người bệnh, kèm *Điểm chỉ (ngón trỏ phải)* (hoặc ngón đã dùng) và giờ; lưu mã hóa AES-256-GCM kèm SHA-256, khóa sau khi ký (ADR-025).
- **Thời hạn lưu và quyền xem:** như phiếu ký tay. Người bệnh rút lại đồng ý thì bệnh viện thu hồi phiếu và làm phiếu mới ký tay; phiếu cũ (kể cả ảnh) lưu như phiếu ký tay bị thu hồi (pháp chế xác nhận).
- **Nhật ký audit không bao giờ có ảnh:** `ConsentForms.PatientSigned` ghi thêm `fingerprint: { finger, consentVersion }`; `Kiosk.Submitted` ghi `fingerprint: true`; dòng audit tự động `Create` của chữ ký có `Finger` dạng số (1–10, mã ngón theo ISO/IEC 19794-4) và `FingerprintConsentVersion`, cột ảnh ghi `***`.
- **PDF tải về hoặc xuất ra thư mục** không mã hóa, như phiếu ký tay. Trang Xuất PDF nhắc chỉ lưu vào thư mục đã phân quyền, không chép ra USB.
- **Trên kiosk** không lưu gì ra đĩa: chương trình không ghi ảnh ra file hay nhật ký; trình duyệt chỉ giữ ảnh trong bộ nhớ.
- **Dữ liệu chạy thử ở UAT:** chỉ hồ sơ người bệnh giả lập; người tình nguyện là nhân viên và ký giấy đồng ý. Phần mềm không có chức năng xóa phiếu đã ký, nên số phiếu lưu thử được ghi lại và ảnh, PDF của đúng các phiếu đó được xóa trên UAT bằng khối lệnh riêng (xem trước khi chạy) sau chạy thử.

**Dư lượng bộ nhớ chấp nhận**

- **Xóa trắng ngay sau khi dùng** (`CryptographicOperations.ZeroMemory`): vùng ảnh thô nhận từ SDK, các dòng ảnh và vùng nén khi dựng PNG (`GrayPng`), mảng PNG sau khi đổi sang base64. Các mảng này là mảng ghim (pinned) cấp đúng kích thước: bộ dọn rác không dời chỗ, vùng nén không phải nới, nên không để lại bản sao chưa xóa.
- **Chấp nhận còn lại tới khi vùng nhớ được dùng lại:** chuỗi base64 trong chương trình (chuỗi .NET không xóa được), bộ đệm của Kestrel và bộ ghi JSON, bộ đệm 8 KB mà `ZLibStream` mượn của `ArrayPool` (trả lại không xóa), trạng thái nén của zlib (bộ nhớ gốc), bộ nhớ của SDK và driver; bản sao trong trình duyệt (chuỗi base64, ảnh xem lại) và trên máy chủ (thân yêu cầu, ảnh đã giải mã khi dựng PDF).
- **Lý do chấp nhận:** đọc được bộ nhớ của chương trình trên kiosk thì phải có quyền quản trị hoặc chạy được mã dưới `LOCAL SERVICE`, khi đó gọi thẳng được máy đọc; ảnh chỉ là ảnh để in, không phải mẫu vân tay. Bộ nhớ có thể bị ghi ra pagefile hoặc file ngủ đông, nên khuyến nghị bật BitLocker cho ổ hệ thống của kiosk.

**Cổng cấp phép (rà soát H-08)**

- Phần gọi SecuGen (`SecuGenFingerprintReader`) giữ trong kho mã, viết theo tài liệu lập trình công khai của SecuGen, hiện chỉ được biên dịch và kiểm bằng máy đọc giả lập; phải đối chiếu với SDK đã cài khi chạy thử. Kho mã và gói cài không có file nào của SecuGen; CI chặn việc này.
- Giấy phép của SDK có hai điểm (c) không được phân phối SDK cho bên thứ ba và (d) không được cho bên thứ ba dùng API có chức năng tương tự SDK. Chương trình điểm chỉ mở một API HTTP cục bộ quanh SDK, chỉ phục vụ trang kiosk của chính bệnh viện trên chính máy đó.
- **Cho tới khi SecuGen trả lời bằng văn bản cho phép hai điểm (c) và (d), bệnh viện không cài chương trình điểm chỉ với máy đọc thật trên bất kỳ máy nào (kiosk, máy nhân viên theo quyết định 132), kể cả máy chạy thử và máy PROD.**
- Bật ở PROD khi đủ: pháp chế đã duyệt câu đồng ý và các điểm pháp lý; đã có hồ sơ đánh giá tác động; đã có thư trả lời của SecuGen; chạy thử đạt trên đúng kiosk (Windows 11, hoặc Windows 10 bản 22H2 theo quyết định 133) với máy đọc thật; đã có quy định lau máy đọc của khoa kiểm soát nhiễm khuẩn.

**Bổ sung (quyết định 132): điểm chỉ ở chế độ ký trên máy tính Windows của nhân viên**

Trạng thái: đã làm mã, **tắt sẵn** (`SigningMode:Fingerprint:Enabled = false`, công tắc riêng). Cách cài và bật: [trien-khai.md](trien-khai.md) mục 5.57 và 9c; giao kèo: [api.md](api.md) mục 6c.

- **Dùng lại nguyên chương trình điểm chỉ, giao kèo 1, câu đồng ý, quy tắc ảnh, cách lưu và in** của kiosk. Chương trình không biết trang gọi là trang kiosk hay màn hình ký: chỉ so `Origin` với địa chỉ đã cài. Script cài thêm `-MayNhanVien` (chỉ đổi lời in và mô tả tác vụ).
- **Kênh nào điểm chỉ được do máy chủ quyết định:** token phiên ký nhân viên mở trên máy của mình có claim `sign_device`; phiên ký người bệnh tự mở bằng mã QR không có. Máy chủ từ chối dấu điểm chỉ khi công tắc tắt hoặc token không có claim, và khi phiếu do người đại diện ký (chỉ người bệnh tự ký, như kiosk). Đây là chính sách của ứng dụng; lớp miền chỉ giữ quy tắc "điểm chỉ là của người bệnh".
- **Câu đồng ý đi cùng phiên ký:** máy chủ gửi câu đồng ý (có phiên bản) khi mở phiên ký và kiểm lại phiên bản khi ký. Phiên bản đã đổi thì từ chối, màn hình ký về ký tay (không tải lại câu được như kiosk vì phiên đăng nhập của nhân viên đã đóng).
- **Màn hình ký giữ nguyên khi không đủ điều kiện:** không gọi `127.0.0.1` nếu máy chủ không gửi câu đồng ý, máy không phải máy tính Windows, hoặc trình duyệt chưa có chính sách cho phép; người bệnh không bao giờ gặp hộp hỏi quyền.
- **Khác biệt về đe dọa so với kiosk:** máy nhân viên không khóa như kiosk (nhiều phần mềm, người dùng đăng nhập hằng ngày, có thể thuộc miền). Phần mềm chạy bằng tài khoản người dùng trên máy đó gọi được `127.0.0.1:18130` nếu giả được `Origin` (trình duyệt không cho trang web giả, nhưng chương trình cài trên máy thì giả được) và lấy được ảnh khi có ngón tay đặt trên máy đọc trong lúc nó gọi. Giảm thiểu: chỉ cài trên máy do CNTT quản lý, người dùng không có quyền quản trị, có phần mềm diệt virus; máy đọc chỉ lấy ảnh khi có lệnh lấy dấu (chờ ngón tay tối đa 15 giây), chương trình mỗi lúc chỉ phục vụ một lệnh và ghi nhật ký mọi lần lấy dấu, lần bị từ chối; ảnh không lưu trên máy. Rủi ro còn lại được chấp nhận ở mức này và phải nêu trong hồ sơ đánh giá tác động trước khi bật ở PROD.
- **Group Policy:** máy thuộc miền mà GPO đã đặt `LoopbackNetworkAllowedForUrls` thì giá trị script ghi bị thay; CNTT thêm địa chỉ trang vào GPO.
- **Cổng cấp phép** ở trên áp dụng cho mọi máy nhân viên, kể cả máy chạy thử.

**Hệ quả và giới hạn**

- Mỗi kiosk gắn với một địa chỉ trang (UAT hoặc PROD). Mở trang kiosk bằng địa chỉ khác (ví dụ địa chỉ IP) thì không có nút điểm chỉ.
- Cần Windows 11 x64 (hoặc Windows 10 bản 22H2 x64, quyết định 133), Chrome hoặc Edge từ bản 146, .NET Runtime 10 và ASP.NET Core Runtime 10 bản x64 trên kiosk.
- Quyết định 133 (bệnh viện yêu cầu mở cho Windows 10 bản 22H2, giữ Windows 11): script cài nhận bản dựng 19045 trở lên của Windows bản máy trạm, in một cảnh báo trên Windows 10; mã nguồn máy chủ, giao diện và chương trình điểm chỉ không đổi. Hệ quả bệnh viện chấp nhận: Windows 10 đã hết bản vá bảo mật thường kỳ nên kiosk, máy nhân viên Windows 10 là điểm yếu hơn trong mô hình đe dọa (phần mềm lạ chiếm được máy thì gọi được máy đọc); Windows 10 Pro 22H2 không nằm trong danh sách hệ điều hành Microsoft hỗ trợ cho .NET 10; chưa chạy thử trên máy Windows 10 thật, chưa kiểm chứng SDK của SecuGen trên Windows 10. Bật ở PROD cho máy Windows 10 cần Phòng CNTT và pháp chế đồng ý (trien-khai mục 9b bước 1).
- CSP phải có `connect-src 'self' http://127.0.0.1:18130`. Máy chủ đang chạy giữ `web.config` cũ của ConsentWeb khi cập nhật, nên CNTT sửa tay một lần ([trien-khai.md](trien-khai.md) mục 5.56); chưa sửa thì kiosk chỉ ký tay.
- Tên máy đọc trên nút **Kiểm tra** hiện *SecuGen* cho tới khi bảng mã mẫu máy đọc được điền sau chạy thử.
- Mọi lỗi của chương trình hay máy đọc (chưa cắm, chưa cài SDK, treo, sai phiên bản) chỉ làm mất nút điểm chỉ; ký tay luôn dùng được.
