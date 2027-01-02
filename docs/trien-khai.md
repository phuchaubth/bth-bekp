# Hướng dẫn triển khai — BTH-DOP

> Dành cho phòng CNTT bệnh viện. Áp dụng cho máy chủ **Windows Server** tại bệnh viện (quyết định 5).
> **Bệnh viện triển khai theo hình thức A. IIS + SQL Server 2025 Standard** trên Windows Server (quyết định 12, điều chỉnh 13/11/2026: hiện chưa bố trí hạ tầng Docker) — làm theo **mục 5**. Hình thức B (Docker) giữ lại để chuyển sang sau này. Người bệnh **ký trên điện thoại thông minh** (quyết định 13) — chuẩn bị điện thoại theo **mục 9a**. Phần sao lưu, khôi phục, khóa và vận hành dùng chung.
> Các file mẫu nằm trong thư mục [`deploy/`](../deploy). Mọi giá trị trong tài liệu này là ví dụ; **không có bí mật thật nào trong repo**.

---

## 1. Kiến trúc triển khai

```
Trình duyệt (máy tính bàn, điện thoại ký phiếu) ──HTTPS──► IIS: site ConsentWeb (giao diện + ARR chuyển tiếp)
                                                                   ├── /            → file tĩnh của giao diện web (frontend/dist)
                                                                   └── /api, /health → API ASP.NET Core (cổng nội bộ, không mở ra ngoài)
                                                                                          ├── SQL Server (CSDL ConsentManagement)
                                                                                          └── Thư mục PDF đã ký (Storage:DocumentsPath)
```

- **HTTPS là bắt buộc:** camera quét QR CCCD chỉ hoạt động qua HTTPS; cookie phiên đăng nhập chỉ gửi qua HTTPS ngoài môi trường phát triển. **Bệnh viện dùng chứng chỉ công cộng** (quyết định 15), xem mục 2a.
- API chỉ nghe trên `localhost` (hoặc mạng nội bộ Docker) và nhận yêu cầu từ reverse proxy; không mở cổng API ra mạng bệnh viện.
- Dung lượng: khoảng 200–500 KB cho mỗi PDF đã ký; với 500–3.000 phiếu/ngày cần dự trù **200–550 GB/năm** cho thư mục PDF (xem kế hoạch, mục 2.7). CSDL nhỏ hơn nhiều (nội dung phiếu dạng JSON mã hóa, không chứa PDF).

## 2. Yêu cầu

| Thành phần | Yêu cầu |
|---|---|
| Hệ điều hành | Windows Server 2019 trở lên (hoặc Linux nếu dùng Docker) |
| SQL Server | **SQL Server 2025 Standard** (quyết định 16, mục 2b). Đã kiểm thử toàn bộ với 2025 (mặc định của kiểm thử tích hợp) và 2022. Collation CSDL: `Vietnamese_CI_AS` hoặc `Latin1_General_100_CI_AI` (ứng dụng tự đặt collation không dấu cho cột tìm kiếm) |
| Hình thức A (IIS) | IIS 10 với **ASP.NET Core Hosting Bundle 10.0**, **URL Rewrite**, **Application Request Routing (ARR)**; .NET SDK 10 trên máy build |
| Hình thức B (Docker) | Docker Engine 24+ và Docker Compose v2 (Windows: Docker Desktop hoặc Docker Engine với container Linux) |
| Máy trạm | Chrome/Edge bản mới |
| Kiosk Windows điểm chỉ (tùy chọn, quyết định 130) | Windows 11 x64 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 x64 (bản dựng 19045, quyết định 133), Windows 10 có lưu ý riêng ở mục 9b bước 1; Chrome hoặc Edge **từ bản 146**; **.NET Runtime 10** và **ASP.NET Core Runtime 10** bản x64 cài vào `C:\Program Files\dotnet` (không cần Hosting Bundle); máy đọc vân tay SecuGen cắm USB cùng driver của SecuGen và **FDx SDK Pro for Windows** bản x64 do bệnh viện xin từ SecuGen, tự cài. **Chưa có thư trả lời bằng văn bản của SecuGen về hai điểm (c), (d) của giấy phép SDK thì không cài chương trình điểm chỉ với máy đọc thật trên bất kỳ kiosk nào, kể cả kiosk chạy thử** (mục 9b) |
| Điện thoại ký phiếu | iPhone iOS 16+ (Safari) hoặc Android 10+ (Chrome bản mới), màn hình từ 6 inch; kết nối Wi-Fi nội bộ tới máy chủ |
| Phần cứng tối thiểu | 4 vCPU, 8 GB RAM cho máy chủ ứng dụng; SQL Server theo khuyến nghị của Microsoft |

## 2a. Chứng chỉ HTTPS công cộng (quyết định 15)

1. **Tên miền** (quyết định 15): tài liệu này dùng tên giả `phieudongthuan.benhvien.example`, thay bằng tên miền thật của bệnh viện. Trên **DNS nội bộ**, trỏ tên này về IP nội bộ của máy chủ; điện thoại và máy trạm vào bằng Wi-Fi/mạng nội bộ. Không cần mở hệ thống ra Internet. Nếu có DNS công cộng cho tên miền gốc của bệnh viện (tên giả `benhvien.example`), không cần bản ghi A công cộng cho tên này (chỉ cần bản ghi TXT khi xác thực DNS-01).
2. **Cấp chứng chỉ:** từ một CA công cộng (thương mại hoặc Let's Encrypt). Vì máy chủ không mở ra Internet, xác thực tên miền bằng **bản ghi DNS (DNS-01)** hoặc theo quy trình của nhà cung cấp chứng chỉ thương mại.
3. **Gia hạn:** thời hạn tối đa của chứng chỉ công cộng đang rút ngắn theo quy định chung của các CA (200 ngày từ 15/3/2026, 100 ngày từ 15/3/2027, 47 ngày từ 15/3/2029). Nên **tự động gia hạn** (ví dụ win-acme trên Windows, hoặc certbot với plugin DNS) và đặt cảnh báo trước khi hết hạn 30 ngày.
4. **Gắn chứng chỉ** vào binding HTTPS của site `ConsentWeb` trên IIS (mục 5.3), kèm chuỗi chứng chỉ trung gian đầy đủ. Trên Windows có thể dùng **win-acme** (Let's Encrypt, xác thực DNS) để cấp, gắn binding IIS và tự gia hạn bằng Task Scheduler; hoặc nhập chứng chỉ thương mại vào kho *Local Computer → Personal* rồi chọn trong binding. Điện thoại và máy trạm **không cần cài thêm chứng chỉ**.
5. Không dùng chứng chỉ có ký tự đại diện (`*.`) chung với các hệ thống khác nếu khóa riêng phải sao chép sang nhiều máy; ưu tiên chứng chỉ riêng cho tên miền này.

## 2b. Chọn phiên bản SQL Server

Đo trên CSDL thử nghiệm: mỗi phiếu hoàn tất chiếm khoảng **30 KB** trong CSDL (nội dung phiếu mã hóa, **ảnh chữ ký tay mã hóa khoảng 15 KB**, nhật ký audit, chỉ mục). File PDF đã ký nằm ở thư mục riêng, không tính vào CSDL.

| Số phiếu/ngày | CSDL tăng mỗi năm (ước tính) | Sau 10 năm |
|---|---|---|
| 500 | khoảng 5–6 GB | khoảng 55 GB |
| 1.500 | khoảng 16 GB | khoảng 160 GB |
| 3.000 | khoảng 33 GB | khoảng 330 GB |

- **Bệnh viện chọn SQL Server 2025 Standard** (quyết định 16). Kiểm thử tích hợp và môi trường phát triển (`docker-compose.yml`) dùng SQL Server 2025 **bản Standard Developer** (`MSSQL_PID=StandardDeveloper`), cùng tính năng với bản Standard; ứng dụng cũng chạy được với 2022. Cài bản cập nhật tích lũy (CU) mới nhất; mức tương thích CSDL để mặc định của 2025.
- **Không dùng Express cho môi trường chính thức:** Express giới hạn dung lượng mỗi CSDL (10 GB ở bản 2022), trong khi phiếu phải lưu theo thời hạn hồ sơ bệnh án và không xóa. Express chỉ hợp cho môi trường thử nghiệm hoặc thí điểm ngắn ở một vài khoa.
- **Enterprise không cần thiết:** giới hạn lõi và bộ nhớ của Standard cao hơn nhiều so với nhu cầu của ứng dụng.
- **Giấy phép:** Standard theo lõi (tối thiểu 4 lõi) hoặc theo máy chủ + CAL. Phòng CNTT đối chiếu với hợp đồng bản quyền hiện có của bệnh viện. Ứng dụng hỗ trợ từ 2017, nhưng chỉ kiểm thử thường xuyên với 2025 và 2022.
- **Cấu hình gợi ý:** 4 lõi, 16 GB RAM cho SQL Server; ổ dữ liệu và ổ nhật ký giao dịch tách riêng; chế độ khôi phục **Full** với sao lưu nhật ký định kỳ (mục 7); SQL Agent lên lịch sao lưu (Standard có sẵn).
- SQL Server có thể đặt trên máy chủ CSDL sẵn có của bệnh viện hoặc cùng máy chủ IIS; ứng dụng chỉ cần kết nối tới cổng 1433.

## 3. Bí mật và cấu hình

Tất cả bí mật đặt bằng **biến môi trường** (IIS: biến môi trường của Application Pool; Docker: file `--env-file` nằm ngoài repo, quyền đọc chỉ cho quản trị). Không ghi vào `appsettings.json`, không commit.

| Biến môi trường | Ý nghĩa | Cách tạo |
|---|---|---|
| `ConnectionStrings__Default` | Chuỗi kết nối SQL Server bằng tài khoản `consent_app` (quyền tối thiểu, mục 4) | `Server=tcp:SQL01,1433;Database=ConsentManagement;User Id=consent_app;Password=…;Encrypt=True;TrustServerCertificate=False` (`True` nếu SQL Server dùng chứng chỉ tự ký) |
| `Jwt__SigningKey` | Khóa ký token đăng nhập, ≥ 32 ký tự ngẫu nhiên | `openssl rand -base64 48` hoặc PowerShell (bộ sinh số ngẫu nhiên an toàn, **không dùng `Get-Random`**): `$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)` |
| `DataProtection__FieldEncryptionKey` | Khóa AES-256 mã hóa CCCD, SĐT, BHYT, nội dung phiếu, ảnh chữ ký và PDF đã ký. **Mất khóa = mất dữ liệu** | `openssl rand -base64 32`, hoặc lệnh PowerShell ở dòng trên với `byte[] 32` |
| `DataProtection__BlindIndexKey` | Khóa HMAC cho chỉ mục mù (tra cứu CCCD). Phải khác khóa trên | `openssl rand -base64 32`, hoặc lệnh PowerShell với `byte[] 32` |
| `Seed__Enabled`, `Seed__AdminPassword` | Tạo vai trò hệ thống và tài khoản `admin` lần đầu (phải đổi mật khẩu ở lần đăng nhập đầu). Sau khi đăng nhập được, **xóa `Seed__AdminPassword`** | — |
| `Seed__DemoData` | Phải là `false` (API từ chối khởi động nếu bật ở Production) | — |
| `Storage__DocumentsPath` | Thư mục lưu PDF đã ký. Ổ đĩa riêng hoặc thư mục mạng (tài khoản chạy ứng dụng cần quyền ghi) | ví dụ `D:\ConsentDocuments` |
| `AllowedHosts` | Tên máy chủ được chấp nhận (chống giả mạo Host). IIS: `phieudongthuan.benhvien.example;localhost;127.0.0.1` (thêm `localhost` để kiểm tra sức khỏe trực tiếp trên máy chủ; API chỉ nghe trên `127.0.0.1` nên không mở rộng truy cập) | — |
| `ReverseProxy__TrustAllProxies` | `true` khi API chỉ nhận yêu cầu từ reverse proxy trên cùng máy (để ghi đúng IP người dùng vào nhật ký) | — |
| `Jwt__AccessTokenMinutes`, `Jwt__SigningTokenMinutes`, `Auth__*`, `RateLimiting__*` | Tùy chọn; mặc định hợp lý (xem [kiến trúc, mục 9](kien-truc.md#9-cấu-hình-và-bí-mật)) | — |
| `His__Provider` | `None` (chưa kết nối HIS) | — |
| `PatientSource__Provider`, `PatientSource__BaseUrl`, `PatientSource__ApiKey` | Tùy chọn: lấy thông tin người bệnh qua API thông tin người bệnh (mục 5.5), hoặc `Database` để đọc thẳng view trên CSDL chung (mục 5.50, cùng các biến `PatientSource__ConnectionString`, `PatientSource__Query`…). Mặc định `None` (tắt) | Khóa API giống khóa đặt ở `PatientInfo__ApiKeys__0` |
| `Kiosk__Fingerprint__Enabled` | Tùy chọn (quyết định 130): `true` cho người bệnh điểm chỉ thay chữ ký tại kiosk Windows đã cài chương trình điểm chỉ (mục 5.56, 9b). Không đặt là `false` (tắt). Chỉ nhận `true` hoặc `false`, không phân biệt hoa thường; giá trị khác (ví dụ `1`, `0`, `yes`, để trống) thì **API không khởi động** và nhật ký ghi `Failed to convert configuration value … at 'Kiosk:Fingerprint:Enabled' to type 'System.Boolean'` (mục 11). Không phải bí mật | — |
| `SigningMode__Fingerprint__Enabled` | Tùy chọn (quyết định 132): `true` cho người bệnh điểm chỉ thay chữ ký ở chế độ ký trên máy tính Windows 11 hoặc Windows 10 bản 22H2 của nhân viên đã cài chương trình điểm chỉ (mục 5.57, 9c). Công tắc riêng, không phụ thuộc `Kiosk__Fingerprint__Enabled`. Không đặt là `false` (tắt). Chỉ nhận `true` hoặc `false` như dòng trên; giá trị khác thì **API không khởi động**, nhật ký ghi `Failed to convert configuration value … at 'SigningMode:Fingerprint:Enabled' to type 'System.Boolean'` (mục 11). Không phải bí mật | — |

**Lưu khóa:** in hoặc ghi 3 khóa (`Jwt__SigningKey`, hai khóa `DataProtection__*`) vào kho mật khẩu của phòng CNTT và một bản niêm phong, **tách khỏi bản sao lưu CSDL**. Không có khóa thì bản sao lưu CSDL và thư mục PDF không đọc được.

Tên đơn vị in trên PDF (cơ quan chủ quản, tên bệnh viện, địa danh) do quản trị nhập tại **Quản trị → Cấu hình hệ thống** sau khi triển khai; không cần đặt trong cấu hình.

## 4. Cơ sở dữ liệu

### 4.1. Tạo CSDL và tài khoản

Chạy [`deploy/sql/01-create-login.sql`](../deploy/sql/01-create-login.sql) bằng tài khoản quản trị SQL Server (SSMS hoặc `sqlcmd`), **sau khi đổi hai mật khẩu mẫu trong script**. Script tạo:

- CSDL `ConsentManagement` (RECOVERY FULL).
- `consent_app`: tài khoản ứng dụng, chỉ đọc/ghi dữ liệu (`db_datareader`, `db_datawriter`, `UPDATE` trên schema để dùng sequence số phiếu). Không tạo/sửa được bảng và không xóa được nhật ký audit (bảng `AuditLogs` còn có trigger chặn UPDATE/DELETE).
- `consent_migrator`: tài khoản chạy migration (`db_owner`), chỉ dùng lúc triển khai/nâng cấp; có thể `ALTER LOGIN … DISABLE` giữa các lần nâng cấp.

### 4.2. Chạy migration (tạo/nâng cấp lược đồ)

Gói triển khai (mục 5.1) có `cap-nhat-csdl.sql`: script SQL sinh từ các migration, **idempotent** (mỗi migration chỉ chạy khi chưa có trong bảng `__EFMigrationsHistory`, chạy lại không gây hại), mỗi migration trong một giao dịch. Script PowerShell `cap-nhat-csdl.ps1` cạnh nó chạy script này bằng tài khoản `consent_migrator`. Từ gói 124, hai file này thay `efbundle.exe` (quyết định 83, mục 5.29).

Trên máy chủ (hoặc máy quản trị có kết nối tới SQL Server), mở Windows PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File C:\Setup\goi-<mã>\cap-nhat-csdl.ps1 -MayChu 'tcp:SQL01,1433' -Csdl ConsentManagement
```

- Script hỏi mật khẩu `consent_migrator` (không hiện khi gõ, không ghi ra file, không đưa lên dòng lệnh). Mặc định `-MayChu 'tcp:localhost,1433'`, `-Csdl ConsentManagement`, `-TaiKhoan consent_migrator`; môi trường UAT chung máy với Prod: `-Csdl ConsentManagement_UAT -TaiKhoan consent_migrator_uat` (máy UAT riêng dựng theo bố cục của Prod, quyết định 120: dùng mặc định).
- Script in số migration CSDL đang có, số migration của gói, các migration sẽ chạy; chạy xong in `Đã chạy migration …` từng migration rồi `Xong: CSDL đã cập nhật.` CSDL đã đủ thì in `CSDL đã có đủ migration của gói này, không cần cập nhật. Xong.`
- Một migration lỗi thì cả migration đó được hoàn tác (giao dịch, `XACT_ABORT ON`), các migration chạy xong trước đó giữ nguyên; script in lỗi và trả mã 1. Sửa nguyên nhân rồi chạy lại.
- CSDL có migration mà gói không có (đang cài gói cũ hơn bản đang chạy) thì script dừng, không đổi gì.
- Không cần cài thêm gì: script dùng thư viện SQL Server có sẵn của Windows, chạy được trên Windows PowerShell 5.1 và PowerShell 7.

**Sao lưu CSDL trước mỗi lần nâng cấp.** Không bật `Database__ApplyMigrationsOnStartup` ở môi trường chính thức. Có thể mở `cap-nhat-csdl.sql` bằng SSMS để xem hoặc chạy tay (dòng đầu file đã bật `XACT_ABORT`, `QUOTED_IDENTIFIER`; chạy bằng `sqlcmd` thì thêm `-b -f 65001`).

Tự tạo script trên máy build (có .NET SDK 10) như quy trình đóng gói. Quy trình đóng gói thêm vào đầu file các dòng `SET XACT_ABORT ON`, `SET QUOTED_IDENTIFIER ON`, `SET ANSI_NULLS ON`:

```bash
cd backend
dotnet tool restore
dotnet tool run dotnet-ef migrations script --idempotent --project src/Consent.Persistence --startup-project src/Consent.Persistence \
  --configuration Release --output ../artifacts/cap-nhat-csdl.sql
```

Migration viết lệnh SQL tay (`migrationBuilder.Sql`) mà lệnh phải đứng đầu lô (`CREATE TRIGGER`, `CREATE VIEW`…) hoặc dùng cột vừa thêm trong cùng migration thì bọc `MigrationSql.Exec(...)`, vì script đặt mỗi migration trong khối `IF NOT EXISTS … BEGIN … END` (test `MigrationScriptTests` chạy script trên SQL Server thật và báo lỗi nếu quên).

## 5. Hình thức A — IIS + SQL Server có sẵn

### 5.1. Lấy gói triển khai

**Cách 1 (khuyến nghị): tải gói đã đóng gói sẵn.** Mỗi lần có mã nguồn mới, GitHub Actions chạy quy trình *Gói triển khai IIS* (`.github/workflows/package-iis.yml`) và tạo file `goi-trien-khai-iis-<mã commit>.zip` (giữ 30 ngày). Vào repo trên GitHub → **Actions** → *Gói triển khai IIS* → lần chạy mới nhất có dấu ✓ → mục **Artifacts** → tải về (cần tài khoản GitHub có quyền đọc repo). Giải nén trên máy chủ:

| Thư mục/file trong gói | Chép tới | Ghi chú |
|---|---|---|
| `ConsentApi\` | `D:\Apps\ConsentApi` | Đã gồm `web.config` mẫu (`deploy/iis/web.config`) |
| `ConsentWeb\` | `D:\Apps\ConsentWeb` | Đã gồm `web.config` mẫu (`deploy/iis/web.frontend.config`); thư mục con `huong-dan-su-dung` là ảnh của hướng dẫn sử dụng (trang Hỗ trợ, mục 5.27) |
| `PatientInfoApi\` | `C:\Apps\PatientInfoApi` | Tùy chọn: API thông tin người bệnh (mục 5.5); đã gồm `web.config` mẫu (`deploy/iis/web.patientinfo.config`) |
| `cap-nhat-csdl.ps1`, `cap-nhat-csdl.sql` | Chạy tại thư mục gói | Cập nhật lược đồ CSDL (mục 4.2); từ gói 124 thay `efbundle.exe` |
| `sql\` | Máy có SSMS | `01-create-login.sql`, `02-backup.sql`, `03-restore.sql`, `04-patientinfo-reader.sql`, `05-uat-create-login.sql`; `06-xoa-du-lieu-chay-thu.sql` (dùng qua script bên dưới, mục 5.11); `07-his-accounts-reader.sql` (mục 5.70) |
| `cap-nhat-moi-truong.ps1` | Chạy tại thư mục gói | Cài gói lên UAT rồi Prod (mục 5.10) |
| `xoa-du-lieu-chay-thu.ps1` | Chạy tại thư mục gói | Xóa phiếu, báo cáo điều dưỡng chạy thử trước khi dùng thật (mục 5.11) |
| `xem-phien-ban.ps1` | Chạy tại thư mục gói | So sánh phiên bản đang cài trên máy chủ với gói này, chỉ đọc (mục 5.17) |
| `doi-sang-view.ps1` | Máy có `PatientInfoApi` | Đổi `PatientInfoApi` sang đọc view trên CSDL chung thay vì bảng HIS (mục 5.49); với `-DocTrucTiep` chuyển cấu hình sang phần mềm phiếu đọc thẳng view và dừng `PatientInfoApi` (mục 5.50); chạy thử trước, `-Luu` mới ghi |
| `KioskFingerprintHelper\` | Không chép lên máy chủ. Kiosk Windows có máy đọc: chép **cả file gói** `.zip` sang kiosk, so mã SHA256 rồi giải nén như mục 9b bước 4; không chép riêng thư mục này hay script | Tùy chọn (quyết định 130): chương trình điểm chỉ, gồm `KioskFingerprint.Helper.dll`, `KioskFingerprint.Helper.deps.json`, `KioskFingerprint.Helper.runtimeconfig.json`, `KioskFingerprint.Helper.pdb` (thông tin gỡ lỗi, như các thư mục API), `appsettings.json`, `version.json`. Không có file `.exe`, `web.config`, `appsettings.Development.json` hay file nào của SecuGen. Script cài chép vào `%ProgramFiles%\BTH-DOP\DiemChi` (mục 9b) |
| `cai-dat-diem-chi.ps1` | Chạy trên kiosk, trong thư mục giải nén cả gói (mục 9b bước 4), cạnh thư mục `KioskFingerprintHelper\`; không chép riêng script | Cài, cập nhật, gỡ chương trình điểm chỉ trên kiosk Windows (mục 9b). Chưa có thư trả lời của SecuGen về giấy phép SDK thì không cài với máy đọc thật |
| `PHIEN-BAN.txt` | Lưu vào biên bản bàn giao | Số gói, mã commit và ngày đóng gói |

Mỗi thư mục `ConsentApi\`, `ConsentWeb\`, `PatientInfoApi\`, `KioskFingerprintHelper\` có file `version.json` (số gói, mã commit, thời điểm đóng gói; quyết định 67): chép cùng thư mục, không sửa, không xóa.

**Cách 2: tự build** trên một máy có .NET SDK 10 và Node.js 24.15 trở lên (kết quả giống cách 1):

```bash
# API
cd backend
dotnet publish src/Consent.Api/Consent.Api.csproj -c Release -r win-x64 --self-contained false -o ../artifacts/api
# Giao diện web
cd ../frontend
npm ci && npm run build          # kết quả trong frontend/dist
```

Sao chép `artifacts/api` → `D:\Apps\ConsentApi`, `frontend/dist` → `D:\Apps\ConsentWeb` trên máy chủ. Thay `D:\Apps\ConsentApi\web.config` bằng [`deploy/iis/web.config`](../deploy/iis/web.config) và chép [`deploy/iis/web.frontend.config`](../deploy/iis/web.frontend.config) thành `D:\Apps\ConsentWeb\web.config`.

### 5.2. Site API (cổng nội bộ)

1. Tạo Application Pool `ConsentApi`: .NET CLR version **No Managed Code**, identity `ApplicationPoolIdentity`, *Start Mode* = AlwaysRunning, *Idle Time-out* = 0.
2. Tạo site `ConsentApi` trỏ `D:\Apps\ConsentApi`, binding **http, địa chỉ `127.0.0.1`, cổng 5080** (không binding địa chỉ ngoài).
3. Đặt biến môi trường cho Application Pool (IIS Manager → Application Pools → ConsentApi → *Advanced Settings* → *Environment Variables*, hoặc PowerShell):

   ```powershell
   Import-Module WebAdministration
   $pool = 'ConsentApi'
   $vars = @{
     'ASPNETCORE_ENVIRONMENT'            = 'Production'
     'ConnectionStrings__Default'        = 'Server=tcp:SQL01,1433;Database=ConsentManagement;User Id=consent_app;Password=…;Encrypt=True;TrustServerCertificate=True'
     'Jwt__SigningKey'                   = '…'
     'DataProtection__FieldEncryptionKey'= '…'
     'DataProtection__BlindIndexKey'     = '…'
     'Storage__DocumentsPath'            = 'D:\ConsentDocuments'
     'AllowedHosts'                      = 'phieudongthuan.benhvien.example;localhost;127.0.0.1'
     'ReverseProxy__TrustAllProxies'     = 'true'
     'Seed__Enabled'                     = 'true'
     'Seed__AdminPassword'               = '…'   # xóa sau khi đăng nhập lần đầu
     'Seed__DemoData'                    = 'false'
   }
   foreach ($k in $vars.Keys) {
     Add-WebConfigurationProperty -pspath 'MACHINE/WEBROOT/APPHOST' -filter "system.applicationHost/applicationPools/add[@name='$pool']/environmentVariables" -name '.' -value @{name=$k; value=$vars[$k]}
   }
   ```

4. Cấp quyền *Modify* cho `IIS AppPool\ConsentApi` trên `D:\ConsentDocuments` (và quyền *Read* trên `D:\Apps\ConsentApi`).
5. Kiểm tra: `curl http://127.0.0.1:5080/health` → `{"status":"Healthy"}`; `curl http://127.0.0.1:5080/health/ready` → kết nối được SQL Server.

### 5.3. Site Web (HTTPS, công khai trong mạng bệnh viện)

1. Cài **URL Rewrite** và **ARR**, rồi cấu hình ARR ở cấp máy chủ (PowerShell quản trị):

   ```powershell
   Import-Module WebAdministration
   # Bật proxy; giữ nguyên Host gốc (phieudongthuan.benhvien.example) khi chuyển tới API; không sửa Host trong header phản hồi.
   Set-WebConfigurationProperty -pspath 'MACHINE/WEBROOT/APPHOST' -filter 'system.webServer/proxy' -name 'enabled' -value 'True'
   Set-WebConfigurationProperty -pspath 'MACHINE/WEBROOT/APPHOST' -filter 'system.webServer/proxy' -name 'preserveHostHeader' -value 'True'
   Set-WebConfigurationProperty -pspath 'MACHINE/WEBROOT/APPHOST' -filter 'system.webServer/proxy' -name 'reverseRewriteHostInResponseHeaders' -value 'False'
   # Cho phép rule "API proxy" đặt header X-Forwarded-Proto (thiếu bước này IIS trả lỗi 500).
   Add-WebConfigurationProperty -pspath 'MACHINE/WEBROOT/APPHOST' -filter 'system.webServer/rewrite/allowedServerVariables' -name '.' -value @{name='HTTP_X_FORWARDED_PROTO'}
   ```

   ARR tự thêm header `X-Forwarded-For` (IP thật của người dùng) để API ghi đúng vào nhật ký.
2. Tạo site `ConsentWeb` trỏ `D:\Apps\ConsentWeb`, binding **https cổng 443**, hostname `phieudongthuan.benhvien.example`, chọn chứng chỉ; thêm binding http 80 với rule chuyển hướng sang https (hoặc không mở 80).
3. `web.config` của site (bản mẫu) chuyển tiếp `/api/*` và `/health*` tới `http://127.0.0.1:5080` (dùng IP: `localhost` có thể thành IPv6 `::1` mà site API chỉ nhận `127.0.0.1`, IIS trả 400 *Invalid Hostname*), các đường dẫn khác trả `index.html`, và đặt security header giống `frontend/nginx.conf` (CSP có `frame-src blob:` để xem PDF trong ứng dụng). Nếu API chạy cổng khác, sửa URL trong rule *API proxy*.
4. Kiểm tra qua IIS: `https://phieudongthuan.benhvien.example/health/ready` trả `Healthy`. Lỗi 400 thường do `AllowedHosts` hoặc `preserveHostHeader`; lỗi 500 thường do thiếu `allowedServerVariables` (bước 1).
5. Mở `https://phieudongthuan.benhvien.example`, đăng nhập `admin`, đổi mật khẩu, vào **Quản trị → Cấu hình hệ thống** nhập tên đơn vị.

### 5.4. Nâng cấp phiên bản

Trước khi cài, giải nén gói rồi chạy `xem-phien-ban.ps1` để biết gói mới hơn hay cũ hơn bản đang cài; sau khi cài, thẻ **Phiên bản đã cài** ở trang *Quản trị → Bảo trì hệ thống* phải báo giao diện và máy chủ cùng gói mới (mục 5.17).

1. Sao lưu CSDL (mục 7). 2. Chạy gói migration mới (mục 4.2; bản có quyết định 41 thêm bảng `UserDepartments` và cột `Patients.CreatedByUserId`, mục 5.8). 3. Dừng Application Pool `ConsentApi`, thay thư mục `D:\Apps\ConsentApi` (giữ `web.config`), khởi động lại. 4. Thay `D:\Apps\ConsentWeb` bằng `dist` mới (giữ `web.config`). 5. Nếu có cài API thông tin người bệnh (mục 5.5): dừng Application Pool `PatientInfoApi`, thay thư mục `C:\Apps\PatientInfoApi` bằng thư mục `PatientInfoApi\` của gói mới (giữ `web.config`), khởi động lại; biến môi trường nằm ở Application Pool nên được giữ nguyên. 6. Kiểm tra `/health/ready` và đăng nhập thử.

**Khi bản mới đổi định nghĩa một mẫu khởi tạo sẵn** (ví dụ TTNB in theo bản giấy QT-KNGT/BM03, quyết định 33): máy chủ đang chạy vẫn giữ phiên bản mẫu cũ, nên sau khi cài gói, người quản lý mẫu vào **Mẫu phiếu → mẫu đó → Tạo phiên bản mới**, mở thẻ **Soạn định nghĩa (JSON)**, dán đè bằng nội dung file `backend/src/Consent.Application/ConsentTemplates/Defaults/<mã mẫu>.json` của bản mới, bấm **Lưu phiên bản nháp** rồi **Phát hành**. Phải cài gói trước: bản cũ không biết các tùy chọn mới và sẽ bỏ mất chúng khi lưu. Phiếu đã lập giữ phiên bản cũ; PDF đã ký giữ nguyên. Quyết định 43 (18/11/2026) đổi hai mẫu `QT-KNGT-BM10` và `TUVAN-CONGTT`: làm như trên cho từng mẫu. Phiên bản mới của `TUVAN-CONGTT` không còn bước xác nhận "Người tư vấn" (Tiếp đón): người tư vấn là người xác nhận cuối, nên kiểm tra **Sửa thông tin mẫu → vai trò xác nhận cuối** (mặc định Điều dưỡng). Vai trò này áp dụng ngay cho cả phiếu tư vấn đang chờ xác nhận theo phiên bản cũ, nên đổi khi các phiếu đó đã xong. Cấu hình ký đã sửa trên phiên bản cũ (nếu có) cần sửa lại trên phiên bản mới.

**Thay bốn mẫu cũ bằng Phiếu đăng ký khám bệnh ngoại trú (quyết định 104).** Gói có quyết định 104 chỉ khởi tạo mẫu
`QT-KNGT-BM03` (bản tiếng Việt kèm bản tiếng Anh); lần khởi động đầu tiên sau khi cài, mẫu này được tạo ở dạng **nháp**.
Bốn mẫu cũ không bị xóa (giữ phiếu đã ký). Sau khi cài gói: (1) *Mẫu phiếu* → mở `QT-KNGT-BM03` → *Xem trước* (đổi
*Tiếng Việt / English* để xem hai bản) → **Phát hành**; (2) mở lần lượt `QT-KNGT-BM02`, `TTNB-NGOAITRU`, `QT-KNGT-BM10`,
`TUVAN-CONGTT` → *Sửa thông tin mẫu* → bỏ chọn **Đang sử dụng** → Lưu (mẫu ngừng sử dụng không còn trong danh sách lập
phiếu, phiếu cũ vẫn xem và tải PDF được); (3) *Quản trị → Cấu hình hệ thống → Kiosk người bệnh tự làm phiếu*: bỏ các mẫu cũ,
chọn `QT-KNGT-BM03`; (4) nếu dùng bộ phiếu, sửa bộ phiếu cho chỉ còn mẫu mới.

**Theo bản giấy mới (quyết định 170, 171, 172, 174).** Cài gói trước, rồi *Mẫu phiếu → QT-KNGT-BM03 → Tạo phiên bản mới → Soạn định nghĩa
(JSON)*, dán đè nội dung file `QT-KNGT-BM03.json` của bản mới → **Lưu phiên bản nháp** → *Xem trước* (cả hai ngôn ngữ) →
**Phát hành**. Cấu hình ký đã sửa trên phiên bản cũ (nếu có) cần sửa lại. Phiên bản này không còn `languageBy`: phiếu mở ra
bằng tiếng Việt, không tự đổi ngôn ngữ theo quốc tịch, PDF in cả hai bản.

**Đưa Giấy cam kết nhập viện nội trú vào dùng (quyết định 202).** Lần khởi động đầu tiên sau khi cài, mẫu `40-BV2` được tạo ở dạng
**nháp**, dùng cho toàn viện. Máy có dữ liệu demo (`Seed__DemoData=true`, thường là UAT) thì mẫu được **phát hành sẵn cho toàn viện**: làm
bước 1 ngay sau khi cài, bỏ bước 2. Làm theo thứ tự:

1. *Mẫu phiếu* → mở `40-BV2` → *Sửa thông tin mẫu*: ô **Khoa dùng mẫu này** chọn **Khoa Cấp cứu**; ô vai trò xác nhận cuối giữ *Điều
   dưỡng*, hoặc đổi cho đúng người ký ô "Người cung cấp thông tin". Bấm **Lưu**.
2. *Xem trước*, đúng rồi thì **Phát hành**.
3. Nhân viên của khoa tải lại trang thì thấy menu **Nội trú**.

Quên chọn khoa thì mọi khoa đều thấy menu và lập được giấy này; chọn lại lúc nào cũng được, ai đã có giấy để xem thì vẫn thấy menu.

Khoa dùng kiosk cho giấy này thì thêm mẫu ở *Quản trị → Cấu hình hệ thống → Kiosk người bệnh tự làm phiếu*; tài khoản kiosk phải thuộc
Khoa Cấp cứu. Danh sách mẫu của kiosk dùng chung toàn viện, nên kiosk ở Khoa Cấp cứu hỏi lần lượt cả Phiếu đăng ký khám (mẫu toàn viện)
lẫn giấy này, và người bệnh phải trả lời hai lần các câu giống nhau (dân tộc, tôn giáo, nghề nghiệp…). Chưa cần kiosk thì để nhân viên
lập giấy trên máy tính, điện thoại.

Giấy này không theo **Thứ tự thời gian** (mục 5.86) nhưng có theo **hạn ký của nhân viên** (mục 5.81): nhân viên ký quá số phút kể từ giờ
tiếp nhận thì phải được duyệt giờ ký. Người bệnh nằm theo dõi ở Khoa Cấp cứu vài giờ rồi mới nhập viện dễ vượt mức này.

Máy có bật đẩy PDF lên HIS thì chọn nơi lưu cho cả mẫu `40-BV2`. Từ quyết định 205, giấy này nằm trong **bệnh án nội trú**: chỉ chọn được
vị trí ở cây nội trú, máy chủ cần thêm ba câu truy vấn (mục 5.87, phần B bước 5). Riêng quyết định 202 không có migration, không đổi biến
môi trường.

**Hai mẫu theo bản giấy mới (quyết định 203, 204).** Cài gói trước, vì bản cũ không biết các tùy chọn mới (`paperFormStyle`, `mark`, `note`)
và bỏ mất chúng khi lưu. Sau đó:

1. `QT-KNGT-BM03`: *Mẫu phiếu → QT-KNGT-BM03 → Tạo phiên bản mới → Soạn định nghĩa (JSON)*, dán đè nội dung file `QT-KNGT-BM03.json` của
   bản mới → **Lưu phiên bản nháp** → *Xem trước* cả hai ngôn ngữ → **Phát hành**. Cấu hình ký đã sửa trên phiên bản cũ (nếu có) cần sửa lại.
2. `40-BV2`: máy đã cài bản có quyết định 202 thì đang giữ nội dung giấy cũ (còn mục chọn hình thức khám).
   - Mẫu **đã phát hành**: làm như bước 1 với file `40-BV2.json`. Mẫu này chỉ có một bản song ngữ.
   - Mẫu **còn nháp**: mở bản nháp, dán đè nội dung file `40-BV2.json` → **Lưu phiên bản nháp**, rồi làm phần *Đưa Giấy cam kết nhập viện
     nội trú vào dùng* ở trên: chọn Khoa Cấp cứu trước, phát hành sau.
   - Máy chưa từng cài bản đó: mẫu được tạo sẵn theo giấy mới, chỉ làm phần *Đưa Giấy cam kết nhập viện nội trú vào dùng*.
3. Máy kiosk đang mở: đóng trang rồi mở lại để nhận phiên bản mới.

Phiếu đã lập giữ phiên bản cũ, vẫn ký và in được theo phiên bản đó. Không có migration, không đổi biến môi trường.

### 5.5. API thông tin người bệnh (tùy chọn, quyết định 22)

Dịch vụ riêng `PatientInfoApi` đọc thông tin hành chính trong CSDL của bệnh viện (HIS) theo mã người bệnh hoặc CCCD. Phần mềm phiếu đồng thuận **chỉ gọi API này**, không giữ chuỗi kết nối CSDL bệnh viện. Không cài thì phần mềm vẫn chạy bình thường (nhập tay/quét CCCD).

1. **Tài khoản SQL chỉ đọc** trên CSDL bệnh viện: sửa rồi chạy `sql\04-patientinfo-reader.sql` (tên CSDL, bảng/view, mật khẩu). Chỉ cấp `SELECT` trên đúng bảng/view cần dùng.
2. **Câu truy vấn**: một câu `SELECT` trả **một dòng**, dùng tham số `@PatientCode` và/hoặc `@CitizenId` (tham số không dùng là NULL). Đặt tên cột bằng `AS`; cột nào không có thì trường đó để trống.

   | Tên sau `AS` | Điền vào ô |
   |---|---|
   | `PatientCode` | Mã người bệnh |
   | `FullName` | Họ và tên |
   | `DateOfBirth` | Ngày sinh |
   | `Gender` | Giới tính |
   | `CitizenId` | Số CCCD |
   | `CitizenIdIssueDate` | Ngày cấp (CCCD) |
   | `OldIdNumber` | Số CMND cũ |
   | `PermanentAddress` | Nơi thường trú |
   | `CurrentAddress` | Địa chỉ hiện tại (để trống nghĩa là giống nơi thường trú) |
   | `PhoneNumber` | Số điện thoại |
   | `Ethnicity` | Dân tộc |
   | `Occupation` | Nghề nghiệp |
   | `Nationality` | Quốc tịch |
   | `HealthInsuranceNumber` | Mã thẻ BHYT |

   Ngày nhận kiểu `date`/`datetime` hoặc chữ `dd/MM/yyyy`, `yyyy-MM-dd`, `yyyyMMdd`. Ví dụ (tên bảng/cột thay theo CSDL thật):

   ```sql
   SELECT TOP 1 MaBN AS PatientCode, HoTen AS FullName, NgaySinh AS DateOfBirth, GioiTinh AS Gender, SoCCCD AS CitizenId,
          NgayCapCCCD AS CitizenIdIssueDate, DienThoai AS PhoneNumber, DiaChi AS PermanentAddress, DanToc AS Ethnicity,
          SoTheBHYT AS HealthInsuranceNumber
   FROM dbo.BenhNhan
   WHERE MaBN = @PatientCode OR SoCCCD = @CitizenId
   ```

   Nếu CSDL tách địa chỉ thành nhiều cột (số nhà, phường/xã, quận/huyện, tỉnh/thành) hoặc lưu mã tra bảng danh mục, thì ghép ngay trong câu truy vấn:
   - Dùng `CONCAT_WS` (có từ SQL Server 2017); bọc từng phần bằng `NULLIF(…, N'')` để bỏ phần trống.
   - Cấp `SELECT` cho các bảng danh mục (xem cuối `04-patientinfo-reader.sql`).

   ```sql
   SELECT TOP 1 bn.MaBN AS PatientCode, …,
          CONCAT_WS(N', ', NULLIF(bn.SoNha, N''), NULLIF(x.TenXa, N''), NULLIF(h.TenHuyen, N''), NULLIF(t.TenTinh, N'')) AS PermanentAddress
   FROM dbo.BenhNhan bn
   LEFT JOIN dbo.DM_Xa x ON x.MaXa = bn.MaXa
   LEFT JOIN dbo.DM_Huyen h ON h.MaHuyen = bn.MaHuyen
   LEFT JOIN dbo.DM_Tinh t ON t.MaTinh = bn.MaTinh
   WHERE bn.MaBN = @PatientCode OR bn.SoCCCD = @CitizenId
   ```

   Chạy thử trong SSMS (khai báo `DECLARE @PatientCode nvarchar(50) = N'…', @CitizenId nvarchar(20) = NULL;`) trước khi cấu hình. Câu có dấu `;` giữa câu, hoặc không phải `SELECT`/`WITH`, bị từ chối khi khởi động.
3. **Site IIS**: Application Pool `PatientInfoApi` (No Managed Code), site `PatientInfoApi` trỏ `C:\Apps\PatientInfoApi`, binding **http `127.0.0.1` cổng 5081** nếu cùng máy với phần mềm phiếu. Nếu đặt ở máy khác (gần CSDL), dùng binding **https** với chứng chỉ nội bộ và chỉ mở tường lửa cho máy chạy phần mềm phiếu.
4. **Biến môi trường** của Application Pool `PatientInfoApi` (cách đặt như mục 5.2):

   | Biến | Giá trị |
   |---|---|
   | `ASPNETCORE_ENVIRONMENT` | `Production` |
   | `PatientInfo__ConnectionString` | `Server=tcp:SQLHIS,1433;Database=…;User Id=patientinfo_reader;Password=…;Encrypt=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly` |
   | `PatientInfo__Query` | Câu truy vấn ở bước 2 (một dòng) |
   | `PatientInfo__EncounterQuery`, `PatientInfo__DailyStatisticsQuery`, `PatientInfo__DepartmentQuery`, `PatientInfo__TreatmentOrderQuery`, `PatientInfo__ExaminationQuery` (mục 5.84) | (Tùy chọn) lượt tiếp nhận (mục 5.6), số liệu trong ngày cho báo cáo điều dưỡng (mục 5.7), danh mục khoa/phòng (mục 5.9), y lệnh điều trị cho kết quả nguy cấp (mục 5.59) |
   | `PatientInfo__ApiKeys__0` | Khóa API ngẫu nhiên ≥ 32 ký tự, tạo như `Jwt__SigningKey` ở mục 3 (bộ sinh số ngẫu nhiên an toàn, không dùng `Get-Random`) |
   | `PatientInfo__MaleValues__0`…, `PatientInfo__FemaleValues__0`… | (Tùy chọn) khi cột giới tính không theo mặc định (`Nam/M/Male/1` là Nam, `Nữ/F/Female/0/2` là Nữ). Đặt **cả hai** danh sách, danh sách đặt thay hẳn mặc định. Ví dụ CSDL lưu 0 = Nam, 1 = Nữ: `PatientInfo__MaleValues__0 = 0`, `PatientInfo__FemaleValues__0 = 1`. Cũng có thể đổi ngay trong câu truy vấn: `CASE GioiTinh WHEN 0 THEN N'Nam' WHEN 1 THEN N'Nữ' END AS Gender` |

   Đặt bằng PowerShell (Run as administrator). Hàm `Set-PoolEnv` xóa biến cũ cùng tên rồi thêm lại, nên chạy lại nhiều lần không sao:

   ```powershell
   Import-Module WebAdministration
   function Set-PoolEnv([string]$Pool, [string]$Name, [string]$Value) {
     $f = "system.applicationHost/applicationPools/add[@name='$Pool']/environmentVariables"
     try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$Name} -ErrorAction Stop } catch { }
     Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -Value @{name=$Name; value=$Value}
   }
   $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); $key = [Convert]::ToBase64String($b)
   $pw = [System.Net.NetworkCredential]::new('', (Read-Host 'Mat khau patientinfo_reader' -AsSecureString)).Password
   # Câu ở bước 2, bỏ dòng DECLARE, dán nguyên văn (giữ dấu '); không dùng chú thích --. Dòng '@ phải ở đầu dòng.
   $query = @'
   SELECT TOP 1 MaBN AS PatientCode, HoTen AS FullName, NgaySinh AS DateOfBirth, GioiTinh AS Gender, SoCCCD AS CitizenId
   FROM dbo.BenhNhan
   WHERE MaBN = @PatientCode OR SoCCCD = @CitizenId
   '@
   $query = ($query -replace '\s+', ' ').Trim()

   Set-PoolEnv PatientInfoApi 'PatientInfo__ConnectionString' "Server=tcp:SQLHIS,1433;Database=…;User Id=patientinfo_reader;Password=$pw;Encrypt=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly"
   Set-PoolEnv PatientInfoApi 'PatientInfo__Query' $query
   Set-PoolEnv PatientInfoApi 'PatientInfo__ApiKeys__0' $key
   Restart-WebAppPool PatientInfoApi
   ```

   Khi dán vào PowerShell, dòng `'@` phải sát lề trái. Nên đặt câu truy vấn bằng here-string `@' … '@` như trên. Nếu viết trong cặp `'…'` thông thường thì dấu `'` trong câu (ví dụ `N'Nam'`) làm hỏng lệnh: biến `PatientInfo__Query` không được đặt, và API dừng khi khởi động (HTTP 500.30, xem mục 11).

5. Kiểm tra (trong Windows PowerShell, `curl` là tên tắt của `Invoke-WebRequest`, không nhận `-X`/`-H`/`-d`):

   ```powershell
   (Invoke-WebRequest http://127.0.0.1:5081/health -UseBasicParsing).Content     # {"status":"Healthy"}
   Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5081/api/v1/patients/lookup -Headers @{ 'X-Api-Key' = $key } `
     -ContentType 'application/json; charset=utf-8' -Body (@{ patientCode = '<mã người bệnh có thật>' } | ConvertTo-Json)
   ```

   Kết quả là dữ liệu thật của người bệnh: chỉ xem đúng/sai, không chép ra ngoài.
   - `(404)`: không tìm thấy người bệnh.
   - `(400)`: dữ liệu gửi lên không hợp lệ. Ví dụ còn để chữ mẫu, hoặc thiếu `charset=utf-8` nên Windows PowerShell gửi sai chữ có dấu.
   - `(503)`: không truy vấn được CSDL. Mã lỗi SQL ghi trong Event Log, xem mục 11.
6. **Bật trong phần mềm phiếu**: thêm biến môi trường cho Application Pool `ConsentApi` rồi khởi động lại:
   `PatientSource__Provider = Api`, `PatientSource__BaseUrl = http://127.0.0.1:5081/` (dùng IP như mục 5.3: `localhost` có thể thành IPv6 `::1` mà site chỉ nhận `127.0.0.1`, IIS trả 400 *Invalid Hostname*; nếu API ở máy khác thì dùng `https://…/`, ngoài máy này bắt buộc https), `PatientSource__ApiKey = <khóa ở bước 4>`. Đăng nhập lại: màn hình lập phiếu có ô **Lấy thông tin**. Nếu báo "Chưa kết nối được hệ thống thông tin người bệnh", xem nhật ký của `ConsentApi`: dòng *API thông tin người bệnh trả mã 401* là sai khóa, *Không gọi được…* là sai địa chỉ hoặc site `PatientInfoApi` chưa chạy.

### 5.6. Gắn phiếu với lượt tiếp nhận (tùy chọn, quyết định 25)

Khi quản trị bật (bước 5), người ký hoàn tất phiếu (tiếp nhận, bác sĩ…) **bắt buộc chọn lượt tiếp nhận** của người bệnh trên HIS; số tiếp nhận, thời gian, nơi tiếp nhận và người tiếp nhận được in ở **chân mỗi trang PDF** để đối soát. Cần API thông tin người bệnh (mục 5.5) đang chạy. Bản phát hành có tính năng này kèm migration `AddConsentFormEncounter` (thêm 4 cột, 1 chỉ mục vào bảng phiếu): chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`.

Từ quyết định 126, theo mã y tế và số CCCD không thấy lượt nào thì phần mềm **gợi ý** các lượt của người trùng **họ tên và năm sinh** để nhân viên đối chiếu rồi chọn. Phần này tùy chọn: cần câu truy vấn có thêm điều kiện họ tên (bước 2, 3) và `PatientInfoApi` bản từ gói có quyết định 126 (`cap-nhat-moi-truong.ps1` cập nhật luôn khi cài gói, mục 5.10; cài tay thì như mục 5.4 bước 5). Chưa sửa câu truy vấn thì không có gợi ý, mọi thứ khác như trước.

Từ quyết định 127, hồ sơ người bệnh **chưa có mã y tế** được điền **mã người bệnh trên HIS** của lượt đã gắn: lúc ký hoàn tất (khi lượt vừa chọn là lượt duy nhất đã gắn với hồ sơ), và ở trang **Xuất PDF** cho phiếu đã gắn lượt từ trước (tra lại mọi lượt đã gắn với hồ sơ, chỉ điền khi mọi lượt cùng một mã), để đặt được tên file theo quy tắc mặc định `{SoTiepNhan}-{MaNguoiBenh}`. Cần `PatientInfoApi` bản từ gói có quyết định 127 (trả `patientCode` cho mọi cách tra; `cap-nhat-moi-truong.ps1` cập nhật luôn khi cài gói, mục 5.10) và câu truy vấn có cột `PatientCode` (câu ví dụ ở bước 2, câu theo quyết định 126 đã có). Không cần migration. Chưa có thì phiếu vẫn báo thiếu mã y tế như trước, nhân viên nhập mã trong hồ sơ.

1. **Quyền đọc**: cấp thêm `SELECT` cho `patientinfo_reader` trên bảng/view tiếp nhận và các bảng câu truy vấn nối thêm (phòng khám, nhân viên): xem phần *lượt tiếp nhận* cuối `deploy\sql\04-patientinfo-reader.sql`.
2. **Câu truy vấn lượt tiếp nhận**: một câu `SELECT` trả **các lượt** của một người bệnh trong khoảng thời gian. Tham số: `@PatientCode` và/hoặc `@CitizenId` (như mục 5.5), `@From` (đầu ngày bắt đầu) và `@To` (đầu ngày **sau** ngày kết thúc). Lọc thời gian bằng `>= @From AND < @To`. Tùy chọn (quyết định 126): `@FullName` (họ tên, `nvarchar(100)`) và `@BirthYear` (năm sinh, `int`) để tra theo họ tên kèm năm sinh. Mỗi lần API chỉ đặt một cách tra, các tham số còn lại là `NULL`.

   | Tên sau `AS` | Ý nghĩa |
   |---|---|
   | `EncounterNo` | Số tiếp nhận (bắt buộc, tối đa 50 ký tự; dòng thiếu thì bỏ qua) |
   | `ReceivedAt` | Thời gian tiếp nhận, giờ bệnh viện (bắt buộc). Nhận `datetime` hoặc chữ `dd/MM/yyyy HH:mm[:ss]`, `yyyy-MM-dd HH:mm[:ss]`, `yyyyMMddHHmmss` |
   | `Place` | Nơi tiếp nhận (phòng khám, quầy, khoa) |
   | `ReceivedBy` | Người tiếp nhận: nhân viên đã tiếp nhận lượt đó trên HIS |
   | `PatientCode` | Mã người bệnh trên HIS: hiện trong bảng gợi ý theo họ tên để nhân viên đối chiếu; từ quyết định 127 còn dùng để điền mã y tế cho hồ sơ chưa có mã (nên có) |
   | `FullName` | (Bắt buộc khi tra theo họ tên) Họ tên người bệnh trên HIS |
   | `BirthYear` hoặc `DateOfBirth` | (Bắt buộc khi tra theo họ tên) Năm sinh (số), hoặc ngày sinh (`date`/`datetime`, chữ `dd/MM/yyyy`, `yyyy-MM-dd`, `yyyyMMdd`) để lấy năm |

   Ví dụ (tên bảng/cột thay theo CSDL thật; HIS lưu riêng năm sinh thì dùng cột đó thay cho `YEAR(bn.NgaySinh)`):

   ```sql
   SELECT TOP 200 tn.SoTiepNhan AS EncounterNo, tn.ThoiGianTiepNhan AS ReceivedAt, pk.TenPhong AS Place, nv.HoTen AS ReceivedBy,
          bn.MaBN AS PatientCode, bn.HoTen AS FullName, YEAR(bn.NgaySinh) AS BirthYear
   FROM dbo.TiepNhan tn
   JOIN dbo.BenhNhan bn ON bn.MaBN = tn.MaBN
   LEFT JOIN dbo.DM_PhongKham pk ON pk.MaPhong = tn.MaPhong
   LEFT JOIN dbo.NhanVien nv ON nv.MaNV = tn.MaNVTiepNhan
   WHERE (bn.MaBN = @PatientCode OR bn.SoCCCD = @CitizenId
          OR (bn.HoTen COLLATE Latin1_General_CI_AI = @FullName AND YEAR(bn.NgaySinh) = @BirthYear))
     AND tn.ThoiGianTiepNhan >= @From AND tn.ThoiGianTiepNhan < @To
   ORDER BY tn.ThoiGianTiepNhan DESC
   ```

   Chạy thử trong SSMS với `DECLARE @PatientCode nvarchar(50) = N'…', @CitizenId nvarchar(20) = NULL, @FullName nvarchar(100) = NULL, @BirthYear int = NULL, @From datetime2 = '2026-11-15', @To datetime2 = '2026-11-16';`, rồi thử lại với `@PatientCode = NULL, @FullName = N'<họ tên>', @BirthYear = <năm sinh>`. Câu thiếu `@From`, `@To` hoặc cả hai tham số người bệnh, dùng `@FullName` mà không dùng `@BirthYear`, có `;` giữa câu, hoặc không phải `SELECT`/`WITH` thì API dừng khi khởi động (HTTP 500.30). API trả tối đa 200 lượt, mới nhất trước.

   Về điều kiện họ tên: `COLLATE Latin1_General_CI_AI` để so không phân biệt hoa thường và dấu, HIS lưu tên không dấu vẫn khớp (collation `Vietnamese_CI_AI` không coi `đ` là `d`; collation có `_AS` phân biệt dấu). API lọc lại chặt hơn: bỏ khoảng trắng thừa, không phân biệt hoa thường; chỉ bỏ qua dấu khi một trong hai tên viết không dấu (`Nguyen Van Dung` khớp `Nguyễn Văn Dũng`, nhưng `Nguyễn Văn Dung` và `Nguyễn Văn Dũng` là hai tên khác nhau); năm sinh phải đúng. Dòng không có họ tên hoặc năm sinh thì không gợi ý. Không muốn gợi ý theo họ tên thì bỏ ba cột cuối và điều kiện `OR (…)`: API trả `501` khi được hỏi theo họ tên, phần mềm không gợi ý. Điều kiện có `COLLATE` không dùng được chỉ mục trên cột họ tên nên có thể chậm khi bảng tiếp nhận lớn: chạy thử với khoảng 30 ngày; `ConsentApi` chờ mỗi lần gọi tối đa `His__TimeoutSeconds` giây (mặc định 5).
3. **Đặt biến** cho Application Pool `PatientInfoApi` (PowerShell Run as administrator; định nghĩa lại hàm `Set-PoolEnv` ở mục 5.5 bước 4 nếu mở cửa sổ mới):

   ```powershell
   $encounterQuery = @'
   SELECT TOP 200 tn.SoTiepNhan AS EncounterNo, tn.ThoiGianTiepNhan AS ReceivedAt, pk.TenPhong AS Place, nv.HoTen AS ReceivedBy,
          bn.MaBN AS PatientCode, bn.HoTen AS FullName, YEAR(bn.NgaySinh) AS BirthYear
   FROM dbo.TiepNhan tn
   JOIN dbo.BenhNhan bn ON bn.MaBN = tn.MaBN
   LEFT JOIN dbo.DM_PhongKham pk ON pk.MaPhong = tn.MaPhong
   LEFT JOIN dbo.NhanVien nv ON nv.MaNV = tn.MaNVTiepNhan
   WHERE (bn.MaBN = @PatientCode OR bn.SoCCCD = @CitizenId
          OR (bn.HoTen COLLATE Latin1_General_CI_AI = @FullName AND YEAR(bn.NgaySinh) = @BirthYear))
     AND tn.ThoiGianTiepNhan >= @From AND tn.ThoiGianTiepNhan < @To
   ORDER BY tn.ThoiGianTiepNhan DESC
   '@
   $encounterQuery = ($encounterQuery -replace '\s+', ' ').Trim()
   Set-PoolEnv PatientInfoApi 'PatientInfo__EncounterQuery' $encounterQuery
   Restart-WebAppPool PatientInfoApi
   ```

4. **Kiểm tra** (chỉ in số lượt và tên cột có giá trị, không in dữ liệu):

   ```powershell
   $key = (Get-WebConfiguration -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "system.applicationHost/applicationPools/add[@name='PatientInfoApi']/environmentVariables/add[@name='PatientInfo__ApiKeys__0']").value
   $today = (Get-Date).ToString('yyyy-MM-dd')
   $r = Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5081/api/v1/encounters/search -Headers @{ 'X-Api-Key' = $key } `
     -ContentType 'application/json; charset=utf-8' -Body (@{ patientCode = '<mã người bệnh có lượt hôm nay>'; from = $today; to = $today } | ConvertTo-Json)
   $r.items.Count
   $r.items | Select-Object -First 1 | ForEach-Object { $_.PSObject.Properties | ForEach-Object { '{0}: {1}' -f $_.Name, ($null -ne $_.Value) } }
   ```

   `(404)`: `PatientInfoApi` còn bản cũ, chưa có chức năng tra lượt tiếp nhận (thay thư mục như mục 5.4 bước 5). `(501)`: chưa đặt `PatientInfo__EncounterQuery`. `(400)`, `(503)`: như mục 5.5 bước 5. Số lượt bằng 0 dù người bệnh có lượt hôm nay: kiểm tra điều kiện ngày và cột thời gian trong câu truy vấn.

   Thử thêm theo CCCD (BTH-DOP tra theo CCCD khi hồ sơ chưa có mã y tế hoặc tra theo mã không thấy lượt, quyết định 125): trong lệnh trên thay `patientCode = '…'` bằng `citizenId = '<số CCCD 12 chữ số của người bệnh đó>'` rồi chạy lại. Số lượt phải bằng hoặc nhiều hơn khi tra theo mã (nhiều hơn khi HIS có nhiều mã y tế cùng một CCCD). Bằng 0 thì kiểm tra cột CCCD trong điều kiện `@CitizenId` của câu truy vấn. Từ quyết định 127, dòng in (tra theo mã cũng như theo CCCD) phải có `patientCode: True`: `False` (hoặc không có dòng này) thì câu truy vấn chưa có cột `PatientCode`, hoặc `PatientInfoApi` còn bản trước quyết định 127.

   Thử theo họ tên (khi câu truy vấn có `@FullName`, quyết định 126): thay `patientCode = '…'` bằng `fullName = '<họ tên người bệnh đó, gõ không dấu cũng được>'; birthYear = <năm sinh>` rồi chạy lại. Số lượt phải từ 1 trở lên, dòng in phải có `patientCode: True`, `fullName: True`, `birthYear: True`. Số lượt bằng 0: kiểm tra điều kiện họ tên, năm sinh và cột `FullName`, `BirthYear` của câu truy vấn. `(501)`: câu truy vấn chưa có `@FullName` (không có gợi ý theo họ tên). `(400)` khi tra theo họ tên: `PatientInfoApi` còn bản trước quyết định 126 (cài gói mới như mục 5.10, hoặc thay thư mục như mục 5.4 bước 5), hoặc năm sinh ngoài 1900–2100.
5. **Bật**: quản trị vào *Quản trị → Cấu hình hệ thống*, thẻ **Gắn phiếu với lượt tiếp nhận (HIS)**, bật công tắc *Bắt buộc chọn lượt tiếp nhận khi ký hoàn tất phiếu*. Có hiệu lực ngay, không cần khởi động lại; mỗi lần bật/tắt được ghi nhật ký hệ thống. Công tắc chỉ bật được khi `ConsentApi` đã cấu hình API thông tin người bệnh (mục 5.5 bước 6). Từ đó hộp **Ký xác nhận và hoàn tất** và **Xác nhận cả bộ** có bảng lượt tiếp nhận.
   - BTH-DOP tra lượt tiếp nhận theo **mã y tế** trong hồ sơ người bệnh; hồ sơ chưa có mã y tế, hoặc tra theo mã không thấy lượt nào trong khoảng ngày, thì gọi API thêm một lần theo **số CCCD** (quyết định 125; mỗi lần một tham số, `@PatientCode` hoặc `@CitizenId`). Người bệnh được HIS cấp mã y tế mới mà hồ sơ còn giữ mã cũ vẫn thấy lượt. Không phải sửa câu truy vấn (bước 2 đã dùng cả hai tham số). Mỗi lần gọi chờ tối đa `His__TimeoutSeconds` giây (mặc định 5) của `ConsentApi`. Lần tra theo mã lỗi thì báo không lấy được như trước, không tra theo CCCD. Hồ sơ cần có ít nhất một trong hai.
   - Theo mã và CCCD không thấy lượt nào (hoặc hồ sơ không có cả hai), BTH-DOP gọi thêm một lần theo **họ tên và năm sinh** trong hồ sơ (quyết định 126, khi câu truy vấn có `@FullName`). Lượt tìm được hiện là **gợi ý**: hộp ký có cảnh báo vàng và cột *Người bệnh trên HIS* (họ tên, mã người bệnh, năm sinh trên HIS) để nhân viên đối chiếu trước khi chọn; không lượt nào được chọn sẵn. Lúc lưu, máy chủ tra lại theo cùng thứ tự. Ký hoàn tất bằng lượt gợi ý thì nhật ký `ConsentForms.Completed` ghi thêm `"encounterSuggestedByName":true`. Câu truy vấn chưa có `@FullName`, hoặc `PatientInfoApi` bản cũ, thì không có gợi ý (bảng trống như trước; nhật ký `ConsentApi` ghi một dòng thông tin); tra theo họ tên lỗi thì báo không lấy được như khi tra theo mã lỗi. Họ tên trong hồ sơ dài hơn 100 ký tự thì không tra theo họ tên.
   - **HIS hoặc API thông tin người bệnh lỗi:** nhân viên chưa hoàn tất được phiếu (phiếu vẫn chờ xác nhận, giữ chữ ký người bệnh). Quản trị **tắt công tắc** để nhân viên hoàn tất tiếp: trong hộp ký bấm *Thử lại* là ký được, không cần tải lại trang. Phiếu hoàn tất lúc tắt không gắn lượt tiếp nhận. HIS ổn định thì bật lại.

### 5.7. Báo cáo điều dưỡng hằng ngày (quyết định 31)

Khoa lập "Báo cáo công tác điều dưỡng" mỗi ngày, Phòng Điều dưỡng tổng hợp (menu **Báo cáo điều dưỡng**). Bản phát hành có tính năng này kèm migration `AddNursingReports` (3 bảng mới; thêm quyền `nursingreports.submit` cho vai trò **Điều dưỡng** có sẵn): chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`. Khi khởi động, phần mềm tự tạo vai trò mới **Phòng Điều dưỡng**. Bản có quyết định 35 (khoa tự nhập số liệu HIS khi HIS lỗi) kèm thêm migration `AddNursingDepartmentStatistics` (1 bảng mới), chạy cùng cách.

Từ quyết định 38, mục VI của báo cáo khoa nhập riêng **số ca nhập khoa từ PK** và **số ca nhập khoa do CK** ngày hôm trước, và bảng tổng hợp mục A có hai cột **Nhập khoa từ PK**, **Nhập khoa do CK** thay cột "Số ca nhập viện ngày hôm trước" (màn hình, PDF, Excel). Không có migration. Từ quyết định 194, bảng tổng hợp gộp hai cột này thành một cột **Nhập mới**; báo cáo khoa vẫn nhập riêng hai dòng. Báo cáo cũ chỉ có số tổng thì cột **Nhập mới** lấy số tổng đó.

Từ quyết định 44, mục VI của báo cáo khoa có thêm **Số NB người nước ngoài** và **Số ca chuyển khoa ngày hôm trước**. Bảng tổng hợp mục A có thêm cột **Người nước ngoài**, **Chuyển khoa** và cột cuối **Người báo cáo**; cột khoa phòng ghi **mã khoa** (mã khoa/phòng lấy từ HIS, mục 5.9); dưới mỗi mục B–F có dòng người báo cáo; cuối PDF và Excel có chỗ **Phòng Điều dưỡng** ký. Không có migration. Báo cáo đã gửi trước khi cài gói chưa có hai dòng mới: hai cột mới của khoa đó để trống (không ghi 0); cần đủ số thì Phòng Điều dưỡng **Trả lại khoa** để khoa nhập thêm rồi gửi lại.

Từ quyết định 45, Phòng Điều dưỡng xếp **thứ tự** các khoa ở mục A và đặt **tên viết tắt** in thay mã khoa trên bảng tổng hợp (hộp **Khoa báo cáo và số giường**). Bản này kèm migration `AddNursingDepartmentOrderAndShortName` (thêm cột `SortOrder` vào bảng `NursingReportDepartments`, cột `ShortName` vào bảng `Departments`; không đổi dữ liệu cũ): chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`. Sau khi cài, bảng tổng hợp vẫn xếp theo mã khoa và in mã khoa như trước cho tới khi Phòng Điều dưỡng đặt thứ tự, tên viết tắt rồi bấm **Lưu**. Lấy lại danh mục khoa/phòng từ HIS (mục 5.9) không xóa tên viết tắt.

Từ quyết định 46, mục VI của báo cáo khoa có thêm **Số NB ngày hôm trước** (điền sẵn bằng Số NB hiện tại của báo cáo đã gửi gần nhất; trước quyết định 69 chỉ khi báo cáo đúng ngày hôm trước đã gửi) và **Số NB hiện tại** do phần mềm tính: Số NB ngày hôm trước + nhập khoa từ PK + nhập khoa do CK − xuất viện − chuyển khoa. Bảng tổng hợp mục A có thêm cột **Số NB ngày hôm trước**. Không có migration. Báo cáo lưu trước khi cài gói giữ Số NB hiện tại khoa đã nhập, cột mới để trống. Ngày đầu sau khi cài, báo cáo mới của khoa được điền sẵn Số NB ngày hôm trước từ báo cáo đã gửi hôm trước (số khoa đã nhập tay); khoa kiểm tra lại trước khi gửi. Từ quyết định 188, Số NB hiện tại cộng thêm **Nhận mới**; báo cáo đã gửi giữ số cũ.

Từ quyết định 47, Phòng Điều dưỡng có thêm trang **Dashboard** (menu **Điều dưỡng**): xem số liệu 7, 30 hoặc 90 ngày từ báo cáo các khoa đã gửi. Trang chỉ đọc, dùng quyền `nursingreports.read` có sẵn của vai trò Phòng Điều dưỡng. Không có migration, không cần cấu hình thêm.

Từ quyết định 48, người lập báo cáo của khoa **ủy quyền** cho người khác làm báo cáo của khoa và/hoặc nhập số liệu HIS khi vắng (menu **Điều dưỡng → Ủy quyền báo cáo**). Bản này kèm migration `AddNursingReportDelegations` (bảng mới `NursingReportDelegations`; thêm cột `SubmittedDelegationId` vào bảng `NursingDailyReports`, cột `DelegationId` vào bảng `NursingDepartmentStatistics`; chỉ thêm, không đổi dữ liệu cũ): chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`. Không thêm quyền mới: người được ủy quyền phải có vai trò được quyền `nursingreports.submit` (vai trò **Điều dưỡng** có sẵn) và thuộc một khoa. Phòng Điều dưỡng xem mọi ủy quyền bằng quyền `nursingreports.read` có sẵn; hủy ủy quyền của người khác cần `nursingreports.manage`.

Từ quyết định 54, mục VI của báo cáo khoa có thêm **Số NB bao phòng** (ngay sau Số NB người nước ngoài) và bảng tổng hợp mục A có thêm cột **Bao phòng** (ngay sau cột Người nước ngoài; màn hình, PDF, Excel; từ quyết định 194 còn 15 cột số). Không có migration. Báo cáo đã gửi trước khi cài gói chưa có dòng mới: cột Bao phòng của khoa đó để trống (không ghi 0); cần đủ số thì Phòng Điều dưỡng **Trả lại khoa** để khoa nhập thêm rồi gửi lại.

Từ quyết định 55, ở bảng **Theo khoa** của **Dashboard**, bấm tên viết tắt của khoa để mở báo cáo của khoa ngày cuối kỳ như ở bảng tổng hợp: xem, **In PDF**, **Trả lại khoa**. Nút **Trả lại khoa** chỉ có với tài khoản có quyền `nursingreports.manage` (vai trò Phòng Điều dưỡng); tài khoản chỉ có quyền `nursingreports.read` (ví dụ vai trò Ban giám đốc) xem và in được. Không có migration, không đổi API, không cần cấu hình thêm.

Từ quyết định 56, mục F của PDF và Excel bảng tổng hợp in đủ phần nhập thêm dài của khoa (tối đa 20.000 ký tự): phần dài được chia thành nhiều dòng, các dòng sau ghi "mã khoa (tiếp)". Trước đó một khoa ghi quá khoảng 5.000 ký tự thì PDF, Excel chỉ in được phần đầu (dữ liệu vẫn lưu đủ). Không có migration.

Từ quyết định 58, bảng tổng hợp hằng ngày nằm trong **Dashboard** điều dưỡng (thẻ **Bảng tổng hợp**, mở sẵn; thẻ **Biểu đồ** là phần dashboard cũ). Menu không còn mục **Tổng hợp hằng ngày**; đường dẫn cũ `/dieu-duong/tong-hop` (đã lưu trên trình duyệt) tự chuyển sang `/dieu-duong/dashboard`. Một ô **Ngày báo cáo** cho cả trang (ô chỉ số, bảng tổng hợp, In PDF, Xuất Excel, biểu đồ). Chỉ đổi giao diện: không có migration, không đổi API, không đổi quyền (vẫn `nursingreports.read`, các nút quản lý vẫn cần `nursingreports.manage`).

1. **Tài khoản Phòng Điều dưỡng:** quản trị vào *Quản trị → Người dùng*, gán vai trò **Phòng Điều dưỡng** cho nhân viên Phòng Điều dưỡng (nên đặt khoa là Phòng Điều dưỡng). Vai trò này xem mọi khoa và bảng tổng hợp, trả lại báo cáo cho khoa sửa (nút **Trả lại khoa**), cài khoa báo cáo, số giường, khoa nhập số liệu HIS và bấm lấy số liệu HIS. Phòng Điều dưỡng không nhập số liệu thay khoa. Ban giám đốc chỉ cần xem: tạo vai trò riêng (ví dụ *Ban giám đốc*) ở *Quản trị → Vai trò và quyền → Thêm vai trò*, chỉ đánh dấu quyền *Xem báo cáo điều dưỡng mọi khoa và bảng tổng hợp* (và các quyền xem khác nếu cần), rồi gán cho tài khoản ban giám đốc (quyết định 40).
2. **Điều dưỡng các khoa:** vai trò **Điều dưỡng** đã có quyền *Lập và gửi báo cáo điều dưỡng của khoa*. Người lập báo cáo phải được đặt **đúng khoa** ở hồ sơ người dùng (báo cáo lập cho khoa chính của người dùng; điều dưỡng làm ở nhiều khoa thì thêm các khoa đó ở ô *Khoa/phòng khác* và chọn khoa ở đầu trang báo cáo, mục 5.8). Vai trò khác cần lập (ví dụ trưởng khoa) thì thêm quyền này ở *Vai trò và quyền*.
3. **Khoa báo cáo và số giường:** Phòng Điều dưỡng vào *Báo cáo điều dưỡng → Dashboard*, thẻ **Bảng tổng hợp**, bấm **Khoa báo cáo và số giường**, chọn các khoa phải gửi báo cáo và nhập số giường thực kê (không tính băng ca). Khoa chưa được chọn thì chưa lập được báo cáo.
4. **Khoa nhập số liệu HIS khi HIS lỗi:** trong hộp **Khoa báo cáo và số giường**, phần *Khoa nhập số liệu HIS khi HIS lỗi*, Phòng Điều dưỡng chọn khoa nhập từng chỉ số mục B, D (ví dụ TSNB đến khám: Khoa Khám bệnh; siêu âm, X-quang, CT, MRI: Khoa Chẩn đoán hình ảnh; siêu âm tim, điện tâm đồ: Khoa Thăm dò chức năng). Mỗi khoa phải báo cáo tự nhập "NB PK chờ nhập viện" của khoa mình. Mỗi khoa được giao cần **ít nhất một tài khoản đúng khoa có quyền** *Lập và gửi báo cáo điều dưỡng của khoa* (ví dụ vai trò **Điều dưỡng**); khoa được giao không cần nằm trong danh sách khoa báo cáo. Khoa nhập ở trang **Báo cáo của khoa** (hướng dẫn sử dụng mục 9.5).
5. **Số liệu HIS (tùy chọn):** mục B (TSNB đến khám), mục D (số liệu CĐHA) và cột "NB PK chờ nhập viện" lấy từ HIS qua API thông tin người bệnh (mục 5.5). Chưa làm bước này, hoặc HIS lỗi, thì các khoa nhập tay như bước 4; bảng tổng hợp dùng số HIS trước, ô HIS không có số mới dùng số khoa nhập.
   - **Quyền đọc:** cấp `SELECT` cho `patientinfo_reader` trên các bảng câu truy vấn dùng (xem phần *báo cáo điều dưỡng* cuối `deploy\sql\04-patientinfo-reader.sql`).
   - **Câu truy vấn:** một câu `SELECT` (thường nhiều câu nối bằng `UNION ALL`), mỗi dòng một số liệu, tham số `@From` (đầu ngày) và `@To` (đầu ngày hôm sau), lọc thời gian bằng `>= @From AND < @To`.

     | Tên sau `AS` | Ý nghĩa |
     |---|---|
     | `Indicator` | Mã chỉ số: `outpatientVisits` (tổng số người bệnh đến khám), `ultrasound` (siêu âm tổng quát), `echocardiography` (siêu âm tim), `ecg` (điện tâm đồ), `xray` (X-quang), `ct` (CT Scan), `mri` (MRI), `waitingAdmission` (người bệnh phòng khám chờ nhập viện, theo khoa) |
     | `DepartmentCode` | Mã khoa **trong phần mềm phiếu** (*Quản trị → Khoa/phòng*); chỉ cần với `waitingAdmission`. Mã khác thì dùng `CASE` để đổi |
     | `Value` | Số nguyên ≥ 0 |

     Ví dụ (tên bảng/cột thay theo CSDL thật):

     ```sql
     SELECT 'outpatientVisits' AS Indicator, NULL AS DepartmentCode, COUNT(*) AS Value
     FROM dbo.TiepNhan WHERE ThoiGianTiepNhan >= @From AND ThoiGianTiepNhan < @To
     UNION ALL
     SELECT 'waitingAdmission', MaKhoa, COUNT(*)
     FROM dbo.ChoNhapVien WHERE ThoiGianChiDinh >= @From AND ThoiGianChiDinh < @To GROUP BY MaKhoa
     UNION ALL
     SELECT CASE LoaiCLS WHEN N'SA' THEN 'ultrasound' WHEN N'SAT' THEN 'echocardiography' WHEN N'ECG' THEN 'ecg'
                         WHEN N'XQ' THEN 'xray' WHEN N'CT' THEN 'ct' WHEN N'MRI' THEN 'mri' END, NULL, COUNT(*)
     FROM dbo.ChiDinhCLS WHERE ThoiGianThucHien >= @From AND ThoiGianThucHien < @To
       AND LoaiCLS IN (N'SA', N'SAT', N'ECG', N'XQ', N'CT', N'MRI')
     GROUP BY LoaiCLS
     ```

     Chạy thử trong SSMS với `DECLARE @From datetime2 = '2026-11-16', @To datetime2 = '2026-11-17';`. Câu thiếu `@From` hoặc `@To`, có `;` giữa câu, hoặc không phải `SELECT`/`WITH` thì API dừng khi khởi động (HTTP 500.30).
   - **Đặt biến** cho Application Pool `PatientInfoApi` (như mục 5.6 bước 3):

     ```powershell
     $dailyQuery = @'
     <dán câu truy vấn đã chạy thử>
     '@
     $dailyQuery = ($dailyQuery -replace '\s+', ' ').Trim()
     Set-PoolEnv PatientInfoApi 'PatientInfo__DailyStatisticsQuery' $dailyQuery
     Restart-WebAppPool PatientInfoApi
     ```

   - **Kiểm tra** (chỉ in số đếm):

     ```powershell
     $key = (Get-WebConfiguration -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "system.applicationHost/applicationPools/add[@name='PatientInfoApi']/environmentVariables/add[@name='PatientInfo__ApiKeys__0']").value
     $r = Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5081/api/v1/daily-statistics -Headers @{ 'X-Api-Key' = $key } `
       -ContentType 'application/json; charset=utf-8' -Body (@{ date = (Get-Date).ToString('yyyy-MM-dd') } | ConvertTo-Json)
     $r.items | Format-Table indicator, departmentCode, value
     ```

     `(404)`: `PatientInfoApi` còn bản cũ (thay thư mục như mục 5.4 bước 5). `(501)`: chưa đặt `PatientInfo__DailyStatisticsQuery`. `(503)`: câu truy vấn lỗi hoặc thiếu quyền đọc.
   - Trên bảng tổng hợp, bấm **Lấy số liệu HIS**: số liệu được lưu lại theo ngày (số "chờ nhập viện" là số tại lúc lấy). Mã khoa HIS trả về mà không khớp khoa nào được báo lên màn hình để sửa câu truy vấn.

### 5.8. Dữ liệu theo khoa, tài khoản nhiều khoa (quyết định 41)

Tài khoản khoa nào thấy dữ liệu khoa đó: phiếu, tổng quan, báo cáo thống kê, xuất dữ liệu, báo cáo điều dưỡng (cùng phiếu do mình lập, quyết định 19). **Người bệnh** cũng chia theo khoa: danh sách người bệnh chỉ có người bệnh có phiếu ở khoa mình, phiếu mình lập hoặc hồ sơ mình tạo; tìm **đúng mã người bệnh hoặc đủ 12 số CCCD** thì vẫn ra mọi người bệnh. Bản có tính năng này kèm hai migration: `AddUserDepartments` (1 bảng mới) và `AddPatientCreatedBy` (1 cột mới ở bảng người bệnh); không đổi dữ liệu cũ. Chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`. Khoa hiện có của mỗi tài khoản trở thành **khoa chính**, không phải nhập lại. Hồ sơ người bệnh tạo trước khi cài gói không có người tạo: nhân viên thấy qua phiếu của khoa mình.

1. **Khoa chính:** *Quản trị → Người dùng → Sửa*, ô **Khoa/phòng chính**: khoa mặc định khi lập phiếu, lập báo cáo điều dưỡng. Tài khoản kiosk chỉ có khoa chính (phiếu làm trên kiosk thuộc khoa này).
2. **Khoa khác:** nhân viên làm ở nhiều khoa (ví dụ điều dưỡng luân phiên, bác sĩ khám ở hai khoa), chọn thêm ở ô **Khoa/phòng khác** (tối đa 20). Tài khoản thấy dữ liệu của khoa chính và các khoa này; ở Báo cáo, Xuất dữ liệu và Báo cáo điều dưỡng chọn được từng khoa.
3. **Xem toàn viện:** người cần xem mọi khoa (phòng Kế hoạch tổng hợp, ban giám đốc, kiểm tra) không cần chọn hết các khoa: gán vai trò có quyền *Xem dữ liệu toàn viện* (vai trò **Báo cáo / Xuất dữ liệu**, **Kiểm tra**, **Quản lý mẫu phiếu** có sẵn quyền này, hoặc thêm quyền cho vai trò tự tạo ở *Vai trò và quyền*).
4. Đổi khoa của tài khoản có hiệu lực khi phiên tự làm mới (tối đa 15 phút) hoặc khi người dùng đăng nhập lại. Khoa đang được gán cho tài khoản nào (khoa chính hay khoa khác) thì không xóa được, chỉ chuyển sang ngừng sử dụng.

### 5.9. Danh mục khoa/phòng lấy từ HIS (quyết định 42)

Khi phần mềm phiếu đã kết nối API thông tin người bệnh (mục 5.5, 5.50: `PatientSource__Provider` là `Api` hoặc `Database`), danh mục khoa/phòng **lấy từ HIS**: trang *Quản trị → Khoa/phòng* không còn nút thêm, sửa, xóa, thay bằng nút **Lấy danh mục từ HIS**. Chưa kết nối API thì danh mục vẫn thêm, sửa, xóa trong phần mềm như trước. Không có migration.

1. **Câu truy vấn** (phòng CNTT viết, chạy thử trong SSMS trước): một câu `SELECT` (hoặc `WITH … SELECT`), không tham số, trả về cột `Code` (mã khoa trên HIS, tối đa 20 ký tự) và `Name` (tên khoa/phòng). Chỉ lấy khoa/phòng **đang hoạt động** mà phần mềm phiếu cần (khoa lâm sàng, phòng khám, phòng chức năng có nhân viên dùng phần mềm, cả Phòng Điều dưỡng, Phòng Kế hoạch tổng hợp nếu có tài khoản thuộc phòng đó): khoa/phòng không có trong kết quả sẽ chuyển sang *ngừng sử dụng*. Ví dụ (tên bảng/cột thay theo CSDL thật):

   ```sql
   SELECT MaKhoa AS Code, TenKhoa AS Name FROM dbo.KhoaPhong WHERE HoatDong = 1
   ```

   Câu có dấu `;` giữa câu, hoặc không phải `SELECT`/`WITH`, thì API dừng khi khởi động (HTTP 500.30). Bảng danh mục của HIS thường có cả mục không phải khoa (quầy thu, xét nghiệm gửi ngoài…): lọc theo cột loại (`AND <cột loại> IN (…)`, cách nên dùng vì mục mới thêm sau này cũng tự bị loại) hoặc bỏ theo mã (`AND <cột mã> NOT IN (…)`); nếu không, các mục này hiện trong mọi ô chọn khoa. Nếu lọc sau khi đã lấy danh mục, các mục bị bỏ chuyển sang *ngừng sử dụng* chứ không mất.

   **Quyền đọc:** cấp `SELECT` cho `patientinfo_reader` trên bảng/view danh mục khoa (xem phần *danh mục khoa/phòng* cuối `deploy\sql\04-patientinfo-reader.sql`); thiếu quyền thì bước 3 báo `(503)`.
2. **Đặt biến** cho Application Pool `PatientInfoApi` (hàm `Set-PoolEnv` ở mục 5.5 bước 4):

   ```powershell
   $departmentQuery = @'
   <dán câu truy vấn đã chạy thử>
   '@
   $departmentQuery = ($departmentQuery -replace '\s+', ' ').Trim()
   Set-PoolEnv PatientInfoApi 'PatientInfo__DepartmentQuery' $departmentQuery
   Restart-WebAppPool PatientInfoApi
   ```

3. **Kiểm tra** (in mã và tên khoa, không có thông tin người bệnh):

   ```powershell
   $key = (Get-WebConfiguration -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "system.applicationHost/applicationPools/add[@name='PatientInfoApi']/environmentVariables/add[@name='PatientInfo__ApiKeys__0']").value
   $r = Invoke-RestMethod -Uri http://127.0.0.1:5081/api/v1/departments -Headers @{ 'X-Api-Key' = $key }
   $r.items.Count
   $r.items | Format-Table code, name
   ```

   `(404)`: `PatientInfoApi` còn bản cũ (thay thư mục như mục 5.4 bước 5). `(501)`: chưa đặt `PatientInfo__DepartmentQuery`. `(503)`: câu truy vấn lỗi hoặc thiếu quyền đọc. `(422)`: kết quả hơn 2.000 dòng, cần lọc lại.
4. **Lấy danh mục:** quản trị vào *Quản trị → Khoa/phòng*, bấm **Lấy danh mục từ HIS**:
   - khoa/phòng có **mã trùng** mã trên HIS: cập nhật tên theo HIS (đang ngừng sử dụng thì dùng lại);
   - khoa/phòng nhập tay trước đây có **tên trùng** tên trên HIS (không phân biệt hoa thường, khoảng trắng thừa): nhận mã HIS, giữ nguyên người dùng, phiếu, báo cáo đã gắn;
   - khoa/phòng chỉ có trên HIS: thêm mới;
   - khoa/phòng không còn trên HIS: chuyển sang *ngừng sử dụng*, không xóa. Màn hình liệt kê tên các khoa này; tài khoản thuộc khoa đó cần chuyển sang khoa mới (*Quản trị → Người dùng*). Phòng Điều dưỡng mở *Báo cáo điều dưỡng → Tổng hợp hằng ngày → Khoa báo cáo và số giường*: khoa ngừng sử dụng có nhãn **Ngừng sử dụng**, chọn khoa thay thế trên HIS (khoa báo cáo, số giường, khoa nhập số liệu HIS) rồi **Lưu**; khoa ngừng sử dụng được bỏ khỏi danh sách khi lưu. Bản trước 20/11/2026 báo "Dữ liệu không hợp lệ" ở bước này nếu còn khoa ngừng sử dụng trong danh sách: xem khoa nào ghi *Ngừng sử dụng* ở *Quản trị → Khoa/phòng*, bỏ chọn khoa đó và chọn lại khoa nhập số liệu HIS đang giao cho khoa đó rồi lưu.

   HIS lỗi, API chưa có câu truy vấn hoặc HIS trả về rỗng thì danh mục giữ nguyên. Mỗi thay đổi ghi nhật ký hệ thống. Khi HIS thêm, đổi tên hoặc ngừng dùng khoa/phòng, bấm lại nút này.
5. **Mã khoa là mã HIS:** sau khi lấy danh mục, cột `DepartmentCode` của câu truy vấn số liệu trong ngày (mục 5.7, `PatientInfo__DailyStatisticsQuery`) trả thẳng mã khoa trên HIS. Nếu câu truy vấn đó đang đổi mã HIS sang mã khoa nhập tay cũ thì bỏ phần đổi mã.


### 5.10. Môi trường UAT (kiểm thử) và Production (chạy thật) (quyết định 50)

Bệnh viện chạy **hai môi trường tách biệt** trên cùng máy chủ IIS (hoặc hai máy, xem *UAT và Prod ở hai máy khác nhau* ở cuối mục): **UAT** để kiểm thử bản mới, **Prod** để chạy thật. Mỗi bản mới đi theo một đường: **cài lên UAT → phân công kiểm thử (mục 10 hướng dẫn sử dụng, quyết định 49) → đạt thì cài đúng gói đó (cùng mã SHA256) lên Prod**. Không build lại gói cho Prod: gói đã kiểm thử trên UAT chính là gói chạy thật.

| | UAT (kiểm thử) | Prod (chạy thật) |
|---|---|---|
| Địa chỉ | `https://phieudongthuan-uat.benhvien.example` (tên ví dụ; bản ghi DNS nội bộ và **chứng chỉ riêng**) | `https://phieudongthuan.benhvien.example` |
| Thư mục | `C:\Apps\UAT\ConsentApi`, `C:\Apps\UAT\ConsentWeb` | `C:\Apps\ConsentApi`, `C:\Apps\ConsentWeb` |
| Application Pool, site | `ConsentApi-UAT` (http `127.0.0.1:5090`), `ConsentWeb-UAT` (https 443, tên miền UAT) | `ConsentApi` (http `127.0.0.1:5080`), `ConsentWeb` |
| CSDL, tài khoản SQL | `ConsentManagement_UAT`; `consent_app_uat`, `consent_migrator_uat` ([`05-uat-create-login.sql`](../deploy/sql/05-uat-create-login.sql)) | `ConsentManagement`; `consent_app`, `consent_migrator` |
| `ASPNETCORE_ENVIRONMENT` | `Staging` (chạy như Production, nhưng cho dữ liệu giả lập); đặt ở Application Pool **và** `web.config` của API, vì giá trị trong `web.config` được ưu tiên | `Production` |
| `App__EnvironmentLabel` | `UAT`: mọi trang (kể cả đăng nhập, kiosk, màn hình ký) có **dải vàng "UAT: môi trường kiểm thử"**, tab trình duyệt ghi `[UAT]` | **Không đặt** |
| Khóa `Jwt__SigningKey`, `DataProtection__*` | **Tạo mới, khác Prod** | Khóa đang dùng |
| `Storage__DocumentsPath` | `D:\ConsentDocuments-UAT` | `D:\ConsentDocuments` |
| Dữ liệu | **Chỉ dữ liệu giả lập** (`Seed__DemoData=true` tạo khoa, tài khoản demo); tài khoản riêng cho người kiểm thử | Dữ liệu thật |
| HIS | `His__Provider=None` (hoặc `Fake`: HIS giả lập sinh dữ liệu không có thật, chỉ chạy được ở UAT); không nối API thông tin người bệnh với CSDL HIS thật, trừ khi HIS có CSDL thử nghiệm | Theo mục 5.5 |

> **Không chép CSDL, thư mục PDF hay khóa của Prod sang UAT.** UAT có thể bị nhiều người thử, phiếu lập trên UAT không có giá trị. Muốn thử với dữ liệu giống thật thì nhập dữ liệu giả lập.

**Tạo môi trường UAT (làm một lần)**

1. **DNS và chứng chỉ:** trỏ `phieudongthuan-uat.benhvien.example` về IP máy chủ, cấp chứng chỉ cho tên này như mục 2a. Dùng **tên miền riêng**, không dùng cổng khác trên tên miền chạy thật: trình duyệt dùng chung cookie đăng nhập giữa các cổng của cùng tên miền.
2. **CSDL:** đổi hai mật khẩu mẫu trong `sql\05-uat-create-login.sql` (khác mật khẩu Prod) rồi chạy bằng tài khoản quản trị SQL Server.
3. **Thư mục PDF:** tạo `D:\ConsentDocuments-UAT`.
4. **Site API UAT:** làm như mục 5.2 với tên `ConsentApi-UAT`, thư mục `C:\Apps\UAT\ConsentApi` (tạo thư mục trống), binding **http `127.0.0.1` cổng 5090**. Biến môi trường của Application Pool `ConsentApi-UAT` (lệnh PowerShell ở mục 5.2 bước 3, đổi `$pool` và các giá trị):

   ```powershell
   $pool = 'ConsentApi-UAT'
   $vars = @{
     'ASPNETCORE_ENVIRONMENT'            = 'Staging'
     'App__EnvironmentLabel'             = 'UAT'
     'ConnectionStrings__Default'        = 'Server=tcp:SQL01,1433;Database=ConsentManagement_UAT;User Id=consent_app_uat;Password=…;Encrypt=True;TrustServerCertificate=True'
     'Jwt__SigningKey'                   = '…'   # tạo mới (mục 3), khác Prod
     'DataProtection__FieldEncryptionKey'= '…'   # tạo mới, khác Prod
     'DataProtection__BlindIndexKey'     = '…'   # tạo mới, khác Prod và khác khóa trên
     'Storage__DocumentsPath'            = 'D:\ConsentDocuments-UAT'
     'AllowedHosts'                      = 'phieudongthuan-uat.benhvien.example;localhost;127.0.0.1'
     'ReverseProxy__TrustAllProxies'     = 'true'
     'Seed__Enabled'                     = 'true'
     'Seed__AdminPassword'               = '…'   # xóa sau khi đăng nhập lần đầu
     'Seed__DemoData'                    = 'true'
     'Seed__DemoPassword'                = '…'   # mật khẩu chung của các tài khoản demo trên UAT
   }
   ```

   Cấp quyền *Modify* cho `IIS AppPool\ConsentApi-UAT` trên `D:\ConsentDocuments-UAT`.
5. **Site Web UAT:** làm như mục 5.3 với tên `ConsentWeb-UAT`, thư mục `C:\Apps\UAT\ConsentWeb` (tạo thư mục trống), binding https 443, hostname `phieudongthuan-uat.benhvien.example`, bật *Require Server Name Indication*, chọn chứng chỉ UAT. Phần cấu hình ARR ở mục 5.3 bước 1 làm một lần cho cả máy chủ, không làm lại.
6. **Cài gói đầu tiên** bằng script ở mục dưới (`-MoiTruong UAT`). Lần đầu, script chép `web.config` mẫu vào hai thư mục, tự đổi địa chỉ chuyển tiếp `/api` của giao diện sang cổng 5090 và ghi `ASPNETCORE_ENVIRONMENT` = `Staging` trong `web.config` của API. `web.config` mẫu trong gói ghi `Production`, và giá trị trong `web.config` **ghi đè** biến của Application Pool: nếu chép `web.config` bằng tay vào `C:\Apps\UAT\ConsentApi` thì sửa `Production` thành `Staging`, nếu không API UAT chạy như Production và không khởi động được khi bật `Seed__DemoData`. Script kiểm tra và không cài khi `web.config` của API ghi môi trường khác.
7. Mở `https://phieudongthuan-uat.benhvien.example`: phải thấy dải vàng **UAT**. Đăng nhập `admin`, đổi mật khẩu, xóa biến `Seed__AdminPassword`, tạo tài khoản cho từng người kiểm thử (*Quản trị → Người dùng*), giao vai trò như thật để thử đúng quyền.

**Ngưng sử dụng, xóa tài khoản (quyết định 51):** bản có tính năng này kèm migration `AddUserDeletion` (thêm cột `DeletedAtUtc`, `DeletedByUserId` vào bảng `Users`, chỉ thêm; tài khoản cũ không bị ảnh hưởng). Tài khoản trước đây "khóa" nay nằm ở thẻ **Ngưng sử dụng**.

**Phân công kiểm thử (quyết định 49):** trang *Quản trị → Phân công kiểm thử* dùng quyền mới `testing.manage`; vai trò **Quản trị hệ thống** tự có khi API khởi động, muốn giao cho người khác (ví dụ trưởng nhóm kiểm thử) thì thêm quyền này vào vai trò ở *Vai trò và quyền*. Bản có tính năng này kèm migration `AddTestAssignments` (bảng mới `TestAssignments`, chỉ thêm); script dưới đây tự chạy migration.

**Đưa bản mới lên: UAT trước, Prod sau**

Script [`cap-nhat-moi-truong.ps1`](../deploy/iis/cap-nhat-moi-truong.ps1) có trong gói (cùng thư mục với `cap-nhat-csdl.ps1`). Mở **Windows PowerShell bằng Run as Administrator** trên máy chủ IIS:

1. **Lấy gói và mã SHA256** như mục 5.1: tải file `goi-trien-khai-iis-<mã commit>.zip` vào `C:\Setup`, chép mã ở dòng *SHA256 digest of uploaded artifact zip is …* trong log bước *upload-artifact* của GitHub Actions. **So mã trước khi giải nén** (script nằm trong gói, nên phải chắc gói đúng rồi mới chạy), rồi giải nén để lấy script:

   ```powershell
   (Get-FileHash C:\Setup\goi-trien-khai-iis-<mã commit>.zip -Algorithm SHA256).Hash   # phải trùng mã trên GitHub Actions
   Expand-Archive C:\Setup\goi-trien-khai-iis-<mã commit>.zip C:\Setup\tam-<mã commit>
   cd C:\Setup\tam-<mã commit>
   ```

2. **Cài lên UAT:**

   ```powershell
   .\cap-nhat-moi-truong.ps1 -MoiTruong UAT -Goi C:\Setup\goi-trien-khai-iis-<mã commit>.zip -Sha256 <mã SHA256>
   ```

   Script lần lượt: kiểm tra mã SHA256 (sai thì dừng, không đổi gì); kiểm tra cấu hình hai môi trường tách biệt (UAT phải `Staging` và có `App__EnvironmentLabel`; Prod phải `Production`, không có nhãn; hai bên không dùng chung CSDL, khóa, thư mục PDF; `web.config` của API không ghi môi trường khác); in số gói đang cài và số gói của gói này (quyết định 67; gói cũ hơn bản đang chạy thì phải gõ thêm `CAI GOI CU`, mục 5.17); hỏi gõ `UAT` để xác nhận và mật khẩu `consent_migrator_uat` (không hiện, không ghi ra file); sao lưu CSDL (`COPY_ONLY`, vào thư mục sao lưu mặc định của SQL Server) và thư mục ứng dụng vào `C:\Backup\Consent\UAT\truoc-<mã>-<thời điểm>`; dừng Application Pool **API** (giao diện vẫn chạy: người dùng thấy màn hình "Hệ thống đang bảo trì" thay vì trang lỗi của IIS, quyết định 53); chạy `cap-nhat-csdl.ps1`; chép file mới (giữ `web.config`, thư mục `logs`; giao diện chỉ dừng vài giây trong lúc chép file giao diện); chạy lại API; chờ `/health/ready` báo `Healthy`; ghi một dòng vào `C:\Apps\lich-su-cai-dat.csv`. Máy đang mở phần mềm tự tải lại trang khi API chạy lại.
3. **Kiểm thử trên UAT:** người quản lý kiểm thử (vai trò Quản trị, hoặc vai trò được thêm quyền `testing.manage`) vào *Quản trị → Phân công kiểm thử*, phân công từng tính năng mới cho từng người, mỗi người một thời gian (hướng dẫn sử dụng, mục 10). Người kiểm thử làm trên UAT và gửi báo cáo (bắt buộc); trang *Tổng quan* nhắc việc chưa báo cáo.
4. **Xem kết quả:** khi mọi phân công đã có báo cáo và đạt (hoặc lỗi còn lại được chấp nhận, ghi hướng xử lý), quyết định đưa lên Prod. Bản không đạt: gửi báo cáo (xuất Excel) cho nhóm phát triển, chờ gói sửa, quay lại bước 1 với gói mới.
5. **Cài lên Prod** (ngoài giờ cao điểm; người dùng thấy màn hình "Hệ thống đang bảo trì" vài phút) **cùng file gói, cùng mã SHA256**. Muốn kiểm tra bản mới trước khi cho mọi người vào: bật **chế độ bảo trì** trước khi chạy script, kiểm tra xong bằng tài khoản quản trị rồi tắt (mục 5.12):

   ```powershell
   .\cap-nhat-moi-truong.ps1 -MoiTruong Prod -Goi C:\Setup\goi-trien-khai-iis-<mã commit>.zip -Sha256 <mã SHA256>
   ```

   Script **từ chối** gói chưa cài thành công lên UAT (theo `lich-su-cai-dat.csv`). Chỉ khi sửa lỗi khẩn cấp mà không kịp qua UAT mới thêm `-BoQuaKiemTraUAT`, ghi lý do vào biên bản, rồi cài gói đó lên UAT ngay sau.
6. **Kiểm tra Prod:** không có dải vàng; đăng nhập, mở một phiếu, một báo cáo. `lich-su-cai-dat.csv` ghi lại mọi lần cài (thời điểm, môi trường, mã SHA256, mã commit, người cài, kết quả) làm biên bản.

Script đọc máy chủ SQL và tên CSDL từ chuỗi kết nối của chính Application Pool API nên không cập nhật nhầm CSDL của môi trường kia. Thư mục, tên Application Pool, cổng của mỗi môi trường khai ở đầu script (bảng `$CauHinh`); bệnh viện đặt khác thì sửa ở đó. Gói có `PatientInfoApi` và máy chủ có thư mục `PatientInfoApi` của môi trường đó thì script cập nhật luôn.

**UAT và Prod ở hai máy khác nhau (quyết định 120)**

Khi UAT và Prod nằm trên hai máy chủ (ví dụ máy chạy thử từ trước giữ làm UAT, Prod chạy trên máy chủ ứng dụng mới ở mục 5.47), mỗi máy chỉ chạy một môi trường. Quy trình vẫn là **UAT trước, Prod sau, cùng một gói**; chỉ khác bố cục của máy UAT và cách máy Prod biết gói đã qua UAT:

| | Máy UAT | Máy Prod |
|---|---|---|
| Thư mục, Application Pool, cổng | **Như Prod**: `C:\Apps\ConsentApi`, `C:\Apps\ConsentWeb`; `ConsentApi` (http `127.0.0.1:5080`), `ConsentWeb` | Như bảng ở đầu mục |
| Tài khoản cập nhật CSDL | `consent_migrator` của SQL Server UAT | `consent_migrator` của SQL Server Prod |
| `ASPNETCORE_ENVIRONMENT`, nhãn | `Staging` (ở Application Pool **và** `web.config` của API), `App__EnvironmentLabel=UAT` | `Production`, không đặt nhãn |
| Dữ liệu, HIS | Dữ liệu giả lập; HIS thử nghiệm hoặc `Fake` (như bảng đầu mục) | Dữ liệu thật; HIS thật (mục 5.5) |
| Lệnh cài | `-MoiTruong UAT -MayRieng` | `-MoiTruong Prod -NhatKyUat <nhật ký của máy UAT>` |
| Xóa dữ liệu chạy thử (mục 5.11) | `-MoiTruong UAT -MayRieng` | `-MoiTruong Prod` |

Hai máy cùng tên thư mục, Application Pool và cổng nên lệnh vận hành (xem log, đặt biến môi trường, khởi động lại Application Pool) dùng được cho cả hai, và các script khác chạy trên máy UAT với tham số mặc định như Prod: `xem-phien-ban.ps1` không thêm `-ThuMucCai`, `cap-nhat-csdl.ps1` dùng CSDL và tài khoản `consent_migrator` mặc định, lệnh có tên Application Pool dùng tên không có `-UAT`. CSDL, khóa, thư mục PDF, tên miền, chứng chỉ và mật khẩu của hai máy vẫn riêng; không chép từ máy này sang máy kia.

**Biết mình đang ở máy nào.** Hai máy giống nhau nên trước khi gõ xác nhận, đọc dòng `Máy chủ :` script in ra; câu hỏi xác nhận cũng ghi tên máy (`Gõ UAT để cài gói lên môi trường UAT trên máy <tên máy>`). Script dừng vì máy trông như máy kia (Application Pool `ConsentApi` chạy `Production`, không có nhãn: máy Prod; chạy `Staging`, có nhãn: máy UAT) thì **không sửa gì trên máy đó**: sang đúng máy rồi chạy lại.

1. **Cài lên máy UAT:**

   ```powershell
   .\cap-nhat-moi-truong.ps1 -MoiTruong UAT -MayRieng -Goi C:\Setup\goi-trien-khai-iis-<mã commit>.zip -Sha256 <mã SHA256>
   ```

   Script kiểm tra Application Pool `ConsentApi` chạy `Staging` và có nhãn, in tên máy, hỏi gõ `UAT` và mật khẩu `consent_migrator`, sao lưu thư mục vào `C:\Backup\Consent\UAT`, ghi dòng `UAT` vào `C:\Apps\lich-su-cai-dat.csv` của máy UAT. Script dừng ở bước 3 (kiểm tra cấu hình), chưa đổi gì, khi:
   - quên `-MayRieng` trên máy UAT riêng: script nhắc thêm `-MayRieng`;
   - chạy `-MoiTruong UAT -MayRieng` trên máy Prod (`ConsentApi` chạy `Production`, không có nhãn): *có thể đây là máy Prod. Không sửa gì trên máy này*. Script cố ý không liệt kê chỗ cần sửa (sửa theo đó là biến máy Prod thành UAT); chỉ khi máy đó đúng là máy chạy thử cần chuyển thành UAT mới làm theo đoạn *Chuyển máy đang cài kiểu Prod thành máy UAT* bên dưới;
   - chạy `-MoiTruong Prod` trên máy UAT riêng: *đây là máy UAT riêng … cài Prod trên máy Prod*;
   - dùng `-MayRieng` trên máy có Application Pool `ConsentApi-UAT`: script nhắc bỏ `-MayRieng`. Máy đó (UAT chung máy với Prod, hoặc máy chỉ chạy UAT dựng theo *Tạo môi trường UAT* ở đầu mục) cài bằng `-MoiTruong UAT` như cũ; `-MayRieng` chỉ dành cho máy UAT dựng theo bố cục của Prod.
2. **Kiểm thử trên UAT** như bước 3 và 4 ở trên.
3. **Cài lên máy Prod**, cùng file gói, cùng mã SHA256:

   ```powershell
   .\cap-nhat-moi-truong.ps1 -MoiTruong Prod -NhatKyUat '\\<máy UAT>\C$\Apps\lich-su-cai-dat.csv' -Goi C:\Setup\goi-trien-khai-iis-<mã commit>.zip -Sha256 <mã SHA256>
   ```

   Nhật ký của máy Prod chưa có dòng UAT của gói, nên script đọc nhật ký của máy UAT, tìm **đúng dòng "cài UAT thành công" của gói này** và in ngày cài UAT; sau khi gõ `PROD` và mật khẩu mới chép dòng đó sang nhật ký máy Prod (ghi chú `Chep tu nhat ky may chu UAT`) rồi cài. Hủy hoặc dừng trước đó thì nhật ký máy Prod không đổi. Không đọc được file thì script dừng và in lý do của Windows (sai tên máy, không có quyền trên thư mục chia sẻ `C$` của máy UAT, không có file); nhật ký UAT không có dòng đó (chỉ có dòng lỗi, hoặc chỉ có dòng `Prod`) thì cũng dừng; cả hai trường hợp chưa đổi gì. Script chỉ đọc nhật ký UAT, không sửa. Máy Prod không mở được thư mục chia sẻ của máy UAT (tường lửa chặn chia sẻ file, tài khoản Windows không có quyền trên máy UAT): chép file `C:\Apps\lich-su-cai-dat.csv` của máy UAT sang máy Prod (ví dụ thành `C:\Setup\nhat-ky-uat.csv`) rồi truyền đường dẫn đó. Lần cài đầu tiên trên máy Prod mới, `dung-may-chu-prod.ps1 -NhatKyUat` làm việc này (mục 5.47).
4. **Khôi phục khi bản mới lỗi** làm như mục dưới; trên máy UAT, bản sao lưu nằm ở `C:\Backup\Consent\UAT\…` và chép về `C:\Apps\ConsentApi`, `C:\Apps\ConsentWeb`.

**Chuyển máy đang cài kiểu Prod thành máy UAT (làm một lần).** Máy chạy thử từ trước đến nay cài bằng `-MoiTruong Prod`, nay Prod chạy trên máy khác: giữ nguyên thư mục, Application Pool, CSDL, khóa, tên miền; chỉ đổi loại môi trường và gắn nhãn. **Chỉ làm trên máy chạy thử, không bao giờ làm trên máy Prod**: đoạn lệnh dưới dừng, không đổi gì, khi tên máy (`$env:COMPUTERNAME`) khác tên máy chạy thử ghi ở dòng thứ hai. Giá trị trong `web.config` của API ghi đè biến của Application Pool nên phải sửa cả hai nơi:

```powershell
& {
$mayChayThu = '<tên máy chạy thử>'   # tên máy: gõ $env:COMPUTERNAME trên máy chạy thử
if ($env:COMPUTERNAME -ne $mayChayThu) { throw "Đây là máy $env:COMPUTERNAME, không phải máy chạy thử $mayChayThu. Không đổi gì." }
Import-Module WebAdministration
$pool = 'ConsentApi'
$f = "system.applicationHost/applicationPools/add[@name='$pool']/environmentVariables"
foreach ($bien in @(@('ASPNETCORE_ENVIRONMENT', 'Staging'), @('App__EnvironmentLabel', 'UAT'))) {
    try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$bien[0]} -ErrorAction Stop } catch { }
    Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -Value @{name=$bien[0]; value=$bien[1]}
}
$file = 'C:\Apps\ConsentApi\web.config'
$noiDung = [System.IO.File]::ReadAllText($file)
$noiDung = [regex]::Replace($noiDung, '(<environmentVariable\s+name="ASPNETCORE_ENVIRONMENT"\s+value=")[^"]*(")', '${1}Staging${2}')
[System.IO.File]::WriteAllText($file, $noiDung, (New-Object System.Text.UTF8Encoding($false)))
Restart-WebAppPool -Name $pool
}
```

Cả đoạn nằm trong `& { … }` để dán vào cửa sổ PowerShell chạy như một lệnh: tên máy sai thì không dòng nào sau đó chạy.

Mở trang phần mềm: phải thấy dải vàng **UAT** (mọi trang, kể cả đăng nhập). Lệnh trên chỉ đổi loại môi trường và nhãn (`Staging` chạy như `Production`, chỉ khác là cho phép dữ liệu giả lập); dữ liệu, tài khoản, cấu hình và kết nối HIS trên máy giữ nguyên, trong khi UAT chỉ dùng dữ liệu giả lập (bảng đầu mục). Làm tiếp, trước khi cho người kiểm thử vào:

1. **HIS:** máy UAT chỉ đọc HIS thử nghiệm (CSDL HIS dành cho kiểm thử) hoặc `Fake`. Máy đang đọc CSDL HIS thật thì đổi sang HIS thử nghiệm (mục 5.5).
2. **Dữ liệu chạy thử:** phiếu, người bệnh lập khi chạy thử có thể là thông tin người bệnh thật. Xóa bằng `xoa-du-lieu-chay-thu.ps1 -MoiTruong UAT -MayRieng` (mục 5.11), hoặc bệnh viện quyết định giữ và ghi vào biên bản. Còn dữ liệu thật thì không bật `Seed__DemoData` (các tài khoản demo dùng chung một mật khẩu) và chỉ cấp tài khoản cho người kiểm thử.
3. **Nhật ký cài đặt:** nhật ký của máy chạy thử chỉ có dòng `Prod`, mà dòng `Prod` không tính là đã qua UAT. Cài gói định đưa lên Prod lên máy này bằng `-MoiTruong UAT -MayRieng` (bước 1 ở trên) và kiểm thử, để nhật ký có dòng `UAT` của gói; máy Prod mới (mục 5.47) đọc dòng đó qua `-NhatKyUat`.

Từ đó cài mọi gói lên máy này bằng `-MoiTruong UAT -MayRieng`.

**Kiểm thử (quyết định 120):** `DeployScriptTests` (BOM UTF-8, khối `param()`); 123 kiểm tra `cap-nhat-moi-truong.ps1` bằng PowerShell 7 với IIS giả lập cho ba kiểu máy (máy chỉ chạy UAT, máy chỉ chạy Prod, UAT và Prod chung máy): cài đúng thư mục, Application Pool, cổng, tài khoản migrator; quên hoặc dùng nhầm `-MayRieng`, `-NhatKyUat`; chạy nhầm máy (lệnh UAT trên máy Prod, lệnh Prod trên máy UAT riêng); máy chưa gắn nhãn; `web.config` còn `Production`; nhật ký UAT thiếu dòng, chỉ có dòng lỗi, không mở được (có lý do), có cột lạ; hủy thì nhật ký không đổi; chạy lại không chép trùng. 20 kiểm tra `xoa-du-lieu-chay-thu.ps1 -MayRieng`, 14 kiểm tra `dung-may-chu-prod.ps1 -NhatKyUat`. Thử làm hỏng mã 69 chỗ trên ba script: 66 bị bắt (2 chỗ lọt lần đầu đã thêm kiểm tra), 3 không đổi hành vi. Script viết cho Windows PowerShell 5.1; lần chạy đầu trên máy thật vẫn cần người theo dõi.

**Khôi phục khi bản mới lỗi**

1. Dừng Application Pool của môi trường đó (`Stop-WebAppPool ConsentApi`, `ConsentWeb`).
2. Chép lại thư mục ứng dụng từ bản sao lưu script vừa tạo (dòng *Thư mục:* ở bước 4 của script): `robocopy C:\Backup\Consent\Prod\truoc-<mã>-<thời điểm>\ConsentApi C:\Apps\ConsentApi /MIR`, làm tương tự với `ConsentWeb`.
3. CSDL: phần lớn bản nâng cấp chỉ **thêm** bảng, cột (ghi rõ ở từng quyết định), bản cũ chạy được trên CSDL mới nên **không cần** khôi phục CSDL. Chỉ khi bản mới làm sai dữ liệu mới khôi phục bản sao lưu `<tên CSDL>_truoc-cap-nhat_<thời điểm>.bak` (mục 7, `03-restore.sql`); dữ liệu nhập sau thời điểm đó sẽ mất.
4. Khởi động lại Application Pool, kiểm tra `/health/ready`, báo nhóm phát triển kèm `lich-su-cai-dat.csv` và log lỗi.

### 5.11. Xóa dữ liệu chạy thử trước khi dùng thật (quyết định 52)

Sau thời gian chạy thử, bệnh viện xóa hết phiếu, báo cáo điều dưỡng đã làm thử để bắt đầu dùng thật với dữ liệu sạch. Script [`xoa-du-lieu-chay-thu.ps1`](../deploy/iis/xoa-du-lieu-chay-thu.ps1) có trong gói (cạnh `cap-nhat-moi-truong.ps1`), dùng file [`sql\06-xoa-du-lieu-chay-thu.sql`](../deploy/sql/06-xoa-du-lieu-chay-thu.sql) của gói. **Chạy trước ngày dùng thật**: sau khi đã dùng thật, script xóa cả phiếu, báo cáo thật.

| Xóa | Giữ nguyên |
|---|---|
| Phiếu đồng thuận ở mọi trạng thái (nháp, chờ ký, hoàn tất, đã hủy, đã thu hồi), chữ ký trên phiếu, liên kết ký qua mã QR, trạng thái đã xuất PDF ra thư mục (mục 5.52; file đã xuất trên máy người dùng không bị xóa) | Người dùng, vai trò và quyền, khoa/phòng, mẫu phiếu và các phiên bản |
| File PDF đã ký của các phiếu đó: **chuyển** sang thư mục sao lưu, không xóa hẳn | Cấu hình hệ thống: tên đơn vị, logo, khung chữ ký (file nằm cùng thư mục PDF, không bị đụng tới), kiosk, lượt tiếp nhận |
| Hồ sơ người bệnh và người đại diện (giữ lại nếu thêm `-GiuNguoiBenh`) | Khoa báo cáo và số giường, thứ tự, tên viết tắt, khoa được giao nhập số liệu HIS |
| Phiếu nhận định ban đầu ngoại trú ở mọi trạng thái (quyết định 137), đề xuất thời gian ký (quyết định 176) | Ủy quyền báo cáo, phân công kiểm thử |
| Báo cáo điều dưỡng của khoa (mọi ngày, mọi trạng thái) | |
| Số liệu HIS của báo cáo điều dưỡng (toàn viện, các khoa nhập khi HIS lỗi) | Lịch sử xuất dữ liệu; **nhật ký hệ thống** (CSDL chặn sửa, xóa nhật ký; script ghi thêm một dòng **Xóa dữ liệu chạy thử**) |

**Số phiếu** mặc định chạy tiếp, để số phiếu thật không trùng số phiếu chạy thử còn ghi trong nhật ký. Muốn phiếu thật bắt đầu lại từ `PDT-<năm>-000001` (và phiếu nhận định ngoại trú từ `NDNT-<năm>-000001`) thì thêm `-DanhSoLaiTu1`.

Cách chạy: mở **Windows PowerShell bằng Run as Administrator** trên máy chủ IIS, ngoài giờ làm việc (người dùng thấy màn hình "Hệ thống đang bảo trì" khoảng một phút).

1. Giải nén gói (đã so mã SHA256, mục 5.1) và `cd` vào thư mục gói. File tải từ Internet có thể bị Windows chặn chạy script: gói đã so đúng mã thì chạy `Unblock-File .\xoa-du-lieu-chay-thu.ps1`. Máy đặt chính sách chỉ chạy script đã ký thì gọi `powershell -ExecutionPolicy Bypass -File .\xoa-du-lieu-chay-thu.ps1 -MoiTruong Prod` (chỉ áp dụng cho lần chạy này).
2. Chạy `.\xoa-du-lieu-chay-thu.ps1 -MoiTruong Prod`, thêm `-DanhSoLaiTu1`, `-GiuNguoiBenh` nếu cần. Môi trường UAT chung máy với Prod dùng `-MoiTruong UAT`; máy UAT riêng dựng theo bố cục của Prod (quyết định 120, mục 5.10) dùng `-MoiTruong UAT -MayRieng`.
3. Script đọc CSDL và thư mục PDF từ cấu hình của Application Pool `ConsentApi` (không gõ tay, không nhầm môi trường; máy UAT riêng và máy Prod cùng tên Application Pool, CSDL nên script xem thêm loại môi trường và nhãn: chạy `-MoiTruong Prod` trên máy UAT riêng, hoặc `-MayRieng` trên máy không phải UAT riêng, thì dừng, không xóa gì), hỏi mật khẩu `consent_migrator` (không hiện, không ghi ra file), rồi **đếm và in số dòng sẽ xóa** từng loại dữ liệu (kèm ngày sớm nhất, muộn nhất) và số file PDF. **Bước này chưa thay đổi gì.**
4. Đọc kỹ bảng đếm và dòng `Máy chủ :` (tên máy), `CSDL : … trên …`; câu hỏi xác nhận ghi cả môi trường và tên máy. Thấy có dữ liệu thật (ví dụ một khoa đã dùng thật từ một ngày) thì gõ khác để hủy. Đúng thì gõ `XOA <tên CSDL>`, ví dụ `XOA ConsentManagement` (đúng chữ hoa, chữ thường).
5. Script làm tiếp, không cần thao tác:
   - sao lưu CSDL vào file `<tên CSDL>_truoc-xoa-du-lieu-chay-thu_<thời điểm>.bak` (`COPY_ONLY`, thư mục sao lưu mặc định của SQL Server);
   - dừng `ConsentApi` (giao diện `ConsentWeb` vẫn chạy: người dùng thấy màn hình "Hệ thống đang bảo trì", quyết định 53);
   - xóa trong **một giao dịch**: lỗi ở đâu thì CSDL giữ nguyên như trước, file PDF chưa bị đụng tới;
   - chuyển file PDF của các phiếu vừa xóa sang `C:\Backup\Consent\Prod\xoa-du-lieu-chay-thu-<thời điểm>\pdf` (UAT: `C:\Backup\Consent\UAT\…`), ghi `ket-qua.txt` cùng thư mục;
   - chạy lại `ConsentApi` (cả khi có lỗi), chờ `/health/ready`; máy đang mở phần mềm tự tải lại trang.
6. Đăng nhập kiểm tra: danh sách phiếu, người bệnh, báo cáo điều dưỡng trống; người dùng, mẫu phiếu, cấu hình, khoa báo cáo còn nguyên; *Nhật ký hệ thống* có dòng **Xóa dữ liệu chạy thử** ghi tài khoản Windows đã chạy và số dòng đã xóa. Nhấn **Ctrl+F5** trên các máy đang mở phần mềm.

Chạy lại khi không còn gì để xóa thì script báo *Không có dữ liệu chạy thử để xóa* và dừng: không hỏi xác nhận, không dừng ứng dụng.

**Khôi phục khi lỡ xóa nhầm** (làm ngay, vì dữ liệu nhập sau lúc xóa sẽ mất): dừng hai Application Pool; khôi phục file `.bak` ở bước 5 (mục 7, `03-restore.sql`); chép thư mục `pdf` trong thư mục sao lưu trở lại thư mục PDF (`robocopy C:\Backup\Consent\Prod\xoa-du-lieu-chay-thu-<thời điểm>\pdf <Storage__DocumentsPath> /E`); khởi động lại.

Bản sao lưu (file `.bak`, thư mục `pdf`) vẫn chứa dữ liệu chạy thử: giữ hoặc xóa theo quy định lưu trữ của bệnh viện. Nếu khi chạy thử có dùng thông tin người bệnh thật (lấy từ HIS), nên xóa bản sao lưu khi không cần nữa.

Script chỉ chạy được trên CSDL của phần mềm (file SQL kiểm tra các bảng trước khi làm). Chạy thẳng file SQL mà không qua script thì SQL Server báo thiếu tham số, không xóa gì.

### 5.12. Chế độ bảo trì (quyết định 53)

Khi cần điều chỉnh cấu hình, mẫu phiếu, dữ liệu mà không để người khác thao tác cùng lúc, quản trị bật chế độ bảo trì tại **Quản trị → Bảo trì hệ thống** (hướng dẫn sử dụng, mục 8.7): ghi **lý do** (hiện cho người dùng) và **giờ dự kiến xong** (để trống nếu chưa rõ; chỉ để thông báo, hết giờ không tự tắt). Có hiệu lực ngay, không cần khởi động lại.

- **Người không có quyền "Bảo trì hệ thống"** (kể cả tài khoản kiosk, người bệnh ký trên máy tính bảng hoặc qua mã QR) thấy màn hình **"Hệ thống đang bảo trì"** kèm lý do, giờ dự kiến xong; không đăng nhập, không thao tác được (API trả `503`). Màn hình tự kiểm tra lại mỗi 30 giây.
- **Phiên đăng nhập không bị thu hồi**; trang đang mở và dữ liệu đang nhập vẫn giữ dưới màn hình bảo trì. Tắt bảo trì thì màn hình tự đóng, người dùng làm tiếp (thao tác lúc đang bảo trì chưa được lưu thì bấm lưu lại); kiosk không cần đăng nhập lại.
- **Tài khoản có quyền `system.maintenance`** (vai trò Quản trị hệ thống có sẵn; thêm cho vai trò khác ở *Vai trò và quyền*, nhóm Hệ thống) vẫn đăng nhập, thao tác như thường, thấy dải vàng "Đang bật chế độ bảo trì". Đang bảo trì mà chưa đăng nhập: ở màn hình bảo trì chọn **Đăng nhập bằng tài khoản quản trị**. Tài khoản còn phải đổi mật khẩu (mới tạo, vừa đặt lại mật khẩu) không vào được khi đang bảo trì: đổi mật khẩu trước khi bật.
- `/health`, `/health/ready` vẫn trả lời như thường: công cụ giám sát không báo động, script cài đặt vẫn kiểm tra được.
- Mọi lần bật, sửa, tắt ghi **Nhật ký hệ thống** (*Bật chế độ bảo trì*, *Sửa thông báo bảo trì*, *Tắt chế độ bảo trì*); đăng nhập bị từ chối vì bảo trì ghi *Đăng nhập thất bại* (lý do `maintenance`).

**Khi chạy script cài gói (mục 5.10) hoặc xóa dữ liệu chạy thử (mục 5.11)**, script chỉ dừng Application Pool API; giao diện vẫn chạy nên người dùng thấy cùng màn hình bảo trì (ghi "Máy chủ đang tạm dừng để cập nhật phần mềm hoặc bảo trì"), không thấy trang lỗi `503` trắng của IIS. API chạy lại thì các máy đang mở phần mềm **tự tải lại trang** (có thể đã lên phiên bản mới). Script cài gói chỉ dừng giao diện vài giây trong lúc chép file giao diện. Không cần bật chế độ bảo trì cho các script; bật khi muốn quản trị kiểm tra trước rồi mới cho mọi người vào.

**Tắt khẩn cấp bằng SQL** (không còn tài khoản quản trị nào đăng nhập được, ví dụ quên mật khẩu): trên máy chủ SQL chạy

```sql
-- UAT: USE ConsentManagement_UAT;
USE ConsentManagement;
DELETE FROM dbo.SystemSettings WHERE [Key] LIKE N'Maintenance.%';
```

(ví dụ `sqlcmd -S localhost -E` với tài khoản Windows quản trị SQL Server). API thấy thay đổi sau tối đa 5 giây, không cần khởi động lại. Cách này không ghi nhật ký *Tắt chế độ bảo trì*: ghi vào biên bản vận hành.

### 5.13. Sổ theo dõi kết quả nội kiểm đường huyết (quyết định 57)

Sổ theo dõi kết quả nội kiểm đường huyết tại giường theo mẫu giấy CT-ĐHTG/BM01 (menu **Nội kiểm**; hướng dẫn sử dụng, mục 11). Bản này kèm migration `AddQualityControlLogs` (5 bảng mới: `QcMeters`, `QcLots`, `QcBooks`, `QcRuns`, `QcDayReviews`; chỉ thêm, không đổi dữ liệu cũ): chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`. Khi khởi động, phần mềm tự tạo vai trò mới **Khoa HSH (nội kiểm)** (mã `LAB_QC`, quyền `qc.review`, `qc.manage`).

Sau khi cài, quản trị làm một lần:

1. **Quyền ghi kết quả cho khoa lâm sàng.** Vai trò có sẵn **không tự thêm quyền mới** (quản trị có thể đã sửa quyền). Vào *Quản trị → Vai trò và quyền*, chọn vai trò **Điều dưỡng** (và vai trò khác của người chạy nội kiểm ở khoa, nếu có), nhóm **Nội kiểm đường huyết**, đánh dấu *Ghi kết quả nội kiểm đường huyết của khoa, gửi sổ tháng* (`qc.record`), bấm **Lưu**. Người ghi phải được đặt **đúng khoa** ở hồ sơ người dùng (khoa chính hoặc *Khoa/phòng khác*, mục 5.8). Quyền mới có hiệu lực khi người dùng đăng nhập lại (hoặc tối đa 15 phút).
2. **Tài khoản Khoa HSH.** *Quản trị → Người dùng*: gán vai trò **Khoa HSH (nội kiểm)** cho nhân viên Khoa Huyết học – Sinh hóa xem xét nội kiểm (nên đặt khoa là Khoa Huyết học – Sinh hóa). Vai trò này xem sổ của mọi khoa, xem xét từng ngày, trả lại ngày hoặc sổ, xác nhận sổ tháng, khai báo máy đo và lô. Muốn tách người khai báo danh mục với người xem xét thì tạo vai trò riêng (mục 8.3 hướng dẫn sử dụng) chỉ có `qc.manage` hoặc chỉ có `qc.review`.
3. **Khai báo danh mục** (Khoa HSH, hoặc người phụ trách của từng khoa, mục 5.62; trước khi các khoa ghi): *Nội kiểm → Máy đo và lô vật tư*: máy đo của từng khoa (khoa, loại máy, số seri), lô que thử, lô dung dịch chứng (mức, hạn dùng, ngưỡng chấp nhận, đơn vị). Khoa chưa có máy đã khai báo thì chưa mở được sổ.
4. **Tên đơn vị, logo trên PDF** lấy ở *Cấu hình hệ thống* như phiếu đồng thuận. Mã số mẫu, lần ban hành, ngày hiệu lực (CT-ĐHTG/BM01, 03, 16-06-2026) cố định trong phần mềm: bệnh viện ban hành lại mẫu thì báo để sửa trong bản sau.
5. **Người xem dashboard nội kiểm** (quyết định 59, không có migration).
   - Khoa HSH và các khoa có quyền ghi kết quả tự thấy *Nội kiểm → Dashboard*: Khoa HSH thấy mọi khoa, khoa thấy khoa mình.
   - Lãnh đạo, Phòng Điều dưỡng, QLCL chỉ cần xem số liệu: vào *Quản trị → Vai trò và quyền*, chọn vai trò của họ (ví dụ **Phòng Điều dưỡng**, **Kiểm tra**), nhóm **Nội kiểm đường huyết**, đánh dấu *Xem dashboard nội kiểm đường huyết mọi khoa (chỉ xem)* (`qc.monitor`), bấm **Lưu**. Người dùng đăng nhập lại để quyền có hiệu lực.
   - Quyền này không cho ghi, không cho xem xét, không mở được sổ. Vai trò có sẵn không tự thêm quyền này; chỉ Quản trị hệ thống tự có.

Lưu ý: không có lệnh xóa sổ, kết quả hay lần xem xét (ghi sai thì ghi điều chỉnh có lý do; kết quả cũ vẫn giữ). Script xóa dữ liệu chạy thử (mục 5.11) **không xóa** dữ liệu nội kiểm: chạy thử nội kiểm trên môi trường UAT (mục 5.10).

### 5.14. Kết quả nguy cấp (quyết định 60) và logo phần mềm trên web (quyết định 61)

Quản lý thông báo kết quả nguy cấp, thay các sổ giấy ST01, ST02 và sổ Khoa Vi sinh (menu **KQ nguy cấp**; hướng dẫn sử dụng, mục 12).

Bản này kèm migration `AddCriticalResults`: 3 bảng mới `CriticalTests`, `CriticalResults`, `CriticalNotifications` và sequence `CriticalResultNumbers`. Migration chỉ thêm, không đổi dữ liệu cũ. Chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`.

Khi khởi động, phần mềm tự tạo 3 vai trò mới:

- **Khoa cận lâm sàng (KQNC)**: mã `CRITICAL_LAB`, quyền `critical.record`;
- **QLCL (kết quả nguy cấp)**: mã `CRITICAL_QA`, quyền `critical.monitor`, `critical.manage`;
- **Màn hình theo dõi KQNC**: mã `CRITICAL_DISPLAY`, quyền `critical.display`.

Quản trị hệ thống tự có mọi quyền mới.

Sau khi cài, quản trị làm một lần:

1. **Quyền cho khoa điều trị.** Vai trò có sẵn **không tự thêm quyền mới**, vì quản trị có thể đã sửa quyền (CSDL cài mới thì đã có sẵn). Vào *Quản trị → Vai trò và quyền*, nhóm **Kết quả nguy cấp**:
   - vai trò **Điều dưỡng**: đánh dấu *Khoa điều trị: xem kết quả nguy cấp gửi đến khoa, xác nhận đã nhận* (`critical.receive`);
   - vai trò **Bác sĩ**: đánh dấu `critical.receive` và *Bác sĩ: ghi hướng xử trí kết quả nguy cấp gửi đến khoa* (`critical.treat`);
   - bấm **Lưu**.

   Quyền mới có hiệu lực khi người dùng đăng nhập lại (hoặc tối đa 15 phút). Người dùng phải được đặt **đúng khoa** (khoa chính hoặc *Khoa/phòng khác*, mục 5.8): mỗi khoa chỉ thấy hồ sơ gửi đến khoa mình.
2. **Tài khoản khoa cận lâm sàng, QLCL.** *Quản trị → Người dùng*:
   - gán vai trò **Khoa cận lâm sàng (KQNC)** cho người báo kết quả ở các khoa xét nghiệm, vi sinh, giải phẫu bệnh, chẩn đoán hình ảnh (đặt đúng khoa);
   - gán vai trò **QLCL (kết quả nguy cấp)** cho Phòng Quản lý chất lượng;
   - lãnh đạo, Phòng KHTH chỉ cần xem: thêm quyền *Xem hồ sơ, sổ, dashboard kết quả nguy cấp mọi khoa (chỉ xem)* (`critical.monitor`) cho vai trò của họ.
3. **Danh mục và thông số** (QLCL, trước khi các khoa dùng): *KQ nguy cấp → Danh mục và cấu hình*.
   - Danh mục **trống** khi cài: nhập theo phụ lục danh mục kết quả nguy cấp của quy trình đang hiệu lực (xét nghiệm, kỹ thuật; khoảng nguy cấp người lớn, trẻ em; đơn vị; ghi vào sổ ST01 hay sổ Khoa Vi sinh). Danh mục trống thì khoa cận lâm sàng chưa ghi được hồ sơ.
   - Kiểm tra thông số vận hành (mặc định: báo trong 10 phút, bác sĩ xử trí trong 10 phút, chuông và chớp tắt bật, mục tiêu 95/90/98/98%) và **mã số sổ** in trên PDF (mặc định `QT-KQNC/ST01`, `QT-KQNC/ST02`, `QT-VS-21/ST02`).
4. **Máy tính của khoa điều trị.** Dải cảnh báo đỏ có chuông. Máy ở phòng hành chính, phòng điều dưỡng cần bật loa. Trình duyệt chỉ cho phát âm thanh sau khi người dùng bấm hoặc gõ phím trên trang: sau khi đăng nhập, bấm một chỗ bất kỳ (hoặc nút **Bật chuông** trên dải đỏ).
5. **Màn hình theo dõi tại khoa (TV)**, cho khoa muốn đặt màn hình:
   - **Thiết bị:** màn hình hoặc TV Full HD (1920×1080) có loa, máy tính nhỏ chạy Windows với Chrome hoặc Edge bản mới, nối mạng nội bộ. Tắt chế độ ngủ của Windows (*Settings → System → Power*: *Screen* và *Sleep* = *Never*).
   - **Tài khoản:** *Quản trị → Người dùng → Thêm*, ví dụ `manhinh.noi`. **Khoa** là khoa đặt màn hình. Chọn **chỉ vai trò Màn hình theo dõi KQNC** và đặt mật khẩu mạnh. Tài khoản này chỉ xem, không thao tác. Đăng nhập trang nào cũng tự mở màn hình theo dõi. Người bệnh hiện tên viết tắt.
   - **Mở trình duyệt toàn màn hình khi bật máy:** tạo lối tắt trong thư mục khởi động (`Win + R` → `shell:startup`), đích:

     ```text
     "C:\Program Files\Google\Chrome\Application\chrome.exe" --kiosk "https://<địa chỉ phần mềm>/man-hinh-kqnc" --autoplay-policy=no-user-gesture-required --no-first-run --disable-features=TranslateUI
     ```

     Edge dùng tương tự: `msedge.exe --kiosk "https://<địa chỉ phần mềm>/man-hinh-kqnc" --edge-kiosk-type=fullscreen --autoplay-policy=no-user-gesture-required`.
   - **Về cờ `--autoplay-policy=no-user-gesture-required`:**
     - Cờ này cho trình duyệt tự phát âm thanh, nên chuông bật ngay mỗi lần máy khởi động lại, không cần ai bấm. Nút trên màn hình ghi **Chuông bật · thử chuông**.
     - Chỉ đặt cờ cho lối tắt của máy màn hình theo dõi, không đặt cho máy làm việc.
     - Không đặt cờ thì sau mỗi lần mở phải bấm vào màn hình một lần (nút ghi **Bấm để bật chuông**). Trước khi chạy lối tắt mới, đóng hết cửa sổ trình duyệt đang mở để cờ có hiệu lực.
   - **Màn hình dùng chung cho nhiều khoa** (quyết định 63, 66): ở tài khoản màn hình, **Khoa** là một khoa, ô **Khoa/phòng khác** chọn các khoa còn lại (hướng dẫn sử dụng, mục 8.1). Muốn màn hình tự chạy lướt từng khoa khi bật máy thì thêm `?chay=15` vào địa chỉ trong lối tắt: `https://<địa chỉ phần mềm>/man-hinh-kqnc?chay=15` (15 là số giây mỗi khoa: 10, 15, 30 hoặc 60).
   - **Lần đầu:** đăng nhập bằng tài khoản màn hình. Phiên đăng nhập tự gia hạn khi máy chạy. Máy tắt quá 12 giờ thì mở lại sẽ hiện trang đăng nhập: đăng nhập lại.
   - **Thử trên UAT** (dữ liệu giả lập): tài khoản khoa cận lâm sàng ghi một hồ sơ gửi đến khoa. Màn hình phải hiện dải đỏ chớp tắt, chuông kêu và nhắc lại mỗi 60 giây đến khi khoa bấm **Đã nhận cuộc gọi**.

**Logo phần mềm trên web (quyết định 61):** logo bệnh viện tải lên ở *Quản trị → Cấu hình hệ thống* (mục 8.5 hướng dẫn sử dụng) nay cũng là logo trên thanh trên cùng, trang đăng nhập và biểu tượng thẻ trình duyệt. Không cần cấu hình thêm. Ảnh logo đọc được không cần đăng nhập (`/api/v1/branding/logo`), vì trang đăng nhập phải hiện logo; logo không có dữ liệu cá nhân.

Lưu ý:

- Không có lệnh xóa hồ sơ kết quả nguy cấp. Báo nhầm thì hủy hồ sơ có lý do; hồ sơ vẫn giữ và sổ in gạch ngang.
- Script xóa dữ liệu chạy thử (mục 5.11) **không xóa** dữ liệu kết quả nguy cấp: chạy thử trên môi trường UAT (mục 5.10).
- Không có xuất Excel cho sổ và dashboard kết quả nguy cấp: sổ in PDF theo mẫu giấy; dashboard có bảng số liệu (**Xem bảng**).

### 5.15. Menu Phiếu đồng thuận (quyết định 62)

*Từ quyết định 176 menu này tên là **Ngoại trú** (mục 5.79).*

Các mục **Danh sách phiếu**, **Người bệnh**, **Mẫu phiếu**, **Xuất dữ liệu**, **Báo cáo thống kê** nằm chung menu **Phiếu đồng thuận**; **Nhật ký** chuyển sang cạnh **Quản trị** (hướng dẫn sử dụng, mục 1.3). Bản này chỉ đổi giao diện: không có migration, không đổi quyền, không cần cấu hình. Đường dẫn các trang giữ nguyên nên lối tắt, dấu trang đã lưu vẫn dùng được. Sau khi cài, báo người dùng bấm **Ctrl + F5** một lần để tải giao diện mới.

Bản này cũng ẩn nút **Mở màn hình theo dõi (TV)** với tài khoản chỉ có vai trò **QLCL (kết quả nguy cấp)**: màn hình theo dõi là của khoa nhận, tài khoản QLCL bấm vào trước đây gặp trang không có quyền. Từ quyết định 66, QLCL có màn hình theo dõi của mọi khoa và nút này hiện lại (mục 5.16).

### 5.16. Kết quả nguy cấp: khoa của người bệnh, dashboard và màn hình theo dõi từng khoa (quyết định 63–66)

- Tài khoản xem nhiều khoa (QLCL, tài khoản xem toàn viện, tài khoản thuộc từ hai khoa) thấy khoa của người bệnh trên thẻ hồ sơ, dải cảnh báo, màn hình theo dõi (hướng dẫn sử dụng, mục 12.3, 12.7).
- Dashboard có ô **Khoa** và nút **Chạy lướt từng khoa** (hướng dẫn sử dụng, mục 12.9). API dashboard nhận thêm tham số `departmentId`.
- Quyết định 65: khoa cận lâm sàng, điều dưỡng, bác sĩ thấy mục **Dashboard** và xem dashboard của khoa mình (không có toàn viện). Không cần gán thêm quyền; tài khoản phải được đặt đúng khoa ở hồ sơ người dùng.
- Quyết định 66: QLCL mở được màn hình theo dõi của mọi khoa (nút **Mở màn hình theo dõi (TV)** ở trang **Gửi đến khoa tôi**). Màn hình của nhiều khoa có ô **Khoa** và nút **Chạy lướt từng khoa**; máy màn hình dùng chung nhiều khoa đặt lối tắt như mục 5.14 bước 5.

Bản này không có migration, không đổi quyền, không cần cấu hình. Sau khi cài, báo người dùng bấm **Ctrl + F5** một lần. Màn hình lớn chạy lướt dashboard: đăng nhập bằng tài khoản có quyền xem dashboard (vai trò **QLCL (kết quả nguy cấp)**), mở **Dashboard**, bấm **Chạy lướt từng khoa**, bấm **F11**. Lưu dấu trang lúc đang chạy lướt để lần sau mở thẳng.

### 5.17. Phiên bản đã cài, so sánh với gói mới (quyết định 67)

Mỗi gói ghi **số gói** (số lần chạy quy trình *Gói triển khai IIS* trên GitHub Actions, là số trong "Cài gói lần …"), **mã commit** và **thời điểm đóng gói** vào file `version.json` trong ba thư mục `ConsentApi`, `ConsentWeb`, `PatientInfoApi`, vào giao diện (lúc build) và vào dòng `So goi` của `PHIEN-BAN.txt`. Bản cài từ gói chưa có quyết định này không có các thông tin đó: phần mềm và script ghi **Chưa rõ** cho tới lần cài gói tiếp theo.

**Xem trong phần mềm.** *Quản trị → Bảo trì hệ thống*, thẻ **Phiên bản đã cài** (quyền `system.maintenance`; hướng dẫn sử dụng, mục 8.7):

- **Máy chủ (API)**: phiên bản API đang chạy, đọc từ `C:\Apps\ConsentApi\version.json` lúc API khởi động (chép file mới mà chưa khởi động lại API thì vẫn báo bản cũ).
- **Giao diện trên trình duyệt này**: phiên bản giao diện trình duyệt đang chạy.
- Hai bên cùng gói: dòng xanh **Giao diện và máy chủ cùng gói N.** Giao diện cũ hơn: nhấn **Ctrl+F5**; tải lại rồi vẫn lệch thì thư mục `ConsentWeb` chưa được chép gói mới. Máy chủ cũ hơn hoặc **Chưa rõ**: thư mục `ConsentApi` chưa được chép gói mới, hoặc API chưa khởi động lại.

**So sánh với gói mới trên máy chủ.** Giải nén gói (đã so mã SHA256, mục 5.1) rồi chạy script chỉ đọc `xem-phien-ban.ps1` của gói; không cần quyền quản trị, không dừng ứng dụng:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File C:\Setup\goi-<mã commit>\xem-phien-ban.ps1
# UAT chung máy với Prod: thêm -ThuMucCai C:\Apps\UAT (máy UAT riêng, quyết định 120: không thêm)
```

Script in bảng từng thư mục `ConsentApi`, `ConsentWeb`, `PatientInfoApi`: phiên bản **đang cài**, phiên bản **gói này** (số gói · mã commit 7 ký tự · ngày giờ đóng gói theo giờ máy chủ) và **So sánh**: *Gói này mới hơn*, *Giống bản đang cài*, *GÓI NÀY CŨ HƠN*, *Cùng số gói, khác mã commit*, *Chưa so được* (bản đang cài chưa ghi phiên bản), *Chưa cài thư mục này*. Dưới bảng là kết luận: gói mới hơn; đã là gói này (không cần cài lại); **gói cũ hơn bản đang cài** (chỉ cài khi cố ý quay về bản cũ; nên khôi phục bản sao lưu theo mục 5.10); `ConsentApi` và `ConsentWeb` đang khác gói (lần cài trước chưa chép đủ thư mục). `PatientInfoApi` chỉ cần chép khi hướng dẫn cài gói yêu cầu, nên cũ hơn gói là bình thường.

**Script cài gói** `cap-nhat-moi-truong.ps1` (mục 5.10) in *Đang cài: gói N* và *Gói này: gói M* trước khi hỏi xác nhận. Gói cũ hơn bản đang chạy thì script dừng lại hỏi: gõ đúng `CAI GOI CU` mới cài tiếp (gõ khác là hủy, chưa thay đổi gì); `lich-su-cai-dat.csv` ghi *Cai goi cu hon ban dang cai (goi N ve goi M)*. Cài gói cũ đè lên không gỡ được thay đổi CSDL của gói mới: quay về bản cũ nên khôi phục bản sao lưu.

`ConsentWeb\version.json` và phiên bản trong mã giao diện là file tĩnh ai mở được trang web cũng tải được (chỉ có số gói, mã commit, ngày đóng gói, không có bí mật); API `GET /api/v1/version` chỉ trả cho người có quyền bảo trì hệ thống. Bản này không có migration, không đổi quyền, không cần cấu hình.

### 5.18. Kết quả nguy cấp: "Lưu, gọi sau" báo ngay cho khoa nhận (quyết định 68)

- Khoa cận lâm sàng bấm **Lưu, gọi sau** phải chọn **Khoa nhận**. Khoa nhận được báo ngay trên phần mềm (dải đỏ, chuông, màn hình theo dõi), bấm **Đã nhận thông báo**, bác sĩ ghi hướng xử trí được ngay. Giờ báo là lúc lưu: hạn báo và đồng hồ của bác sĩ tính theo giờ này.
- Khoa cận lâm sàng gọi sau chỉ để ghi người nhận thông tin: nút **Ghi cuộc gọi** (người nghe máy, giờ gọi, người nhận đọc lại chính xác). Tới khi ghi, hồ sơ có nhãn **Chưa gọi xác nhận**, ở lại bàn làm việc **Khoa tôi báo** kể cả khi đã hoàn tất; sổ ghi **Chưa gọi xác nhận** ở cột người nhận (hướng dẫn sử dụng, mục 12.2, 12.8).
- Bản này kèm migration `AddCriticalCallConfirmation`: bảng `CriticalNotifications` thêm 4 cột `CalledAtUtc`, `CallRecordedByUserId`, `CallRecordedByName`, `CallRecordedAtUtc`; cột `ReceiverName` cho phép để trống (lần báo trên phần mềm chưa có người nhận). Chỉ thêm, không đổi dữ liệu cũ: các lần báo đã ghi giữ nguyên. Chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`.
- **Một hồ sơ nhiều chỉ số (quyết định 134):** bản này kèm migration `AddCriticalResultItems`: thêm bảng `CriticalResultItems` (các chỉ số ghi thêm của một hồ sơ, khóa ngoại tới `CriticalResults` và `CriticalTests`). Migration chỉ thêm bảng, không đổi dữ liệu cũ; hồ sơ đã ghi vẫn là hồ sơ một chỉ số. Không có khóa cấu hình mới, không đổi quyền. Bảng mới thuộc nhóm dữ liệu nghiệp vụ được script dọn dữ liệu chạy thử giữ lại như `CriticalResults`.
- Không thêm quyền: ghi cuộc gọi dùng quyền `critical.record` có sẵn của vai trò **Khoa cận lâm sàng (KQNC)**. API mới `POST /api/v1/critical-results/{id}/call`; lần báo trên phần mềm có `method` là `App` (tài liệu API, mục 6k).
- **Quay về gói cũ hơn** sau khi đã có lần báo trên phần mềm: bản cũ không đọc được lần báo `App` (chưa có người nhận). Phải khôi phục bản sao lưu CSDL lúc trước khi cài (mục 5.10), không cài gói cũ đè lên.

Sau khi cài, báo người dùng bấm **Ctrl + F5** một lần.

### 5.19. Báo cáo điều dưỡng: Số NB ngày hôm trước lấy từ báo cáo đã gửi gần nhất (quyết định 69)

- Báo cáo mới của khoa điền sẵn **Số NB ngày hôm trước** bằng **Số NB hiện tại** của báo cáo đã gửi gần nhất trước ngày báo cáo, kể cả khi ngày hôm trước khoa chưa gửi. Báo cáo nháp, báo cáo bị trả lại (chưa gửi lại) không tính. Báo cáo nguồn không phải của ngày hôm trước thì khung "Đã điền sẵn" màu vàng, ghi ngày của báo cáo nguồn (hướng dẫn sử dụng, mục 9.1).
- Chỉ áp dụng cho báo cáo chưa lập; báo cáo đã lưu nháp, đã gửi giữ số đã lưu.
- Không có migration, không đổi quyền, không cần cấu hình. `GET /api/v1/nursing-reports/daily` trả thêm `carriedOverFrom` (ngày của báo cáo nguồn).

Sau khi cài, báo người dùng bấm **Ctrl + F5** một lần.

### 5.20. Phân hệ Thiết bị CNTT (quyết định 70)

Menu mới **Thiết bị** (menu trên điện thoại, máy tính bảng ghi đầy đủ **Thiết bị CNTT**): **Tài sản**, **Sửa chữa**, **Bảo trì định kỳ**, **Điều chuyển**, **Kiểm kê**, **Thanh lý**, **Danh mục và tham số** (hướng dẫn sử dụng, mục 13). Phân hệ dùng chung đăng nhập, khoa/phòng, người dùng, vai trò của phần mềm; không cần cấu hình thêm trong `appsettings`.

**Migration** (chỉ thêm bảng, chỉ mục, sequence; không đổi dữ liệu cũ), chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi` (script cập nhật tự chạy):

| Migration | Thêm |
|---|---|
| `AddEquipmentAssets` | Loại thiết bị, hồ sơ tài sản và cấu hình máy, lý lịch thiết bị, sequence số thứ tự mã tài sản |
| `AddEquipmentRepairs` | Phiếu sửa chữa và nhật ký, ngày nghỉ của lịch tính hạn, khoa trọng yếu, sequence số phiếu `SC-` |
| `AddEquipmentMaintenance` | Kế hoạch bảo trì, phiếu bảo trì và mục kiểm tra, sequence số phiếu `BT-` |
| `AddEquipmentInventory` | Đợt kiểm kê và dòng kiểm kê |
| `AddEquipmentTransfers` | Phiếu điều chuyển, tài sản của phiếu (chỉ mục duy nhất có lọc: một tài sản chỉ ở một phiếu còn hiệu lực), nhật ký, sequence số phiếu `DC-` |
| `AddEquipmentDisposals` | Hồ sơ thanh lý, tài sản và ghi nhận tháo ổ lưu trữ, nhật ký, sequence số hồ sơ `TL-` |

**Vai trò và quyền.** Khi khởi động, phần mềm tự tạo ba vai trò mới: **Phòng CNTT (thiết bị)** (`equipment.manage`, `equipment.repair`, `equipment.report`), **Kỹ thuật viên CNTT** (`equipment.repair`, `equipment.report`), **Lãnh đạo (thiết bị CNTT)** (`equipment.director`). Vai trò đã có trên máy chủ giữ nguyên quyền (riêng **Quản trị hệ thống** tự có mọi quyền). Sau khi cài, quản trị:

1. Gán vai trò **Phòng CNTT (thiết bị)** cho cán bộ Phòng CNTT, **Kỹ thuật viên CNTT** cho kỹ thuật viên, **Lãnh đạo (thiết bị CNTT)** cho lãnh đạo duyệt điều chuyển giá trị lớn và thanh lý (*Quản trị → Người dùng*). Nên có **ít nhất hai** tài khoản Phòng CNTT: phiếu điều chuyển do một người Phòng CNTT lập phải do người Phòng CNTT khác duyệt.
2. Ở *Quản trị → Vai trò và quyền*, nhóm **Thiết bị CNTT**: thêm `equipment.report` cho các vai trò của khoa (Điều dưỡng, Bác sĩ, Tiếp đón…) để khoa xem thiết bị của khoa và báo hỏng; thêm `equipment.approve` cho vai trò **Trưởng khoa** để nghiệm thu phiếu sửa chữa, lập và duyệt điều chuyển tài sản của khoa. Người dùng phải đặt đúng khoa: mỗi khoa chỉ thấy thiết bị, phiếu của khoa mình.
3. Phòng CNTT vào **Danh mục và tham số** thêm loại thiết bị (máy chủ chạy thật bắt đầu với danh mục **trống**; mã loại dùng trong mã tài sản, có ổ lưu trữ hay không), kiểm tra mẫu mã tài sản tự sinh, hạn xử lý sửa chữa, giờ làm việc, ngày nghỉ, khoa trọng yếu, ngưỡng cần lãnh đạo duyệt điều chuyển (mặc định 30.000.000 đ).
4. Nhập hồ sơ tài sản (từng tài sản, hoặc cả danh sách bằng **Nhập Excel**, mục 5.21), in tem QR (khổ A4) dán lên thiết bị. Mã QR trên tem là đường dẫn `<địa chỉ phần mềm>/thiet-bi/ma?ma=MÃ`: quét bằng camera điện thoại (đã đăng nhập) hoặc máy quét 2D cắm máy tính là mở hồ sơ thiết bị để báo hỏng, kiểm kê.

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** mọi bảng thiết bị (sổ tài sản, lý lịch, phiếu sửa chữa, bảo trì, kiểm kê, điều chuyển, hồ sơ thanh lý không chứa dữ liệu người bệnh); muốn bỏ dữ liệu thiết bị nhập thử thì Phòng CNTT sửa hoặc thanh lý trên phần mềm. Máy chủ mới bật dữ liệu mẫu (`Seed__DemoData`) có thêm vài tài sản `DEMO-…` (giả lập) để tập.

### 5.21. Thiết bị CNTT: xuất, nhập Excel và lấy cấu hình máy (quyết định 72)

Trang **Thiết bị → Tài sản** có thêm nút **Xuất Excel** (theo bộ lọc đang chọn, ai xem được danh sách đều xuất được, khoa chỉ xuất khoa mình) và **Nhập Excel** (Phòng CNTT: tải file mẫu, phần mềm kiểm tra cả file, có lỗi thì không nhập dòng nào). Cấu hình máy có thêm ô **Chi tiết cấu hình** và nút **Lấy cấu hình từ máy** (hướng dẫn sử dụng, mục 13.1). Không cần cấu hình thêm trong `appsettings`, `web.config`.

**Migration** `AddEquipmentConfigurationDetail`: thêm cột `ConfigurationDetail` (`nvarchar(4000)`, cho phép trống) vào bảng `EquipmentAssets`; không đổi dữ liệu cũ. Script cập nhật tự chạy `cap-nhat-csdl.ps1` (mục 4.2).

**File nhập**: Excel `.xlsx` tối đa 1 MB và 1.000 dòng mỗi lần (giới hạn yêu cầu gửi lên 2 MB sẵn có của IIS và Kestrel đã đủ). Excel cũ `.xls` thì mở bằng Excel rồi lưu lại dạng `.xlsx`. Phần mềm chỉ đọc giá trị ô (công thức lấy kết quả đã tính, không chạy), chặn file hỏng hoặc độc (giải nén quá lớn, DTD).

**Công cụ lấy cấu hình máy** `lay-cau-hinh-may.ps1` tải từ hộp **Lấy cấu hình từ máy** trên phần mềm (không nằm trong gói cài máy chủ). Phòng CNTT chép công cụ vào máy trạm cần lấy cấu hình, bấm chuột phải → **Run with PowerShell** (Windows 7 trở lên; không cần quyền quản trị). Công cụ chỉ đọc WMI, registry của chính máy đó; không sửa gì, không gửi gì qua mạng, không lấy tên người dùng, mật khẩu, khóa bản quyền. Kết quả chép vào Clipboard và lưu file `cau-hinh-<tên máy>.txt` trên Desktop để dán vào phần mềm. Máy có chính sách nhóm chặn chạy script PowerShell (ví dụ `AllSigned`) thì làm theo quy định ký script của bệnh viện; công cụ là file văn bản, Phòng CNTT đọc được toàn bộ nội dung trước khi dùng. Không chạy được công cụ thì vẫn nhập tay các ô cấu hình như trước.

### 5.22. Trang thiết bị: thiết bị y tế, kiểm định, dashboard (quyết định 74, 75)

Menu **Thiết bị CNTT** đổi tên thành **Trang thiết bị** và quản lý cả thiết bị y tế: mỗi loại thiết bị có nhóm **CNTT** hoặc **Y tế**; thêm trang **Kiểm định** (lịch kiểm định, hiệu chuẩn, kiểm xạ; ghi kết quả; nhắc quá hạn, không đạt, sắp đến hạn; dải nhắc ở trang Tổng quan) và **Dashboard** (hướng dẫn sử dụng, mục 13.8, 13.9). "Kho Phòng CNTT" đổi thành **Kho thiết bị**; nhóm quyền trên trang *Vai trò và quyền* đổi tên **Trang thiết bị** (mục 5.20 ghi tên cũ). Không cần cấu hình thêm trong `appsettings`, `web.config`.

**Migration** (script cập nhật tự chạy `cap-nhat-csdl.ps1`, mục 4.2):

| Migration | Thay đổi |
|---|---|
| `AddEquipmentGroups` | Thêm cột `Group` (`nvarchar(20)`, mặc định `It`) vào bảng `EquipmentTypes`: mọi loại đã có là nhóm CNTT. Đổi tên vai trò `EQUIPMENT_DIRECTOR` từ "Lãnh đạo (thiết bị CNTT)" thành "Lãnh đạo (trang thiết bị)" (chỉ khi quản trị chưa đổi tên) |
| `AddEquipmentInspections` | Thêm bảng `EquipmentInspectionSchedules` (lịch kiểm định; một thiết bị một lịch mỗi loại), `EquipmentInspectionRecords` (các lần kiểm định theo giấy chứng nhận) |

**Vai trò.** Khi khởi động, phần mềm tự tạo hai vai trò mới cùng quyền với vai trò CNTT: **Phòng VT-TBYT (thiết bị y tế)** (như **Phòng CNTT (thiết bị)**) và **Kỹ thuật viên thiết bị y tế** (như **Kỹ thuật viên CNTT**). Vai trò đã có trên máy chủ giữ nguyên quyền. Sau khi cài, quản trị:

1. Gán vai trò **Phòng VT-TBYT (thiết bị y tế)** cho cán bộ Phòng Vật tư – Thiết bị y tế, **Kỹ thuật viên thiết bị y tế** cho kỹ thuật viên thiết bị y tế (*Quản trị → Người dùng*). Phòng CNTT và Phòng VT-TBYT dùng chung quyền của phân hệ (cùng xem, cùng sửa mọi thiết bị); mỗi phòng chọn nhóm **CNTT** hoặc **Y tế** ở các trang để xem thiết bị của mình.
2. Phòng VT-TBYT vào **Danh mục và tham số** thêm các loại thiết bị nhóm **Y tế** (ví dụ máy X-quang, monitor theo dõi, máy thở), rồi lập hồ sơ hoặc **Nhập Excel** (mục 5.21) thiết bị y tế như thiết bị CNTT; xem tham số **Nhắc kiểm định, hiệu chuẩn trước** (mặc định 30 ngày) ở thẻ **Tham số tài sản**.
3. Ở **Kiểm định**, bấm **Thêm lịch kiểm định** cho các thiết bị phải kiểm định, hiệu chuẩn, kiểm xạ; hạn tiếp theo lấy theo tem hoặc giấy chứng nhận đang có.

Script xóa dữ liệu chạy thử (mục 5.11) giữ lại hai bảng kiểm định (thuộc lý lịch thiết bị). Dashboard chỉ đọc số liệu; như trang Sửa chữa và Bảo trì, khi mở dashboard phần mềm tự nghiệm thu phiếu quá hạn nghiệm thu và sinh phiếu bảo trì đến kỳ.

### 5.23. Trang thiết bị: tài sản, thiết bị của Phòng HCQT (quyết định 76)

Thêm nhóm thứ ba **HCQT** cho tài sản, thiết bị do Phòng Hành chính quản trị quản lý (điều hòa, máy phát điện, thang máy, xe ô tô, bàn ghế, tủ…). Nhóm HCQT dùng đủ các trang của phân hệ như hai nhóm CNTT, Y tế: hồ sơ và tem QR, báo hỏng và sửa chữa, bảo trì định kỳ, kiểm định (đăng kiểm xe, kiểm định thang máy, bình chịu áp lực), kiểm kê, điều chuyển, thanh lý, dashboard (hướng dẫn sử dụng, mục 13). **Không có migration**: nhóm lưu dạng chữ trong cột `Group` của bảng `EquipmentTypes` (thêm ở mục 5.22), giá trị mới là `Facility`. Không cần cấu hình thêm trong `appsettings`, `web.config`.

**Vai trò.** Khi khởi động, phần mềm tự tạo hai vai trò mới cùng quyền với vai trò CNTT: **Phòng HCQT (tài sản)** (như **Phòng CNTT (thiết bị)**) và **Nhân viên kỹ thuật HCQT** (như **Kỹ thuật viên CNTT**). Vai trò đã có trên máy chủ giữ nguyên tên và quyền. Sau khi cài, quản trị:

1. Gán vai trò **Phòng HCQT (tài sản)** cho cán bộ Phòng HCQT quản lý tài sản (ít nhất 2 người, vì phiếu điều chuyển do người này lập phải do người khác duyệt), **Nhân viên kỹ thuật HCQT** cho tổ điện nước, tổ bảo trì (*Quản trị → Người dùng*). Ba phòng dùng chung quyền của phân hệ (cùng xem, cùng sửa mọi thiết bị); mỗi phòng chọn nhóm **CNTT**, **Y tế** hoặc **HCQT** ở các trang để xem thiết bị của mình.
2. Phòng HCQT vào **Danh mục và tham số** thêm các loại nhóm **HCQT** (ví dụ `DH` Điều hòa, `MPD` Máy phát điện, `TM` Thang máy, `OTO` Xe ô tô, `BAN` Bàn làm việc, `TU` Tủ hồ sơ; không đánh dấu **có ổ lưu trữ**), rồi lập hồ sơ hoặc **Nhập Excel** (mục 5.21). Mỗi tài sản một hồ sơ, một tem QR.
3. Ở **Kiểm định**, thêm lịch loại **Kiểm định** cho thang máy, nồi hơi, bình chịu áp lực, xe ô tô (đăng kiểm); ở **Bảo trì định kỳ**, lập kế hoạch bảo dưỡng điều hòa, máy phát điện, bình chữa cháy.

### 5.24. Trang thiết bị: hạn bảo hiểm xe máy, xe ô tô (quyết định 77)

Trang **Kiểm định** đổi tên **Kiểm định, bảo hiểm** và có thêm hai loại lịch **Bảo hiểm bắt buộc** (trách nhiệm dân sự của chủ xe), **Bảo hiểm tự nguyện** (vật chất xe, tai nạn người ngồi trên xe…). Bảo hiểm dùng chung lịch, nhắc, dashboard, dải nhắc ở trang Tổng quan và tham số **Nhắc kiểm định, bảo hiểm trước** (mặc định 30 ngày) với kiểm định; ghi **Ghi gia hạn** (ngày cấp, hiệu lực đến, công ty bảo hiểm, số giấy chứng nhận), không có Đạt/Không đạt (hướng dẫn sử dụng, mục 13.8). **Không có migration**: loại lịch lưu dạng chữ trong cột `Kind` của bảng `EquipmentInspectionSchedules`, `EquipmentInspectionRecords` (thêm ở mục 5.22), giá trị mới là `CompulsoryInsurance`, `VoluntaryInsurance`. Không cần cấu hình thêm, không có vai trò mới.

Sau khi cài, Phòng HCQT (hoặc người quản lý xe):

1. Lập hồ sơ các xe nếu chưa có (loại nhóm **HCQT**, ví dụ `OTO` Xe ô tô, `XM` Xe máy; mục 5.23).
2. Ở **Kiểm định, bảo hiểm** → **Thêm lịch**: chọn các xe, loại **Bảo hiểm bắt buộc** (và **Bảo hiểm tự nguyện** nếu xe có mua), thời hạn (tháng), ngày hết hạn theo giấy chứng nhận đang có. Đăng kiểm xe ô tô vẫn là loại **Kiểm định**.
3. Khi mua bảo hiểm mới: bấm **Ghi gia hạn** ở dòng lịch hoặc thẻ **Kiểm định, bảo hiểm** trên hồ sơ xe.

### 5.25. Nghỉ phép năm (quyết định 78)

Menu mới **Nghỉ phép** (hướng dẫn sử dụng, mục 14; từ quyết định 81a là các mục nghỉ phép trong menu **Chấm công, nghỉ phép**, mục 5.30): nhân viên làm đơn nghỉ phép năm bằng tài khoản của mình, Ban phụ trách khoa/phòng, Phòng Điều dưỡng (đơn của điều dưỡng trưởng, kỹ thuật viên trưởng), Phòng TCCB, Giám đốc duyệt theo cấp; Phòng TCCB ghi hồ sơ nhân viên, chốt số phép năm, xuất Đơn xin nghỉ phép năm ra Excel theo mẫu (tên đơn vị lấy từ **Quản trị → Cấu hình hệ thống**, như PDF phiếu). **Có migration `AddLeaveRequests`**: chỉ thêm 4 bảng (`EmployeeProfiles`, `LeaveEntitlements`, `LeaveRequests`, `LeaveRequestEntries`) và sequence `LeaveRequestNumbers` (số đơn `NP-<năm>-<số thứ tự>`), không sửa, không xóa dữ liệu cũ.

Quyền mới (nhóm **Nghỉ phép** ở *Vai trò và quyền*): `leave.request` (làm đơn của mình), `leave.approve` (Ban phụ trách khoa/phòng duyệt đơn của khoa/phòng mình), `leave.nursing` (Phòng Điều dưỡng), `leave.manage` (Phòng TCCB), `leave.director` (Giám đốc). Hai vai trò hệ thống mới **Phòng TCCB (nghỉ phép)** (`leave.request`, `leave.manage`) và **Giám đốc (nghỉ phép)** (`leave.request`, `leave.director`) tự tạo khi khởi động. Cài đặt mới thì các vai trò nhân viên có sẵn `leave.request`, **Trưởng khoa** có `leave.approve`, **Phòng Điều dưỡng** có `leave.nursing`; **máy đã cài thì vai trò có sẵn giữ nguyên quyền**, quản trị thêm tay như bước dưới.

Sau khi cài, quản trị (mục 8.3 của hướng dẫn sử dụng):

1. *Vai trò và quyền*: thêm quyền **Làm đơn nghỉ phép năm của mình** (`leave.request`) cho mọi vai trò của nhân viên (Bác sĩ, Điều dưỡng, Tiếp đón, Trưởng khoa, các vai trò phòng ban…; không thêm cho Kiosk, màn hình theo dõi); thêm **Ban phụ trách khoa/phòng: duyệt đơn nghỉ phép của khoa/phòng** (`leave.approve`) cho **Trưởng khoa** (và vai trò của phó khoa nếu phó khoa cũng duyệt); thêm `leave.nursing` cho **Phòng Điều dưỡng**.
2. *Người dùng*: gán **Phòng TCCB (nghỉ phép)** cho cán bộ Phòng TCCB, **Giám đốc (nghỉ phép)** cho Giám đốc (và người được ủy quyền duyệt khi Giám đốc vắng). Mỗi nhân viên phải có **khoa/phòng chính** đúng (Ban phụ trách của khoa/phòng đó duyệt đơn).
3. Phòng TCCB mở **Chấm công, nghỉ phép → Phép năm**, ghi hồ sơ từng người (mã nhân viên, vị trí, chức vụ, ngày vào làm, số ngày phép cơ bản, đối tượng duyệt: lãnh đạo khoa/phòng, Ban Giám đốc, điều dưỡng trưởng, kỹ thuật viên trưởng), chốt số phép năm khi cần (phép năm trước chuyển sang…). Chưa ghi hồ sơ thì phần mềm tạm tính 12 ngày, duyệt theo cấp viên chức, người lao động.

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** bốn bảng nghỉ phép (sổ của Phòng TCCB, không chứa dữ liệu người bệnh); đơn làm thử thì người làm đơn hoặc Phòng TCCB **Hủy đơn** trên phần mềm.

### 5.26. Truy cập theo mạng: nhân viên chỉ dùng trong bệnh viện (quyết định 80)

Quản trị khai báo các **dải địa chỉ mạng của bệnh viện** và bật giới hạn ở **Quản trị → Cấu hình hệ thống**, thẻ **Truy cập từ ngoài bệnh viện** (hướng dẫn sử dụng, mục 8.8). Khi bật, tài khoản không có quyền `access.remote` (*Dùng phần mềm từ ngoài mạng bệnh viện*) chỉ đăng nhập, làm mới phiên và thao tác được từ máy có địa chỉ trong các dải đó; ở ngoài thì API trả `403` mã `auth.outside_network` và giao diện về trang đăng nhập, báo lý do. Tài khoản có quyền này dùng được từ bất cứ đâu. Không bị giới hạn: trang người bệnh ký qua mã QR (người bệnh dùng 4G được), các trang không cần đăng nhập, `/health`. **Không có migration**: cấu hình lưu ở bảng `SystemSettings` (`NetworkAccess.Networks`, `NetworkAccess.Enabled`, `NetworkAccess.UpdatedBy`). **Mặc định tắt**: cài gói không thay đổi gì cho tới khi quản trị bật.

Quyền mới `access.remote` (nhóm **Hệ thống**) và vai trò hệ thống mới **Truy cập từ ngoài bệnh viện** (mã `REMOTE_ACCESS`, chỉ có quyền này) tự tạo khi khởi động, để gán thêm cho từng người. Vai trò **Quản trị hệ thống** có mọi quyền **trừ** `access.remote`: tài khoản quản trị cần dùng từ ngoài thì cũng gán thêm vai trò này. Tài khoản còn phải đổi mật khẩu lần đầu chưa có quyền nào nên lần đăng nhập đầu phải ở trong bệnh viện. Riêng tài khoản đơn vị gửi mẫu (quyết định 118, mục 5.54) là người ngoài bệnh viện nên đăng nhập lần đầu và đổi mật khẩu tạm từ ngoài được.

**Điều kiện: máy chủ phải thấy đúng địa chỉ máy người dùng.** Phần mềm so địa chỉ máy người dùng mà IIS (ARR) chuyển tới API trong header `X-Forwarded-For`:

1. IIS Manager → tên máy chủ → **Application Request Routing Cache** → **Server Proxy Settings**: đánh dấu **Preserve client IP in the following header**, ô bên cạnh ghi `X-Forwarded-For` (thường đã đánh dấu sẵn), bấm **Apply**. Hoặc chạy PowerShell quản trị:

   ```powershell
   Import-Module WebAdministration
   Set-WebConfigurationProperty -pspath 'MACHINE/WEBROOT/APPHOST' -filter 'system.webServer/proxy' -name 'xForwardedForHeaderName' -value 'X-Forwarded-For'
   ```

2. Site API chỉ binding `127.0.0.1` (mục 5.2), không mở cổng API ra mạng: nếu mở, người ngoài gửi thẳng tới API tự ghi `X-Forwarded-For` giả được địa chỉ trong bệnh viện.
3. Kiểm tra trên một máy tính trong bệnh viện: đăng nhập quản trị, mở **Cấu hình hệ thống**, dòng **Máy bạn đang dùng** phải là địa chỉ của máy đó (so với `ipconfig`). Thấy `127.0.0.1` hoặc `::1` thì IIS chưa chuyển địa chỉ (xem lại bước 1), phần mềm không cho bật.
4. Kiểm tra từ ngoài: trên điện thoại dùng 4G (tắt Wi-Fi), đăng nhập quản trị, mở **Cấu hình hệ thống**: **Máy bạn đang dùng** phải là địa chỉ Internet của nhà mạng, không phải địa chỉ trong bệnh viện. Thấy địa chỉ trong bệnh viện (ví dụ địa chỉ của tường lửa, thiết bị cân bằng tải đặt trước IIS) thì mọi người từ Internet đều bị coi là ở trong bệnh viện: **chưa bật giới hạn**, báo để điều chỉnh cấu hình reverse proxy.

**Bật giới hạn** (quản trị, trên máy tính trong bệnh viện):

1. Liệt kê các dải mạng bệnh viện dùng: mạng máy tính các khoa, **Wi-Fi nội bộ**, mạng của **kiosk**, **màn hình theo dõi** tại khoa; mạng VPN nếu người dùng VPN được coi là ở trong bệnh viện. Mỗi dòng một dải (`192.168.0.0/16`, `10.10.5.0/24`) hoặc một máy (`10.10.5.7`); tối đa 20 dải. Không nhập `127.x.x.x`, `::1`, `0.0.0.0/0` (phần mềm báo lỗi).
2. *Người dùng*: gán vai trò **Truy cập từ ngoài bệnh viện** cho người được dùng từ ngoài (lãnh đạo, quản lý theo dõi, giám sát, quản trị nếu cần). Muốn cả một nhóm thì thêm quyền `access.remote` cho vai trò của nhóm ở *Vai trò và quyền*.
3. *Cấu hình hệ thống* → **Truy cập từ ngoài bệnh viện**: nhập các dải, bật công tắc, bấm **Lưu cấu hình truy cập** → **Bật giới hạn**. Phần mềm chỉ cho bật khi máy đang dùng thuộc các dải vừa nhập.
4. Thử: điện thoại dùng 4G đăng nhập tài khoản nhân viên (không có vai trò trên) phải bị báo **Đang ở ngoài mạng của bệnh viện**; chuyển sang Wi-Fi bệnh viện thì đăng nhập được; tài khoản có vai trò **Truy cập từ ngoài bệnh viện** đăng nhập được từ 4G.

Nhật ký hệ thống: mỗi lần lưu ghi *Settings.NetworkAccessUpdated* (bật/tắt, các dải trước và sau, địa chỉ máy lưu); đăng nhập bị từ chối vì ở ngoài ghi *Đăng nhập thất bại* lý do `outside_network`, cột IP là địa chỉ máy. Từ ngoài, tài khoản không được dùng từ ngoài không bị kiểm tra mật khẩu, không bị tính lần sai: người ngoài dò mật khẩu không khóa được tài khoản của nhân viên.

**Tắt khẩn cấp bằng SQL** (ví dụ khai báo sai dải mà không còn tài khoản quản trị nào vào được): trên máy chủ SQL chạy

```sql
-- UAT: USE ConsentManagement_UAT;
USE ConsentManagement;
DELETE FROM dbo.SystemSettings WHERE [Key] = N'NetworkAccess.Enabled';
```

API thấy thay đổi sau tối đa 5 giây, không cần khởi động lại; các dải vẫn giữ để sửa rồi bật lại. Cách này không ghi nhật ký *Settings.NetworkAccessUpdated*: ghi vào biên bản vận hành.

### 5.27. Hướng dẫn sử dụng trong phần mềm: trang Hỗ trợ (quyết định 79)

Menu mới **Hỗ trợ** (cuối menu, nhóm *Hệ thống*) (hướng dẫn sử dụng, mục 1.7): mở hướng dẫn sử dụng ngay trong phần mềm, có mục lục và tìm không dấu. Ai đăng nhập cũng mở được (trừ tài khoản kiosk, màn hình theo dõi). Từ quyết định 122, trang chỉ hiện phần, mục hướng dẫn của tính năng tài khoản được cấp quyền (cùng quyền với menu; phần chung và câu hỏi thường gặp mọi tài khoản của bệnh viện đều đọc được, kể cả tài khoản chưa được gán vai trò công việc). Không có migration, không thêm quyền, không cần cấu hình.

Hướng dẫn đóng gói cùng giao diện lúc build: chữ nằm trong file JavaScript của trang Hỗ trợ (chỉ tải khi mở trang), ảnh ở thư mục `ConsentWeb\huong-dan-su-dung\` (gần 200 ảnh PNG, khoảng 24 MB). IIS phục vụ ảnh như file tĩnh, không sửa `web.config`; lệnh `robocopy … /MIR` khi cài gói chép thư mục này cùng các file khác. Quy trình *Gói triển khai IIS* dừng nếu bản build thiếu ảnh hướng dẫn. Cài bản mới thì hướng dẫn cũng mới theo.

Docker (hình thức B, mục 6): `docker compose` đưa thư mục `docs` vào lúc build ảnh `web` (`additional_contexts`, cần Docker Compose 2.17 trở lên), nên trên máy chủ Docker cần có thư mục `docs` cạnh `backend`, `frontend`, `deploy`. Build riêng thư mục `frontend` (không có `docs`) thì trang Hỗ trợ báo *Bản cài này chưa kèm hướng dẫn sử dụng*, các trang khác không ảnh hưởng.

Sửa hướng dẫn: sửa `docs/huong-dan-su-dung.md` và ảnh trong `docs/huong-dan-su-dung/` rồi đóng gói lại. Đổi số mục thì sửa bảng trang → mục trong `frontend/src/features/help/helpTopics.ts` và quyền đọc phần, mục trong `frontend/src/features/help/helpAccess.ts`; test tự động báo mục không còn trong hướng dẫn, trang mới chưa có mục, phần mới chưa có quyền đọc, người mở được trang mà không đọc được mục của trang.

### 5.28. Trang thiết bị: loại thiết bị ghi lịch cần theo dõi, nhắc gần hạn, đến hạn, hết hạn (quyết định 82)

Loại thiết bị có thêm ô **Cần theo dõi (kiểm định, bảo hiểm)**: chỉ thiết bị thuộc loại đã đánh dấu mới lập được lịch loại đó; thiết bị cần mà chưa có lịch hiện ở **Kiểm định, bảo hiểm** → **Chưa lập lịch** (thiết bị đã thanh lý không tính, lịch tạm ngưng tính là đã lập). Lịch đang theo dõi chia mức theo hạn: **Gần hạn** (trong số ngày **Nhắc kiểm định, bảo hiểm trước**, mặc định 30), **Đến hạn** (trong số ngày của tham số mới **Báo đến hạn trước**, mặc định 7, kể cả hôm nay), **Hết hạn** (đã qua hạn; trước đây gọi là Quá hạn). Ô số liệu, dải nhắc ở trang Tổng quan, Dashboard theo các mức này; số lịch chưa lập chỉ nhắc ở trang Tổng quan của phòng quản lý thiết bị (hướng dẫn sử dụng, mục 13.7, 13.8).

**Có migration `EquipmentTypeInspectionKinds`**: thêm cột `InspectionKinds` (`varchar(200)`, không rỗng, mặc định chuỗi rỗng) vào bảng `EquipmentTypes` rồi ghi sẵn cho mỗi loại các loại lịch mà thiết bị của loại đó đang có trong `EquipmentInspectionSchedules` (kể cả lịch tạm ngưng; theo thứ tự `Verification`, `Calibration`, `RadiationSafety`, `CompulsoryInsurance`, `VoluntaryInsurance`, cách nhau dấu phẩy). Nhờ vậy lịch cũ vẫn theo dõi, nhắc như trước, lập thêm lịch cho loại đã có lịch không bị chặn; loại chưa có lịch nào để trống. Không xóa, không sửa dữ liệu khác. Tham số mới lưu ở bảng `SystemSettings` (khóa `Equipment.InspectionDueDays`), chưa lưu thì dùng 7 (không nhiều hơn số ngày nhắc trước). Không có quyền, vai trò mới, không cần cấu hình thêm.

Sau khi cài, phòng quản lý thiết bị (Phòng CNTT, Phòng VT-TBYT, Phòng HCQT):

1. **Trang thiết bị** → **Danh mục và tham số** → **Loại thiết bị**: xem cột **Cần theo dõi** (đã ghi sẵn theo lịch đang có); **Sửa** để đánh dấu thêm cho loại cần mà chưa có lịch nào, ví dụ máy X-quang: Kiểm định, Kiểm xạ; bơm tiêm điện, monitor: Hiệu chuẩn; thang máy: Kiểm định; xe máy: Bảo hiểm bắt buộc; xe ô tô: Kiểm định, Bảo hiểm bắt buộc, Bảo hiểm tự nguyện.
2. Thẻ **Tham số tài sản**: kiểm tra **Nhắc kiểm định, bảo hiểm trước** (Gần hạn, mặc định 30) và **Báo đến hạn trước** (Đến hạn, mặc định 7), sửa theo quy định của bệnh viện rồi **Lưu tham số**.
3. **Kiểm định, bảo hiểm** → **Chưa lập lịch**: bấm **Lập lịch** ở từng dòng, nhập hạn theo giấy chứng nhận đang có. Thiết bị không cần (máy dự phòng cất kho lâu ngày) thì lập lịch rồi tạm ngưng theo dõi.

### 5.29. Gói cài không có file .exe (quyết định 83)

Trình duyệt chặn tải gói 123 ("Tệp này chứa phần mềm độc hại hoặc bắt nguồn từ một trang web đáng ngờ"). Lý do: gói có file `.exe` chưa ký số và mỗi gói sinh file `.exe` mới (`efbundle.exe`, `Consent.Api.exe`, `PatientInfo.Api.exe`). Từ gói 124, gói không còn file `.exe` nào:

- Thư mục `ConsentApi`, `PatientInfoApi` không có `Consent.Api.exe`, `PatientInfo.Api.exe` (đóng gói với `UseAppHost=false`). IIS vẫn chạy như cũ vì `web.config` gọi `dotnet .\Consent.Api.dll`, không gọi file `.exe`. Chép đè bằng `robocopy … /MIR` sẽ xóa file `.exe` cũ trong thư mục ứng dụng; việc này không ảnh hưởng gì.
- Cập nhật lược đồ CSDL bằng `cap-nhat-csdl.ps1` chạy `cap-nhat-csdl.sql` (mục 4.2), thay `efbundle.exe`. `cap-nhat-moi-truong.ps1` (mục 5.10) tự chạy; cài tay thì chạy:

  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File C:\Setup\goi-<mã>\cap-nhat-csdl.ps1
  ```

  Kết quả đúng: các dòng `Đã chạy migration …` rồi `Xong: CSDL đã cập nhật.` Gói không có migration mới thì in `CSDL đã có đủ migration của gói này, không cần cập nhật. Xong.`
  Gói 124–131: Windows PowerShell 5.1 báo `Join-Path : Cannot bind argument to parameter 'Path' because it is an empty string` và dừng ngay, chưa đổi gì trong CSDL. Lý do: script tính đường dẫn mặc định của `cap-nhat-csdl.sql` trong phần khai báo tham số, nơi PowerShell 5.1 gọi bằng `-File` để trống `$PSScriptRoot`. Với các gói này, thêm `-FileSql C:\Setup\goi-<mã>\cap-nhat-csdl.sql` vào cuối lệnh (tương tự `-Goi C:\Setup\goi-<mã>` cho `xem-phien-ban.ps1`). Các gói sau gói 131 đã sửa: đường dẫn mặc định tính trong thân script, test `DeployScriptTests` chặn dùng `$PSScriptRoot`, `$PSCommandPath`, `$MyInvocation` trong phần tham số và file thiếu BOM UTF-8.
- Quy trình đóng gói báo lỗi, không tạo gói, nếu gói có file `.exe`.
- Chương trình điểm chỉ trên kiosk (quyết định 130, thư mục `KioskFingerprintHelper\` của gói) cũng không có file `.exe` (`UseAppHost=false`): tác vụ Task Scheduler `\BTH-DOP\DiemChi` chạy `%ProgramFiles%\dotnet\dotnet.exe` với `KioskFingerprint.Helper.dll` trong `%ProgramFiles%\BTH-DOP\DiemChi` (mục 9b). Vì vậy kiosk cần cài .NET Runtime 10 và ASP.NET Core Runtime 10 bản x64 vào đúng `C:\Program Files\dotnet`.
- Không đổi chức năng, không có migration mới. Kết quả cập nhật CSDL như `efbundle.exe`: cùng các migration, cùng lược đồ (test `MigrationScriptTests` so lược đồ hai cách trên SQL Server thật).

### 5.30. Chấm công (quyết định 81a)

Menu **Nghỉ phép** đổi thành **Chấm công, nghỉ phép** (hướng dẫn sử dụng, mục 14, 15): các mục nghỉ phép giữ đường dẫn cũ, thêm **Công của tôi** (nhân viên xem công, xác nhận công hằng ngày, đề nghị sửa công), **Bảng chấm công** (người chấm công khoa/phòng ghi công theo nửa ngày, gửi Phòng TCCB; Phòng TCCB duyệt, trả lại), **Tổng hợp chấm công**, **Danh mục chấm công** (Phòng TCCB: ký hiệu, ngày lễ, kỳ chấm công), xuất Excel theo mẫu bảng chấm công (tên đơn vị lấy từ **Quản trị → Cấu hình hệ thống**).

**Có migration `AddAttendance`**: chỉ thêm 7 bảng (`AttendanceSymbols` có sẵn 33 ký hiệu theo bảng ký hiệu của bệnh viện, `AttendanceHolidays`, `AttendanceSheets`, `AttendanceSheetMembers`, `AttendanceMarks`, `AttendanceConfirmations`, `AttendanceCorrections`), không sửa, không xóa dữ liệu cũ. Tham số mới `Attendance.PeriodStartDay` (ngày bắt đầu kỳ, mặc định 21: kỳ tháng 10 từ 21/09 đến 20/10) lưu ở cấu hình hệ thống, Phòng TCCB đổi ở **Danh mục chấm công → Kỳ chấm công**.

Quyền mới (nhóm **Chấm công** ở *Vai trò và quyền*): `attendance.self` (công của mình, xác nhận, đề nghị sửa), `attendance.department` (người chấm công: bảng chấm công của các khoa/phòng của mình, duyệt đề nghị sửa công, gửi Phòng TCCB), `attendance.manage` (Phòng TCCB: mọi khoa, duyệt, trả lại, danh mục, xuất toàn viện). Hai vai trò hệ thống mới tự tạo khi khởi động: **Phòng TCCB (chấm công)** (`attendance.self`, `attendance.manage`, `leave.request`) và **Người chấm công khoa/phòng** (`attendance.self`, `attendance.department`). Cài đặt mới thì vai trò nhân viên có sẵn `attendance.self` (vai trò có `leave.request` cũng có `attendance.self`), **Trưởng khoa** có `attendance.department`; **máy đã cài thì vai trò có sẵn giữ nguyên quyền**, quản trị thêm tay như bước dưới.

Sau khi cài, quản trị (mục 8.3 của hướng dẫn sử dụng):

1. *Vai trò và quyền*: thêm **Xem công của mình, xác nhận công hằng ngày, đề nghị sửa công** (`attendance.self`) cho mọi vai trò của nhân viên (như `leave.request`; không thêm cho Kiosk, màn hình theo dõi); thêm `attendance.department` cho **Trưởng khoa** nếu trưởng khoa chấm công.
2. *Người dùng*: gán **Người chấm công khoa/phòng** cho người được khoa phân công chấm công (khoa/phòng chính hoặc khoa/phòng thêm của tài khoản là khoa được chấm), **Phòng TCCB (chấm công)** cho cán bộ Phòng TCCB. Mỗi nhân viên phải có **khoa/phòng chính** đúng: bảng chấm công của khoa lấy nhân viên theo khoa/phòng chính.
3. Phòng TCCB mở **Chấm công, nghỉ phép → Danh mục chấm công**: xem lại 33 ký hiệu (cột tổng được tính vào), khai báo **ngày lễ** của năm, kiểm tra **kỳ chấm công** (21).

Quy tắc cần biết: ngày nghỉ phép năm đã duyệt (mục 5.25) là ô **P** khóa, không chấm công được; đơn có nửa ngày lẻ thì nửa ngày đó là P buổi sáng, không khóa. Bảng đã gửi khoa chỉ xem; bảng Phòng TCCB đã duyệt khóa và giữ số liệu lúc duyệt; trả lại khoa phải ghi lý do. File Excel: cột tổng là công thức COUNTIF theo nhóm ký hiệu của danh mục (B1, BL tính nghỉ bù; T16 tính trực ca 1, 2; ĐH tính hưởng lương thời gian và phụ cấp độc hại), Excel tự tính lại khi mở; mỗi khoa một khối, khoa sau sang trang in mới; in A3 ngang.

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** bảy bảng chấm công (sổ của khoa và Phòng TCCB, không chứa dữ liệu người bệnh); bảng chấm công thử thì người chấm công ghi lại trên phần mềm.

Chưa có ở phiên bản này (làm ở các phần sau của quyết định 81): làm thêm giờ; trang TH1, TH2 (thu nhập tăng thêm) của mẫu. Giờ vào, giờ ra: mục 5.31. Lịch trực: mục 5.35.

### 5.31. Điểm danh vào/ra (quyết định 81b)

Menu **Chấm công, nghỉ phép** thêm (hướng dẫn sử dụng, mục 15.5–15.8): **Điểm danh** (nhân viên, trên điện thoại), **Theo dõi điểm danh** (người chấm công khoa/phòng, Phòng TCCB), **Cài đặt điểm danh** (Phòng TCCB); trang **màn hình mã QR** đặt tại khoa (`/man-hinh-diem-danh`). Nhân viên điểm danh bằng cách quét mã QR trên màn hình của khoa hoặc bấm **Điểm danh** trên điện thoại. Hai điều kiện chặn điểm danh hộ: điện thoại phải dùng **mạng của bệnh viện** (các dải ở mục 5.26) và phải là **điện thoại đã đăng ký**, được Phòng TCCB duyệt (mỗi người một điện thoại). Từ **ngày áp dụng** do Phòng TCCB chọn, bảng chấm công điền sẵn công theo điểm danh; trước ngày đó điểm danh chỉ ghi lại để làm quen, bảng chấm công điền như mục 5.30.

**Có migration `AddAttendancePunches`**: chỉ thêm 6 bảng (`AttendanceCampuses` có sẵn **Cơ sở 1**: sáng 07:30–11:30, chiều 13:30–17:00, cho phép trễ, sớm 5 phút; `AttendanceDepartmentRules`, `AttendanceExemptions`, `AttendanceDevices`, `AttendancePunches`, `AttendanceExplanations`), không sửa, không xóa dữ liệu cũ. Tham số mới `Attendance.PunchFromDate` (ngày áp dụng; chưa có là chưa tính công theo điểm danh) lưu ở cấu hình hệ thống, Phòng TCCB chọn ở **Cài đặt điểm danh → Ngày áp dụng**.

Quyền mới `attendance.station` (*Màn hình điểm danh tại khoa/phòng: chỉ hiện mã QR điểm danh*) và vai trò hệ thống mới **Màn hình điểm danh** (mã `ATTENDANCE_STATION`, chỉ có quyền này) tự tạo khi khởi động. Điểm danh, đăng ký điện thoại dùng quyền `attendance.self` có từ mục 5.30; theo dõi dùng `attendance.department`; cài đặt, duyệt điện thoại dùng `attendance.manage`.

**Điều kiện trước khi dùng:**

1. **Dải mạng của bệnh viện có cả Wi-Fi nhân viên dùng** (mục 5.26, *Cấu hình hệ thống → Truy cập từ ngoài bệnh viện*). Chỉ cần nhập các dải, **không bắt buộc bật giới hạn** truy cập theo mạng: điểm danh luôn kiểm tra dải mạng. Chưa nhập dải nào thì không ai điểm danh, đăng ký điện thoại được (trang **Điểm danh** báo *Phần mềm chưa khai báo dải mạng của bệnh viện nên chưa điểm danh được*).
2. Máy chủ thấy đúng địa chỉ của điện thoại: làm đủ bước 1–4 mục 5.26. Thử: điện thoại dùng Wi-Fi bệnh viện mở trang **Điểm danh** phải hiện **Đang dùng mạng của bệnh viện**; tắt Wi-Fi, dùng 4G phải hiện **Chưa dùng mạng của bệnh viện**. Wi-Fi đi ra ngoài qua tường lửa rồi mới vào lại máy chủ (máy chủ thấy địa chỉ Internet của bệnh viện) thì nhập địa chỉ đó: khi ấy mọi máy ra Internet qua địa chỉ này đều được tính là trong bệnh viện.
3. Phần mềm chạy **HTTPS** (mục 5.3): camera điện thoại chỉ mở được trên trang HTTPS.

**Màn hình mã QR tại khoa/phòng** (máy tính bảng, TV hoặc máy tính có màn hình đặt ở chỗ nhân viên đi qua):

- **Tài khoản:** *Quản trị → Người dùng → Thêm*, ví dụ `diemdanh.noi`. **Khoa** là khoa đặt màn hình (mã QR của khoa này; nhân viên khoa khác quét cũng được, lượt điểm danh ghi nơi quét). Chọn **chỉ vai trò Màn hình điểm danh**, đặt mật khẩu mạnh. Lần đầu đăng nhập phải đổi mật khẩu; sau đó đăng nhập trang nào cũng tự mở màn hình mã QR. Tài khoản này không xem, không sửa được dữ liệu nào khác; danh sách nhân viên của bảng chấm công không có tài khoản này.
- Máy màn hình dùng mạng của bệnh viện. Nếu đã bật giới hạn truy cập theo mạng (mục 5.26), tài khoản màn hình không cần quyền `access.remote`.
- **Mở trình duyệt toàn màn hình khi bật máy:** như màn hình theo dõi KQNC (mục 5.14), lối tắt trong `shell:startup`, đích:

  ```text
  "C:\Program Files\Google\Chrome\Application\chrome.exe" --kiosk "https://<địa chỉ phần mềm>/man-hinh-diem-danh" --no-first-run --disable-features=TranslateUI
  ```

  Không cần cờ âm thanh. Tắt chế độ ngủ, tắt màn hình của máy (*Settings → System → Power*).
- Mã QR đổi mỗi 30 giây, máy chủ nhận mã trong 2 phút (chụp ảnh mã gửi người khác thì hết hạn nhanh). Màn hình ghi **Mã đổi sau … giây**. Mất mạng quá 90 giây thì màn hình ẩn mã, báo **Mất kết nối với máy chủ**, tự hiện lại khi có mạng. Phiên đăng nhập tự gia hạn khi máy chạy; máy tắt quá 12 giờ thì bật lại phải đăng nhập lại.
- Muốn thoát tài khoản màn hình: bấm **Thoát tài khoản màn hình** ở cuối trang.
- **Mẫu mã QR** (quyết định 84, mẫu 9 "Khung thẻ" bệnh viện chọn): khung thẻ trắng viền xanh ngọc, dải **ĐIỂM DANH**, mã mức sửa lỗi cao nhất (H), ở giữa là logo bệnh viện tải lên ở *Cấu hình hệ thống → Logo bệnh viện* (chưa có logo thì dấu chữ thập trắng đặc). Không cần cấu hình thêm. Sau khi tải hoặc đổi logo, thử quét mã bằng nút **Quét mã QR tại khoa** trên trang **Điểm danh** và bằng camera của vài điện thoại (Android, iPhone). Logo có hình vuông hoặc vòng lồng nhau (vòng đậm, vòng sáng, lõi đậm) dễ bị máy đọc nhận nhầm là ô định vị ở góc mã: bộ đọc trong trang **Điểm danh** đã tự đọc lại được trường hợp này, camera của một số điện thoại đời cũ có thể không đọc được, khi đó nhân viên dùng nút **Quét mã QR tại khoa**.

**Sau khi cài, Phòng TCCB** (tài khoản có vai trò **Phòng TCCB (chấm công)**), mở **Chấm công, nghỉ phép → Cài đặt điểm danh** (hướng dẫn sử dụng, mục 15.8):

1. **Cơ sở, giờ làm việc:** sửa **Cơ sở 1** theo giờ thật, thêm **Cơ sở 2** với giờ của cơ sở 2 (giờ vào, ra buổi sáng, buổi chiều; số phút cho phép trễ, sớm).
2. **Khoa/phòng:** chọn cơ sở của từng khoa/phòng (chưa chọn là cơ sở đầu tiên) và thứ Bảy: **Không làm thứ Bảy**, **Làm sáng thứ Bảy**, **Làm cả ngày thứ Bảy** (giờ như ngày thường). Đi trễ, về sớm tính theo cơ sở của **khoa/phòng chính** của nhân viên, không theo nơi quét mã.
3. **Miễn điểm danh:** thêm người không phải điểm danh (ngày làm việc mặc định X như mục 5.30).
4. Báo nhân viên đăng ký điện thoại: trên điện thoại dùng Wi-Fi bệnh viện, đăng nhập, mở **Điểm danh**, bấm **Đăng ký điện thoại này**. Phòng TCCB duyệt ở thẻ **Duyệt điện thoại** (đối chiếu tên người, tên điện thoại; không duyệt phải ghi lý do).
5. Cho nhân viên điểm danh thử vài ngày (chưa chọn ngày áp dụng), người chấm công xem **Theo dõi điểm danh**.
6. **Ngày áp dụng:** chọn ngày bắt đầu tính công theo điểm danh (hôm nay hoặc sau), **Lưu**. Từ ngày này, bảng chấm công điền sẵn: buổi có mặt theo giờ vào (lần điểm danh đầu), giờ ra (lần cuối) là **X**; không điểm danh, hoặc chỉ điểm danh một lần, để trống (nhân viên **Đề nghị sửa**, người chấm công duyệt); ngày nghỉ phép đã duyệt vẫn **P**; người chấm công vẫn ghi các ký hiệu khác, ký hiệu trực như mục 5.30. Đi trễ, về sớm quá số phút cho phép vẫn tính công nhưng nhân viên phải giải trình, người chấm công của khoa chấp nhận hoặc không; bảng chấm công có cột **Điểm danh** đếm số ngày trễ, sớm chưa được chấp nhận và số ngày thiếu điểm danh.

Lưu ý vận hành:

- Mã thiết bị lưu trong trình duyệt của điện thoại. Xóa dữ liệu trình duyệt, đổi trình duyệt, đổi điện thoại thì đăng ký lại và chờ Phòng TCCB duyệt; điện thoại cũ đã duyệt vẫn dùng được đến khi điện thoại mới được duyệt (duyệt điện thoại mới thì điện thoại cũ tự bị gỡ). Mất điện thoại: Phòng TCCB bấm **Gỡ** ở thẻ **Duyệt điện thoại**.
- Hai điều kiện trên chặn điểm danh từ ngoài bệnh viện và điểm danh trên điện thoại của người khác; không chặn được trường hợp một người cầm điện thoại, biết mật khẩu của người khác và đứng trong bệnh viện. Máy chấm công vân tay, khuôn mặt (làm sau) chặn được trường hợp này.
- Lượt điểm danh không sửa, không xóa được; quên điểm danh thì **Đề nghị sửa** công như mục 5.30. Bấm lại trong 1 phút không ghi thêm lượt.
- Nhật ký hệ thống ghi thêm, sửa cơ sở, khoa/phòng, miễn điểm danh, ngày áp dụng, đăng ký, duyệt, gỡ điện thoại, giải trình (mã thiết bị chỉ lưu dạng băm SHA-256 và bị che trong nhật ký); lượt điểm danh là sổ riêng (giờ, cách điểm danh, khoa quét mã, điện thoại, địa chỉ mạng).
- Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** sáu bảng điểm danh (không chứa dữ liệu người bệnh).

Chưa có ở phiên bản này: nhận lượt điểm danh từ **máy chấm công vân tay, khuôn mặt** (bệnh viện gửi hãng, mẫu máy và một file xuất mẫu từ máy thì làm), làm thêm giờ, trang TH1, TH2. Lịch trực: mục 5.35.

### 5.32. Phòng họp (quyết định 85a)

Menu mới **Phòng họp** (hướng dẫn sử dụng, mục 16): **Cuộc họp của tôi**, **Lịch phòng họp** (mọi nhân viên), **Duyệt đặt phòng**, **Phòng họp và nhóm mời** (Phòng HCQT). Nhân viên tạo cuộc họp, đặt phòng (Phòng HCQT duyệt), mời từng người, cả khoa/phòng, nhóm đặt sẵn hoặc vai trò; người được mời trả lời tham dự, vắng (ghi lý do) hoặc đề nghị cử người dự thay (chủ trì hoặc thư ký duyệt); họp mở cho mọi người tự đăng ký; họp định kỳ lặp hằng tuần, hằng tháng (tối đa một năm, 53 buổi); họp kín ẩn tên, nội dung với người không có tên. Thông báo trong phần mềm: số việc cần chú ý trên menu, dải nhắc ở trang **Tổng quan** (cập nhật mỗi phút); chưa gửi e-mail, tin nhắn.

**Có migration `AddMeetings`**: chỉ thêm 5 bảng (`MeetingRooms`, `MeetingGroups`, `MeetingGroupMembers`, `Meetings`, `MeetingInvitees`), không sửa, không xóa dữ liệu cũ. Không có tham số cấu hình mới.

Quyền mới (nhóm **Phòng họp** ở *Vai trò và quyền*): `meetings.use` (*Tạo cuộc họp, đặt phòng họp, mời dự họp, trả lời lời mời, đăng ký họp mở, xem lịch phòng họp*), `meetings.manage` (*Phòng HCQT: danh mục phòng họp, duyệt đặt phòng, thu hồi phòng, nhóm mời dự họp*). Vai trò hệ thống mới **Phòng HCQT (phòng họp)** (mã `MEETING_ROOMS`: `meetings.use`, `meetings.manage`, `leave.request`, `attendance.self`) tự tạo khi khởi động. Cài đặt mới thì vai trò nhân viên có sẵn `meetings.use` (vai trò có `leave.request` và `attendance.self` cũng có `meetings.use`); **máy đã cài thì vai trò có sẵn giữ nguyên quyền**, quản trị thêm tay như bước dưới.

Sau khi cài, quản trị (mục 8.3 của hướng dẫn sử dụng):

1. *Vai trò và quyền*: thêm **Tạo cuộc họp, đặt phòng họp…** (`meetings.use`) cho mọi vai trò của nhân viên (như `leave.request`; không thêm cho Kiosk, màn hình theo dõi, màn hình điểm danh). Chỉ người có vai trò mang quyền này mới chọn được làm chủ trì, thư ký, người được mời, người dự thay; **Mời theo vai trò** chỉ liệt kê vai trò có quyền này.
2. *Người dùng*: gán **Phòng HCQT (phòng họp)** cho cán bộ Phòng HCQT quản lý phòng họp. Mỗi nhân viên cần **khoa/phòng chính** đúng: **Mời cả khoa/phòng** mời theo khoa/phòng chính.
3. Phòng HCQT mở **Phòng họp → Phòng họp và nhóm mời**: thêm các phòng họp (tên, vị trí, số chỗ, thiết bị) và các nhóm mời hay dùng (Ban Giám đốc, các hội đồng).

Quy tắc cần biết: đặt phòng chờ Phòng HCQT duyệt; một phòng chỉ giữ cho một cuộc họp trong cùng khoảng giờ (đặt phòng chờ duyệt cũng giữ phòng để tránh đặt trùng; không duyệt, hủy họp thì trả phòng); không duyệt, thu hồi phòng, hủy họp, báo vắng, không đồng ý người dự thay phải ghi lý do; đổi giờ, đổi phòng thì đặt phòng chờ duyệt lại và người có tên thấy dấu **Có thay đổi**. Người tổ chức và thư ký sửa, hủy, mời thêm; chủ trì và thư ký duyệt người dự thay; cuộc họp đã kết thúc, đã hủy thì không sửa được. Phòng HCQT xem được cuộc họp để duyệt phòng nhưng không thấy tên, nội dung, danh sách người của họp kín.

Nhật ký hệ thống ghi thêm, sửa phòng họp, nhóm mời, cuộc họp và danh sách người được mời (trả lời, người dự thay, duyệt phòng). Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** năm bảng phòng họp (không chứa dữ liệu người bệnh); cuộc họp thử thì người tổ chức hủy trên phần mềm.

Điểm danh họp: mục 5.33 (quyết định 85b).

### 5.33. Điểm danh họp (quyết định 85b)

Điểm danh mở **15 phút trước giờ họp** (đến giờ kết thúc với cách quét mã; thư ký ghi trên danh sách được cả sau đó). Đến sau giờ họp quá số phút của cuộc họp (ô **Tính đi trễ sau (phút)** trên biểu mẫu cuộc họp, mặc định 10, từ 0 đến 60) là đi trễ. Ba cách điểm danh (hướng dẫn sử dụng, mục 16.7–16.9):

- **Mã QR của cuộc họp**, đổi mỗi 30 giây (máy chủ nhận mã trong 2 phút, như mã điểm danh tại khoa): hiện trên **màn hình tại phòng họp** (tài khoản vai trò **Màn hình phòng họp** Phòng HCQT gán cho phòng) hoặc **máy chiếu** (người tổ chức, thư ký mở trang mã từ trang của cuộc họp). Người dự quét bằng **điện thoại đã đăng ký, đã duyệt** điểm danh vào/ra (mục 5.31), **đang dùng mạng của bệnh viện** (các dải mạng ở *Cấu hình hệ thống*, thẻ *Truy cập từ ngoài bệnh viện*). Họp mời mà người quét không có tên thì báo "báo thư ký"; họp mở thì tự đăng ký (còn chỗ).
- **Mã cá nhân** trên điện thoại của người dự (trang **Phòng họp → Điểm danh họp**, đổi mỗi 30 giây): người tổ chức, thư ký quét bằng camera trên trang của cuộc họp; người chưa có tên trong họp mời được thêm vào danh sách.
- **Thư ký điểm danh trên danh sách**: có mặt (giờ đến), vắng (ghi chú), chưa điểm danh.

**Có migration `AddMeetingCheckIn`**: chỉ thêm cột (`Meetings.LateAfterMinutes` mặc định 10; `MeetingRooms.ScreenUserId` và chỉ mục không trùng; `MeetingInvitees.Attendance`, `CheckedInAtUtc`, `CheckInMethod`, `AttendanceByName`, `AttendanceNote`, `AttendanceUpdatedAtUtc`), không sửa, không xóa dữ liệu cũ. Không có tham số cấu hình mới.

Quyền mới `meetings.screen` (*Màn hình phòng họp: chỉ hiện mã QR điểm danh của cuộc họp đang diễn ra tại phòng*, nhóm **Phòng họp**) và vai trò hệ thống mới **Màn hình phòng họp** (mã `MEETING_SCREEN`, chỉ có quyền này) tự tạo khi khởi động. Tài khoản màn hình phòng họp không phải nhân viên: không có trên bảng chấm công, không chọn được làm người dự họp.

Cài màn hình tại một phòng họp (làm cho từng phòng có máy tính bảng hoặc TV):

1. Quản trị: **Quản trị → Người dùng → Thêm**, ví dụ tên đăng nhập `manhinh.phonghopa`, họ tên *Màn hình Phòng họp A*, **chỉ chọn vai trò Màn hình phòng họp**, đặt mật khẩu mạnh.
2. Phòng HCQT: **Phòng họp → Phòng họp và nhóm mời**, bấm **Sửa** ở phòng đó, chọn **Tài khoản màn hình tại phòng** là tài khoản vừa tạo, bấm **Lưu** (mỗi tài khoản chỉ gán cho một phòng; đổi màn hình thì bỏ gán ở phòng cũ trước).
3. Trên máy màn hình (dùng mạng bệnh viện): mở phần mềm, đăng nhập tài khoản đó, đổi mật khẩu lần đầu; phần mềm tự mở **màn hình phòng họp** (`/man-hinh-phong-hop`). Muốn tự mở toàn màn hình khi bật máy: lối tắt trong thư mục khởi động (`Win + R` → `shell:startup`), đích:

   ```text
   "C:\Program Files\Google\Chrome\Application\chrome.exe" --kiosk "https://<địa chỉ phần mềm>/man-hinh-phong-hop" --no-first-run --disable-features=TranslateUI
   ```

   Tắt chế độ ngủ, tắt màn hình của máy. Tài khoản chưa gán phòng thì màn hình báo *Tài khoản màn hình chưa gán cho phòng họp nào*.

Quy tắc cần biết: mã QR và mã cá nhân tính bằng khóa chỉ mục mù của cấu hình (như mã điểm danh tại khoa; đổi khóa thì mã đang hiện hết hiệu lực ngay); điểm danh chỉ đổi dòng của người dự nên nhiều người quét cùng lúc không phải quét lại; người tổ chức, chủ trì, thư ký thấy điểm danh của mọi người, người dự chỉ thấy của mình; đã có mặt thì không báo vắng, không cử người thay; đã báo vắng mà vẫn đến thì điểm danh bình thường (thành tham dự). Điểm danh ghi người ghi và lúc ghi trên dòng của người dự (không ghi thêm vào nhật ký hệ thống từng lượt quét). Màn hình phòng họp chỉ hiện cuộc họp **đã duyệt phòng**; hai cuộc họp liền nhau thì hiện cuộc họp đang diễn ra cho đến giờ kết thúc, rồi mới hiện mã của cuộc họp sau.

Chốt điểm danh, danh sách dự họp, biên bản, giao việc sau họp: mục 5.34 (quyết định 85c).

### 5.34. Sau họp: chốt điểm danh, biên bản, giao việc (quyết định 85c)

Trang của cuộc họp thêm thẻ **Biên bản cuộc họp** (kèm file đính kèm), **Việc sau họp** và các nút chốt, in, xuất trên thẻ **Điểm danh**; menu **Phòng họp** thêm **Việc sau họp** (hướng dẫn sử dụng, mục 16.10–16.12):

- **Chốt điểm danh**: người tổ chức, thư ký chốt sau giờ kết thúc. Người chưa điểm danh thành **Vắng** (ghi chú *Không điểm danh*, hoặc lý do đã báo vắng); sau khi chốt không sửa điểm danh được. Người tổ chức, thư ký hoặc chủ trì **mở lại** (bắt buộc ghi lý do; người đã thành Vắng khi chốt vẫn là Vắng). Người tổ chức, chủ trì, thư ký **in danh sách dự họp** (PDF A4 *DANH SÁCH THÀNH VIÊN DỰ HỌP*, có cột Ký tên, chỗ ký Chủ trì, Thư ký; in được cả trước giờ họp để lấy chữ ký) và **xuất Excel** (giờ đến, đi trễ, cách điểm danh, người ghi, ghi chú).
- **Biên bản**: thư ký (hoặc người tổ chức) ghi nội dung, kết luận từ giờ bắt đầu cuộc họp, lưu nháp, **gửi chủ trì duyệt**; chủ trì **duyệt** hoặc **trả lại** (ghi lý do). Biên bản đã duyệt không sửa được; người có tên trong cuộc họp xem, in được (PDF *BIÊN BẢN CUỘC HỌP*: thời gian, địa điểm, thành phần, nội dung, kết luận, việc giao, tài liệu kèm theo, chỗ ký Thư ký, Chủ trì; đầu trang lấy logo, tên đơn vị ở *Cấu hình hệ thống* như PDF phiếu). Chủ trì **mở lại** biên bản đã duyệt (ghi lý do) để thư ký sửa, gửi duyệt lại.
- **Giao việc**: người tổ chức, chủ trì, thư ký giao việc từ giờ bắt đầu cuộc họp cho một hoặc nhiều người (mỗi người một việc; người trong hoặc ngoài cuộc họp, có quyền `meetings.use`), có **hạn hoàn thành** (từ hôm nay đến 2 năm). Người nhận ghi tiến độ, **báo xong** (bắt buộc ghi kết quả, kèm file); người giao **xác nhận hoàn thành** hoặc **trả lại** (ghi lý do), sửa, **hủy việc** (ghi lý do). Tối đa 300 việc một cuộc họp.
- **File đính kèm** (biên bản tối đa 20 file, mỗi việc 10 file): PDF, Word, Excel, PowerPoint (cả `.doc`, `.xls`, `.ppt`), ảnh JPG, PNG; mỗi file tối đa 10 MB. Máy chủ kiểm tra cả đuôi tên file và phần đầu nội dung (file chạy được, file đổi đuôi bị từ chối). Trình duyệt gửi file theo từng phần 768 KB nên **không cần nâng giới hạn kích thước yêu cầu của IIS**.
- **Số trên menu, dải nhắc trang Tổng quan** thêm: cuộc họp đã kết thúc trong 14 ngày chưa chốt điểm danh (người tổ chức, thư ký), biên bản chờ duyệt (chủ trì), việc của tôi mới giao chưa xem, sắp đến hạn (2 ngày) hoặc quá hạn, việc đã báo xong chờ tôi xác nhận.

**Có migration `AddMeetingMinutesAndTasks`**: thêm 5 cột vào `Meetings` (`AttendanceLockedAtUtc`, `AttendanceLockedByName`, `AttendanceReopenNote`, `AttendanceReopenedAtUtc`, `AttendanceReopenedByName`) và 6 bảng (`MeetingMinutes`, `MeetingTasks`, `MeetingTaskEvents`, `MeetingFiles`, `MeetingUploads`, `MeetingUploadChunks`), không sửa, không xóa dữ liệu cũ. Không có quyền, vai trò, tham số cấu hình mới (dùng `meetings.use` của mục 5.32); không phải làm thêm bước nào sau khi cài.

Nội dung file đính kèm **lưu mã hóa** (AES-256-GCM, như PDF phiếu) trong thư mục `Storage__DocumentsPath`, không lưu trong CSDL; sao lưu thư mục này như mục 7 là có cả file của cuộc họp. Phần file đang tải dở lưu tạm trong bảng `MeetingUploadChunks` (mỗi người tối đa 5 file tải dở cùng lúc; phần tải dở quá 1 ngày tự xóa khi có người tải file mới). **Bỏ file** chỉ gỡ file khỏi biên bản hoặc việc; file mã hóa vẫn nằm trong thư mục tài liệu (thư mục này chỉ thêm, không xóa, như PDF phiếu) và không mở được trên phần mềm nữa.

Quy tắc cần biết: biên bản, việc, file chỉ người có tên trong cuộc họp, người được giao việc xem được; người dự (không phải người tổ chức, chủ trì, thư ký) xem biên bản và file kèm biên bản khi đã duyệt; người nhận việc không có tên trong cuộc họp chỉ thấy việc của mình và file của việc đó (họp kín: tên cuộc họp là "Họp kín"). Nhật ký hệ thống ghi chốt, mở lại điểm danh, ghi, gửi duyệt, duyệt, trả lại, mở lại biên bản, thêm, bỏ file, giao, sửa, xác nhận, trả lại, hủy việc. Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** sáu bảng mới (không chứa dữ liệu người bệnh) và không xóa file đính kèm cuộc họp (chỉ xóa PDF của phiếu).

### 5.35. Lịch trực (quyết định 81c)

Menu **Chấm công, nghỉ phép** thêm **Lịch trực** (hướng dẫn sử dụng, mục 15.9): khoa/phòng lập lịch trực tháng trên phần mềm, gửi Phòng Kế hoạch tổng hợp (KHTH) duyệt; lịch đã duyệt tự điền vào bảng chấm công; đổi trực qua phần mềm; Phòng KHTH lập thêm lịch trực toàn viện (trực lãnh đạo…), in lịch trực toàn viện trình Giám đốc ký:

- **Lịch của khoa/phòng**: theo tháng dương lịch, mỗi người mỗi ngày một ký hiệu cả ngày lấy từ danh mục ký hiệu chấm công (trực **T**, **N**, **Đ**, **HC**, **T16**; nghỉ bù **B**, **B1**, **BL**). Ký hiệu trực tự đổi theo ngày như bảng chấm công (T thứ Bảy, Chủ nhật thành T1, ngày lễ thành T2). Người lập lịch chọn nhiều ô (giữ Shift, Ctrl), ghi một ký hiệu hoặc điền ca xoay vòng (ví dụ `N, Đ, B1`), thêm người khoa khác trực cùng; gửi Phòng KHTH thì khoa chỉ xem. Phòng KHTH duyệt hoặc trả lại khoa kèm lý do (trả lại được cả lịch đã duyệt). In lịch của khoa (PDF, chỗ ký người lập lịch, trưởng khoa/phòng, Phòng KHTH).
- **Một người không trực hai lịch cùng một ngày**: ô trùng ngày với lịch khác đã duyệt tô đỏ; Phòng KHTH chỉ duyệt được lịch khi hết ô trùng (máy chủ kiểm tra lại lúc duyệt).
- **Lịch toàn viện** (Phòng KHTH): lịch có tên (ví dụ *Trực lãnh đạo*), thêm người ở mọi khoa/phòng, Phòng KHTH lập và duyệt, mở lại để sửa kèm lý do. **Lịch trực toàn viện theo ngày** gộp mọi lịch đã duyệt của tháng: **In PDF** (A4 dọc, tên đơn vị lấy từ **Quản trị → Cấu hình hệ thống**, chỗ ký Phòng Kế hoạch tổng hợp, Giám đốc), **Xuất Excel** (mỗi người mỗi ngày một dòng).
- **Đổi trực**: người có tên trên lịch đã duyệt đề nghị đổi với người cùng lịch (các ngày hai người khác ký hiệu, tối đa 31 ngày); người được đề nghị đồng ý; Phòng KHTH duyệt thì hai người đổi ký hiệu của các ngày đó trên lịch, bảng chấm công đổi theo. Lịch bị trả lại thì đề nghị đổi trực còn chờ của lịch đó tự hủy.
- **Bảng chấm công** (mục 5.30): lịch đã duyệt điền cả hai buổi của ngày vào bảng của khoa/phòng chính của từng người, kể cả ngày trực ở lịch khoa khác hoặc lịch toàn viện; ô người chấm công ghi tay và ngày nghỉ phép đã duyệt vẫn được giữ. Bảng chấm công Phòng TCCB **đã duyệt giữ số liệu lúc duyệt**: đổi lịch trực sau đó không đổi bảng đã duyệt (Phòng TCCB trả lại bảng thì bảng lấy theo lịch mới).
- **Số trên menu Lịch trực**: đề nghị đổi trực chờ tôi đồng ý; với Phòng KHTH thêm lịch của khoa chờ duyệt, đổi trực chờ duyệt.

**Có migration `AddDutyRosters`**: chỉ thêm 5 bảng (`DutyRosters`, `DutyRosterMembers`, `DutyRosterEntries`, `DutySwapRequests`, `DutySwapItems`), không sửa, không xóa dữ liệu cũ; cài xong CSDL có 43 migration. Không có tham số cấu hình mới.

Quyền mới (nhóm **Chấm công** ở *Vai trò và quyền*): `duty.plan` (*Lập lịch trực của khoa/phòng, gửi Phòng KHTH duyệt*), `duty.approve` (*Phòng KHTH: duyệt, trả lại lịch trực mọi khoa; lập lịch trực toàn viện; duyệt đổi trực*). Hai vai trò hệ thống mới tự tạo khi khởi động: **Phòng KHTH (lịch trực)** (`duty.approve`, `attendance.self`, `leave.request`, `meetings.use`) và **Người lập lịch trực khoa/phòng** (`duty.plan`, `attendance.self`). Cài đặt mới thì **Trưởng khoa** có sẵn `duty.plan`; **máy đã cài thì vai trò có sẵn giữ nguyên quyền**, quản trị thêm tay như bước dưới. Nhân viên xem lịch đã duyệt, lịch của tôi, đề nghị đổi trực bằng quyền `attendance.self` đã có (mục 5.30), không phải thêm quyền.

Sau khi cài, quản trị (mục 8.3 của hướng dẫn sử dụng):

1. *Vai trò và quyền*: mở vai trò **Trưởng khoa**, thêm **Lập lịch trực của khoa/phòng, gửi Phòng KHTH duyệt** (`duty.plan`), lưu.
2. *Người dùng*: gán thêm **Phòng KHTH (lịch trực)** cho cán bộ Phòng KHTH duyệt lịch trực; gán thêm **Người lập lịch trực khoa/phòng** cho người được trưởng khoa giao lập lịch (giữ các vai trò đang có của tài khoản). Người lập lịch lập được lịch cho khoa/phòng chính và các khoa/phòng thêm của tài khoản; lịch mới có sẵn nhân viên có **khoa/phòng chính** là khoa đó.
3. Phòng TCCB kiểm tra **ngày lễ** của năm ở **Danh mục chấm công** (ký hiệu trực đổi sang biến thể ngày lễ theo danh sách này).

Quy tắc cần biết: lịch trực đọc thẳng khi mở bảng chấm công (không chép sang bảng), nên lịch được duyệt, trả lại, đổi trực thì bảng chấm công chưa duyệt đổi theo ngay. Mỗi lần ghi ô, phần mềm kiểm tra mọi ô: có ô sai ký hiệu, sai ngày, người không có trên lịch thì không ghi ô nào; một lần ghi tối đa 5.000 ô; một lịch tối đa 500 người. Lịch đang lập (chưa gửi, hoặc đã bị trả lại) chưa từng có đề nghị đổi trực thì xóa được. Nhật ký hệ thống ghi lập, sửa (mỗi lần ghi ô, thêm, bỏ, sắp người), gửi, duyệt, trả lại, xóa lịch và các bước của đề nghị đổi trực; mỗi ô lưu người ghi, lúc ghi.

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** năm bảng lịch trực (sổ của khoa và Phòng KHTH, không chứa dữ liệu người bệnh); lịch lập thử thì người lập lịch xóa khi lịch đang lập (lịch đã gửi, đã duyệt thì Phòng KHTH trả lại trước).

Chưa có ở phiên bản này (làm ở các phần sau của quyết định 81): làm thêm giờ; trang TH1, TH2 (thu nhập tăng thêm) của mẫu bảng chấm công.

### 5.36. Dashboard điểm danh (quyết định 89)

Trang **Chấm công, nghỉ phép → Theo dõi điểm danh** có thêm thẻ **Dashboard**, mở sẵn khi vào trang (hướng dẫn sử dụng, mục 15.7); bảng điểm danh cũ chuyển sang thẻ **Bảng điểm danh**, giữ nguyên.

- **Số liệu trong ngày**, tính theo khoa/phòng chính của nhân viên: phải điểm danh, đã vào, đi trễ, về sớm, chưa điểm danh (kèm số người chưa đến giờ làm), vắng có lý do, tỉ lệ có mặt = đã vào ÷ (phải điểm danh − vắng có lý do). **Vắng có lý do** lấy từ ba nguồn: đơn nghỉ phép đã duyệt, lịch trực đã duyệt, ký hiệu người chấm công ghi trên bảng chấm công của khoa/phòng chính (ký hiệu làm việc như X không tính).
- **Toàn viện** (Phòng TCCB, Ban Giám đốc): ô tổng và bảng các khoa/phòng, bấm tên khoa/phòng xem chi tiết. **Một khoa/phòng**: nhân viên theo nhóm, bấm ô số liệu để lọc; giải trình chờ duyệt (người chấm công, Trưởng khoa, Phòng TCCB). Cả hai có xu hướng 7 ngày (hai biểu đồ nhỏ) và nhật ký điểm danh mới nhất ở trên (300 lượt mới nhất).
- **Hôm nay tự cập nhật mỗi 15 giây** (xu hướng 7 ngày mỗi 60 giây); ngày đã qua không tự cập nhật; không chọn được ngày tương lai. Không có nút xuất Excel.

**Không có migration**, không có tham số cấu hình mới; Dashboard chỉ đọc các bảng đang có (điểm danh, bảng chấm công, nghỉ phép, lịch trực), không ghi thêm dữ liệu. Mỗi trình duyệt đang mở Dashboard của hôm nay gọi máy chủ 4 lần mỗi phút; thẻ Bảng điểm danh, trang khác, ngày đã qua không gọi.

Quyền mới (nhóm **Chấm công** ở *Vai trò và quyền*): `attendance.overview` (*Ban Giám đốc: xem dashboard chấm công toàn viện và từng khoa/phòng*). Vai trò hệ thống mới tự tạo khi khởi động: **Ban Giám đốc (chấm công)** (`attendance.overview`, `attendance.self`, `leave.request`, `meetings.use`): chỉ xem Dashboard, không xem bảng điểm danh, bảng chấm công, không duyệt giải trình. Người chấm công, Trưởng khoa (`attendance.department`), Phòng TCCB (`attendance.manage`) xem Dashboard bằng quyền đang có, không cần thêm.

Sau khi cài, quản trị (mục 8.1, 8.3 của hướng dẫn sử dụng):

1. *Người dùng*: mở tài khoản của từng thành viên Ban Giám đốc cần xem, gán thêm vai trò **Ban Giám đốc (chấm công)** (giữ các vai trò đang có, ví dụ **Giám đốc (nghỉ phép)**), lưu.
2. Người đó đăng xuất, đăng nhập lại; mở **Chấm công, nghỉ phép → Theo dõi điểm danh**: Dashboard mở sẵn **Toàn viện**, không có thẻ Bảng điểm danh.

### 5.37. Làm thêm giờ (quyết định 81d); Bảng điểm danh ghi vắng có lý do (quyết định 90)

Menu **Chấm công, nghỉ phép** thêm **Làm thêm giờ** (hướng dẫn sử dụng, mục 15.10): khoa/phòng lập đề nghị làm thêm giờ trên phần mềm, Trưởng khoa duyệt; giờ được tính lấy thẳng từ điểm danh; cuối kỳ khoa in bảng tổng hợp có chỗ ký, Phòng TCCB, Ban Giám đốc xem toàn viện. Phần mềm chỉ tính giờ; Phòng TCCB, Phòng TCKT tính tiền.

- **Lập đề nghị** (người chấm công của khoa/phòng, quyền `attendance.department` đã có): một lần lập cho nhiều người cùng một khoảng giờ (giờ kết thúc trước giờ bắt đầu là qua đêm), nội dung công việc, hình thức **Thanh toán** hoặc **Nghỉ bù**. Lập trước khi làm; việc đột xuất lập sau (ghi *Lập sau*) đến khi khoa gửi bảng chấm công của kỳ cho Phòng TCCB. Người đã có đề nghị chờ duyệt, đã duyệt trùng giờ thì không lập thêm được.
- **Duyệt**: Trưởng khoa duyệt là xong (không qua Phòng TCCB); không duyệt phải ghi lý do; duyệt nhiều đề nghị một lần được. Làm thêm giờ của Trưởng khoa, và của khoa/phòng chưa có tài khoản Trưởng khoa, do Ban Giám đốc duyệt; không ai duyệt đề nghị của chính mình.
- **Khóa theo bảng chấm công** của kỳ: lập, hủy khi bảng còn ở khoa; duyệt đến khi Phòng TCCB duyệt bảng; Phòng TCCB trả lại bảng thì mở lại.
- **Cảnh báo, không chặn**: vượt mức (mặc định 4 giờ mỗi ngày thường, 12 giờ mỗi ngày nghỉ hằng tuần, lễ, Tết, 40 giờ mỗi kỳ chấm công, 200 giờ mỗi năm; Phòng TCCB đổi ở thẻ **Mức cảnh báo**) vẫn lập, duyệt được, người duyệt phải ghi lý do; người có lịch trực đã duyệt trùng ngày hiện chữ đỏ lúc lập và lúc duyệt; trùng giờ hành chính cũng được báo.
- **Giờ được tính** = khoảng đã duyệt giao với thời gian có mặt (lần điểm danh đầu đến lần cuối), làm tròn xuống 15 phút mỗi lần; cả ngày không điểm danh hoặc chỉ một lần điểm danh thì không có giờ (kể cả người miễn điểm danh, kể cả trước ngày áp dụng điểm danh ở mục 5.31). Tách ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết (theo lịch làm việc của khoa/phòng lập đề nghị và danh mục ngày lễ), ban ngày, ban đêm (22 giờ đến 6 giờ sáng).
- **Bảng tổng hợp** theo khoa/phòng và kỳ chấm công: mỗi người một dòng, giờ thanh toán theo loại (tách ban ngày, ban đêm), giờ nghỉ bù riêng, số thập phân (2,75 là 2 giờ 45 phút); chỉ gồm đề nghị đã duyệt. **In PDF** (một khoa/phòng, A4 ngang, tên đơn vị lấy từ **Quản trị → Cấu hình hệ thống**, chỗ ký Người lập, Trưởng khoa, Phòng TCCB, Giám đốc), **Xuất Excel** (khoa/phòng cùng khung bản in; toàn viện là bảng dữ liệu có cột khoa/phòng), **Excel chi tiết từng lần**.
- **Công của tôi** có thêm thẻ **Làm thêm giờ của tôi** (nhân viên dùng quyền `attendance.self` đã có). Số trên menu **Làm thêm giờ**: đề nghị chờ tôi duyệt.

**Quyết định 90**: thẻ **Bảng điểm danh** ở **Theo dõi điểm danh** (mục 5.36) ghi **Vắng có lý do** kèm lý do (nghỉ phép, trực, nghỉ bù, ký hiệu khoa ghi trên bảng chấm công của khoa/phòng chính) thay cho *Chưa điểm danh*, cùng cách tính với Dashboard. Không cần thao tác gì.

**Có migration `AddOvertimeRequests`**: chỉ thêm 1 bảng (`OvertimeRequests`), không sửa, không xóa dữ liệu cũ; cài xong CSDL có 44 migration. Mức cảnh báo lưu trong tham số chấm công (bảng tham số hệ thống đang có; chưa lưu thì dùng mặc định); không có tham số cấu hình (`appsettings`) mới.

Quyền mới (nhóm **Chấm công** ở *Vai trò và quyền*): `overtime.approve` (*Trưởng khoa: duyệt đề nghị làm thêm giờ của nhân viên khoa/phòng (làm thêm giờ của Trưởng khoa do Ban Giám đốc duyệt)*), `overtime.director` (*Ban Giám đốc: duyệt làm thêm giờ của Trưởng khoa, khoa/phòng chưa có Trưởng khoa; xem làm thêm giờ mọi khoa/phòng*). Cài đặt mới thì **Trưởng khoa** có sẵn `overtime.approve`, **Ban Giám đốc (chấm công)** có sẵn `overtime.director`; **máy đã cài thì vai trò có sẵn giữ nguyên quyền**, quản trị thêm tay như bước dưới. Phòng TCCB xem mọi khoa/phòng, đặt mức cảnh báo bằng `attendance.manage` đã có.

**Ai là Trưởng khoa của một khoa/phòng**: mọi tài khoản đang sử dụng có vai trò mang quyền `overtime.approve` và có khoa/phòng đó (khoa/phòng chính hoặc khoa/phòng thêm), kể cả tài khoản **Quản trị hệ thống** có khoa/phòng. Mỗi người này duyệt được đề nghị của khoa/phòng đó, và làm thêm giờ của chính họ ở khoa/phòng đó do Ban Giám đốc duyệt. Vì vậy chỉ gán quyền `overtime.approve` cho Trưởng khoa/phòng (hoặc người được giao duyệt thay), không gán cho Phó khoa nếu Phó khoa làm thêm giờ do Trưởng khoa duyệt.

Sau khi cài, quản trị (mục 8.1, 8.3 của hướng dẫn sử dụng):

1. *Vai trò và quyền*: mở vai trò **Trưởng khoa**, thêm **Trưởng khoa: duyệt đề nghị làm thêm giờ của nhân viên khoa/phòng…** (`overtime.approve`), lưu. Mở vai trò **Ban Giám đốc (chấm công)**, thêm **Ban Giám đốc: duyệt làm thêm giờ của Trưởng khoa…** (`overtime.director`), lưu.
2. *Người dùng*: kiểm tra tài khoản Trưởng khoa/phòng có đúng khoa/phòng; thành viên Ban Giám đốc duyệt làm thêm giờ có vai trò **Ban Giám đốc (chấm công)** (mục 5.36). Khoa/phòng không có tài khoản Trưởng khoa thì đề nghị của khoa do Ban Giám đốc duyệt.
3. Phòng TCCB mở **Chấm công, nghỉ phép → Làm thêm giờ**, thẻ **Mức cảnh báo**: kiểm tra bốn mức, sửa nếu bệnh viện quy định khác, bấm **Lưu mức cảnh báo**. Kiểm tra **ngày lễ** của năm ở **Danh mục chấm công** (giờ ngày lễ, Tết tính theo danh sách này).
4. Người dùng đăng xuất, đăng nhập lại để nhận quyền mới (hoặc chờ tối đa 15 phút).

Quy tắc cần biết: một lần lập tối đa 300 người, một lần duyệt tối đa 300 đề nghị; lập bù được từ đầu kỳ chấm công trước, lập trước tối đa 366 ngày. Đề nghị không xóa được, chỉ hủy (giữ lịch sử); mỗi đề nghị lưu người lập, lúc lập, người duyệt, lúc duyệt, lý do, người hủy, lúc hủy (không ghi thêm vào nhật ký hệ thống). Giờ được tính không lưu sẵn mà tính lại từ điểm danh mỗi lần xem, nên lượt điểm danh nhập muộn (ví dụ từ file máy chấm công) được tính ngay; ngày làm thêm còn nhận điểm danh thì giờ ghi *tạm tính*.

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** bảng `OvertimeRequests` (sổ của khoa và Phòng TCCB, không chứa dữ liệu người bệnh); đề nghị lập thử thì khoa hủy khi bảng chấm công còn ở khoa.

Trang TH1, TH2 (thu nhập tăng thêm): mục 5.38.

### 5.38. Thu nhập tăng thêm, trang TH1 và TH2 (quyết định 81e)

Menu **Chấm công, nghỉ phép** thêm **Thu nhập tăng thêm** (hướng dẫn sử dụng, mục 15.11): Phòng TCCB lập bảng của tháng từ các bảng chấm công đã duyệt của mọi khoa/phòng, sửa (có ghi lý do), chốt, xuất Excel và in PDF có chỗ ký; Ban Giám đốc xem và xuất file. Phần mềm chỉ lập danh sách, mức hưởng và số ngày không tính; Phòng TCKT tính tiền.

**Có migration `AddIncomeBonus`**: thêm 4 bảng (`BonusGroups`, `BonusGroupDepartments`, `BonusSheets`, `BonusSheetRows`), thêm 4 cột vào hồ sơ nhân viên (`FinanceCode`, `BonusRate` mặc định 1, `TerminationDate`, `BonusGroupId`) và 1 cột vào ký hiệu chấm công (`FullPeriodBonusRate`; đặt sẵn 50% cho ba ký hiệu TS, DS, H1 nếu có); không sửa, không xóa dữ liệu cũ; cài xong CSDL có 45 migration. Không có tham số cấu hình (`appsettings`) mới, **không có quyền mới**: Phòng TCCB dùng `attendance.manage`, Ban Giám đốc dùng `attendance.overview` (vai trò **Ban Giám đốc (chấm công)**, mục 5.36) đã có.

Việc cần làm sau khi cài (Phòng TCCB, làm một lần):

1. Thẻ **Nhóm**: tạo các nhóm của trang TH1, TH2, chọn khoa/phòng mặc định của từng nhóm, đặt thứ tự in. Khoa/phòng chưa xếp nhóm thì người của khoa nằm ở **Chưa xếp nhóm** cuối trang TH1.
2. Thẻ **Nhân viên**: nhập **Mã TCKT** (từng người, hoặc **Nhập Mã TCKT từ Excel** với hai cột *Mã nhân viên*, *Mã TCKT*; mã nhân viên ghi ở hồ sơ phép năm); đặt **mức hưởng mặc định** cho người không hưởng 100% (ví dụ bác sĩ hợp đồng 70%), **nhóm riêng** cho người xếp khác khoa/phòng, **ngày nghỉ việc** cho người đã nghỉ.
3. *Danh mục chấm công*: kiểm tra ô **Mức hưởng thu nhập tăng thêm khi nghỉ cả kỳ** của các ký hiệu nghỉ thai sản, dưỡng sức, đi học không làm việc (mặc định 50%); sửa nếu bệnh viện quy định khác.
4. Mỗi tháng: sau khi duyệt bảng chấm công của mọi khoa/phòng, mở thẻ **Bảng tháng**, bấm **Lập bảng**, xem lại, **Chốt bảng**, rồi **Xuất Excel** hoặc **In PDF**. File Excel bảng chấm công toàn viện của tháng đã chốt có thêm hai trang TH1, TH2.

Quy tắc cần biết: chỉ lập được khi mọi khoa/phòng cần chấm công (khoa/phòng đã tạo bảng của tháng, hoặc đang dùng và có nhân viên) đã có bảng được Phòng TCCB duyệt; mỗi người một dòng ở khoa/phòng chính; ngày trước ngày vào làm và từ ngày nghỉ việc (chỉ tính ngày làm việc) cộng vào số ngày không tính; lập lại giữ các chỗ đã sửa tay; không chốt được khi có bảng chấm công được duyệt lại sau lần lập; mở chốt phải ghi lý do.

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** bốn bảng trên (sổ của Phòng TCCB, không chứa dữ liệu người bệnh).

Chưa có ở phiên bản này: máy chấm công vân tay, khuôn mặt (làm khi có thông tin máy).

### 5.39. Hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91)

Menu **Quản lý trang thiết bị** thêm **Hao mòn tài sản** (hướng dẫn sử dụng, mục 13.11): Phòng TCKT quản lý bộ quy định hao mòn theo năm áp dụng, nhập nguyên giá và số dư đầu kỳ, tính và chốt hao mòn từng năm, xuất bảng tính hao mòn (Excel, PDF có chỗ ký), sổ tài sản cố định, thẻ tài sản cố định; phòng quản lý thiết bị và lãnh đạo xem. Hồ sơ tài sản thêm thẻ **Hao mòn tài sản**; Dashboard thiết bị thêm hai dòng tài sản đã tính đủ hao mòn còn dùng và sắp hết thời gian sử dụng.

**Có migration `AddDepreciation`**: thêm 7 bảng (`EquipmentDepreciationRegulations`, `EquipmentDepreciationCategories`, `EquipmentDepreciationTypeMappings`, `EquipmentAssetFinances`, `EquipmentAssetCostChanges`, `EquipmentDepreciationPeriods`, `EquipmentDepreciationLines`); không sửa, không xóa dữ liệu cũ; cài xong CSDL có 46 migration. Không có tham số cấu hình (`appsettings`) mới. **Có quyền mới** `equipment.finance` và vai trò hệ thống mới **Phòng TCKT (tài sản)**: API tự tạo vai trò khi khởi động lần đầu sau khi cài. Lần khởi động đó API cũng tạo sẵn bộ quy định **Thông tư 141/2025/TT-BTC** (áp dụng từ năm 2026, tiêu chuẩn tài sản cố định: nguyên giá từ 10.000.000 đồng và thời gian sử dụng từ 1 năm) kèm danh mục loại tài sản theo Phụ lục I của Thông tư và hai loại tài sản cố định vô hình theo quy định của Ủy ban nhân dân cấp tỉnh (5 năm, 20%/năm); nếu CSDL đã có bộ quy định thì không tạo lại.

Việc cần làm sau khi cài (làm một lần):

1. Quản trị hệ thống: *Quản trị → Người dùng*, gán vai trò **Phòng TCKT (tài sản)** cho người của Phòng TCKT. Người đó đăng xuất rồi đăng nhập lại.
2. Phòng TCKT, thẻ **Bộ quy định**: mở bộ *Thông tư 141/2025/TT-BTC*, đối chiếu danh mục loại tài sản (thời gian sử dụng, tỷ lệ) với văn bản đang áp dụng tại đơn vị, sửa nếu khác; ở phần **Gắn loại thiết bị** chọn loại tài sản cố định cho từng loại thiết bị rồi lưu.
3. Thẻ **Nguyên giá, số dư đầu kỳ**: bấm **Tải file số dư**, ghi nguyên giá, năm bắt đầu tính hao mòn và hao mòn lũy kế theo sổ kế toán đến 31/12 năm trước năm tính đầu tiên (ví dụ 31/12/2025), rồi **Nhập từ Excel**. Phần mềm kiểm tra cả file; có lỗi thì không nhập dòng nào.
4. Thẻ **Hao mòn năm**: chọn năm, bấm **Tính hao mòn**, xem lại (các dòng *Thiếu thông tin* phải bổ sung), rồi **Chốt**. Trong năm chưa tính, số trên trang là ước tính.

Quy tắc cần biết: mỗi năm tính theo bộ quy định áp dụng năm đó; năm đã chốt giữ nguyên số và ghi bộ quy định đã dùng; phải chốt năm trước mới tính được năm sau; mở chốt phải ghi lý do và chỉ mở được năm chốt gần nhất khi chưa tính năm sau; bộ quy định đã dùng để chốt năm thì không sửa được. Khi có quy định mới: thêm bộ quy định mới (chép danh mục từ bộ cũ rồi sửa), đặt năm bắt đầu áp dụng; các năm từ đó tính theo bộ mới, tài sản đang dùng dở chuyển tiếp theo cách ghi ở bộ mới (mặc định giá trị còn lại ÷ số năm sử dụng còn lại). Thiết bị dưới tiêu chuẩn tài sản cố định ghi **Công cụ, dụng cụ**, vẫn quản lý trên phần mềm nhưng không tính hao mòn. Phần mềm chưa tính khấu hao (tài sản dùng cho hoạt động kinh doanh, cho thuê, liên doanh liên kết).

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** bảy bảng trên (sổ tài sản của Phòng TCKT, không chứa dữ liệu người bệnh).

### 5.40. Yêu cầu dùng từ ngoài mạng bệnh viện, quản trị duyệt (quyết định 92)

Bổ sung cho mục 5.26. Khi đang giới hạn truy cập theo mạng, người bị chặn ở trang đăng nhập bấm **Gửi yêu cầu dùng từ ngoài**: phần mềm ghi địa chỉ máy (máy chủ thấy, theo `X-Forwarded-For` như mục 5.26) kèm lý do. Quản trị (quyền `settings.manage`) duyệt có thời hạn 1–720 giờ, không duyệt, hoặc thu hồi ở *Cấu hình hệ thống*, thẻ **Yêu cầu dùng từ ngoài bệnh viện** (hướng dẫn sử dụng, mục 8.8). Còn hạn thì đúng tài khoản đó đăng nhập, làm mới phiên và gọi API được từ đúng địa chỉ đó.

**Có migration `AddRemoteAccessRequests`**: thêm 1 bảng `RemoteAccessRequests`; không sửa, không xóa dữ liệu cũ; cài xong CSDL có 47 migration. Không có quyền, vai trò, tham số cấu hình hay thư mục mới. Chưa bật giới hạn ở mục 5.26 thì tính năng này không hiện ra với ai.

Điểm an toàn cần biết:

- Gửi yêu cầu không cần đăng nhập (`POST /api/v1/auth/remote-access-requests`, chung giới hạn tần suất với đăng nhập). Máy chủ chỉ ghi yêu cầu khi tên đăng nhập và mật khẩu đúng, tài khoản còn dùng và không bị khóa; trả lời như nhau trong mọi trường hợp; sai mật khẩu ở đây không tính vào số lần sai. Mỗi tài khoản một yêu cầu chờ duyệt, cả hệ thống tối đa 100 yêu cầu chờ duyệt.
- Quyền gắn với **tài khoản + địa chỉ**. Địa chỉ được duyệt không thêm vào dải mạng của bệnh viện: điểm danh, đăng ký điện thoại điểm danh vẫn chỉ nhận các dải ở mục 5.26.
- Điều kiện ở mục 5.26 vẫn phải đúng: nếu thiết bị đứng trước IIS (tường lửa, cân bằng tải) làm mọi người từ Internet mang cùng một địa chỉ, thì duyệt một yêu cầu là cho tài khoản đó dùng từ mọi nơi. Kiểm tra bước 4 mục 5.26 trước khi dùng tính năng này.
- Duyệt, thu hồi có hiệu lực ngay trên máy chủ đã xử lý; máy chủ đọc lại danh sách còn hạn sau tối đa 5 giây.
- Nhật ký hệ thống: `RemoteAccess.Requested`, `RemoteAccess.RequestFailed` (sai tên hoặc mật khẩu, kèm địa chỉ máy), `RemoteAccess.Approved`, `RemoteAccess.Rejected`, `RemoteAccess.Revoked`.

**Thu hồi khẩn cấp bằng SQL** (mọi quyền dùng từ ngoài đã duyệt, có hiệu lực sau tối đa 5 giây):

```sql
-- UAT: USE ConsentManagement_UAT;
USE ConsentManagement;
UPDATE dbo.RemoteAccessRequests SET ValidUntilUtc = SYSDATETIMEOFFSET() WHERE Status = 1 AND ValidUntilUtc > SYSDATETIMEOFFSET();
```

Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** bảng này (đi theo tài khoản, không chứa dữ liệu người bệnh).

### 5.41. Trình ký văn bản (quyết định 93)

Menu **Trình ký văn bản**: lãnh đạo giao soạn văn bản có hạn, người soạn đính kèm bản thảo và trình ký theo thứ tự người ký, từng người Đồng ý hoặc Trả lại, đính kèm bản đã ký; văn thư ghi số, ban hành (hướng dẫn sử dụng, mục 17). Chưa ký số: bản đã ký là file đính kèm.

**Có migration `AddDocumentSigning`**: thêm 6 bảng `DocRequests`, `DocSteps`, `DocEvents`, `DocFiles`, `DocUploads`, `DocUploadChunks`; không sửa, không xóa dữ liệu cũ; cài xong CSDL có 48 migration. Không có tham số cấu hình hay thư mục mới: file đính kèm lưu mã hóa trong thư mục lưu trữ hiện có (`Storage:DocumentsPath`), nên sao lưu thư mục này như trước.

**Quyền và vai trò mới** (nhóm quyền **Trình ký văn bản**):

| Quyền | Ý nghĩa | Ai có sẵn sau khi cài |
|---|---|---|
| `documents.use` | Soạn, lập hồ sơ, trình ký; ký hồ sơ trình tới mình | Mọi vai trò đang có quyền dùng phòng họp (`meetings.use`): migration tự cấp, kể cả vai trò bệnh viện tự tạo |
| `documents.assign` | Giao nhân viên soạn văn bản | Vai trò **Trưởng khoa** (migration tự cấp), **Lãnh đạo (trình ký văn bản)** |
| `documents.issue` | Văn thư: ghi số, ban hành; xem mọi hồ sơ | Vai trò mới **Văn thư** |
| `documents.monitor` | Xem mọi hồ sơ trình ký | Vai trò mới **Lãnh đạo (trình ký văn bản)** |

Việc cần làm sau khi cài: ở *Quản trị → Người dùng*, gán vai trò **Văn thư** cho người ghi số, ban hành và vai trò **Lãnh đạo (trình ký văn bản)** cho Ban Giám đốc, trưởng phòng cần giao việc, theo dõi. Chưa có ai là Văn thư thì hồ sơ ký xong dừng ở trạng thái *Đã ký duyệt, chờ ban hành*.

Điểm cần biết:

- Người dùng chỉ xem được hồ sơ có tên mình (người giao, người soạn, người ký); hồ sơ khác trả 404. Văn thư và người có `documents.monitor` xem mọi hồ sơ.
- File: PDF, Word, Excel, PowerPoint, ảnh JPG, PNG; tối đa 10 MB mỗi file, 60 file mỗi hồ sơ; tải lên theo từng phần 768 KB nên không cần đổi giới hạn kích thước yêu cầu của IIS. Máy chủ kiểm tra cả đuôi lẫn nội dung đầu file.
- Nhật ký trình ký nằm trong hồ sơ (bảng `DocEvents`), chỉ thêm, không sửa, không xóa qua phần mềm.
- Script xóa dữ liệu chạy thử (mục 5.11) **giữ lại** 6 bảng này (văn bản hành chính, không chứa dữ liệu người bệnh). Muốn xóa hồ sơ trình ký chạy thử thì hủy từng hồ sơ trên phần mềm.

### 5.42. Mã QR điểm danh dùng một lần (quyết định 94)

Mã QR điểm danh đi làm (màn hình tại khoa) và điểm danh họp (màn hình phòng họp, máy chiếu, mã cá nhân) **chỉ dùng được một lần**: người đầu tiên quét được ghi điểm danh, mã đó hết hiệu lực, người quét sau nhận *Mã QR này đã được dùng để điểm danh: quét mã mới đang hiện*. Màn hình đang hiện mã tải mã mỗi giây, nên khoảng 1 giây sau lần quét thành công đã có mã mới. Mã vẫn đổi mỗi 30 giây và máy chủ chỉ nhận mã trong 2 phút như trước.

- Mỗi mã có **số thứ tự trong bước 30 giây** (tham số `n` trong địa chỉ của mã QR, phần thứ năm của mã cá nhân `DDHOP:…`), nằm trong chuỗi ký HMAC bằng khóa chỉ mục mù nên không sửa tay được. Mã cũ không có số thứ tự vẫn đọc được (số thứ tự 0).
- Quét lại khi đã điểm danh (bấm lại trong 1 phút, đã có mặt ở cuộc họp) và quét thất bại (ngoài mạng bệnh viện, điện thoại chưa duyệt, không có tên trong họp mời) **không** làm mất mã đang hiện.
- Đông người cùng điểm danh thì mỗi người chờ mã mới khoảng 1 giây; ai không chờ được thì bấm **Điểm danh** trên điện thoại đã đăng ký (điểm danh đi làm) hoặc nhờ thư ký điểm danh trên danh sách (họp).
- Mỗi màn hình đang hiện mã gửi 1 yêu cầu mỗi giây tới máy chủ (trước đây 1 yêu cầu mỗi 30 giây), rất nhẹ với số màn hình của bệnh viện.

**Có migration `AddAttendanceQrUses`**: thêm 1 bảng `AttendanceQrUses` (loại mã, khoa/cuộc họp/người, bước, số thứ tự, người dùng, giờ) có chỉ mục không trùng `IX_AttendanceQrUses_Kind_ScopeId_Step_Seq` (hai người quét cùng lúc một mã thì chỉ một người được ghi); không sửa, không xóa dữ liệu cũ; cài xong CSDL có 49 migration. Bảng tăng khoảng một dòng mỗi lượt quét thành công, không tự xóa. Không có tham số cấu hình, quyền hay vai trò mới; không phải cài lại màn hình (trang màn hình tự tải bản giao diện mới).

### 5.43. Phòng họp: chọn mọi nhân viên, Bắt đầu / Kết thúc họp, đổi giờ họp (quyết định 95)

- **Chọn người:** ô Chủ trì, Thư ký, Mời từng người tìm trong mọi nhân viên (tài khoản có ít nhất một quyền không phải quyền màn hình: `kiosk.use`, `critical.display`, `attendance.station`, `meetings.screen`), gõ ít nhất 2 ký tự. Nhân viên có tên trong cuộc họp không cần quyền `meetings.use` để xem, trả lời, điểm danh, làm thư ký; tạo cuộc họp, đặt phòng, họp mở, lịch phòng họp vẫn cần `meetings.use`. **Không phải sửa vai trò.**
- **Bắt đầu họp, Kết thúc họp** (thư ký, người tổ chức): đi trễ tính từ lúc bấm Bắt đầu cộng số phút cho phép, chưa bấm thì không ai đi trễ; Kết thúc đặt giờ kết thúc là lúc bấm. Nên dặn thư ký bấm **Bắt đầu họp** khi bắt đầu họp.
- **Đổi giờ họp** (thư ký, người tổ chức, trước khi kết thúc, lý do bắt buộc): giữ trạng thái đặt phòng đã duyệt, vẫn chặn trùng phòng.

**Có migration `AddMeetingStartEnd`**: thêm 7 cột cho phép trống vào bảng `Meetings` (`StartedAtUtc`, `StartedByName`, `EndedAtUtc`, `EndedByName`, `RescheduleNote`, `RescheduledByName`, `RescheduledAtUtc`), rồi ghi `StartedAtUtc = StartsAtUtc` cho các cuộc họp chưa hủy **đã đến giờ** lúc cài, để số phút đi trễ đã ghi không đổi. Không xóa dữ liệu; cài xong CSDL có 50 migration. Không có tham số cấu hình, quyền hay vai trò mới; không phải cài lại màn hình.

### 5.44. Ký số biên bản họp (quyết định 96)

Khi bật, thư ký ký số biên bản bằng chứng thư số của mình lúc **Gửi chủ trì duyệt**, chủ trì ký lúc **Duyệt** (mỗi lần ký nhập serial và mã PIN chứng thư số; hướng dẫn sử dụng mục 16.11). Phần mềm gửi bản PDF biên bản tới dịch vụ ký số EasySign (EasyCA), nhận lại bản đã ký và lưu; **In biên bản** mở bản đã ký số. Mặc định **tắt** (`DigitalSigning__Provider` là `None`): biên bản duyệt như trước.

Biến môi trường của Application Pool `ConsentApi`:

| Biến | Giá trị |
|---|---|
| `DigitalSigning__Provider` | `EasySign` để bật; `None` (hoặc không đặt) để tắt |
| `DigitalSigning__BaseUrl` | Địa chỉ gốc của dịch vụ ký số do nhà cung cấp cấp, dạng `https://<địa chỉ ký số>/`. **Bản demo và bản chính thức chỉ khác nhau ở biến này và tài khoản kết nối** |
| `DigitalSigning__Username`, `DigitalSigning__Password` | Tài khoản kết nối dịch vụ ký số của bệnh viện (nhà cung cấp cấp). Chỉ đặt bằng biến môi trường; không ghi vào `appsettings.json`, không gửi qua chat, email |
| `DigitalSigning__AllowInsecureHttp` | `true` **chỉ** khi thử với bản demo chưa có HTTPS (địa chỉ `http://…`). Mật khẩu kết nối và mã PIN đi trên đường truyền không mã hóa: **không bật khi chạy chính thức** |
| `DigitalSigning__TimeoutSeconds` | Tùy chọn, mặc định 60 (từ 5 đến 300) |

Đặt bằng PowerShell (Run as administrator); mật khẩu nhập ẩn, không ghi ra màn hình:

```powershell
Import-Module WebAdministration
function Set-PoolEnv([string]$Pool, [string]$Name, [string]$Value) {
  $f = "system.applicationHost/applicationPools/add[@name='$Pool']/environmentVariables"
  try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$Name} -ErrorAction Stop } catch { }
  Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -Value @{name=$Name; value=$Value}
}
$user = Read-Host 'Tai khoan ket noi ky so'
$pw = [System.Net.NetworkCredential]::new('', (Read-Host 'Mat khau ket noi ky so' -AsSecureString)).Password
Set-PoolEnv ConsentApi 'DigitalSigning__Provider' 'EasySign'
Set-PoolEnv ConsentApi 'DigitalSigning__BaseUrl' 'https://<địa chỉ ký số>/'
Set-PoolEnv ConsentApi 'DigitalSigning__Username' $user
Set-PoolEnv ConsentApi 'DigitalSigning__Password' $pw
# Chỉ khi thử bản demo địa chỉ http://…:
# Set-PoolEnv ConsentApi 'DigitalSigning__AllowInsecureHttp' 'true'
Restart-WebAppPool ConsentApi
```

**Chuyển từ demo sang chính thức:** đổi `DigitalSigning__BaseUrl` sang địa chỉ chính thức, đặt lại `DigitalSigning__Username`, `DigitalSigning__Password` bằng tài khoản chính thức, bỏ `DigitalSigning__AllowInsecureHttp` (hoặc đặt `false`), rồi `Restart-WebAppPool ConsentApi`. Không phải cài lại gói, không sửa CSDL. Thiếu tài khoản, địa chỉ không phải HTTPS (khi chưa bật `AllowInsecureHttp`) hoặc `Provider` sai thì API dừng khi khởi động (HTTP 500.30); Event Log ghi rõ biến cần sửa (mục 11).

Điểm cần biết:

- Mã PIN chỉ gửi một lần tới dịch vụ ký số khi ký; phần mềm không lưu, không ghi nhật ký. Trình duyệt nhớ serial trên máy cho lần ký sau.
- Khi bật, chỉ **thư ký** cuộc họp gửi duyệt được (vì phải ký bằng chứng thư số của thư ký); người tổ chức không phải thư ký vẫn ghi, lưu nháp được.
- Ký không được (sai PIN, chứng thư số hết hạn hoặc không đúng, dịch vụ không trả lời) thì biên bản giữ nguyên trạng thái, không lưu gì; người dùng sửa rồi ký lại.
- Trả lại hoặc mở lại biên bản thì bỏ bản đã ký; gửi duyệt lại thì thư ký ký lại, duyệt lại thì chủ trì ký lại.
- Biên bản đã duyệt trước khi bật ký số giữ nguyên (không ký bổ sung). Biên bản đang chờ duyệt lúc bật thì khi duyệt chỉ chủ trì ký.
- Máy chủ API phải gọi được tới địa chỉ dịch vụ ký số (mở tường lửa chiều ra nếu cần).
- Chữ ký số đặt vào chỗ ký của thư ký và chủ trì ở cuối biên bản (tọa độ tính bằng điểm PDF từ góc dưới trái trang). **Sau khi bật, ký thử một biên bản trên bản demo và mở file PDF để xem chữ ký nằm đúng chỗ**; nếu lệch thì báo để chỉnh.
- Script xóa dữ liệu chạy thử (mục 5.11) xóa cả bảng `MeetingMinutesSignedFiles` cùng nhóm Sau họp.

**Có migration `AddMeetingMinutesDigitalSigning`**: thêm 4 cột cho phép trống vào bảng `MeetingMinutes` (`SecretarySignedByName`, `SecretarySignedAtUtc`, `ChairSignedByName`, `ChairSignedAtUtc`) và bảng mới `MeetingMinutesSignedFiles` (bản PDF đã ký, tối đa 20 MB mỗi biên bản, và chỗ ký của chủ trì); không sửa, không xóa dữ liệu cũ; cài xong CSDL có 51 migration. Không có quyền hay vai trò mới.

### 5.45. Cài phần mềm lên màn hình chính điện thoại (quyết định 97)

Từ gói này, người dùng có thể cài phần mềm lên màn hình chính điện thoại như một ứng dụng (iPhone: Safari → **Chia sẻ** → **Thêm vào MH chính**; Android: Chrome → **⋮** → **Cài đặt ứng dụng**; hướng dẫn sử dụng mục 1.8). Không có ứng dụng trên App Store, Google Play; không cần cài gì thêm trên máy chủ.

- Giao diện có thêm tệp `manifest.json` và các biểu tượng `icon-192.png`, `icon-512.png`, `icon-maskable-512.png`, `apple-touch-icon.png` (biểu tượng của phần mềm, không phải logo bệnh viện). IIS đã phục vụ tệp `.json` và `.png` sẵn: **không phải sửa `web.config`**.
- **Android chỉ cho cài khi phần mềm chạy bằng `https://`** với chứng chỉ hợp lệ (mục 2a). Chạy bằng `http://` thì vẫn dùng trên trình duyệt được, nhưng không có mục cài.
- Không có service worker, không lưu dữ liệu để dùng ngoại tuyến: điện thoại phải có mạng, dữ liệu bệnh nhân không nằm lại trên máy.
- Trên iPhone, ứng dụng ngoài màn hình chính không dùng chung phiên đăng nhập với Safari: người dùng đăng nhập lại một lần; điện thoại chấm công phải **đăng ký lại trong ứng dụng** và chờ Phòng TCCB duyệt.
- Không đổi cơ sở dữ liệu.

### 5.46. Thông báo đẩy về điện thoại (quyết định 98)

Từ gói này, phần mềm gửi được thông báo có chuông, rung về điện thoại, máy tính của nhân viên (kết quả nguy cấp, phòng họp, nghỉ phép, làm thêm giờ, đổi trực, trình ký văn bản, việc sau họp; hướng dẫn sử dụng mục 1.9). Dùng chuẩn Web Push của trình duyệt: không có ứng dụng riêng, không cần tài khoản Google, Apple của bệnh viện, không mất phí. **Mặc định tắt**: chưa làm các bước dưới thì phần mềm chạy như cũ, thẻ **Thông báo trên điện thoại** báo "Máy chủ chưa bật thông báo đẩy".

**Có migration `AddPushSubscriptions`**: thêm 1 bảng `PushSubscriptions` (máy đã bật thông báo: tài khoản, địa chỉ nhận do dịch vụ thông báo cấp, hai khóa mã hóa của trình duyệt, tên máy, loại nhận); không sửa, không xóa dữ liệu cũ; cài xong CSDL có 52 migration. Không có quyền hay vai trò mới: mọi tài khoản nhân viên tự bật được; tài khoản màn hình, kiosk không bật được.

**Bật thông báo (làm một lần, trên máy chủ API):**

1. **Mở tường lửa ra Internet** cho máy chủ API (chỉ chiều đi, HTTPS cổng 443) tới dịch vụ thông báo của các trình duyệt:

   | Trình duyệt | Tên miền |
   |---|---|
   | Chrome, Android, Samsung Internet | `fcm.googleapis.com` |
   | Safari trên iPhone, iPad, Mac | `web.push.apple.com` (tên miền con của `push.apple.com`) |
   | Firefox | `updates.push.services.mozilla.com` (tên miền con của `push.services.mozilla.com`) |
   | Edge trên Windows | các tên miền con của `notify.windows.com` |

   Máy chủ dùng proxy ra Internet: đặt biến môi trường `HTTPS_PROXY` cho application pool API. Phần mềm **chỉ gửi tới các tên miền này** (cấu hình `WebPush__AllowedHosts__0`, `__1`… để thay danh sách khi cần); điện thoại đăng ký địa chỉ nhận khác thì máy chủ từ chối.

2. **Tạo cặp khóa VAPID** (khóa để dịch vụ thông báo biết thông báo đến từ máy chủ của bệnh viện), trên máy chủ API, PowerShell:

   ```powershell
   cd <thư mục cài API>
   dotnet Consent.Api.dll --tao-khoa-thong-bao
   ```

   Lệnh in ra một dòng `{"publicKey":"…","privateKey":"…"}` rồi thoát (không kết nối CSDL, không chạy web). Giá trị `publicKey` đặt cho `WebPush__PublicKey`, `privateKey` cho `WebPush__PrivateKey` (bước 3). **Khóa bí mật chỉ đặt bằng biến môi trường**, không ghi vào `appsettings.json`, không gửi qua chat, email; cất vào kho mật khẩu của phòng CNTT cùng các khóa ở mục 3. Mỗi môi trường (UAT, Production) **một cặp khóa riêng**.

3. **Đặt 3 biến môi trường** cho application pool của API (cách đặt như mục 3):

   | Biến | Giá trị |
   |---|---|
   | `WebPush__PublicKey` | Dòng khóa công khai vừa tạo |
   | `WebPush__PrivateKey` | Dòng khóa bí mật vừa tạo |
   | `WebPush__Subject` | Địa chỉ liên hệ của phòng CNTT dạng `mailto:<email của phòng CNTT>` hoặc `https://<địa chỉ phần mềm>`; dịch vụ thông báo dùng để liên hệ khi có sự cố |

   Sai định dạng khóa, khóa công khai không khớp khóa bí mật, thiếu `WebPush__Subject` thì API **dừng khi khởi động** và ghi rõ biến cần sửa vào nhật ký.

4. Khởi động lại application pool API. Đăng nhập trên điện thoại, vào **Tài khoản của tôi → Thông báo trên điện thoại → Bật thông báo trên máy này → Gửi thử**. Gửi thử báo "Chưa gửi được" thì máy chủ chưa ra được Internet: kiểm tra tường lửa, proxy (bước 1).

Lưu ý:

- **Phải chạy bằng `https://`** với chứng chỉ hợp lệ (mục 2a): trình duyệt chỉ cho bật thông báo trên trang HTTPS. iPhone phải cài phần mềm lên màn hình chính (mục 5.45) và chạy iOS 16.4 trở lên.
- Nội dung thông báo **mã hóa đầu-cuối** (RFC 8291): Google, Apple chỉ chuyển tiếp, không đọc được. Dù vậy thông báo **không có tên, mã người bệnh, nội dung kết quả**; họp kín không có tên cuộc họp; trình ký chỉ có mã hồ sơ.
- Giao diện có thêm tệp `sw.js` (service worker **chỉ nhận thông báo**: không lưu trang, không lưu dữ liệu, không chặn yêu cầu mạng). Trình duyệt chỉ đăng ký tệp này khi người dùng bấm **Bật thông báo**. IIS đã phục vụ tệp `.js` sẵn: **không phải sửa `web.config`**.
- Gửi chạy nền, không làm chậm thao tác: dịch vụ thông báo chậm, lỗi thì thao tác vẫn lưu bình thường. Máy nhận báo địa chỉ không còn (gỡ ứng dụng, xóa dữ liệu trình duyệt) thì phần mềm tự xóa; lỗi liên tiếp 20 lần cũng tự xóa.
- Đổi cặp khóa VAPID thì mọi máy đã bật phải vào **Tài khoản của tôi** bấm **Bật thông báo trên máy này** lại.
- Tắt thông báo đẩy: xóa hai biến `WebPush__PublicKey`, `WebPush__PrivateKey`, khởi động lại application pool.

### 5.47. Dựng máy chủ ứng dụng Prod mới bằng script (quyết định 99)

Khi đưa Prod lên máy chủ mới (ví dụ mô hình 1 máy ứng dụng + 1 máy SQL Server, UAT giữ nguyên trên máy cũ), script [`dung-may-chu-prod.ps1`](../deploy/iis/dung-may-chu-prod.ps1) trong gói làm thay các bước tay ở mục 5.2, 5.3 và mục 5.46 bước tạo khóa: bật thành phần IIS, cấu hình ARR, tạo thư mục, Application Pool `ConsentApi`/`ConsentWeb` (No Managed Code, AlwaysRunning, không tự tắt, không tự khởi động lại định kỳ), site `ConsentApi` (http `127.0.0.1:5080`) và `ConsentWeb` (https 443, tên miền, SNI, chứng chỉ tìm theo tên miền), biến môi trường của `ConsentApi`. Tên, cổng, thư mục giống môi trường Prod của `cap-nhat-moi-truong.ps1`. **Tên miền là tham số**, script không ghi sẵn tên miền nào.

**Chuẩn bị (làm tay, script kiểm tra và dừng nếu thiếu):**

1. Máy SQL Server: CSDL và tài khoản `consent_app`, `consent_migrator` theo mục 4 (mật khẩu **khác** UAT).
2. Máy ứng dụng: Windows Server, cài theo thứ tự **ASP.NET Core 10 Hosting Bundle**, **URL Rewrite 2.1**, **ARR 3.0** (script tự bật IIS trước; nếu đã cài Hosting Bundle trước khi có IIS thì chạy lại file cài, chọn *Repair*). Nhập chứng chỉ (.pfx) của tên miền vào *Local Computer → Personal*.
3. Tải gói, so mã SHA256 (mục 5.1), giải nén vào `C:\Setup` để lấy script.

**Chạy** (Windows PowerShell, *Run as Administrator*, trong thư mục đã giải nén gói):

```powershell
.\dung-may-chu-prod.ps1 -TenMien <tên miền Prod> -MayChuSql 'tcp:<máy SQL>,1433' -ThuMucPdf D:\ConsentDocuments `
  -NhatKyUat \\<máy UAT>\C$\Apps\lich-su-cai-dat.csv -Goi C:\Setup\goi-trien-khai-iis-<mã commit>.zip -Sha256 <mã SHA256> `
  -EmailLienHe <email phòng CNTT>
```

Script hỏi xác nhận (gõ `DUNG PROD`), rồi:

- **Ba khóa** `Jwt__SigningKey`, `DataProtection__*`: chưa có thì **tạo mới** (bộ sinh số ngẫu nhiên an toàn), hiện **một lần** để chép vào kho mật khẩu và bản niêm phong (mục 3), gõ `DA LUU KHOA` thì xóa màn hình. Đã có thì giữ nguyên; chỉ có một phần thì dừng (không tự tạo khóa có thể làm mất dữ liệu đã mã hóa). Dựng lại máy sau sự cố: thêm `-NhapKhoaCo` để gõ khóa đang dùng.
- **Chuỗi kết nối**: hỏi mật khẩu `consent_app` (không hiện), **kết nối thử** rồi mới lưu; mật khẩu có `;`, `'`, `"` vẫn đúng. Đã có thì giữ, đặt lại bằng `-DatLaiKetNoi`. SQL Server có chứng chỉ do CA tin cậy cấp: thêm `-ChungChiSqlHopLe`.
- **Mật khẩu khởi tạo admin** (cài mới): kiểm tra đúng chính sách mật khẩu của phần mềm (từ 10 ký tự, chữ hoa, chữ thường, số, ký tự đặc biệt, không chứa `admin`).
- Biến không bí mật: `ASPNETCORE_ENVIRONMENT=Production`, `AllowedHosts=<tên miền>;localhost;127.0.0.1`, `ReverseProxy__TrustAllProxies`, `Storage__DocumentsPath`, `Seed__*`. Không đặt `App__EnvironmentLabel` (có sẵn thì dừng).
- Hỏi và kiểm tra hết rồi mới ghi biến: nhập sai, không kết nối được SQL thì chưa đổi biến nào. Không in mật khẩu; không ghi bí mật ra file.
- `-NhatKyUat`: UAT và Prod khác máy nên nhật ký `lich-su-cai-dat.csv` của máy mới chưa có dòng UAT. Script đọc nhật ký máy UAT **trước khi hỏi xác nhận, trước khi đổi gì trên máy**: không đọc được (in lý do của Windows) hoặc không có dòng "cài UAT thành công" của gói này thì dừng ngay; có thì in ngày cài UAT ở phần tóm tắt và chép **đúng dòng đó** vào nhật ký máy mới ở bước 7, để `cap-nhat-moi-truong.ps1` vẫn chặn gói chưa qua UAT. Máy chạy thử vừa chuyển thành UAT phải cài gói này bằng `-MoiTruong UAT -MayRieng` trước (dòng `Prod` cũ trong nhật ký của nó không tính, mục 5.10).
- `-Goi`, `-Sha256`: gọi `cap-nhat-moi-truong.ps1 -MoiTruong Prod` cài gói (hỏi mật khẩu `consent_migrator`, cập nhật CSDL, lần đầu chép `web.config` mẫu). Không truyền thì cài gói sau bằng script đó.
- `-EmailLienHe`: khi đã có `Consent.Api.dll`, tạo cặp khóa thông báo đẩy **riêng cho Prod** (mục 5.46), đặt `WebPush__*`, khởi động lại API. Khóa bí mật không in ra.

Chạy lại script nhiều lần được (phần đã có thì giữ). Cuối script in việc còn làm tay: bản ghi DNS, tường lửa cổng 443, đăng nhập `admin` đổi mật khẩu, nhập tên đơn vị. Sau khi đăng nhập được: `.\dung-may-chu-prod.ps1 -XoaMatKhauKhoiTao` (xóa `Seed__AdminPassword`, khởi động lại API). **Các gói sau** cài bằng `cap-nhat-moi-truong.ps1 -MoiTruong Prod -NhatKyUat <nhật ký của máy UAT>` (mục 5.10, *UAT và Prod ở hai máy khác nhau*, quyết định 120); máy UAT dựng theo bố cục của Prod (ví dụ máy chạy thử chuyển thành UAT) cài bằng `-MoiTruong UAT -MayRieng`, máy UAT có Application Pool `ConsentApi-UAT` cài bằng `-MoiTruong UAT` như cũ.

**Kiểm thử:** `DeployScriptTests` (BOM UTF-8, không dùng `$PSScriptRoot` trong `param()`); các hàm và luồng chạy (cài mới, chạy lại không đổi gì, đổi chứng chỉ, thiếu chứng chỉ, khóa thiếu một phần, nhãn UAT, hủy, SQL lỗi không ghi biến, nhập khóa cũ sai/đúng/trùng, thiếu phần cài tay, tham số sai, chép nhật ký UAT, gọi cài gói, khóa thông báo đẩy, xóa mật khẩu khởi tạo) kiểm tra bằng PowerShell 7 với IIS giả lập: 90 kiểm tra đạt, thử làm hỏng mã 14/14 bị bắt. Quyết định 120: 14 kiểm tra `-NhatKyUat` (đọc nhật ký UAT trước khi đổi gì; dòng `Prod`, dòng lỗi không tính; không đọc được thì có lý do; chạy lại không chép trùng), thử làm hỏng mã 7 chỗ: 6 bị bắt, 1 không đổi hành vi. Script viết cho Windows PowerShell 5.1; lần chạy đầu trên máy thật vẫn cần người theo dõi.

### 5.48. Nơi lưu PDF phiếu trong EMR theo mẫu phiếu (đã bỏ)

Quyết định 113 bỏ việc gửi PDF phiếu lên EMR của HIS (hủy quyết định 101 và 111): không còn trang *Mẫu phiếu → Lưu trữ EMR*, không cần hai câu truy vấn danh mục EMR. Thay bằng xuất PDF ra thư mục (mục 5.51). Dọn cấu hình cũ theo mục 5.51.

### 5.49. PatientInfoApi đọc view trên CSDL chung thay vì bảng HIS (quyết định 102)

Khi bệnh viện tạo **view** trên một CSDL chung (CSDL trung gian cho các phần mềm, view đọc sang CSDL HIS) để phần mềm không đọc thẳng bảng HIS, **không cần sửa phần mềm**. Chuỗi kết nối và mọi câu truy vấn của `PatientInfoApi` (mục 5.5, 5.8, 5.9, 5.48) đều là biến môi trường của Application Pool. Chỉ cần:
- trỏ `PatientInfo__ConnectionString` sang CSDL chung;
- đổi tên bảng trong các câu truy vấn thành tên view.

Script [`doi-sang-view.ps1`](../deploy/iis/doi-sang-view.ps1) trong gói làm cả hai việc:
- **Tìm view:** với mỗi bảng sau `FROM`/`JOIN`, tìm theo thứ tự:
  1. tham số `-GanTay`;
  2. view hoặc synonym **cùng tên**;
  3. `V_`, `VW_`, `V` + tên bảng;
  4. tên bảng + `_V`, `_VIEW`.

  CTE và bảng tạm được bỏ qua.
- **Đổi tên:** thay tên bảng bằng tên view, cả dạng `CSDL.lược_đồ.bảng` và dạng có `[ ]`.
- **Chạy thử:** chạy từng câu trên CSDL chung, chỉ đếm số dòng.
- **Dừng an toàn:** còn bảng chưa có view hoặc câu lỗi thì dừng, không ghi gì.
- **Lưu:** chỉ khi có `-Luu`. Script sao lưu các câu cũ ra `truy-van-cu-<ngày giờ>.json` (không có mật khẩu), rồi hỏi gõ `DOI`.

Không in mật khẩu, không in dữ liệu người bệnh.

1. **Tài khoản đọc trên CSDL chung** (SSMS):
   - `GRANT SELECT` trên từng view phần mềm dùng;
   - `DENY INSERT, UPDATE, DELETE, ALTER, EXECUTE`.

   View đọc sang CSDL HIS thì tài khoản còn phải vào được CSDL HIS. Người quản trị HIS chọn một trong hai cách:
   - bật `DB_CHAINING` cho hai CSDL (cùng chủ sở hữu), tạo user trong CSDL HIS **không cấp quyền bảng**;
   - hoặc cấp `SELECT` trên các bảng HIS mà view dùng.

   Thiếu bước này, bước 2 báo `is not able to access the database "…"`.
2. **Chạy thử** trên máy có `PatientInfoApi`, Windows PowerShell **Run as Administrator**, tại thư mục gói (máy hỏi mật khẩu, gõ ẩn):

   ```powershell
   .\doi-sang-view.ps1 -MayChu '<máy SQL chung>' -Csdl '<CSDL chung>' -TaiKhoan '<tài khoản đọc>'
   ```

   - Mỗi câu phải báo `Chay thu: DAT (n dong)`, cuối cùng là `TAT CA DAT`.
   - `KHONG TIM THAY VIEW`: view đặt tên khác bảng. Thêm `-GanTay @{ 'TEN_BANG' = 'dbo.TEN_VIEW' }`.
   - `Invalid column name`: view đặt tên cột khác bảng gốc. Sửa câu truy vấn theo tên cột của view (mục 5.5).
   - SQL không dùng cổng 1433 thì thêm `-Cong <số cổng>`.
3. **Lưu** (lúc vắng, tra HIS gián đoạn khoảng 10 giây): chạy lại lệnh trên, thêm `-Luu`, gõ `DOI`. Script ghi chuỗi kết nối, các câu mới, rồi khởi động lại `PatientInfoApi`.

   **Quay lại:** làm trong **cùng cửa sổ**, vì chuỗi kết nối cũ chỉ giữ trong biến `$global:ChuoiKetNoiCu`:
   - đặt lại `PatientInfo__ConnectionString` bằng biến đó;
   - đặt lại từng `PatientInfo__<tên câu>` từ file json đã sao lưu;
   - khởi động lại `PatientInfoApi`.
4. **Kiểm tra trên phần mềm:**
   - lấy thông tin người bệnh khi lập phiếu;
   - danh sách lượt tiếp nhận;
   - *Quản trị → Khoa/phòng → Lấy danh mục từ HIS*;
   - số liệu HIS của báo cáo điều dưỡng.

   Có UAT và Prod thì làm trên từng máy.

Đặt thêm câu truy vấn mới sau này (viết theo tên bảng): chạy lại script với `-Luu`. Câu đã dùng view được giữ nguyên; câu còn tên bảng được đổi.

### 5.50. Phần mềm phiếu đọc thẳng view, bỏ PatientInfoApi (quyết định 103)

Khi phần mềm phiếu và `PatientInfoApi` chạy **cùng một máy** và bệnh viện đã có view trên CSDL chung (mục 5.49), có thể bỏ `PatientInfoApi`: Application Pool `ConsentApi` đặt `PatientSource__Provider = Database` và tự đọc các view. Cần gói từ quyết định 103 trở đi. Không có migration.

- **Biến môi trường của `ConsentApi`:** cùng tên câu truy vấn và cùng quy tắc với `PatientInfo__*` (mục 5.5, 5.8, 5.9), đổi tiền tố thành `PatientSource__`:
  - `PatientSource__ConnectionString`;
  - `PatientSource__Query`, `EncounterQuery`, `DailyStatisticsQuery`, `DepartmentQuery`, `TreatmentOrderQuery`;
  - `PatientSource__QueryTimeoutSeconds`, `PatientSource__MaleValues__0…`, `PatientSource__FemaleValues__0…`.
  Không cần `PatientSource__BaseUrl`, `PatientSource__ApiKey`. Thiếu chuỗi kết nối hoặc câu sai quy tắc thì `ConsentApi` không khởi động và ghi rõ lý do vào nhật ký.
- **Bảo mật:** `ConsentApi` giữ chuỗi kết nối CSDL chung. Tài khoản đọc chỉ có `SELECT` trên các view cần dùng (mục 5.49 bước 1), không có quyền trên bảng HIS. Lỗi CSDL (sai mật khẩu, mất quyền, quá thời gian) không làm hỏng phần mềm: ô **Lấy thông tin** báo chưa kết nối được, nhân viên nhập tay như trước. Nhật ký chỉ ghi mã lỗi SQL, không ghi mã người bệnh hay CCCD.

Script [`doi-sang-view.ps1`](../deploy/iis/doi-sang-view.ps1) chuyển sẵn cấu hình đang chạy của `PatientInfoApi` sang `ConsentApi`:

1. Cài gói mới như thường lệ (mục 5.10). Làm mục 5.49 bước 1 (tài khoản đọc trên CSDL chung) nếu chưa làm.
2. **Chạy thử** (không ghi gì), tại thư mục gói, Windows PowerShell **Run as Administrator**:

   ```powershell
   .\doi-sang-view.ps1 -MayChu '<máy SQL chung>' -Csdl '<CSDL chung>' -TaiKhoan '<tài khoản đọc>' -DocTrucTiep
   ```

   Đọc kết quả như mục 5.49 bước 2: mọi câu `DAT`, cuối cùng `TAT CA DAT`.
3. **Lưu** (lúc vắng): chạy lại lệnh trên, thêm `-Luu`, gõ `DOI`. Script:
   - sao lưu các biến `PatientSource__*` cũ của `ConsentApi` ra `nguon-cu-<ngày giờ>.json` (không có khóa API, không có mật khẩu);
   - ghi `PatientSource__Provider = Database`, chuỗi kết nối, các câu đã đổi sang view, giá trị giới tính, thời gian chờ;
   - xóa `PatientSource__BaseUrl`, `PatientSource__ApiKey`;
   - khởi động lại `ConsentApi`;
   - dừng `PatientInfoApi` và tắt tự khởi động. Từ đó `cap-nhat-moi-truong.ps1` không cập nhật, không bật lại `PatientInfoApi`.
4. **Kiểm tra trên phần mềm** như mục 5.49 bước 4.

**Quay lại dùng `PatientInfoApi`** (cùng cửa sổ PowerShell, vì khóa API cũ chỉ giữ trong `$global:KhoaApiCu`):
- đặt lại `PatientSource__Provider = Api`, `PatientSource__BaseUrl` (trong file json), `PatientSource__ApiKey` bằng `$global:KhoaApiCu`;
- xóa `PatientSource__ConnectionString`;
- bật lại tự khởi động: `Set-ItemProperty IIS:\AppPools\PatientInfoApi -Name autoStart -Value $true`, rồi `Start-WebAppPool PatientInfoApi`;
- `Restart-WebAppPool ConsentApi`.

Đóng cửa sổ rồi thì lấy khóa ở `PatientInfo__ApiKeys__0` của `PatientInfoApi`.

Có UAT thì làm trên UAT trước, thêm `-Pool PatientInfoApi-UAT -PoolPhieu ConsentApi-UAT` (UAT chung máy với Prod; máy UAT riêng dựng theo bố cục của Prod, quyết định 120: chạy trên máy đó, không thêm).

### 5.51. Xuất PDF phiếu ra thư mục, bỏ gửi EMR (quyết định 113)

Trang *Ngoại trú → Xuất PDF* ghi PDF đã ký của các phiếu hoàn tất vào một thư mục người dùng chọn trên máy (hướng dẫn sử dụng, mục 6.4), tên file theo quy tắc đặt tên (mặc định `{SoTiepNhan}-{MaNguoiBenh}`, quản trị hệ thống sửa ngay trên trang). Máy chủ **không cần cấu hình gì thêm** và không ghi file ra thư mục nào: trình duyệt tải từng PDF rồi ghi vào thư mục đã chọn.

- **Máy người dùng:** Google Chrome hoặc Microsoft Edge bản mới trên máy tính, mở phần mềm bằng địa chỉ **https** (mục 5.3). Firefox, Safari, trình duyệt điện thoại không chọn được thư mục để ghi: chỉ tải được từng file. Thư mục có thể là ổ mạng đã gắn ký tự ổ đĩa trên máy đó; người dùng cần quyền ghi vào thư mục.
- **Quyền:** cần quyền *Xuất dữ liệu* (`exports.run`; vai trò Báo cáo, Trưởng khoa có sẵn). Sửa quy tắc đặt tên cần quyền *Cấu hình hệ thống*. Mỗi file tải về ghi nhật ký `ConsentForms.PdfExported` kèm tên file.
- **Cập nhật CSDL:** gói có migration `RemoveEmr`, xóa bảng `TemplateEmrMappings` (nơi lưu EMR theo mẫu) và `EmrSubmissions` (trạng thái gửi EMR). Phiếu, PDF đã ký, nhật ký giữ nguyên. Cài gói như thường lệ (mục 5.10), script cập nhật CSDL tự chạy migration.

**Dọn cấu hình gửi EMR cũ (tùy chọn).** Các biến dưới đây là của bản trước quyết định 113. Để lại cũng không lỗi: từ quyết định 196, các biến `EmrSend__*` chỉ được đọc khi có đặt `EmrSend__Target` (mục 5.87). **Đang dùng mục 5.87 thì không chạy khối này.** Xóa cho gọn (Windows PowerShell **Run as Administrator**), rồi khởi động lại pool:

```powershell
Import-Module WebAdministration
$cu = @(
  @{ Pool = 'ConsentApi';     Ten = 'EmrSend__ConnectionString','EmrSend__RecordQuery','EmrSend__AttachedQuery','EmrSend__InsertCommand','EmrSend__LoginUrl','EmrSend__UploadUrl','EmrSend__AllowInsecureHttp','EmrSend__TimeoutSeconds','PatientSource__EmrDocumentTypeQuery','PatientSource__EmrFolderQuery' },
  @{ Pool = 'PatientInfoApi'; Ten = 'PatientInfo__EmrDocumentTypeQuery','PatientInfo__EmrFolderQuery' }
)
foreach ($c in $cu) {
  if (-not (Test-Path "IIS:\AppPools\$($c.Pool)")) { continue }
  $f = "system.applicationHost/applicationPools/add[@name='$($c.Pool)']/environmentVariables"
  foreach ($ten in $c.Ten) {
    try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$ten} -ErrorAction Stop; "Da xoa $($c.Pool) $ten" } catch { }
  }
  if ((Get-WebAppPoolState $c.Pool).Value -eq 'Started') { Restart-WebAppPool $c.Pool }
}
```

Có UAT thì làm thêm với `ConsentApi-UAT`, `PatientInfoApi-UAT` (máy UAT riêng dựng theo bố cục của Prod: chạy lệnh trên trên máy đó). Tài khoản SQL riêng dùng để ghi bản đính kèm EMR trên CSDL HIS (nếu đã tạo theo hướng dẫn gửi EMR) không còn dùng (trừ khi dùng lại ở mục 5.87): phòng CNTT thu hồi quyền hoặc xóa tài khoản đó trên máy SQL của HIS.

### 5.52. Trạng thái đã xuất PDF, thư mục con theo mã mẫu (quyết định 114)

Trang *Xuất PDF* (mục 5.51) ghi nhớ phiếu nào đã xuất ra thư mục: mặc định chỉ hiện phiếu **chưa xuất**; chọn cả phiếu đã xuất thì trang hỏi lại trước khi xuất (chỉ xuất phiếu chưa xuất, xuất lại cả, hoặc hủy). Mỗi mẫu phiếu ghi vào một thư mục con đặt tên theo **mã mẫu**: `<thư mục đã chọn>\<mã mẫu>\<tên file>.pdf` (ví dụ `CK-01`), trình duyệt tự tạo thư mục con khi chưa có, các phiếu cùng mẫu ghi chung một thư mục con (hướng dẫn sử dụng, mục 6.4). Ký tự không dùng được trong tên thư mục Windows được thay bằng `_` như tên file.

- **Cập nhật CSDL:** gói có migration `AddConsentFormPdfExports`, thêm bảng `ConsentFormPdfExports` (một dòng mỗi phiếu đã xuất: lần xuất đầu, lần gần nhất, người xuất gần nhất, nơi đã ghi file, số lần xuất). Phiếu, PDF đã ký, nhật ký giữ nguyên. Cài gói như thường lệ (mục 5.10), script cập nhật CSDL tự chạy migration. **Không có cấu hình mới.**
- **Khi nào tính là đã xuất:** trình duyệt báo về máy chủ sau khi đã ghi file vào thư mục, hoặc thấy thư mục đã có đúng file của phiếu (cùng SHA-256). Phiếu lỗi khi xuất vẫn là chưa xuất. Tải riêng một file (nút tải cuối dòng) không tính. Nơi đã ghi file chỉ tính từ tên thư mục đã chọn trở xuống (ví dụ `PDF phieu\CK-01\TN0001-YT000123.pdf`): trình duyệt không cho trang biết đường dẫn đầy đủ trên máy.
- **Phiếu đã xuất bằng gói trước (quyết định 113):** chưa có ghi nhận nên hiện *Chưa xuất*; file của các lần xuất đó nằm ngay trong thư mục đã chọn, không có thư mục con. Xuất lại thì file ghi vào thư mục con theo mã mẫu (file cũ không bị xóa, không bị ghi đè). Xuất lại xong, xóa tay các file PDF cũ nằm ngoài thư mục con nếu không cần.
- **Quyền, nhật ký:** như mục 5.51 (quyền *Xuất dữ liệu*, phạm vi khoa). Việc ghi nhận đã xuất không ghi thêm nhật ký: mỗi file tải về để ghi đã có dòng `ConsentForms.PdfExported`.
- **Xóa dữ liệu chạy thử** (mục 5.11) xóa cả trạng thái đã xuất của các phiếu chạy thử; file đã xuất trên máy người dùng không bị đụng tới.

### 5.53. Watermark trên PDF xuất và trên màn hình (quyết định 115)

- **PDF xuất:** file tải ở trang *Xuất PDF* (xuất ra thư mục và nút tải từng file, mục 5.51) là PDF đã ký của phiếu, được máy chủ đóng watermark lên mọi trang lúc tải: chữ xám mờ, nghiêng, lặp khắp trang, ghi **họ tên · tên đăng nhập** của người xuất và **Xuất PDF ngày giờ** (giờ Việt Nam). PDF đã ký lưu trên máy chủ không đổi. Các PDF khác không có watermark này: xem, tải phiếu ở trang chi tiết phiếu, báo cáo, biên bản họp (bản ký số không được sửa).
- **Nhận ra file đã xuất:** file có watermark ghi kèm mã băm SHA-256 của PDF đã ký trong thông tin tài liệu, nên trình duyệt vẫn nhận ra file đã có trong thư mục (của người khác, lúc khác, hay file xuất bằng gói trước, chưa có watermark) và không ghi thêm bản mới.
- **Màn hình:** mọi trang có menu và màn hình theo dõi kết quả nguy cấp tại khoa (mục 5.14) hiện watermark mờ **họ tên · tên đăng nhập** và ngày giờ (cập nhật mỗi 30 giây), không cản thao tác, không in ra. Không có watermark ở: trang đăng nhập, đổi mật khẩu lần đầu, kiosk, trang người bệnh ký, màn hình có mã QR (trạm điểm danh, màn hình phòng họp, chiếu mã điểm danh họp) và trang in (tem nhãn tài sản, biên bản in A4).
- **Cập nhật:** không có migration, **không có cấu hình mới**; cài gói như thường lệ (mục 5.10). Phông chữ của watermark nhúng sẵn trong phần mềm (cùng phông của PDF phiếu), máy chủ không cần cài thêm.
- **Khi lỗi:** không đóng được watermark (ví dụ file PDF đã ký bị hỏng) thì phiếu báo lỗi *"Không đóng được watermark lên PDF đã ký của phiếu. Hãy báo quản trị hệ thống."*: không có file, không ghi nhật ký xuất, phiếu vẫn là chưa xuất.

### 5.54. Gửi mẫu cận lâm sàng: phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu (quyết định 118)

Đơn vị gửi mẫu cận lâm sàng (phòng khám, cơ sở y tế gửi mẫu tới bệnh viện, người bệnh không tới khám) lập **phiếu đăng ký thông tin người bệnh** (mẫu QT-KNGT/BM03, 12 mục, không có chữ ký) trên web, máy tính bảng hoặc điện thoại **trước khi gửi mẫu**; bệnh viện xem phiếu theo đơn vị, in theo mẫu, xuất danh sách ra Excel (hướng dẫn sử dụng, mục 18).

- **Cập nhật CSDL:** gói có migration `AddSampleRegistrations`: bảng `SampleUnits` (danh mục đơn vị gửi mẫu), `SampleRegistrations` (phiếu; số căn cước, mã thẻ BHYT, số điện thoại lưu dạng bản mã như hồ sơ người bệnh), sequence `SampleRegistrationNumbers` (số phiếu `CLS-năm-000001`), cột `Users.SampleUnitId`. Dữ liệu đang có giữ nguyên. Cài gói như thường lệ (mục 5.10), script cập nhật CSDL tự chạy migration. **Không có cấu hình mới**, không có khóa bí mật mới.
- **Quyền, vai trò mới** (tự tạo khi khởi động), nhóm quyền **Gửi mẫu cận lâm sàng**: `samples.register` (đơn vị gửi mẫu lập, sửa, hủy, in phiếu, xuất danh sách của đơn vị mình), `samples.read` (bệnh viện xem, in, xuất phiếu của mọi đơn vị), `samples.manage` (danh mục đơn vị gửi mẫu, hủy phiếu của mọi đơn vị). Vai trò **Đơn vị gửi mẫu CLS** (`SAMPLE_UNIT`: `samples.register` và `access.remote`, quyền cố định, không sửa được) cho tài khoản của nhân viên đơn vị; vai trò **Nhận mẫu CLS** (`SAMPLE_RECEIVER`: `samples.read`, `samples.manage`) cho bộ phận nhận mẫu của bệnh viện. Vai trò **Quản trị hệ thống** có `samples.read`, `samples.manage`, không có `samples.register`. Muốn nhóm khác của bệnh viện xem phiếu thì thêm `samples.read` vào vai trò của nhóm ở *Vai trò và quyền*.

**Đưa vào dùng** (trên máy tính trong bệnh viện):

1. *Quản trị → Người dùng*: gán vai trò **Nhận mẫu CLS** cho nhân viên bộ phận nhận mẫu.
2. Bộ phận nhận mẫu (hoặc quản trị) mở **Gửi mẫu CLS → Đơn vị gửi mẫu**, thêm từng đơn vị: mã (ví dụ `DV01`, dùng khi lọc và trong file Excel), tên, ghi chú.
3. *Quản trị → Người dùng* → **Thêm người dùng** cho từng nhân viên của đơn vị: vai trò **Đơn vị gửi mẫu CLS** (chỉ một vai trò này), chọn **Đơn vị gửi mẫu**, không chọn khoa/phòng, đặt mật khẩu tạm. Mỗi người một tài khoản riêng (phiếu ghi họ tên người lập). Giao tên đăng nhập và mật khẩu tạm cho đơn vị theo kênh riêng của bệnh viện; lần đăng nhập đầu phần mềm bắt đổi mật khẩu.
4. Đơn vị mở `<địa chỉ phần mềm>` trên máy tính, máy tính bảng hoặc điện thoại, đăng nhập, lập phiếu rồi mới gửi mẫu (ghi số phiếu `CLS-…` kèm mẫu để bệnh viện đối chiếu).

**Đơn vị dùng từ internet.** Đơn vị làm việc tại cơ sở của mình, nên phần mềm phải mở được từ internet qua HTTPS với chứng chỉ công cộng (mục 2a); phần mềm chỉ mở trong mạng bệnh viện thì đơn vị không dùng được. Đang giới hạn truy cập theo mạng (mục 5.26) không cần làm gì thêm: tài khoản đơn vị dùng được từ ngoài, **kể cả lần đăng nhập đầu để đổi mật khẩu tạm** (khác tài khoản nhân viên, vẫn phải đăng nhập lần đầu trong bệnh viện); sai mật khẩu nhiều lần thì tài khoản bị khóa tạm như thường.

**Tài khoản đơn vị là người ngoài bệnh viện:**

- Chỉ dùng được phần *Gửi mẫu CLS* và *Hỗ trợ* (chỉ mục 18 của hướng dẫn), trang *Tài khoản của tôi* để đổi mật khẩu. Ở máy chủ, tài khoản này bị từ chối (`403`, mã `samples.unit_scope`) ở mọi API khác: không xem được người bệnh, phiếu đồng thuận, nhân viên, khoa/phòng, vai trò, đơn vị gửi mẫu khác. Từ chối là mặc định, áp dụng cả cho chức năng thêm sau này.
- Chỉ thấy phiếu của đơn vị mình. Đổi đơn vị của tài khoản, ngưng dùng đơn vị, ngưng sử dụng tài khoản có hiệu lực ngay ở lần thao tác tiếp theo.
- Nhân viên của đơn vị nghỉ việc: *Người dùng* → **Ngưng sử dụng** tài khoản. Dừng hợp tác với đơn vị: sửa đơn vị thành **Ngưng dùng** (các tài khoản của đơn vị không lập, sửa, hủy phiếu được nữa, vẫn xem, in, xuất phiếu cũ) và ngưng sử dụng các tài khoản nếu không cần cho xem nữa. Đơn vị và phiếu không xóa được.

**Nhật ký, dữ liệu:**

- Nhật ký hệ thống ghi lập, sửa, hủy phiếu, thêm, sửa đơn vị (tự động, số căn cước, mã thẻ BHYT, số điện thoại hiện `***`), xem chi tiết phiếu (`SampleRegistrations.Viewed`), in PDF (`SampleRegistrations.Printed`), xuất Excel (`SampleRegistrations.Exported`, ghi bộ lọc và số dòng).
- Danh sách trên màn hình che bớt số căn cước, số điện thoại; trang chi tiết, bản in và file Excel có đủ. File Excel, PDF tải về máy người dùng chứa dữ liệu cá nhân của người bệnh: bệnh viện và đơn vị gửi mẫu tự quản lý file đã tải.
- Mỗi lần xuất Excel tối đa 20.000 phiếu, mỗi lần in tối đa 200 phiếu (mỗi phiếu một trang): quá thì chọn đơn vị hoặc khoảng ngày hẹp hơn.
- Bản in lấy tên đơn vị chủ quản, tên bệnh viện, logo ở **Cấu hình hệ thống** (như phiếu đồng thuận); mã số `QT-KNGT/BM03`, lần ban hành `08` ghi cố định trong phần mềm, ngày hiệu lực để trống như bản giấy. Bệnh viện ban hành lại mẫu thì báo để cập nhật.
- **Xóa dữ liệu chạy thử** (mục 5.11) **không xóa** đơn vị gửi mẫu và phiếu đăng ký (như sổ kết quả nguy cấp): chạy thử phân hệ này ở môi trường UAT; phiếu lập thử ở Production thì hủy, ghi lý do.
- **Dữ liệu demo** (chỉ khi bật tạo dữ liệu demo, môi trường thử): đơn vị `DV01` *Phòng khám Đa khoa Demo (giả lập)*, tài khoản `donvi.demo` (đơn vị gửi mẫu), `nhanmau.demo` (nhận mẫu).

### 5.55. Gửi mẫu cận lâm sàng: nhận mẫu theo phiếu, thu hồi phiếu, hạn nhận mẫu, danh sách PDF (quyết định 119)

Bệnh viện **nhận mẫu** theo số phiếu ghi kèm mẫu: chỉ phiếu còn **chờ nhận mẫu** mới nhận được; mẫu không có phiếu, phiếu đã thu hồi, đã quá hạn bị từ chối kèm lý do. Phiếu có giá trị nhận mẫu trong một số giờ kể từ lúc lập (**hạn nhận mẫu**, mặc định 24 giờ, bộ phận nhận mẫu đặt). Đơn vị **thu hồi** phiếu lập nhầm (thay cho *hủy*), lập phiếu mới từ phiếu quá hạn; đơn vị và bệnh viện xuất **danh sách PDF** ngoài file Excel (hướng dẫn sử dụng, mục 18.4, 18.5, 18.7, 18.8).

- **Cập nhật CSDL:** gói có migration `AddSampleReceipts`: thêm cột `ReceivedAtUtc`, `ReceivedByUserId`, `ReceivedByName` (giờ, người nhận mẫu) vào bảng `SampleRegistrations`. Dữ liệu đang có giữ nguyên: phiếu cũ chưa thu hồi thành **chờ nhận mẫu** hoặc **quá hạn** theo giờ lập. Cài gói như thường lệ (mục 5.10), script cập nhật CSDL tự chạy migration. **Không có cấu hình mới** trong `appsettings`, không có khóa bí mật mới: hạn nhận mẫu lưu trong CSDL (`SystemSettings`, khóa `Samples.ValidHours`), sửa trên giao diện.
- **Quyền mới** `samples.receive` (nhóm **Gửi mẫu cận lâm sàng**): tra phiếu theo số, nhận mẫu; có quyền này là xem, in, xuất được phiếu của mọi đơn vị. Hủy nhận mẫu ghi nhầm (phải ghi lý do) và đặt hạn nhận mẫu cần `samples.manage`. Vai trò **Nhận mẫu CLS** mới tạo có sẵn `samples.receive`. **Vai trò Nhận mẫu CLS đã có từ gói trước** (quyết định 118) **không tự thêm quyền** (bộ khởi tạo không ghi đè quyền của vai trò đã có): quản trị mở *Quản trị → Vai trò và quyền* → **Nhận mẫu CLS**, đánh dấu *Nhận mẫu: ghi nhận mẫu theo phiếu đăng ký…*, lưu; người dùng nhận quyền khi phiên được làm mới (tối đa 15 phút) hoặc đăng nhập lại. Vai trò **Quản trị hệ thống** có `samples.receive`.
- **Hạn nhận mẫu:** *Gửi mẫu CLS → Đơn vị gửi mẫu*, khung **Hạn nhận mẫu** (từ 1 đến 720 giờ). Hạn mới có hiệu lực ngay với mọi phiếu chưa nhận mẫu, kể cả phiếu đã lập (trạng thái tính lại theo giờ lập, không lưu). Mỗi lần đổi ghi nhật ký `SampleRegistrations.SettingsUpdated` (giá trị cũ, mới).
- **Quy tắc:** phiếu **quá hạn** không sửa, không nhận mẫu được, vẫn thu hồi được (đơn vị lập phiếu mới, có nút điền sẵn từ phiếu cũ). Phiếu **đã nhận mẫu** không sửa, không thu hồi được; nhận mẫu nhầm thì người có `samples.manage` hủy nhận mẫu (ghi lý do), phiếu trở lại chờ nhận mẫu hoặc quá hạn. Đơn vị đã ngưng dùng: phiếu còn hạn vẫn nhận mẫu được. Phần mềm không nối với HIS/LIS: *chặn mẫu chưa có phiếu* là bộ phận nhận mẫu tra phiếu trên phần mềm trước khi nhận mẫu.
- **Danh sách PDF:** A4 ngang, mỗi đơn vị gửi mẫu một bảng (số phiếu, họ tên, giới tính, ngày sinh, số căn cước/hộ chiếu, mã thẻ BHYT, điện thoại, địa chỉ thường trú, giờ lập, tình trạng), dòng tổng cộng theo trạng thái, chân trang ghi người xuất, giờ xuất, số trang; tối đa 2.000 phiếu một lần (Excel vẫn tối đa 20.000). File Excel thêm cột hạn nhận mẫu, giờ và người nhận mẫu; cột trạng thái ghi kèm lý do thu hồi. Bản in phiếu ghi hạn nhận mẫu hoặc giờ đã nhận mẫu.
- **Nhật ký:** nhận mẫu `SampleRegistrations.Received`, hủy nhận mẫu `SampleRegistrations.ReceiptUndone` (lý do, người và giờ đã nhận), tra phiếu theo số ghi như xem phiếu (`SampleRegistrations.Viewed`), xuất danh sách PDF ghi như xuất Excel (`SampleRegistrations.Exported`, có dạng file).
- **Đưa vào dùng:** sau khi cài gói, (1) thêm quyền nhận mẫu cho vai trò Nhận mẫu CLS như trên nếu vai trò đã có; (2) bộ phận nhận mẫu kiểm tra hạn nhận mẫu (mặc định 24 giờ); (3) báo các đơn vị gửi mẫu: lập phiếu không quá hạn nhận mẫu trước khi gửi, ghi số phiếu kèm mẫu; (4) bộ phận nhận mẫu dùng *Gửi mẫu CLS → Nhận mẫu* khi mẫu tới.

### 5.56. Điểm chỉ thay chữ ký tại kiosk Windows: sửa CSP, bật, tắt (quyết định 130)

Người bệnh tự làm phiếu tại kiosk Windows 11 (hoặc Windows 10 bản 22H2, quyết định 133) có máy đọc vân tay được chọn **Điểm chỉ thay chữ ký** thay cho ký tay (hướng dẫn sử dụng, mục 3.2). Trang kiosk lấy một ảnh dấu vân tay xám từ chương trình điểm chỉ cài trên chính kiosk (mục 9b) rồi gửi cùng bộ phiếu; máy chủ lưu ảnh như ảnh chữ ký (mã hóa, in trong ô ký trên PDF). Không trích mẫu vân tay, không đối chiếu, không nhận dạng. Thiết kế và mô hình đe dọa: [kien-truc.md](kien-truc.md) ADR-031; giao kèo: [api.md](api.md) mục 6g, 6g1.

**Gói cài để điểm chỉ tắt sẵn:** cài gói lên UAT và Prod như thường lệ (mục 5.10), người dùng không thấy gì thay đổi.

- **Cập nhật CSDL:** migration `AddFingerprintSignature` chỉ thêm hai cột cho phép rỗng `Finger`, `FingerprintConsentVersion` vào bảng `ConsentSignatures`, không sửa dữ liệu cũ. Script cập nhật CSDL tự chạy.
- **Không có quyền mới, không có khóa bí mật mới.** Câu đồng ý lấy dấu vân tay nằm trong mã, có số phiên bản; phiên bản `1` là **bản nháp chờ pháp chế duyệt** (toàn văn ở api.md mục 6g).
- **Trang Xuất PDF** có thêm dòng nhắc: PDF xuất ra có thể có ảnh điểm chỉ của người bệnh (dữ liệu sinh trắc học), chỉ lưu vào thư mục đã phân quyền, không chép ra USB.

**Điều kiện trước khi bật**

- **Cổng cấp phép:** chưa có thư trả lời bằng văn bản của SecuGen **cho phép** hai điểm (c), (d) của giấy phép FDx SDK Pro thì **không cài chương trình điểm chỉ với máy đọc thật trên bất kỳ máy nào** (kiosk, máy nhân viên theo mục 5.57), kể cả máy chạy thử ở UAT và máy Prod. Bật biến trên máy chủ mà kiosk chưa cài chương trình thì kiosk vẫn chỉ ký tay.
- **UAT (chạy thử):** đã có thư của SecuGen; chỉ dùng hồ sơ người bệnh giả lập; người tình nguyện là nhân viên và ký giấy đồng ý.
- **Prod:** đủ cả năm điều: pháp chế đã duyệt câu đồng ý và các điểm pháp lý trong kế hoạch 130; đã có hồ sơ đánh giá tác động xử lý dữ liệu cá nhân (phần kỹ thuật: ADR-031); đã có thư trả lời của SecuGen; chạy thử ở UAT đạt; đã có quy định lau máy đọc của khoa kiểm soát nhiễm khuẩn.

**Bước 1. Sửa CSP một lần trên site giao diện đang chạy.** Trang kiosk chỉ gọi được chương trình điểm chỉ khi Content-Security-Policy của site có `http://127.0.0.1:18130` trong chỉ thị `connect-src`. Gói mới đã có sẵn trong `web.config` mẫu của `ConsentWeb`, nhưng khi cập nhật, script giữ `web.config` đang có trên máy chủ (mục 5.10), nên site đang chạy phải sửa tay **một lần** (UAT và Prod, mỗi site một lần; site cài mới từ gói này đã có sẵn). Chưa sửa thì an toàn: kiosk không có nút điểm chỉ, chỉ ký tay; nút **Kiểm tra** trên kiosk báo *Trang web chưa cho phép kết nối máy đọc (CSP trên máy chủ)*; script cài kiosk cũng báo.

Chạy PowerShell (Run as administrator) trên máy chủ, sửa dòng `$file` theo máy. Khối lệnh chỉ thêm đúng địa chỉ trên vào `connect-src`, giữ nguyên mọi chỉ thị và dòng khác, chép bản cũ ra file `web.config.truoc-diem-chi-<thời điểm>` cạnh file trước khi ghi, chạy lại không sao:

```powershell
& {
$file = 'C:\Apps\ConsentWeb\web.config'   # UAT chung máy với Prod: C:\Apps\UAT\ConsentWeb\web.config; cài tay theo mục 5.3: D:\Apps\ConsentWeb\web.config
$them = 'http://127.0.0.1:18130'
$bytes = [System.IO.File]::ReadAllBytes($file)
$coBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
$noiDung = [System.IO.File]::ReadAllText($file)
$csp = [regex]::Matches($noiDung, '<add\s+name="Content-Security-Policy"\s+value="[^"]*"')
if ($csp.Count -ne 1) { throw "Không thấy đúng một header Content-Security-Policy trong $file. Không đổi gì." }
$connect = [regex]::Matches($csp[0].Value, '(?<=value="|;)\s*connect-src\s[^;"]*')
if ($connect.Count -ne 1) { throw 'CSP không có đúng một chỉ thị connect-src. Không đổi gì.' }
if (($connect[0].Value.Trim() -split '\s+') -contains $them) { Write-Host "connect-src đã có $them. Không cần sửa."; return }
$cuoi = $connect[0].Index + $connect[0].Length
$moi = $csp[0].Value.Substring(0, $cuoi).TrimEnd() + " $them" + $csp[0].Value.Substring($cuoi)
$banSao = "$file.truoc-diem-chi-$(Get-Date -Format yyyyMMddHHmmss)"
Copy-Item -LiteralPath $file -Destination $banSao
$noiDung = $noiDung.Substring(0, $csp[0].Index) + $moi + $noiDung.Substring($csp[0].Index + $csp[0].Length)
[System.IO.File]::WriteAllText($file, $noiDung, (New-Object System.Text.UTF8Encoding($coBom)))
Write-Host "Đã thêm $them vào connect-src. Bản cũ: $banSao"
}
```

Kết quả đúng: `Đã thêm http://127.0.0.1:18130 vào connect-src. Bản cũ: …` (chạy lần nữa: `connect-src đã có … Không cần sửa.`). Báo `Không thấy đúng một header…` hoặc `CSP không có đúng một chỉ thị connect-src` thì không có gì bị đổi: mở `web.config`, tìm dòng `Content-Security-Policy`, thêm ` http://127.0.0.1:18130` ngay sau `connect-src 'self'` bằng tay. IIS tự đọc lại `web.config`, không cần khởi động lại site. Hoàn tác: chép file bản cũ đè lại `web.config`.

Kiểm tra header thật (trên máy chủ hoặc một máy trạm; UAT thì dùng địa chỉ UAT):

```powershell
(Invoke-WebRequest -UseBasicParsing -Uri 'https://phieudongthuan.benhvien.example/kiosk').Headers['Content-Security-Policy']
```

Kết quả phải có `connect-src 'self' http://127.0.0.1:18130`. Không thấy thì xem lại đúng file `web.config` của site đó chưa (IIS Manager → site → **Explore**).

**Bước 2. Bật trên UAT** (khi đã có thư của SecuGen). Đặt biến môi trường của Application Pool API rồi khởi động lại; UAT chung máy với Prod là `ConsentApi-UAT`, UAT ở máy riêng là `ConsentApi`:

```powershell
Import-Module WebAdministration
function Set-PoolEnv([string]$Pool, [string]$Name, [string]$Value) {
  $f = "system.applicationHost/applicationPools/add[@name='$Pool']/environmentVariables"
  try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$Name} -ErrorAction Stop } catch { }
  Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -Value @{name=$Name; value=$Value}
}
Set-PoolEnv ConsentApi-UAT 'Kiosk__Fingerprint__Enabled' 'true'
Restart-WebAppPool ConsentApi-UAT
```

Giá trị chỉ là `true` hoặc `false`. Ghi sai (ví dụ `1`, `yes`) thì API không khởi động (HTTP 500.30, mục 11): sửa lại giá trị rồi khởi động lại Application Pool. Sau đó cài chương trình điểm chỉ trên kiosk chạy thử (mục 9b), mở lại trang kiosk và kiểm tra: **Dành cho nhân viên** → **Máy đọc vân tay** → **Kiểm tra** phải báo **Sẵn sàng (…)**. Mục **Máy đọc vân tay** chỉ có trong hộp khi máy chủ đã bật điểm chỉ: bật trên máy chủ trước, rồi mới cài và kiểm tra kiosk; chưa bật thì hộp *Dành cho nhân viên* như trước quyết định 130. Chạy thử theo kế hoạch 130 (SDK thật, tài khoản `LOCAL SERVICE`, chính sách trình duyệt, rút cắm máy đọc, cho máy ngủ rồi bật lại, ngưỡng ảnh rõ, in thử PDF) và gửi kết quả cho lập trình viên.

**Dữ liệu chạy thử ở UAT:** ghi lại số các phiếu lưu thử. Phần mềm không có chức năng xóa phiếu đã ký, nên sau chạy thử lập trình viên gửi khối lệnh xóa ảnh dấu vân tay và PDF của đúng các phiếu đó trên UAT; CNTT xem trước rồi mới chạy, và ghi rõ bản sao lưu UAT được giữ bao lâu.

**Bước 3. Bật trên Prod** khi đủ điều kiện ở trên: làm như bước 1 (nếu chưa sửa CSP của site Prod) và bước 2 với Application Pool `ConsentApi`; cài chương trình điểm chỉ trên từng kiosk Prod theo mục 9b (mỗi kiosk gắn với địa chỉ Prod).

**Tắt điểm chỉ:** xóa biến (hoặc đặt `false`) rồi khởi động lại Application Pool. Lượt người bệnh mới không còn nút điểm chỉ; kiosk đang ở màn hình điểm chỉ lúc tắt thì máy chủ từ chối lưu (`kiosk.fingerprint_disabled`) và kiosk chuyển người bệnh sang ký tay. Phiếu đã điểm chỉ giữ nguyên. Không cần gỡ chương trình trên kiosk; thôi hẳn thì gỡ theo mục 9b.

```powershell
Import-Module WebAdministration
$f = "system.applicationHost/applicationPools/add[@name='ConsentApi']/environmentVariables"   # UAT chung máy: ConsentApi-UAT
try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name='Kiosk__Fingerprint__Enabled'} -ErrorAction Stop } catch { }
Restart-WebAppPool ConsentApi
```

Không cần bỏ `http://127.0.0.1:18130` khỏi CSP khi tắt: CSP chỉ cho mã của chính site (`script-src 'self'`) gọi tới địa chỉ đó, và trang kiosk không gọi khi điểm chỉ tắt.

**Hình thức B (Docker, mục 6):** CSP nằm trong `frontend/nginx.conf` của image giao diện, đã có sẵn `http://127.0.0.1:18130`, không phải sửa tay. `deploy/docker-compose.prod.yml` đặt `Kiosk__Fingerprint__Enabled` của API theo biến `KIOSK_FINGERPRINT_ENABLED` trong file env (mục 6 bước 2); không có biến đó thì là `false` (tắt). Bật: thêm dòng `KIOSK_FINGERPRINT_ENABLED=true` vào file env rồi chạy lại `docker compose -f deploy/docker-compose.prod.yml --env-file … up -d`. Tắt: xóa dòng đó (hoặc đặt `false`) rồi chạy lại lệnh trên. Giá trị chỉ là `true` hoặc `false`; giá trị khác thì API không khởi động, như bước 2.

### 5.57. Điểm chỉ ở chế độ ký trên máy tính Windows của nhân viên: bật, tắt (quyết định 132)

Nhân viên mở phiếu trên máy tính của mình, bấm **Ký trên điện thoại** → **Bắt đầu ký** rồi quay màn hình cho người bệnh ký. Từ quyết định 132, máy tính đó chạy **Windows 11** (hoặc Windows 10 bản 22H2, quyết định 133), có máy đọc vân tay và đã cài chương trình điểm chỉ (mục 9c) thì màn hình ký có thêm nút **Điểm chỉ thay chữ ký**, như ở kiosk. Cùng chương trình điểm chỉ, cùng loại máy đọc, cùng câu đồng ý (phiên bản `1`, **bản nháp chờ pháp chế duyệt**), cùng cách lưu và in ảnh như điểm chỉ tại kiosk (mục 5.56): không trích mẫu vân tay, không đối chiếu, không nhận dạng. Giao kèo: [api.md](api.md) mục 6c, 6g1; thiết kế và mô hình đe dọa: [kien-truc.md](kien-truc.md) ADR-031.

**Gói cài để tính năng này tắt sẵn:** cài gói lên UAT và Prod như thường lệ, người dùng không thấy gì thay đổi.

- **Công tắc riêng:** biến `SigningMode__Fingerprint__Enabled` của API, không phụ thuộc `Kiosk__Fingerprint__Enabled` (mục 5.56). Bật cái này không bật cái kia: bệnh viện dùng điểm chỉ chỉ ở kiosk, chỉ ở máy nhân viên, hoặc cả hai.
- **Quyết định 132 không có migration, quyền hay khóa bí mật mới** (migration của gói này là của quyết định 131, mục 5.58).
- **Chỉ người bệnh tự ký mới điểm chỉ được.** Phiếu do người đại diện ký thì ký tay. Người bệnh ký trên điện thoại của mình qua mã QR (mục 9a1) không điểm chỉ được, dù máy chủ đã bật: máy chủ chỉ nhận điểm chỉ ở phiên ký nhân viên mở trên máy của mình.
- **Chỉ máy tính Windows 11** (x64, bản dựng 22000 trở lên) **hoặc Windows 10 bản 22H2** (x64, bản dựng 19045, quyết định 133; lưu ý riêng ở mục 9b bước 1) cài được chương trình điểm chỉ. Điện thoại, máy tính bảng, máy Windows 10 cũ hơn bản 22H2 và máy chưa cài chương trình vẫn chỉ ký tay, màn hình ký như trước.

**Điều kiện trước khi bật:** như mục 5.56, tính cả máy nhân viên.

- **Cổng cấp phép:** chưa có thư trả lời bằng văn bản của SecuGen **cho phép** hai điểm (c), (d) của giấy phép FDx SDK Pro thì **không cài chương trình điểm chỉ với máy đọc thật trên bất kỳ máy nào**: kiosk hay máy nhân viên, chạy thử hay chạy thật. Bật biến trên máy chủ mà máy chưa cài chương trình thì máy đó vẫn chỉ ký tay.
- **UAT (chạy thử):** đã có thư của SecuGen; chỉ dùng hồ sơ người bệnh giả lập; người tình nguyện là nhân viên và ký giấy đồng ý.
- **Prod:** đủ năm điều của mục 5.56. Hồ sơ gửi pháp chế và hồ sơ đánh giá tác động phải ghi cả cách dùng trên máy nhân viên: máy nào được cài, đặt ở đâu, ai giữ; quy định lau máy đọc áp dụng cho các máy đó.

**Bước 1. Sửa CSP** (bỏ qua nếu đã sửa cho kiosk): làm đúng mục 5.56 bước 1. Mỗi site một lần; cùng một dòng `http://127.0.0.1:18130` trong `connect-src` dùng cho cả kiosk và máy nhân viên.

**Bước 2. Bật trên UAT** (khi đã có thư của SecuGen): đặt biến môi trường của Application Pool API rồi khởi động lại; UAT chung máy với Prod là `ConsentApi-UAT`, UAT ở máy riêng là `ConsentApi`:

```powershell
Import-Module WebAdministration
function Set-PoolEnv([string]$Pool, [string]$Name, [string]$Value) {
  $f = "system.applicationHost/applicationPools/add[@name='$Pool']/environmentVariables"
  try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$Name} -ErrorAction Stop } catch { }
  Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -Value @{name=$Name; value=$Value}
}
Set-PoolEnv ConsentApi-UAT 'SigningMode__Fingerprint__Enabled' 'true'
Restart-WebAppPool ConsentApi-UAT
```

Giá trị chỉ là `true` hoặc `false`; ghi sai thì API không khởi động (HTTP 500.30, mục 11). Sau đó cài chương trình điểm chỉ trên máy nhân viên chạy thử (mục 9c) và kiểm tra trên máy đó: đăng nhập lại (hoặc tải lại trang), mở một phiếu đang chờ người bệnh ký → **Ký trên điện thoại** → trong hộp **Chuyển sang chế độ ký**, dòng **Máy đọc vân tay** → **Kiểm tra** phải báo **Sẵn sàng (…)**. Dòng **Máy đọc vân tay** chỉ có khi máy chủ đã bật và máy đang dùng là máy tính Windows. Ghi lại số các phiếu lưu thử để xóa ảnh và PDF sau chạy thử như mục 5.56.

**Bước 3. Bật trên Prod** khi đủ điều kiện: như bước 1, 2 với Application Pool `ConsentApi`; cài chương trình trên từng máy nhân viên theo mục 9c (mỗi máy gắn với một địa chỉ trang: Prod hoặc UAT).

**Tắt:** xóa biến (hoặc đặt `false`) rồi khởi động lại Application Pool. Phiên ký mở sau đó không có nút điểm chỉ; phiên ký đang mở lúc tắt thì máy chủ từ chối dấu điểm chỉ (`consent_forms.fingerprint_disabled`), màn hình ký báo *Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.* và đưa người bệnh về khung ký tay. Phiếu đã điểm chỉ giữ nguyên. Không cần gỡ chương trình trên máy; thôi hẳn thì gỡ theo mục 9c.

```powershell
Import-Module WebAdministration
$f = "system.applicationHost/applicationPools/add[@name='ConsentApi']/environmentVariables"   # UAT chung máy: ConsentApi-UAT
try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name='SigningMode__Fingerprint__Enabled'} -ErrorAction Stop } catch { }
Restart-WebAppPool ConsentApi
```

**Hình thức B (Docker, mục 6):** `deploy/docker-compose.prod.yml` đặt `SigningMode__Fingerprint__Enabled` theo biến `SIGNING_MODE_FINGERPRINT_ENABLED` trong file env; không có thì là `false`. Bật: thêm dòng `SIGNING_MODE_FINGERPRINT_ENABLED=true` rồi chạy lại `docker compose -f deploy/docker-compose.prod.yml --env-file … up -d`. CSP trong `frontend/nginx.conf` đã có sẵn địa chỉ trên.

### 5.58. Báo cáo điều dưỡng: mẫu riêng của Khoa Khám bệnh và Khoa Điều trị ban ngày (quyết định 131)

Hai khoa này báo cáo theo mẫu giấy riêng; các khoa khác giữ mẫu cũ (mẫu **Lâm sàng**). Bản này kèm migration `AddNursingReportFormKind`: thêm hai cột vào bảng `NursingReportDepartments` (`FormKind`, mặc định `Clinical`; `ListedInOutpatientTables`, mặc định `0`), không đổi dữ liệu cũ. Chạy `cap-nhat-csdl.ps1` (mục 4.2) trước khi thay thư mục `ConsentApi`; script cập nhật của mục 5.10 tự chạy. Không có quyền mới, không có cấu hình mới.

**Ngay sau khi cài chưa có gì thay đổi:** mọi khoa vẫn dùng mẫu Lâm sàng cho tới khi Phòng Điều dưỡng chọn mẫu. Việc của Phòng Điều dưỡng (quyền `nursingreports.manage`), làm một lần, tại **Báo cáo điều dưỡng → Dashboard**, thẻ **Bảng tổng hợp**, nút **Khoa báo cáo và số giường** (hướng dẫn sử dụng, mục 9.4):

1. Cột **Mẫu báo cáo**: chọn **Khám bệnh** cho Khoa Khám bệnh, **Điều trị ban ngày** cho Khoa Điều trị ban ngày; các khoa khác để **Lâm sàng**.
2. Cột **Bảng của KB**: đánh dấu các khoa có dòng trong hai bảng *Số lượng BN chờ nhập viện* và *Số lượng người bệnh chưa có giường* của mẫu Khám bệnh. Dòng in **tên viết tắt** của khoa (chưa đặt thì in mã khoa), theo thứ tự của bảng tổng hợp. Khoa dùng mẫu Khám bệnh không nằm trong bảng của chính mẫu này.
3. **Lưu**.

Cần biết khi đổi mẫu:

- **Mẫu của một báo cáo không đổi.** Báo cáo đã lưu (kể cả bản nháp của hôm nay) giữ mẫu lúc lập; mẫu mới dùng cho báo cáo lập sau đó. Nên đổi mẫu trước giờ khoa lập báo cáo trong ngày. Khoa đang mở trang nhập đúng lúc mẫu đổi mà chưa lưu lần nào thì khi lưu được báo *Mẫu báo cáo của khoa vừa được đổi. Vui lòng tải lại trang rồi nhập lại.*
- **Bảng tổng hợp, dashboard** giữ các cột và nguồn số như cũ, trừ cột **\*Chưa có giường**: lấy từ bảng *Số lượng người bệnh chưa có giường* của Khoa Khám bệnh (quyết định 191), nên cần chọn đủ khoa ở cột **Bảng của KB**. Dòng mà mẫu của khoa không có thì ô của khoa đó để trống. Số trong bảng *Số lượng BN chờ nhập viện* và dòng **TSNB đến khám** của mẫu Khám bệnh chỉ in trên báo cáo của Khoa Khám bệnh, không cộng vào bảng tổng hợp.
- **Mẫu Điều trị ban ngày:** dòng **NB còn sau 16h00** tự cộng bốn dòng con, người báo cáo sửa được số tổng; dòng truyền hóa chất ghi **NB tiêm truyền hóa chất**.

### 5.59. Kết quả nguy cấp: bác sĩ lưu tạm, chọn y lệnh điều trị từ HIS (quyết định 135)

Bản này kèm migration `AddCriticalResultOrders` (tự chạy khi cài): thêm 5 cột cho phép trống vào `CriticalResults` (bác sĩ đã nhận, giờ đã nhận, ghi chú, lý do không chọn y lệnh) và bảng `CriticalResultOrders` (bản chép các y lệnh đã chọn). Hồ sơ cũ không đổi. **Cài xong chưa cấu hình gì thì phần mềm chạy như trước**, thêm nút **Lưu tạm, chọn y lệnh sau**; mục y lệnh báo chưa đọc được y lệnh.

Để bác sĩ chọn được y lệnh từ HIS:

1. **Câu truy vấn** (phòng CNTT viết, chạy thử trong SSMS trước): một câu `SELECT` (hoặc `WITH … SELECT`) nhận `@PatientCode`, `@From` (đầu ngày bắt đầu) và `@To` (đầu ngày **sau** ngày kết thúc), trả về các cột:

   | Cột | Ý nghĩa |
   |---|---|
   | `OrderId` | Mã y lệnh trên HIS, không trùng, tối đa 100 ký tự. Một y lệnh có nhiều dòng chi tiết thì gộp thành một dòng hoặc dùng mã dòng chi tiết |
   | `OrderedAt` | Giờ ra y lệnh (giờ bệnh viện). Giờ này là **giờ xử trí** của hồ sơ, dùng tính đúng hạn |
   | `Content` | Nội dung y lệnh (phần mềm lấy 500 ký tự đầu) |
   | `OrderedBy` | Người ra y lệnh (có thể bỏ cột này) |

   Ví dụ (tên bảng, cột là giả định; thay bằng bảng hoặc view của bệnh viện):

   ```sql
   SELECT MaYLenh AS OrderId, ThoiGian AS OrderedAt, NoiDung AS Content, BacSi AS OrderedBy
   FROM dbo.YLenh
   WHERE MaNguoiBenh = @PatientCode AND ThoiGian >= @From AND ThoiGian < @To
   ```

   **Quyền đọc:** cấp `SELECT` cho tài khoản đọc trên bảng/view y lệnh (xem phần *y lệnh điều trị* cuối `deploy\sql\04-patientinfo-reader.sql`). Phần mềm chỉ đọc, không ghi gì vào HIS.
2. **Đặt biến** (hàm `Set-PoolEnv` ở mục 5.5 bước 4). Đọc qua `PatientInfoApi`:

   ```powershell
   $orderQuery = @'
   <dán câu truy vấn đã chạy thử>
   '@
   $orderQuery = ($orderQuery -replace '\s+', ' ').Trim()
   Set-PoolEnv PatientInfoApi 'PatientInfo__TreatmentOrderQuery' $orderQuery
   Restart-WebAppPool PatientInfoApi
   ```

   Phần mềm phiếu đọc thẳng view (mục 5.50): đặt `PatientSource__TreatmentOrderQuery` cho `ConsentApi` rồi khởi động lại `ConsentApi`. `deploy\iis\doi-sang-view.ps1` đã chuyển cả câu này sang view.
3. **Kiểm tra** (chỉ in số y lệnh, không in nội dung; thay mã người bệnh thử và ngày):

   ```powershell
   $key = (Get-WebConfiguration -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "system.applicationHost/applicationPools/add[@name='PatientInfoApi']/environmentVariables/add[@name='PatientInfo__ApiKeys__0']").value
   $body = @{ patientCode = '<mã người bệnh thử>'; from = '2026-12-22'; to = '2026-12-22' } | ConvertTo-Json
   $r = Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5081/api/v1/treatment-orders/search -Headers @{ 'X-Api-Key' = $key } -ContentType 'application/json' -Body $body
   $r.items.Count
   ```

   `(404)`: `PatientInfoApi` còn bản cũ. `(501)`: chưa đặt `PatientInfo__TreatmentOrderQuery`. `(503)`: câu truy vấn lỗi hoặc thiếu quyền đọc. `(400)`: sai ngày hoặc khoảng quá 31 ngày.
4. **Thử trên phần mềm** bằng một hồ sơ thử của người bệnh có y lệnh sau giờ báo: bác sĩ mở hồ sơ, mục **Y lệnh điều trị trên HIS** liệt kê y lệnh. Phần mềm chỉ đưa ra y lệnh **từ giờ báo khoa nhận**, tối đa 100 y lệnh, chọn tối đa 10.
5. **Bật bắt buộc** (QLCL quyết định, sau khi bước 4 đạt): *Kết quả nguy cấp → Thông số → Ghi hồ sơ*, bật **Bác sĩ kết thúc phải chọn y lệnh điều trị trên HIS**. Từ đó bác sĩ không chọn được y lệnh (HIS lỗi, chưa có y lệnh) phải ghi lý do. Tắt lại lúc nào cũng được; mặc định tắt.

**Quay về bản trước:** tắt thông số ở bước 5 trước. Bản cũ chạy được trên CSDL đã có migration này (các cột mới cho phép trống); không cần gỡ migration.

### 5.60. Nhập liệu bằng giọng nói tiếng Việt: cho phép micro, bật, tắt (quyết định 136)

Nhân viên đọc tiếng Việt để điền vào ô nhập chữ (hướng dẫn sử dụng, mục 1.11). Dùng chức năng nhận giọng nói có sẵn của trình duyệt (Chrome, Edge, Safari): **không cài gì thêm trên máy chủ, không có migration, không có khóa bí mật**. Máy chủ chỉ giữ một công tắc trong bảng `SystemSettings` (`Dictation.Enabled`), **mặc định tắt**: cài gói xong người dùng không thấy gì thay đổi.

**Trước khi bật, bệnh viện cần biết:** trình duyệt nhận dạng giọng nói bằng dịch vụ của hãng trình duyệt (Chrome: Google; Safari: Apple; Edge: Microsoft), nên **âm thanh lời đọc đi ra ngoài bệnh viện** và máy trạm phải ra được Internet. Phần mềm không ghi âm, không gửi âm thanh hay lời đọc về máy chủ. Chỉ bật khi Ban Giám đốc đã đồng ý; nên dặn nhân viên không đọc họ tên, mã người bệnh.

**Bước 1. Cho phép micro trên site giao diện đang chạy (một lần).** `web.config` mẫu của `ConsentWeb` trong gói mới đã đổi header `Permissions-Policy` từ `microphone=()` thành `microphone=(self)` (chỉ trang của chính phần mềm được dùng micro; camera, vị trí giữ nguyên). Khi cập nhật, script giữ `web.config` đang có trên máy chủ (mục 5.10), nên site đang chạy phải sửa tay **một lần** (UAT và Prod, mỗi site một lần). Chưa sửa thì nút micro bị khóa với lý do *Máy chủ web chưa cho phép dùng micro*.

Chạy PowerShell (Run as administrator) trên máy chủ, sửa dòng `$file` theo máy. Khối lệnh chỉ đổi đúng `microphone=()` thành `microphone=(self)` trong header `Permissions-Policy`, chép bản cũ ra file `web.config.truoc-giong-noi-<thời điểm>` trước khi ghi, chạy lại không sao:

```powershell
& {
$file = 'C:\Apps\ConsentWeb\web.config'   # UAT chung máy với Prod: C:\Apps\UAT\ConsentWeb\web.config; cài tay theo mục 5.3: D:\Apps\ConsentWeb\web.config
$bytes = [System.IO.File]::ReadAllBytes($file)
$coBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
$noiDung = [System.IO.File]::ReadAllText($file)
$pp = [regex]::Matches($noiDung, '<add\s+name="Permissions-Policy"\s+value="[^"]*"')
if ($pp.Count -ne 1) { throw "Không thấy đúng một header Permissions-Policy trong $file. Không đổi gì." }
if ($pp[0].Value -match 'microphone=\(self\)') { Write-Host 'Permissions-Policy đã cho phép micro. Không cần sửa.'; return }
if ($pp[0].Value -notmatch 'microphone=\(\)') { throw 'Permissions-Policy không có microphone=(). Không đổi gì; sửa tay theo hướng dẫn.' }
$moi = $pp[0].Value -replace 'microphone=\(\)', 'microphone=(self)'
$banSao = "$file.truoc-giong-noi-$(Get-Date -Format yyyyMMddHHmmss)"
Copy-Item -LiteralPath $file -Destination $banSao
$noiDung = $noiDung.Substring(0, $pp[0].Index) + $moi + $noiDung.Substring($pp[0].Index + $pp[0].Length)
[System.IO.File]::WriteAllText($file, $noiDung, (New-Object System.Text.UTF8Encoding($coBom)))
Write-Host "Đã cho phép micro (microphone=(self)). Bản cũ: $banSao"
}
```

Kiểm tra header thật (UAT thì dùng địa chỉ UAT); kết quả phải có `microphone=(self)`:

```powershell
(Invoke-WebRequest -UseBasicParsing -Uri 'https://phieudongthuan.benhvien.example/').Headers['Permissions-Policy']
```

Triển khai bằng Docker (mục 6): `nginx.conf` trong ảnh mới đã có `microphone=(self)`, không phải làm bước này.

**Bước 2. Bật.** Quản trị vào *Quản trị → Cấu hình hệ thống*, thẻ **Nhập liệu bằng giọng nói (tiếng Việt)**, bật **Cho nhập liệu bằng giọng nói**. Mọi lần bật, tắt được ghi nhật ký hệ thống.

**Bước 3. Thử.** Trên một máy có micro, mở phần mềm bằng `https://` (tải lại trang), đặt con trỏ vào một ô ghi chú: nút micro hiện ở góc dưới bên phải. Bấm, cho phép micro, đọc một câu: chữ được điền vào ô. Rút micro (máy bàn): nút tự khóa với lý do *Không tìm thấy micro*.

| Hiện tượng | Nguyên nhân, cách xử lý |
|---|---|
| Không có nút micro | Chưa bật ở bước 2, hoặc chưa tải lại trang |
| Nút khóa: *Máy chủ web chưa cho phép dùng micro* | Chưa làm bước 1 trên site đó |
| Nút khóa: *chỉ chạy trên địa chỉ https* | Đang mở bằng `http://` |
| Bấm được nhưng báo *Không kết nối được dịch vụ nhận giọng nói* | Máy trạm không ra được Internet tới dịch vụ của hãng trình duyệt |
| Nút khóa: *Trình duyệt này không nhận giọng nói* | Firefox, hoặc trình duyệt cũ |

**Tắt:** tắt công tắc ở bước 2. Không cần hoàn lại bước 1.

### 5.61. Phiếu nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137)

Bản này kèm migration `AddOutpatientAssessments` (tự chạy khi cài): thêm bảng `OutpatientAssessments`, sequence `OutpatientAssessmentNumbers` và cấp quyền mặc định cho vai trò sẵn có. Migration chỉ thêm, không đổi dữ liệu cũ.

- **Quyền mới:** `assessments.record` (lập, ký phiếu) cấp cho vai trò **Điều dưỡng**; `assessments.read` (xem, in) cấp cho **Điều dưỡng, Bác sĩ, Trưởng khoa**. Migration chỉ cấp cho các vai trò hệ thống này và không cấp trùng. **Vai trò do bệnh viện tự tạo** (ví dụ điều dưỡng phòng khám riêng): quản trị vào **Quản trị → Vai trò**, đánh dấu hai quyền trong nhóm *Phiếu nhận định ban đầu ngoại trú* cho vai trò cần dùng. Người dùng đăng xuất rồi đăng nhập lại để thấy menu **Nhận định ngoại trú**.
- **Lượt tiếp nhận:** phiếu dùng chung cấu hình và câu truy vấn lượt tiếp nhận của phiếu đồng thuận (mục 5.6 và các mục tra theo số CCCD, họ tên), không có cấu hình mới. Cấu hình gắn lượt tiếp nhận đang **bật** thì điều dưỡng phải chọn lượt tiếp nhận trong ngày; đang **tắt** thì phiếu lập không gắn lượt. HIS vẫn chỉ được **đọc**, qua API thông tin người bệnh.
- **Chữ ký:** điều dưỡng nên lưu **chữ ký mẫu** ở trang *Tài khoản của tôi* để ký hoàn tất bằng một lần bấm; chưa có chữ ký mẫu thì ký tay trên màn hình mỗi lần.
- **Nội dung phiếu** (QT-KNGT/BM10) đóng kèm phần mềm, có số phiên bản; biểu mẫu đổi lần ban hành thì cần bản phần mềm mới. Mẫu phiếu đồng thuận cùng mã `QT-KNGT-BM10` (nếu bệnh viện đã nhập từ bộ mẫu ví dụ) không còn cần cho việc này; quản trị mẫu phiếu có thể ngừng dùng mẫu đó để điều dưỡng không lập nhầm ở phần Phiếu đồng thuận.
- **Kiểm tra sau khi cài:** đăng nhập tài khoản điều dưỡng → **Nhận định ngoại trú** → **Lập phiếu nhận định** → chọn một người bệnh đã được tiếp nhận hôm nay → thấy lượt tiếp nhận → **Lập phiếu** → nhập, **Ký hoàn tất** → **Xem PDF**. Lập phiếu thứ hai cho người bệnh đó ở lượt khác: các mục dị ứng, trở ngại chăm sóc, tình trạng sinh sống, chiều cao được điền sẵn.
- **Quay về bản trước:** bản phần mềm cũ không đọc bảng mới nên chạy bình thường với CSDL đã có bảng này; không cần gỡ migration.

### 5.62. Danh mục nội kiểm theo từng khoa (quyết định 138)

Mỗi khoa tự quản lý máy đo, que thử, dung dịch chứng của mình; không thấy danh mục của khoa khác. Bản này kèm migration `ScopeQcLotsToDepartments` (tự chạy khi cài):

- Thêm cột khoa cho `QcLots`. Lô dùng chung cũ về khoa đã ghi kết quả với lô đó; nhiều khoa cùng dùng thì **mỗi khoa có một bản** (cùng số lô, hạn dùng, ngưỡng), kết quả đã ghi trỏ sang bản của khoa mình. Số lô, hạn dùng, ngưỡng, đánh giá đã chép trong kết quả **không đổi**; khoa ghi tiếp ngay sau khi cài.
- Lô chưa khoa nào dùng: ghi **Chưa gán khoa**, chỉ Khoa HSH và quản trị thấy. Mở *Nội kiểm đường huyết → Máy đo và lô vật tư*, tab lô, bấm **Sửa** để chọn khoa hoặc ngưng sử dụng.

**Quản trị làm một lần: giao quyền cho người phụ trách của khoa.** Phần mềm không tự cấp quyền này cho mọi điều dưỡng, vì người khai báo sửa được **ngưỡng chấp nhận** dùng để đánh giá Đạt/Không đạt.

1. *Quản trị → Vai trò và quyền*: tạo vai trò riêng (ví dụ *Phụ trách nội kiểm khoa*), nhóm **Nội kiểm đường huyết**, đánh dấu *Khai báo máy đo, lô que thử, lô dung dịch chứng của khoa mình (Khoa HSH: mọi khoa)* (`qc.manage`). **Không** đánh dấu quyền xem xét của Khoa HSH (`qc.review`) hay phạm vi toàn viện: có một trong hai quyền này thì thấy mọi khoa. Bệnh viện muốn mọi điều dưỡng đều khai báo được thì đánh dấu thẳng ở vai trò **Điều dưỡng**.
2. *Quản trị → Người dùng*: thêm vai trò này cho người phụ trách, kiểm tra đúng **Khoa** của tài khoản. Người dùng đăng nhập lại.

**Kiểm tra:** tài khoản phụ trách của một khoa mở *Máy đo và lô vật tư*: chỉ thấy máy, lô của khoa đó. Tài khoản **quản trị** và **Khoa HSH** vẫn thấy mọi khoa.

**Quay về bản trước:** bản phần mềm cũ không ghi được khoa của lô; khôi phục bản sao lưu CSDL trước khi cài, hoặc hoàn tác migration (các bản cùng số lô, mức được gộp lại một lô).

### 5.63. Bản in và nhóm bệnh nhi của phiếu nhận định ngoại trú (quyết định 141)

Bản này kèm migration `AddAssessmentPediatricMonths` (tự chạy khi cài): thêm cột số tháng phân nhóm lúc ký vào `OutpatientAssessments`, cho phép trống, không đổi dữ liệu cũ.

- **Bản in** trình bày như mẫu giấy. PDF được dựng lại mỗi lần in nên phiếu đã ký trước đó cũng in theo bố cục mới; câu trả lời, chữ ký không đổi.
- **Nhóm bệnh nhi/người lớn** do phần mềm tự xếp. Số tháng mặc định **192**, đổi ở *Quản trị → Cấu hình hệ thống → Phiếu nhận định ngoại trú: nhóm bệnh nhi*. Không cần cấu hình gì khi cài.
- **Kiểm tra:** lập phiếu cho một người lớn và một trẻ em, bấm **Xem trước PDF**: mỗi phiếu hai trang, chỉ có phần dinh dưỡng của đúng nhóm.
- **Quay về bản trước:** bản cũ không dùng cột này nên chạy bình thường; không cần gỡ migration.

### 5.64. Xuất PDF phiếu nhận định ngoại trú ra thư mục (quyết định 142)

Bản này kèm migration `AddAssessmentPdfExport` (tự chạy khi cài): thêm vào `OutpatientAssessments` bốn cột ghi lần xuất gần nhất; phiếu đã có được tính là chưa xuất. Không cần cấu hình thêm: dùng chung quy tắc đặt tên của mục 5.51.

- **Quyền:** cần cả *Xuất dữ liệu* (`exports.run`) và quyền xem phiếu nhận định (`assessments.read` hoặc `assessments.record`). Vai trò **Trưởng khoa** có sẵn cả hai; vai trò **Báo cáo** chưa có quyền xem phiếu nhận định, vai trò **Điều dưỡng** chưa có quyền xuất dữ liệu. Muốn vai trò khác xuất được thì quản trị thêm quyền còn thiếu ở *Quản trị → Vai trò*.
- **Từ quyết định 187**, tài khoản có đủ hai quyền mở **Ngoại trú → Xuất PDF** là thấy chung phiếu đăng ký khám bệnh và phiếu nhận định; thiếu quyền xem phiếu nhận định thì chỉ thấy phiếu đăng ký khám bệnh.
- **Kiểm tra:** đăng nhập Trưởng khoa, mở **Nhận định ngoại trú → Xuất PDF**, xuất một phiếu vào thư mục thử: file nằm trong thư mục con `QT-KNGT-BM10`, phiếu rời danh sách **Chưa xuất**.
- **Quay về bản trước:** bản cũ không dùng các cột này nên chạy bình thường; không cần gỡ migration.

### 5.65. Trang Tổng quan gom số liệu các chức năng (quyết định 143)

Không có migration, không cần cấu hình. Thẻ nào hiện là theo quyền của tài khoản; muốn một vai trò thấy thêm chức năng thì cấp quyền chức năng đó ở *Quản trị → Vai trò*.

- **Kiểm tra:** đăng nhập một tài khoản nhiều quyền và một tài khoản ít quyền, mở **Tổng quan**: các thẻ khớp với các nhóm menu tài khoản đó dùng được; số trên thẻ khớp với trang mở từ **Xem**.

### 5.66. Thông báo toàn hệ thống (quyết định 144)

Có migration `AddAnnouncements` (thêm 3 bảng `Announcements`, `AnnouncementReads`, `AnnouncementImages`, không đổi bảng cũ). Vai trò Quản trị hệ thống tự có quyền mới `announcements.manage`; giao cho người khác thì thêm quyền **Soạn, đăng thông báo hiện cho toàn hệ thống** (nhóm Hệ thống) ở *Quản trị → Vai trò và quyền*. Tài khoản đang đăng nhập cần đăng nhập lại để thấy menu mới.

- **Sau mỗi lần cài gói:** mở *Quản trị → Thông báo hệ thống → Tạo thông báo cập nhật*, xem lại nội dung soạn sẵn rồi bấm **Lưu và đăng**.
- **Kiểm tra:** đăng một thông báo thử ở UAT, mở phần mềm bằng một tài khoản nhân viên: hộp thông báo hiện; bấm **Đã hiểu** rồi tải lại trang thì không hiện nữa. Mở kiosk: không có hộp thông báo.

### 5.67. Trao đổi nội bộ (quyết định 145)

Có migration `AddChat` (thêm 7 bảng `ChatConversations`, `ChatMembers`, `ChatMessages`, `ChatImages`, `ChatImageOriginals`, `ChatImageReveals`, `ChatPreferences`; máy đang nhận mọi loại thông báo đẩy thì nhận thêm loại Trao đổi nội bộ). Nội dung tin, hình mã hóa (tên nhóm thì không) bằng khóa `DataProtection:FieldEncryptionKey` đang dùng, không có khóa mới. **Mặc định tắt**: cài xong không có gì thay đổi với người dùng.

- **Bật thử ở UAT trước:** *Quản trị → Cấu hình hệ thống → Trao đổi nội bộ*, bật công tắc, đặt số ngày lưu, điền tên miền email Teams (nếu dùng), bấm **Lưu**. PROD để tắt tới khi bệnh viện đồng ý.
- **Kiểm tra:** hai tài khoản nhân viên nhắn qua lại; tin hiện sau vài giây. Gửi một hình thử, che một chỗ, máy bên kia thấy chỗ che màu đen. Tài khoản đơn vị gửi mẫu và kiosk không có nút Chat.
- **Báo trên điện thoại:** cần đã đặt khóa thông báo đẩy và máy chủ gọi được ra Internet tới dịch vụ thông báo; từng người bật ở *Tài khoản của tôi*. Tin ưu tiên nhắc lại do máy chủ gửi mỗi 2 phút, tối đa 20 phút.
- **Tự xóa:** máy chủ dọn tin quá hạn mỗi giờ. **Bản sao lưu CSDL cũ vẫn còn tin** (đã mã hóa) tới khi bản sao lưu đó hết hạn giữ.
- **Cho mở phần che của hình** (công tắc riêng, mặc định tắt): bật thì người gửi được chọn lưu kèm hình gốc, có thể có thông tin người bệnh. Hình gốc mã hóa, để ở bảng riêng `ChatImageOriginals`, tự xóa sau 7 ngày (bản sao lưu CSDL cũ vẫn còn, đã mã hóa). Người xem nhập lại mật khẩu; nhật ký ghi `Chat.ImageRevealed`, `Chat.ImageRevealFailed`. Thử ở UAT bằng hình giả; **PROD chỉ bật khi lãnh đạo bệnh viện và pháp chế đồng ý bằng văn bản**. Tắt công tắc thì không ai mở được nữa, hình gốc còn lại vẫn tự xóa đúng hạn.
- **Giới hạn gửi:** 60 tin mỗi phút mỗi người (`RateLimiting:ChatPermitLimit`).

### 5.68. Phiếu nhận định ngoại trú chọn sẵn "Không" (quyết định 146)

Không có migration, không có cấu hình. Áp dụng cho phiếu lập sau khi cài. **Kiểm tra:** lập một phiếu nhận định mới ở UAT, các câu Có/Không đã chọn *Không*, câu *Trạng thái tinh thần* để trống.

### 5.69. Phiếu nhận định ngoại trú: hạn kế thừa phiếu lần trước (quyết định 147)

Không có migration. Cài xong áp dụng ngay **365 ngày**; đổi ở *Quản trị → Cấu hình hệ thống → Phiếu nhận định ngoại trú: kế thừa phiếu lần trước*. Dị ứng "Có" luôn được kế thừa; bệnh nhi không kế thừa chiều cao.

### 5.70. Kiểm soát tài khoản HIS (quyết định 149)

Không có migration của phần mềm. Chưa làm các bước dưới thì trang *Quản trị → Tài khoản HIS* báo chưa cấu hình, phần khác không đổi. Chỉ chạy khi phần mềm đọc HIS qua `PatientInfoApi` (`PatientSource__Provider = Api`).

1. **Thủ tục xem quyền** phải có sẵn trên HIS, nhận tên đăng nhập ở tham số đầu tiên và trả về một hoặc nhiều bảng. Phòng CNTT **đọc nội dung thủ tục trước, bảo đảm nó chỉ `SELECT`**, không ghi, không gọi thủ tục khác có ghi. Nếu cột đầu của một bảng giống nhau ở mọi dòng thì phần mềm lấy làm tên thẻ.
2. **Tài khoản SQL riêng**, không dùng chung với `patientinfo_reader` (tài khoản đó vẫn bị cấm `EXECUTE`): sửa và chạy `deploy\sql\07-his-accounts-reader.sql`. Quyền: `SELECT` đúng các cột cần của bảng tài khoản (không có cột mật khẩu) và `EXECUTE` đúng một thủ tục.
3. **Câu truy vấn danh sách**: một câu `SELECT`, không tham số, trả về các cột `AccountName` (bắt buộc), `FullName`, `EmployeeCode`, `Department`, `IsActive` (1 đang dùng, 0 đã khóa). Tối đa 20.000 tài khoản. Ví dụ (tên bảng giả định):

   ```sql
   SELECT tk.TenDangNhap AS AccountName, nv.HoTen AS FullName, nv.MaNhanVien AS EmployeeCode,
          nv.TenKhoa AS Department, tk.HoatDong AS IsActive
   FROM dbo.TaiKhoan AS tk LEFT JOIN dbo.NhanVien AS nv ON nv.NhanVienId = tk.NhanVienId
   ```

4. **Đặt cấu hình** cho `PatientInfoApi` (đặt đủ cả ba, thiếu một thì dịch vụ không khởi động), rồi khởi động lại application pool:

   | Biến | Giá trị |
   |---|---|
   | `PatientInfo__HisAccountConnectionString` | Chuỗi kết nối tới CSDL HIS bằng tài khoản ở bước 2 |
   | `PatientInfo__HisAccountQuery` | Câu ở bước 3 (một dòng) |
   | `PatientInfo__HisAccountPermissionProcedure` | Tên thủ tục, ví dụ `dbo.THU_TUC_XEM_QUYEN` (chỉ tên, không có `EXEC`) |
   | `PatientInfo__HisAccountTimeoutSeconds` | (Tùy chọn) mặc định 25, tối đa 90. ARR mặc định chỉ chờ 30 giây: đặt dài hơn thì tăng cả thời gian chờ của ARR |

5. **Kiểm tra:** mở trang *Tài khoản HIS*, chọn một tài khoản, so với kết quả chạy thủ tục trong SSMS.

Báo *không đọc được*: xem nhật ký `PatientInfoApi`, có mã lỗi SQL (`229` thiếu quyền, `2812` sai tên thủ tục, `208` sai tên bảng, `-2` quá thời gian). Gỡ: xóa cả các biến trên rồi khởi động lại `PatientInfoApi`.

### 5.71. Trao đổi nội bộ, đợt 2 (quyết định 152)

Có migration `AddChatDutyAndEmergency`: thêm bảng `ChatEmergencyTeams`, `ChatEmergencyTeamMembers`, ba cột ở `ChatMessages`, một cột ở `ChatConversations`; dữ liệu cũ giữ nguyên. Trao đổi nội bộ đang tắt thì không có gì thay đổi với người dùng.

- **Cấu hình:** *Quản trị → Cấu hình hệ thống → Trao đổi nội bộ*: giờ bắt đầu ca ngày, ca đêm (mặc định 07:00, 19:00), số phút chờ trước khi tự chuyển (mặc định 5, 0 là tắt), các nhóm cấp cứu.
- **Điều kiện để thấy người đang trực:** khoa có lịch trực tháng đã được duyệt trên phần mềm; khoa không có Trưởng khoa trên phần mềm thì không có người nhận ở bước cuối.
- **Tự chuyển** do máy chủ làm, mỗi 30 giây kiểm một lần; máy chủ dừng quá 2 giờ thì không chuyển tin cũ nữa.
- **Kiểm tra ở UAT:** duyệt một lịch trực thử có hai người trực hôm nay; tài khoản thứ ba gửi tin ưu tiên cho một người, không mở tin; sau khoảng 5 phút người kia nhận bản chuyển. Lập một nhóm cấp cứu thử, bấm gọi, các máy trong nhóm kêu.
- **Quay về bản trước:** bản cũ không dùng các bảng, cột này nên chạy bình thường; không cần gỡ migration.

### 5.72. Tự che thông tin trong hình gửi ở Trao đổi nội bộ (quyết định 153)

Không có migration, không có cấu hình mới; máy chủ API không đổi. Giao diện có thêm thư mục `nhan-chu` (khoảng 5,5 MB): bộ đọc chữ chạy trên trình duyệt của người gửi, máy chủ chỉ phát file.

- **`web.config` riêng:** `ConsentWeb\nhan-chu\web.config` cho phép bộ đọc chữ chạy WebAssembly trong luồng riêng của nó. `cap-nhat-moi-truong.ps1` chép file này mỗi lần cài; `web.config` chính vẫn giữ nguyên như trước. Cài bằng tay thì chép cả file này.
- **Có proxy đứng trước IIS** mà proxy tự đặt `Content-Security-Policy`: chừa đường dẫn `/nhan-chu/`.
- **Kiểm tra:** mở `https://<địa chỉ>/nhan-chu/worker.min.js` thấy nội dung file; gửi thử một hình phiếu giả lập, máy báo *Máy đã che sẵn … chỗ*.
- **Luôn báo "Máy chưa tìm xong":** xem hai mục trên. Người dùng vẫn tự che và gửi được.

### 5.73. Trả lời trích dẫn, tìm tin cũ, báo có bản mới (quyết định 154)

Có migration `AddChatReply`: thêm một cột cho phép trống ở `ChatMessages`; dữ liệu cũ giữ nguyên. Không có cấu hình mới.

- **Báo có bản mới** đọc file `ConsentWeb\version.json` (có sẵn trong gói từ quyết định 67). Mở `https://<địa chỉ>/version.json` phải thấy đúng số gói vừa cài. Cài bằng tay thì chép cả file này.
- **Có tác dụng từ lần cài kế tiếp:** máy đang mở giao diện của gói trước đó chưa có tính năng này, nên lần này vẫn phải nhấn **Ctrl+F5**, hoặc đóng hẳn ứng dụng trên điện thoại rồi mở lại.
- **Dải báo không mất sau khi tải lại:** `index.html` và `version.json` trên máy chủ không cùng gói, hoặc proxy đứng trước giữ bản cũ. Chép lại thư mục `ConsentWeb`.
- **Kiểm tra Trao đổi nội bộ ở UAT:** trả lời một tin, máy bên kia thấy đoạn trích; thu hồi tin gốc thì đoạn trích đổi thành *Tin nhắn đã thu hồi*. Tìm một từ không dấu, bấm kết quả thì tới đúng tin.
- **Quay về bản trước:** bản cũ không dùng cột này nên chạy bình thường; không cần gỡ migration.

### 5.74. Kết quả nguy cấp tự báo qua Trao đổi nội bộ (quyết định 156)

Có migration `AddCriticalChatAlerts`: thêm bảng `CriticalEscalations` và một cột cho phép trống ở `ChatMessages`; dữ liệu cũ giữ nguyên. **Mặc định tắt**: cài xong chưa có gì thay đổi.

- **Bật:** *Quản trị → Cấu hình hệ thống → Trao đổi nội bộ → Tự báo kết quả nguy cấp*. Trao đổi nội bộ phải đang bật. Bật ở UAT trước.
- **Điều kiện để báo đủ người:** khoa nhận có lịch trực tháng đã duyệt; khoa có Trưởng khoa trên phần mềm; Phòng KHTH có tài khoản giữ quyền duyệt lịch trực; lịch trực **toàn viện** của lãnh đạo đã duyệt, tên trùng ô *Tên lịch trực lãnh đạo* (không phân biệt dấu, chữ hoa). Thiếu người ở bước nào thì qua ngay bước sau.
- **Giờ hành chánh** tính thứ Hai đến thứ Sáu, trừ ngày lễ trong danh mục chấm công: nhập ngày lễ đầy đủ.
- **Giới hạn:** chuyển và nhắc trong 2 giờ từ lúc báo. Máy tắt, mất mạng thì không nhận được tin: vẫn gọi điện theo quy trình.
- **Kiểm tra ở UAT:** ghi một kết quả nguy cấp giả lập, không bấm nhận; lần lượt sau 3 phút người trực, Trưởng khoa, rồi KHTH hoặc trực lãnh đạo có tin. Bấm xác nhận đã nhận thì mọi tin ghi người nhận và thôi báo.
- **Quay về bản trước:** bản cũ không dùng bảng, cột này nên chạy bình thường; không cần gỡ migration.

### 5.75. Hình đại diện (quyết định 157)

Có migration `AddUserAvatarCode`: thêm cột `AvatarCode` cho phép trống ở bảng `Users`; dữ liệu cũ giữ nguyên. Không có gì phải cấu hình. Hình vẽ nằm trong giao diện, không lưu ảnh trên máy chủ, không tốn dung lượng.

- **Kiểm tra ở UAT:** chọn hình bằng một tài khoản, đăng nhập tài khoản khác mở Trao đổi nội bộ thì thấy hình đó.
- **Quay về bản trước:** bản cũ không dùng cột này nên chạy bình thường; không cần gỡ migration.

### 5.76. Giao diện theo dịp lễ (quyết định 159)

Không migration. **Mặc định tắt**: bật ở **Quản trị → Cấu hình hệ thống → Giao diện theo dịp lễ, kỷ niệm**, nhập ngày thành lập bệnh viện nếu muốn có dịp kỷ niệm. Ngày tính theo giờ của máy chủ đổi sang UTC+7. Bảng âm lịch có đến năm 2050.

- **Kiểm tra ở UAT:** bấm **Xem thử** từng dịp (chỉ đổi trên máy đang mở), rồi bật và lưu.
- **Quay về giao diện thường:** tắt công tắc rồi lưu; máy đang mở đổi lại trong vòng 30 phút hoặc khi tải lại trang.

### 5.77. Ngưng sử dụng, xóa hồ sơ người bệnh (quyết định 164)

Có migration `AddPatientDeactivation`: thêm hai cột cho phép trống ở bảng `Patients`; dữ liệu cũ giữ nguyên. Quyền mới *Ngưng sử dụng, mở lại, xóa hồ sơ người bệnh* tự có ở vai trò Quản trị hệ thống; muốn giao người khác thì cấp ở **Quản trị → Vai trò và quyền**.

- **Kiểm tra ở UAT:** tạo hồ sơ giả lập, ngưng sử dụng, tìm lại không thấy; đánh dấu **Hiện cả hồ sơ ngưng sử dụng** thì thấy và mở lại được. Hồ sơ đã có phiếu thì phần mềm không cho xóa.
- **Quay về bản trước:** bản cũ không biết hai cột này nên hồ sơ đã ngưng dùng lại như thường; không cần gỡ migration. Hồ sơ đã xóa thì không có lại.

### 5.78. Phiếu nhận định ngoại trú dành cho bác sĩ (quyết định 165)

- **Migration `AddDoctorAssessments`:** thêm cột `Kind` ở bảng `OutpatientAssessments` (phiếu đã có là `Nurse`), chỉ mục duy nhất theo người bệnh, lượt tiếp nhận và loại phiếu, cấp quyền mới `assessments.record_doctor` cho vai trò hệ thống **Bác sĩ**. Vai trò bệnh viện tự tạo cho bác sĩ, và **Trưởng khoa** nếu cũng lập phiếu: quản trị cấp ở **Quản trị → Vai trò và quyền**. Tài khoản đang mở phải đăng nhập lại mới có quyền mới.
- Không có cấu hình thêm. Số tháng phân nhóm bệnh nhi (mục 5.63) dùng chung cho hai phiếu.
- **Lùi CSDL về trước migration này** không làm được khi một lượt đã có cả hai phiếu (lệnh dừng, không xóa phiếu); dùng bản sao lưu trước khi cài.
- **Kiểm tra sau khi cài:** điều dưỡng lập và ký một phiếu; bác sĩ cùng khoa mở phiếu đó → **Lập phiếu bác sĩ** → mức nguy cơ đã chọn sẵn → **Ký hoàn tất** → **Xem PDF**.

### 5.79. Đề xuất thời gian ký, menu Ngoại trú (quyết định 176)

- **Migration `AddSigningTimeRequests`:** thêm bảng `SigningTimeRequests`, hai cột cho phép trống (`ConsentSignatures.ApprovedAtUtc`, `OutpatientAssessments.ApprovedSigningAtUtc`), cấp quyền `signingtime.approve_department` cho vai trò hệ thống **Trưởng khoa** và `signingtime.approve_planning` cho **Phòng KHTH (lịch trực)**. Vai trò bệnh viện tự tạo: cấp ở **Quản trị → Vai trò và quyền**, nhóm *Thời gian ký*. Người dùng đăng xuất rồi đăng nhập lại để thấy menu.
- **Quyền đề xuất** `signingtime.propose` (*Đề xuất thời gian ký trên phiếu đang chờ mình ký*) **không tự cấp cho vai trò nào** ngoài Quản trị hệ thống: bệnh viện chọn vai trò được dùng ở **Quản trị → Vai trò và quyền**, nhóm *Thời gian ký*. Chưa cấp thì nhân viên không thấy nút.
- Phiếu in chỉ ghi giờ được duyệt, không có chữ phân biệt với giờ ký thực tế; giờ thực tế, lý do, người duyệt xem trong phần mềm. **Trước khi dùng ở PROD, Phòng Pháp chế cần đồng ý cách ghi này.**
- Menu **Phiếu đồng thuận** đổi thành **Ngoại trú**, có thêm **Nhận định ban đầu**. Đường dẫn trang không đổi.
- **Quay về bản trước:** không cần gỡ migration; phiếu ký với giờ được duyệt sẽ in lại theo giờ thực tế (PDF đã ký của phiếu người bệnh ký giữ nguyên).
- **Kiểm tra sau khi cài:** nhân viên đề xuất giờ trên một phiếu giả lập; Trưởng khoa rồi Phòng KHTH duyệt; nhân viên ký; xem PDF.

### 5.80. Cảnh báo mã thẻ BHYT (quyết định 177)

Phải phát hành phiên bản mới của mẫu QT-KNGT-BM03 (mục 5.4). Chưa phát hành thì phiếu vẫn báo câu cũ.

### 5.81. Hạn ký của nhân viên (quyết định 178)

Có migration `AddSigningTimeNotes` (thêm 2 cột cho phép trống, không đổi dữ liệu cũ). Cài xong hạn ký là 0, chưa ai bị chặn. Bật theo thứ tự:

1. **Quản trị → Vai trò và quyền**: cấp *Đề xuất thời gian ký* cho các vai trò có ký phiếu; kiểm tra Trưởng khoa và Phòng KHTH có quyền duyệt.
2. Mở một phiếu có lượt tiếp nhận, xem giờ tiếp nhận có đúng **giờ và phút**. Hệ thống bệnh viện chỉ trả ngày (00:00) thì **chưa được đặt hạn ký**: mọi phiếu sẽ bị tính là quá hạn.
3. **Quản trị → Cấu hình hệ thống → Thời gian ký của nhân viên**: nhập hai số phút, bấm **Lưu**. Đặt lại 0 là bỏ giới hạn ngay.

### 5.82. Nhắc bước trước còn thiếu (quyết định 179)

Không phải cấu hình. Phần mềm tìm phiếu đăng ký theo mã mẫu `QT-KNGT-BM03`; mẫu này ngưng sử dụng thì không nhắc.

### 5.83. Phiếu ngoại trú theo mốc thời gian (quyết định 180)

Không phải cấu hình. Hệ thống bệnh viện chỉ trả ngày tiếp nhận (00:00) thì số phút từ lúc tiếp nhận không dùng được.

### 5.84. Báo bác sĩ đã khám mà chưa lập phiếu nhận định (quyết định 181)

Cần: `PatientInfoApi` cùng gói; phần mềm phiếu đọc HIS qua API (`PatientSource__Provider` là `Api`; đọc thẳng view theo mục 5.50 thì chức năng này không dùng được); đã bật **Trao đổi nội bộ**. Chỉ đọc HIS. Làm trên UAT trước; trên máy thật thì đo lại ngoài giờ cao điểm và báo trước nhà cung cấp HIS.

1. **Viết câu truy vấn** một câu `SELECT`, lọc theo một số tiếp nhận `@EncounterNo`, trả ba cột:

   | Cột | Ý nghĩa |
   |---|---|
   | `StartedAt` | Giờ bác sĩ **bắt đầu khám** (giờ bệnh viện). Chưa khám thì để trống |
   | `DoctorCode` | Mã bác sĩ khám trên HIS, trùng ô **Mã HIS** của tài khoản |
   | `DoctorName` | Tên bác sĩ, chỉ để quản trị nhận ra người cần khai mã (có thể bỏ cột này) |

   Ví dụ (tên bảng, cột là giả định):

   ```sql
   SELECT BatDauKham AS StartedAt, MaBacSi AS DoctorCode, TenBacSi AS DoctorName
   FROM dbo.LuotKham
   WHERE SoTiepNhan = CAST(@EncounterNo AS varchar(50))
   ```

   `CAST` về **đúng kiểu** của cột số tiếp nhận trên HIS (cột là `nvarchar` thì bỏ `CAST`, là số thì `TRY_CAST(@EncounterNo AS bigint)`); khác kiểu thì SQL Server có thể quét cả bảng thay vì dùng chỉ mục.
2. **Đo trước khi bật.** Trong SSMS, bật *Include Actual Execution Plan*, chạy với một số tiếp nhận thử:

   ```sql
   DECLARE @EncounterNo nvarchar(50) = N'<số tiếp nhận thử>';
   SET STATISTICS IO, TIME ON;
   <câu truy vấn>;
   SET STATISTICS IO, TIME OFF;
   ```

   Đạt khi kế hoạch có **Index Seek** ở bảng lượt khám và *elapsed time* dưới 500 ms. Có *Table Scan* hoặc *Clustered Index Scan* thì **không bật**: sửa kiểu ở `CAST`, hoặc nhờ nhà cung cấp HIS cho view hay chỉ mục phù hợp.
3. **Quyền đọc:** cấp `SELECT` cho tài khoản đọc trên bảng/view lượt khám (cuối `deploy\sql\04-patientinfo-reader.sql`).
4. **Đặt biến** (hàm `Set-PoolEnv` ở mục 5.5 bước 4) rồi khởi động lại `PatientInfoApi`:

   ```powershell
   $examQuery = @'
   <dán câu truy vấn đã đo>
   '@
   $examQuery = ($examQuery -replace '\s+', ' ').Trim()
   Set-PoolEnv PatientInfoApi 'PatientInfo__ExaminationQuery' $examQuery
   Restart-WebAppPool PatientInfoApi
   ```
5. **Kiểm tra** (chỉ in số lượt và thời gian):

   ```powershell
   $key = (Get-WebConfiguration -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "system.applicationHost/applicationPools/add[@name='PatientInfoApi']/environmentVariables/add[@name='PatientInfo__ApiKeys__0']").value
   $body = @{ encounterNos = @('<số tiếp nhận thử>') } | ConvertTo-Json
   $t = Measure-Command { $script:r = Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5081/api/v1/examinations/search -Headers @{ 'X-Api-Key' = $key } -ContentType 'application/json' -Body $body }
   @($r.items).Count; [int]$t.TotalMilliseconds
   ```

   `(404)`: `PatientInfoApi` còn bản cũ. `(501)`: chưa đặt `PatientInfo__ExaminationQuery`. `(503)`: câu truy vấn lỗi, thiếu quyền đọc hoặc quá 5 giây.
6. **Khai Mã HIS** cho các bác sĩ (*Quản trị → Người dùng*), rồi bật ở *Cấu hình hệ thống → Báo bác sĩ chưa lập phiếu nhận định*. Cuối thẻ ghi thời gian lần hỏi HIS gần nhất và mã bác sĩ còn thiếu.

**Ngưng ngay:** tắt công tắc, có hiệu lực trong vòng 30 giây, không cần khởi động lại.

**Quay về bản trước:** tắt công tắc trước. Bản cũ chạy được trên CSDL đã có migration này; không cần gỡ migration.

### 5.85. Đề xuất thời gian ký nhắn qua Trao đổi nội bộ (quyết định 182)

Có migration `AddChatSigningTimeRequest` (thêm một cột cho phép trống ở `ChatMessages`; dữ liệu cũ giữ nguyên). Không có cấu hình riêng: có hiệu lực khi đã bật **Trao đổi nội bộ**. Đang tắt thì người duyệt vẫn nhận thông báo đẩy như trước. Người duyệt cần có vai trò mang quyền duyệt; tài khoản chỉ có vai trò Quản trị hệ thống không được nhắn.

### 5.86. Lập trễ, nhắc điều dưỡng, thứ tự thời gian (quyết định 183, 184, 185)

Có migration `AddNurseAssessmentAlerts` (thêm bảng `NurseAssessmentAlerts` và một cột cho phép trống ở `OutpatientAssessments`; dữ liệu cũ giữ nguyên). Cài xong mọi mục đều **chưa áp dụng**. Bật ở **Quản trị → Cấu hình hệ thống**, UAT trước:

1. **Lập trễ, lập bù**: đặt số phút và số ngày.
2. **Nhắc điều dưỡng**: cần Trao đổi nội bộ đang bật.
3. **Thứ tự thời gian** (thẻ *Thời gian ký của nhân viên*): trước khi bật, kiểm tra quyền đề xuất và duyệt như mục 5.81. Quy định của điều dưỡng, bác sĩ cần câu truy vấn giờ khám (mục 5.84); chưa cấu hình thì chỉ xét được *trước phiếu của bác sĩ*.
   Từ quyết định 186, mỗi quy định chọn **Tắt**, **Cảnh báo** hoặc **Chặn**; chỉ mức Chặn mới cần quyền đề xuất và duyệt. Quy định đã bật ở gói 306 thành **Chặn** sau khi nâng cấp: muốn cảnh báo thì chọn lại. Không có migration.

HIS chỉ trả ngày tiếp nhận hoặc ngày khám (00:00) thì phần mềm không xét số phút và thứ tự theo giờ đó.

### 5.87. Đẩy PDF phiếu đã ký lên HIS (quyết định 196, 205, 206, 207, 208)

Có migration `AddEmrFiling` (thêm ba bảng `EmrFilingPlaces`, `HisAccountLinks`, `EmrSubmissions`; dữ liệu cũ giữ nguyên). Quyết định 205 thêm migration `AddEmrInpatientFolders` (một cột ở `EmrFilingPlaces`, nơi lưu đã chọn từ trước tính là ngoại trú; ba cột ở `EmrSubmissions` ghi chỗ đã gửi, phiếu gửi trước đó để trống). Quyết định 206 thêm migration `AddEmrAutomaticSending` (năm cột ở `EmrSubmissions`; chỉ mục để tìm phiếu tới lượt gửi và để đối chiếu, trong đó hai chỉ mục đang có được tạo lại). Quyết định 207 thêm migration `AddEmrSubmissionFolder` (một cột ở `EmrSubmissions` ghi ID vị trí đã gửi, phiếu gửi trước đó để trống). Cài gói như thường lệ (mục 5.10). Cài xong chức năng **tắt**: không có trang *Đẩy lên HIS*, không có gì gửi sang HIS. Máy đang bật gửi tay thì vẫn gửi tay như cũ, phần **tự gửi** (phần D) tắt.

**Hai lớp bảo vệ bệnh án thật:** `EmrSend__Target` phải ghi rõ nối tới HIS nào, và `ConsentApi` không khởi động nếu giá trị đó không khớp môi trường.

| `EmrSend__Target` | Nối tới | Dùng ở |
|---|---|---|
| (không đặt) | Chức năng tắt; các biến `EmrSend__*` khác không được đọc | mọi máy |
| `Simulated` | HIS giả lập trong phần mềm: không gọi mạng, không cần biến nào khác. Để tập thao tác | máy có `App__EnvironmentLabel` (UAT) |
| `Test` | HIS thử nghiệm | máy có `App__EnvironmentLabel` (UAT) |
| `Production` | HIS đang chạy | máy **không** có `App__EnvironmentLabel` |

**A. Tập thao tác với HIS giả lập (UAT).** Windows PowerShell **Run as Administrator**, hàm `Set-PoolEnv` như mục 5.44. UAT chung máy với Prod thì ở mọi lệnh, mọi chỗ ghi tên pool trong mục này, thay `ConsentApi` bằng `ConsentApi-UAT`; để nguyên là đổi cấu hình của Prod, `ConsentApi` của Prod không khởi động được:

```powershell
Set-PoolEnv ConsentApi 'EmrSend__Target' 'Simulated'
Restart-WebAppPool ConsentApi
```

Rồi làm phần C. Tài khoản, mật khẩu HIS nhập gì cũng được (mật khẩu `sai` để thử câu báo sai); **đừng nhập mật khẩu HIS thật**. Giấy cam kết nhập viện: lần gửi đầu của mỗi lượt tiếp nhận luôn báo HIS chưa có bệnh án nội trú, gửi lại thì lên, để tập cả hai tình huống. Khi nối HIS giả lập, *Cấu hình hệ thống* có thêm ô **Diễn thử với HIS giả lập** để xem phần mềm làm gì khi HIS không trả lời, từ chối quyền, hoặc ghi xong nhưng mất trả lời.

**B. Nối HIS thử nghiệm (UAT).** Phòng CNTT chuẩn bị:

1. **Tài khoản SQL riêng** trên CSDL HIS thử nghiệm, quyền tối thiểu. Không dùng tài khoản đọc của `PatientInfoApi`:

   ```sql
   -- Tên bảng là ví dụ: thay theo CSDL của HIS.
   CREATE LOGIN emr_ghi WITH PASSWORD = '<mật khẩu mạnh>', CHECK_POLICY = ON;
   USE CSDL_BENH_VIEN;
   CREATE USER emr_ghi FOR LOGIN emr_ghi;
   GRANT SELECT ON dbo.BANG_NGUOI_BENH TO emr_ghi;
   GRANT SELECT ON dbo.BANG_TIEP_NHAN TO emr_ghi;
   GRANT SELECT ON dbo.BANG_LOAI_TAI_LIEU TO emr_ghi;
   GRANT SELECT ON dbo.BANG_THU_MUC TO emr_ghi;
   GRANT SELECT, INSERT ON dbo.BANG_DINH_KEM TO emr_ghi;
   DENY UPDATE, DELETE, ALTER, EXECUTE TO emr_ghi;
   ```

   Bảng đính kèm phải có chỉ mục theo lượt tiếp nhận: mỗi lần gửi, `RecordQuery` đếm file của lượt đó và `AttachedQuery` tìm lại bản đính kèm trong lượt đó. Không có chỉ mục thì SQL Server đọc cả bảng, làm chậm HIS: hỏi đơn vị HIS trước khi thêm.
2. **Năm câu SQL**, chạy thử trong SSMS trước. Mỗi câu một lệnh, không có `;` ở giữa, không dùng chú thích `--`. **Tên cột kết quả phải đúng như ví dụ** (đặt bằng `AS`); chỉ `GroupName`, `ParentId`, `ExistingDocuments` là không bắt buộc; thiếu `ExistingDocuments` thì phần mềm không tự gửi (phần D). Tham số là `nvarchar`: cột mã trong HIS là `varchar` thì viết `CAST(@EncounterNo AS varchar(50))` (tương tự cho `@PatientCode`, `@AttachmentId`), nếu không SQL Server có thể quét cả bảng thay vì dùng chỉ mục. Xem kế hoạch thực thi trước khi dùng:

   ```sql
   -- DocumentTypeQuery
   SELECT l.Id, l.Ma AS Code, l.Ten AS Name FROM dbo.BANG_LOAI_TAI_LIEU AS l ORDER BY l.Ten
   -- FolderQuery: cây ngoại trú từ thư mục gốc trở xuống; ParentId (nên có) là ID thư mục cha, để có ô Nhóm hồ sơ
   WITH cay AS (
     SELECT m.Id, m.Ten, m.Nhom, m.ThuMucChaId, m.ThuTu FROM dbo.BANG_THU_MUC AS m WHERE m.Ma = N'<mã thư mục gốc ngoại trú>'
     UNION ALL
     SELECT c.Id, c.Ten, c.Nhom, c.ThuMucChaId, c.ThuTu FROM cay JOIN dbo.BANG_THU_MUC AS c ON c.ThuMucChaId = cay.Id AND c.Id <> cay.Id)
   SELECT Id, Ten AS Name, Nhom AS GroupName, ThuMucChaId AS ParentId FROM cay ORDER BY ThuTu
   -- RecordQuery: phải ra đúng một lượt; ExistingDocuments (nên có; muốn tự gửi thì phải có) để phần mềm hỏi lại khi lượt đã có file cùng loại
   -- ở đúng vị trí đó
   SELECT n.Id AS PatientId, t.Id AS EncounterId,
          (SELECT COUNT(*) FROM dbo.BANG_DINH_KEM AS d
           WHERE d.TiepNhanId = t.Id AND d.LoaiTaiLieuId = @DocumentTypeId AND d.ThuMucId = @FolderId) AS ExistingDocuments
   FROM dbo.BANG_TIEP_NHAN AS t JOIN dbo.BANG_NGUOI_BENH AS n ON n.Id = t.NguoiBenhId
   WHERE t.MaLuot = @EncounterNo AND n.MaNguoiBenh = @PatientCode
   -- AttachedQuery: @EncounterNo (nên có, từ gói 330) để chỉ xem file của lượt này, không cần chỉ mục theo cột ghi @AttachmentId
   SELECT TOP 1 1 AS Co FROM dbo.BANG_TIEP_NHAN AS t JOIN dbo.BANG_DINH_KEM AS d ON d.TiepNhanId = t.Id
   WHERE t.MaLuot = @EncounterNo AND d.MaDoiChieu = @AttachmentId
   -- InsertCommand: giá trị cố định của HIS viết thẳng trong câu
   INSERT INTO dbo.BANG_DINH_KEM (MaDoiChieu, LoaiTaiLieuId, ThuMucId, NguoiBenhId, TiepNhanId, TenTep, DuongDan, NguoiTao, ThoiDiemGhi)
   VALUES (@AttachmentId, @DocumentTypeId, @FolderId, @PatientId, @EncounterId, @FileName, @FilePath, @EmployeeId, GETDATE())
   ```

   Máy đã đặt `EmrSend__AttachedQuery` chỉ lọc theo `@AttachmentId` thì vẫn chạy; nên đổi sang câu trên khi cột đó không có chỉ mục. Gói trước 330 chưa có `@EncounterNo` ở câu này: cài gói mới rồi mới đổi câu.

   **Nhóm hồ sơ (quyết định 207, từ gói 332).** Người chọn nơi lưu chọn nhóm hồ sơ trước, ô vị trí chỉ hiện các mục bên dưới nhóm đó. Nhóm là thư mục có thư mục con trong kết quả của `FolderQuery`, không phải khai báo gì thêm: câu phải trả cột `ParentId` và trả cả thư mục cha, kể cả thư mục gốc. Thư mục gốc có thư mục con chỉ làm nhóm, đứng một mình thì tự là một nhóm; thư mục cấp giữa vừa là nhóm vừa chọn làm vị trí được, nên HIS không cho đính kèm vào thư mục nào thì dặn người chọn. Câu đặt từ trước vẫn chạy. Câu không trả thư mục cha nào thì không có ô nhóm, vị trí hiện thành một danh sách. Câu có trả thư mục cha mà thiếu thư mục gốc thì thư mục cha trên cùng chỉ còn là nhóm, mẫu đang lưu ở đó hiện *Chỉ là nhóm hồ sơ, chọn vị trí bên trong*: đổi sang câu mẫu rồi chọn lại. Máy theo quyết định 208 (đoạn dưới) thì giữ nguyên câu, chỉ bấm **Đổi** rồi chọn vị trí bên trong.

   **Loại tài liệu là mục trên cùng của cây (quyết định 208, từ gói 334).** Muốn ba ô nối nhau theo thư mục cha (nhóm hồ sơ là mục ngay dưới loại tài liệu, vị trí là mục ngay dưới nhóm) thì `DocumentTypeQuery` trả các thư mục gốc của cây, còn `FolderQuery`, `InpatientFolderQuery` trả hai cấp bên dưới và **bỏ thư mục gốc**, cột `ParentId` vẫn giữ ID thư mục gốc. Nhóm không có mục con thì vị trí là chính nhóm đó. Mục nằm sâu hơn không hiện để chọn; cần chọn cả các mục đó thì tăng số 2 ở `cay.Cap < 2`, ô vị trí hiện chúng lùi vào dưới mục cha. Phần mềm tự nhận ra khi mọi thư mục ở gốc cây đều có `ParentId` là ID của một loại; còn một thư mục không thuộc loại nào thì nhóm hồ sơ hiện như đoạn trên, không lọc theo loại. Khi đó `@DocumentTypeId`, `@DocumentTypeCode`, `@DocumentTypeName`, `@ParentKey` mang thư mục gốc chứ không phải loại tài liệu của HIS, nên câu đếm file trùng và câu ghi phải tự lấy loại thật:

   ```sql
   -- DocumentTypeQuery
   SELECT m.Id, m.Ma AS Code, m.Ten AS Name FROM dbo.BANG_THU_MUC AS m WHERE m.Ma IN (N'<mã thư mục gốc ngoại trú>', N'<mã thư mục gốc nội trú>') ORDER BY m.ThuTu
   -- FolderQuery: thư mục gốc là cấp 0, nhóm hồ sơ cấp 1, vị trí cấp 2
   WITH cay AS (
     SELECT m.Id, m.Ten, m.Nhom, m.ThuMucChaId, m.ThuTu, 0 AS Cap FROM dbo.BANG_THU_MUC AS m WHERE m.Ma = N'<mã thư mục gốc ngoại trú>'
     UNION ALL
     SELECT c.Id, c.Ten, c.Nhom, c.ThuMucChaId, c.ThuTu, cay.Cap + 1 FROM cay JOIN dbo.BANG_THU_MUC AS c ON c.ThuMucChaId = cay.Id AND c.Id <> cay.Id
     WHERE cay.Cap < 2)
   SELECT Id, Ten AS Name, Nhom AS GroupName, ThuMucChaId AS ParentId FROM cay WHERE Cap > 0 ORDER BY ThuTu
   -- RecordQuery: đếm theo loại thật của HIS thay cho @DocumentTypeId
   … AND d.LoaiTaiLieuId = (SELECT l.Id FROM dbo.BANG_LOAI_TAI_LIEU AS l WHERE l.Ma = N'<mã loại của HIS>') AND d.ThuMucId = @FolderId …
   -- InsertCommand
   INSERT INTO dbo.BANG_DINH_KEM (MaDoiChieu, LoaiTaiLieuId, ThuMucId, NguoiBenhId, TiepNhanId, TenTep, DuongDan, NguoiTao, ThoiDiemGhi)
   SELECT @AttachmentId, l.Id, @FolderId, @PatientId, @EncounterId, @FileName, @FilePath, @EmployeeId, GETDATE()
   FROM dbo.BANG_LOAI_TAI_LIEU AS l WHERE l.Ma = N'<mã loại của HIS>'
   ```

   Ba câu nội trú (bước 5) viết theo cùng cách. Mọi mẫu khi đó ghi chung một loại vào HIS; đang dùng nhiều loại thì câu đếm và câu ghi phải tự chọn loại, ví dụ theo `@FolderId`. HIS có cột khóa cha thì thay đuôi mã thư mục gốc bằng mã loại thật: `LEFT(@ParentKey, LEN(@ParentKey) - LEN(@DocumentTypeCode)) + RTRIM(l.Ma)`, dùng chung cho phiếu ngoại trú và giấy nội trú. Đổi các câu đếm, câu ghi trước (`RecordQuery`, `InsertCommand`; đã làm bước 5 thì cả `InpatientRecordQuery`, `InpatientInsertCommand`) rồi mới đổi các câu lấy danh mục, khởi động lại pool một lần sau cùng, rồi chọn lại nơi lưu của từng mẫu. Bảng nơi lưu và trang *Đẩy lên HIS* ghi tên thư mục gốc, không phải loại ghi vào HIS. Muốn quay lại câu ghi cũ thì làm ngược: đặt lại các câu lấy danh mục, khởi động lại pool, chọn lại từng mẫu, sau cùng mới đặt lại các câu đếm, câu ghi cũ rồi khởi động lại pool lần nữa. Làm khác thứ tự thì HIS nhận ID thư mục gốc ở cột loại tài liệu.

   **Nhiều mẫu chung một loại tài liệu:** từ gói 332 phần mềm đếm file trùng theo loại tài liệu **và** vị trí, nên `RecordQuery` và `InpatientRecordQuery` (bước 5) có thêm điều kiện `@FolderId` như câu mẫu. Gói trước 332 chưa có `@FolderId`: cài gói mới rồi mới đổi câu, và đổi ngay sau khi cài. Câu cũ chỉ đếm theo loại vẫn chạy, nhưng hai mẫu chung loại mà khác vị trí thì phiếu gửi sau của cùng lượt luôn bị hỏi lại, không tự gửi, và câu báo ghi tên vị trí dù vị trí đó chưa có file. Phiếu gửi từ gói trước 332 chưa ghi vị trí nên phần mềm không nhận ra là file của mình: gửi thêm vào đúng vị trí đó thì bị hỏi lại. Phiếu gửi trước khi đổi sang, hoặc đổi khỏi, cách chọn của quyết định 208 cũng bị hỏi lại như vậy.

   Đổi câu lấy loại tài liệu hoặc câu lấy cây khi đã có mẫu chọn nơi lưu: mở trang *Nơi lưu trên HIS*, bấm **Đổi** ở từng mẫu để chọn lại. Chưa chọn lại thì phiếu của mẫu đó vẫn lên HIS theo loại tài liệu và vị trí cũ (máy theo quyết định 208: loại nằm sẵn trong câu ghi, chỉ vị trí là cũ).

   Tham số của câu ghi, tất cả là chuỗi:

   | Tham số | Giá trị |
   |---|---|
   | `@AttachmentId` | Mã đối chiếu phần mềm sinh cho mỗi bản ký (UUID). **Phải ghi vào một cột** để `AttachedQuery` tìm lại |
   | `@DocumentTypeId`, `@DocumentTypeCode`, `@DocumentTypeName` | Loại tài liệu đã chọn cho mẫu phiếu |
   | `@FolderId`, `@FolderGroupName` | ID và cột `GroupName` của chính thư mục đã chọn (không phải ô Nhóm hồ sơ); `GroupName` có thể trống |
   | `@PatientId`, `@EncounterId` | Kết quả của `RecordQuery`; giấy nội trú thì của `InpatientRecordQuery` (bước 5) |
   | `@InpatientId` | ID bệnh án nội trú; phiếu ngoại trú thì luôn là `0`, kể cả khi lượt đó đã có bệnh án nội trú |
   | `@EncounterNo`, `@PatientCode` | Số tiếp nhận, mã y tế của phiếu. `AttachedQuery` chỉ có `@AttachmentId` và `@EncounterNo` (số tiếp nhận lúc ghi bản đó) |
   | `@FileName`, `@FileTitle`, `@FileType` | Tên tệp có đuôi, tên không có đuôi, `.pdf` |
   | `@FilePath` | Đường dẫn dịch vụ lưu tệp của HIS trả về |
   | `@EmployeeId` | Mã nhân viên HIS của người gửi |
   | `@ParentKey` | Số tiếp nhận (giấy nội trú: số bệnh án) + ID thư mục + `GroupName` của thư mục + mã loại tài liệu |
   | `@FormNo`, `@TemplateName` | Số phiếu, tên mẫu phiếu |

3. **Hai địa chỉ dịch vụ của HIS thử nghiệm**, chép nguyên (kể cả dấu `/` ở cuối). Tài liệu của HIS không ghi địa chỉ thuộc hệ thống thử nghiệm hay đang chạy thì hỏi đơn vị HIS trước khi đặt; UAT không dùng địa chỉ của HIS đang chạy:
   - Xác thực tài khoản: phần mềm gửi `POST`, thân JSON `{"username":"…","password":"…"}` có khai báo độ dài (`Content-Length`). Đúng khi HIS trả HTTP 200, `success` đúng, `code` là `"00"`, có `data.employeeid`.
   - Lưu tệp: phần mềm gửi `POST` `multipart/form-data`, trường `file`, như curl hay Postman. HIS trả đường dẫn tệp dạng văn bản, có hay không có dấu nháy kép đều được.

   Địa chỉ phải là `https://`. Dịch vụ trong mạng nội bộ chỉ có `http://` thì đặt thêm `EmrSend__AllowInsecureHttp` = `true`, thiếu là `ConsentApi` không khởi động. Khi đó mật khẩu HIS và PDF đi không mã hóa giữa hai máy chủ: chỉ chấp nhận trên mạng nội bộ tin cậy, nên đề nghị đơn vị HIS mở `https://` trước khi dùng ở PROD.
4. **Đặt biến** cho pool `ConsentApi` rồi khởi động lại pool. Mật khẩu nhập ẩn, không ghi ra màn hình. Câu SQL có dấu nháy đơn (ví dụ `N'…'` trong câu lấy cây) thì gõ mỗi dấu thành hai dấu `''` liền nhau, hoặc dùng here-string như mục 5.5 bước 4; để nguyên là biến bị cắt ngang:

   ```powershell
   $pw = [System.Net.NetworkCredential]::new('', (Read-Host 'Mat khau emr_ghi' -AsSecureString)).Password
   Set-PoolEnv ConsentApi 'EmrSend__ConnectionString' "Server=tcp:MAY_SQL_HIS,1433;Database=CSDL_BENH_VIEN;User Id=emr_ghi;Password=$pw;Encrypt=True;TrustServerCertificate=True"
   Remove-Variable pw
   # Mỗi câu một dòng, lần lượt: DocumentTypeQuery, FolderQuery, RecordQuery, AttachedQuery, InsertCommand
   Set-PoolEnv ConsentApi 'EmrSend__DocumentTypeQuery' '<câu 1>'
   Set-PoolEnv ConsentApi 'EmrSend__FolderQuery' '<câu 2>'
   Set-PoolEnv ConsentApi 'EmrSend__RecordQuery' '<câu 3>'
   Set-PoolEnv ConsentApi 'EmrSend__AttachedQuery' '<câu 4>'
   Set-PoolEnv ConsentApi 'EmrSend__InsertCommand' '<câu 5>'
   Set-PoolEnv ConsentApi 'EmrSend__LoginUrl' '<địa chỉ xác thực, chép nguyên cả http:// hoặc https://>'
   Set-PoolEnv ConsentApi 'EmrSend__UploadUrl' '<địa chỉ lưu tệp, chép nguyên cả http:// hoặc https://>'
   # Chỉ khi hai địa chỉ trên là http:// trong mạng nội bộ
   # Set-PoolEnv ConsentApi 'EmrSend__AllowInsecureHttp' 'true'
   Set-PoolEnv ConsentApi 'EmrSend__Target' 'Test'
   Restart-WebAppPool ConsentApi
   ```

   `EmrSend__TimeoutSeconds` (tùy chọn): mặc định 25, từ 5 đến 120. ARR mặc định chỉ chờ 30 giây: đặt dài hơn thì tăng cả thời gian chờ của ARR. Nơi lưu, liên kết tài khoản, lịch sử gửi được giữ **riêng cho từng loại HIS**: chuyển từ `Simulated` sang `Test` thì chọn nơi lưu và liên kết lại. Tự gửi (phần D) đã bật lúc diễn thử thì tắt theo, phải bật lại.

5. **Bệnh án nội trú (quyết định 205)**, cho mẫu `40-BV2`. Làm sau khi phiếu ngoại trú đã gửi được. Ba câu dưới đây tách riêng, năm câu ở bước 2 giữ nguyên (trừ `AttachedQuery` khi HIS mở lượt mới, xem bên dưới): thiếu hoặc sai một câu thì chỉ giấy này chưa gửi được, phiếu ngoại trú vẫn gửi. **Máy theo quyết định 208 (bước 2) thì không chép nguyên ba câu này**, nếu không HIS nhận ID thư mục gốc ở cột loại tài liệu: `InpatientFolderQuery` viết như `FolderQuery` ở đoạn đó với mã thư mục gốc nội trú, hai câu còn lại chỉ đổi chỗ lấy loại như `RecordQuery`, `InsertCommand` ở đoạn đó. Quy tắc viết câu như bước 2, dấu nháy đơn như bước 4:

   ```sql
   -- Tên bảng, cột là ví dụ. Quyền đọc theo cột: chỉ ba cột cần dùng
   GRANT SELECT ON dbo.BANG_NOI_TRU (Id, SoNoiTru, TiepNhanId) TO emr_ghi;
   -- InpatientFolderQuery: như FolderQuery, thư mục gốc là gốc của cây nội trú
   WITH cay AS (
     SELECT m.Id, m.Ten, m.Nhom, m.ThuMucChaId, m.ThuTu FROM dbo.BANG_THU_MUC AS m WHERE m.Ma = N'<mã thư mục gốc nội trú>'
     UNION ALL
     SELECT c.Id, c.Ten, c.Nhom, c.ThuMucChaId, c.ThuTu FROM cay JOIN dbo.BANG_THU_MUC AS c ON c.ThuMucChaId = cay.Id AND c.Id <> cay.Id)
   SELECT Id, Ten AS Name, Nhom AS GroupName, ThuMucChaId AS ParentId FROM cay ORDER BY ThuTu
   -- InpatientRecordQuery: như RecordQuery, thêm InpatientId, InpatientNo (ID và số bệnh án), trống hoặc 0 khi lượt chưa có bệnh án
   SELECT n.Id AS PatientId, t.Id AS EncounterId, b.Id AS InpatientId, b.SoNoiTru AS InpatientNo,
          (SELECT COUNT(*) FROM dbo.BANG_DINH_KEM AS d
           WHERE d.TiepNhanId = t.Id AND d.LoaiTaiLieuId = @DocumentTypeId AND d.ThuMucId = @FolderId) AS ExistingDocuments
   FROM dbo.BANG_TIEP_NHAN AS t JOIN dbo.BANG_NGUOI_BENH AS n ON n.Id = t.NguoiBenhId
   LEFT JOIN dbo.BANG_NOI_TRU AS b ON b.TiepNhanId = t.Id
   WHERE t.MaLuot = @EncounterNo AND n.MaNguoiBenh = @PatientCode
   -- InpatientInsertCommand: như InsertCommand, @InpatientId ghi vào cột ID bệnh án nội trú
   INSERT INTO dbo.BANG_DINH_KEM (MaDoiChieu, LoaiTaiLieuId, ThuMucId, NguoiBenhId, TiepNhanId, NoiTruId, TenTep, DuongDan, NguoiTao, ThoiDiemGhi)
   VALUES (@AttachmentId, @DocumentTypeId, @FolderId, @PatientId, @EncounterId, @InpatientId, @FileName, @FilePath, @EmployeeId, GETDATE())
   ```

   - Phải là `LEFT JOIN`: lượt chưa có bệnh án vẫn ra một dòng, phần mềm mới báo đúng là *chưa có bệnh án nội trú*. Bệnh án đã hủy thì loại ở phần `ON`, không loại ở `WHERE`; cột dùng để loại phải có trong lệnh `GRANT` ở trên. Chạy thử hai câu `SELECT` trong SSMS bằng chính `emr_ghi`.
   - **Hỏi đơn vị HIS trước:** người bệnh từ Khoa Cấp cứu vào viện thì bệnh án nội trú gắn với chính lượt tiếp nhận ở Cấp cứu, hay HIS mở lượt mới. Mở lượt mới mà dùng câu mẫu thì giấy nào cũng báo chưa có bệnh án: `InpatientRecordQuery` phải tìm bệnh án của **đợt nhập viện đi sau lượt Cấp cứu đó** và trả `EncounterId` của lượt mang bệnh án. Bệnh án của các đợt trước phải loại ra, nếu không giấy vào nhầm bệnh án cũ; chưa có bệnh án thì vẫn trả dòng của lượt Cấp cứu, hai cột bệnh án để trống. `ExistingDocuments` cũng đếm theo lượt trả ở `EncounterId`. Khi đó file nằm ở lượt mới nên `AttachedQuery` ở bước 2 cũng phải tìm trên mọi lượt của người bệnh, nếu không thì lần nào gửi cũng báo không thấy bản vừa ghi (bảng tiếp nhận cần chỉ mục theo người bệnh):

     ```sql
     SELECT TOP 1 1 AS Co FROM dbo.BANG_TIEP_NHAN AS t JOIN dbo.BANG_TIEP_NHAN AS t2 ON t2.NguoiBenhId = t.NguoiBenhId
     JOIN dbo.BANG_DINH_KEM AS d ON d.TiepNhanId = t2.Id WHERE t.MaLuot = @EncounterNo AND d.MaDoiChieu = @AttachmentId
     ```

   - `40-BV2` dùng chung loại tài liệu với phiếu ngoại trú được khi `InpatientRecordQuery` đã có điều kiện `@FolderId`: file trùng đếm theo cả vị trí, mà vị trí của giấy này ở cây nội trú.

   ```powershell
   Set-PoolEnv ConsentApi 'EmrSend__InpatientFolderQuery' '<câu lấy cây nội trú>'
   Set-PoolEnv ConsentApi 'EmrSend__InpatientRecordQuery' '<câu tra bệnh án nội trú>'
   Set-PoolEnv ConsentApi 'EmrSend__InpatientInsertCommand' '<câu ghi vào bệnh án nội trú>'
   Restart-WebAppPool ConsentApi
   ```

   Trang *Nơi lưu trên HIS*, bước 2, phải đếm được vị trí nội trú; khi đó mới chọn nơi lưu cho `40-BV2`. Gửi thử bốn lần: người bệnh chưa có bệnh án (báo chưa có, HIS không có dòng nào), chính người đó sau khi khoa làm bệnh án (đúng ID bệnh án, đúng thư mục), người đã có bệnh án của đợt trước mà đợt này chưa có (vẫn phải báo chưa có), và một phiếu đăng ký khám (ID bệnh án trống hoặc 0, như trước khi làm bước này).

**C. Bật và thử:**

1. **Mẫu phiếu → Nơi lưu trên HIS** (quyết định 201, 207, 208): xác thực với HIS, chờ lấy danh mục, rồi chọn loại tài liệu, nhóm hồ sơ và vị trí trên cây bệnh án cho từng mẫu. Cần quyền *Quản lý mẫu phiếu*, không cần quyền gửi.
2. **Quản trị → Vai trò**: cấp quyền *Đẩy PDF phiếu đã ký lên HIS* cho vai trò được gửi. Mặc định chỉ Quản trị hệ thống có. Người gửi chỉ thấy phiếu mình xem được.
3. **Quản trị → Cấu hình hệ thống**: bật **Cho đẩy PDF lên HIS**.
4. Đăng nhập tài khoản đó, vào **Ngoại trú → Đẩy lên HIS**, liên kết tài khoản HIS, gửi vài phiếu của người bệnh thử.
5. Trên HIS thử nghiệm: file nằm đúng lượt tiếp nhận (giấy cam kết nhập viện: đúng bệnh án nội trú), đúng loại tài liệu, đúng thư mục, mở được, người tạo là người gửi, mỗi phiếu chỉ một file. Đạt 20 phiếu thử mới xem xét bước tiếp theo.

**D. Tự gửi (quyết định 206).** Làm sau khi gửi tay ở phần C đã đạt. Mặc định tắt. Phiếu ngoại trú ký xong đủ số phút chờ thì phần mềm tự gửi, đứng tên người ký hoàn tất phiếu. Phiếu nằm trong bệnh án nội trú vẫn phải có người bấm gửi.

1. `EmrSend__RecordQuery` phải trả cột `ExistingDocuments` (phần B bước 2): không ai xem trước khi gửi nên phần mềm phải biết lượt đó đã có file cùng loại ở vị trí đó chưa. Thiếu cột thì tự gửi dừng, báo *Câu tra lượt tiếp nhận trên máy chủ chưa trả cột ExistingDocuments nên phần mềm không tự gửi (gửi tay vẫn được).*
2. Người ký hoàn tất phiếu (điều dưỡng, bác sĩ, tiếp đón) vào **Tài khoản của tôi**, phần **Tài khoản HIS**, liên kết một lần. Chưa liên kết thì phiếu ở trạng thái *Chờ liên kết*; người có quyền gửi vẫn gửi tay được.
3. **Quản trị → Cấu hình hệ thống**, thẻ **Đẩy PDF phiếu đã ký lên HIS**, phần **Tự gửi phiếu ký xong**: bật **Tự gửi**, chọn ngày bắt đầu, số phút chờ (mặc định 15), **Người nhận báo lỗi**, bấm **Lưu**. Chỉ chọn được người có đủ quyền *Đẩy PDF phiếu đã ký lên HIS*, *Xem dữ liệu toàn viện*, *Xem phiếu* và quyền xem phiếu nhận định; người đó phải bật thông báo trên thiết bị, loại *Trình ký văn bản, việc sau họp* (mục 1.9 của hướng dẫn sử dụng); chưa bật thì tên trong danh sách có ghi chú.
4. Chạy thử 3 đến 5 ngày. Mỗi ngày mở **Đẩy lên HIS → Đối chiếu theo ngày**, so số phiếu *Đã lên HIS* với số file trên HIS thử nghiệm. Giữa chừng dừng HIS thử nghiệm một lần: việc ký phiếu không ảnh hưởng, HIS chạy lại thì phiếu đang chờ tự lên, không phiếu nào có hai file.

| Tình huống | Phần mềm làm gì |
|---|---|
| Không có phiếu tới lượt | Không gọi HIS. Mỗi phút xem hàng chờ trong CSDL của phần mềm, mỗi lượt tối đa 50 phiếu |
| Không gửi được phiếu nào vì HIS không trả lời, sai cấu hình hoặc HIS từ chối | Phần mềm chỉ thử tối đa hai phiếu rồi cả hàng nghỉ 5, 10, 20 rồi 30 phút mỗi lần, không thử liên tục. Có người gửi tay được, hoặc quản trị bấm **Lưu** ở phần D bước 3 thì thử lại ngay. Trang *Đẩy lên HIS* ghi lý do và lúc thử lại |
| HIS từ chối một phiếu (kể cả dịch vụ lưu tệp không nhận tệp), phiếu khác vẫn gửi được | Phiếu đó thử lại sau 30 phút; ký quá 6 giờ thì mỗi 2 giờ, quá 24 giờ thì mỗi 6 giờ. Các phiếu khác vẫn gửi |
| Lỗi phải có người xem: HIS không có lượt tiếp nhận, lượt đã có file cùng loại ở vị trí đó không phải do phần mềm gửi | Không tự gửi lại; phiếu ở mục *Lỗi* |
| Phiếu ký trước khi bật, hoặc ký quá 30 ngày | Không tự gửi. Gửi tay được |
| Phiếu đã lên HIS rồi bị thu hồi, mở lại hoặc ký lại | Bản cũ vào mục **Cần gỡ trên HIS** kèm mã đối chiếu (giá trị của `@AttachmentId`) để tìm đúng dòng đính kèm. Phần mềm không tự gỡ. Ký lại thì bản mới lên HIS như phiếu mới |

Báo người phụ trách bằng thông báo trên thiết bị, chỉ có số lượng, không có thông tin người bệnh: từ 8 giờ đến 20 giờ, mỗi ngày nhiều nhất một tin nhắc khi có phiếu lỗi, phiếu ký quá 24 giờ chưa lên HIS hoặc bản cần gỡ. Trong giờ đó còn báo thêm ngay khi có bản mới cần gỡ, hoặc khi hàng dừng quá 30 phút vì sai cấu hình; xảy ra ban đêm thì 8 giờ sáng mới báo.

Hàng chờ nằm trong CSDL nên máy chủ khởi động lại không mất phiếu. Pool `ConsentApi` phải luôn chạy (*Start Mode* = AlwaysRunning, *Idle Time-out* = 0, mục 5.2): pool ngủ thì không ai gửi. Lỗi ngoài dự kiến ghi ở Windows Event Log *Application*, nguồn `.NET Runtime`, trong lời nhắn có `EventId: 20601`: `Get-WinEvent -LogName Application -MaxEvents 500 | Where-Object { $_.ProviderName -eq '.NET Runtime' -and $_.Message -like '*EventId: 20601*' } | Select-Object -First 5 TimeCreated, Message | Format-List`.

**Lỗi thường gặp.** `ConsentApi` không khởi động → nhật ký ghi tên biến còn thiếu hoặc sai quy tắc, không ghi giá trị. Đã khởi động mà nối HIS không được thì câu báo trên màn hình ghi luôn lý do trong ngoặc (quyết định 200):

| Lý do trong ngoặc | Cách xử lý |
|---|---|
| *tài khoản SQL chưa có quyền trên bảng, mã lỗi 229* (hoặc 230) | Cấp thiếu quyền: `SELECT` cho bảng tra cứu, `SELECT, INSERT` cho bảng đính kèm |
| *không có bảng này, có thể chọn nhầm CSDL, mã lỗi 208* | Sửa `Database` trong chuỗi kết nối, hoặc tên bảng trong câu truy vấn |
| *bảng không có cột ghi trong câu lệnh, mã lỗi 207* | Sửa tên cột trong câu truy vấn |
| *không mở được CSDL này, sai tên hoặc tài khoản SQL chưa được vào, mã lỗi 4060* | Xem tên `Database` trong chuỗi kết nối trước (gõ sai tên, CSDL đang tắt cũng ra mã này). Tên đúng thì chạy `CREATE USER` và các dòng `GRANT` trong CSDL đó |
| *tài khoản SQL chưa được vào CSDL chứa bảng, mã lỗi 916* | Bảng đọc sang CSDL khác: tạo người dùng và cấp quyền ở CSDL đó nữa |
| *SQL Server không nhận tài khoản hoặc mật khẩu, mã lỗi 18456* | Đặt lại chuỗi kết nối |
| *tài khoản SQL đang bị khóa, bị tắt hoặc hết hạn mật khẩu, mã lỗi 18486* (hoặc 18470, 18487, 18488) | Mở khóa, bật lại tài khoản hoặc đặt mật khẩu mới trong SSMS |
| *quá thời gian chờ, mã lỗi -2* | Câu truy vấn chạy quá lâu hoặc bảng đang bị khóa: chạy lại câu đó trong SSMS, xem `CAST` và chỉ mục ở bước 1, 2; cần thì tăng `EmrSend__TimeoutSeconds`, trên 30 giây thì tăng cả thời gian chờ của ARR. Câu nào cũng bị thì mới kiểm tra đường mạng |
| *kết quả câu truy vấn thiếu cột …* | Câu chạy được nhưng thiếu tên cột phần mềm cần: đặt tên bằng `AS` như ví dụ ở bước 2 |
| *câu lệnh SQL lỗi, mã lỗi …* | Chạy đúng câu đó trong SSMS trên HIS thử nghiệm để xem SQL Server báo gì; câu ghi thì bọc trong `BEGIN TRAN … ROLLBACK`. Mã lỗi 137: câu dùng tham số mà gói đang cài chưa có, xem *Quay về bản trước* bên dưới |
| *không kết nối được máy chủ SQL* | Kiểm tra địa chỉ, cổng, tường lửa. Mã lỗi `-2146893019`: chưa tin chứng chỉ của SQL Server, xem `TrustServerCertificate` trong chuỗi kết nối |
| *không kết nối được*, *không tìm thấy tên máy chủ*, *quá thời gian chờ* (không có mã lỗi) | Kiểm tra địa chỉ, cổng, tường lửa từ máy chủ phần mềm tới dịch vụ HIS |
| *không thiết lập được kết nối HTTPS* | Dịch vụ chỉ có `http://`: sửa địa chỉ, đặt `EmrSend__AllowInsecureHttp`. Có HTTPS thì máy chủ phần mềm chưa tin chứng chỉ của dịch vụ, hoặc tên trong địa chỉ khác tên trên chứng chỉ |
| *mã HTTP 301, 302, 307, 308, 404, 405* | Sai địa chỉ dịch vụ: xem lại dấu `/` ở cuối, cổng, `http://` hay `https://` |
| *mã HTTP 400, 403* | Lúc liên kết tài khoản: dịch vụ HIS, proxy hoặc tường lửa không nhận địa chỉ hay tên máy chủ này. Lúc gửi tệp: dịch vụ lưu tệp từ chối tệp. Hỏi đơn vị HIS |
| *mã HTTP 500* trở lên | Xem lại dấu `/` ở cuối địa chỉ; vẫn lỗi thì dịch vụ HIS đang lỗi, báo đơn vị HIS |
| *HIS trả lời không đúng dạng* | Địa chỉ trỏ nhầm chỗ khác, hoặc HIS trả khác tài liệu: hỏi đơn vị HIS |
| *HIS không trả mã nhân viên của tài khoản này* | Tài khoản HIS chưa gắn nhân viên: dùng tài khoản khác hoặc bổ sung trên HIS |

*loại tài liệu: …* là lỗi ở `EmrSend__DocumentTypeQuery`, *cây bệnh án: …* là lỗi ở `EmrSend__FolderQuery`; riêng lỗi kết nối, đăng nhập, mở CSDL luôn hiện kèm *loại tài liệu* vì đó là câu chạy đầu tiên: sửa theo bảng trên, không sửa câu truy vấn. Sửa xong lỗi 4060, 18456 hoặc lỗi kết nối thì chờ khoảng một phút rồi bấm **Thử lại**, vì phần mềm nhớ lỗi kết nối một lúc. Báo không thấy bản vừa ghi → `AttachedQuery` không tìm đúng cột ghi `@AttachmentId` (dòng vừa ghi đã được hoàn tác); chỉ giấy nội trú báo như vậy thì xem câu này có tìm cả ở lượt mang bệnh án không (phần B bước 5).

Riêng giấy lưu ở cây nội trú:

| Câu báo | Cách xử lý |
|---|---|
| *Máy chủ chưa cấu hình ghi vào bệnh án nội trú* | Thiếu hoặc sai một trong ba biến ở phần B bước 5; bước 2 của trang *Nơi lưu trên HIS* ghi tên biến |
| *Chưa lấy được vị trí nội trú (…)* | Trong ngoặc ghi *chưa đặt hoặc đặt chưa đúng …*: sửa đúng biến có tên trong ngoặc (phần B bước 5). Lý do khác: lỗi ở `EmrSend__InpatientFolderQuery`, tra ở bảng trên |
| *Chưa lấy được vị trí nội trú nào từ HIS …* (không có lý do trong ngoặc) | `EmrSend__InpatientFolderQuery` lọc sai; hoặc `EmrSend__FolderQuery` đang lấy cả thư mục nội trú (thư mục có ở cả hai câu thì tính là ngoại trú); hoặc HIS chưa có thư mục nội trú cho đính kèm |
| *HIS đã đổi nhánh của vị trí này, chọn lại* | Vừa sửa câu lấy cây nên vị trí đã chọn chuyển sang nhánh kia. Chọn lại nơi lưu của mẫu đó: chưa chọn lại thì phiếu vẫn ghi theo nhánh cũ |
| *Mẫu phiếu này phải nằm ở cây nội trú …* | Nơi lưu của mẫu chọn từ trước ở cây ngoại trú: chọn lại |
| *HIS chưa có bệnh án nội trú của lượt tiếp nhận …* | Không phải lỗi, chờ khoa làm bệnh án rồi gửi lại. Đã làm mà vẫn báo: chạy `EmrSend__InpatientRecordQuery` trong SSMS với số tiếp nhận đó |
| *HIS không có lượt tiếp nhận …* mà phiếu ngoại trú cùng lượt vẫn gửi được | `EmrSend__InpatientRecordQuery` dùng `JOIN` thay vì `LEFT JOIN`, hoặc lọc bệnh án ở `WHERE` |
| *HIS có nhiều bệnh án nội trú …* | Chạy `EmrSend__InpatientRecordQuery` trong SSMS với số tiếp nhận và mã y tế đó. Ra bệnh án đã hủy hoặc của đợt trước: thêm điều kiện loại ra ở phần `ON` (phần B bước 5), cấp quyền đọc cột dùng để lọc. Ra dòng của người bệnh khác: sửa điều kiện theo `@PatientCode` |
| *Không tra được bệnh án nội trú trên HIS (…)* | Lỗi ở `EmrSend__InpatientRecordQuery`. Lượt gửi dừng ở đó; các phiếu ngoại trú đã chọn cùng thì đã gửi trước |

Lý do trong ngoặc và nhật ký chỉ có mã HTTP, mã lỗi SQL; không có tên bảng, địa chỉ, mật khẩu, mã người bệnh hay nội dung PDF. Riêng câu báo về lượt tiếp nhận, bệnh án nội trú thì ghi số tiếp nhận, mã y tế hoặc số bệnh án để nhân viên đối chiếu: chỉ gửi câu đó trong kênh nội bộ của bệnh viện.

**Ngưng ngay:** tắt công tắc **Cho đẩy PDF lên HIS** ở *Cấu hình hệ thống*: ngưng cả gửi tay và tự gửi. Chỉ muốn ngưng tự gửi thì tắt **Tự gửi** rồi bấm **Lưu**: vẫn gửi tay được. Bật lại công tắc chính thì tự gửi vẫn tắt, và khi bật lại tự gửi thì chỉ gửi phiếu ký từ lúc đó. File đã lên HIS không bị ảnh hưởng, muốn gỡ thì gỡ trên HIS; phiếu thu hồi hay ký lại trong lúc tắt vẫn vào mục *Cần gỡ trên HIS* và vẫn báo người phụ trách. **Bỏ riêng phần nội trú:** xóa ba biến ở phần B bước 5 rồi khởi động lại pool. **Quay về bản trước:** tắt công tắc trước; bản cũ chạy được trên CSDL đã có các migration này. Gói trước 330 không hiểu `@EncounterNo` trong `AttachedQuery`, mọi lần gửi báo mã lỗi SQL 137: để tắt công tắc cho tới khi cài lại gói từ 330, hoặc đổi `EmrSend__AttachedQuery` về câu chỉ lọc theo `@AttachmentId` (cột đó phải có chỉ mục). Gói trước 332 không hiểu `@FolderId`, cũng báo mã lỗi 137: để tắt công tắc, hoặc đổi `EmrSend__RecordQuery` và `EmrSend__InpatientRecordQuery` về câu không có `@FolderId`. Về bản trước quyết định 206 thì dừng pool `ConsentApi` rồi chạy câu dưới đây trong SSMS, trên CSDL của phần mềm, trước khi chép lại bản sao lưu: bản đó không đọc được hai trạng thái mới, trang *Đẩy lên HIS* sẽ báo lỗi. Các phiếu này chuyển sang mục *Lỗi*, vẫn gửi tay được:

```sql
UPDATE dbo.EmrSubmissions SET Status = 'Failed' WHERE Status IN ('Waiting', 'Skipped');
```

Về bản trước quyết định 205 thì bấm **Bỏ** nơi lưu của `40-BV2` và mọi mẫu đang ở cây nội trú **trước khi chép lại bản sao lưu** (mục 5.10; script không cài gói cũ đè lên được vì CSDL đã có migration mới): bản đó coi vị trí nội trú là ngoại trú, ghi sai chỗ mà vẫn báo đã lên HIS.

**PROD:** chưa bật. Chỉ xem xét khi UAT đạt, HIS đã có môi trường thử riêng và bệnh viện đồng ý bằng văn bản. Hai địa chỉ dịch vụ phải là `https://`; chỉ có `http://` thì bệnh viện phải đồng ý riêng điểm này bằng văn bản.

### 5.88. Chép thông tin phiếu sang phần mềm khác (quyết định 197)

Không có migration, cấu hình hay quyền mới: ai xem được phiếu thì mở được khung **Chép thông tin** trên danh sách phiếu ([hướng dẫn sử dụng](huong-dan-su-dung.md), mục 2.16).

- **Trình duyệt:** Chrome hoặc Edge bản hiện hành, mở bằng `https://`. **Cửa sổ nhỏ** chỉ có trên máy tính; trình duyệt không hỗ trợ thì không hiện nút.
- **Máy dùng chung:** Windows có thể giữ nhiều lần chép gần nhất (phím Windows + V) và đồng bộ sang máy khác. Nên tắt bằng Group Policy, *Computer Configuration → Administrative Templates → System → OS Policies*: đặt **Allow Clipboard History** và **Allow Clipboard synchronization across devices** là *Disabled*. Thử trên một máy trước.
- **Kiểm tra:** mở khung của một phiếu giả lập, chép vài ô sang Notepad, chọn *Một hàng Excel*, bấm **Chép cả phiếu** rồi dán vào Excel (mỗi nội dung một cột, số CCCD còn đủ số 0 đầu), sau đó xem **Nhật ký hệ thống** có dòng *Mở khung chép thông tin*.

## 6. Hình thức B — Docker + SQL Server có sẵn

1. Trên máy chủ Docker, sao chép repo (hoặc chỉ thư mục `backend`, `frontend`, `deploy`, `docs`; thư mục `docs` có hướng dẫn sử dụng cho trang Hỗ trợ, mục 5.27).
2. Tạo file `C:\ConsentSecrets\consent.env` (Windows) hoặc `/etc/consent/consent.env` (Linux), quyền đọc chỉ cho quản trị:

   ```env
   CONNECTION_STRING=Server=tcp:SQL01,1433;Database=ConsentManagement;User Id=consent_app;Password=…;Encrypt=True;TrustServerCertificate=True
   JWT_SIGNING_KEY=…
   FIELD_ENCRYPTION_KEY=…
   BLIND_INDEX_KEY=…
   SEED_ADMIN_PASSWORD=…
   ALLOWED_HOSTS=phieudongthuan.benhvien.example
   DOCUMENTS_PATH=D:\ConsentDocuments     # hoặc để trống để dùng volume consent-documents
   WEB_PORT=8080
   APP_VERSION=1.0.0
   ```

3. Chạy migration (mục 4.2) rồi khởi động:

   ```bash
   docker compose -f deploy/docker-compose.prod.yml --env-file /etc/consent/consent.env up -d --build
   docker compose -f deploy/docker-compose.prod.yml ps
   curl http://127.0.0.1:8080/health/ready
   ```

   [`deploy/docker-compose.prod.yml`](../deploy/docker-compose.prod.yml) chạy `api` (không mở cổng) và `web` (nginx, chỉ mở `127.0.0.1:8080`), môi trường Production, không tự migrate, không dữ liệu demo.
4. Đặt reverse proxy HTTPS phía trước cổng 8080: IIS với ARR (rule chuyển tiếp toàn bộ `https://phieudongthuan.benhvien.example/*` → `http://127.0.0.1:8080/*`, thêm header `X-Forwarded-Proto: https`) hoặc nginx với chứng chỉ của bệnh viện. Thêm header `Strict-Transport-Security` ở lớp này.
5. Nâng cấp: `git pull` (hoặc chép mã nguồn mới) → sao lưu CSDL → chạy gói migration → `docker compose -f deploy/docker-compose.prod.yml --env-file … up -d --build`.

Bản `docker-compose.yml` ở thư mục gốc **chỉ dành cho phát triển** (SQL Server trong container, tài khoản `sa`, tự migrate, dữ liệu demo).

## 7. Sao lưu và khôi phục

Ba thứ phải sao lưu, **cùng thời điểm**:

| Thứ cần sao lưu | Cách | Tần suất |
|---|---|---|
| CSDL `ConsentManagement` | [`deploy/sql/02-backup.sql`](../deploy/sql/02-backup.sql): sao lưu đầy đủ có `CHECKSUM` + `RESTORE VERIFYONLY`; sao lưu nhật ký giao dịch | Đầy đủ hằng ngày; nhật ký 15–30 phút |
| Thư mục PDF đã ký (`Storage__DocumentsPath`) | Sao chép tăng dần (robocopy `/MIR` sang ổ sao lưu, hoặc phần mềm sao lưu của bệnh viện). File đã mã hóa nên bản sao lưu không lộ dữ liệu, nhưng vẫn cần bảo vệ | Hằng ngày (file chỉ thêm, không sửa) |
| Ba khóa bí mật và chuỗi kết nối | Kho mật khẩu của phòng CNTT + bản niêm phong; **không** để cùng chỗ với bản sao lưu CSDL | Mỗi khi đổi |

Ví dụ lệnh robocopy (Task Scheduler, hằng đêm): `robocopy D:\ConsentDocuments \\BACKUP01\Consent\Documents /MIR /R:3 /W:10 /LOG+:D:\Backup\Consent\robocopy.log`.

**Khôi phục** ([`deploy/sql/03-restore.sql`](../deploy/sql/03-restore.sql)): khôi phục CSDL (đầy đủ + nhật ký), khôi phục thư mục PDF từ cùng thời điểm, đặt lại **đúng các khóa cũ**, khởi động ứng dụng, kiểm tra `/health/ready`, mở một phiếu đã ký và xem PDF (ứng dụng tự đối chiếu SHA-256; file sai sẽ báo "không khớp mã băm"). **Diễn tập khôi phục ít nhất mỗi quý** trên máy chủ thử nghiệm.

Lưu ý khi khôi phục về thời điểm cũ hơn thư mục PDF: phiếu hoàn tất sau thời điểm đó sẽ mất trong CSDL nhưng file vẫn còn (vô hại); ngược lại, CSDL mới hơn thư mục PDF thì các phiếu thiếu file sẽ báo lỗi khi mở PDF — vì vậy sao lưu hai thứ cùng thời điểm.

## 8. Khóa và mật khẩu: xoay vòng

| Khóa | Cách đổi | Ảnh hưởng |
|---|---|---|
| Mật khẩu `consent_app` / `consent_migrator` | `ALTER LOGIN … WITH PASSWORD`, cập nhật chuỗi kết nối, khởi động lại API | Không ảnh hưởng dữ liệu |
| `Jwt__SigningKey` | Đổi biến môi trường, khởi động lại API | Mọi người dùng phải đăng nhập lại; phiên ký đang mở trên máy tính bảng kết thúc |
| `Seed__AdminPassword` | Xóa biến sau lần đăng nhập đầu; đổi mật khẩu `admin` trong ứng dụng | — |
| `DataProtection__BlindIndexKey` | **Chưa có công cụ xoay vòng.** Đổi khóa làm chỉ mục mù cũ không còn khớp: không tra cứu/chặn trùng CCCD được cho hồ sơ cũ | Chỉ đổi khi nghi lộ khóa, kèm kế hoạch tính lại chỉ mục (công cụ sẽ bổ sung khi bệnh viện yêu cầu) |
| `DataProtection__FieldEncryptionKey` | **Chưa có công cụ xoay vòng.** Đổi khóa làm toàn bộ dữ liệu đã mã hóa (CCCD, SĐT, BHYT, nội dung phiếu, ảnh chữ ký, PDF đã ký) không đọc được | Chỉ đổi khi nghi lộ khóa; cần công cụ giải mã bằng khóa cũ và mã hóa lại bằng khóa mới trên CSDL và thư mục PDF trong thời gian dừng hệ thống. Khi cần, phòng CNTT liên hệ nhóm phát triển; đây là **hạn chế đã biết** của phiên bản này |

Khuyến nghị: bảo vệ hai khóa `DataProtection__*` như bảo vệ CSDL (chỉ quản trị đọc được biến môi trường, máy chủ trong phòng máy, nhật ký truy cập máy chủ), thay vì xoay vòng định kỳ.

## 9. Vận hành

- **Giám sát:** `GET /health` (tiến trình) và `GET /health/ready` (SQL Server) cho công cụ giám sát (Zabbix, PRTG, Uptime Kuma…); theo dõi dung lượng ổ `Storage__DocumentsPath` và ổ CSDL.
- **Log ứng dụng:** ghi ra stdout/Event Log (IIS: bật `stdoutLogEnabled` tạm thời khi chẩn đoán; Docker: `docker compose logs api`). Log không chứa dữ liệu cá nhân; mỗi dòng có mã truy vết (`CorrelationId`) trùng với mã hiển thị cho người dùng khi lỗi và với nhật ký audit.
- **Nhật ký audit** nằm trong CSDL (bảng `AuditLogs`, chỉ ghi thêm): xem tại **Nhật ký hệ thống**; lưu theo thời hạn hồ sơ bệnh án, không xóa.
- **Tài khoản:** quản trị tạo tài khoản cho nhân viên tại **Quản trị → Người dùng** (mật khẩu tạm, bắt buộc đổi), gán vai trò và khoa. Nhân viên nghỉ việc, chuyển công tác thì **Ngưng sử dụng** tài khoản (thẻ **Ngưng sử dụng**, sử dụng lại được); tài khoản tạo nhầm, không còn cần thì **Xóa** ở thẻ đó (quyết định 51: chỉ ẩn và gỡ vai trò, khoa; phiếu, báo cáo, nhật ký vẫn giữ tên; tên đăng nhập không dùng lại được).
- **Điện thoại ký phiếu:** xem mục 9a.
- **Dữ liệu demo:** không bao giờ bật `Seed__DemoData` ở môi trường chính thức (API từ chối khởi động). Dữ liệu người bệnh thật không được nhập vào môi trường thử nghiệm.

## 9a. Điện thoại ký phiếu (quyết định 13)

Nhân viên lập phiếu và mở chế độ ký ngay trên điện thoại, rồi đưa máy cho người bệnh (hoặc người đại diện) đọc và ký bằng ngón tay. Ứng dụng là trang web, không cần cài ứng dụng riêng.

1. **Mạng:** điện thoại vào Wi-Fi nội bộ truy cập được địa chỉ HTTPS của hệ thống. Không mở hệ thống ra Internet.
2. **Chứng chỉ:** bệnh viện dùng chứng chỉ công cộng (mục 2a), nên điện thoại **không cần cài thêm chứng chỉ**. Chỉ cần ngày giờ trên điện thoại đúng (đặt tự động); sai ngày giờ thì trình duyệt báo lỗi chứng chỉ.
3. **Lối tắt:** mở trang trong Safari/Chrome → *Thêm vào màn hình chính*.
4. **Khóa ứng dụng khi đưa máy cho người bệnh:**
   - iPhone: bật *Cài đặt → Trợ năng → Truy cập được hướng dẫn* (Guided Access), khi ký thì nhấn nút sườn 3 lần.
   - Android: bật *Ghim ứng dụng* trong Bảo mật.
   Thiết lập này giúp người bệnh không thoát khỏi màn hình ký. Màn hình ký cũng không có menu, và chỉ nhận chữ ký cho đúng phiếu đó; muốn thoát phải đăng nhập lại.
5. **Màn hình:** đặt thời gian tự khóa ít nhất 2 phút; nên tắt tự xoay nếu người bệnh hay xoay nhầm. Cầm dọc vẫn ký được (khung ký cao hơn); xoay ngang thì khung ký rộng hơn.
6. **Tài khoản:** mỗi nhân viên đăng nhập tài khoản của mình. Điện thoại dùng chung thì đăng xuất khi đổi ca; phiên đăng nhập tự hết hạn.
7. **Vệ sinh và an toàn:** lau màn hình giữa các người bệnh. Đặt mã khóa máy. Bật tính năng tìm/xóa máy từ xa (Find My, Find My Device) để xử lý khi mất máy. Ứng dụng không lưu dữ liệu người bệnh trên điện thoại ngoài bộ nhớ tạm của trang đang mở.

Đã kiểm thử tự động trên iPhone 13 và Pixel 7 giả lập (cầm dọc và ngang): lập phiếu, ký, xác nhận, không tràn ngang. Cần thử trên vài điện thoại thật của bệnh viện trước khi dùng chính thức.

### 9a1. Người bệnh ký trên điện thoại của mình qua mã QR (quyết định 32)

Nhân viên bấm **Mã QR cho người bệnh** (phiếu lẻ) hoặc **Mã QR ký cả bộ** (bộ phiếu); người bệnh quét mã bằng camera điện thoại của mình, nhập **ngày sinh của người bệnh**, đọc và ký. Không cần cài gì thêm trên máy chủ ngoài gói mới (có migration `AddRemoteSigningLinks`).

1. **Địa chỉ trong mã QR** là địa chỉ nhân viên đang dùng để mở phần mềm (ví dụ `https://phieudongthuan.benhvien.example/ky-tu-xa#…`). Nhân viên phải mở phần mềm bằng **tên miền chính thức**, không bằng `localhost` hay địa chỉ IP, thì điện thoại người bệnh mới mở được.
2. **Mạng cho điện thoại người bệnh** (phòng CNTT quyết định):
   - **Khuyến nghị:** Wi-Fi cho người bệnh (khách) được phép vào **đúng địa chỉ HTTPS của phần mềm** (DNS nội bộ trỏ tên miền về máy chủ IIS), không vào các máy khác trong mạng bệnh viện. Điện thoại dùng 4G thì không mở được: nhờ người bệnh bắt Wi-Fi, hoặc ký trên máy của bệnh viện.
   - Không mở phần mềm ra Internet nếu chưa được phòng CNTT và lãnh đạo đồng ý.
   - **Bắt buộc HTTPS** khi điện thoại người bệnh dùng: phiếu có thông tin sức khỏe đi qua Wi-Fi khách.
3. **Bảo vệ mã:** mã 128 bit ngẫu nhiên, máy chủ chỉ lưu mã băm; mở trong 15 phút; mở được trên một điện thoại; phải nhập đúng ngày sinh, sai 5 lần thì mã bị hủy; mã nằm sau dấu `#` nên không có trong nhật ký truy cập của IIS. Nhân viên hủy mã được bất cứ lúc nào.
4. **Giới hạn tần suất:** trang mở mã cho phép 30 lần/phút mỗi địa chỉ IP (`RateLimiting__RemoteSigningPermitLimit`). Nhiều điện thoại qua cùng một địa chỉ IP (NAT của Wi-Fi khách) mà hay gặp lỗi 429 thì tăng số này, ví dụ 120. Giới hạn và nhật ký chỉ có đúng địa chỉ IP của điện thoại khi API tin reverse proxy trên cùng máy (`ReverseProxy__TrustAllProxies = true`, mục 5.2).
5. **Nhật ký:** mỗi lần tạo mã, mở mã (kèm địa chỉ IP, trình duyệt của điện thoại), nhập sai ngày sinh, hủy mã đều ghi nhật ký hệ thống (`ConsentForms.RemoteSigning*`). Chữ ký ghi trình duyệt của điện thoại đã ký.

## 9b. Máy kiosk cho người bệnh tự làm phiếu (quyết định 24)

Người bệnh tự nhận diện, trả lời và ký một lần cho cả bộ phiếu trên kiosk; nhân viên tiếp đón kiểm tra rồi **Xác nhận cả bộ** như bình thường. Kiosk là một trang của chính phần mềm (`/kiosk`), không cài thêm gì trên máy chủ.

**Phần cứng**

1. **Màn hình cảm ứng 32 inch đặt dọc** (Full HD 1080×1920 hoặc 4K đặt tỉ lệ hiển thị 200%), máy tính Windows 10/11 chạy Chrome hoặc Edge bản mới. Trong Windows: *Settings → System → Display → Display orientation: Portrait*.
2. **Máy quét mã 2D (đọc được QR) cổng USB**, gắn bên dưới màn hình, đặt ở **chế độ bàn phím (USB HID Keyboard)**, **thêm phím Enter sau mỗi lần quét**, và **xuất ký tự Unicode/UTF-8** để đọc đúng họ tên có dấu trong mã QR (xem tài liệu máy quét; nhiều máy có mã vạch cấu hình in sẵn). Thử với vài thẻ thật: CCCD gắn chip, thẻ căn cước mẫu mới và mã QR căn cước trên ứng dụng VNeID; màn hình **Đây có phải thông tin của ông/bà?** phải ghi đúng dấu ở **Nơi thường trú**. Máy quét chưa cài tiếng Việt gõ chữ có dấu thành ký tự lạ (kiểu "Ä‘Æ°á»ng"): phần mềm tự sửa khi máy gõ đủ từng byte (bảng mã Windows-1252 hoặc 1258); máy bỏ mất ký tự, hoặc bỏ hẳn chữ có dấu ("ng" thay cho "Đường"), thì phần mềm không sửa được: bỏ địa chỉ (kiosk ghi **Chưa có** hoặc **Đã có trong hồ sơ** thay cho địa chỉ), và họ tên hỏng thì kiosk chỉ dùng tiếp khi bệnh viện đã có hồ sơ, chưa có thì mời người bệnh chọn **Nhập thông tin**. Kiểm tra máy quét: bật **Num Lock** (nhiều máy gõ chữ có dấu bằng phím Alt + số, chỉ chạy khi Num Lock bật; đặt Num Lock bật khi khởi động máy), mở Notepad trên kiosk và quét mã QR thử vào Notepad: phải hiện đúng dấu. Vì vậy vẫn phải cài máy quét xuất Unicode; camera (mục 3) đọc đúng chữ có dấu.
3. **Camera (không bắt buộc, quyết định 34):** kiosk có webcam (gắn trên đỉnh màn hình, hướng về người bệnh) thì màn hình **Quét CCCD** tự hiện khung hình camera và đọc mã QR từ camera; máy quét 2D vẫn dùng được cùng lúc. Kiosk không có camera thì chỉ dùng máy quét như cũ. Điều kiện:
   - Trang kiosk chạy **HTTPS** (trình duyệt không mở camera ở địa chỉ `http://`).
   - Trình duyệt của kiosk **đã được cho phép dùng camera** cho địa chỉ phần mềm, để người bệnh không gặp hộp hỏi quyền. Cách 1: trên máy kiosk mở `/kiosk`, chạm **Quét CCCD**, chọn **Cho phép** (trình duyệt nhớ lựa chọn). Cách 2 (khuyến nghị): đặt chính sách trình duyệt `VideoCaptureAllowedUrls` bằng PowerShell *Run as administrator*, rồi mở `chrome://policy` (hoặc `edge://policy`) bấm *Reload policies*:

     ```powershell
     # Chrome; Edge thay 'Google\Chrome' bằng 'Microsoft\Edge'
     $k = 'HKLM:\SOFTWARE\Policies\Google\Chrome\VideoCaptureAllowedUrls'
     New-Item -Path $k -Force | Out-Null
     Set-ItemProperty -Path $k -Name '1' -Value 'https://<địa chỉ phần mềm>'
     ```

   - Camera không mở được (người dùng vừa chọn Chặn ở hộp hỏi quyền, không thấy camera, ứng dụng khác đang dùng camera) thì màn hình quét ghi *"Camera của kiosk chưa dùng được (lý do)"* và người bệnh dùng máy quét.
   - **Chọn thiết bị quét** (không có cài đặt trong phần mềm, kiosk tự nhận): chỉ cắm **máy quét 2D** → màn hình máy quét như cũ; chỉ có **camera** → màn hình camera; có **cả hai** → màn hình camera, máy quét vẫn nhận cùng lúc. Máy có sẵn webcam mà bệnh viện **chỉ muốn dùng máy quét**: chặn camera trong trình duyệt của kiosk (biểu tượng bên trái thanh địa chỉ → *Camera* → *Chặn*, hoặc chính sách `VideoCaptureAllowed` = 0); kiosk hiện màn hình máy quét, không báo lỗi.
   - Hình từ camera chỉ dùng để đọc mã ngay trên máy kiosk, không lưu, không gửi lên máy chủ. Thẻ còn nằm trong khung hình thì máy không gửi lại, để không tự tính nhiều lần sai.
   - **Kiosk là máy tính bảng** (có camera trước và camera sau, quyết định 123): kiosk mở camera trước. Người bệnh không đổi được camera. Muốn dùng camera sau (ví dụ máy đặt trên giá, camera sau hướng xuống chỗ đặt thẻ): mở **Quét CCCD** một lần cho trình duyệt hỏi quyền dùng camera (chọn *Cho phép*), rồi **giữ biểu tượng bệnh viện 3 giây** → hộp **Dành cho nhân viên** → mục **Camera quét thẻ căn cước** → **Camera sau** → *Đóng*. Trình duyệt của máy nhớ lựa chọn cho mọi lượt sau. Xóa dữ liệu duyệt web của trình duyệt kiosk thì kiosk quay về camera trước, chọn lại. Kiosk chỉ có một camera thì hộp không có mục chọn camera.
   - **Chọn webcam** (cả kiosk và máy tiếp đón, quyết định 39): mã QR trên thẻ CCCD nhỏ (khoảng 1,4 cm). Nên dùng webcam **Full HD (1920×1080) có tự lấy nét**; phần mềm xin độ phân giải 1920×1080, webcam không có thì trình duyệt dùng mức gần nhất. Webcam lấy nét cố định chỉ rõ nét khi thẻ ở xa, lúc đó mã trên thẻ rất nhỏ trong khung hình nên đọc chậm hoặc không đọc được. Thử với vài thẻ thật (CCCD và mã QR trên VNeID) trước khi đưa vào dùng; máy quét 2D vẫn là cách nhanh và chắc chắn nhất.
4. **Kiosk là máy tính bảng hoặc điện thoại (quyết định 128):** người bệnh gõ bằng **bàn phím của máy**, không dùng bàn phím trên màn hình của phần mềm (bàn phím số, bàn phím tiếng Việt chỉ dùng trên kiosk màn hình lớn).
   - Kiosk tự nhận: Android, iPhone, iPad, và máy tính bảng Android mở trang ở chế độ *trang web cho máy tính* (Chrome, Samsung Internet trên máy màn hình lớn) là máy tính bảng; Windows (kể cả máy tính bảng Windows) là máy tính. Máy tính bảng Android đang gắn chuột hoặc dùng bút cảm ứng có khi được nhận là máy tính; ngược lại máy tính Linux màn hình cảm ứng không gắn chuột được nhận là máy tính bảng (chọn *Bàn phím trên màn hình*). Kiosk màn hình lớn (máy tính Windows có máy quét) để *Tự động*: chọn *Bàn phím của máy* thì kiosk ẩn bàn phím trên màn hình, mà Windows không tự mở bàn phím ảo khi có máy quét, người bệnh không gõ được. Nhân viên đổi được: **giữ biểu tượng bệnh viện 3 giây** → hộp **Dành cho nhân viên** → mục **Bàn phím cho người bệnh**: *Tự động* (mặc định), *Bàn phím của máy*, *Bàn phím trên màn hình*. Trình duyệt của máy nhớ lựa chọn; xóa dữ liệu duyệt web thì về *Tự động*.
   - **Máy tính bảng có gắn máy quét mã QR** (USB hoặc Bluetooth, chế độ bàn phím): nhiều máy coi máy quét là bàn phím rời nên không mở bàn phím của máy khi chạm vào ô. Chọn **Bàn phím trên màn hình**, hoặc bật mục cho hiện bàn phím ảo khi có bàn phím rời trong cài đặt của máy (tên mục tùy máy) rồi để *Tự động*.
   - **Bàn phím của máy**: cài thêm tiếng Việt cho bàn phím (kiểu Telex hoặc VNI) để người bệnh gõ được chữ có dấu. Máy dùng chung cho nhiều người bệnh: các ô nhập của kiosk đã tắt gợi ý từ, tự sửa chữ và tự điền, nhưng bàn phím của máy vẫn có thể học từ đã gõ (họ tên, địa chỉ) rồi gợi ý cho người sau; **tắt mục học từ, gợi ý cá nhân hóa** trong cài đặt bàn phím của máy (tên mục tùy bàn phím), không đăng nhập tài khoản cá nhân vào bàn phím.
   - Chữ trong ô nhập từ 16px trở lên (iPhone, iPad không tự phóng to trang khi chạm vào ô). Thử trên chính máy sẽ dùng (Chrome hoặc Samsung Internet trên Android, Safari trên iPhone, iPad): chạm **Nhập mã y tế hoặc số CCCD**, thấy bàn phím số của máy; gõ mã, chạm phím Enter của bàn phím sang ô ngày sinh; làm trọn một lượt **Nhập thông tin** với người bệnh giả lập. Bàn phím số, bàn phím điện thoại của iPhone không có phím Enter: trên iPhone thử phím Enter ở ô **Họ và tên** (sang ô ngày sinh); ô số thì chạm mũi tên **∨** phía trên bàn phím sang ô sau, hoặc **Xong** rồi chạm nút trên màn hình. iPhone, iPad có khi không tự mở bàn phím khi sang câu mới: chạm vào ô là mở.
5. **Máy đọc vân tay (tùy chọn, quyết định 130):** kiosk **Windows 11** (hoặc Windows 10 bản 22H2, quyết định 133) cắm máy đọc vân tay SecuGen thì người bệnh điểm chỉ thay chữ ký được. Cài theo mục *Điểm chỉ thay chữ ký* bên dưới; chưa có thư trả lời của SecuGen về giấy phép SDK thì chưa cài. Máy tính bảng, điện thoại và kiosk Windows 10 cũ hơn bản 22H2 chỉ ký tay.

**Tài khoản và mẫu phiếu** (làm một lần)

1. *Quản trị → Người dùng → Thêm*: tên đăng nhập ví dụ `kiosk.kkb`, chọn **khoa đặt máy** (phiếu lập trên kiosk thuộc khoa này) và **chỉ vai trò "Kiosk người bệnh"**. Máy chủ từ chối nếu thêm vai trò khác hoặc không chọn khoa. Vai trò này chỉ có quyền dùng màn hình kiosk, không sửa được trên ma trận quyền.
2. *Quản trị → Cấu hình hệ thống → Kiosk người bệnh tự làm phiếu*: chọn mẫu **theo thứ tự làm**, đề xuất `QT-KNGT-BM02`, `TTNB-NGOAITRU`, `TUVAN-CONGTT` → **Lưu mẫu kiosk**. Mẫu có bảng nhiều dòng hoặc ngày giờ không chọn được; BM10 (nhiều mục chuyên môn) để điều dưỡng làm.
3. Nâng cấp từ bản trước: chạy migration như mục 4.2 (bản này thêm 3 cột: `ConsentForms.KioskIdentity`, `Users.KioskLookupFailures`, `Users.KioskLookupLockedUntilUtc`). Vai trò Kiosk tự được tạo khi API khởi động.

**Mở Chrome toàn màn hình khi bật máy**

Tạo lối tắt trong thư mục khởi động (`Win + R` → `shell:startup`), đích:

```text
"C:\Program Files\Google\Chrome\Application\chrome.exe" --kiosk "https://<địa chỉ phần mềm>/kiosk" --no-first-run --disable-pinch --overscroll-history-navigation=0 --disable-features=TranslateUI
```

Edge dùng tương tự: `msedge.exe --kiosk "https://<địa chỉ phần mềm>/kiosk" --edge-kiosk-type=fullscreen`.

**Điểm chỉ thay chữ ký (tùy chọn, quyết định 130)**

Kiosk **Windows 11** (hoặc Windows 10 bản 22H2, quyết định 133) có máy đọc vân tay thì người bệnh chọn được **Điểm chỉ thay chữ ký** thay cho ký tay (hướng dẫn sử dụng, mục 3.2). Trang kiosk lấy ảnh dấu vân tay từ **chương trình điểm chỉ** cài trên chính kiosk, chỉ nghe tại `http://127.0.0.1:18130` (không mở ra mạng). Cần đủ: máy chủ đã sửa CSP và bật điểm chỉ (mục 5.56), kiosk đã cài theo các bước dưới. Thiếu điều nào thì kiosk chỉ ký tay như cũ. Thiết kế, mô hình đe dọa: [kien-truc.md](kien-truc.md) ADR-031.

**Cổng cấp phép:** chưa có thư trả lời bằng văn bản của SecuGen **cho phép** hai điểm (c), (d) của giấy phép FDx SDK Pro (không phân phối SDK cho bên thứ ba; không cho bên thứ ba dùng API có chức năng tương tự SDK) thì **không cài chương trình điểm chỉ với máy đọc thật trên bất kỳ máy nào** (kiosk, máy nhân viên theo mục 9c), kể cả máy chạy thử ở UAT và máy Prod.

**Tài khoản cài:** làm các bước 3, 4, 5 và 9 bằng một tài khoản quản trị khi **UAC bật**, trong Windows PowerShell mở bằng *Run as administrator*. Không dùng tài khoản *Administrator* có sẵn của Windows (trừ khi đã bật *Admin Approval Mode* cho tài khoản này) và không tắt UAC: khi đó file, thư mục tạo ra (chép SDK, giải nén gói, thư mục cài) thuộc về chính tài khoản đó thay vì nhóm Administrators, phần kiểm tra quyền của script từ chối và báo `chủ sở hữu là <máy>\<tài khoản>` (mục 11).

1. **Máy kiosk:** Windows 11 x64 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 x64 (bản dựng 19045, quyết định 133). Tài khoản Windows của kiosk là tài khoản thường (không quản trị), chỉ chạy trình duyệt; chặn cài tiện ích trình duyệt bằng chính sách; không cài phần mềm khác (phần mềm lạ chạy được trên kiosk thì gọi thẳng được máy đọc). Chrome hoặc Edge tự cập nhật, **từ bản 146**. Nên bật BitLocker cho ổ hệ thống. Không tắt Memory Integrity, Secure Boot hay phần mềm diệt virus để chạy driver; Windows (ví dụ Smart App Control hay chính sách App Control for Business chặn file DLL chưa ký số của chương trình điểm chỉ) hoặc phần mềm diệt virus chặn chương trình thì báo lập trình viên để chọn cách cho phép an toàn, không tắt các bảo vệ đó.

   **Windows 10 bản 22H2 (quyết định 133).** Bệnh viện yêu cầu mở điểm chỉ cho máy Windows 10 bản 22H2 (bản dựng 19045); Windows 10 cũ hơn và Windows bản máy chủ vẫn không cài được. Trên Windows 10 script vẫn cài đủ các bước và in một dòng `Cảnh báo: Máy này chạy Windows 10 (bản dựng …). Windows 10 đã hết bản vá bảo mật thường kỳ và không nằm trong danh sách hệ điều hành Microsoft hỗ trợ cho .NET 10: chương trình điểm chỉ vẫn được cài theo quyết định 133, bệnh viện đã chấp nhận rủi ro này. Nên nâng máy lên Windows 11.` Bệnh viện đã được báo và chấp nhận các điểm sau: (a) Microsoft đã ngừng phát hành bản vá bảo mật thường kỳ cho Windows 10 từ tháng 10/2025 (trừ máy mua gói cập nhật bảo mật mở rộng ESU), nên lỗ hổng mới của Windows trên máy đó không được vá; (b) danh sách hệ điều hành Microsoft hỗ trợ cho .NET 10 không có Windows 10 Pro 22H2: .NET Runtime 10 chạy được nhưng Microsoft không kiểm thử và không hỗ trợ trên máy đó; (c) phần mềm chưa được chạy thử trên máy Windows 10 thật với máy đọc thật, và chưa kiểm chứng được driver, FDx SDK Pro của SecuGen bản bệnh viện đang có hỗ trợ Windows 10 (xem tài liệu kèm SDK). Vì vậy: chạy thử đạt ở UAT trên đúng máy Windows 10 đó trước; bật ở PROD cho máy Windows 10 cần Phòng CNTT và pháp chế đồng ý bằng văn bản về các điểm trên, ngoài các điều kiện của mục 5.56, 5.57. Máy Windows 10 nên được ưu tiên nâng lên Windows 11; máy chưa nâng được thì giữ Chrome hoặc Edge và phần mềm diệt virus luôn cập nhật, không dùng máy đó cho việc khác.
2. **.NET:** cài **.NET Runtime 10** và **ASP.NET Core Runtime 10**, bản Windows x64, vào thư mục mặc định `%ProgramFiles%\dotnet` (thường là `C:\Program Files\dotnet`; không cần Hosting Bundle). Kiểm tra: `& "$env:ProgramFiles\dotnet\dotnet.exe" --list-runtimes` có dòng `Microsoft.NETCore.App 10.…` và `Microsoft.AspNetCore.App 10.…`.
3. **Máy đọc và SDK:** cắm máy đọc vân tay SecuGen vào cổng USB của kiosk. Cài driver của SecuGen và **FDx SDK Pro for Windows** bản x64 (CNTT xin từ SecuGen đứng tên bệnh viện, lưu bản giấy phép đã chấp nhận). Để thư mục chứa `sgfplib.dll` bản x64 trong `%ProgramFiles%` (thường là `C:\Program Files`), ví dụ `%ProgramFiles%\SecuGen\SDK`; bộ cài để SDK ở chỗ khác thì **chép** (không di chuyển: file di chuyển giữ chủ sở hữu, quyền cũ) các file của SDK vào thư mục đó bằng Windows PowerShell mở bằng *Run as administrator*. Script chỉ cài khi **chỉ quản trị sửa được** `sgfplib.dll`, các DLL khác trong cùng thư mục, thư mục đó và mọi thư mục chứa nó tới `C:\` (bước 5): SDK trong thư mục tạo ngay dưới `C:\` (ví dụ `C:\SecuGen`) hay trong thư mục của người dùng thì không đạt. Chương trình gọi máy đọc qua SDK, không qua Windows Hello: máy đọc đang dùng driver vân tay của Windows (nhóm *Biometric devices* trong Device Manager) thì cài lại driver của SecuGen. Kho mã và gói cài không có file nào của SecuGen.
4. **Giải nén gói vào thư mục chỉ quản trị sửa được:** chép file gói `goi-trien-khai-iis-<mã commit>.zip` (mục 5.1) sang kiosk. Trong Windows PowerShell mở bằng *Run as administrator* (dùng tiếp cho bước 5): chép file vào `%ProgramFiles%\BTH-DOP\Goi` (`%ProgramFiles%` thường là `C:\Program Files`), **so mã SHA256 trước khi giải nén**, rồi giải nén cả gói vào `%ProgramFiles%\BTH-DOP\Goi\<mã gói>` (`<mã gói>` là mã commit trong tên file, ví dụ `%ProgramFiles%\BTH-DOP\Goi\1a2b3c4`):

   ```powershell
   $goi = "$env:ProgramFiles\BTH-DOP\Goi"   # thường là C:\Program Files\BTH-DOP\Goi
   New-Item -ItemType Directory -Path $goi -Force | Out-Null
   Copy-Item '<thư mục đã chép file vào>\goi-trien-khai-iis-<mã commit>.zip' $goi
   (Get-FileHash "$goi\goi-trien-khai-iis-<mã commit>.zip" -Algorithm SHA256).Hash   # phải trùng mã trên GitHub Actions (mục 5.1)
   Expand-Archive "$goi\goi-trien-khai-iis-<mã commit>.zip" "$goi\<mã gói>"
   ```

   **Không giải nén vào `C:\Setup`** hay thư mục khác tạo ngay dưới `C:\`, thư mục của người dùng, ổ USB. Lý do: chương trình điểm chỉ chạy bằng tài khoản `LOCAL SERVICE` từ các file chép từ thư mục `KioskFingerprintHelper\` của gói và đọc được mọi dấu vân tay; thư mục như `C:\Setup` nhận quyền *Authenticated Users: Modify* của `C:\`, nên mọi tài khoản đăng nhập được kiosk thay được file của gói trước khi quản trị chạy script. Script kiểm tra thư mục `KioskFingerprintHelper\` của gói (mọi file, thư mục con và mọi thư mục chứa nó) và dừng nếu không phải chỉ quản trị sửa được (bước 5), nhưng **không tự bảo vệ được chính nó**: file `cai-dat-diem-chi.ps1` bị sửa trước khi chạy thì không phát hiện được. Vì vậy so mã SHA256 và giải nén ngay vào thư mục chỉ quản trị sửa được, chạy script từ đó.
5. **Chạy script cài** bằng Windows PowerShell 5.1 có sẵn, bản 64-bit (không phải *Windows PowerShell (x86)*), mở bằng *Run as administrator*; `-DiaChiKiosk` là đúng địa chỉ trang kiosk mà trình duyệt mở (Prod hoặc UAT):

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "$env:ProgramFiles\BTH-DOP\Goi\<mã gói>\cai-dat-diem-chi.ps1" -DiaChiKiosk 'https://phieudongthuan.benhvien.example' -ThuMucSecuGen "$env:ProgramFiles\SecuGen\SDK"
   ```

   | Tham số | Ý nghĩa |
   |---|---|
   | `-DiaChiKiosk` | Bắt buộc khi cài. Địa chỉ trang kiosk dạng `https://tên-máy-chủ` (có cổng nếu không phải 443, không đường dẫn): Prod `https://phieudongthuan.benhvien.example`, UAT `https://phieudongthuan-uat.benhvien.example`. Script chuẩn hóa như chương trình điểm chỉ (chữ thường, bỏ `:443`, bỏ `/` cuối, tên miền tiếng Việt đổi sang punycode); địa chỉ khác dạng trên (`http://`, có đường dẫn như `/kiosk`, có `?`, `#`, tên đăng nhập, `*`, địa chỉ IP viết tắt) thì script dừng (mục 11). Mỗi kiosk gắn với một địa chỉ: mở trang kiosk bằng địa chỉ khác (ví dụ địa chỉ IP) thì không có nút điểm chỉ |
   | `-ThuMucSecuGen` | Bắt buộc khi cài. Thư mục chứa `sgfplib.dll` bản x64 của FDx SDK Pro (ghi thư mục, không ghi tên file), trên ổ đĩa trong của kiosk, ví dụ `%ProgramFiles%\SecuGen\SDK` (thường là `C:\Program Files\SecuGen\SDK`) |
   | `-ThuMucGoi` | Tùy chọn. Thư mục gói có `KioskFingerprintHelper\`; mặc định là thư mục chứa script |
   | `-GoCaiDat` | Gỡ cài đặt (bước 9) |

   Script không hỏi mật khẩu nào. Script in tên từng phần (dòng bắt đầu bằng `==`, từ `== 1.` đến `== 7.`); chạy lại nhiều lần được, kể cả khi cập nhật gói, mỗi lần làm lại từ đầu.

   **Kiểm tra trước, sai một điều thì dừng (mã thoát 1), chưa đổi gì** (`-DiaChiKiosk`, `-ThuMucSecuGen` kiểm tra trước, rồi đến phần `== 1. Kiểm tra kiosk (sai một điều thì dừng, chưa đổi gì)`): `-DiaChiKiosk` đúng dạng; có `-ThuMucSecuGen`; Windows bản máy trạm x64, Windows 11 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 (bản dựng 19045); Windows PowerShell bản 64-bit; chạy bằng quyền quản trị; `%ProgramFiles%\dotnet\dotnet.exe --list-runtimes` có `Microsoft.NETCore.App 10.*` và `Microsoft.AspNetCore.App 10.*`; có `sgfplib.dll` trong `-ThuMucSecuGen`, trên ổ đĩa trong của kiosk (không phải thư mục mạng `\\…`, ổ mạng hay ổ rời); chỉ quản trị sửa được `sgfplib.dll`, các DLL khác trong cùng thư mục, thư mục đó và mọi thư mục chứa nó tới gốc ổ đĩa; thư mục gói có đủ `KioskFingerprintHelper\KioskFingerprint.Helper.dll`, `KioskFingerprint.Helper.deps.json`, `KioskFingerprint.Helper.runtimeconfig.json`, `appsettings.json`; chỉ quản trị sửa được thư mục `KioskFingerprintHelper\` của gói (mọi file, mọi thư mục con) và mọi thư mục chứa nó tới gốc ổ đĩa; `appsettings.json` của gói đúng dạng; có Chrome hoặc Edge từ bản 146 (script in tên, bản, đường dẫn từng trình duyệt thấy được). *Chỉ quản trị sửa được* (chương trình điểm chỉ chạy bằng `LOCAL SERVICE` nạp các file này): ở ổ đĩa trong của kiosk; không phải liên kết (symbolic link, junction, mount point); chủ sở hữu là SYSTEM, Administrators hoặc TrustedInstaller; không tài khoản nào khác (kể cả người dùng của kiosk, Users, Authenticated Users, Everyone, `LOCAL SERVICE`) có quyền ghi, thêm, xóa, đổi quyền hay chiếm quyền sở hữu trên file, thư mục đó (Write, Modify, FullControl đều có các quyền này); với các thư mục chứa (thư mục cha, tới `C:\`), tài khoản khác được thêm file, thư mục mới (như *Authenticated Users* trên `C:\`) nhưng không được xóa, đổi quyền, chiếm quyền. Không tính quyền từ chối (Deny), quyền chỉ áp cho file, thư mục con (*Applies to: Subfolders and files only* và tương tự), quyền của CREATOR OWNER và OWNER RIGHTS. Chưa đạt thì script báo mọi đường dẫn, tài khoản và quyền chưa đạt trong một câu (mục 11). **Chỉ cảnh báo (dòng `Cảnh báo: …`), vẫn cài:** máy chạy Windows 10 bản 22H2 (quyết định 133, bước 1); một trình duyệt dưới bản 146; không thấy thiết bị USB của SecuGen (mã nhà sản xuất `VID_1162`: máy đọc chưa cắm); máy đọc đang dùng driver lớp Biometric của Windows; chữ ký số (Authenticode) của `sgfplib.dll` không hợp lệ. Câu báo đúng như script in và cách sửa: mục 11. Qua phần kiểm tra, script in máy, trang kiosk, thư viện SecuGen, gói, thư mục cài, tác vụ sẽ dùng.

   **Các phần cài:**
   - `== 2. Dừng chương trình điểm chỉ đang chạy, kiểm tra cổng 18130`: tắt, dừng tác vụ `\BTH-DOP\DiemChi` và chương trình điểm chỉ đang chạy (chỉ `dotnet.exe` chạy `KioskFingerprint.Helper.dll`, không dừng chương trình .NET khác), rồi kiểm tra cổng 18130: không có chương trình nào nghe, không nằm trong dải cổng Windows giữ riêng (`netsh int ipv4 show excludedportrange protocol=tcp`). Sai thì bật lại tác vụ như trước khi chạy script và dừng (mã thoát 1), chưa đổi gì.
   - `== 3. Chép chương trình vào …, kiểm tra quyền thư mục cài`: chép thư mục `KioskFingerprintHelper\` của gói vào `%ProgramFiles%\BTH-DOP\DiemChi` (thay file cũ, xóa file thừa), rồi kiểm tra thư mục cài như thư mục gói: chỉ quản trị sửa được mọi file, mọi thư mục con, chính thư mục đó và mọi thư mục chứa nó (`%ProgramFiles%\BTH-DOP`, `%ProgramFiles%`, `C:\`). Chưa đạt thì dừng (mã thoát 1) trước khi ghi cấu hình và đăng ký tác vụ: chương trình điểm chỉ không chạy (tác vụ chưa có, hoặc vẫn tắt từ phần `== 2.`), xử lý theo mục 11.
   - `== 4. Ghi appsettings.json, khóa quyền file`: ghi `appsettings.json` (UTF-8 không BOM) từ file của gói: `Helper:AllowedOrigin` là địa chỉ trang kiosk đã chuẩn hóa, `Reader:Kind` là `SecuGen`, `SecuGen:LibraryPath` là đường dẫn đầy đủ tới `sgfplib.dll`, `SecuGen:QualityMinimum` và `SecuGen:FakeDetectionLevel` giữ như trong gói; rồi khóa quyền file đó: bỏ kế thừa, Administrators và SYSTEM toàn quyền, LOCAL SERVICE chỉ đọc.
   - `== 5. Đăng ký tác vụ \BTH-DOP\DiemChi`: đăng ký (hoặc thay) tác vụ Task Scheduler chạy bằng tài khoản `LOCAL SERVICE` (tài khoản dịch vụ, quyền thường); hai lịch, khi khởi động máy và từ lúc cài, mỗi lịch lặp lại mỗi phút không hạn (chương trình thoát thì chạy lại trong vòng 1 phút; đang chạy thì bỏ qua lần mới); không giới hạn thời gian chạy; chạy cả khi dùng pin; chạy bù khi lỡ lịch; lệnh `"%ProgramFiles%\dotnet\dotnet.exe" "%ProgramFiles%\BTH-DOP\DiemChi\KioskFingerprint.Helper.dll"`, thư mục làm việc `%ProgramFiles%\BTH-DOP\DiemChi`.
   - `== 6. Chính sách trình duyệt LoopbackNetworkAllowedForUrls (Chrome, Edge)`: thêm đúng địa chỉ trang kiosk vào chính sách của Chrome và Edge nếu chưa có (bước 6 dưới đây).
   - `== 7. Chạy chương trình điểm chỉ và kiểm tra`: chạy tác vụ; hỏi chương trình tại `http://127.0.0.1:18130` (kèm địa chỉ trang kiosk, như trang kiosk hỏi) trong khoảng 15 giây, máy đọc bận thì hỏi lại; in `Kiểm tra chương trình điểm chỉ: Sẵn sàng (…).` (trong ngoặc là tên mẫu máy đọc) hoặc câu báo kèm cách sửa (mục 11). Rồi mở `<địa chỉ trang kiosk>/kiosk` xem header Content-Security-Policy: đúng là `CSP của …/kiosk có http://127.0.0.1:18130 trong connect-src.`; chưa có thì script nhắc sửa `web.config` của site `ConsentWeb` theo mục 5.56. Hai kiểm tra này chỉ in kết quả, không làm script dừng.

   Cài xong, script in (địa chỉ là `-DiaChiKiosk` đã chuẩn hóa; làm tiếp bước 6, 7 dưới đây):

   ```text
   Đã cài chương trình điểm chỉ cho trang https://phieudongthuan.benhvien.example.
   Việc còn lại trên kiosk:
     1. Khởi động lại Chrome, Edge (hoặc mở chrome://policy, edge://policy → Reload policies): LoopbackNetworkAllowedForUrls có địa chỉ trên, trạng thái OK.
     2. Mở trang kiosk → giữ biểu tượng bệnh viện 3 giây → "Dành cho nhân viên" → "Máy đọc vân tay" → "Kiểm tra": phải báo "Sẵn sàng (…)". Không có mục "Máy đọc vân tay" là máy chủ chưa bật điểm chỉ (Kiosk__Fingerprint__Enabled=true, docs/trien-khai.md mục 5.56) hoặc kiosk chưa tải lại trang.
   ```

   **Mã thoát:** `0` là đã cài (hoặc đã gỡ), kể cả khi dòng `Kiểm tra chương trình điểm chỉ: …` báo chưa sẵn sàng (đọc các dòng script in); `1` là dừng vì lỗi: script in `Lỗi: …` rồi `Chưa thay đổi gì trên kiosk.`, hoặc `Script dừng giữa chừng: sửa lỗi trên rồi chạy lại script (chạy lại nhiều lần được).` khi đã đổi một phần (mục 11).
6. **Chính sách trình duyệt:** script chỉ ghi chính sách `LoopbackNetworkAllowedForUrls` cho cả máy (Chrome: khóa `HKLM\SOFTWARE\Policies\Google\Chrome\LoopbackNetworkAllowedForUrls`, Edge: `HKLM\SOFTWARE\Policies\Microsoft\Edge\LoopbackNetworkAllowedForUrls`; giá trị chuỗi tên `1`, `2`, …, thêm ở số trống đầu tiên, không đổi giá trị khác), đúng địa chỉ trang kiosk, để trang kiosk gọi được `127.0.0.1` mà người bệnh không gặp hộp hỏi quyền. Cài lại với địa chỉ khác thì địa chỉ cũ vẫn còn, script in `Lưu ý: địa chỉ cài trước đây … vẫn còn trong LoopbackNetworkAllowedForUrls (script không xóa giá trị khác). Không dùng nữa thì xóa giá trị đó bằng regedit.` Không đặt `LocalNetworkAccessAllowedForUrls` (cho trang gọi được cả các máy khác trong mạng), `InsecurePrivateNetworkRequestsAllowed` hay cờ `--disable-web-security`. **Khởi động lại trình duyệt** (hoặc mở `chrome://policy`, `edge://policy` → *Reload policies*); trang chính sách phải có `LoopbackNetworkAllowedForUrls` chứa địa chỉ trang kiosk, trạng thái *OK*.
7. **Kiểm tra trên kiosk** (máy chủ đã bật điểm chỉ, mục 5.56; chưa bật thì hộp *Dành cho nhân viên* không có mục **Máy đọc vân tay**): mở trang kiosk → giữ biểu tượng bệnh viện 3 giây → **Dành cho nhân viên** → **Máy đọc vân tay** → **Kiểm tra**: đúng là **Sẵn sàng (…)** (trong ngoặc là tên mẫu máy đọc; chưa có bảng tên mẫu thì ghi *SecuGen*). Báo khác thì xử lý theo mục 11. Kiểm tra không lấy dấu vân tay.
8. **Lau máy đọc:** giữa hai người bệnh, lau mặt kính máy đọc theo quy định của khoa kiểm soát nhiễm khuẩn (loại khăn, nồng độ cồn theo khuyến cáo của SecuGen). Chưa có quy định thì chưa bật điểm chỉ ở Prod.
9. **Gỡ cài đặt** (PowerShell *Run as administrator*):

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "$env:ProgramFiles\BTH-DOP\Goi\<mã gói>\cai-dat-diem-chi.ps1" -GoCaiDat
   ```

   Cần quyền quản trị và Windows PowerShell bản 64-bit như khi cài. Script (từ `== 1. Dừng và xóa tác vụ \BTH-DOP\DiemChi` đến `== 4. Xóa …`) dừng và xóa tác vụ `\BTH-DOP\DiemChi`, dừng chương trình điểm chỉ, xóa khỏi `LoopbackNetworkAllowedForUrls` của Chrome và Edge **chỉ** giá trị bằng địa chỉ trang kiosk (lấy từ `-DiaChiKiosk` nếu có, không thì từ `appsettings.json` đã cài), rồi xóa thư mục `%ProgramFiles%\BTH-DOP\DiemChi` (thư mục `%ProgramFiles%\BTH-DOP\Goi` chứa các gói đã giải nén ở bước 4 và thư mục `\BTH-DOP\` trong Task Scheduler còn lại, không ảnh hưởng gì; không cài lại nữa thì xóa `%ProgramFiles%\BTH-DOP` bằng Windows PowerShell mở bằng *Run as administrator* sau khi gỡ). Không xóa được tác vụ (lỗi của Task Scheduler) thì script dừng (mã thoát 1), chưa xóa thư mục cài. Không biết địa chỉ trang kiosk thì script để nguyên chính sách trình duyệt và in `Cảnh báo: Không biết địa chỉ trang kiosk (không có -DiaChiKiosk, không đọc được …\appsettings.json): chưa gỡ chính sách trình duyệt. Chạy lại với -GoCaiDat -DiaChiKiosk <địa chỉ trang kiosk>.` Chạy lại nhiều lần được. Gỡ xong, script in `Đã gỡ chương trình điểm chỉ: kiosk chỉ ký tay. Không gỡ .NET, driver hay SDK của SecuGen. Khởi động lại Chrome, Edge để trình duyệt đọc lại chính sách.`

**Hằng ngày**

1. Mỗi sáng nhân viên bật máy, đăng nhập **tài khoản kiosk** (lần đầu đổi mật khẩu). Phiên đăng nhập giữ trong ngày (12 giờ, `Auth:RefreshTokenLifetimeHours`).
2. Đăng xuất máy: **giữ biểu tượng bệnh viện ở góc trên bên trái 3 giây** (một ngón, các ngón khác không chạm màn hình; máy có chuột thì nhấn giữ chuột cũng được) → hộp *Dành cho nhân viên* → *Đăng xuất máy kiosk* (cùng hộp có mục chọn camera quét thẻ khi kiosk là máy tính bảng, và mục chọn bàn phím cho người bệnh). Hộp quên đóng thì tự đóng sau 60 giây không ai chạm màn hình (kiosk về trang đầu). Thoát Chrome toàn màn hình: `Alt + F4` bằng bàn phím rời.
3. **60 giây không chạm** thì màn hình tự xóa thông tin và về trang đầu (10 giây cuối có nhắc).
4. Người bệnh nhập mã/CCCD sai ngày sinh **5 lần** thì máy tạm khóa tra cứu **5 phút** (quét thẻ cũng phải chờ; tự khai không kèm CCCD vẫn làm được). Mở khóa sớm: *Quản trị → Người dùng*, tài khoản kiosk có trạng thái **Tạm khóa tra cứu** → **⋯** → *Mở khóa*.
5. Người bệnh đã làm cùng phiếu gần đây (trong số ngày đặt ở *Cấu hình hệ thống → Kế thừa phiếu lần trước*, quyết định 27): kiosk hỏi *"Thông tin có thay đổi so với lần trước không?"*; *Không thay đổi* thì không hỏi lại các câu đã trả lời (không hiện câu trả lời cũ), Đồng ý/Không đồng ý và chữ ký vẫn làm lại.
6. Phiếu từ kiosk có nhãn **"Lập tại kiosk"** trong danh sách bộ phiếu và chi tiết phiếu. Nhân viên **đối chiếu CCCD** rồi bấm *Xác nhận cả bộ*; nhãn **"tự khai"** (màu cam) thì kiểm tra kỹ giấy tờ và thông tin hành chính trước khi xác nhận.
7. **Lưu phiếu, lấy thông tin** (quyết định 129): kiosk chờ máy chủ tối đa **40 giây**. Máy chủ thường tự báo lỗi trước đó: CSDL bị khóa thì chờ tối đa 30 giây, cộng thời gian tra HIS (tối đa `His__TimeoutSeconds`, mặc định 5 giây: giữ dưới 10 giây); qua ARR thì ARR thôi chờ `ConsentApi` sau thời gian chờ của ARR (mặc định 30 giây) và trả 502. Quá hạn thì kiosk thôi chờ và báo người bệnh: lấy thông tin thì *"Máy đang gặp sự cố kết nối…"* (quét thẻ bằng camera không tính là chạm màn hình: người bệnh không chạm thêm thì kiosk có thể về trang đầu, 60 giây sau lần chạm cuối, trước khi kịp báo); lưu phiếu thì *"Máy chưa nhận được kết quả lưu phiếu. Mời ông/bà đến quầy tiếp đón để nhân viên kiểm tra trước khi ký lại."* và xóa chữ ký trong khung, để chạm lại nút không gửi trùng. Lưu phiếu không có trả lời rõ ràng vì lý do khác (mất kết nối giữa chừng, lỗi 500 của máy chủ, 502, 504 của ARR, trả lời không đọc được) cũng báo như vậy; máy chủ từ chối (4xx) hoặc đang bảo trì (503) thì báo như trước, giữ chữ ký. Máy chủ có thể đã lưu: nhân viên kiểm tra như hướng dẫn sử dụng mục 2.15 trước khi cho ký lại. Kiosk về trang đầu cho người sau (hay nhân viên đăng xuất máy) thì hủy ngay yêu cầu đang chạy, kết quả về muộn bị bỏ qua: người sau không thấy thông tin của người trước. Trong lúc lưu, nút *Quay lại*, *Làm lại từ đầu* tạm khóa. Tải lại cấu hình kiosk bị lỗi giữa lượt (mạng chập chờn) thì người đang làm phiếu vẫn làm tiếp; kiosk chỉ báo *Kiosk tạm chưa dùng được* ở trang đầu.
8. **Điểm chỉ** (quyết định 130, kiosk đã cài máy đọc): bật máy là chương trình điểm chỉ tự chạy, không phải làm gì thêm. **Lau mặt kính máy đọc giữa hai người bệnh** theo quy định của khoa kiểm soát nhiễm khuẩn. Người bệnh không thấy nút **Điểm chỉ thay chữ ký**: giữ biểu tượng bệnh viện 3 giây → **Dành cho nhân viên** → **Máy đọc vân tay** → **Kiểm tra**, xử lý theo câu báo (mục 11); hộp không có mục **Máy đọc vân tay** là máy chủ chưa bật điểm chỉ hoặc kiosk chưa tải lại cấu hình (mục 11). Máy đọc lỗi giữa lượt thì kiosk tự chuyển người bệnh sang ký tay; điểm chỉ không được (không thấy ngón tay, ảnh chưa rõ) thì người bệnh lấy dấu lại hoặc bấm **Ký tay thay**. Rút máy đọc hay tắt chương trình không làm mất phiếu nào.

## 9c. Máy tính Windows của nhân viên có máy đọc vân tay (quyết định 132)

Máy tính của nhân viên (bàn tiếp đón, phòng khám, buồng bệnh) chạy **Windows 11** (hoặc Windows 10 bản 22H2, quyết định 133) và cắm máy đọc vân tay SecuGen thì người bệnh **điểm chỉ thay chữ ký** được ở chế độ ký của máy đó (hướng dẫn sử dụng, mục 2.8, 3.1). Cần đủ: máy chủ đã sửa CSP và bật `SigningMode__Fingerprint__Enabled` (mục 5.57); máy đã cài chương trình điểm chỉ theo các bước dưới. Thiếu điều nào thì máy đó ký tay như cũ. Máy không cài gì vẫn dùng phần mềm bình thường.

**Cổng cấp phép:** như mục 9b. Chưa có thư trả lời bằng văn bản của SecuGen **cho phép** hai điểm (c), (d) của giấy phép FDx SDK Pro thì **không cài chương trình điểm chỉ với máy đọc thật trên bất kỳ máy nhân viên nào**, kể cả máy chạy thử.

Cài bằng đúng script và đúng các bước của kiosk (mục 9b, *Điểm chỉ thay chữ ký*, bước 1–6 và 9), thêm tham số `-MayNhanVien`. Chương trình, tác vụ `\BTH-DOP\DiemChi`, thư mục cài, các điều kiểm tra quyền và chính sách trình duyệt giống hệt kiosk. Khác kiosk ở các điểm sau:

1. **Máy:** Windows 11 x64 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 x64 (bản dựng 19045, quyết định 133), Chrome hoặc Edge từ bản 146. Máy Windows 10: đọc lưu ý *Windows 10 bản 22H2* ở mục 9b bước 1 (rủi ro bệnh viện đã chấp nhận, điều kiện bật ở PROD), script in thêm một dòng cảnh báo. Script **không biến máy thành kiosk**: không khóa máy, không đổi tài khoản Windows. Nhân viên nên dùng tài khoản Windows thường (không quản trị); CNTT cài bằng tài khoản quản trị khi UAC bật (mục 9b, *Tài khoản cài*). Máy nhân viên có nhiều phần mềm hơn kiosk: chương trình chạy trên máy đó bằng tài khoản người dùng gọi được máy đọc, nên chỉ cài trên máy do CNTT quản lý, có phần mềm diệt virus, không cho người dùng tự cài phần mềm; không cài trên máy dùng chung không ai quản lý.
2. **Lệnh cài:** `-DiaChiTrang` (tên khác của `-DiaChiKiosk`) là địa chỉ trang phiếu mà trình duyệt của máy mở. **Mỗi máy một địa chỉ**: chương trình chỉ trả lời đúng địa chỉ đã cài, nên máy cài cho Prod không điểm chỉ được trên UAT và ngược lại (cài lại với địa chỉ khác để đổi).

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "$env:ProgramFiles\BTH-DOP\Goi\<mã gói>\cai-dat-diem-chi.ps1" -MayNhanVien -DiaChiTrang 'https://phieudongthuan.benhvien.example' -ThuMucSecuGen "$env:ProgramFiles\SecuGen\SDK"
   ```

   Script in dòng đầu `Cài trên máy nhân viên (-MayNhanVien): trong các câu báo bên dưới, "kiosk" là máy này, "trang kiosk" là trang phiếu mà trình duyệt của máy này mở, -DiaChiKiosk là -DiaChiTrang.` rồi chạy các phần `== 1.` đến `== 7.` như ở kiosk (phần đầu ghi `== 1. Kiểm tra máy nhân viên …`). Các câu báo lỗi dùng chung với kiosk (mục 11): đọc "kiosk" là máy đang cài.
3. **Cài xong, script in:**

   ```text
   Đã cài chương trình điểm chỉ cho trang https://phieudongthuan.benhvien.example.
   Việc còn lại trên máy này:
     1. Khởi động lại Chrome, Edge (hoặc mở chrome://policy, edge://policy → Reload policies): LoopbackNetworkAllowedForUrls có địa chỉ trên, trạng thái OK.
     2. Mở trang phiếu bằng Chrome hoặc Edge, đăng nhập, mở một phiếu đang chờ người bệnh ký → "Ký trên điện thoại" → trong hộp "Chuyển sang chế độ ký", dòng "Máy đọc vân tay" → "Kiểm tra": phải báo "Sẵn sàng (…)". …
     3. Máy thuộc miền (domain) mà Group Policy đã đặt chính sách LoopbackNetworkAllowedForUrls của Chrome, Edge: giá trị script vừa ghi sẽ bị xóa ở lần làm mới chính sách, CNTT thêm địa chỉ trên vào chính sách đó trong GPO.
   ```

4. **Máy thuộc miền (domain):** nếu Group Policy của bệnh viện đã đặt `LoopbackNetworkAllowedForUrls` cho Chrome hoặc Edge thì giá trị script ghi vào registry bị xóa khi chính sách làm mới: CNTT thêm địa chỉ trang phiếu vào chính sách đó trong GPO (chỉ đúng địa chỉ này; không đặt `LocalNetworkAccessAllowedForUrls`, mục 9b bước 6). Group Policy không đặt chính sách này thì giá trị của script được giữ.
5. **Kiểm tra trên máy** (máy chủ đã bật, mục 5.57): làm như việc 2 ở trên. Báo khác **Sẵn sàng (…)** thì xử lý theo mục 11 (các câu báo giống kiosk; máy không phải Windows báo *Chỉ dùng trên máy tính Windows*). Kiểm tra không lấy dấu vân tay; máy đọc chưa sẵn sàng vẫn bắt đầu ký được, người bệnh ký tay. Rồi làm thử trọn một phiếu với người bệnh giả lập: **Bắt đầu ký** → màn hình ký có nút **Điểm chỉ thay chữ ký** dưới khung ký tay → đồng ý, lấy dấu, xác nhận.
6. **Hằng ngày:** bật máy là chương trình điểm chỉ tự chạy. **Lau mặt kính máy đọc giữa hai người bệnh** theo quy định của khoa kiểm soát nhiễm khuẩn. Màn hình ký không có nút **Điểm chỉ thay chữ ký** khi: phiếu do người đại diện ký, máy đọc chưa sẵn sàng lúc mở màn hình ký, hoặc máy chủ chưa bật; người bệnh ký tay như cũ, không có thông báo lỗi nào. Máy đọc lỗi giữa chừng thì màn hình ký đưa người bệnh về khung ký tay.
7. **Gỡ cài đặt:** như mục 9b bước 9 (`-GoCaiDat`; thêm `-MayNhanVien` để lời script in nói về máy nhân viên).

## 10. Danh sách kiểm tra sau triển khai

1. `https://…/health/ready` trả `Healthy`; `http://` chuyển sang `https://` (hoặc không mở).
2. Đăng nhập `admin`, đổi mật khẩu; đã xóa `Seed__AdminPassword`.
3. **Quản trị → Cấu hình hệ thống**: nhập cơ quan chủ quản, tên bệnh viện, địa danh; mở một phiếu nháp → PDF in đúng tên. Đặt số ngày **Kế thừa phiếu lần trước** nếu dùng (0 là tắt). Tải logo và **khung chữ ký** (ảnh thiết kế của bệnh viện, **PNG** tối đa 1 MB, nên ngang 4:3; bệnh viện dùng điểm chỉ trên kiosk màn hình ngang thì nên ngang hơn, khoảng 2,5:1, vì ở đó khung ký thấp lại và hẹp theo tỉ lệ ảnh; ảnh khác thì mở bằng Paint rồi lưu lại PNG): khung ký trên điện thoại, kiosk, máy tính và khung chữ ký mẫu dùng ảnh này làm nền, và mỗi chỗ ký trên PDF in khung này. Xem PDF một phiếu nháp → chỗ ký có khung trống; ký hoàn tất một phiếu thử → chữ ký nằm giữa khung. Phiếu ký xong trước khi tải khung giữ PDF cũ, không có khung.
4. **Mẫu phiếu**: Phòng KHTH rà soát hai mẫu phiếu của bệnh viện (được tạo ở trạng thái nháp khi không có dữ liệu demo, xem [mẫu phiếu](mau-phieu.md)) và **phát hành**; mẫu `40-BV2` chọn khoa trước khi phát hành (mục 5.4).
5. Tạo khoa/phòng và tài khoản thật; đăng nhập thử từng vai trò (menu chỉ hiện đúng chức năng).
6. Trên điện thoại (mục 9a): quét QR CCCD bằng camera (cần HTTPS), lập một phiếu thử với người bệnh giả lập, ký, hoàn tất, xem PDF, rồi **thu hồi** phiếu thử (ghi lý do "kiểm tra triển khai").
7. Kiosk (mục 9b): quét thử vài thẻ CCCD thật (họ tên có dấu đọc đúng), làm trọn một bộ phiếu với người bệnh giả lập, nhân viên tiếp đón **Xác nhận cả bộ**; nhập sai ngày sinh 5 lần thấy máy tạm khóa tra cứu; để yên 60 giây thấy màn hình tự về trang đầu. Kiosk là máy tính bảng: gõ thử bằng bàn phím của máy (mục 9b, *Phần cứng* bước 4).
8. Lượt tiếp nhận (mục 5.6, nếu dùng): bật công tắc ở Cấu hình hệ thống; hoàn tất một phiếu thử của người bệnh có lượt tiếp nhận hôm nay trên HIS; danh sách đúng thời gian, nơi tiếp nhận; chân PDF có số tiếp nhận và người tiếp nhận; mở lại hộp ký phiếu khác của người bệnh đó thấy phiếu vừa gắn ở cột *Các phiếu đã gắn vào*. Tắt thử công tắc: hộp ký không còn bảng lượt. Thu hồi phiếu thử. Nếu dùng gợi ý theo họ tên (quyết định 126): lập phiếu thử cho một hồ sơ thử không nhập mã y tế, số CCCD, chỉ có họ tên và năm sinh của một người có lượt tiếp nhận hôm nay trên HIS; hộp ký có cảnh báo *Gợi ý theo họ tên và năm sinh* và cột *Người bệnh trên HIS*; hoàn tất được với lượt gợi ý, rồi thu hồi phiếu thử. Từ quyết định 127, hồ sơ thử chưa có mã y tế sẽ nhận mã người bệnh trên HIS của lượt đã chọn (kiểm tra: hồ sơ thử có mã y tế, trang **Xuất PDF** có tên file của phiếu thử): sau khi thử, sửa hồ sơ thử **xóa mã y tế** đó để hồ sơ thật của người bệnh nhận được mã.
9. Báo cáo điều dưỡng (mục 5.7): Phòng Điều dưỡng cài khoa báo cáo và số giường; một điều dưỡng lập, lưu nháp, gửi báo cáo khoa mình (gửi xong thấy khóa); Phòng Điều dưỡng xem bảng tổng hợp, in PDF, xuất Excel, bấm **Trả lại khoa** một báo cáo thử kèm lý do (khoa thấy ai trả lại và lý do); giao khoa nhập số liệu HIS, một khoa được giao nhập thử ở trang Báo cáo của khoa và bảng tổng hợp hiện số đó kèm tên khoa; lấy số liệu HIS (nếu đã cài).
10. Mã QR (mục 9a1): trên máy tính mở phần mềm bằng tên miền chính thức, bấm **Mã QR cho người bệnh** ở một phiếu thử; một điện thoại **bắt Wi-Fi dành cho người bệnh** quét mã, nhập ngày sinh, ký; màn hình nhân viên báo đã ký. Quét lại mã bằng điện thoại khác thấy bị từ chối. Thu hồi phiếu thử.
11. Chạy sao lưu đầu tiên (CSDL + thư mục PDF) và **khôi phục thử** sang máy chủ thử nghiệm.
12. Lưu 3 khóa vào kho mật khẩu và bản niêm phong; ghi lại người giữ.
13. Thiết lập giám sát `/health/ready` và cảnh báo dung lượng đĩa.
14. Lưu lại phiên bản đã triển khai (mã commit/`APP_VERSION`) vào biên bản bàn giao.
15. Trước ngày dùng thật: xóa phiếu, báo cáo điều dưỡng chạy thử (kể cả phiếu thử ở các bước trên) bằng `xoa-du-lieu-chay-thu.ps1` (mục 5.11).
16. Chế độ bảo trì (mục 5.12): bật thử ở **Quản trị → Bảo trì hệ thống**; một máy đăng nhập tài khoản thường và một kiosk thấy màn hình "Hệ thống đang bảo trì" kèm lý do; tài khoản quản trị vẫn mở được Cấu hình hệ thống, thấy dải vàng; tắt bảo trì: máy kia làm tiếp được, không phải đăng nhập lại.
17. Điểm chỉ (quyết định 130, chỉ khi đã bật, mục 5.56 và 9b): header CSP của `<địa chỉ phần mềm>/kiosk` có `connect-src 'self' http://127.0.0.1:18130`; trên mỗi kiosk có máy đọc, **Dành cho nhân viên** → **Máy đọc vân tay** → **Kiểm tra** báo **Sẵn sàng (…)**; ở UAT làm trọn một bộ phiếu với người bệnh giả lập bằng **Điểm chỉ thay chữ ký** (đồng ý, lấy dấu, xem lại ảnh, xác nhận), nhân viên **Xác nhận cả bộ**: chi tiết phiếu ghi *điểm chỉ (ngón trỏ phải)*, PDF có ảnh dấu vân tay xám trong ô ký và dòng *Điểm chỉ (ngón trỏ phải)*; *Nhật ký hệ thống* có `ConsentForms.PatientSigned` kèm ngón tay, không có ảnh. Kiosk chưa cài chương trình (hoặc máy tính bảng): không có nút, ký tay như cũ. Ghi số các phiếu thử để xóa theo mục 5.56.
18. Điểm chỉ ở chế độ ký trên máy nhân viên (quyết định 132, chỉ khi đã bật, mục 5.57 và 9c): trên mỗi máy đã cài, hộp **Chuyển sang chế độ ký** → **Máy đọc vân tay** → **Kiểm tra** báo **Sẵn sàng (…)**; ở UAT ký trọn một phiếu của người bệnh giả lập bằng **Điểm chỉ thay chữ ký**, rồi một bộ phiếu: chi tiết phiếu ghi *điểm chỉ (ngón trỏ phải)*, PDF có ảnh dấu vân tay trong ô ký; *Nhật ký hệ thống* có `ConsentForms.PatientSigned` kèm ngón tay, không có ảnh. Phiếu do người đại diện ký, phiên ký qua mã QR trên điện thoại của người bệnh và máy chưa cài chương trình: không có nút, ký tay như cũ. Ghi số các phiếu thử để xóa theo mục 5.56.
19. Báo cáo điều dưỡng theo mẫu của khoa (quyết định 131, mục 5.58): Phòng Điều dưỡng chọn mẫu **Khám bệnh**, **Điều trị ban ngày** cho hai khoa và đánh dấu các khoa ở cột **Bảng của KB**; đăng nhập tài khoản của từng khoa, lập một báo cáo thử: Khoa Khám bệnh thấy hai bảng theo khoa và dòng **TSNB đến khám**; Khoa Điều trị ban ngày thấy **NB còn sau 16h00** tự cộng bốn dòng con; một khoa khác thấy mẫu như cũ. In PDF từng báo cáo; bảng tổng hợp vẫn đủ cột như trước.

## 11. Sự cố thường gặp

| Hiện tượng | Nguyên nhân | Xử lý |
|---|---|---|
| API không khởi động, log ghi "Thiếu khóa ký JWT" / "Thiếu khóa bảo vệ dữ liệu" | Thiếu hoặc sai định dạng biến môi trường | Kiểm tra 3 khóa (Base64 32 byte cho `DataProtection__*`), khởi động lại |
| "Dữ liệu minh họa (Seed:DemoData) không được bật ở môi trường Production" | `Seed__DemoData=true` | Đặt `false` |
| `Join-Path : Cannot bind argument to parameter 'Path' because it is an empty string` (hoặc `… parameter 'LiteralPath' …`) khi chạy `cap-nhat-csdl.ps1`, `xem-phien-ban.ps1` bằng `powershell -File` | Gói 131 trở về trước: đường dẫn mặc định tính trong phần khai báo tham số, Windows PowerShell 5.1 gọi bằng `-File` để trống `$PSScriptRoot` ở đó. Script dừng trước khi kết nối CSDL | Thêm `-FileSql C:\Setup\goi-<mã>\cap-nhat-csdl.sql` (hoặc `-Goi C:\Setup\goi-<mã>` cho `xem-phien-ban.ps1`) vào cuối lệnh. Đã dừng Application Pool mà chưa chạy lại được thì khởi động lại để bản cũ chạy tiếp. Các gói sau gói 131 đã sửa (mục 5.29) |
| HTTP 500.19, mã `0x8007000d`, file `D:\Apps\ConsentApi\web.config` | IIS chưa có mô-đun ASP.NET Core: chưa cài Hosting Bundle 10, hoặc cài trước IIS | Cài (hoặc *Repair*) **ASP.NET Core Hosting Bundle 10.0**, rồi `iisreset`. Kiểm tra: `(Get-WebGlobalModule -Name AspNetCoreModuleV2).Name` in ra tên mô-đun; `dotnet --list-runtimes` có `Microsoft.AspNetCore.App 10.0.x` |
| `Bad Request - Invalid Hostname` (400) khi gọi `/api` hoặc `/health` qua site `ConsentWeb` | Rule *API proxy* chuyển tới `http://localhost:5080`; Windows có thể hiểu `localhost` là IPv6 `::1`, trong khi site `ConsentApi` chỉ nhận `127.0.0.1` | Sửa `web.config` của `ConsentWeb` thành `http://127.0.0.1:5080/{R:1}` (gói từ ngày 14/11/2026 đã sửa sẵn) |
| HTTP 500.19, file `D:\Apps\ConsentWeb\web.config` | Chưa cài URL Rewrite | Cài URL Rewrite và ARR, rồi `iisreset` |
| HTTP 500.30, nhật ký *.NET Runtime* ghi `Seed:AdminPassword … chưa đủ mạnh` | Mật khẩu tạm của `admin` không đạt quy tắc (10–128 ký tự, có chữ thường, chữ hoa, chữ số, ký tự đặc biệt, **không chứa `admin`**) | Đặt lại biến `Seed__AdminPassword`, rồi `Restart-WebAppPool ConsentApi`. Xem lỗi: `$e = Get-WinEvent -LogName Application -MaxEvents 50 \| Where-Object ProviderName -eq '.NET Runtime' \| Select-Object -First 1; ($e.Message -split "`r?`n")[0..14]` |
| HTTP 500.30 ở `http://127.0.0.1:5081/health`, Event Log (*IIS AspNetCore Module V2*) ghi `failed to load coreclr … CLR worker thread exited prematurely` | API thông tin người bệnh dừng khi khởi động vì thiếu hoặc sai biến môi trường, thường là thiếu `PatientInfo__Query` | Xem tên các biến đã đặt (không in giá trị): `(Get-WebConfiguration -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "system.applicationHost/applicationPools/add[@name='PatientInfoApi']/environmentVariables/add").name`. Đặt lại biến còn thiếu như mục 5.5 bước 4, rồi `Restart-WebAppPool PatientInfoApi` |
| Hộp ký báo *Không lấy được danh sách tiếp nhận từ HIS* | Site `PatientInfoApi` không chạy; chưa đặt `PatientInfo__EncounterQuery` (nhật ký `ConsentApi`: *trả mã 501 khi tra lượt tiếp nhận*); câu truy vấn lỗi hoặc CSDL HIS không truy cập được (mã 503, mã lỗi SQL trong Event Log) | Kiểm tra như mục 5.6 bước 4; sửa câu truy vấn hoặc quyền `SELECT`, `Restart-WebAppPool PatientInfoApi`. Trong lúc chờ sửa, quản trị tắt công tắc ở *Cấu hình hệ thống* để nhân viên hoàn tất tiếp (bấm *Thử lại* trong hộp ký) |
| Không có gợi ý theo họ tên dù HIS có lượt của người trùng họ tên, năm sinh (quyết định 126) | Câu truy vấn chưa có `@FullName`, hoặc `PatientInfoApi` bản trước quyết định 126 (nhật ký `ConsentApi`: *chưa tra lượt tiếp nhận theo họ tên (mã 501)* hoặc *(mã 400)*); điều kiện họ tên của câu truy vấn phân biệt dấu (collation `_AS`); thiếu cột `FullName`, `BirthYear` (hoặc `DateOfBirth`); họ tên, năm sinh trong hồ sơ khác trên HIS (cả hai tên đều có dấu mà dấu khác nhau thì không khớp) | Cài gói mới (mục 5.10) hoặc thay thư mục `PatientInfoApi` (mục 5.4 bước 5); sửa câu truy vấn như mục 5.6 bước 2, 3; thử như mục 5.6 bước 4 (*Thử theo họ tên*) |
| Công tắc *Bắt buộc chọn lượt tiếp nhận* ở Cấu hình hệ thống bị khóa (màu xám) | `ConsentApi` chưa cấu hình API thông tin người bệnh | Đặt `PatientSource__Provider`, `PatientSource__BaseUrl`, `PatientSource__ApiKey` như mục 5.5 bước 6, rồi `Restart-WebAppPool ConsentApi` |
| Tra cứu trả 503, hoặc màn hình báo "Chưa kết nối được hệ thống thông tin người bệnh" | API không truy vấn được CSDL bệnh viện, hoặc phần mềm phiếu không gọi được API | Xem Event Log: `Get-WinEvent -LogName Application -MaxEvents 100 \| Where-Object { $_.Message -like '*PatientInfo.Lookup*' -or $_.Message -like '*ApiPatientSource*' } \| Select-Object -First 3 \| Format-List TimeCreated, Message`. Mã lỗi SQL: `18456` sai tài khoản/mật khẩu, `208` sai tên bảng, `207` sai tên cột, `229` thiếu quyền `SELECT`, `53`/`-1` không tới được máy chủ SQL. *API thông tin người bệnh trả mã 401*: khóa của `ConsentApi` khác khóa của `PatientInfoApi` |
| `/health/ready` trả 503 | Không kết nối được SQL Server | Kiểm tra chuỗi kết nối, tường lửa cổng 1433, chứng chỉ SQL (`TrustServerCertificate`) |
| `Named Pipes Provider, error: 40` / `The network path was not found` (khi chạy `cap-nhat-csdl.ps1` hoặc API) | Không tới được SQL Server: sai tên máy, bản cài theo tên riêng, TCP/IP tắt, tường lửa chặn 1433, dịch vụ SQL chưa chạy | Dùng `Server=tcp:<máy>,1433` (hoặc `<máy>\<TÊN>` + SQL Server Browser); `Get-Service *SQL*`; bật TCP/IP, cổng 1433 trong SQL Server Configuration Manager; `Test-NetConnection <máy-SQL> -Port 1433` |
| `Process should have elevated status to access IIS configuration data`, rồi `Cannot find drive 'IIS'` và `No mapping between account names and security IDs` | PowerShell không chạy bằng quyền quản trị nên không tạo được Application Pool; `icacls` lỗi theo vì tài khoản `IIS AppPool\…` chưa tồn tại | Mở PowerShell bằng *Run as administrator*, chạy lại nguyên khối lệnh |
| Không đọc được CCCD/PDF, lỗi "không khớp mã băm" sau khôi phục | Đặt sai khóa `FieldEncryptionKey` hoặc thư mục PDF khác thời điểm với CSDL | Đặt lại đúng khóa cũ; khôi phục thư mục PDF cùng thời điểm |
| Camera không bật khi quét CCCD trên máy tính (khung đen, không báo lỗi) | Lỗi phần mềm ở các gói cài trước ngày 16/11/2026: camera không bao giờ bật (quyết định 34) | Cài gói mới. Từ gói mới, hộp thoại ghi *"Đang mở camera…"* rồi bật camera, hoặc ghi rõ lý do như dòng dưới |
| Hộp thoại quét bằng camera báo lỗi | *"…chỉ hoạt động khi truy cập qua HTTPS"*: trang mở bằng `http://`. *"Bạn chưa cho phép…"*: trình duyệt hoặc Windows chặn camera. *"Không tìm thấy camera"*: máy không có webcam hoặc webcam chưa nhận. *"…ứng dụng khác sử dụng"*: Zalo, Teams, Zoom… đang giữ camera. *"Không mở được camera (tên lỗi)"*: lỗi khác của trình duyệt | Dùng HTTPS với chứng chỉ được tin cậy. Cho phép camera: biểu tượng bên trái thanh địa chỉ → *Camera* → *Cho phép*, tải lại trang; Windows: *Settings → Privacy & security → Camera*, bật cả *Let desktop apps access your camera*. Kiểm tra webcam trong *Device Manager → Cameras*. Đóng ứng dụng đang dùng camera |
| Camera bật nhưng lâu không nhận mã QR, nhất là mã trên thẻ CCCD | Gói cài trước ngày 17/11/2026: bộ đọc chỉ thử khoảng 2 khung hình mỗi giây ở 1280×720 và không phóng to mã nhỏ (quyết định 39). Webcam độ phân giải thấp hoặc lấy nét cố định; thẻ để quá xa (mã quá nhỏ) hoặc quá gần (mờ); mặt thẻ lóa đèn | Cài gói mới. Đưa mã vào khung vuông, cách camera khoảng một gang tay, giữ yên; hình mờ thì đưa thẻ ra xa hơn một chút. Dùng webcam Full HD có tự lấy nét (mục 9b, *Phần cứng* bước 3), hoặc máy quét 2D. Mã trên VNeID: tăng độ sáng màn hình điện thoại |
| Kiosk ghi *"Camera của kiosk chưa dùng được (…)"* | Trình duyệt kiosk chưa được cho phép dùng camera, không thấy camera, hoặc camera đang bị ứng dụng khác dùng | Cho phép camera cho địa chỉ phần mềm (mục 9b, *Phần cứng* bước 3); người bệnh vẫn dùng máy quét |
| Máy tính bảng quét mã QR bằng camera trước (màn hình nhân viên hoặc kiosk), muốn dùng camera sau | Màn hình nhân viên chỉ *ưu tiên* camera sau: trình duyệt không biết camera nào ở mặt sau thì mở camera đầu tiên. Kiosk chủ ý mở camera trước. Gói cài trước quyết định 123 không có nút đổi camera | Cài gói mới. Màn hình nhân viên: bấm **Đổi sang camera sau** dưới khung hình. Kiosk: giữ biểu tượng bệnh viện 3 giây → **Camera sau** (mục 9b). Máy nhớ lựa chọn, riêng cho màn hình nhân viên và kiosk. Không có nút (hoặc mục chọn camera): trình duyệt chỉ thấy một camera, cập nhật trình duyệt |
| Kiosk trên máy tính bảng: chạm vào ô mà bàn phím của máy không hiện | Máy có gắn máy quét mã QR (USB hoặc Bluetooth): máy coi là bàn phím rời, không mở bàn phím ảo. Gói cài trước quyết định 128 luôn dùng bàn phím trên màn hình của phần mềm | Cài gói mới. Hộp **Dành cho nhân viên** → **Bàn phím cho người bệnh** → *Bàn phím trên màn hình*; hoặc bật mục cho hiện bàn phím ảo khi có bàn phím rời trong cài đặt của máy (mục 9b, *Phần cứng* bước 4) |
| Kiosk 32 inch không còn bàn phím số, bàn phím tiếng Việt trên màn hình | Hộp **Dành cho nhân viên** → **Bàn phím cho người bệnh** đang chọn *Bàn phím của máy* (Windows không tự mở bàn phím ảo khi có máy quét) | Giữ biểu tượng bệnh viện 3 giây → **Bàn phím cho người bệnh** → *Tự động* |
| iPhone: bàn phím số không có phím Enter để sang ô sau | Bàn phím số, bàn phím điện thoại của iPhone không có phím Enter (iPad, Android có) | Chạm mũi tên **∨** phía trên bàn phím để sang ô sau, hoặc **Xong** rồi chạm **Lấy thông tin**, **Tiếp tục** trên màn hình |
| Bàn phím của máy gợi ý họ tên, địa chỉ của người bệnh trước | Bàn phím của máy học từ đã gõ (ô nhập của kiosk đã tắt gợi ý, tự sửa, tự điền nhưng không tắt được phần học từ của bàn phím) | Tắt mục học từ, gợi ý cá nhân hóa trong cài đặt bàn phím của máy; xóa từ đã học (mục 9b, *Phần cứng* bước 4) |
| Màn hình nhân viên: bấm đổi camera thì máy ghi *"Không mở được camera sau (…). Máy dùng lại camera vừa dùng."* | Camera vừa chọn đang bị ứng dụng khác dùng, là camera hồng ngoại hoặc camera ảo, hoặc vừa bị tháo | Đóng ứng dụng đang dùng camera, mở lại khung quét rồi bấm đổi lại. Lựa chọn chỉ được nhớ khi camera đã bật được, nên các lần quét sau không bị ảnh hưởng |
| Kiosk có webcam nhưng màn hình **Quét CCCD** chỉ hiện hướng dẫn máy quét | Trang không chạy HTTPS, hoặc trình duyệt đang chặn camera cho trang (đã có người chọn *Chặn*, hoặc chính sách trình duyệt) | Mở kiosk bằng địa chỉ `https://`; bỏ chặn: biểu tượng bên trái thanh địa chỉ → *Camera* → *Cho phép*, hoặc đặt `VideoCaptureAllowedUrls` (mục 9b) để không bị hỏi lại |
| Kiosk (thường là máy tính bảng dùng Wi-Fi) đứng mãi ở **Đang lưu…** sau khi ký (gói trước quyết định 129), hoặc báo *"Máy chưa nhận được kết quả lưu phiếu"* | Kiosk không nhận được trả lời rõ ràng khi lưu phiếu. Hay gặp nhất: yêu cầu lưu phiếu không tới được máy chủ, hoặc trả lời không về được kiosk. Đây là yêu cầu lớn nhất của kiosk (kèm ảnh chữ ký, 50–700 KB tùy độ phân giải màn hình; các yêu cầu khác khoảng 1 KB): Wi-Fi yếu ở chỗ đặt máy, tường lửa hoặc IPS giữ yêu cầu có nội dung lớn, mạng Wi-Fi giới hạn tốc độ tải lên. Kiosk cũng báo như vậy khi máy chủ lỗi (500), khi `ConsentApi` trả lời chậm hơn thời gian chờ của ARR (502 sau khoảng 30 giây: CSDL bị khóa, HIS chậm) hoặc ARR không tới được `ConsentApi` (502, 504). Máy chủ trả lời mọi yêu cầu lưu trong khoảng 35 giây (CSDL bị khóa, không trả lời thì báo lỗi); qua ARR thì chậm nhất là thời gian chờ của ARR | Cài gói từ quyết định 129 (kiosk thôi chờ sau 40 giây, báo người bệnh đến quầy). Nhân viên kiểm tra phiếu đã lưu chưa (hướng dẫn sử dụng mục 2.15). Trên máy chủ, mở nhật ký IIS của site `ConsentWeb` (UAT cài chung máy với Prod: `ConsentWeb-UAT`; thư mục xem trong IIS Manager, mục *Logging* của site, thường là `%SystemDrive%\inetpub\logs\LogFiles\W3SVC<số>`). Giờ trong nhật ký IIS là giờ UTC (chậm hơn giờ Việt Nam 7 giờ), `time-taken` tính bằng mili giây. Tìm dòng `POST /api/v1/kiosk/submit` từ IP máy kiosk lúc đó: `sc-status` 200 là máy chủ **đã lưu**, trả lời mất trên đường về kiosk (lỗi đường mạng; bộ phiếu đã có, người bệnh không ký lại); 500 là lỗi ở máy chủ (xem nhật ký `ConsentApi`); 502 với `sc-substatus` 3, `sc-win32-status` 12002 và `time-taken` bằng thời gian chờ của ARR (mặc định 30000; xem bằng lệnh chỉ đọc `%windir%\system32\inetsrv\appcmd.exe list config -section:system.webServer/proxy /config:*`, thuộc tính `timeout`) là ARR thôi chờ vì `ConsentApi` trả lời chậm, thường do CSDL bị khóa hoặc HIS chậm (xem nhật ký IIS của site `ConsentApi` cùng lúc: `time-taken` lớn, `sc-status` 500; và nhật ký `ConsentApi`); 502 với `time-taken` nhỏ, 504 là ARR không tới được `ConsentApi` (site, Application Pool dừng); không có dòng nào, hoặc `time-taken` khoảng 40000 với `sc-win32-status` khác 0 (kiosk đã thôi chờ, ngắt kết nối), là lỗi đường mạng (nếu thời gian chờ của ARR đặt trên 40 giây thì xem thêm nhật ký của site `ConsentApi`). Dòng `Timer_EntityBody` trong `C:\Windows\System32\LogFiles\HTTPERR` (máy chủ chờ 120 giây không nhận đủ nội dung) từ IP đó cũng là lỗi đường mạng; từ gói quyết định 129 ít gặp vì kiosk thôi chờ sau 40 giây. Phân biệt mạng với máy chủ: trên máy tính nối mạng dây ký kín khung chữ ký (ảnh lớn như máy tính bảng) vẫn lưu được thì lỗi ở đường mạng; thử máy kiosk ở gần bộ phát Wi-Fi, hoặc máy tính xách tay cùng Wi-Fi; nhờ bộ phận mạng xem tường lửa, IPS và giới hạn tốc độ của mạng Wi-Fi |
| PDF không hiển thị trong ứng dụng (trang trắng) | Reverse proxy ghi đè CSP, thiếu `frame-src blob:` | Dùng CSP như `deploy/iis/web.frontend.config` / `frontend/nginx.conf` |
| 429 "Bạn thao tác quá nhiều lần" | Vượt giới hạn đăng nhập (10 lần/phút/IP), xuất dữ liệu (10 lần/phút/người) hoặc mở mã QR ký trên điện thoại (30 lần/phút/IP) | Chờ 1 phút; nếu nhiều máy chung IP qua NAT, tăng `RateLimiting__AuthPermitLimit` (hoặc `RateLimiting__RemoteSigningPermitLimit` cho Wi-Fi người bệnh) |
| Nhật ký ghi IP là `127.0.0.1` | Reverse proxy không gửi `X-Forwarded-For` hoặc `ReverseProxy__TrustAllProxies=false` | Cấu hình proxy gửi header và bật biến trên (chỉ khi API không mở cổng ra ngoài) |
| Nhân viên trong bệnh viện bị báo **Đang ở ngoài mạng của bệnh viện** | Đang giới hạn truy cập theo mạng (mục 5.26) mà mạng của máy đó (Wi-Fi mới, mạng khoa) chưa có trong các dải đã khai báo | Xem địa chỉ máy (`ipconfig`, hoặc *Nhật ký hệ thống*: *Đăng nhập thất bại* lý do `outside_network`, cột IP), thêm dải ở *Cấu hình hệ thống* → **Truy cập từ ngoài bệnh viện**; gấp thì tắt giới hạn |
| Trang **Hỗ trợ** báo **Bản cài này chưa kèm hướng dẫn sử dụng** | Bản giao diện build không có thư mục `docs` (build tay chỉ chép thư mục `frontend`, hoặc Docker thiếu thư mục `docs`) | Cài gói từ quy trình *Gói triển khai IIS*; Docker: chép thư mục `docs` lên máy chủ rồi build lại ảnh `web` (mục 5.27) |
| Trang **Hỗ trợ** có chữ nhưng ảnh không hiện | Thư mục `huong-dan-su-dung` chưa được chép vào thư mục giao diện | Chép lại thư mục `ConsentWeb` từ gói bằng `robocopy … /MIR` (mục 5.10), Ctrl+F5 |
| Thẻ **Truy cập từ ngoài bệnh viện** ghi **Máy bạn đang dùng** là `127.0.0.1` hoặc `::1` | IIS (ARR) không gửi `X-Forwarded-For` tới API | Bật *Preserve client IP in the following header* (mục 5.26), mở lại trang từ máy tính khác |
| API không khởi động (HTTP 500.30) ngay sau khi đặt `Kiosk__Fingerprint__Enabled` hoặc `SigningMode__Fingerprint__Enabled` (nhật ký ghi tên khóa tương ứng, `'SigningMode:Fingerprint:Enabled'`) | Giá trị không phải `true` hoặc `false` (ví dụ `1`, `yes`, để trống). Nhật ký *.NET Runtime* ghi `Failed to convert configuration value '…' at 'Kiosk:Fingerprint:Enabled' to type 'System.Boolean'` | Đặt lại `true` hoặc `false` (không phân biệt hoa thường), hoặc xóa biến (mục 5.56), rồi `Restart-WebAppPool ConsentApi` (UAT chung máy: `ConsentApi-UAT`). Xem lỗi như dòng 500.30 ở trên |
| Kiosk Windows không có nút **Điểm chỉ thay chữ ký** | Một trong các điều kiện ở mục 9b chưa đạt; kiosk không bao giờ hỏi quyền hay báo lỗi với người bệnh | Giữ biểu tượng bệnh viện 3 giây → **Dành cho nhân viên** → **Máy đọc vân tay** → **Kiểm tra**, xử lý theo câu báo ở các dòng dưới (hộp không có mục **Máy đọc vân tay**: dòng ngay dưới). Câu báo xếp theo thứ tự kiosk kiểm tra: dừng ở điều đầu tiên chưa đạt |
| Hộp **Dành cho nhân viên** không có mục **Máy đọc vân tay** | Máy chủ chưa bật điểm chỉ (chưa đặt `Kiosk__Fingerprint__Enabled=true`), hoặc kiosk chưa tải lại cấu hình sau khi bật: mục này chỉ có khi máy chủ đã bật | Mục 5.56 bước 2 hoặc 3; đăng xuất máy kiosk rồi đăng nhập lại (hoặc tải lại trang) |
| **Kiểm tra** báo *Chỉ dùng trên kiosk Windows* | Máy không phải Windows (máy tính bảng, điện thoại) | Điểm chỉ chỉ có trên kiosk Windows 11 hoặc Windows 10 bản 22H2 (mục 9b) |
| Máy nhân viên: hộp **Chuyển sang chế độ ký** không có dòng **Máy đọc vân tay** (quyết định 132) | Máy chủ chưa đặt `SigningMode__Fingerprint__Enabled=true` (công tắc của kiosk không bật thay được), trang chưa tải lại sau khi bật, hoặc máy không phải máy tính Windows | Mục 5.57 bước 2 hoặc 3; tải lại trang (F5) hoặc đăng nhập lại |
| Máy nhân viên: **Kiểm tra** báo **Sẵn sàng (…)** nhưng màn hình ký không có nút **Điểm chỉ thay chữ ký** | Phiếu (hoặc một phiếu của bộ) do người đại diện ký; phiên ký mở bằng mã QR trên điện thoại của người bệnh; hoặc máy đọc chưa trả lời trong 2 giây lúc mở màn hình ký | Đúng thiết kế: ký tay. Máy đọc chậm: nhân viên đăng nhập lại để thoát chế độ ký, bấm **Kiểm tra** rồi **Bắt đầu ký** lại |
| Máy nhân viên: **Kiểm tra** báo các câu khác (*Trình duyệt chưa được phép…*, *Trang web chưa cho phép…*, *Không kết nối được…*, *Chương trình điểm chỉ khác phiên bản*, *Chưa cắm máy đọc*…) | Như kiosk | Các dòng của kiosk bên dưới; cài lại bằng `cai-dat-diem-chi.ps1 -MayNhanVien` (mục 9c). *Trình duyệt chưa được phép…* trên máy thuộc miền: Group Policy đã xóa giá trị script ghi, xem mục 9c điểm 4 |
| Màn hình ký báo *Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.* | Máy chủ vừa tắt điểm chỉ ở chế độ ký trong lúc phiên ký đang mở | Người bệnh ký tay; bật lại theo mục 5.57 nếu tắt nhầm |
| **Kiểm tra** báo *Trình duyệt chưa được phép kết nối máy đọc (cần chính sách trình duyệt)* | Chính sách `LoopbackNetworkAllowedForUrls` chưa có đúng địa chỉ trang đang mở; trình duyệt chưa đọc lại chính sách; trình duyệt dưới bản 146; hoặc trang mở bằng địa chỉ khác `-DiaChiKiosk` (ví dụ địa chỉ IP, UAT thay Prod) | Mở `chrome://policy` (hoặc `edge://policy`) → *Reload policies*, xem `LoopbackNetworkAllowedForUrls`; mở trang kiosk đúng địa chỉ đã cài, hoặc chạy lại script với `-DiaChiKiosk` đúng; cập nhật trình duyệt |
| **Kiểm tra** báo *Trang web chưa cho phép kết nối máy đọc (CSP trên máy chủ)* | Header CSP của site giao diện chưa có `http://127.0.0.1:18130` trong `connect-src` (máy chủ cập nhật giữ `web.config` cũ) | Sửa một lần theo mục 5.56 bước 1, kiểm tra header thật |
| **Kiểm tra** báo *Không kết nối được chương trình điểm chỉ trên máy này* | Chương trình không chạy (tác vụ chưa chạy, thoát vì cấu hình sai, cổng bị chiếm, máy đọc treo), hoặc chương trình trả `403` vì trang mở bằng địa chỉ khác địa chỉ đã cài (`Origin` khác) | Trên kiosk (PowerShell *Run as administrator*): `Get-ScheduledTaskInfo -TaskPath '\BTH-DOP\' -TaskName 'DiemChi'` xem `LastTaskResult` (dòng dưới); `Get-NetTCPConnection -LocalPort 18130 -State Listen` phải có một dòng; xem nhật ký (dòng *Nhật ký chương trình điểm chỉ*); chạy lại script cài với đúng `-DiaChiKiosk` |
| Chương trình điểm chỉ không chạy, nhật ký *Microsoft-Windows-CodeIntegrity/Operational* (Event Viewer → Applications and Services Logs → Microsoft → Windows → CodeIntegrity → Operational) có sự kiện chặn `KioskFingerprint.Helper.dll` | Smart App Control hoặc chính sách App Control for Business (WDAC) của kiosk chặn file DLL chưa ký số của chương trình điểm chỉ | Báo lập trình viên để chọn cách cho phép an toàn (ví dụ quy tắc cho phép đúng thư mục cài trong chính sách App Control của bệnh viện); không tự tắt Smart App Control hay chính sách App Control. Kiểm tra điều này khi chạy thử đợt 2 |
| **Kiểm tra** báo *Chương trình điểm chỉ khác phiên bản* | Chương trình trên kiosk khác giao kèo với trang (cài từ gói cũ hơn hoặc mới hơn gói trên máy chủ), hoặc trả lời sai dạng | Chạy lại `cai-dat-diem-chi.ps1` của đúng gói đã cài lên máy chủ |
| **Kiểm tra** báo *Máy đọc đang bận (đang lấy dấu), bấm “Kiểm tra” lại sau vài giây* | Đang có lượt lấy dấu (tối đa khoảng 15 giây) | Chờ rồi bấm **Kiểm tra** lại. Báo mãi: khởi động lại kiosk |
| **Kiểm tra** báo *Chưa cắm máy đọc* | Máy đọc chưa cắm, cáp lỏng, cổng USB hỏng, hoặc driver của SecuGen chưa cài | Cắm lại (thử cổng USB khác), xem Device Manager; cài driver của SecuGen |
| **Kiểm tra** báo *Chưa cài thư viện SecuGen* | Không nạp được `sgfplib.dll`: file bị xóa hoặc chuyển chỗ, bản x86 thay vì x64, thiếu thư viện đi kèm của SDK | Cài lại FDx SDK Pro bản x64, chạy lại script với đúng `-ThuMucSecuGen` |
| **Kiểm tra** báo *Máy đọc báo lỗi* | SDK báo lỗi khi mở máy đọc (máy đọc đang dùng driver của Windows Hello, máy đọc hỏng, lỗi sau khi máy ngủ) | Rút cắm máy đọc, khởi động lại kiosk; xem nhật ký; máy đọc nằm ở *Biometric devices* trong Device Manager thì cài lại driver của SecuGen |
| Tác vụ `\BTH-DOP\DiemChi`: `LastTaskResult` là `2` | Cấu hình sai, chương trình không chạy: thiếu, không đọc được hoặc sai `appsettings.json`; `Helper:AllowedOrigin` sai; `SecuGen:LibraryPath` không phải đường dẫn cục bộ đầy đủ tới `sgfplib.dll`; `Reader:Kind=Simulated` (máy đọc giả lập, chỉ chạy trên máy phát triển) | Xem nhật ký: lời nhắn `BTH-DOP DiemChi: cấu hình sai …` nêu đúng mục sai; `BTH-DOP DiemChi: không đọc được appsettings.json …` là thiếu file, `LOCAL SERVICE` không được đọc file hoặc file không phải JSON. Chạy lại script cài, không sửa tay `appsettings.json` |
| Tác vụ `\BTH-DOP\DiemChi`: `LastTaskResult` là `3` | Không mở được `127.0.0.1:18130` (chương trình khác đang nghe cổng, cổng nằm trong dải Windows giữ riêng cho Hyper-V, WSL, Docker), hoặc chương trình tự kiểm tra thấy nghe sai địa chỉ | `Get-NetTCPConnection -LocalPort 18130 -State Listen` xem `OwningProcess`; `netsh int ipv4 show excludedportrange protocol=tcp`; tắt chương trình kia. Cổng nằm trong dải giữ riêng: báo lập trình viên (cổng cố định trong giao kèo) |
| Tác vụ `\BTH-DOP\DiemChi`: `LastTaskResult` là `4` | Máy đọc treo quá 30 giây (canh giờ): chương trình tự thoát, Task Scheduler bật lại trong vòng 1 phút | Một lần thì không cần làm gì. Lặp lại: rút cắm máy đọc, khởi động lại kiosk; gửi nhật ký cho lập trình viên. `LastTaskResult` là `267009` là đang chạy (bình thường), `267011` là chưa chạy lần nào |
| Nhật ký chương trình điểm chỉ | Chương trình ghi Windows Event Log *Application*, nguồn `.NET Runtime`, mã sự kiện 1000; lời nhắn bắt đầu bằng `BTH-DOP DiemChi:`. Chỉ có kết quả (mã lỗi, thời gian, kích thước, chất lượng ảnh), không bao giờ có ảnh | `Get-WinEvent -LogName Application -MaxEvents 200 \| Where-Object { $_.ProviderName -eq '.NET Runtime' -and $_.Message -like '*BTH-DOP DiemChi:*' } \| Select-Object -First 10 TimeCreated, Id, Message \| Format-List`. Chương trình dừng bất thường thì có thêm sự kiện `.NET Runtime` mã 1026. Mỗi lần chạy, chương trình ghi *chương trình điểm chỉ … đã chạy tại http://127.0.0.1:18130 cho trang …, máy đọc …*: so địa chỉ trang với địa chỉ kiosk đang mở. Dòng *đã từ chối … yêu cầu … lần gần nhất: origin = …* là trang mở bằng địa chỉ khác địa chỉ đã cài |
| Script `cai-dat-diem-chi.ps1` in `Lỗi: …` rồi `Chưa thay đổi gì trên kiosk.` (mã thoát 1) | Chưa đạt một điều kiểm tra trước (mục 9b bước 5): tham số, phần `== 1. Kiểm tra kiosk (sai một điều thì dừng, chưa đổi gì)` hoặc phần `== 2. Dừng chương trình điểm chỉ đang chạy, kiểm tra cổng 18130`. Câu sau `Lỗi:` nêu điều chưa đạt và cách sửa; từng câu ở các dòng dưới (đường dẫn ví dụ trong câu báo lấy từ `%ProgramFiles%` của kiosk, thường là `C:\Program Files` như trong các câu trích dưới đây) | Sửa đúng điều script báo rồi chạy lại (chạy lại nhiều lần được). Dừng ở phần `== 2.` thì script đã bật lại tác vụ đang bật trước đó: `Đã bật lại tác vụ \BTH-DOP\DiemChi như trước khi chạy script.` |
| Script in `Lỗi: …` rồi `Script dừng giữa chừng: sửa lỗi trên rồi chạy lại script (chạy lại nhiều lần được).` (mã thoát 1) | Lỗi sau khi script đã bắt đầu đổi kiosk (từ phần `== 3. Chép chương trình vào …`, hoặc khi gỡ): `Lỗi: Chép … sang … lỗi (robocopy mã …): …` (file trong thư mục cài đang bị chương trình khác mở, phần mềm diệt virus chặn, ổ đầy); `Lỗi: Thư mục cài chưa an toàn (…): …` (dòng *Script dừng vì thư mục cài* dưới đây); `Lỗi: Không khóa được quyền của …\appsettings.json: ….`; `Lỗi: Đã đăng ký mà không thấy tác vụ \BTH-DOP\DiemChi: chạy lại script; vẫn vậy thì mở Task Scheduler xem tác vụ, báo lập trình viên.`; lỗi của Task Scheduler (tạo, đăng ký, chạy, xóa tác vụ lỗi thì script dừng ngay, không làm tiếp các bước sau; khi gỡ, không xóa được tác vụ thì chưa xóa thư mục cài) hay registry. Cũng báo như vậy khi ở phần `== 2.` script không bật lại được tác vụ: `Cảnh báo: Không bật lại được tác vụ \BTH-DOP\DiemChi (…): sửa lỗi bên dưới rồi chạy lại script.` | Sửa theo câu lỗi rồi chạy lại script: script làm lại từ đầu, chạy xong thì như cài lần đầu. Trong lúc đó chương trình điểm chỉ có thể không chạy (kiosk chỉ ký tay). robocopy lỗi mãi: khởi động lại kiosk rồi chạy lại |
| Script dừng vì tham số: `Lỗi: Thiếu -DiaChiKiosk: địa chỉ trang kiosk mà trình duyệt mở (UAT hoặc Prod), ví dụ -DiaChiKiosk 'https://phieudongthuan.benhvien.example'.`; `Lỗi: -DiaChiKiosk phải dùng https (địa chỉ trang kiosk của bệnh viện), ví dụ https://phieudongthuan.benhvien.example.`; `Lỗi: -DiaChiKiosk không hợp lệ: chỉ ghi https://tên-máy-chủ hoặc https://tên-máy-chủ:cổng, đúng địa chỉ trang kiosk mà trình duyệt mở (ví dụ https://phieudongthuan.benhvien.example), không có đường dẫn (/kiosk), dấu ?, dấu #, tên đăng nhập hay ký tự đại diện (*).`; `Lỗi: Thiếu -ThuMucSecuGen: thư mục chứa sgfplib.dll bản x64 của FDx SDK Pro trên kiosk, ví dụ -ThuMucSecuGen 'C:\Program Files\SecuGen\SDK'.` | Cài mà thiếu `-DiaChiKiosk` hay `-ThuMucSecuGen`; `-DiaChiKiosk` không phải `https://tên-máy-chủ` hay `https://tên-máy-chủ:cổng`. Script cũng báo *không hợp lệ* khi tên máy chủ có khoảng trắng, ký tự lạ, dấu chấm cuối, là địa chỉ IP viết tắt (ví dụ `https://10.1`) hay địa chỉ IPv4 viết dạng IPv6 (`[::ffff:…]`): trình duyệt và chương trình điểm chỉ có thể hiểu các địa chỉ đó khác nhau | Ghi đúng địa chỉ trang kiosk mà trình duyệt mở, trong dấu nháy đơn (mục 9b bước 5) |
| Script dừng vì máy: `Lỗi: Máy này chạy Windows bản máy chủ: chương trình điểm chỉ chỉ cài trên kiosk Windows 11 hoặc Windows 10 bản 22H2, x64.`; `Lỗi: Máy này chạy Windows bản dựng …: chương trình điểm chỉ chỉ cài trên kiosk Windows 11 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 (bản dựng 19045), x64.`; `Lỗi: Windows của máy này không phải bản x64 (…): chương trình điểm chỉ và thư viện SecuGen dùng bản x64.`; `Lỗi: Đang chạy Windows PowerShell (x86): mở "Windows PowerShell" bản 64-bit (không phải bản x86) bằng "Run as administrator" rồi chạy lại.`; `Lỗi: Mở Windows PowerShell bằng "Run as administrator" rồi chạy lại.` | Máy là Windows Server, Windows 10 cũ hơn bản 22H2 hoặc Windows không phải x64 (câu về bản Windows và câu về x64, x86 có thể in cùng một dòng); mở nhầm *Windows PowerShell (x86)*; PowerShell không chạy bằng quyền quản trị | Cài trên kiosk Windows 11 x64 hoặc Windows 10 bản 22H2 x64 (mục 9b bước 1); Windows 10 cũ hơn thì cập nhật lên bản 22H2 hoặc nâng lên Windows 11; mở *Windows PowerShell* (không phải bản x86) bằng *Run as administrator* |
| Script dừng vì .NET: `Lỗi: Không thấy …: Cài .NET Runtime 10 và ASP.NET Core Runtime 10 bản Windows x64 vào thư mục mặc định C:\Program Files\dotnet (không cần Hosting Bundle) rồi chạy lại.` hoặc `Lỗi: "… --list-runtimes" không có Microsoft.NETCore.App 10.* và Microsoft.AspNetCore.App 10.* (mã thoát …): Cài .NET Runtime 10 …` (thiếu một bản thì chỉ ghi bản đó) | Chưa cài .NET Runtime 10 hoặc ASP.NET Core Runtime 10 bản Windows x64, hoặc cài vào thư mục khác `%ProgramFiles%\dotnet` (thường là `C:\Program Files\dotnet`) | Làm như câu báo (mục 9b bước 2); kiểm tra bằng `& "$env:ProgramFiles\dotnet\dotnet.exe" --list-runtimes` |
| Script dừng vì thư viện SecuGen: `Lỗi: -ThuMucSecuGen là thư mục chứa sgfplib.dll, không phải chính file: ghi -ThuMucSecuGen '…'.`; `Lỗi: Không thấy thư mục …. -ThuMucSecuGen là thư mục chứa sgfplib.dll bản x64 của FDx SDK Pro, ví dụ C:\Program Files\SecuGen\SDK.`; `Lỗi: Không có sgfplib.dll trong …: cài FDx SDK Pro bản x64, ghi -ThuMucSecuGen là thư mục chứa sgfplib.dll bản x64.`; `Lỗi: Thư viện SecuGen phải ở ổ đĩa của kiosk (dạng C:\...\sgfplib.dll), không dùng thư mục mạng (\\...) hay đường dẫn thiết bị: …`; `Lỗi: Thư viện SecuGen phải ở ổ đĩa trong của kiosk, không dùng ổ mạng hay ổ rời (… là …): …` | `-ThuMucSecuGen` ghi tên file thay cho thư mục, ghi sai thư mục, SDK chưa cài, hoặc SDK ở thư mục mạng, ổ mạng, ổ rời (tài khoản `LOCAL SERVICE` không thấy ổ mạng đã gắn; ổ rời thì thay được thư viện) | Cài FDx SDK Pro bản x64 trên ổ đĩa trong của kiosk (mục 9b bước 3); ghi `-ThuMucSecuGen` là thư mục chứa `sgfplib.dll` bản x64 |
| Script dừng vì quyền của SDK: `Lỗi: Thư viện SecuGen chưa an toàn (chương trình điểm chỉ chạy bằng LOCAL SERVICE nạp sgfplib.dll và các DLL cùng thư mục: chỉ quản trị được sửa các file đó và mọi thư mục chứa chúng): …; …. Chép (không di chuyển: file di chuyển giữ chủ sở hữu, quyền cũ) các file của SDK vào một thư mục thuộc C:\Program Files mà chỉ quản trị sửa được (ví dụ C:\Program Files\SecuGen\SDK) bằng Windows PowerShell mở bằng "Run as administrator", rồi chạy lại với -ThuMucSecuGen là thư mục đó.` | `sgfplib.dll`, một DLL khác trong cùng thư mục, thư mục đó hay một thư mục chứa nó (tới `C:\`) không phải *chỉ quản trị sửa được* (mục 9b bước 5). Tài khoản khác thay được một DLL (hay đổi tên một thư mục trên đường dẫn rồi tạo thư mục giả) thì chương trình điểm chỉ nạp mã lạ, đọc được mọi dấu vân tay. Câu báo ghi mọi vấn đề, cách nhau bằng `; `: `<đường dẫn>: <tài khoản> có quyền <tên các quyền> (0x…)` (tài khoản không đổi được tên thì ghi SID), `<đường dẫn>: chủ sở hữu là …`, `<đường dẫn>: là liên kết (symbolic link, junction hoặc mount point)`, `<đường dẫn>: không ở ổ đĩa trong của kiosk (…)`, `<đường dẫn>: không đọc được quyền (…)`, `<đường dẫn>: không liệt kê được các file trong thư mục (…)`. Thường gặp: SDK trong thư mục tạo ngay dưới `C:\` (ví dụ `C:\SecuGen`, nhận *Authenticated Users: Modify* của `C:\`) hay trong thư mục của người dùng; SDK được di chuyển (không chép) vào `%ProgramFiles%`; file, thư mục thuộc về một tài khoản (dòng *chủ sở hữu là <máy>\<tài khoản>* dưới đây) | Làm như câu báo: chép các file của SDK vào một thư mục trong `%ProgramFiles%` (thường là `C:\Program Files`; mục 9b bước 3) rồi chạy lại với `-ThuMucSecuGen` là thư mục đó. Có vấn đề ghi cho chính `%ProgramFiles%` hay gốc ổ đĩa (vấn đề bắt đầu bằng `C:\Program Files:` hay `C:\:`): quyền mặc định của Windows trên máy đã bị đổi, báo CNTT kiểm tra máy trước khi cài |
| Script dừng vì thư mục gói: `Lỗi: Thư mục gói chưa an toàn (chương trình điểm chỉ chép từ thư mục KioskFingerprintHelper\ của gói sẽ chạy bằng LOCAL SERVICE: chỉ quản trị được sửa các file đó và mọi thư mục chứa chúng): …; …. Giải nén gói vào một thư mục chỉ quản trị sửa được, ví dụ C:\Program Files\BTH-DOP\Goi\<mã gói>, bằng Expand-Archive trong Windows PowerShell mở bằng "Run as administrator", rồi chạy script trong thư mục đó.` | Gói giải nén vào thư mục mà tài khoản khác sửa được: thường là thư mục tạo ngay dưới `C:\` như `C:\Setup` (mọi file, thư mục trong đó nhận *Authenticated Users: Modify* của `C:\`), thư mục của người dùng, ổ USB, thư mục mạng. Từng vấn đề ghi như dòng *quyền của SDK* ở trên. Chưa đổi gì trên kiosk | Giải nén lại gói theo mục 9b bước 4 (so mã SHA256, `Expand-Archive` vào `%ProgramFiles%\BTH-DOP\Goi\<mã gói>`, thường là `C:\Program Files\BTH-DOP\Goi\<mã gói>`) rồi chạy script trong thư mục đó; xóa thư mục giải nén cũ |
| Script dừng vì thư mục cài: `Lỗi: Thư mục cài chưa an toàn (chương trình điểm chỉ chạy bằng LOCAL SERVICE từ thư mục này: chỉ quản trị được sửa các file trong đó và mọi thư mục chứa nó): …; …. Chương trình điểm chỉ chưa chạy (tác vụ chưa đăng ký hoặc đang tắt). Chạy script với -GoCaiDat (xóa thư mục cài) rồi cài lại; vẫn báo ở C:\Program Files\BTH-DOP thì xem docs/trien-khai.md, mục 11.` rồi `Script dừng giữa chừng: …` | Sau khi chép, `%ProgramFiles%\BTH-DOP\DiemChi` (file, thư mục con, chính thư mục đó), `%ProgramFiles%\BTH-DOP` hay thư mục trên nữa không phải *chỉ quản trị sửa được*: thư mục có từ trước mà quyền đã bị đổi (robocopy không đổi quyền của thư mục đã có), hoặc `%ProgramFiles%\BTH-DOP` do tài khoản khác tạo. Script dừng trước khi ghi cấu hình, đăng ký tác vụ: tác vụ cũ (nếu có) vẫn tắt, kiosk chỉ ký tay | Chạy script với `-GoCaiDat` (xóa `%ProgramFiles%\BTH-DOP\DiemChi`) rồi cài lại. Vẫn báo ở `%ProgramFiles%\BTH-DOP` (thường là `C:\Program Files\BTH-DOP`; chủ sở hữu, quyền của chính thư mục đó): gỡ bằng `-GoCaiDat`, xóa cả `%ProgramFiles%\BTH-DOP` (kể cả `Goi\`) bằng Windows PowerShell mở bằng *Run as administrator*, rồi giải nén lại gói (mục 9b bước 4) và cài lại. Có vấn đề ghi cho chính `%ProgramFiles%` hay gốc ổ đĩa (vấn đề bắt đầu bằng `C:\Program Files:` hay `C:\:`): báo CNTT kiểm tra máy như dòng *quyền của SDK* |
| Câu báo quyền (dòng *quyền của SDK*, *thư mục gói*, *thư mục cài* ở trên) có `<đường dẫn>: chủ sở hữu là <máy>\<tài khoản>` (tên máy và một tài khoản Windows, ví dụ tài khoản `Administrator` có sẵn), có thể kèm dòng `Chủ sở hữu <máy>\<tài khoản> là chính tài khoản đang chạy script: …` | File, thư mục đó thuộc về chính tài khoản đã tạo ra nó, không thuộc nhóm Administrators: chép SDK, giải nén gói hay chạy script bằng tài khoản *Administrator* có sẵn của Windows (chưa bật *Admin Approval Mode*), khi UAC tắt, hoặc chép, giải nén mà không mở bằng *Run as administrator*. Chủ sở hữu đổi được quyền của file, thư mục bất cứ lúc nào, kể cả khi không mở bằng quyền quản trị, nên script không nhận | Đăng nhập bằng một tài khoản quản trị khi UAC bật (mục 9b, *Tài khoản cài*), làm lại việc chép SDK hay giải nén gói (mục 9b bước 3, 4; thư mục cài: chạy `-GoCaiDat` rồi cài lại) bằng Windows PowerShell mở bằng *Run as administrator*, rồi chạy lại script. Chỉ để kiểm chứng trên kiosk chạy thử: trong Windows PowerShell mở bằng *Run as administrator*, cho nhóm Administrators làm chủ sở hữu và đặt lại quyền kế thừa của thư mục câu báo ghi (thư mục trong `%ProgramFiles%`): `icacls "<thư mục>" /setowner *S-1-5-32-544 /T /C` rồi `icacls "<thư mục>" /reset /T /C`, rồi chạy lại script |
| Script dừng vì gói: `Lỗi: Gói thiếu KioskFingerprintHelper\… (thư mục gói: …). Chép cả thư mục KioskFingerprintHelper\ của gói cạnh script, hoặc ghi đúng -ThuMucGoi.`; `Lỗi: appsettings.json trong gói không phải JSON hợp lệ: gói hỏng, tải lại gói.`; `Lỗi: appsettings.json của gói có mục … mà script không biết: dùng cai-dat-diem-chi.ps1 và thư mục KioskFingerprintHelper\ của cùng một gói.` (hoặc `… có khóa …:… mà script không biết: …`); `Lỗi: Mục … trong appsettings.json của gói không đúng dạng: gói hỏng, tải lại gói.`; `Lỗi: SecuGen:… trong appsettings.json của gói phải là số nguyên từ … đến …: gói hỏng, tải lại gói.` | Không giải nén cả gói (chỉ có script, không có thư mục `KioskFingerprintHelper\` cạnh nó); script và thư mục chương trình lấy từ hai gói khác nhau; file của gói bị sửa hoặc hỏng khi tải | Giải nén lại cả gói theo mục 9b bước 4 (so mã SHA256 trước), chạy script trong thư mục đã giải nén; tải lại gói nếu mã không trùng. Không sửa `appsettings.json` của gói |
| Script dừng vì trình duyệt: `Lỗi: Kiosk chưa có Chrome hay Edge: cài Chrome hoặc Edge (từ bản 146) rồi chạy lại.` hoặc `Lỗi: Chrome, Edge trên kiosk đều dưới bản 146 (…): cập nhật trình duyệt rồi chạy lại.` | Script tìm Chrome, Edge cài cho cả máy (và Chrome cài riêng cho từng tài khoản), in tên, bản, đường dẫn từng trình duyệt thấy được; không có trình duyệt nào từ bản 146 | Cài hoặc cập nhật Chrome, Edge (từ bản 146) rồi chạy lại |
| Script dừng ở phần `== 2. Dừng chương trình điểm chỉ đang chạy, kiểm tra cổng 18130`: `Lỗi: Cổng 18130 đang có chương trình khác nghe: … (PID … …). Tắt chương trình đó (Get-NetTCPConnection -LocalPort 18130 -State Listen) rồi chạy lại.`; `Lỗi: Cổng 18130 nằm trong dải cổng Windows giữ riêng …-… (thường do Hyper-V, WSL hoặc Docker): chương trình điểm chỉ không mở được cổng. Báo lập trình viên (cổng cố định trong giao kèo).`; `Lỗi: Không đọc được dải cổng Windows giữ riêng (netsh int ipv4 show excludedportrange protocol=tcp, mã …).`; `Lỗi: Tác vụ \BTH-DOP\DiemChi không dừng sau 30 giây: khởi động lại kiosk rồi chạy lại script.`; `Lỗi: Chương trình điểm chỉ không dừng sau 30 giây (dotnet.exe, PID …): khởi động lại kiosk rồi chạy lại script.` | Chương trình khác đang dùng cổng 18130 (script đã dừng chương trình điểm chỉ của mình trước khi kiểm tra); Hyper-V, WSL hay Docker giữ riêng dải cổng có 18130; tác vụ hay chương trình điểm chỉ treo | Làm như câu báo. Xem chương trình đang nghe: `Get-NetTCPConnection -LocalPort 18130 -State Listen` (cột `OwningProcess`), `Get-Process -Id <PID>`. Dải cổng giữ riêng: báo lập trình viên. Tác vụ đang bật trước khi chạy script đã được bật lại như cũ |
| Script cài in `Cảnh báo: …` nhưng vẫn cài | `Cảnh báo: Chrome bản … (…) dưới bản 146: trình duyệt này không gọi được chương trình điểm chỉ; cập nhật, hoặc chỉ mở trang kiosk bằng trình duyệt từ bản 146.` (hoặc `Edge bản …`); `Cảnh báo: Không thấy máy đọc SecuGen đang cắm (thiết bị USB VID_1162): cắm máy đọc vào cổng USB của kiosk, cài driver của SecuGen. Script vẫn cài; cắm xong thì kiểm tra lại trên kiosk.`; `Cảnh báo: Máy đọc đang dùng driver vân tay của Windows (nhóm Biometric devices trong Device Manager), không phải driver của SecuGen: cài lại driver của SecuGen cho máy đọc.`; `Cảnh báo: Chữ ký số (Authenticode) của … không hợp lệ (…): cài lại FDx SDK Pro từ bản SecuGen cấp; vẫn vậy thì báo lập trình viên.`; `Cảnh báo: Không kiểm tra được máy đọc trong danh sách thiết bị (…).`; `Cảnh báo: Không kiểm tra được chữ ký số của … (…).`; `Cảnh báo: Tác vụ \BTH-DOP\DiemChi không có đủ hai lịch lặp lại mỗi phút không hạn: chương trình dừng thì có thể không tự chạy lại. Mở Task Scheduler xem tác vụ, báo lập trình viên.`; `Cảnh báo: LoopbackNetworkAllowedForUrls của … có giá trị … đứng sau chỗ trống số …: trình duyệt chỉ đọc liền từ 1 nên bỏ qua các giá trị này. Đổi tên cho liền số (regedit) nếu còn dùng.` | Làm như câu cảnh báo. Máy đọc chưa cắm lúc cài thì cắm xong kiểm tra trên kiosk (mục 9b bước 7), không cần chạy lại script |
| Sau khi cài, dòng `Kiểm tra chương trình điểm chỉ: …` không phải `Sẵn sàng (…).` | Script hỏi chương trình (kèm địa chỉ trang kiosk) trong khoảng 15 giây sau khi chạy tác vụ. `Chưa cắm máy đọc: …`, `Chưa cài thư viện SecuGen: …`, `Máy đọc báo lỗi: …`, `Máy đọc đang bận (đang lấy dấu): …`: như các dòng **Kiểm tra** báo cùng tên ở trên. `Chương trình điểm chỉ từ chối yêu cầu (HTTP 403): địa chỉ trang trong appsettings.json đã cài khác -DiaChiKiosk, hoặc một chương trình khác đang nghe cổng 18130. Chạy lại script.` `Chương trình điểm chỉ khác phiên bản (giao kèo …, trang kiosk cần 1): …`, `Chương trình điểm chỉ trả lời sai dạng: …`, `Chương trình điểm chỉ trả lời lạ (HTTP …): …`, `Chưa sẵn sàng (problem = …): …`. Chương trình không chạy: `Kiểm tra chương trình điểm chỉ: không kết nối được tại http://127.0.0.1:18130 sau 15 giây.` kèm `Tác vụ \BTH-DOP\DiemChi: LastTaskResult mã …: ….` và `Xem nhật ký: Event Viewer → Windows Logs → Application, nguồn .NET Runtime, mã sự kiện 1000, lời nhắn bắt đầu bằng "BTH-DOP DiemChi:" (docs/trien-khai.md, mục 11).` | Làm như câu báo. `LastTaskResult` `2`, `3`, `4`: các dòng *Tác vụ `\BTH-DOP\DiemChi`* ở trên; nhật ký: dòng *Nhật ký chương trình điểm chỉ*. Mã thoát của script vẫn là 0: sửa xong thì chạy lại script hoặc bấm **Kiểm tra** trên kiosk |
| Script cài báo `CSP của …/kiosk chưa có http://127.0.0.1:18130 trong connect-src: web.config của site ConsentWeb trên máy chủ cần sửa một lần theo docs/trien-khai.md, mục 5.56 (chưa sửa thì kiosk không có nút điểm chỉ, người bệnh ký tay như cũ).` | Site giao diện chưa sửa CSP. `Cảnh báo: …/kiosk không gửi header Content-Security-Policy: kiểm tra web.config của site ConsentWeb trên máy chủ (docs/trien-khai.md, mục 5.56).` là site không gửi header CSP; `Cảnh báo: Không mở được …/kiosk từ kiosk (…): chưa kiểm tra được CSP. Kiểm tra lại theo docs/trien-khai.md, mục 5.56.` là kiosk không mở được trang (mạng, chứng chỉ, địa chỉ sai) | Sửa theo mục 5.56 bước 1, kiểm tra header thật. Chương trình trên kiosk vẫn được cài; sửa xong chỉ cần tải lại trang kiosk |
