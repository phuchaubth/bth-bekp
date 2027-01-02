# Tài liệu API — BTH-DOP

> Phiên bản API: `v1`. Tài liệu được cập nhật theo từng sprint (hiện tại: Sprint 6 — thêm cấu hình hệ thống; Sprint 5: xuất Excel/CSV, báo cáo, tổng quan; Sprint 4: ký tay trên máy tính bảng, PDF đã ký, thu hồi).
> Ở môi trường Development, đặc tả OpenAPI tự sinh có tại `GET /openapi/v1.json`.
>
> Mọi ví dụ dưới đây dùng **dữ liệu giả lập**.

## 1. Quy ước chung

| Chủ đề | Quy ước |
|---|---|
| Địa chỉ gốc | Cùng domain với giao diện web (qua reverse proxy): `/api/v1/...` |
| Định dạng | JSON (UTF-8), tên trường camelCase, thời gian ISO 8601 UTC (ví dụ `2026-11-11T08:30:00+00:00`), ngày dạng `yyyy-MM-dd`, giá trị liệt kê (enum) dạng chuỗi (ví dụ `"Female"`) |
| Xác thực | Header `Authorization: Bearer <accessToken>`. **Mọi endpoint đều yêu cầu đăng nhập**, trừ các endpoint ghi rõ "Không cần đăng nhập" |
| Phân quyền | Mỗi endpoint ghi rõ quyền cần có (cột "Quyền"). Thiếu quyền → `403` |
| Lỗi | ProblemDetails (RFC 9457), `Content-Type: application/problem+json`, có `title` tiếng Việt, `code` (mã ổn định để client xử lý), `traceId` (mã truy vết) |
| Lỗi theo trường | HTTP 400 kèm `errors`: `{ "tênTrường": ["thông báo", …] }` |
| Phân trang | Tham số `page` (≥ 1), `pageSize` (1–100) → `{ items, page, pageSize, totalCount, totalPages }` |
| Mã truy vết | Gửi header `X-Correlation-Id` (chữ, số, `-`, `_`, ≤ 64 ký tự) để gắn với log; phản hồi luôn trả lại header này |

### 1.1. Mã trạng thái HTTP

| Mã | Ý nghĩa |
|---|---|
| 200 / 201 / 204 | Thành công (201 khi tạo mới, kèm header `Location`; 204 khi không có nội dung) |
| 400 | Dữ liệu không hợp lệ (`code: "validation"`) |
| 401 | Chưa đăng nhập, token hết hạn/không hợp lệ, hoặc đăng nhập thất bại |
| 403 | Không có quyền; thiếu header `X-Requested-With` ở endpoint dùng cookie; hoặc ở ngoài mạng bệnh viện khi đang giới hạn truy cập theo mạng (`code: "auth.outside_network"`, quyết định 80); hoặc tài khoản đơn vị gửi mẫu gọi endpoint ngoài phân hệ gửi mẫu (`code: "samples.unit_scope"`, quyết định 118, mục 6w) |
| 404 | Không tìm thấy |
| 409 | Trùng dữ liệu (ví dụ trùng mã khoa, trùng tên đăng nhập) hoặc xung đột cập nhật đồng thời |
| 422 | Vi phạm quy tắc nghiệp vụ (ví dụ xóa khoa đang có người dùng) |
| 429 | Gọi quá nhiều lần trong thời gian ngắn (`code: "rate_limited"`, có header `Retry-After`) |
| 500 | Lỗi hệ thống (không trả chi tiết nội bộ; dùng `traceId` để tra log) |
| 503 | Hệ thống đang bảo trì (`code: "system.maintenance"`, kèm `reason`, `expectedEndAtUtc`, header `Retry-After`; mục 8a). IIS cũng trả `503` (không có nội dung JSON) khi API đang dừng, ví dụ đang cài gói |

Ví dụ lỗi kiểm tra dữ liệu:

```json
{
  "title": "Dữ liệu không hợp lệ.",
  "status": 400,
  "errors": { "code": ["Mã khoa chỉ gồm chữ không dấu, số, dấu gạch ngang hoặc gạch dưới."] },
  "code": "validation",
  "traceId": "1da2816a5ab5f42f77f3c6fbfa2e6466"
}
```

---

## 2. Xác thực (`/api/v1/auth`)

**Cơ chế phiên đăng nhập**

- **Access token**: JWT, hạn 15 phút, trả trong body. Client **chỉ giữ trong bộ nhớ** (không lưu localStorage).
- **Refresh token**: chuỗi ngẫu nhiên, chỉ nằm trong cookie `consent_rt`: `HttpOnly`, `Secure` (bắt buộc HTTPS ngoài Development), `SameSite=Strict`, `Path=/api/v1/auth`, hạn 12 giờ. Máy chủ chỉ lưu giá trị băm SHA-256.
- Mỗi lần làm mới, refresh token cũ bị thu hồi và cookie nhận token mới (**xoay vòng**). Dùng lại token đã bị thay thế (ngoài 30 giây ân hạn cho trường hợp hai tab cùng làm mới) bị coi là token bị lộ: **toàn bộ phiên của thiết bị đó bị thu hồi** và ghi nhật ký `Auth.RefreshTokenReuseDetected`.
- Endpoint dùng cookie (`refresh`, `logout`) bắt buộc header `X-Requested-With` (chống CSRF).
- Đăng nhập sai **5 lần liên tiếp** → tài khoản tạm khóa **15 phút**.
- **Kiểm tra ngầm khi sai nhiều lần (quyết định 175):** trong 15 phút, sai từ **3 lần** với một tên đăng nhập (kể cả tên không tồn tại) hoặc **10 lần** từ một địa chỉ máy thì `login` trả `401 auth.challenge_required` kèm `challenge: { salt, hash, signature, maxNumber }`, chưa kiểm tra mật khẩu, không tính là lần sai. Client tìm số nguyên `number` từ 0 đến `maxNumber` sao cho SHA-256(`salt` + `number`) dạng hex chữ thường bằng `hash`, rồi gửi lại `login` thêm `proof: { salt, hash, signature, number }`. Mỗi bài dùng một lần, hạn 5 phút. Số lần sai giữ trong bộ nhớ của API (khởi động lại là xóa).
- Tài khoản mới hoặc vừa được đặt lại mật khẩu (`mustChangePassword: true`) nhận access token **không có quyền nào** cho tới khi đổi mật khẩu.
- **Đang bảo trì** (quyết định 53, mục 8a): `login` đúng mật khẩu và `refresh` của tài khoản không có quyền `system.maintenance` trả `503 system.maintenance`; `refresh` bị từ chối vì bảo trì **không** thu hồi, không xoay vòng refresh token và không xóa cookie (tắt bảo trì là làm mới phiên được). Sai mật khẩu vẫn trả `401` như thường.
- **Giới hạn truy cập theo mạng** (quyết định 80, mục 6f): khi quản trị bật, địa chỉ máy gửi yêu cầu (sau `X-Forwarded-For` của reverse proxy tin cậy) ngoài các dải mạng của bệnh viện và tài khoản không có quyền `access.remote` thì:
  - `login` trả `403 auth.outside_network` với **một câu cho mọi trường hợp** (tài khoản không tồn tại, đã xóa, không được dùng từ ngoài, sai mật khẩu): người dò từ Internet không biết tài khoản nào có thật; tài khoản không được dùng từ ngoài không bị kiểm tra mật khẩu, không bị tính lần sai. Tài khoản có `access.remote` sai mật khẩu từ ngoài cũng nhận câu này nhưng vẫn bị tính lần sai, khóa như thường (`auth.locked_out`). Quyền tính như trong access token: tài khoản còn phải đổi mật khẩu chưa có quyền nào, nên lần đăng nhập đầu phải ở trong bệnh viện;
  - `refresh` trả `403 auth.outside_network`, **không** thu hồi phiên (vào lại mạng bệnh viện là làm mới được);
  - mọi endpoint cần đăng nhập (access token hợp lệ) trả `403 auth.outside_network`. Endpoint không cần đăng nhập (`login`, `refresh`, `logout`, trạng thái bảo trì, nhãn môi trường, ảnh nhận diện, mở mã QR ký) và token phiên ký của người bệnh không bị chặn.

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| POST | `/api/v1/auth/login` | Không cần đăng nhập · giới hạn 10 lần/phút/IP | Đăng nhập; đặt cookie refresh token |
| POST | `/api/v1/auth/refresh` | Không cần đăng nhập (dùng cookie) · cần `X-Requested-With` · 30 lần/phút/IP | Làm mới access token, xoay vòng refresh token |
| POST | `/api/v1/auth/logout` | Không cần đăng nhập (dùng cookie) · cần `X-Requested-With` | Thu hồi refresh token hiện tại, xóa cookie → `204` |
| GET | `/api/v1/auth/me` | Đã đăng nhập | Thông tin người dùng hiện tại, vai trò, quyền |
| POST | `/api/v1/auth/change-password` | Đã đăng nhập · 10 lần/phút/IP | Đổi mật khẩu; thu hồi các phiên khác; trả phiên mới |
| GET | `/api/v1/account/signature-specimen` | Đã đăng nhập | Ảnh PNG chữ ký mẫu **của chính mình**, mực xanh như khi in lên phiếu (`Cache-Control: no-store`); chưa có → `404` |
| PUT | `/api/v1/account/signature-specimen` | Đã đăng nhập | `{ image }` PNG Base64 vẽ trong khung ký; kiểm tra và chuẩn hóa như chữ ký trên phiếu (thiếu/sai → `400` trường `image`, khung trống → `422 consent_forms.signature_blank`); lưu mã hóa (cột `Users.SignatureSpecimenEncrypted`) → `{ updatedAtUtc }`. `auth/me` có `hasSignatureSpecimen`. Khi xác nhận phiếu (`confirm-step`, `complete`) gửi `{ "useSpecimen": true }` thay cho `image` để ký bằng chữ ký mẫu; chưa có chữ ký mẫu → `400` trường `image`. Nhật ký ghi nguồn chữ ký (`signature`: `specimen`/`drawn`) |
| DELETE | `/api/v1/account/signature-specimen` | Đã đăng nhập | Xóa chữ ký mẫu → `204` |
| GET | `/api/v1/avatars` | Nhân viên | Hình đại diện vẽ sẵn (quyết định 157): `{ "<mã tài khoản>": "<mã hình>" }`, chỉ gồm người đã chọn. Kiosk, màn hình, đơn vị gửi mẫu → `403` |
| PUT | `/api/v1/avatars/mine` | Nhân viên | `{ avatar }` mã hình dạng `yte-01`, `nam-01`, `giap-01`, hoặc `null` để bỏ → `204`; sai dạng → `400` trường `avatar`. Không nhận ảnh |

`POST /api/v1/auth/login`

```json
// Yêu cầu
{ "userName": "bacsi.demo", "password": "********" }

// 200 OK (kèm Set-Cookie: consent_rt=...; HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth)
{
  "accessToken": "eyJhbGciOi...",
  "accessTokenExpiresAtUtc": "2026-11-11T08:45:00+00:00",
  "user": {
    "id": "01a1ca94-9e64-7f54-9476-5c522f3a926a",
    "userName": "bacsi.demo",
    "fullName": "Bác sĩ Demo",
    "title": "Bác sĩ",
    "departmentId": "01a1ca94-9e60-7c35-8f0b-0b8f2f0f4a11",
    "departmentName": "Khoa Nội tổng hợp",
    "departments": [
      { "id": "01a1ca94-9e60-7c35-8f0b-0b8f2f0f4a11", "name": "Khoa Nội tổng hợp" },
      { "id": "…", "name": "Khoa Khám bệnh" }
    ],
    "roles": [{ "id": "…", "code": "DOCTOR", "name": "Bác sĩ" }],
    "permissions": ["consents.create", "consents.read", "consents.sign", "patients.manage", "patients.read", "templates.read"],
    "mustChangePassword": false
  }
}
```

`departmentId`, `departmentName` là **khoa chính** (khoa mặc định khi lập phiếu, lập báo cáo điều dưỡng); `departments` là **mọi khoa** của tài khoản, khoa chính đứng đầu (quyết định 41): người dùng thấy dữ liệu của các khoa này. Access token mang khoa chính ở claim `dept` và mỗi khoa khác một claim `dept_other`.

`POST /api/v1/auth/change-password`: `{ "currentPassword": "…", "newPassword": "…" }` → `200` với cùng cấu trúc như đăng nhập.

**Mã lỗi xác thực** (`code` trong ProblemDetails, HTTP 401 trừ khi ghi khác):

| `code` | Khi nào |
|---|---|
| `auth.invalid_credentials` | Sai tên đăng nhập hoặc mật khẩu (cùng một thông báo cho cả hai trường hợp) |
| `auth.locked_out` | Tài khoản đang tạm khóa do đăng nhập sai nhiều lần (thông báo kèm số phút còn lại) |
| `auth.challenge_required` | Sai nhiều lần: phải kèm lời giải bài tính trong `challenge` (quyết định 175) |
| `auth.inactive` | Tài khoản đã ngưng sử dụng (chỉ báo khi mật khẩu đúng). Tài khoản đã xóa báo `auth.invalid_credentials` |
| `auth.refresh_invalid` | Refresh token không có, hết hạn, đã thu hồi hoặc bị phát hiện dùng lại |
| `auth.refresh_superseded` | Refresh token vừa được thay ở yêu cầu khác (ví dụ tab khác); client có thể thử lại sau giây lát |
| `auth.session_invalid` | Tài khoản không còn hợp lệ cho phiên hiện tại |
| `validation` (400) | Ví dụ mật khẩu hiện tại không đúng (`errors.currentPassword`), mật khẩu mới chưa đủ mạnh (`errors.newPassword`) |
| `request.missing_requested_with` (403) | Thiếu header `X-Requested-With` khi gọi `refresh`/`logout` |
| `auth.outside_network` (403) | Ở ngoài mạng bệnh viện khi đang giới hạn truy cập theo mạng, tài khoản không có quyền `access.remote` (quyết định 80). Giao diện đóng phiên, về trang đăng nhập và hiện câu trong `title` |

**Chính sách mật khẩu**: 10–128 ký tự, có chữ hoa, chữ thường, chữ số, ký tự đặc biệt, không chứa tên đăng nhập.

---

## 3. Khoa/phòng (`/api/v1/departments`)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/departments?includeInactive=false` | Đã đăng nhập | Danh sách khoa (mặc định chỉ khoa đang sử dụng) |
| GET | `/api/v1/departments/{id}` | Đã đăng nhập | Chi tiết |
| POST | `/api/v1/departments` | `departments.manage` | Thêm; `201` + `Location` |
| PUT | `/api/v1/departments/{id}` | `departments.manage` | Sửa (gồm ngừng/tiếp tục sử dụng) |
| DELETE | `/api/v1/departments/{id}` | `departments.manage` | Xóa khoa chưa có người dùng → `204`; khoa đang dùng → `422 departments.in_use` |
| POST | `/api/v1/departments/sync-his` | `departments.manage` | **Lấy danh mục khoa/phòng từ HIS** (quyết định 42) qua API thông tin người bệnh → `200 { total, added, updated, unchanged, deactivated: [tên khoa], skipped: [mã] }`. `422`: `departments.his_disabled` (chưa cấu hình `PatientSource:Provider = Api`), `departments.his_not_configured` (API chưa đặt `PatientInfo:DepartmentQuery`), `departments.his_unavailable` (không gọi được API hoặc CSDL bệnh viện lỗi), `departments.his_empty` (không có dòng hợp lệ); khi đó danh mục giữ nguyên |

Dữ liệu gửi: `{ "code": "KKB", "name": "Khoa Khám bệnh", "isActive": true }`. Mã khoa được chuẩn hóa chữ hoa, duy nhất (`409 departments.code_exists`).

**Danh mục lấy từ HIS** (quyết định 42): khi đã cấu hình API thông tin người bệnh (`/api/v1/features` trả `departmentsFromHis: true`), thêm, sửa, xóa trả `422 departments.managed_by_his`; danh mục chỉ đổi qua `sync-his`. Cách ghép: mã khoa HIS (chuẩn hóa chữ hoa) trùng mã khoa → cập nhật tên, dùng lại nếu đang ngừng; khoa có mã không có trên HIS mà trùng tên (cùng dạng Unicode, không phân biệt hoa thường, bỏ khoảng trắng thừa) → nhận mã HIS, giữ `id` (người dùng, phiếu, báo cáo đã gắn giữ nguyên); còn lại thêm mới. Khoa không còn trên HIS → ngừng sử dụng (`deactivated`), không xóa. Dòng có mã rỗng hoặc dài quá 20 ký tự bị bỏ (`skipped`); mã lặp lấy dòng đầu; tên thiếu lấy mã, dài quá 200 ký tự thì cắt. Mỗi thay đổi ghi nhật ký hệ thống (`Department`).

---

## 4. Người dùng (`/api/v1/users`)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/users?keyword=&departmentId=&isActive=&page=1&pageSize=20` | `users.read` | Tìm kiếm có phân trang. `keyword` tìm theo họ tên/tên đăng nhập/chức danh, **không phân biệt dấu** ("dieu duong" khớp "Điều dưỡng"). `departmentId` khớp khoa chính hoặc khoa khác; mỗi dòng có `departmentName` (khoa chính) và `additionalDepartmentNames`. `isActive=true` là thẻ Đang sử dụng, `isActive=false` là thẻ Ngưng sử dụng (quyết định 51); tài khoản đã xóa không có trong kết quả |
| GET | `/api/v1/users/{id}` | `users.read` | Chi tiết, có `additionalDepartments: [{ id, name }]` |
| POST | `/api/v1/users` | `users.manage` | Tạo người dùng với mật khẩu tạm; người dùng phải đổi mật khẩu ở lần đăng nhập đầu |
| PUT | `/api/v1/users/{id}` | `users.manage` | Sửa hồ sơ, khoa chính và khoa khác, vai trò, mã SmartCA, mã HIS `hisCode` (quyết định 181: tối đa 100 ký tự, không phân biệt hoa thường, trùng tài khoản khác → `400` ở `hisCode`) (gửi đủ các trường; bỏ `additionalDepartmentIds` là không còn khoa khác) |
| POST | `/api/v1/users/{id}/lock` | `users.manage` | **Ngưng sử dụng** tài khoản (`isActive = false`) và thu hồi mọi phiên → `204` |
| POST | `/api/v1/users/{id}/unlock` | `users.manage` | **Sử dụng lại** tài khoản đã ngưng, và mở khóa tạm (khóa do đăng nhập sai, khóa tra cứu của tài khoản kiosk) → `204`. Danh sách người dùng có `isLockedOut` (khóa tạm do đăng nhập sai) và `isKioskLookupLocked` (tài khoản kiosk đang tạm khóa tra cứu) |
| DELETE | `/api/v1/users/{id}` | `users.manage` | **Xóa** tài khoản đã ngưng sử dụng (quyết định 51) → `204`. Không xóa dòng khỏi CSDL: đánh dấu đã xóa (`DeletedAtUtc`, `DeletedByUserId`), gỡ vai trò và khoa; phiếu, báo cáo, nhật ký vẫn giữ tên người này. Tài khoản đang sử dụng → `422 users.delete_active`; tự xóa → `422 users.cannot_delete_self`; không có hoặc đã xóa → `404` |
| POST | `/api/v1/users/{id}/reset-password` | `users.manage` | Đặt mật khẩu tạm `{ "newPassword": "…" }`, thu hồi mọi phiên, bắt buộc đổi ở lần đăng nhập sau → `204` |

Dữ liệu tạo người dùng:

```json
{
  "userName": "dieuduong.moi",
  "fullName": "Điều dưỡng Mới",
  "title": "Điều dưỡng",
  "departmentId": "…",
  "additionalDepartmentIds": ["…"],
  "roleIds": ["…"],
  "email": "dd@example.test",
  "phoneNumber": "0900000000",
  "smartCaUserId": null,
  "password": "********"
}
```

`departmentId` là khoa chính; `additionalDepartmentIds` là các khoa/phòng khác (quyết định 41): tối đa 20, khoa trùng khoa chính hay lặp lại thì bỏ qua; có khoa khác mà không có khoa chính, hoặc khoa không tồn tại/ngừng dùng → `400` ở `additionalDepartmentIds`; tài khoản kiosk không có khoa khác.

`sampleUnitId` (quyết định 118, không bắt buộc, bỏ trống với tài khoản của bệnh viện) là đơn vị gửi mẫu của tài khoản đơn vị; chi tiết người dùng trả `sampleUnitId`, `sampleUnitName`, danh sách trả `sampleUnitName`. Tài khoản mang vai trò `SAMPLE_UNIT` (Đơn vị gửi mẫu CLS) là người ngoài bệnh viện: chỉ có một vai trò đó (`400` ở `roleIds`), không thuộc khoa/phòng nào (`400` ở `departmentId`), phải gắn với một đơn vị đang dùng (`400` ở `sampleUnitId`); tài khoản không có vai trò này mà gửi `sampleUnitId` → `400` ở `sampleUnitId`. Danh mục đơn vị: `GET /api/v1/sample-units` (mục 6w).

Quy tắc nghiệp vụ: không tự ngưng sử dụng chính mình (`422 users.cannot_lock_self`); hệ thống luôn phải còn ít nhất một quản trị viên đang hoạt động (`422 users.last_administrator`); tên đăng nhập trùng → `409 users.username_exists` (kể cả tên đăng nhập của tài khoản đã xóa: không dùng lại được, thông báo ghi rõ). Tài khoản đã xóa (quyết định 51): `GET`, `PUT`, `lock`, `unlock`, `reset-password`, `DELETE` đều trả `404`; đăng nhập trả `401 auth.invalid_credentials` như tài khoản không tồn tại. Đổi vai trò, khoa của tài khoản có hiệu lực ở lần làm mới token tiếp theo (≤ 15 phút) hoặc khi đăng nhập lại.

---

## 5. Vai trò và quyền

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/permissions` | Đã đăng nhập | Danh mục quyền: `[{ code, name, group }]` |
| GET | `/api/v1/roles` | Đã đăng nhập | Danh sách vai trò kèm mã quyền |
| POST | `/api/v1/roles` | `roles.manage` | Thêm vai trò (quyết định 40) `{ "name", "description"?, "permissions": [...] }` → `201`. Mã vai trò do máy chủ sinh từ tên: tiền tố `VT_`, tên bỏ dấu viết hoa nối bằng `_`, trùng thì thêm `_2`, `_3`… Lỗi `400`: tên trống, quá 100 ký tự hoặc trùng tên vai trò khác (không phân biệt hoa thường, khoảng trắng thừa) ở `errors.name`; mô tả quá 500 ký tự ở `errors.description`; quyền không tồn tại hoặc `kiosk.use` (chỉ dành cho vai trò Kiosk) ở `errors.permissions` |
| PUT | `/api/v1/roles/{id}` | `roles.manage` | Đổi tên, mô tả `{ "name", "description"? }` (cả vai trò có sẵn); mã giữ nguyên. Lỗi như khi thêm; `404 roles.not_found` |
| DELETE | `/api/v1/roles/{id}` | `roles.manage` | Xóa vai trò tự tạo → `204`. `422 roles.system_role` (vai trò có sẵn), `422 roles.in_use` (còn gán cho tài khoản, kể cả tài khoản đã khóa), `422 roles.used_by_templates` (đang dùng ở bước xác nhận cuối hoặc bước xác nhận trung gian của mẫu phiếu, mọi phiên bản; thông báo kèm tên mẫu) |
| PUT | `/api/v1/roles/{id}/permissions` | `roles.manage` | Thay toàn bộ quyền `{ "permissions": ["consents.read", …] }`. Vai trò Quản trị hệ thống luôn có toàn quyền và không sửa được (`422 roles.admin_immutable`); vai trò Kiosk chỉ có `kiosk.use` và không sửa được (`422 roles.kiosk_immutable`). Danh sách vai trò có `isLocked` cho hai vai trò này. Quyền `kiosk.use` không gán được cho vai trò khác (`400`, `errors.permissions`). Quyết định 118: vai trò Đơn vị gửi mẫu CLS chỉ có `samples.register`, `access.remote` và không sửa được (`422 roles.sample_unit_immutable`, cũng có `isLocked`); quyền `samples.register` không gán được cho vai trò khác, kể cả khi thêm vai trò (`400`, `errors.permissions`) |

Quyền mới có hiệu lực khi access token được làm mới (tối đa 15 phút).

**Danh mục quyền (Sprint 1)**

| Nhóm | Mã quyền |
|---|---|
| Hệ thống | `users.read`, `users.manage`, `roles.manage`, `departments.manage`, `audit.read`, `settings.manage` |
| Người bệnh | `patients.read`, `patients.manage`, `patients.deactivate` (quyết định 164: ngưng sử dụng, mở lại, xóa hồ sơ; mặc định chỉ `ADMIN`) |
| Mẫu phiếu | `templates.read`, `templates.manage` |
| Phiếu đăng ký khám, cam kết nhập viện (tên cũ *Phiếu đồng thuận*) | `consents.read`, `consents.create`, `consents.sign`, `consents.revoke`, `kiosk.use` (dùng màn hình kiosk, quyết định 24) |
| Báo cáo và xuất dữ liệu | `reports.read`, `exports.run`, `exports.sensitive` |
| Thời gian ký (quyết định 176) | `signingtime.propose` (đề xuất; mặc định chỉ `ADMIN`), `signingtime.approve_department` (mặc định Trưởng khoa), `signingtime.approve_planning` (mặc định Phòng KHTH) |
| Phạm vi dữ liệu | `scope.all_departments` (xem dữ liệu mọi khoa) |
| Nội kiểm đường huyết (quyết định 57) | `qc.record` (khoa ghi kết quả, gửi sổ tháng), `qc.review` (Khoa HSH xem xét, xác nhận sổ), `qc.manage` (khai báo máy đo, lô của khoa mình; có thêm `qc.review` hoặc `scope.all_departments` thì mọi khoa, quyết định 138), `qc.monitor` (quyết định 59: xem dashboard nội kiểm mọi khoa, chỉ xem; không vai trò mặc định nào ngoài Quản trị hệ thống có sẵn) |

**Vai trò mặc định**: `ADMIN` (Quản trị hệ thống), `TEMPLATE_MANAGER`, `DOCTOR`, `NURSE`, `RECEPTIONIST`, `DEPARTMENT_HEAD`, `REPORTER`, `AUDITOR`, `LAB_QC` (Khoa HSH, quyết định 57: `qc.review`, `qc.manage`), `KIOSK` (máy kiosk người bệnh: chỉ `kiosk.use`; tài khoản mang vai trò này không được có vai trò khác và phải thuộc một khoa — `400` ở `roleIds`/`departmentId`). `SAMPLE_UNIT` (Đơn vị gửi mẫu CLS, quyết định 118: quyền cố định `samples.register`, `access.remote`; tài khoản mang vai trò này không có vai trò khác, không thuộc khoa/phòng nào, gắn với một đơn vị gửi mẫu), `SAMPLE_RECEIVER` (Nhận mẫu CLS: `samples.read`, `samples.manage`). Vai trò Quản trị hệ thống có `samples.read`, `samples.manage` nhưng không có `samples.register` (quyền của người ngoài bệnh viện) và `access.remote`. Vai trò hệ thống còn thiếu được tự tạo khi khởi động (nâng cấp phiên bản không cần thao tác). Quyền mặc định của từng vai trò: xem `backend/src/Consent.Domain/Identity/SystemRoles.cs`. Quyền thu hồi phiếu (`consents.revoke`) mặc định có ở Quản trị hệ thống và Trưởng khoa.

---

## 6. Người bệnh (`/api/v1/patients`)

**Bảo vệ dữ liệu cá nhân**

- Số CCCD, số CMND cũ, số điện thoại, mã thẻ BHYT (của người bệnh và người đại diện) được **mã hóa AES-256-GCM** trong CSDL.
- Tra cứu và phát hiện trùng số CCCD dùng **chỉ mục mù** (HMAC-SHA256 có khóa bí mật), không cần giải mã hay lưu số gốc dạng đọc được.
- **Số CCCD không bao giờ nằm trong URL** (tránh lộ qua log máy chủ, proxy, lịch sử trình duyệt): tra cứu theo CCCD dùng `POST /lookup` với số CCCD trong body.
- Danh sách chỉ trả số CCCD **đã che** (`0361******25`). Hồ sơ chi tiết trả số đầy đủ, và **mỗi lần xem đều được ghi nhật ký** (`Patients.Viewed`).
- Nhật ký audit luôn che các giá trị nhạy cảm (`***`).

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/patients?keyword=&page=1&pageSize=20` | `patients.read` | Tìm kiếm. `includeInactive=true` kèm hồ sơ ngưng sử dụng (chỉ có tác dụng khi có `patients.deactivate`, quyết định 164). `keyword` đủ 12 chữ số → tìm chính xác theo CCCD; còn lại → mã người bệnh (chính xác) hoặc họ tên (**không phân biệt dấu**). Người không có `scope.all_departments` (quyết định 41): danh sách (không có `keyword`) và tìm theo họ tên chỉ gồm người bệnh có phiếu ở các khoa của mình, có phiếu mình lập, hoặc hồ sơ mình tạo; tìm đúng số CCCD hoặc mã người bệnh thì ra mọi người bệnh |
| GET | `/api/v1/patients/{id}` | `patients.read` | Hồ sơ đầy đủ, kèm người đại diện; ghi nhật ký `Patients.Viewed` |
| POST | `/api/v1/patients/lookup` | `patients.read` | Tra cứu khi quét CCCD `{ "citizenId": "…" }` → hồ sơ đã có (nếu có) + kết quả HIS (`Disabled` khi chưa kết nối HIS); ghi nhật ký `Patients.LookedUp` (không ghi số CCCD) |
| POST | `/api/v1/patients/lookup-source` | `patients.manage` | Lấy thông tin hành chính từ **API thông tin người bệnh** của bệnh viện (quyết định 22): `{ "patientCode": "…" }` **hoặc** `{ "citizenId": "…" }` (đúng một) → `{ status, patient, existingPatient }`. `status`: `Found` / `NotFound` / `Unavailable` (API lỗi, quá thời gian `His:TimeoutSeconds`) / `Disabled` (chưa cấu hình). `existingPatient`: hồ sơ đã có cùng số CCCD (để chọn luôn, không tạo trùng). Ghi nhật ký `Patients.SourceLookedUp` (chỉ ghi tra theo gì và kết quả, không ghi mã/CCCD) |
| POST | `/api/v1/patients` | `patients.manage` | Tạo hồ sơ → `201`. Trùng CCCD → `409 patients.duplicate_citizen_id` kèm `existingPatientId`; trùng mã người bệnh → `409 patients.duplicate_patient_code` |
| PUT | `/api/v1/patients/{id}` | `patients.manage` | Cập nhật hồ sơ |
| POST | `/api/v1/patients/{id}/deactivate` | `patients.deactivate` | Quyết định 164. `{ "reason": "…" }` (bắt buộc, ≤ 500 ký tự) → hồ sơ có `deactivatedAtUtc`, `deactivationReason`. Đã ngưng → `422 patients.already_inactive`. Hồ sơ ngưng: không có trong kết quả tìm, lập phiếu mới → `422 patients.inactive`, kiosk → `422 kiosk.needs_staff` (sau khi ngày sinh khớp) |
| POST | `/api/v1/patients/{id}/reactivate` | `patients.deactivate` | Mở lại. Đang dùng → `422 patients.already_active` |
| POST | `/api/v1/patients/{id}/delete` | `patients.deactivate` | `{ "reason": "…" }` → `204`. Xóa hẳn hồ sơ cùng người đại diện; đã có phiếu đồng thuận hoặc phiếu nhận định (mọi trạng thái) → `422 patients.has_forms` |
| POST | `/api/v1/patients/{id}/representatives` | `patients.manage` | Thêm người đại diện/người ký thay → trả hồ sơ cập nhật |
| PUT | `/api/v1/patients/{id}/representatives/{representativeId}` | `patients.manage` | Sửa người đại diện |
| DELETE | `/api/v1/patients/{id}/representatives/{representativeId}` | `patients.manage` | Xóa người đại diện |

Dữ liệu tạo/cập nhật người bệnh (chỉ `fullName`, `dateOfBirth`, `gender` là bắt buộc):

```json
{
  "fullName": "Phạm Thị Dung (giả lập)",
  "dateOfBirth": "1988-04-05",
  "gender": "Female",
  "citizenId": "036188000125",
  "oldIdNumber": null,
  "citizenIdIssueDate": "2021-06-01",
  "permanentAddress": "Số 9 Đường Thử Nghiệm, Phường Mẫu",
  "currentAddress": null,
  "phoneNumber": "0900000125",
  "ethnicity": "Kinh",
  "occupation": null,
  "nationality": "Việt Nam",
  "healthInsuranceNumber": null,
  "patientCode": null
}
```

**Quy tắc kiểm tra** (lỗi trả về theo từng trường, tiếng Việt):

| Trường | Quy tắc |
|---|---|
| `citizenId` | 12 chữ số, 3 số đầu là mã tỉnh 001–096; **số thứ 4 (thế kỷ + giới tính) và số 5–6 (năm sinh) phải khớp** `dateOfBirth` và `gender` |
| `dateOfBirth` | Từ 01/01/1900 đến hôm nay |
| `citizenIdIssueDate` | Sau ngày sinh, không sau hôm nay |
| `oldIdNumber` | 9 hoặc 12 chữ số |
| `phoneNumber` | Bắt đầu bằng `0` hoặc `+84`, 9–10 chữ số tiếp theo |
| `healthInsuranceNumber` | Mã thẻ mới 17 ký tự (2 chữ + 15 số: 5 ký tự đầu như mã cũ + 12 số định danh). Mã thẻ cũ 15 ký tự (2 chữ + 13 số) vẫn được chấp nhận; giao diện cảnh báo nhẹ để cập nhật |
| `patientCode` | Chữ không dấu, số, `-`, `_`; tối đa 50 ký tự |

Người đại diện: `{ "fullName", "relationship", "citizenId", "dateOfBirth", "gender", "phoneNumber", "address" }`. `relationship` ∈ `Father`, `Mother`, `Spouse`, `Child`, `Sibling`, `Guardian`, `Relative`, `Other`.

**Đối chiếu HIS (FPT eHospital) — hiện chưa kết nối**

- **Mặc định (`His:Provider = None`)**: `POST /lookup` trả `hisStatus: "Disabled"`, `hisPatient: null`; khi lưu không đối chiếu (`hisVerified: false`), `patientCode` là giá trị nhân viên nhập tay. Giao diện ẩn mọi thông tin HIS (xem mục 6a).
- Khi đã kết nối HIS, `POST /lookup` trả `hisStatus`: `Found` (kèm `hisPatient`: mã người bệnh, đối tượng BHYT/Dịch vụ, mã thẻ BHYT, đợt khám hiện tại), `NotFound`, hoặc `Unavailable` (HIS lỗi/quá thời gian `His:TimeoutSeconds`, mặc định 5 giây).
- Khi **lưu** hồ sơ (đã kết nối HIS), máy chủ tự đối chiếu lại với HIS (không tin cờ từ client): tìm thấy và mã người bệnh khớp (hoặc để trống) → `hisVerified: true`, `patientCode` lấy từ HIS. HIS không khả dụng → vẫn lưu, `hisVerified: false` ("Chưa đối chiếu HIS").
- Đổi mã người bệnh thủ công sẽ xóa trạng thái đã đối chiếu.

**HIS giả lập** (chỉ dùng khi phát triển/kiểm thử, `His:Provider = Fake`; API **từ chối khởi động** nếu bật ở môi trường Production). Kết quả xác định theo số CCCD:

| Số CCCD | Kết quả |
|---|---|
| 3 số cuối `999` | HIS không khả dụng (`Unavailable`) |
| Số cuối `0` | Không tìm thấy (`NotFound`) |
| Số cuối chẵn khác 0 | Tìm thấy, đối tượng BHYT |
| Số cuối lẻ | Tìm thấy, đối tượng Dịch vụ |

## 6a. Tính năng tích hợp (`/api/v1/features`)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/features` | Đăng nhập | Tích hợp đang bật, để giao diện ẩn/hiện phần tương ứng |

```json
{ "his": false, "smartCa": false, "patientSource": false, "departmentsFromHis": false, "signingFingerprint": false, "emrFiling": false, "inpatientForms": false }
```

- `his`: đã kết nối HIS (theo `His:Provider`). `false` → giao diện ẩn khung kết quả HIS, cột/nhãn "Đối chiếu HIS"; mã người bệnh nhập tay.
- `patientSource`: đã cấu hình API thông tin người bệnh (`PatientSource:Provider = Api`). `true` → màn hình tiếp nhận và bước 1 của lập phiếu có ô "Lấy thông tin" theo mã người bệnh hoặc CCCD; quét CCCD cũng tự lấy thêm thông tin còn thiếu.
- `departmentsFromHis`: danh mục khoa/phòng lấy từ HIS (quyết định 42; cùng điều kiện với `patientSource`). `true` → trang *Khoa/phòng* không có thêm, sửa, xóa, có nút **Lấy danh mục từ HIS**.
- `smartCa`: đã tích hợp ký số VNPT SmartCA. Hiện luôn `false` (tạm hoãn) → ẩn ô "Mã tài khoản SmartCA" ở màn hình người dùng (giá trị đã lưu được giữ nguyên khi sửa).
- `signingFingerprint`: máy chủ đã bật điểm chỉ ở chế độ ký trên máy của nhân viên (quyết định 132; `SigningMode:Fingerprint:Enabled`, mục 6c). `true` → hộp **Chuyển sang chế độ ký** trên máy tính Windows có dòng **Máy đọc vân tay**. Không phụ thuộc công tắc điểm chỉ của kiosk (`Kiosk:Fingerprint:Enabled`, mục 6g).
- `emrFiling`: máy chủ đã cấu hình HIS để đẩy PDF phiếu đã ký (quyết định 196). `true` → có trang **Đẩy lên HIS** (quyền `emr.send`) và nút **Nơi lưu trên HIS** (quyền `templates.manage`).
- `inpatientForms`: tài khoản có `consents.read`, và mẫu giấy cam kết nhập viện nội trú (`40-BV2`, quyết định 202) đã từng phát hành cho toàn viện hoặc một khoa trong phạm vi của tài khoản, hoặc tài khoản đang có giấy này để xem (khoa khác lập, mẫu đã chuyển khoa). `true` → có menu **Nội trú** và thẻ Tổng quan của giấy này.

## 6a1. API thông tin người bệnh (dịch vụ riêng `PatientInfo.Api`)

Dịch vụ riêng, chỉ đọc, là nơi **duy nhất** kết nối CSDL của bệnh viện (phần mềm phiếu đồng thuận không giữ chuỗi kết nối CSDL đó). Các phần mềm khác cũng gọi được với khóa API riêng.

| Phương thức | Đường dẫn | Xác thực | Mô tả |
|---|---|---|---|
| GET | `/health` | Không | `{"status":"Healthy"}` |
| POST | `/api/v1/patients/lookup` | Header `X-Api-Key` | `{ "patientCode": "…" }` **hoặc** `{ "citizenId": "…" }` (đúng một; mã ≤ 50 ký tự, CCCD 12 chữ số) → `200` thông tin hành chính; `404` không có; `400` sai dữ liệu; `401` thiếu/sai khóa; `503` lỗi CSDL |
| POST | `/api/v1/daily-statistics` | Header `X-Api-Key` | **Số liệu trong ngày cho bảng tổng hợp điều dưỡng** (quyết định 31): `{ "date": "yyyy-MM-dd" }` → `200 { items: [{ indicator, departmentCode, value }] }` (tối đa 1.000 dòng; dòng thiếu mã chỉ số hoặc giá trị không phải số nguyên ≥ 0 bị bỏ); `400` thiếu ngày; `401` thiếu/sai khóa; `501` chưa đặt `PatientInfo:DailyStatisticsQuery`; `503` lỗi CSDL. Chỉ là số đếm, không có thông tin người bệnh |
| GET | `/api/v1/departments` | Header `X-Api-Key` | **Danh mục khoa/phòng** (quyết định 42) → `200 { items: [{ code, name }] }` (dòng không có mã bị bỏ; thiếu tên thì lấy mã); `401` thiếu/sai khóa; `422` hơn 2.000 dòng (báo lỗi, không cắt bớt, vì phần mềm phiếu coi khoa không có trong danh mục là ngừng sử dụng); `501` chưa đặt `PatientInfo:DepartmentQuery`; `503` lỗi CSDL. Không có thông tin người bệnh |
| POST | `/api/v1/treatment-orders/search` | Header `X-Api-Key` | **Y lệnh điều trị** (quyết định 135): `{ "patientCode", "from": "yyyy-MM-dd", "to": "yyyy-MM-dd" }` (`from` ≤ `to`, tối đa 31 ngày, tính cả ngày `to`) → `200 { items: [{ orderId, orderedAt, content, orderedBy }] }` (giờ theo giờ bệnh viện), cũ trước, tối đa 500; dòng thiếu mã, giờ hoặc nội dung bị bỏ; `400` sai dữ liệu; `401` thiếu/sai khóa; `501` chưa đặt `PatientInfo:TreatmentOrderQuery`; `503` lỗi CSDL |
| POST | `/api/v1/examinations/search` | Header `X-Api-Key` | **Giờ bác sĩ bắt đầu khám** (quyết định 181): `{ "encounterNos": ["…"] }` (1–100 số tiếp nhận, mỗi số tối đa 50 ký tự) → `200 { items: [{ encounterNo, startedAt, doctorCode, doctorName }] }` (giờ bệnh viện), mỗi lượt lần khám sớm nhất; lượt chưa khám hoặc thiếu mã bác sĩ thì không có dòng. Tối đa 5 giây cho cả lần gọi; `400` sai dữ liệu; `401` thiếu/sai khóa; `501` chưa đặt `PatientInfo:ExaminationQuery`; `503` lỗi CSDL hoặc quá giờ |
| GET | `/api/v1/his-accounts` | Header `X-Api-Key` | **Tài khoản HIS** (quyết định 149) → `200 { items: [{ accountName, fullName, employeeCode, department, isActive }] }` (dòng thiếu tên đăng nhập bị bỏ); `401` thiếu/sai khóa; `422` hơn 20.000 dòng; `501` chưa đặt ba mục `PatientInfo:HisAccount…`; `503` lỗi CSDL |
| POST | `/api/v1/his-accounts/permissions` | Header `X-Api-Key` | **Quyền của một tài khoản HIS** (quyết định 149): `{ "accountName" }` (≤ 100 ký tự) → `200 { tables: [{ columns, rows, truncated }] }`: các bảng kết quả của thủ tục, đúng thứ tự, giá trị đổi thành chữ; tối đa 30 bảng, 10.000 dòng mỗi bảng; cột có tên như mật khẩu bị bỏ. `400`, `401`, `501`, `503` như trên |
| POST | `/api/v1/encounters/search` | Header `X-Api-Key` | **Lượt tiếp nhận** (quyết định 25): `{ "patientCode" \| "citizenId" \| "fullName" + "birthYear", "from": "yyyy-MM-dd", "to": "yyyy-MM-dd" }` (đúng một trong ba cách tra; `from` ≤ `to`, tối đa 366 ngày, tính cả ngày `to`) → `200 { items: [{ encounterNo, receivedAt, place, receivedBy, patientCode }] }`, mới nhất trước, tối đa 200 lượt; `400` sai dữ liệu; `401` thiếu/sai khóa; `501` chưa đặt `PatientInfo:EncounterQuery`, hoặc tra theo họ tên mà câu truy vấn không có `@FullName`; `503` lỗi CSDL. Tra theo họ tên (quyết định 126): `fullName` tối đa 100 ký tự (sau khi bỏ khoảng trắng thừa), có chữ cái; `birthYear` 1900–2100, chỉ gửi kèm `fullName`; mỗi lượt có thêm `fullName`, `birthYear` trên HIS, chỉ gồm lượt cùng năm sinh và cùng họ tên (không phân biệt hoa thường; bỏ qua dấu chỉ khi một trong hai tên không dấu). `patientCode` là mã người bệnh trên HIS của lượt (cột `PatientCode` của câu truy vấn; `null` khi câu không có cột này): từ quyết định 127 trả cho mọi cách tra (trước đó chỉ khi tra theo họ tên) để BTH-DOP điền mã y tế cho hồ sơ chưa có mã |

```json
{ "patientCode": "BN-GL-001", "fullName": "Lê Văn Thử (giả lập)", "dateOfBirth": "1970-02-03", "gender": "Male",
  "citizenId": "079070000123", "phoneNumber": null, "permanentAddress": null, "currentAddress": null,
  "ethnicity": null, "occupation": null, "nationality": null, "healthInsuranceNumber": null,
  "citizenIdIssueDate": "2021-06-01", "oldIdNumber": null }
```

- `gender`: `Male` / `Female` / `null` (giá trị cột giới tính được đổi theo `PatientInfo:MaleValues`, `PatientInfo:FemaleValues`; đặt thì thay hẳn mặc định, một giá trị không được vừa là Nam vừa là Nữ).
- Khóa API so sánh thời gian hằng; nhiều khóa (`PatientInfo__ApiKeys__0`, `__1`…) để xoay vòng không gián đoạn.
- Nhật ký chỉ ghi tra theo gì và kết quả (`Found`/`NotFound`), mã lỗi SQL; không ghi mã người bệnh, CCCD hay thông tin trả về.
- Lượt tiếp nhận: `receivedAt` là **giờ bệnh viện**, không kèm múi giờ (ví dụ `"2026-11-11T07:30:00"`). Câu truy vấn nhận `@From` = đầu ngày `from`, `@To` = đầu ngày **sau** `to` (lọc `ThoiGian >= @From AND ThoiGian < @To`); dòng thiếu số tiếp nhận hoặc thời gian đọc không được thì bỏ qua.

```json
{ "items": [ { "encounterNo": "TN-GL-0002", "receivedAt": "2026-11-11T07:30:00", "place": "Phòng khám 1",
               "receivedBy": "Người tiếp đón B (giả lập)" } ] }
```

---

## 6b. Mẫu phiếu (`/api/v1/consent-templates`)

Mỗi mẫu có nhiều **phiên bản**: `Draft` (nháp, sửa được) → `Published` (đang phát hành, dùng để lập phiếu mới) → `Retired` (ngừng dùng). Mỗi mẫu có **tối đa một** phiên bản nháp và **tối đa một** phiên bản đang phát hành; phát hành phiên bản mới thì phiên bản cũ tự chuyển sang `Retired`. Phiếu đã lập **giữ nguyên phiên bản mẫu** tại thời điểm lập.

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/consent-templates?includeInactive=false` | `templates.read` | Danh sách mẫu (sắp theo mã), kèm phiên bản đang phát hành và phiên bản nháp |
| GET | `/api/v1/consent-templates/available?departmentId=` | `consents.create` | Mẫu **đang phát hành** dùng được để lập phiếu cho khoa (mặc định: khoa chính của người dùng): mẫu toàn viện và mẫu riêng của khoa. Trả định nghĩa của phiên bản đang phát hành |
| GET | `/api/v1/consent-templates/{id}` | `templates.read` | Chi tiết mẫu và các phiên bản (mới nhất trước) |
| GET | `/api/v1/consent-templates/{id}/versions/{versionNo}` | `templates.read` | Một phiên bản, kèm định nghĩa (`definition`) |
| POST | `/api/v1/consent-templates` | `templates.manage` | Tạo mẫu `{ code, name, hospitalSignerRoleCode, departmentId }` → `201`, có sẵn phiên bản nháp 1. `code`: 2–20 ký tự (chữ không dấu, số, `-`), lưu chữ hoa; trùng → `409 consent_templates.duplicate_code` |
| PUT | `/api/v1/consent-templates/{id}` | `templates.manage` | Sửa tên, vai trò xác nhận phía bệnh viện, khoa áp dụng, `isActive` (mã mẫu không đổi được) |
| POST | `/api/v1/consent-templates/{id}/versions` | `templates.manage` | Tạo phiên bản nháp mới, chép từ phiên bản mới nhất → `201`. Đã có nháp → `409 consent_templates.draft_exists` |
| PUT | `/api/v1/consent-templates/{id}/versions/{versionNo}` | `templates.manage` | Lưu định nghĩa của phiên bản nháp `{ "definition": { … } }`. Không phải nháp → `409 consent_templates.not_draft`; định nghĩa sai → `400 consent_templates.invalid_definition` kèm `errors.definition` (danh sách lỗi, chỉ rõ phần/khối) |
| POST | `/api/v1/consent-templates/{id}/versions/{versionNo}/publish` | `templates.manage` | Phát hành phiên bản nháp (kiểm tra lại định nghĩa trước khi phát hành) |
| POST | `/api/v1/consent-templates/{id}/versions/{versionNo}/retire` | `templates.manage` | Ngừng dùng phiên bản đang phát hành (mẫu không dùng được để lập phiếu mới cho tới khi phát hành phiên bản khác). Không phải phiên bản đang phát hành → `409 consent_templates.not_published` |

`hospitalSignerRoleCode` là mã vai trò người xác nhận phía bệnh viện (`DOCTOR`, `NURSE`, `RECEPTIONIST`, `DEPARTMENT_HEAD`…; phải là vai trò đang có). `departmentId = null` → mẫu dùng toàn viện.

**Định nghĩa mẫu** (`definition`) chỉ mô tả phần riêng của từng mẫu. Quốc hiệu, tên đơn vị, số phiếu, khối thông tin người bệnh và khối chữ ký do hệ thống tự thêm.

```json
{
  "title": "Giấy cam kết\nsử dụng dịch vụ khám bệnh, chữa bệnh",
  "subtitle": null,
  "sections": [
    {
      "title": "II. Hình thức khám",
      "blocks": [
        { "type": "choice", "key": "examType", "label": "Hình thức khám", "required": true, "layout": "inline",
          "options": [ { "value": "bhyt", "label": "Khám BHYT" }, { "value": "service", "label": "Khám dịch vụ" } ] },
        { "type": "text", "key": "insuranceNumber", "label": "Số thẻ BHYT", "required": true,
          "prefill": "patient.healthInsuranceNumber", "visibleWhen": { "field": "examType", "in": ["bhyt"] } },
        { "type": "paragraph", "text": "Tôi cam kết thanh toán chi phí ngoài phạm vi BHYT…" },
        { "type": "confirm", "key": "acknowledged", "label": "Tôi đã đọc và hiểu nội dung cam kết.", "required": true }
      ]
    }
  ],
  "signatures": { "patient": "Người bệnh", "representative": "Người đại diện", "hospital": "Nhân viên tiếp đón" }
}
```

| Kiểu khối (`type`) | Ý nghĩa | Thuộc tính riêng |
|---|---|---|
| `paragraph`, `list` | Đoạn văn, danh sách cố định (không nhập liệu) | `text`; `items`, `layout: "ordered"` |
| `text` | Ô chữ | `maxLength` (1–4.000), `pattern` + `patternMessage`, `warnPattern` + `warnMessage`, `printWhenEmpty`, `choices`, `searchList`, `defaultValue`, `prefill` |
| `date`, `datetime` | Ngày (`yyyy-MM-dd`), ngày giờ (`yyyy-MM-ddTHH:mm`, giờ Việt Nam) | |
| `choice` | Chọn một | `options` (`value`, `label`, `score` nếu là câu hỏi tính điểm, `mark` + `note` nếu có ghi chú), `layout: "inline"`. Tự chọn theo giá trị số của trường đứng trước: `valueFrom` (trường văn bản hoặc `computed`) và mỗi lựa chọn có `min` (≥) và/hoặc `max` (<); khi trường nguồn có giá trị, máy chủ chọn theo khoảng và bỏ qua lựa chọn gửi lên, chưa có giá trị thì chọn tay |
| `multiChoice` | Chọn nhiều | `options`, `minItems`, `maxItems`, `requireAll` (phải chọn đủ mọi mục) |
| `confirm` | Ô xác nhận (phải đánh dấu nếu `required`) | |
| `repeater` | Bảng nhiều dòng | `columns` (`key`, `label`, `required`, `maxLength`, `pattern`), `minItems`, `maxItems` |
| `score` | Tổng điểm tự tính (không nhập) | `sumOf` (câu hỏi tính điểm đứng trước), `levels` (`code`, `label`, `min` tăng dần). Khối `score` có `visibleWhen` mà điều kiện không đạt thì không tính, không hiện, không in và không có trong `scores` (quyết định 137: tổng điểm riêng cho từng nhóm đối tượng) |
| `computed` | Giá trị tự tính theo công thức (không nhập; máy chủ tính lại khi lưu, bỏ qua giá trị gửi lên) | `formula` (hiện có `bmi` = cân nặng kg / [chiều cao m]², làm tròn 1 chữ số, dấu phẩy thập phân; `weightLoss` = phần trăm sụt cân = (cân nặng trước − cân nặng hiện tại) × 100 / cân nặng hiện tại, làm tròn 1 chữ số, không sụt thì `0,0`, quyết định 137), `inputs` (các trường văn bản đứng trước, theo thứ tự công thức; `bmi`: `["weight", "height"]`; `weightLoss`: `["weight", "weight3MonthsAgo"]`) |

- Mọi khối nhập liệu có `key` (bắt đầu bằng chữ cái; chữ không dấu, số, `_`; không trùng).
- `visibleWhen`: `{ "field", "in": [...] }` (giá trị của một trường đứng trước thuộc danh sách; chọn nhiều thì chỉ cần một), hoặc `{ "field", "minLevel" }` (trường điểm đạt tối thiểu mức). Trường bị ẩn thì không bắt buộc, và giá trị của nó không được in hay giữ lại khi trình ký.
- `prefill`: tự điền khi lập phiếu từ `patient.healthInsuranceNumber`, `patient.phoneNumber`, `patient.patientCode`, `patient.permanentAddress`, `patient.currentAddress` (chưa có thì dùng địa chỉ thường trú), `patient.declaredCurrentAddress` (chưa có thì để trống), `patient.healthInsuranceOrCitizenId` (số thẻ BHYT, chưa có thì số CCCD), `patient.ethnicity`, `patient.occupation`.
- **Cảnh báo và in thay (quyết định 171):** `warnPattern` + `warnMessage`: giá trị đã nhập không khớp thì màn hình chỉ cảnh báo, máy chủ không chặn. `printWhenEmpty`: khóa của một ô `text` đứng trước; ô này để trống thì PDF in giá trị của ô đó, dữ liệu phiếu vẫn để trống.
- **Chọn trong danh sách (quyết định 172):** ô `text` có `choices` (2–200 giá trị khác nhau): giá trị đầu là mặc định khi lập phiếu, các giá trị sau chọn ở *Khác*. Giá trị từ hồ sơ khớp danh sách (bỏ qua hoa thường, dấu cách, gạch nối) thì ghi theo danh sách; ngoài danh sách vẫn giữ, máy chủ không chặn.
- **Danh mục dài (quyết định 190):** thêm `searchList: true` cho ô có `choices` (ví dụ nghề nghiệp): hiện một danh sách có ô tìm (không cần gõ dấu), không chọn sẵn giá trị nào.
- **Giá trị điền sẵn (quyết định 174):** ô `text` không có `choices` dùng `defaultValue`: điền khi lập phiếu nếu hồ sơ và phiếu kế thừa chưa có, người dùng sửa được.
- **Ghi chú của lựa chọn (quyết định 203):** `mark` (tối đa 10 ký tự, ví dụ `"(**)"`) + `note` (tối đa 1.000 ký tự) ở một lựa chọn của `choice`, `multiChoice`. Màn hình ký, kiosk và trang phiếu hiện `note` ngay dưới lựa chọn. PDF in `mark` chữ nhỏ màu đỏ sau tên lựa chọn, in `note` màu đỏ dưới câu hỏi, sau các đoạn văn `layout: "note"` đứng liền câu hỏi. Hai mục đi cùng nhau, mỗi `mark` dùng một lần trong mẫu, không dùng với `layout: "row"` hay câu hỏi in ở `patientLines` (khác → `400`). `label` không kèm dấu nên Excel và *Chép thông tin* không đổi.
- **Tùy chọn in PDF** (quyết định 28, 29, 33, 43, không bắt buộc; màn hình nhập liệu không đổi, trừ chỗ ghi rõ):
  - `hideDepartment: true` (gốc định nghĩa): không in dòng "Khoa/phòng: …" dưới tên bệnh viện, cho mẫu mà bản giấy không có dòng này (`TTNB-NGOAITRU`, `TUVAN-CONGTT`).
  - `bilingual: true` (gốc định nghĩa): phần hệ thống in kèm tiếng Anh: mục "I. Thông tin người bệnh" ("Họ và tên (Full name)", "Mã người bệnh (Patient ID)"…, xếp lại để số không bị xuống dòng), dòng ngày tháng ("ngày (day) … tháng (month) … năm (year) …") và ghi chú dưới tên ô ký ("(Signature and full name)").
  - `sameLine: true` (trên khối): in trường này tiếp trên dòng của trường đứng trước, ví dụ "Trình độ văn hóa (Education Level): … Nghề nghiệp (Occupation): …". Chỉ dùng cho trường dạng "nhãn: giá trị" (`text`, `date`, `datetime`, `computed`; kiểu khác → `400`). Trường đứng trước bị ẩn thì in tiếp dòng của trường in trước đó; sau đoạn văn, danh sách thì xuống dòng như thường. Sau câu hỏi chọn `layout: "inline"` thì in tiếp dòng của câu hỏi, ví dụ "2. Dị ứng (Allergies): ☐ Không (None) ☒ Có, ghi rõ (Yes, specify) Ghi rõ (Specify): …" của BM10 (quyết định 43); sau câu hỏi chọn khác thì xuống dòng.
  - `documentControl: { "code", "issueNo", "effectiveDate", "titleInHead"?, "codeLabel"?, "issueNoLabel"?, "effectiveDateLabel"? }` (gốc định nghĩa, mỗi mục tối đa 50 ký tự): đầu phiếu in như bản giấy có mã tài liệu: logo bên trái, quốc hiệu ở giữa, ô "Mã số (Code No) / Lần ban hành (Issue No) / Ngày hiệu lực (Effective Date)" bên phải. Không in tên đơn vị (trừ khi chưa tải logo), dòng khoa và dòng "MS … Số phiếu" (số phiếu vẫn ở chân trang). `titleInHead: true` (bản giấy TTNB, không có quốc hiệu): tên phiếu in ở giữa đầu phiếu thay cho quốc hiệu, chữ hoa đậm cỡ 12, dòng tiếng Anh màu xanh chữ đứng; mã tài liệu cỡ 9; logo, tên phiếu, mã tài liệu canh giữa theo chiều dọc; không in tên phiếu lần nữa bên dưới. `codeLabel`, `issueNoLabel`, `effectiveDateLabel` thay ba nhãn của ô mã tài liệu, ví dụ "Mã số (Code)". Tên phiếu dài tự thu nhỏ cỡ chữ (từ 12 xuống tối đa 8) để mỗi dòng nằm gọn một dòng của cột giữa. `unitInHead: true` (chỉ dùng kèm `titleInHead`, khác → `400`; bản giấy BM10): ô trái in tên cơ quan chủ quản và tên bệnh viện phía trên logo, canh giữa; ô mã tài liệu chữ cỡ 7,5.
  - `patientLines` (gốc định nghĩa, 1–30 dòng, mỗi dòng 1–2 mục): các dòng thông tin người bệnh như bản giấy, thay cho mục "I. Thông tin người bệnh". Mỗi mục `{ "patient" | "field", "label"?, "options"?, "other"?, "indent"? }`: `patient` là thông tin hồ sơ (`fullName`, `dateOfBirth`, `gender`, `patientCode`, `citizenId`, `phoneNumber`, `address`), `field` là một trường của mẫu: trường "nhãn: giá trị" hoặc câu hỏi chọn (in ở đây, không in lại ở thân phiếu; đang ẩn thì để chấm trống). `label` bỏ trống thì dùng nhãn mặc định.
    - Giới tính có `options` (nhãn Nam, nhãn Nữ): in hai ô đánh dấu.
    - Câu hỏi chọn: in nhãn và các ô lựa chọn trên dòng; `other` là một trường văn bản in tiếp sau các ô, ví dụ "☐ Khác (Other): …" (trường đó không in lại ở thân phiếu).
    - Trường văn bản có `options` (2–6 nhãn, nhãn cuối là "Khác"), ví dụ dân tộc `["Kinh", "Khác, ghi rõ (Other, specify)"]`: in các ô như bản giấy. Giá trị trùng phần tiếng Việt của một nhãn (không phân biệt hoa thường) thì đánh dấu ô đó; giá trị khác thì đánh dấu ô cuối và in giá trị sau ô. Màn hình nhập liệu và tự điền từ hồ sơ không đổi.
    - `indent: true` (ở mục đầu của dòng): dòng phụ của dòng trên, thụt vào, không đánh số.
    - Mục chỉ có `label` (không `patient`, `field`, `options`, `other`): dòng chữ đứng trước các dòng phụ, ví dụ "17. Các giấy tờ người bệnh/thân nhân nộp khi nhập viện" (quyết định 202).
    - Người đại diện (nếu có) vẫn in một dòng ngay dưới.
  - `numberedPatientLines: true` (gốc định nghĩa): đánh số 1, 2, 3… các dòng `patientLines` như bản giấy TTNB, chữ thẳng cột sau số thứ tự; dòng `indent` không có số. Khoảng cách dòng gần như bản giấy để phiếu vừa một trang.
  - `medicalRecordStyle: true` (gốc định nghĩa; cần `documentControl.code`, không đi cùng `titleInHead`; khác → `400`; quyết định 202): in như tờ trong hồ sơ bệnh án. Đầu phiếu một hàng ba ô, không kẻ khung: logo kèm dòng khoa bên trái, quốc hiệu song ngữ ở giữa, mã số bên phải (`codeLabel: "MS"` in "MS: 40/BV2"). Tên các phần nằm trong dải nền xám. Các ô lựa chọn thẳng hàng theo cột, tiếng Anh màu xanh không đậm; ô ký cuối phần đi liền câu cam kết đứng trước. Phiếu dài quá bốn trang thì dòng in khít lại để gọn trong bốn trang như bản giấy. Màn hình nhập liệu không đổi.
  - `paperFormStyle: true` (gốc định nghĩa; cần `documentControl.code`, không đi cùng `titleInHead`, `medicalRecordStyle`; khác → `400`; quyết định 203): in như tờ phiếu giấy QT-KNGT/BM03. Logo (chưa tải thì tên đơn vị) bên trái, mã số, lần ban hành, ngày hiệu lực bên phải, tên phiếu ở dòng riêng bên dưới, không có quốc hiệu. Các ô lựa chọn thẳng hàng theo cột, chỗ trống kẻ chấm tới lề phải, dòng `indent` in nghiêng. Khai dài thì dòng in khít lại để phần `newPage` bắt đầu ở đúng trang như bản giấy; khít hết mức mà phần đầu vẫn dài hơn một trang thì phần `newPage` in nối tiếp, không sang trang riêng.
  - `layout: "note"` (khối `paragraph`, không kèm `heading`; khác → `400`; quyết định 203): PDF in chữ nhỏ, nghiêng, dưới một đường kẻ, ví dụ "(*): Phần bắt buộc khai thông tin". Màn hình in chữ nhỏ, nghiêng.
  - `printOptionsOnly: true` (khối `choice`, `multiChoice`): PDF chỉ in các ô lựa chọn, chữ đậm, một dòng riêng, không in câu hỏi (đoạn văn đứng trước đã là câu hỏi).
  - `layout: "row"` (khối `choice` có 2–4 lựa chọn, không kèm `printOptionsOnly`; khác → `400`; quyết định 43): PDF in thành một hàng của bảng kẻ ô, câu hỏi ở cột đầu, mỗi lựa chọn một ô có ô đánh dấu, như bảng Có/Không của bản giấy BM10. Các câu `row` liền nhau, cùng số lựa chọn, in chung một bảng; câu đang ẩn không in. Lựa chọn ngắn (tối đa 22 ký tự) thì mỗi ô rộng 26 mm, dài hơn thì cột câu hỏi 70 mm và các ô chia đều phần còn lại. Màn hình nhập liệu hiện các lựa chọn trên một dòng.
  - `box: true` (khối `list`; khác → `400`): danh sách in trong khung nền xám, viền xanh; `label` là tiêu đề khung (canh giữa, đậm nghiêng), các mục chữ nghiêng, `layout: "ordered"` thì đánh số; như khung "Xin Quý người bệnh và thân nhân lưu ý" của bản giấy QĐ-VHTT-BM02. Màn hình nhập liệu hiện danh sách trong khung có tiêu đề (danh sách không có `box` thì không in, không hiện `label`).
  - `heading: true` (khối `paragraph`; khác → `400`): tiêu đề mục, PDF in đậm, canh giữa, chữ hoa, đi liền nội dung bên dưới; màn hình in đậm. Ví dụ "A - Nguy cơ té ngã (Fall risk)" của BM10.
  - Trên phần (`sections[]`): `banner: true` in tên phần trong dải nền màu, canh giữa, dòng đầu chữ hoa đậm (trừ phần trong ngoặc), các dòng sau theo kiểu song ngữ. `newPage: true`: phần bắt đầu ở trang mới. `signer`: ô ký của một người in ngay cuối phần, thay vì ở khối chữ ký cuối phiếu, như bản giấy BM10 mỗi phần một người ký: `"patient"` (người bệnh/người đại diện), `"hospital"` (xác nhận cuối) hoặc `key` của một bước trong `signatures.steps`; mỗi người chỉ ở một phần (khác → `400`). Ô ký cuối phần nằm ở nửa phải trang: dòng "Ngày (Day) … tháng (month) … năm (year) …" là ngày người đó ký hoặc xác nhận (chưa ký thì để chấm), tên ô ký, chữ ký, họ tên. Người đã in ở cuối phần không in lại cuối phiếu; mọi người đều đã in ở cuối phần và mẫu không hỏi ý kiến (`decision: "none"`) thì không còn khối chữ ký cuối phiếu.
  - `footnote` (gốc định nghĩa, tối đa 2.000 ký tự): ghi chú in cuối phiếu sau khối chữ ký, chữ cỡ 9 nghiêng, có đường kẻ phía trên, như "Hướng dẫn thực hiện phiếu" của bản giấy QĐ-VHTT-BM02; `\n` là xuống dòng. Màn hình nhập liệu không hiện.
  - `signatures.hospitalFirst: true`: các ô ký phía bệnh viện in trước (bên trái), ô người bệnh/người đại diện sau cùng. `signatures.plainTitles: true`: tên ô ký in đúng như đã ghi (không viết hoa toàn bộ, không đậm). `signatures.boldTitles: true`: tên ô ký in đậm, giữ chữ thường như đã ghi (bản giấy QĐ-VHTT-BM02, BM10).
  - `signatures.patientHint`: ghi chú dưới tên ô ký của người bệnh/người đại diện (mặc định "(Ký, ghi rõ họ tên)"). Ở mọi ghi chú dưới tên ô ký (`patientHint`, `hospitalHint`, `hint` của bước), dòng bắt đầu bằng dấu `!` in màu đỏ (dấu `!` không in), như dòng "(đã đối chiếu thông tin trên giấy tờ tùy thân)" của bản giấy TTNB.
  - `signatures.centerDate: true`: dòng "địa danh, ngày … tháng … năm …" canh giữa, chữ đứng (mặc định canh phải, chữ nghiêng).
  - `signatures.paperHints: true`: ghi chú dưới tên ô ký in cỡ 11 (mặc định cỡ 10) và giữ nguyên sau khi nhân viên xác nhận; dòng "Đã ký, xác nhận bằng tài khoản" in dưới họ tên. Mặc định ghi chú của ô ký bệnh viện được thay bằng trạng thái xác nhận.
  - Thẻ *Cấu hình ký* giữ nguyên `hospitalFirst`, `plainTitles`, `patientHint`, `centerDate`, `paperHints`, `boldTitles`, `place` và `signer` của các phần khi lưu (chỉ sửa được trong JSON); xóa một bước đang in ở cuối một phần thì phần đó bỏ `signer` (bước đó không còn).
  - Tiêu đề: dòng nằm trọn trong ngoặc, ví dụ "(Về chế độ thanh toán …)", là dòng phụ: không viết hoa, in nghiêng; tiếng Việt đậm cỡ 12, tiếng Anh xanh không đậm cỡ 11.
- **Song ngữ:** tiếng Anh ghi trong ngoặc ("Có (Yes)") hoặc sau dấu "/" đến hết dòng như bản giấy ("Ngày sinh/ Date of birth", "Nam/Male"); phần tiếng Anh in xanh, nghiêng trên PDF và màn hình. Dấu "/" giữa hai chữ tiếng Việt ("người bệnh/người nhà"), trong đường dẫn hay mã ("QT-KNGT/BM02") không tách. Chữ viết tắt tiếng Việt CCCD, CMND, BHYT, BHXH tính là tiếng Việt, nên "(theo CCCD)" giữ màu đen.
- Định nghĩa trả về và lưu chỉ gồm các thuộc tính trên. Trước bản này JSON lưu còn chép thừa danh sách `inputBlocks`; nay bỏ, và nếu gửi lên thì bị bỏ qua.
- `signatures` (không bắt buộc): `patient`, `representative`, `hospital`, `hospitalHint` thay nhãn khối chữ ký (tối đa 500 ký tự). `decision`: `"required"` (mặc định, người bệnh phải chọn đồng ý/từ chối khi ký) hoặc `"none"` (chỉ ký xác nhận, ví dụ phiếu khai thông tin, phiếu nhận định; không có dòng ý kiến trên PDF và `decision` của phiếu để trống). `decisionLabel`, `agreeLabel`, `refuseLabel` thay câu hỏi và nhãn mặc định ("Ý kiến của người bệnh", "Đồng ý", "Từ chối") trên máy tính bảng và PDF; giá trị lưu vẫn là `Agreed`/`Refused`. `steps` (tối đa 5): các **bước xác nhận trung gian theo vai trò** `[{ "key", "roleCode", "label", "hint"? }]`, làm lần lượt sau khi người bệnh ký và trước bước xác nhận cuối (vai trò của mẫu, nhãn `hospital`); vai trò phải tồn tại khi lưu/phát hành phiên bản. Ví dụ BM10: nhân viên hướng dẫn (`RECEPTIONIST`) → điều dưỡng (`NURSE`) → bác sĩ xác nhận cuối.
- **Bản tiếng Anh (quyết định 104):** `english` (gốc định nghĩa) là định nghĩa đầy đủ thứ hai, ghi `"language": "en"`, không lồng bản khác. Máy chủ kiểm tra bản này như một mẫu và **cùng cấu trúc** với bản tiếng Việt: cùng thứ tự trường, tên, kiểu, `required`, giới hạn, `pattern`, `prefill`, giá trị lựa chọn và `mark`, `visibleWhen`; cùng `patientLines` (thông tin, trường, `other`, `indent`); cùng cách ký (ý kiến, `steps`, lời xác nhận bắt buộc, `signer` của các phần). Chỉ chữ được khác. Dữ liệu phiếu kiểm tra theo bản tiếng Việt. PDF in bản tiếng Việt rồi bản tiếng Anh (trang mới), phần hệ thống tự in của bản tiếng Anh bằng tiếng Anh. `language` chỉ nhận `vi`/`en`.
- **Chọn bản in theo câu trả lời (quyết định 107):** `languageBy: { key, english }` (gốc bản tiếng Việt, cần `english`): `key` là câu hỏi `choice` (không phải `signerChoice`), `english` là các giá trị lựa chọn dùng bản tiếng Anh. Phiếu trả lời giá trị trong `english` thì PDF chỉ in bản tiếng Anh, giá trị khác thì chỉ bản tiếng Việt, chưa trả lời thì cả hai; màn hình lập phiếu, kiosk, màn hình ký tự chuyển ngôn ngữ theo câu trả lời. `QT-KNGT-BM03` không dùng tùy chọn này nữa (quyết định 171). Quyết định 112: giao diện hiển thị mỗi lựa chọn của câu `key` bằng ngôn ngữ mà nó dẫn tới, ở cả hai bản (giá trị trong `english` lấy nhãn bản tiếng Anh, giá trị khác lấy nhãn bản tiếng Việt); định nghĩa trả về, lưu và PDF giữ nguyên chữ của từng bản.
- `signerChoice: true` (câu hỏi chọn một, quyết định 105): **người ký chọn khi ký**. Lưu nháp, trình ký không kiểm tra và bỏ giá trị gửi lên; `POST …/patient-signature` nhận `choices: { "<tên trường>": "<giá trị>" }`, ký cả bộ nhận `choices: { "<mã phiếu>": { … } }`. Thiếu câu bắt buộc hoặc giá trị không có trong lựa chọn: 400 `consent_forms.signer_choice_required` kèm lỗi theo tên trường. Lựa chọn ghép vào nội dung phiếu và in PDF. Câu này không có `visibleWhen`/`valueFrom`, không trường nào dựa vào nó; kiosk hỏi như câu thường.
- `patientTitle` (cùng `patientLines`): tên phần in phía trên các dòng thông tin người bệnh. `signatures.place` (1–100 ký tự): địa danh của dòng ngày tháng, thay địa danh trong cài đặt bệnh viện. `layout: "start"` (chỉ cho đoạn văn `heading`): tiêu đề in đậm, canh trái, giữ chữ thường.
- Mẫu thật của bệnh viện: `QT-KNGT-BM03` (quyết định 104, 203) và `40-BV2` (quyết định 202, 204), xem [mẫu phiếu](mau-phieu.md), nằm trong mã nguồn (`Consent.Application/ConsentTemplates/Defaults/*.json`). Bốn mẫu trước (`QT-KNGT-BM02`, `TTNB-NGOAITRU`, `QT-KNGT-BM10`, `TUVAN-CONGTT`) chuyển sang `backend/tests/SampleTemplates`. Khi khởi động với `Seed:Enabled`, mẫu nào chưa có (theo mã) thì được tạo: ở trạng thái **nháp** để quản trị viên duyệt rồi phát hành, hoặc **phát hành sẵn** khi bật `Seed:DemoData`. Mẫu đã có không bị ghi đè. Ba mẫu đề xuất cũ (CK-01, TT-01, TN-01) nay chỉ dùng trong kiểm thử (`backend/tests/SampleTemplates`).

## 6c. Phiếu đồng thuận (`/api/v1/consent-forms`)

**Phạm vi khoa:** người dùng chỉ thấy phiếu **của khoa mình** hoặc **do mình lập**, trừ khi có quyền `scope.all_departments`. Phiếu ngoài phạm vi trả `404` (không tiết lộ phiếu có tồn tại).

**Vòng đời:** `Draft` (nháp) → `PendingSignature` (chờ ký: người bệnh ký tay, rồi phía bệnh viện xác nhận) → `Completed` (hoàn tất, phiếu bị khóa) → `Revoked` (thu hồi). `Draft`/`PendingSignature` → `Cancelled` (hủy, bắt buộc lý do). Chuyển trạng thái sai quy tắc → `409 consent_forms.invalid_status` kèm thông báo tiếng Việt (ví dụ "Chỉ trình ký được phiếu nháp.").

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/consent-forms?status=&stage=&inpatient=&templateId=&patientId=&departmentId=&from=&to=&keyword=&page=1&pageSize=20` | `consents.read` | Tìm kiếm, phân trang ở máy chủ, mới nhất trước. `from`/`to` là ngày lập (`yyyy-MM-dd`, giờ Việt Nam, gồm cả ngày `to`). `keyword`: số phiếu, họ tên người bệnh (không phân biệt hoa thường, dấu; mỗi chữ của từ khóa phải có trong họ tên, không cần liền nhau, thứ tự nào cũng được, xét tối đa 6 chữ, quyết định 116), mã người bệnh, hoặc số CCCD đủ 12 chữ số (khớp chính xác qua chỉ mục mù, quyết định 110). Gạch nối, gạch ngang và dấu trừ khác `-` (U+2010–U+2015, U+2212, U+FE63, U+FF0D) trong `keyword` được đọc như `-`: số phiếu chép từ dòng "Ký chung một lần cho N phiếu: …" của PDF (in bằng gạch nối không ngắt dòng U+2011, quyết định 130) vẫn tìm ra phiếu. `stage` (quyết định 117): `AwaitingPatient` là phiếu chờ ký mà người bệnh (người đại diện) chưa ký, `AwaitingHospital` là phiếu chờ ký mà người bệnh đã ký xong, chờ bệnh viện ký xác nhận (bước trung gian hoặc xác nhận cuối). `inpatient` (quyết định 202): `true` chỉ giấy cam kết nhập viện nội trú (mẫu `40-BV2`), `false` mọi phiếu khác, bỏ trống là tất cả. Mỗi dòng có `awaitingHospital` (`true` với phiếu chờ bệnh viện ký xác nhận) |
| GET | `/api/v1/consent-forms/{id}` | `consents.read` | Chi tiết phiếu, kèm định nghĩa của **đúng phiên bản mẫu** đã dùng, dữ liệu, điểm, các mục còn thiếu (`issues`) và thao tác được phép (`actions`); ghi nhật ký `ConsentForms.Viewed` |
| GET | `/api/v1/consent-forms/{id}/pdf` | `consents.read` | File PDF khổ A4 (`application/pdf`, tên `PDT-2026-000001.pdf`). Phiếu chưa hoàn tất: bản xem trước dựng lại mỗi lần, có dòng **"BẢN XEM TRƯỚC – CHƯA CÓ CHỮ KÝ"**. Phiếu hoàn tất/thu hồi: trả **đúng file đã lưu lúc hoàn tất**, sau khi kiểm tra SHA-256 (file mất, hỏng hoặc bị sửa → `409 consent_forms.signed_pdf_unavailable`). Ghi nhật ký `ConsentForms.PdfViewed` |
| GET | `/api/v1/consent-forms/{id}/copy-info` | `consents.read` | Quyết định 197: thông tin của phiếu cho khung **Chép thông tin** trên danh sách phiếu: `{ id, formNo, status, templateName, definition, data, scores, patient, representative, citizenIdIssueDate }`. `data` chỉ gồm các trường đang hiển thị, như bản in; `patient` là thông tin trên phiếu, riêng `patientCode` theo hồ sơ hiện nay; `citizenIdIssueDate` chỉ có khi người dùng có `patients.read` và số CCCD của hồ sơ vẫn là số trên phiếu. Phạm vi khoa như xem phiếu (ngoài phạm vi → `404`). Mỗi lần gọi ghi nhật ký `ConsentForms.CopyOpened` |
| POST | `/api/v1/consent-forms` | `consents.create` | Lập phiếu nháp `{ patientId, templateId, departmentId?, replacesFormId? }` → `201`. Dùng **phiên bản đang phát hành** của mẫu (mẫu chưa phát hành, ngừng dùng hoặc không dùng cho khoa → `400` ở trường `templateId`); điền sẵn các trường có `prefill`. **Kế thừa phiếu lần trước** (quyết định 27, quản trị đặt số ngày): nếu người bệnh có phiếu **đã hoàn tất** cùng mẫu, **cùng khoa**, trong số ngày đó, phiếu mới điền sẵn câu trả lời của phiếu gần nhất (chuẩn hóa theo phiên bản mẫu hiện hành; trường tự điền vẫn lấy theo hồ sơ; không kế thừa ý kiến, lời xác nhận, chữ ký), `notices` của phản hồi có câu "Đã điền sẵn theo phiếu … (hoàn tất dd/MM/yyyy): kiểm tra lại trước khi trình ký" và nhật ký ghi `ConsentForms.Inherited`. `departmentId` mặc định là khoa chính của người dùng; người lập chọn được **mọi khoa đang hoạt động** (quyết định 19: khoa điều trị người bệnh, nơi nhân viên sẽ xác nhận), khoa không tồn tại hoặc ngừng dùng → `400` ở trường `departmentId`. Người lập vẫn thấy phiếu mình lập; nhân viên khoa được chọn thấy phiếu để xác nhận |
| PUT | `/api/v1/consent-forms/{id}` | `consents.create` | Lưu nháp `{ data, signerKind, representativeId }`. Chưa bắt buộc đầy đủ; các mục còn thiếu trả về trong `issues`. Chỉ phiếu nháp |
| POST | `/api/v1/consent-forms/{id}/submit` | `consents.create` | Trình ký: kiểm tra đầy đủ theo định nghĩa mẫu (thiếu → `400 consent_forms.incomplete` kèm `errors` theo từng trường), bỏ giá trị của trường đang ẩn, **đóng băng** thông tin người bệnh và người ký (sửa hồ sơ sau đó không làm đổi phiếu) |
| POST | `/api/v1/consent-forms/{id}/return-to-draft` | `consents.create` | Trả phiếu đang chờ ký về nháp để sửa (bỏ thông tin đã đóng băng) |
| POST | `/api/v1/consent-forms/{id}/cancel` | `consents.create` | Hủy phiếu nháp hoặc chờ ký `{ "reason": "…" }` (5–500 ký tự) |
| POST | `/api/v1/consent-forms/{id}/signing-session` | `consents.create` | Mở phiên ký trên máy tính bảng → `{ token, expiresAtUtc, fingerprint }` (mặc định 30 phút; `fingerprint`: câu đồng ý lấy dấu vân tay khi phiên ký này điểm chỉ được, còn lại `null`, quyết định 132, xem **Điểm chỉ ở chế độ ký** bên dưới). Chỉ cho phiếu chờ ký mà người bệnh chưa ký; mở phiên mới thì phiên cũ hết hiệu lực. Ghi nhật ký `ConsentForms.SigningStarted` |
| POST | `/api/v1/consent-forms/{id}/patient-signature` | **Token phiên ký** | Người bệnh/người đại diện ký: `{ "decision": "Agreed" \| "Refused", "image": "<PNG Base64>" }` → `{ decision, signedAtUtc }`. Người bệnh điểm chỉ thay chữ ký (quyết định 132): gửi `fingerprint` thay cho `image`, xem **Điểm chỉ ở chế độ ký** bên dưới. Mẫu có `signatures.decision = "none"` thì bỏ `decision` (gửi kèm cũng bị bỏ qua, kết quả `decision = null`); mẫu khác thiếu `decision` → `400` ở trường `decision`. `statement` (tùy chọn, tối đa 300 ký tự): lời xác nhận của người ký khi mẫu có `signatures.statement` (`{ label?, required?, suggestions?[] }`, tối đa 8 câu gợi ý); mẫu bắt buộc mà thiếu → `400` ở trường `statement`; mẫu không có ô này thì bỏ qua. Lời xác nhận lưu cùng chữ ký (`signatures[].statement` ở chi tiết phiếu) và in trên PDF ngay trên chữ ký. Xem mục "Ký tay" bên dưới. Ghi nhật ký `ConsentForms.PatientSigned` |
| POST | `/api/v1/consent-forms/{id}/confirm-step` | `consents.sign` + vai trò của bước | Xác nhận bước trung gian đang chờ `{ "stepKey": "nurse", "image": "<PNG Base64>" }` → chi tiết phiếu. `image` là chữ ký tay của nhân viên (quyết định 17), kiểm tra như chữ ký người bệnh: thiếu hoặc sai định dạng → `400` ở trường `image`, khung ký trống → `422 consent_forms.signature_blank`. Người bệnh chưa ký, bước đã xác nhận hoặc chưa đến lượt → `409 consent_forms.invalid_status`; sai vai trò → `403 consent_forms.signer_role_required`; mã bước không có trong mẫu → `400` ở trường `stepKey`; tài khoản đã xác nhận một bước khác trên phiếu → `422 consent_forms.same_confirmer`. Ghi nhật ký `ConsentForms.StepConfirmed` |
| POST | `/api/v1/consent-forms/{id}/complete` | `consents.sign` + vai trò theo mẫu | Phía bệnh viện xác nhận bằng tài khoản kèm chữ ký tay `{ "image": "<PNG Base64>" }` → phiếu `Completed`; ảnh chữ ký in vào ô của nhân viên trên PDF đã ký. Lỗi ảnh như ở `confirm-step`. Người bệnh chưa ký hoặc còn bước trung gian chưa xác nhận → `409`; người đã xác nhận một bước trên phiếu → `422 consent_forms.same_confirmer`; không có vai trò xác nhận của mẫu → `403 consent_forms.signer_role_required`. **Khi quản trị đang bật gắn lượt tiếp nhận** (Cấu hình hệ thống; quyết định 25) gửi kèm `"encounterNo"` và `"encounterDate": "yyyy-MM-dd"` (ngày tiếp nhận của lượt đã chọn): thiếu, hoặc máy chủ tra lại HIS ngày đó (cùng cách tra như danh sách lượt bên dưới) không thấy lượt của đúng người bệnh → `400` (trường `encounterNo`); HIS lỗi → `422 consent_forms.encounters_unavailable`. Hồ sơ người bệnh chưa có mã y tế thì nhận mã người bệnh trên HIS của lượt đã chọn khi lượt đó là lượt duy nhất đã gắn vào các phiếu hoàn tất của hồ sơ (cùng số tiếp nhận, cùng ngày; hồ sơ còn phiếu gắn lượt khác thì trang Xuất PDF tra lại mọi lượt rồi mới điền), lưu riêng sau khi phiếu đã lưu (quyết định 127; không ghi đè mã đã có, không điền mã đã thuộc hồ sơ khác; hồ sơ vừa được cập nhật cùng lúc thì bỏ qua lần điền, phiếu vẫn hoàn tất; nhật ký `Patients.CodeFilledFromHis`); PDF đã ký giữ thông tin người bệnh lúc trình ký. Ghi nhật ký `ConsentForms.Completed` (kèm SHA-256 và số tiếp nhận) |
| GET | `/api/v1/consent-forms/{id}/encounters?from=&to=` | `consents.sign` | **Lượt tiếp nhận** của người bệnh của phiếu để chọn khi ký hoàn tất (quyết định 25): mặc định hôm nay (giờ bệnh viện), hoặc `from`–`to` (`yyyy-MM-dd`, tối đa 366 ngày) → `{ from, to, items: [{ encounterNo, receivedAt, place, receivedBy, forms: [{ id, formNo, templateName, status }] }] }`, mới nhất trước; `forms` là các phiếu của người bệnh đã gắn vào lượt đó. Tra HIS theo mã y tế trong hồ sơ; hồ sơ chưa có mã y tế, hoặc tra theo mã không thấy lượt nào trong khoảng ngày, thì tra theo số CCCD (quyết định 125; mỗi lần gọi API thông tin người bệnh một khóa, lần tra theo mã lỗi thì báo lỗi, không tra theo CCCD). Theo mã và CCCD vẫn không thấy (hoặc hồ sơ không có cả hai) thì tra theo họ tên và năm sinh trong hồ sơ (quyết định 126): có lượt cùng họ tên, năm sinh thì `suggestedByName: true` và mỗi lượt có `hisPatient: { patientCode, fullName, birthYear }` (người bệnh trên HIS, `patientCode` có thể `null`) để nhân viên đối chiếu; các trường hợp khác `suggestedByName: false`, `hisPatient: null`. API thông tin người bệnh chưa tra được theo họ tên (`501`, hoặc `400` của bản cũ) thì coi như không có lượt; tra theo họ tên lỗi → `422 consent_forms.encounters_unavailable`. Ký hoàn tất bằng lượt gợi ý: nhật ký `ConsentForms.Completed` có thêm `"encounterSuggestedByName": true`. Quản trị đang tắt gắn lượt tiếp nhận (Cấu hình hệ thống) → `422 consent_forms.encounters_disabled` (giao diện hiểu là không cần chọn lượt); HIS lỗi/quá thời gian → `422 consent_forms.encounters_unavailable`; hồ sơ không có cả mã y tế lẫn CCCD và không có gợi ý theo họ tên → `422 consent_forms.encounters_no_patient_key`; khoảng ngày sai → `400` (trường `from`) |
| GET | `/api/v1/consent-forms/bundles/{bundleId}/encounters?from=&to=` | `consents.sign` | Như trên, cho người bệnh của bộ phiếu (dùng khi "Xác nhận cả bộ") |
| POST | `/api/v1/consent-forms/{id}/revoke` | `consents.revoke` | Thu hồi phiếu đã hoàn tất `{ "reason": "…" }` (5–500 ký tự). Ghi nhật ký `ConsentForms.Revoked` |
| POST | `/api/v1/consent-forms/bundle` | `consents.create` | **Lập bộ phiếu** (quyết định 23): `{ "patientId", "templateIds": [ … ], "departmentId"? }` (2–10 mẫu khác nhau) → `201` bộ phiếu (xem dưới). Tạo mọi phiếu nháp cùng `bundleId`, điền sẵn từ hồ sơ và kế thừa phiếu lần trước như lập lẻ (phiếu nào được kế thừa thì `notices` có một dòng bắt đầu bằng số phiếu đó); mẫu nào không hợp lệ thì không tạo phiếu nào (`400` ở trường `templateIds`) |
| GET | `/api/v1/consent-forms/bundles/{bundleId}` | `consents.read` | Bộ phiếu: `{ bundleId, patientId, patientName, forms: [{ id, formNo, status, templateId, templateCode, templateName, patientSigned, requiresDecision, nextStepLabel, actions, patientSignatureMethod }], canStartSigning, canConfirm, notices }`. `patientSignatureMethod`: người bệnh (người đại diện) ký tay (`Handwritten`) hay điểm chỉ tại kiosk (`Fingerprint`, quyết định 130), `null` khi chưa ký; thanh bộ phiếu trên trang phiếu ghi "Người bệnh đã ký" hay "Người bệnh đã điểm chỉ". Chỉ gồm phiếu trong phạm vi người dùng; không có phiếu nào → `404 consent_forms.bundle_not_found` |
| POST | `/api/v1/consent-forms/bundles/{bundleId}/signing-session` | `consents.create` | Một phiên ký cho mọi phiếu của bộ đang chờ người bệnh ký → `{ token, expiresAtUtc, formIds, fingerprint }` (`fingerprint` như phiên ký một phiếu, quyết định 132). Không có phiếu chờ ký → `409`; các phiếu khác người ký (người bệnh và người đại diện, hoặc hai người đại diện) → `422 consent_forms.bundle_mixed_signers` |
| POST | `/api/v1/consent-forms/{id}/remote-signing` | `consents.create` | **Mã QR ký trên điện thoại riêng của người bệnh** (quyết định 32): mở phiên ký mới cho phiếu (phiên cũ, mã cũ hết hiệu lực) → `{ id, code, expiresAtUtc, formIds }`. `code` (22 ký tự, 128 bit ngẫu nhiên) chỉ trả **một lần** để dựng mã QR `https://<địa chỉ phần mềm>/ky-tu-xa#<code>`; máy chủ chỉ lưu SHA-256. Mã phải được mở trong 15 phút. Phiếu không chờ người bệnh ký → `409`. Ghi nhật ký `ConsentForms.RemoteSigningCreated` |
| POST | `/api/v1/consent-forms/bundles/{bundleId}/remote-signing` | `consents.create` | Như trên, một mã cho mọi phiếu của bộ đang chờ người bệnh ký (ký một lần cho cả bộ); khác người ký → `422 consent_forms.bundle_mixed_signers` |
| GET | `/api/v1/remote-signing/{id}` | `consents.read` | Trạng thái mã để màn hình nhân viên theo dõi: `{ id, state, expiresAtUtc, openedAtUtc, signedAtUtc }`, `state`: `Waiting` (chờ quét), `Opened` (đã mở trên điện thoại), `Signed`, `Expired`, `Cancelled`, `Locked` (sai ngày sinh 5 lần), `Superseded` (đã mở phiên ký khác). Chỉ khi người dùng xem được các phiếu của mã (ngoài phạm vi → `404`) |
| POST | `/api/v1/remote-signing/{id}/cancel` | `consents.create` | Hủy mã và đóng phiên ký của mã: điện thoại đã mở mã cũng không ký được nữa → trạng thái mới. Ghi nhật ký `ConsentForms.RemoteSigningCancelled` |
| POST | `/api/v1/remote-signing/claim` | **Không cần đăng nhập**, giới hạn tần suất theo IP | Điện thoại người bệnh mở mã. Lần đầu `{ code, dateOfBirth: "yyyy-MM-dd" }` (ngày sinh của người bệnh, kể cả khi người đại diện ký): đúng → `{ token, expiresAtUtc, deviceKey, bundleId, forms }`; `deviceKey` gắn mã với điện thoại này (máy chủ lưu SHA-256), máy khác mở → `409 remote_signing.opened_elsewhere`. Tải lại trang: `{ code, deviceKey }` (không cần ngày sinh, trong 60 phút kể từ lúc mở). Sai ngày sinh → `422 remote_signing.wrong_birth_date` kèm `remainingAttempts`; sai 5 lần → `422 remote_signing.locked`, mã bị hủy. Mã sai, hết hạn, đã hủy, đã có phiên khác → cùng một câu trả lời `404 remote_signing.invalid`; đã ký xong → `409 remote_signing.already_signed`. `token` là token phiên ký như ở `signing-session` (chỉ dùng cho `patient-signature` hoặc `signing-bundle/patient-signature`); `forms` là chi tiết phiếu để đọc, đã che số CCCD, số điện thoại và bỏ thông tin nội bộ (người lập, các bước xác nhận, lưu ý). Ghi nhật ký `ConsentForms.RemoteSigningOpened` (kèm IP, trình duyệt của điện thoại) hoặc `ConsentForms.RemoteSigningFailed` |
| POST | `/api/v1/consent-forms/signing-bundle/patient-signature` | **Token phiên ký của bộ** | Người bệnh ký **một lần cho cả bộ** (phương án b): `{ "image": "<PNG Base64>", "statement"?: "…", "decisions": { "<mã phiếu>": "Agreed" \| "Refused" } }` (điểm chỉ: `fingerprint` thay cho `image`, quyết định 132). Phiếu nào hỏi Đồng ý/Không đồng ý thì phải có quyết định (thiếu → `400` ở trường `decisions`); lời xác nhận bắt buộc nếu có phiếu bắt buộc. Kiểm tra hết rồi mới ghi: mọi phiếu cùng ảnh chữ ký, cùng lời xác nhận, cùng thời điểm ký → `{ signedAtUtc, forms: [{ id, formNo, decision }] }`. Nhật ký `ConsentForms.PatientSigned` của từng phiếu ghi `bundle` và `signedTogether` (các số phiếu ký cùng) |
| POST | `/api/v1/consent-forms/bundles/{bundleId}/confirm` | `consents.sign` | Nhân viên **xác nhận một lần** các phiếu trong bộ đang đến lượt mình (bước trung gian đúng vai trò, hoặc xác nhận cuối): `{ "useSpecimen": true }` hoặc `{ "image": "<PNG Base64>" }` → `{ confirmed: [{ id, formNo, action: "step" \| "completed", label }], failed: [{ id, formNo, message }] }`. Mỗi phiếu xử lý và lưu riêng. Không phiếu nào đến lượt → `422 consent_forms.bundle_nothing_to_confirm`. Khi quản trị đang bật gắn lượt tiếp nhận và có phiếu được hoàn tất: gửi kèm `encounterNo`, `encounterDate` như ở `complete`; lượt được kiểm tra **một lần trước khi ghi**, sai thì không phiếu nào bị đổi; lượt chỉ gắn vào các phiếu hoàn tất trong lần này (bước trung gian không cần); hồ sơ chưa có mã y tế thì nhận mã trên HIS của lượt như ở `complete` (cùng điều kiện, một lần cho cả bộ sau khi các phiếu đã lưu; quyết định 127) |

- `signerKind`: `Patient` (người bệnh tự ký) hoặc `Representative` (người đại diện ký thay; `representativeId` phải thuộc hồ sơ người bệnh).
- `data`: đối tượng `{ "tênTrường": giá trị }`. Giá trị là chuỗi (`text`, `date`, `datetime`, `choice`), mảng chuỗi (`multiChoice`), `true` (`confirm`) hoặc mảng dòng `[{ "cột": "…" }]` (`repeater`). Trường không có trong định nghĩa bị bỏ qua; nội dung tối đa 100.000 ký tự.
- `scores`: `{ "tênTrườngĐiểm": { "total": 45, "levelCode": "high", "levelLabel": "Nguy cơ cao" } }` (`total = null` khi chưa trả lời đủ câu).
- Số phiếu `PDT-<năm>-<6 chữ số>` lấy từ sequence của SQL Server, không trùng kể cả khi nhiều người lập cùng lúc.
- Nội dung phiếu (`data`) và thông tin đóng băng có dữ liệu cá nhân nên được **mã hóa AES-256-GCM** trong CSDL; nhật ký audit che các giá trị này (`***`).
- Tên đơn vị in trên PDF lấy từ cấu hình `Hospital:ParentAgency`, `Hospital:Name`, `Hospital:Place` (**đang để giá trị mẫu, chờ bệnh viện cung cấp**).
- Chi tiết phiếu có `encounter` (quyết định 25; rỗng khi chưa gắn): `{ encounterNo, receivedAt, place, receivedBy }`, `receivedAt` kèm múi giờ `+07:00`. Chân mỗi trang PDF đã ký in "Số tiếp nhận: … · HH:mm dd/MM/yyyy · nơi tiếp nhận · Người tiếp nhận: …" để đối soát.
- Chi tiết phiếu có `bundleId` (rỗng với phiếu lập lẻ). Phiếu ký chung một lần trong bộ in dưới chữ ký người bệnh: "Ký chung một lần cho N phiếu: PDT-…, …" (người bệnh điểm chỉ: "Điểm chỉ chung một lần cho N phiếu: PDT-…, …", quyết định 130, 132). Dòng này chỉ xuống dòng ở dấu cách, không cắt đôi một số phiếu khi ô ký hẹp: trên PDF, gạch nối trong số phiếu in bằng gạch nối không ngắt dòng (U+2011); số phiếu ở API, nhật ký và giao diện giữ nguyên.
- Phiếu nháp lập có kế thừa phiếu lần trước luôn có lưu ý "Đã điền sẵn theo phiếu …" trong `notices` (cả khi mở lại, tải lại trang) đến khi trình ký; bộ phiếu (`GET bundles/{bundleId}`) có thêm một dòng bắt đầu bằng số phiếu cho mỗi phiếu nháp như vậy.
- Chi tiết phiếu có thêm `decision` (`Agreed`/`Refused`; `null` khi mẫu chỉ ký xác nhận), `steps` (`key`, `label`, `roleCode`, `roleName`, `isNext`, `confirmation`), `signatures` (`role`: `Patient`/`Representative`/`Staff` (bước trung gian, kèm `stepKey`)/`Hospital`; `method`: `Handwritten`/`AccountConfirmation`/`Fingerprint` (người bệnh điểm chỉ tại kiosk, quyết định 130, mục 6g, hoặc ở chế độ ký trên máy của nhân viên, quyết định 132); `signerName`, `signerTitle`, `signedAtUtc`; `finger` (tên ngón, ví dụ `RightIndex`) và `fingerprintConsentVersion` (phiên bản câu đồng ý, ví dụ `"1"`) chỉ có giá trị khi `method` là `Fingerprint`, còn lại là `null`; **không kèm ảnh chữ ký hay ảnh dấu vân tay**), `signedPdfSha256`, `replacesForm`/`replacedBy` (`{ id, formNo }`) và `actions`: `canEdit`, `canSubmit`, `canReturnToDraft`, `canCancel`, `canStartSigning`, `canConfirmStep`, `canConfirm`, `canRevoke`, `canReplace`; `notices`: danh sách thông báo cho người lập phiếu khi phiếu còn là nháp (ví dụ: hồ sơ người bệnh còn số thẻ BHYT mã cũ 15 ký tự), rỗng khi không có hoặc phiếu đã trình ký.

**Ký tay trên máy tính bảng (quyết định 10, 11)**

1. **Mở phiên ký:** nhân viên gọi `signing-session`, nhận **token phiên ký**. Token này có đối tượng nhận (`aud`) riêng:
   - Chỉ dùng được ở `patient-signature`, cho đúng phiếu và đúng phiên ghi trong token.
   - Token của bộ phiếu (`bundles/{bundleId}/signing-session`) liệt kê nhiều phiếu (claim `sign_form` dạng mảng) và chỉ dùng được ở `signing-bundle/patient-signature`; gửi vào `patient-signature` của một phiếu → `403`.
   - Mọi API khác từ chối token này (`401`); ngược lại, `patient-signature` không nhận token đăng nhập thường (`401`).
   - Giao diện đóng phiên đăng nhập của nhân viên trên máy ngay sau khi lấy token. Người bệnh cầm máy không làm được gì khác; muốn thoát chế độ ký phải đăng nhập lại.
2. **Người bệnh ký** (`patient-signature`): mỗi phiên chỉ ký được một lần (ký lại → `409`). Người ký là người đã chọn khi soạn phiếu (người bệnh, hoặc người đại diện) và đã đóng băng khi trình ký.
3. **Ảnh chữ ký:**
   - Yêu cầu: PNG 8 bit không xen kẽ (đúng loại trình duyệt xuất ra), tối đa 512 KB và 3.000×1.500 điểm ảnh.
   - Máy chủ tự giải mã ảnh. Sai định dạng hoặc quá lớn → `400` (trường `image`); khung trống hoặc nét quá ngắn → `422 consent_forms.signature_blank`.
   - Ảnh được cắt sát nét ký và mã hóa lại thành PNG xám; mọi dữ liệu kèm theo trong file gốc bị bỏ.
   - Ảnh được lưu **mã hóa** và không có API trả ảnh riêng: chỉ xem được trong PDF, tức là cần quyền xem phiếu.
4. **Hoàn tất** (`complete`):
   - Người xác nhận phải có **vai trò ghi trong mẫu** (`hospitalSignerRoleCode`).
   - Máy chủ dựng PDF bản cuối: ảnh chữ ký, Đồng ý/Từ chối, người đại diện (nếu có), họ tên, chức danh và thời điểm xác nhận.
   - File PDF được lưu (mã hóa) trong thư mục `Storage:DocumentsPath` kèm SHA-256. Phiếu bị khóa.
5. **Thu hồi rồi lập phiếu thay thế:** `POST /consent-forms` với `replacesFormId` của phiếu đã thu hồi (cùng người bệnh, cùng mẫu; mỗi phiếu chỉ có một phiếu thay thế, lập lần hai → `409 consent_forms.already_replaced`). Nội dung phiếu cũ được chép sang (chuẩn hóa theo phiên bản mẫu đang phát hành).

**Điểm chỉ ở chế độ ký trên máy của nhân viên (quyết định 132)**

Tắt sẵn. Bật bằng biến môi trường `SigningMode__Fingerprint__Enabled=true` của API (trien-khai mục 5.57): **công tắc riêng**, không phụ thuộc công tắc của kiosk (`Kiosk__Fingerprint__Enabled`, mục 6g); mỗi công tắc chỉ nhận `true` hoặc `false`, giá trị khác làm API dừng khi khởi động. Người bệnh điểm chỉ thay chữ ký ngay trên máy tính Windows của nhân viên đã cài chương trình điểm chỉ và cắm máy đọc vân tay (mục 6g1; trien-khai mục 9c). Thiết kế và mô hình đe dọa: [kien-truc.md](kien-truc.md) ADR-031. Dùng lại câu đồng ý, quy tắc ảnh, cách lưu và cách in của điểm chỉ tại kiosk (mục 6g).

- **Phiên ký nào điểm chỉ được:** chỉ phiên ký nhân viên mở trên máy của mình (`signing-session`, `bundles/{bundleId}/signing-session`): token của các phiên này có claim `sign_device: "true"`. Phiên ký người bệnh tự mở bằng mã QR trên điện thoại riêng (`remote-signing/claim`) không có claim này và **không bao giờ** điểm chỉ được, dù máy chủ đã bật.
- **Chỉ người bệnh tự ký:** phiếu do người đại diện ký thì ký tay (như kiosk). Câu trả lời mở phiên ký có `fingerprint: { consentVersion, consentTitle, consentParagraphs }` (cùng nội dung với `GET /api/v1/kiosk/config`, mục 6g) khi máy chủ đã bật **và** mọi phiếu của phiên do chính người bệnh ký; còn lại là `null`, giao diện không hiện nút **Điểm chỉ thay chữ ký**. Giao diện còn tự kiểm tra máy đang dùng (máy tính Windows, trình duyệt cho phép gọi `127.0.0.1`, chương trình điểm chỉ báo sẵn sàng) rồi mới hiện nút; không đủ thì màn hình ký như cũ, không gọi `127.0.0.1`.
- **Ký:** `patient-signature` và `signing-bundle/patient-signature` nhận `fingerprint: { "finger": "RightIndex", "consentVersion": "1", "image": "<PNG Base64>" }` và **không** gửi `image`; `finger`, `consentVersion`, `image` theo đúng quy tắc của kiosk (mục 6g). `decision`/`decisions`, `statement`, `choices` như ký tay. Bộ phiếu: một lần lấy dấu ký mọi phiếu của bộ, cùng thời điểm. Kết quả như ký tay; chữ ký lưu `method: "Fingerprint"`, `finger`, `fingerprintConsentVersion`, ảnh lưu mã hóa; `kioskIdentity` của phiếu vẫn rỗng (phiếu không lập tại kiosk).

  Lỗi riêng của điểm chỉ, theo thứ tự máy chủ kiểm tra (sau khi kiểm tra token phiên ký; không lỗi nào ghi chữ ký, phiên ký vẫn dùng được để ký tay):

  | Thứ tự | Trường hợp | HTTP | `code` | Trường và thông báo |
  |---|---|---|---|---|
  | 1 | Gửi cả `image` (chữ ký tay) lẫn `fingerprint` | `400` | `validation` | `image`: "Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai." |
  | 2 | Máy chủ chưa bật, hoặc phiên ký mở bằng mã QR trên điện thoại của người bệnh | `422` | `consent_forms.fingerprint_disabled` | "Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay." |
  | 3 | Phiếu (hoặc một phiếu của bộ) do người đại diện ký | `422` | `consent_forms.fingerprint_patient_only` | "Chỉ người bệnh tự ký mới điểm chỉ được. Người đại diện vui lòng ký tay." |
  | 4 | `finger` không hợp lệ | `400` | `validation` | `fingerprint.finger`: "Ngón tay không hợp lệ." |
  | 5 | `consentVersion` khác phiên bản đang dùng | `422` | `consent_forms.fingerprint_consent_outdated` | "Nội dung đồng ý đã thay đổi. Vui lòng ký tay." |
  | 6 | Thiếu ảnh; ảnh không đúng định dạng, kích thước | `400` | `validation` | `fingerprint.image`: như kiosk (mục 6g) |
  | 7 | Ảnh trống hoặc gần như đen hết | `422` | `consent_forms.fingerprint_blank` | "Dấu vân tay chưa rõ. Vui lòng lấy dấu lại." |

  Bước 3–5 chạy sau khi nạp phiếu và kiểm tra trạng thái phiếu (phiếu đã ký, hết chờ ký trả lỗi như ký tay); bước 6–7 chạy sau kiểm tra quyết định, lời xác nhận, câu người ký chọn, đúng chỗ kiểm tra ảnh chữ ký tay. Giao diện xử lý: mã ở bước 2, 3, 5 thì bỏ điểm chỉ cho hết phiên ký, hiện thông báo của máy chủ và đưa người bệnh về khung ký tay; bước 7 thì ở lại bước lấy dấu; lỗi nào cũng xóa ảnh vừa lấy.
- **Nhật ký audit** (không bao giờ có ảnh): `ConsentForms.PatientSigned` thêm `"fingerprint": { "finger": "RightIndex", "consentVersion": "1" }` (ký một phiếu: `{ decision, signer, fingerprint }`; bộ phiếu: thêm sau `bundle`, `signedTogether`). Chữ ký tay ghi đúng như trước. Dòng tự động `Create` của chữ ký như điểm chỉ tại kiosk (mục 6g).
- **Chi tiết phiếu, PDF:** như điểm chỉ tại kiosk (mục 6g). Giao diện ghi "điểm chỉ (ngón trỏ phải)" cho cả hai nơi lấy dấu.

---

## 6d. Xuất dữ liệu (`/api/v1/exports`)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/exports/consent-forms/columns` | `exports.run` | Danh mục cột có thể chọn: `key`, `header` (tiếng Việt), `group`, `default`, `sensitive` |
| POST | `/api/v1/exports/consent-forms` | `exports.run` (+ `exports.sensitive` để xuất đầy đủ) | Xuất phiếu ra file, trả file ngay (`Content-Disposition: attachment`). Giới hạn 10 lần / phút / người dùng (`429`) |
| GET | `/api/v1/exports?page=1&pageSize=20` | `exports.run` | Lịch sử xuất của người dùng; người có `audit.read` thấy mọi lần xuất |

Body của `POST /exports/consent-forms`:

```json
{
  "format": "Xlsx",
  "filter": { "status": "Completed", "templateId": "…", "departmentId": "…", "from": "2026-11-01", "to": "2026-11-30" },
  "columns": ["formNo", "status", "patientName", "citizenId", "decision"],
  "includeContent": false,
  "includeSensitiveData": false
}
```

- `format`: `Xlsx` (Excel, Office Open XML) hoặc `Csv` (UTF-8 có BOM, phân cách dấu phẩy, CRLF). Chuỗi bắt đầu bằng `= + - @` được thêm dấu nháy đơn (chống chèn công thức).
- `filter`: theo **ngày lập** (giờ Việt Nam); người không có `scope.all_departments` chỉ xuất được phiếu các khoa của mình (khoa chính và khoa khác) và phiếu mình lập (`departmentId` không phải khoa của mình → `403 exports.department_forbidden`).
- `columns`: thứ tự trong file theo danh mục, không theo thứ tự gửi lên. Cột nhạy cảm (`citizenId`, `phoneNumber`, `representativeCitizenId`) **mặc định bị che** (`0790******12`); `includeSensitiveData: true` cần quyền `exports.sensitive` (không có → `403 exports.sensitive_forbidden`).
- `includeContent: true`: thêm mỗi trường của mẫu một cột (nhãn tiếng Việt từ định nghĩa mẫu; lựa chọn in nhãn; trường điểm có cột tổng và cột mức); bắt buộc lọc theo đúng một `templateId`. Trường tự điền số thẻ BHYT/số điện thoại bị che trừ khi xuất đầy đủ; bảng nhiều dòng chỉ ghi số dòng khi che.
- Lỗi: không có phiếu nào khớp → `422 exports.no_rows`; quá **100.000** phiếu → `422 exports.too_many_rows` (thu hẹp bộ lọc).
- Phản hồi có header `X-Export-Job-Id`, `X-Export-Row-Count`, `Cache-Control: no-store`. File Excel có trang "Thông tin xuất" (mã lần xuất, người xuất, bộ lọc, phạm vi, mức che dữ liệu).
- Mỗi lần xuất ghi `ExportJobs` (bộ lọc, cột, số dòng, kích thước, SHA-256 của file, thời gian) và audit `Exports.ConsentForms`. **File không được lưu trên máy chủ.**

Mục `GET /exports` trả `ExportJob`: `id`, `requestedAtUtc`, `requestedByName`, `format`, `filter` (kèm `templateCode`, `departmentName` tại thời điểm xuất), `columns`, `includesContent`, `includesSensitiveData`, `rowCount`, `fileName`, `fileSizeBytes`, `fileSha256`, `durationMs`.

### Xuất PDF phiếu đã ký ra thư mục (`/api/v1/exports/pdf`, quyết định 113, 114, 115)

Trang **Xuất PDF** lấy danh sách phiếu hoàn tất kèm tên file theo **quy tắc đặt tên** đang dùng, rồi tải từng PDF đã ký và ghi vào thư mục người dùng chọn trên máy (File System Access API của Chrome, Edge; máy chủ không ghi file ra thư mục nào), mỗi mẫu một thư mục con theo mã mẫu: `<thư mục chọn>\<folder>\<fileName>`. Ghi xong (hoặc thấy thư mục đã có đúng file) thì báo về máy chủ để ghi nhận phiếu **đã xuất** (quyết định 114). Thay cho gửi PDF lên EMR của HIS (quyết định 101, 111 đã hủy).

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/exports/pdf?from=&to=&templateId=&departmentId=&exported=` | `exports.run` | Phiếu **hoàn tất** có ngày hoàn tất trong `[from, to]` (`yyyy-MM-dd`, giờ Việt Nam, gồm cả ngày `to`; mặc định hôm nay; tối đa 31 ngày), trong phạm vi khoa như danh sách phiếu, sớm nhất trước → `200 { rule, from, to, items, truncated, maxItems }`. `exported=false`: chỉ phiếu chưa xuất; `true`: chỉ phiếu đã xuất; bỏ trống: tất cả (lọc trước khi giới hạn số phiếu). Mỗi mục: `formId`, `formNo`, `patientName`, `patientCode`, `templateCode`, `templateName`, `departmentName`, `completedAtUtc`, `encounterNo`, `folder` (tên thư mục con theo mã mẫu, cùng quy tắc ký tự như tên file; mã mẫu rỗng thì `_`), `fileName` (tên file theo quy tắc, có đuôi `.pdf`), `sha256` (SHA-256 của PDF đã ký), `problem` (lý do không đặt được tên, ví dụ *"Phiếu chưa gắn lượt tiếp nhận."*; khi đó `fileName`, `sha256` là `null`), `lastExportedAtUtc`, `exportCount`, `lastExportedPath`, `lastExportedByName` (lần ghi nhận đã xuất gần nhất; chưa xuất thì `null` và `0`), `sentToHisAtUtc` (quyết định 206: lúc bản đang ký lên HIS, `null` khi chưa), `canFillPatientCode` (quyết định 127: `true` khi phiếu đã gắn lượt tiếp nhận, có PDF đã ký mà hồ sơ người bệnh chưa có mã y tế, quy tắc dùng `{MaNguoiBenh}` và đã kết nối API thông tin người bệnh; trang gọi `POST /api/v1/exports/pdf/patient-codes` cho các phiếu này). Tối đa 500 phiếu (`truncated: true` khi còn nữa). `400`: `to` trước `from` (lỗi trường `to`), quá 31 ngày (lỗi trường `from`). `Cache-Control: no-store` |
| GET | `/api/v1/exports/pdf/{formId}` | `exports.run` | PDF đã ký **có đóng watermark người xuất** (quyết định 115; `application/pdf`, tên file theo quy tắc trong `Content-Disposition`, `Cache-Control: no-store`). Máy chủ so SHA-256 của PDF đã ký lưu trữ với mã đã lưu khi hoàn tất, rồi đóng lên mọi trang chữ mờ, nghiêng, lặp khắp trang: `<họ tên> · <tên đăng nhập>` của người gọi và `Xuất PDF dd/MM/yyyy HH:mm` (giờ Việt Nam). Thông tin tài liệu (Info) của file có khóa `/ConsentSignedPdfSha256` là SHA-256 của PDF đã ký (chữ thường, trùng `sha256` của danh sách). PDF lưu trữ không đổi. Ghi audit `ConsentForms.PdfExported` (`details.fileName`). `401 auth.required` (tài khoản không còn), `404 consent_forms.not_found` (không có hoặc ngoài phạm vi khoa), `422 pdf_export.not_signed` (phiếu chưa hoàn tất hoặc đã thu hồi), `422 pdf_export.no_file_name` (thiếu giá trị của một trường trong quy tắc; `title` ghi lý do), `409 consent_forms.signed_pdf_unavailable` (không đọc được file hoặc sai mã băm), `409 pdf_export.watermark_failed` (không đóng được watermark; không ghi audit) |
| POST | `/api/v1/exports/pdf/{formId}/exported` | `exports.run` | Ghi nhận phiếu đã xuất ra thư mục: `{ path }` là nơi đã ghi file tính từ tên thư mục đã chọn (ví dụ `PDF phieu\CK-01\TN0001-YT000123.pdf`; bắt buộc, tối đa 1000 ký tự, không có ký tự điều khiển) → `204`. Lần đầu thêm một dòng `ConsentFormPdfExports` (một dòng mỗi phiếu); lần sau tăng số lần xuất, cập nhật thời điểm, người xuất, nơi ghi. Không ghi thêm audit (file tải về để ghi đã có `ConsentForms.PdfExported`). `400` lỗi trường `path`, `404 consent_forms.not_found` (không có hoặc ngoài phạm vi khoa), `422 pdf_export.not_signed`, `409 conflict` (hai lần ghi nhận cùng lúc; trang thử lại một lần) |
| POST | `/api/v1/exports/pdf/patient-codes` | `exports.run` | Quyết định 127: lấy mã y tế từ HIS cho hồ sơ người bệnh chưa có mã của các phiếu đã gắn lượt tiếp nhận: `{ formIds: ["…"] }` (1–50 phiếu; trang gửi mỗi lô 20 phiếu có `canFillPatientCode`) → `200 { updated, problems: [{ formId, problem }], hisUnavailable }`. Chỉ xét phiếu hoàn tất trong phạm vi khoa, đã gắn lượt, hồ sơ chưa có mã; phiếu khác bỏ qua, không báo. Mỗi người bệnh tra lại HIS cho **mọi lượt đã gắn vào các phiếu hoàn tất của hồ sơ** (cả phiếu không gửi lần này, ngoài khoảng ngày, ngoài khoa của người xuất; phiếu đã thu hồi không tính): theo số CCCD, chưa thấy thì theo họ tên kèm năm sinh trong hồ sơ, mỗi ngày tiếp nhận một lần, ngày sớm nhất trước; chỉ nhận lượt có đúng số tiếp nhận đã gắn trong đúng ngày đó, lượt tìm theo họ tên còn phải đúng họ tên, năm sinh của hồ sơ (cùng quy tắc với gợi ý của quyết định 126). Mọi lượt đều tra lại được và cùng một mã thì điền mã đó và lưu ngay, riêng từng hồ sơ (`updated` đếm hồ sơ); có lượt không tra lại được thì không điền; thấy hai mã khác nhau thì dừng tra hồ sơ đó. `problem` của phiếu chưa lấy được: HIS không trả mã của một lượt đã gắn, các lượt mang mã khác nhau, mã đã thuộc hồ sơ khác, hồ sơ vừa được cập nhật cùng lúc nên chưa lưu được (bỏ thay đổi của hồ sơ đó, hồ sơ sau vẫn làm), HIS không phản hồi (khi đó dừng tra, `hisUnavailable: true`, các phiếu còn lại cùng lý do). Không ghi đè mã đã có, không đánh dấu đã đối chiếu HIS; nhật ký `Patients.CodeFilledFromHis` mỗi hồ sơ được điền. `400` lỗi trường `formIds` (0 hoặc quá 50 phiếu), `422 pdf_export.his_disabled` (chưa kết nối API thông tin người bệnh). Không giới hạn tần suất như các API xuất PDF khác |
| GET | `/api/v1/exports/pdf/rule` | `exports.run` | Quy tắc đang dùng → `{ rule, isDefault, defaultRule, example, placeholders: [{ token, description, example }], maxLength, updatedAtUtc }` |
| PUT | `/api/v1/exports/pdf/rule` | `settings.manage` | `{ rule }` → `200` như trên. Lưu trong `SystemSettings` (khóa `PdfExport.FileNameRule`, audit `Create`/`Update`), áp dụng ngay. Quy tắc sai → `400` lỗi trường `rule` |

**Phiếu nhận định ban đầu ngoại trú (quyết định 142):** `GET /api/v1/exports/assessment-pdf`, `GET …/assessment-pdf/{id}`, `POST …/assessment-pdf/{id}/exported`, `POST …/assessment-pdf/patient-codes` có tham số, kết quả và giới hạn như các API `exports/pdf` tương ứng, dùng chung quy tắc đặt tên. Khác nhau:

- Cần `exports.run` **và** quyền xem phiếu nhận định (`assessments.read`, `assessments.record` hoặc `assessments.record_doctor`), thiếu thì `403 assessments.forbidden`; phạm vi khoa như danh sách phiếu nhận định; phiếu ngoài phạm vi `404 assessments.not_found`. Không lọc theo `templateId`; `folder` là `QT-KNGT-BM10`.
- PDF không lưu trên máy chủ mà dựng lại mỗi lần tải. `sha256` là mã của lần ký (tính từ mã phiếu và thời điểm ký, không phải mã băm của file), ghi vào khóa `/ConsentSignedPdfSha256` của file để trang nhận ra file đã có trong thư mục.
- Phiếu mở lại rồi ký lại sau lần xuất gần nhất có `exportOutdated: true`, `sha256` mới, và thuộc nhóm `exported=false`. Phiếu đồng thuận luôn có `exportOutdated: false`.
- Lần xuất gần nhất và số lần xuất lưu ngay trên dòng `OutpatientAssessments`. Mỗi lần tải ghi audit `OutpatientAssessments.PdfExported` (`details.number`, `details.fileName`).

Quy tắc đặt tên: chữ cố định xen các trường trong ngoặc nhọn (không phân biệt hoa thường), mặc định `{SoTiepNhan}-{MaNguoiBenh}`. Các trường: `{SoTiepNhan}` (lượt tiếp nhận gắn với phiếu), `{MaNguoiBenh}` (mã y tế), `{SoPhieu}`, `{MaMau}`, `{MaKhoa}`, `{NgayHoanTat}` (`yyyyMMdd`, giờ Việt Nam), `{GioHoanTat}` (`HHmmss`). Quy tắc dài tối đa 150 ký tự, có ít nhất một trường, không có `\ / : * ? " < > |`, ký tự điều khiển, ngoặc lẻ, trường lạ hay đuôi `.pdf`. Khi dựng tên: ký tự cấm trong giá trị thay bằng `_`, tên cắt còn tối đa 180 ký tự, bỏ dấu chấm và khoảng trắng cuối, tên trùng tên thiết bị của Windows (`CON`, `PRN`, `AUX`, `NUL`, `COM1`–`COM9`, `LPT1`–`LPT9`) thêm `_` phía trước. Giá trị quy tắc lưu bị sai (sửa tay trong CSDL) thì dùng quy tắc mặc định.

Trình duyệt không ghi đè file: trước khi ghi, so **mã nhận dạng** của file cùng tên trong thư mục con với `sha256` của phiếu; trùng thì bỏ qua (đã xuất), khác thì thử tên thêm `_2`, `_3`… (tên trên Windows không phân biệt hoa thường). Mã nhận dạng của một file là giá trị `/ConsentSignedPdfSha256` cuối cùng trong file (PDF có watermark, quyết định 115), không có thì là SHA-256 của cả file (file xuất trước quyết định 115). File tải về có mã nhận dạng khác `sha256` thì không ghi. Chỉ ghi nhận đã xuất (`POST …/exported`) sau khi đã ghi file hoặc thấy đúng file trong thư mục; tải riêng một file không tính.


### Đẩy PDF phiếu đã ký lên HIS (`/api/v1/emr`, quyết định 196, 206)

Gửi PDF đã ký vào bệnh án của đúng lượt tiếp nhận trên HIS: hồ sơ ngoại trú, hoặc bệnh án nội trú khi nơi lưu của mẫu nằm ở cây nội trú (quyết định 205). `kind`: `ConsentForm` (phiếu đăng ký khám bệnh, giấy cam kết nhập viện nội trú) hoặc `Assessment` (phiếu nhận định ban đầu). Người dùng chỉ thấy, gửi được phiếu mình xem được: cần `consents.read` cho loại thứ nhất, một quyền phiếu nhận định cho loại thứ hai, phạm vi khoa như danh sách phiếu. `/api/v1/features` trả `emrFiling: true` khi máy chủ đã cấu hình.

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/emr/forms?from=&to=&departmentId=&unsent=` | `emr.send` | Phiếu ký xong trong `[from, to]` (`yyyy-MM-dd`, giờ Việt Nam; mặc định hôm nay, tối đa 31 ngày) → `{ target, enabled, account, from, to, items, truncated, maxBatch, auto }`. `unsent=true`: chỉ phiếu chưa có trên HIS. Mỗi mục có `state`: `Ready` (đủ điều kiện, phải gửi tay), `Waiting` (phần mềm sẽ tự gửi, sớm nhất lúc `plannedAtUtc`), `AwaitingLink` (chờ người ký liên kết tài khoản HIS), `NotReady` (thiếu lượt tiếp nhận, mã y tế, nơi lưu, nơi lưu sai cây hoặc máy chủ chưa cấu hình phần nội trú), `Sending`, `Failed` (phải có người xem), `Skipped` (đã đánh dấu không gửi), `Sent`; `note` ghi lý do. Các trường khác: `submissionId`, `attachmentId` (mã đối chiếu trên HIS), `sentAtUtc`, `sentByName`, `automatic` (bản trên HIS do phần mềm tự gửi), `earlierVersionSent` (HIS còn bản của lần ký trước), `documentTypeName`, `folderName`, `folderInpatient` (cây nội trú): phiếu `Sent` thì là chỗ file đang nằm, phiếu khác là nơi lưu đang chọn của mẫu; `null` khi chưa có nơi lưu, hoặc phiếu gửi trước quyết định 205. `auto`: xem dưới bảng |
| POST | `/api/v1/emr/forms/send` | `emr.send` | `{ forms: [{ kind, formId }], allowExisting }`, tối đa `maxBatch` (10) phiếu → `{ items: [{ kind, formId, formNo, outcome, message }], stoppedReason }`. `outcome`: `Sent`, `AlreadySent`, `InProgress`, `NeedsConfirmation` (lượt đó trên HIS đã có file cùng loại tài liệu, cùng vị trí, không phải do phần mềm gửi: gửi lại với `allowExisting: true`), `NotReady`, `NotFound`, `Failed`. Nơi lưu ở cây nội trú mà HIS chưa có bệnh án nội trú của lượt thì `NotReady`: phiếu chưa gửi lần nào thì không lưu gì, vẫn `Ready`; phiếu đã có lần gửi lỗi thì vẫn `Failed`. Cả hai gửi lại sau được. Gửi được phiếu ở mọi `state` trừ `NotReady`, `Sending`, `Sent`. Lỗi mà phiếu nào cũng gặp thì dừng lô, ghi `stoppedReason`. `422 emr.disabled` (công tắc tắt), `422 emr.account_not_linked` |
| POST | `/api/v1/emr/forms/skip` | `emr.send` | `{ forms: [{ kind, formId }], reason }` (1–10 phiếu, `reason` bắt buộc, tối đa 200 ký tự): đánh dấu không gửi, phần mềm thôi tự gửi; vẫn gửi tay được. Kết quả như `forms/send`, thêm `outcome` `Skipped`. Lần ghi trước chưa rõ kết quả thì hỏi HIS trước khi đánh dấu. Ghi nhật ký `Emr.FormSkipped` |
| GET | `/api/v1/emr/forms/{kind}/{formId}/status` | ai xem được phiếu | `{ state, note, plannedAtUtc, sentAtUtc, sentByName, automatic, earlierVersionOnHis, canLink }`. `state` `null`: chưa dùng chức năng, phiếu chưa hoàn tất hoặc mẫu chưa có nơi lưu. `canLink`: người đang xem chính là người ký còn phải liên kết |
| GET | `/api/v1/emr/removals` | `emr.send` | Bản đã lên HIS mà phiếu đã thu hồi (`Revoked`), mở lại (`Reopened`) hoặc ký lại (`SignedAgain`), tối đa 500: `[{ submissionId, kind, formId, formNo, patientName, patientCode, templateCode, templateName, departmentName, encounterNo, documentTypeName, folderName, folderInpatient, attachmentId, sentAtUtc, sentByName, cause, causedAtUtc, causedByName, causeNote }]` |
| POST | `/api/v1/emr/submissions/{id}/removed` | `emr.send` | Đã gỡ bản đó trên HIS → `204`, ghi nhật ký `Emr.CopyRemoved`. Phần mềm không gọi HIS. Bản không cần gỡ → `422 emr.nothing_to_remove` |
| GET | `/api/v1/emr/summary?from=&to=&departmentId=` | `emr.send` | Đối chiếu theo ngày ký hoàn tất (mặc định hôm nay, tối đa 31 ngày): `{ target, enabled, auto, from, to, days, removals }`. `days`: mọi ngày trong khoảng, mới trước, `{ date, signed, sent, waiting, awaitingLink, ready, failed, notReady, skipped }`; `signed` bằng tổng các số sau; `waiting` gồm phiếu đang gửi. `removals`: số bản cần gỡ, mọi ngày |
| GET | `/api/v1/emr/submissions/{id}/pdf` | `emr.send` | Đúng file PDF đã gửi lần đó (so mã băm trước khi trả); ghi nhật ký `Emr.PdfViewed` |
| GET | `/api/v1/emr/account-link` | `emr.send`, `templates.manage`, `consents.sign`, `assessments.record` hoặc `assessments.record_doctor` | Tài khoản HIS đã liên kết của mình: `{ target, linked, employeeId, employeeName, linkedAtUtc, enabled, waitingForms }`. `enabled`: công tắc đẩy lên HIS; `waitingForms`: số phiếu mình ký đang chờ mình liên kết để tự gửi |
| POST | `/api/v1/emr/account-link` | như trên | `{ username, password }`: HIS xác nhận một lần, chỉ lưu mã và tên nhân viên HIS trả về. HIS báo sai → `400` lỗi trường `password`; HIS không trả lời, trả lời lạ hoặc không trả mã nhân viên → `422 emr.his_unavailable`. Tối đa 5 lần mỗi phút |
| DELETE | `/api/v1/emr/account-link` | như trên | Bỏ liên kết |
| GET | `/api/v1/emr/catalog` | `templates.manage` | Loại tài liệu, cây bệnh án đọc từ HIS: `{ documentTypes: [{ id, code, name }], folders: [{ id, name, groupName, parentId, inpatient }], inpatientProblem }`. `parentId` là thư mục cha, `null` khi là gốc hoặc máy chủ chưa đặt cột này; thư mục cha có thể không nằm trong danh sách. Thư mục có thư mục con, hoặc đứng một mình ở gốc cây, là một nhóm hồ sơ trên trang chọn nơi lưu (quyết định 207). Mọi thư mục ở gốc cây đều có `parentId` là `id` của một loại tài liệu thì loại tài liệu là mục trên cùng của cây: trang chọn nơi lưu chỉ hiện các thư mục ngay dưới loại đã chọn làm nhóm hồ sơ (quyết định 208). `inpatient`: thư mục ở cây nội trú. `inpatientProblem`: vì sao chưa có cây nội trú, `null` khi đọc được; cây ngoại trú vẫn dùng được. Chưa liên kết tài khoản HIS → `422 emr.account_not_linked`; không đọc được → `422 emr.unavailable` |
| GET | `/api/v1/emr/places` | `templates.manage` | Nơi lưu của từng mẫu phiếu: `[{ kind, templateCode, templateName, isActive, inpatient, place }]`. `inpatient`: mẫu chỉ được ở cây nội trú (`true`), chỉ ở cây ngoại trú (`false`) hay cả hai (`null`). `place.folderInpatient`: nơi đang chọn ở cây nào |
| PUT | `/api/v1/emr/places` | `templates.manage` | `{ kind, templateCode, documentTypeId, folderId }`; ID phải có trong danh mục HIS trả về, vị trí phải ở cây mẫu được phép; sai thì `400` lỗi trường `documentTypeId`, `folderId`. Chưa liên kết tài khoản HIS → `422 emr.account_not_linked` |
| DELETE | `/api/v1/emr/places/{kind}/{templateCode}` | `templates.manage` | Bỏ nơi lưu |

Nối HIS không được thì câu báo có lý do ngắn trong ngoặc: mã HTTP, mã lỗi SQL và nghĩa của mã (quyết định 200). Không có tên bảng, địa chỉ hay nội dung HIS trả về.

**Tự gửi (quyết định 206).** `auto` là `null` khi không tự gửi, ngược lại `{ startsAtUtc, waitMinutes, lastRunAtUtc, stopped }`: chỉ tự gửi phiếu ngoại trú ký từ `startsAtUtc`, sau khi ký `waitMinutes` phút, đứng tên người ký hoàn tất. `lastRunAtUtc`: lượt gần nhất từ khi máy chủ khởi động (mỗi phút một lượt). `stopped`: `{ sinceUtc, nextTryAtUtc, reason, needsFix }` khi hàng đang nghỉ vì HIS lỗi; `needsFix` là sai cấu hình hoặc thiếu quyền; `nextTryAtUtc` `null` khi đã tới giờ, thử lại lúc có phiếu tới lượt.

Mỗi bản ký (phiếu và thời điểm ký) có một mã đối chiếu. Trước khi ghi lại, máy chủ hỏi HIS đã có mã đó chưa, nên bấm lại hay bị ngắt giữa chừng không sinh file trùng. Ghi dòng đính kèm xong, máy chủ đọc lại bằng mã đối chiếu trong cùng giao dịch; không thấy thì hủy.

---

## 6e. Báo cáo thống kê và tổng quan

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/reports/summary?from=&to=&departmentId=&templateId=` | `reports.read` | Thống kê các phiếu **lập** trong khoảng ngày (mặc định: từ đầu tháng đến hôm nay, giờ Việt Nam; tối đa 366 ngày), trong phạm vi khoa |
| GET | `/api/v1/dashboard` | `consents.read` | Số liệu trang tổng quan của người dùng hiện tại. `drafts`, `pendingSignature`, `completedToday`, `revokedLast30Days` không gồm giấy cam kết nhập viện nội trú (quyết định 202); `awaitingMyConfirmation`, `myOpenForms`, `last14Days` gồm mọi phiếu |
| GET | `/api/v1/dashboard/inpatient` | `consents.read` | `{ drafts, pendingSignature, completedToday, revokedLast30Days }` của giấy cam kết nhập viện nội trú, cùng phạm vi khoa (quyết định 202) |
| GET | `/api/v1/dashboard/outpatient-timeline?kind=&days=` | theo `kind` | Phiếu ngoại trú theo mốc thời gian (quyết định 180). `kind`: `Registration` (`consents.read`), `Nurse`, `Doctor` (một quyền phiếu nhận định); `days`: 1 (mặc định), 7, 30. Thiếu quyền → `403 dashboard.outpatient_forbidden` |

`reports/summary` trả: `totals` (theo trạng thái hiện tại), `decisions` (đồng ý/từ chối và `refusalRate` 0–1 trên phiếu hoàn tất), `signers` (người bệnh tự ký / người đại diện), `completionTime` (số phiếu, trung bình, trung vị, phân vị 90 tính bằng phút; số phiếu đến 15 phút, đến 1 giờ, đến 1 ngày, trên 1 ngày), `byDepartment`, `byTemplate` (mỗi nhóm có `counts` và `decisions`), `daily` (mỗi ngày trong khoảng). Phiếu đã thu hồi không tính vào ý kiến và thời gian hoàn tất. `from > to` hoặc khoảng quá dài → `400`; `departmentId` không phải khoa của mình (khoa chính hoặc khoa khác; không có quyền toàn viện) → `403 reports.department_forbidden`.

`dashboard` trả: `drafts`, `pendingSignature`, `completedToday`, `revokedLast30Days`, `awaitingMyConfirmation` (phiếu người bệnh đã ký mà **bước xác nhận đang chờ** thuộc vai trò của người dùng: bước trung gian đầu tiên chưa xác nhận theo định nghĩa của đúng phiên bản mẫu, hết bước trung gian thì là xác nhận cuối; bỏ phiếu người dùng đã xác nhận một bước; `total` + tối đa 5 `items`, cũ nhất trước), `myOpenForms` (phiếu nháp/chờ ký do mình lập), `last14Days` (`date`, `created`, `completed`).

`outpatient-timeline` tính các phiếu **lập** trong khoảng ngày, trong phạm vi khoa, trừ phiếu đã hủy, thu hồi: `{ kind, from, to, total, steps, medianMinutes, maxMinutes, limitMinutes, overdue, hours, items }`. `steps`: mỗi mốc (`Created`, `PatientSigned`, `Completed`) có `reached`, `waiting`, `medianMinutes` (từ mốc trước; mốc đầu từ lúc tiếp nhận). `medianMinutes`, `maxMinutes`: từ tiếp nhận đến hoàn tất. `overdue`: hoàn tất sau hạn ký hoặc chưa hoàn tất mà đã quá hạn (quyết định 178). `hours`: 24 giờ, giờ Việt Nam. `items`: 10 phiếu mới nhất, không có thông tin người bệnh.

---

## 6f. Cấu hình hệ thống (`/api/v1/settings`)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/settings` | `settings.manage` | `hospital` (cơ quan chủ quản, tên bệnh viện, địa danh, `updatedAtUtc`), `hisEnabled` (tra cứu HIS trực tiếp khi quét CCCD, đang tạm hoãn), `patientInfoEnabled` (đã cấu hình API thông tin người bệnh: Lấy thông tin, lượt tiếp nhận, số liệu HIS), `smartCaEnabled`, `exportMaxRows`, `retentionPolicy`. Không có bí mật nào |
| PUT | `/api/v1/settings/hospital` | `settings.manage` | `{ parentAgency, name, place }` (bắt buộc, ≤ 500 ký tự). Lưu trong bảng `SystemSettings`, ghi audit; phiếu in sau đó dùng tên mới, PDF đã ký giữ nguyên. Chưa đặt thì dùng cấu hình `Hospital:*` |
| GET | `/api/v1/settings/logo` | `settings.manage` | Ảnh logo đang dùng (`image/png` hoặc `image/jpeg`, `Cache-Control: no-store`); chưa có → `404` |
| PUT | `/api/v1/settings/logo` | `settings.manage` | `{ image }`: PNG/JPG dạng Base64 (có thể kèm `data:image/...;base64,`), tối đa 1 MB, mỗi chiều 32–4000 điểm ảnh; nhận dạng theo nội dung file, không nhận SVG/GIF (`400` ở trường `image`). File lưu trong kho tài liệu (mã hóa), khóa lưu trong `SystemSettings` (`Logo.*`, ghi audit). In ở góc trên bên trái phiếu (khoảng 18 × 18 mm) cho PDF tạo sau khi lưu; PDF đã ký giữ nguyên. File hỏng không đọc được thì phiếu in không có logo |
| DELETE | `/api/v1/settings/logo` | `settings.manage` | Bỏ logo; trả cấu hình mới (`logo: null`) |
| PUT | `/api/v1/settings/signature-frame` | `settings.manage` | `{ image }`: ảnh **khung chữ ký** (quyết định 26): **chỉ PNG** 8 bit, không xen kẽ (máy chủ đọc điểm ảnh để in lên PDF), tối đa 1 MB, mỗi chiều 32–4000 điểm ảnh; lỗi ở trường `image` ("Ảnh khung chữ ký cần là ảnh PNG.", hoặc PNG kiểu chưa đọc được). Lưu riêng với logo (khóa `SignatureFrame.*`, ghi audit). Trả cấu hình mới, có `signatureFrame: { contentType, width, height, updatedAtUtc }`. Làm nền khung ký trên màn hình; trên PDF tạo sau khi lưu, mỗi chỗ ký in khung này (đã ký thì chữ ký nằm giữa khung, chưa ký thì khung trống); ảnh chữ ký lưu lại không có khung |
| DELETE | `/api/v1/settings/signature-frame` | `settings.manage` | Bỏ khung chữ ký (khung ký trở lại nền trắng, viền nét đứt); trả cấu hình mới (`signatureFrame: null`) |
| GET | `/api/v1/settings/kiosk` | `settings.manage` | Mẫu dùng trên kiosk theo thứ tự làm: `{ templates: [{ id, code, name, problems[] }], updatedAtUtc }` (`problems`: lý do mẫu đã chọn nay không dùng được, ví dụ đã ngừng) |
| GET | `/api/v1/settings/encounters` | `settings.manage` | Gắn phiếu với lượt tiếp nhận HIS (quyết định 25): `{ enabled, available, updatedAtUtc }`. `enabled`: đang bắt buộc chọn lượt khi ký hoàn tất; `available`: đã cấu hình API thông tin người bệnh (`PatientSource:Provider = Api`) nên bật được |
| GET | `/api/v1/settings/form-inheritance` | `settings.manage` | Kế thừa phiếu lần trước (quyết định 27): `{ days, updatedAtUtc }`, `days` = 0 là tắt |
| PUT | `/api/v1/settings/form-inheritance` | `settings.manage` | `{ "days": 0–365 }`, có hiệu lực ngay cho phiếu lập sau đó; ngoài khoảng → `400` ở trường `days`. Lưu khóa `Forms.InheritanceDays`, ghi audit |
| PUT | `/api/v1/settings/encounters` | `settings.manage` | `{ "enabled": true \| false }`: bật/tắt, **có hiệu lực ngay** (không cần khởi động lại). HIS lỗi thì tắt để nhân viên hoàn tất tiếp. Bật khi chưa cấu hình API → `422 settings.encounters_unavailable`. Lưu khóa `Encounters.Enabled`, ghi audit |
| GET | `/api/v1/settings/dictation` | `settings.manage` | Nhập liệu bằng giọng nói tiếng Việt (quyết định 136): `{ enabled, updatedAtUtc }`. Mặc định `enabled = false` |
| PUT | `/api/v1/settings/dictation` | `settings.manage` | `{ "enabled": true \| false }`: bật/tắt nút micro ở các ô nhập chữ; ghi nhật ký. Máy chủ không nhận, không lưu âm thanh hay lời đọc: trình duyệt tự nhận dạng |
| GET | `/api/v1/settings/emr` | `settings.manage` | Đẩy PDF lên HIS (quyết định 196, 206): `{ target, enabled, updatedAtUtc, auto, people, simulation }`. `target`: `Simulated`, `Test`, `Production`, `null` khi máy chủ chưa cấu hình. Mặc định `enabled = false`. `auto`: `{ enabled, since, startsAtUtc, waitMinutes, alertTo }`; `startsAtUtc` là đầu ngày `since` hoặc lúc bật, lấy mốc muộn hơn, `null` khi không tự gửi. Máy chủ đổi `target` thì `auto.enabled` thành `false`, phải bật lại. `people`: `[{ id, fullName, title, receivesNotices }]` chọn được để nhận báo lỗi. `simulation`: `Normal`, `NotResponding`, `NoPermission`, `LostReply` khi nối HIS giả lập, còn lại `null` |
| PUT | `/api/v1/settings/emr` | `settings.manage` | `{ enabled?, auto?: { enabled, since, waitMinutes, alertTo }, updatedAtUtc? }`; ghi nhật ký. Phần nào bỏ trống thì giữ nguyên; `enabled = false` thì phần tự gửi tắt theo. Bật khi chưa cấu hình → `422 emr.not_configured`; chỉ gửi `auto` mà công tắc chính đang tắt → `422 emr.disabled`. `updatedAtUtc`: giá trị trang đang hiện; máy chủ đã khác (người khác vừa đổi) → `409 emr.settings_changed`, không lưu gì; bỏ trống thì không kiểm tra. Sai → `400` lỗi trường `auto.since` (từ hôm nay đến 60 ngày tới, hoặc ngày đang chạy), `auto.waitMinutes` (1–1440), `auto.alertTo` (bật tự gửi thì 1–10 người trong `people`) |
| PUT | `/api/v1/settings/emr/simulation` | `settings.manage` | `{ simulation }`: tình huống cho HIS giả lập diễn. Không nối HIS giả lập → `422 emr.not_simulated` |
| GET | `/api/v1/settings/festive` | `settings.manage` | Giao diện theo dịp lễ (quyết định 159): `{ enabled, foundingDate, occasions: [{ code, name, enabled, daysBefore, daysAfter, date, from, to }], updatedAtUtc }`. Mặc định `enabled = false`; `date`, `from`, `to` là lần đang hoặc sắp tới, `null` khi chưa đặt ngày thành lập |
| PUT | `/api/v1/settings/festive` | `settings.manage` | `{ enabled, foundingDate, occasions?: [{ code, enabled, daysBefore, daysAfter }] }`; số ngày 0–30, ngày thành lập không ở tương lai, sai → `400`; bỏ `occasions` thì giữ như đang đặt. Ghi nhật ký |
| GET | `/api/v1/settings/signing-times` | `settings.manage` | Hạn ký của nhân viên (quyết định 178): `{ limitMinutes, backdateMinutes, registrationBeforeReception, nurseBeforeExamination, doctorBeforeExamination, updatedAtUtc }`, mặc định 0 là không giới hạn, ba quy định thứ tự (quyết định 185, 186) mặc định `Off` |
| PUT | `/api/v1/settings/signing-times` | `settings.manage` | `{ "limitMinutes": 0–43200, "backdateMinutes": 0–43200, "registrationBeforeReception"?, "nurseBeforeExamination"?, "doctorBeforeExamination"? }` (ba mục sau là `Off`, `Warn` hoặc `Block`, quyết định 185, 186; bỏ trống thì giữ nguyên), có hiệu lực ngay; ngoài khoảng → `400`. Lưu khóa `SigningTimes.LimitMinutes`, `SigningTimes.BackdateMinutes`, ghi audit |
| GET | `/api/v1/settings/examination-alerts` | `settings.manage` | Báo bác sĩ chưa lập phiếu nhận định (quyết định 181): `{ settings: { enabled, waitMinutes, pollMinutes, start, end }, available, chatEnabled, lastRun: { atUtc, waiting, elapsedMs, succeeded } \| null, unmatchedDoctors: [{ code, name, count, lastAtUtc }] }`. Mặc định tắt, 5 phút, 2 phút, 07:00–17:00; `unmatchedDoctors`: mã bác sĩ trên HIS chưa khai cho tài khoản nào, 30 ngày qua |
| PUT | `/api/v1/settings/examination-alerts` | `settings.manage` | `{ enabled, waitMinutes: 1–120, pollMinutes: 1–30, start, end }` (`HH:mm`, `start` trước `end`), có hiệu lực ngay; sai → `400`. Ghi audit |
| GET | `/api/v1/settings/nurse-assessment-alerts` | `settings.manage` | Nhắc điều dưỡng về phiếu nhận định (quyết định 184): `{ settings: { unsignedEnabled, unsignedMinutes, missingEnabled, missingMinutes, missingTo, start, end }, chatEnabled }`. Mặc định tắt, 10 phút, `Nurses`, 07:00–17:00 |
| PUT | `/api/v1/settings/nurse-assessment-alerts` | `settings.manage` | Như `settings` ở trên: số phút 1–480, `missingTo`: `Nurses` (điều dưỡng của khoa) hoặc `Heads` (Trưởng khoa), `start` trước `end`; có hiệu lực ngay, sai → `400`. Ghi audit |
| GET | `/api/v1/settings/outpatient-assessments` | `settings.manage` | Phiếu nhận định ngoại trú (quyết định 141): `{ pediatricMonths, inheritanceDays, lateMinutes, backfillDays, updatedAtUtc }`. Mặc định 192: nhỏ hơn số tháng này là bệnh nhi; `inheritanceDays` mặc định 365 (quyết định 147) |
| PUT | `/api/v1/settings/outpatient-assessments` | `settings.manage` | `{ "pediatricMonths": 12–252, "inheritanceDays"?: 0–3650, "lateMinutes"?: 0–43200, "backfillDays"?: 0–365 }` (hai mục sau: quyết định 183, 0 là không áp dụng, bỏ trống thì giữ nguyên) (bỏ `inheritanceDays` thì giữ số đang đặt; áp dụng cho phiếu lập mới), có hiệu lực ngay với phiếu mới và phiếu nháp, không đổi phiếu đã hoàn tất; ngoài khoảng → `400` ở trường `pediatricMonths`. Lưu khóa `OutpatientAssessments.PediatricMonths`, ghi audit |
| GET | `/api/v1/features/dictation` | Đã đăng nhập | `{ enabled }`: quản trị đã bật nhập liệu bằng giọng nói chưa, để giao diện hiện nút micro |
| PUT | `/api/v1/settings/kiosk` | `settings.manage` | `{ templateIds: [...] }` theo thứ tự làm, tối đa 10, không trùng; chỉ nhận mẫu đang dùng, đã phát hành, không có trường bảng nhiều dòng/ngày giờ (`400` ở `templateIds`). Danh sách rỗng: bỏ cấu hình. Lưu khóa `Kiosk.TemplateCodes` (mã mẫu), ghi audit |
| GET | `/api/v1/settings/network-access` | `settings.manage` | Truy cập theo mạng (quyết định 80): `{ enabled, networks[], updatedAtUtc, updatedBy, clientAddress, clientInside }`. `networks`: các dải đã lưu (`192.168.0.0/16`, một máy ghi không có `/32`); `clientAddress`: địa chỉ máy đang gọi theo máy chủ thấy (sau `X-Forwarded-For`), `null` nếu không rõ; `clientInside`: địa chỉ đó thuộc các dải đã lưu. Đọc thẳng từ CSDL |
| PUT | `/api/v1/settings/network-access` | `settings.manage` | `{ enabled, networks: ["192.168.0.0/16", "10.10.5.7", ...] }`, mỗi phần tử một dòng quản trị nhập (dòng trống bỏ qua, trùng bỏ qua; địa chỉ có phần máy khác 0 hiểu là cả dải chứa nó; IPv4 phải đủ 4 số; IPv6 được). Lỗi theo dòng ở `400 networks` ("Dòng 2 “10.10.5”: …"): không phải địa chỉ, số sau `/` sai, nhiều dải trên một dòng, `/0`, địa chỉ `127.x.x.x`/`::1`; quá 20 dải hoặc quá 500 ký tự khi lưu; bật mà không có dải nào. Bật (hoặc gửi lại khi đang bật) mà địa chỉ máy đang gọi không thuộc các dải vừa gửi (kể cả `127.0.0.1`, không rõ địa chỉ) → `422 settings.network_self_outside`. Tắt thì gọi từ đâu cũng được, các dải vẫn giữ. Có hiệu lực ngay (máy chủ giữ trạng thái trong bộ nhớ 5 giây; sửa thẳng CSDL có hiệu lực sau tối đa 5 giây). Lưu khóa `NetworkAccess.Networks`, `NetworkAccess.Enabled` (có dòng là đang bật), `NetworkAccess.UpdatedBy`; ghi audit `Settings.NetworkAccessUpdated` (bật/tắt, các dải trước và sau, địa chỉ máy) |
| POST | `/api/v1/auth/remote-access-requests` | (không cần đăng nhập) | Gửi yêu cầu dùng từ ngoài mạng bệnh viện (quyết định 92): `{ userName, password, reason }` (lý do 1–300 ký tự). Trả `{ clientAddress }` như nhau dù tên đăng nhập, mật khẩu đúng hay sai; chỉ ghi yêu cầu khi đúng. `422 remote_access.not_outside` khi máy không bị giới hạn. Giới hạn tần suất như đăng nhập. |
| GET | `/api/v1/settings/remote-access-requests` | `settings.manage` | `{ pending[], active[], history[] }`; mỗi phần tử `{ id, requesterName, ipAddress, reason, requestedAtUtc, status, decidedByName, decidedAtUtc, decisionNote, validUntilUtc }`, `status`: `Pending`, `Approved`, `Rejected`, `Revoked`, `Expired`. |
| GET | `/api/v1/settings/remote-access-requests/pending-count` | `settings.manage` | `{ count }`: số yêu cầu chờ duyệt (số trên menu). |
| POST | `/api/v1/settings/remote-access-requests/{id}/approve` | `settings.manage` | `{ hours }` (1–720). Tài khoản đó dùng được từ địa chỉ đã gửi tới hết hạn. `409 remote_access.already_decided`; `422 remote_access.self` khi tự duyệt. |
| POST | `/api/v1/settings/remote-access-requests/{id}/reject` | `settings.manage` | `{ note }` (không bắt buộc, tối đa 300 ký tự). |
| POST | `/api/v1/settings/remote-access-requests/{id}/revoke` | `settings.manage` | `{ note }`. Thu hồi yêu cầu đã duyệt còn hạn, có hiệu lực ngay. |

Mọi phản hồi của API có `Cache-Control: no-store` (trừ ảnh khung chữ ký bên dưới, không có dữ liệu cá nhân); thân yêu cầu lớn hơn 2 MB bị từ chối.

**Ảnh nhận diện (`/api/v1/branding`)**, không cần đăng nhập: điện thoại đang ở chế độ ký (token phiên ký) và kiosk cũng phải tải được. Chỉ trả ảnh do quản trị tải lên.

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/branding/signature-frame` | Không cần đăng nhập | Khung chữ ký đang dùng `{ contentType, width, height, updatedAtUtc }` (`Cache-Control: no-cache`); chưa có → `404`, khung ký hiện như mặc định |
| GET | `/api/v1/branding/signature-frame/image` | Không cần đăng nhập | Ảnh khung (`image/png`; khung JPG tải lên từ bản trước trả `image/jpeg`). Giao diện gọi kèm `?v=<updatedAtUtc>` nên ảnh được lưu đệm một ngày (`Cache-Control: public, max-age=86400`); chưa có → `404` |
| GET | `/api/v1/branding/logo` | Không cần đăng nhập | Logo bệnh viện dùng làm logo phần mềm trên web (quyết định 61): `{ contentType, width, height, updatedAtUtc }` (`Cache-Control: no-cache`); chưa có logo → `404` (`no-store`), giao diện dùng biểu tượng mặc định |
| GET | `/api/v1/branding/festive` | Không cần đăng nhập | Dịp lễ đang diễn ra (quyết định 159): `{ code, years }`; `code = null` là giao diện thường, `years` chỉ có với `thanh-lap`. Không có thông tin nào khác |
| GET | `/api/v1/branding/logo/image` | Không cần đăng nhập | Ảnh logo (`image/png` hoặc `image/jpeg`) cho thanh trên cùng, trang đăng nhập, biểu tượng thẻ trình duyệt. Giao diện gọi kèm `?v=<updatedAtUtc>` nên ảnh được lưu đệm một ngày (`Cache-Control: public, max-age=86400`); chưa có → `404` (`no-store`). Logo là ảnh công khai trên trang đăng nhập, không có dữ liệu cá nhân |

---

## 6g. Kiosk người bệnh tự làm phiếu (`/api/v1/kiosk`, quyết định 24)

Chỉ tài khoản có quyền `kiosk.use` (vai trò `KIOSK`; quản trị có toàn quyền nên cũng gọi được). Máy chủ **không giữ trạng thái** giữa các bước: lệnh nộp gửi lại thông tin nhận diện và được kiểm tra lại như lần đầu.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/api/v1/kiosk/config` | `{ departmentName, ready, templates: [{ id, code, name, definition }], statement, fingerprint }`: khoa của tài khoản kiosk, các mẫu kiosk dùng được ở khoa đó (theo thứ tự cấu hình), một ô lời xác nhận gộp từ các mẫu (bắt buộc nếu có mẫu bắt buộc, gộp câu gợi ý). `ready: false` khi chưa có mẫu. `fingerprint`: `null` khi máy chủ chưa bật điểm chỉ, khi bật là `{ consentVersion, consentTitle, consentParagraphs }` (quyết định 130, mục *Điểm chỉ thay chữ ký* bên dưới). Tài khoản chưa có khoa → `422 kiosk.no_department` |
| POST | `/api/v1/kiosk/identify` | Nhận diện (xem bảng dưới). Trả `{ method, foundRecord, fullName, dateOfBirth, gender, citizenIdMasked, patientCode, permanentAddress, hasAddressOnFile, hasPhoneNumber, missingFields, prefilledSources, inherited }`. `inherited`: mẫu kiosk có phiếu lần trước kế thừa được (quyết định 27) `[{ templateId, keys }]`, **chỉ tên các câu đã trả lời, không có câu trả lời**, không có câu `signerChoice` (luôn hỏi lại); kiosk hỏi một câu "giữ như lần trước". Chưa ghi gì vào hồ sơ |
| POST | `/api/v1/kiosk/submit` | `{ identity, phoneNumber, forms: [{ templateId, data, decision }], statement, image, keepPrevious?, fingerprint? }`: nhận diện lại; `keepPrevious: true` (người bệnh chọn không thay đổi so với lần trước) thì máy chủ tự tìm lại phiếu lần trước của hồ sơ có sẵn và lấy các câu kiosk không hỏi lại theo phiếu đó (câu vừa trả lời được ưu tiên; ý kiến Đồng ý/Không đồng ý vẫn phải chọn); tạo hoặc bổ sung hồ sơ (chỉ điền ô trống); lập phiếu cho **đúng các mẫu kiosk** (mẫu thiếu/thừa → `400 forms`), trường tự điền luôn lấy theo hồ sơ; trình ký và ghi **một chữ ký người bệnh cho cả bộ** (từ 2 phiếu thì chung `bundleId`), phiếu ở trạng thái `PendingSignature` chờ nhân viên xác nhận. Trả `{ patientName, patientCode, bundleId, forms: [{ id, formNo, templateName, decision }], signedAtUtc }`. Câu chưa trả lời → `400 kiosk.incomplete`, lỗi theo trường dạng `"<mã mẫu>.<trường>"` (ví dụ `TTNB-NGOAITRU.religion`, `TUVAN-CONGTT.decision`). Hồ sơ cần nhân viên xử lý (trùng mã/CCCD với hồ sơ khác, dữ liệu hệ thống bệnh viện sai định dạng) → `422 kiosk.needs_staff`. Máy chủ không chống gửi trùng: gửi lại (người bệnh ký lại) là thêm một bộ phiếu mới (tự khai không kèm số CCCD, mã y tế thì còn thêm một hồ sơ người bệnh mới); kiosk không tự gửi lại, lưu không có trả lời rõ ràng thì mời người bệnh nhờ nhân viên kiểm tra trước khi ký lại (quyết định 129). Người bệnh điểm chỉ thay chữ ký: gửi `fingerprint: { finger, consentVersion, image }` và bỏ `image` (quyết định 130, mục *Điểm chỉ thay chữ ký* bên dưới) |

**Cách nhận diện** (`identity.method`, luôn có `dateOfBirth` dạng `yyyy-MM-dd`):

| `method` | Thông tin gửi | Kiểm tra |
|---|---|---|
| `CitizenIdCard` | `citizenId` và `card: { fullName, gender, permanentAddress, issueDate, oldIdNumber }` tách từ mã QR trên CCCD | Số CCCD khớp năm sinh/giới tính. Chỉ dùng thông tin trên thẻ, **không tra hệ thống bệnh viện** (quyết định 160; nhật ký ghi `source: Disabled`). Có hồ sơ trong phần mềm này thì ngày sinh phải khớp, không khớp trả `422 kiosk.card_birth_date_mismatch` (vẫn tính lần sai; quyết định 163); chưa có thì lập hồ sơ mới từ thẻ |
| `LookupCode` | Một trong hai: `patientCode` (mã y tế) hoặc `citizenId` | **Ngày sinh phải khớp hồ sơ.** Không có hồ sơ và sai ngày sinh trả **cùng** `422 kiosk.lookup_failed` (kèm `remainingAttempts`); hệ thống bệnh viện không trả lời được → `422 kiosk.source_unavailable` (không tính lần sai). Không trả địa chỉ, số điện thoại của hồ sơ |
| `SelfReported` | `selfReport: { fullName, gender, phoneNumber, permanentAddress }`, `citizenId` nếu có | Có số CCCD trùng hồ sơ thì ngày sinh phải khớp; khác thì `422 kiosk.birth_date_mismatch` (quyết định 195), vẫn tính một lần sai. Phiếu đánh dấu tự khai để nhân viên kiểm tra kỹ giấy tờ |

Màn hình **Nhập thông tin** (quyết định 192) tự gọi `identify` với `LookupCode` khi đủ số CCCD và ngày sinh; `kiosk.lookup_failed` hay `kiosk.source_unavailable` thì người bệnh nhập tiếp và gửi `SelfReported` như trước.

Sai 5 lần liên tiếp (tính cả khi nộp) thì **tạm khóa tra cứu 5 phút** trên tài khoản kiosk: `422 kiosk.lookup_locked` kèm `lockedUntilUtc`; tự khai không kèm số CCCD vẫn làm được (không tra ai). Khóa tra cứu không làm máy bị đăng xuất; quản trị mở khóa sớm bằng nút Mở khóa tài khoản. Nhật ký ghi cách nhận diện và kết quả (`Kiosk.Identified`, `Kiosk.LookupFailed`, `Kiosk.LookupLocked`, `Kiosk.Submitted`), không ghi mã y tế hay số CCCD.

Phiếu lập trên kiosk có `kioskIdentity` (`CitizenIdCard`/`LookupCode`/`SelfReported`) ở chi tiết phiếu và bộ phiếu (`GET /api/v1/consent-forms/{id}`, `GET /api/v1/consent-forms/bundles/{bundleId}`); khi chờ xác nhận, `notices` có lời nhắc đối chiếu CCCD (tự khai: kiểm tra kỹ giấy tờ và thông tin hành chính).

**Điểm chỉ thay chữ ký (quyết định 130)**

Tắt sẵn. Bật bằng biến môi trường `Kiosk__Fingerprint__Enabled=true` của API (trien-khai mục 5.56). Điểm chỉ ở chế độ ký trên máy của nhân viên (quyết định 132) có công tắc riêng và mã lỗi riêng, xem mục 6c. Thiết kế, luồng dữ liệu và mô hình đe dọa: [kien-truc.md](kien-truc.md) ADR-031. Ảnh dấu vân tay do trang kiosk lấy từ chương trình điểm chỉ trên chính máy kiosk (mục 6g1); máy chủ không gọi chương trình đó.

- **Cấu hình kiosk** (`GET /api/v1/kiosk/config`): `fingerprint` là `null` khi chưa bật (kiosk không hiện nút **Điểm chỉ thay chữ ký**). Khi bật là `{ consentVersion, consentTitle, consentParagraphs }`. Kiosk hiện tiêu đề và các đoạn (đánh số) trên màn hình đồng ý riêng, rồi gửi lại `consentVersion` khi lưu. Phiên bản đã phát hành không bao giờ sửa (test ghim SHA-256 từng phiên bản); đổi câu chữ thì thêm phiên bản mới.

  Giá trị `fingerprint` khi bật, câu đồng ý phiên bản `1` (**bản nháp chờ pháp chế duyệt**):

  ```json
  {
    "consentVersion": "1",
    "consentTitle": "Đồng ý lấy dấu vân tay để điểm chỉ",
    "consentParagraphs": [
      "Ông/bà có thể điểm chỉ thay cho chữ ký: đặt một ngón tay lên máy đọc để máy chụp một ảnh dấu vân tay. Ảnh này được in vào ô ký của các phiếu ông/bà làm hôm nay, như điểm chỉ bằng mực trên giấy.",
      "Ảnh dấu vân tay là dữ liệu cá nhân nhạy cảm. Bệnh viện chỉ dùng ảnh này để xác nhận các phiếu trên. Bệnh viện không dùng ảnh để nhận dạng, không so khớp với dấu vân tay khác và không cung cấp cho bên ngoài, trừ trường hợp pháp luật quy định.",
      "Ảnh được lưu mã hóa cùng phiếu, theo thời hạn lưu hồ sơ của bệnh viện. Chỉ nhân viên được phân quyền mới xem được.",
      "Điểm chỉ là tự nguyện. Ông/bà có thể bấm “Ký tay thay” để ký tên như thường. Việc khám, chữa bệnh không bị ảnh hưởng.",
      "Ông/bà có quyền rút lại sự đồng ý. Khi đó bệnh viện làm lại phiếu bằng chữ ký tay; phiếu cũ vẫn được lưu theo quy định về hồ sơ.",
      "Bấm “Tôi đồng ý” nghĩa là ông/bà đồng ý cho bệnh viện chụp, lưu và in ảnh dấu vân tay như trên."
    ]
  }
  ```

- **Lưu phiếu** (`POST /api/v1/kiosk/submit`): gửi `fingerprint` và **không** gửi `image` (chữ ký tay). Các phần khác của yêu cầu và kết quả như ký tay: một chữ ký người bệnh cho cả bộ, phiếu `PendingSignature` chờ nhân viên xác nhận. Ví dụ giá trị `fingerprint`:

  ```json
  { "finger": "RightIndex", "consentVersion": "1", "image": "iVBORw0KGgo…" }
  ```

  - `finger`: **chuỗi JSON** đúng từng chữ (phân biệt hoa thường) một trong mười tên `RightThumb`, `RightIndex`, `RightMiddle`, `RightRing`, `RightLittle`, `LeftThumb`, `LeftIndex`, `LeftMiddle`, `LeftRing`, `LeftLittle` (mã ngón 1–10 theo ISO/IEC 19794-4). Số (`2` hay `"2"`), chữ thường (`"rightindex"`), tên khác (`"Thumb"`), nhiều tên cách nhau dấu phẩy, `null` hay kiểu khác đều nhận lỗi ở trường `fingerprint.finger`. Kiosk mặc định `RightIndex`; người bệnh đổi được bằng nút **Dùng ngón khác**.
  - `consentVersion`: phải đúng phiên bản đang dùng (so từng ký tự).
  - `image`: PNG Base64 (có hoặc không có tiền tố `data:image/png;base64,`), **xám 8 bit** (một kênh, không bảng màu, không độ trong, không xen kẽ), mỗi cạnh 100–1000 điểm ảnh, file tối đa 512 KB. Máy chủ không cắt, không tô màu, chỉ ghi lại thành PNG gồm điểm ảnh (bỏ mọi phần dữ liệu khác của file). Ảnh coi là trống khi điểm tối (giá trị dưới 128) chiếm dưới 1% hoặc trên 95% ảnh.

  Lỗi riêng của điểm chỉ, theo thứ tự máy chủ kiểm tra:

  | Thứ tự | Trường hợp | HTTP | `code` | Trường và thông báo |
  |---|---|---|---|---|
  | 1 | Gửi cả `image` (chữ ký tay) lẫn `fingerprint` | `400` | `validation` | `image`: "Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai." |
  | 2 | Máy chủ chưa bật điểm chỉ | `422` | `kiosk.fingerprint_disabled` | "Kiosk chưa bật điểm chỉ. Vui lòng ký tay." |
  | 3 | `finger` không hợp lệ | `400` | `validation` | `fingerprint.finger`: "Ngón tay không hợp lệ." |
  | 4 | `consentVersion` khác phiên bản đang dùng | `422` | `kiosk.fingerprint_consent_outdated` | "Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý." |
  | 5 | Thiếu ảnh | `400` | `validation` | `fingerprint.image`: "Chưa có ảnh điểm chỉ. Vui lòng lấy dấu lại." |
  | 6 | Ảnh không đúng định dạng, kích thước | `400` | `validation` | `fingerprint.image`: "Ảnh điểm chỉ không hợp lệ." |
  | 7 | Ảnh trống hoặc gần như đen hết | `422` | `consent_forms.fingerprint_blank` | "Dấu vân tay chưa rõ. Vui lòng lấy dấu lại." |

  Bước 1–4 chạy sau kiểm tra danh sách mẫu và độ dài lời xác nhận, **trước** khi tra cứu hồ sơ, nên yêu cầu sai không tính vào số lần tra cứu sai. Bước 5–7 chạy sau nhận diện, sau kiểm tra câu trả lời (`400 kiosk.incomplete`) và lời xác nhận bắt buộc, đúng chỗ kiểm tra ảnh chữ ký tay. Các lỗi trên không lưu phiếu nào. Kiosk xử lý: `kiosk.fingerprint_consent_outdated` thì tải lại cấu hình và đưa người bệnh về màn hình đồng ý; `kiosk.fingerprint_disabled` thì chuyển sang ký tay; lỗi lưu nào cũng xóa ảnh vừa lấy.
- **Nhật ký audit** (không bao giờ có ảnh; test kiểm `AuditLogs` không chứa chuỗi PNG Base64):
  - `ConsentForms.PatientSigned` của từng phiếu: như ký tay trên kiosk (`decision`, `signer`, `bundle`, `kiosk`, `signedTogether`), thêm `"fingerprint": { "finger": "RightIndex", "consentVersion": "1" }`.
  - `Kiosk.Submitted`: thêm `"fingerprint": true`.
  - Dòng tự động `Create` của chữ ký: thêm `"Finger": 2` (**số nguyên** 1–10, cùng mã ngón ở trên) và `"FingerprintConsentVersion": "1"`; ảnh ghi `"ImagePng": "***"`.
- **Chi tiết phiếu, bộ phiếu** (mục 6c): chữ ký người bệnh có `method: "Fingerprint"`, `finger` (tên ngón, ví dụ `"RightIndex"`) và `fingerprintConsentVersion`. Không có API trả ảnh dấu vân tay. Trang chi tiết và lịch sử phiếu ghi "điểm chỉ (ngón trỏ phải)" (từ quyết định 132 không ghi "tại kiosk": phiếu lập tại kiosk đã có nhãn riêng). Bộ phiếu trả `patientSignatureMethod: "Fingerprint"` cho từng phiếu; thanh bộ phiếu ghi "Người bệnh đã điểm chỉ · chờ …" thay cho "Người bệnh đã ký · chờ …".
- **PDF:** ảnh xám in trong ô ký của người bệnh (không tô màu, không ghép khung, giữ độ nét của máy đọc), dưới họ tên in "Điểm chỉ (ngón trỏ phải)" (hoặc ngón đã dùng) và "Lúc HH:mm, dd/MM/yyyy" thay cho "Ký lúc …"; phiếu tiếng Anh in "Fingerprint (right index finger)" và "At HH:mm, dd/MM/yyyy". Bộ phiếu in "Điểm chỉ chung một lần cho N phiếu: PDT-…, …".

## 6g1. Chương trình điểm chỉ trên kiosk và máy của nhân viên (`http://127.0.0.1:18130`, giao kèo 1, quyết định 130, 132)

Chương trình `KioskFingerprint.Helper` chạy trên chính máy kiosk Windows có máy đọc vân tay (ADR-031; cài theo trien-khai mục 9b), hoặc trên máy tính Windows của nhân viên dùng điểm chỉ ở chế độ ký (quyết định 132; cùng chương trình, cùng giao kèo, cài theo trien-khai mục 9c; bên dưới viết "trang kiosk" cho cả màn hình ký của máy nhân viên). Trang kiosk gọi bằng `fetch` từ trình duyệt; máy chủ không gọi. Không có đăng nhập, không có mã hay header bí mật nào: chương trình chỉ tin header `Host` và `Origin`. Chỉ nghe `127.0.0.1` cổng `18130`, HTTP/1.1, không có header `Server`. Đây là **giao kèo 1** (`contract: 1`); đổi giao kèo thì tăng số, trang kiosk thấy số khác (hoặc trả lời sai dạng) thì coi như chưa dùng được (*Chương trình điểm chỉ khác phiên bản*).

**Kiểm tra mọi yêu cầu**, kể cả `GET /v1/status` và `OPTIONS`, trước khi chạm vào máy đọc, theo thứ tự:

1. `Host` đúng từng ký tự `127.0.0.1:18130`; khác → `403 {"error":"host"}` (chặn DNS rebinding).
2. Có đúng một header `Origin`, bằng đúng từng ký tự `Helper:AllowedOrigin`: địa chỉ trang kiosk khai lúc cài, đã chuẩn hóa như trình duyệt gửi (`https://tên-máy-chủ[:cổng]`, chữ thường, bỏ `:443`, tên miền tiếng Việt đổi sang punycode, không đường dẫn); thiếu hoặc khác → `403 {"error":"origin"}`.
3. `OPTIONS` (preflight): `Access-Control-Request-Method` phải là `GET` hoặc `POST`, `Access-Control-Request-Headers` rỗng hoặc chỉ `Content-Type`; khác → `403 {"error":"preflight"}`.

`403` không kèm header CORS, nên trình duyệt chỉ thấy lỗi mạng và trang kiosk báo *Không kết nối được chương trình điểm chỉ trên máy này*. Yêu cầu bị từ chối được đếm và ghi nhật ký tối đa một dòng mỗi phút (`BTH-DOP DiemChi: đã từ chối … yêu cầu không đúng Host 127.0.0.1:18130 hoặc không đúng địa chỉ trang kiosk; lần gần nhất: …`), để CNTT nhận ra kiosk cài sai địa chỉ trang.

**Header trả về:**

- Mọi phản hồi: `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`.
- Yêu cầu đạt kiểm tra: `Access-Control-Allow-Origin: <đúng địa chỉ trang kiosk>`, `Vary: Origin`.
- Preflight đạt: `204`, `Access-Control-Allow-Origin: <đúng địa chỉ trang kiosk>`, `Access-Control-Allow-Methods: GET, POST`, `Access-Control-Allow-Headers: Content-Type`, `Access-Control-Max-Age: 600`, `Vary: Origin`; thêm `Access-Control-Allow-Private-Network: true` chỉ khi trình duyệt hỏi bằng `Access-Control-Request-Private-Network: true` (trình duyệt cũ).
- Không bao giờ có `Access-Control-Allow-Origin: *` hay `Access-Control-Allow-Credentials`. Trang kiosk gọi với `credentials: 'omit'`, `referrerPolicy: 'no-referrer'`, `redirect: 'error'`, `cache: 'no-store'`.

**`GET /v1/status`** → `200`, ví dụ với máy đọc giả lập trên máy phát triển:

```json
{
  "contract": 1,
  "helperVersion": "1.0.0",
  "ready": true,
  "busy": false,
  "reader": { "model": "Máy đọc (giả lập)", "width": 300, "height": 400, "dpi": 500 },
  "problem": null
}
```

- `ready`: máy đọc dùng được ngay. `reader` chỉ có khi `ready`, ngược lại là `null`. `reader.model` là tên mẫu máy đọc; bảng tên mẫu chưa điền thì là `SecuGen`.
- `busy: true` khi đang có lượt lấy dấu: trả ngay, không chạm máy đọc (`ready: false`, `reader: null`, `problem: null`).
- `problem`: `reader_missing` (chưa cắm máy đọc), `sdk_missing` (không nạp được thư viện SDK), `reader_error` (máy đọc báo lỗi); `null` khi sẵn sàng hoặc đang bận.
- `helperVersion`: phiên bản chương trình (có thể kèm `+` và mã commit, ví dụ `1.0.0+…`), chỉ để xem; trang kiosk không so.

**`POST /v1/capture`**: header `Content-Type: application/json`, thân `{}` (nội dung không dùng). Lấy một ảnh, chờ ngón tay tối đa 15 giây. Thành công → `200`:

```json
{ "contract": 1, "image": "iVBORw0KGgo…", "width": 300, "height": 400, "dpi": 500, "quality": 80 }
```

- `image`: PNG xám 8 bit dạng Base64, không có tiền tố `data:`, chỉ gồm IHDR, IDAT, IEND. Trang kiosk gửi nguyên chuỗi này lên máy chủ (mục 6g).
- `quality`: điểm chất lượng ảnh do SDK tính (0–100); ảnh dưới `SecuGen:QualityMinimum` (mặc định 50) nhận `poor_quality`.

**Lỗi** (thân `{ "error": "<mã>" }`):

| HTTP | `error` | Khi nào | Trang kiosk |
|---|---|---|---|
| `403` | `host`, `origin`, `preflight` | Sai `Host`, `Origin` hoặc preflight (xem trên) | Như không kết nối được |
| `404` | (không có thân) | Đường dẫn khác `/v1/status`, `/v1/capture` | Như trả lời sai giao kèo |
| `405` | (không có thân) | Phương thức khác (ví dụ `POST /v1/status`) | Như trả lời sai giao kèo |
| `409` | `busy` | Đang có lượt lấy dấu khác (mỗi lúc một lượt) | Mời chờ vài giây rồi thử lại |
| `413` | `too_large` | Thân yêu cầu trên 1 KB | Như trả lời sai giao kèo |
| `415` | `content_type` | `Content-Type` không phải `application/json` | Như trả lời sai giao kèo |
| `422` | `no_finger` | Hết 15 giây chưa thấy ngón tay | Mời đặt ngón tay rồi lấy dấu lại, hoặc ký tay |
| `422` | `poor_quality` | Ảnh chưa đủ rõ | Mời lau khô ngón tay, đặt phẳng rồi lấy dấu lại |
| `422` | `fake_finger` | Máy đọc báo ngón giả (khi bật `SecuGen:FakeDetectionLevel`) | Báo chung *Máy đọc chưa nhận được dấu vân tay*, không nói lý do |
| `499` | `cancelled` | Trang kiosk hủy yêu cầu (người bệnh rời màn hình, hết thời gian chờ) | Trình duyệt không nhận được |
| `500` | `reader_error` | Máy đọc hoặc SDK báo lỗi | Tắt điểm chỉ cho lượt này, mời ký tay |
| `503` | `reader_missing`, `sdk_missing` | Chưa cắm máy đọc; không nạp được thư viện SDK | Tắt điểm chỉ cho lượt này, mời ký tay |

**Giới hạn thời gian và tài nguyên:**

| Giới hạn | Giá trị |
|---|---|
| Trang kiosk chờ `GET /v1/status` | 2 giây (quá thì coi như không kết nối được) |
| Trang kiosk chờ `POST /v1/capture` | 20 giây (quá thì hủy yêu cầu, báo như chưa thấy ngón tay) |
| Chương trình chờ ngón tay | 15 giây (`no_finger`) |
| Mỗi lần gọi SDK chờ ngón tay | 1 giây, lặp lại tới hết 15 giây (để hủy được ngay) |
| Máy đọc treo (canh giờ) | quá 30 giây thì chương trình tự thoát mã 4; Task Scheduler bật lại trong vòng 1 phút |
| Header yêu cầu phải tới trong | 5 giây |
| Số kết nối đồng thời | 16 |
| Thân yêu cầu | 1 KB |
| Dừng chương trình | chờ tối đa 5 giây |

Ảnh không bao giờ ghi ra đĩa hay vào nhật ký; nhật ký chỉ ghi kết quả (mã lỗi, thời gian, kích thước, chất lượng ảnh). Cấu hình chỉ đọc từ `appsettings.json` cạnh `KioskFingerprint.Helper.dll` (không đọc tham số dòng lệnh hay biến môi trường); máy đọc giả lập (`Reader:Kind=Simulated`) chỉ chạy ở môi trường Development, bản phát hành luôn là Production.

## 6h. Báo cáo điều dưỡng hằng ngày (`/api/v1/nursing-reports`, quyết định 31, 35, 44, 45, 46, 47, 48, 131)

Khoa lập báo cáo theo bản giấy "Báo cáo công tác điều dưỡng"; Phòng Điều dưỡng tổng hợp theo bản giấy "Tổng kết báo cáo Phòng Điều dưỡng hằng ngày". Ngày là ngày của bệnh viện (`yyyy-MM-dd`). Khi HIS lỗi, mỗi khoa nhập số liệu HIS thuộc nhiệm vụ của khoa (`PUT /his-entry`); Phòng Điều dưỡng không nhập thay, chỉ tổng hợp (quyết định 35).

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/form?kind=` | Đăng nhập | Mẫu báo cáo khoa của một loại khoa (`kind`: `Clinical`, `Outpatient`, `DayTreatment`, `Procedure`; bỏ trống là `Clinical`; xem **Mẫu theo loại khoa** dưới bảng): `{ title, category, sections: [{ title, valueKey, items: [{ key, label, carryOver, since, formula, sumOf, legacy }], wardTables }], checks: [{ key, label, inSummary }], issueLabel, okLabel, notesLabel, maxValue, notesMaxLength, kind }`. `valueKey`: dòng tiêu đề mục là ô nhập (mục IV. ADR). `since`: phiên bản mẫu thêm dòng này (5: `apheresisWbc`, `apheresisStemCell`, `apheresisLymphocyte`, `lymphNodeBiopsy`, `skinBiopsy` của mục III, quyết định 167; 4: `privateRoomPatients` "Số NB bao phòng" của mục VI, quyết định 54; 3: `previousDayPatients` của mục VI, quyết định 46; 2: `foreignPatients`, `transfersOutYesterday`, quyết định 44; 1: có từ đầu). `formula`: dòng khoa không nhập, máy chủ tính khi lưu (quyết định 46), `{ base, add: [khóa], subtract: [khóa] }` = `base` + các dòng `add` − các dòng `subtract` (ô trống tính 0; `base` trống thì chưa tính); hiện chỉ `currentPatients` = `previousDayPatients` + `admissionsFromClinic` + `admissionsByTransfer` + `newAdmissions` (quyết định 188) − `dischargesYesterday` − `transfersOutYesterday`; dòng khác `formula: null`. `hint`: câu nhắc hiện dưới ô nhập, không in (quyết định 189; hiện chỉ hai dòng nhập khoa), dòng khác `null`. `legacy: true`: dòng cũ đã thay bằng dòng khác, chỉ hiện và in khi báo cáo đã lưu có số ở dòng này; hiện chỉ `apheresis` "NB chiết tách (BC, HT,...)" (quyết định 167) |
| GET | `/daily?date=&departmentId=` | `nursingreports.submit` (khoa mình; thêm `scope.all_departments` thì mọi khoa; khoa được ủy quyền, xem dưới) hoặc `nursingreports.read`/`manage` (mọi khoa) | Báo cáo của khoa trong ngày; bỏ trống `departmentId` là khoa chính của người dùng (tài khoản nhiều khoa chọn được từng khoa của mình). Chưa có thì `status: "New"`, `id: null`, điền sẵn các dòng `carryOver` (nhân sự, chỉ tiêu) theo báo cáo đã gửi gần nhất (`carriedOverKeys`). Trả `{ id, departmentId, departmentName, reportDate, status, values, checks, notes, canEdit, canReopen, updatedBy, updatedAtUtc, submittedBy, submittedAtUtc, reopenedBy, reopenedAtUtc, reopenReason, carriedOverKeys, carriedOverFrom, isReportingDepartment, hisEntry, reportVisible, formKind, wards }` (`formKind`, `wards`: quyết định 131, xem **Mẫu theo loại khoa**). `submittedBy` của báo cáo gửi theo ủy quyền: "Họ tên (được Người ủy quyền ủy quyền)"; `hisEntry.updatedBy` cũng vậy. `reportVisible: false`: người chỉ được ủy quyền nhập số liệu HIS (quyết định 48), không xem báo cáo của khoa: `values`, `checks`, `notes` trống, chỉ dùng `hisEntry`. `hisEntry` (số liệu HIS khoa nhập khi HIS lỗi; `null` khi khoa không có dòng nào phải nhập): `{ lines: [{ key, label, value, hisValue }], canEdit, hisHasValues, hisUpdatedAtUtc, updatedBy, updatedAtUtc }`; `hisValue` là số lấy từ HIS của ngày (nếu có). Báo cáo mới còn điền sẵn `previousDayPatients` bằng `currentPatients` của báo cáo đã gửi gần nhất trước ngày báo cáo, kể cả khi ngày hôm trước khoa chưa gửi (có trong `carriedOverKeys`; quyết định 46, 69). `carriedOverFrom`: ngày (`YYYY-MM-DD`) của báo cáo đã gửi dùng để điền sẵn, `null` khi không điền sẵn |
| PUT | `/his-entry` | `nursingreports.submit` (khoa mình; thêm `scope.all_departments` thì mọi khoa; người được ủy quyền nhập số liệu HIS) | `{ departmentId?, reportDate, values: { key: số \| null } }`: khoa nhập số liệu HIS của ngày khi HIS lỗi. Khoa phải báo cáo nhập `waitingAdmission` của khoa mình; khoa được giao (`PUT /departments`, `hisEntry`) nhập các chỉ số được giao. Lưu riêng, không khóa theo báo cáo đã gửi; ô `null` là xóa số đã nhập; ghi nhật ký. Trả báo cáo như `GET /daily`. Dòng không được giao hoặc số ngoài 0–99.999 → `400 values.{key}`; khoa không có dòng nào phải nhập → `422 nursing_reports.no_his_entry`; khoa khác khoa mình → `403`; ngày sau hôm nay hoặc quá 366 ngày → `400 reportDate` |
| PUT | `/daily` | `nursingreports.submit` (khoa mình, hoặc khoa được ủy quyền báo cáo) | `{ departmentId?, reportDate, values: { key: số \| null }, checks: { key: "ok" \| "issue" \| null }, notes, submit, formKind?, wards? }`: tạo hoặc sửa báo cáo của khoa trong ngày (`formKind`, `wards`: quyết định 131, xem **Mẫu theo loại khoa**); `submit: true` thì gửi luôn và khóa. Gửi theo ủy quyền thì báo cáo ghi ủy quyền đã dùng (cột `SubmittedDelegationId`). Số từ 0 đến 99.999; gửi thì phải chọn đủ phần tick (`400 checks`). `currentPatients` gửi lên bị bỏ qua: máy chủ tính theo `formula` (quyết định 46); gửi báo cáo mà thiếu `previousDayPatients` → `400 values.previousDayPatients` ("Nhập Số NB ngày hôm trước để tính Số NB hiện tại."); kết quả âm hoặc quá 99.999 → `400 values.currentPatients`. Khoa khác khoa mình → `403`; khoa chưa có trong danh sách báo cáo → `422 nursing_reports.department_not_reporting`; đã gửi → `422 nursing_reports.submitted`; ngày sau hôm nay hoặc quá 366 ngày → `400 reportDate` |
| POST | `/{id}/reopen` | `nursingreports.manage` | `{ reason }` (bắt buộc, ≤ 500 ký tự): mở lại báo cáo đã gửi về nháp để khoa sửa và gửi lại (nút **Trả lại khoa** trên giao diện, quyết định 36). Chưa gửi → `422 nursing_reports.not_submitted` |
| GET | `/{id}/pdf` | như `GET /daily` | PDF báo cáo khoa theo bố cục bản giấy (chân trang ghi đã gửi lúc, bởi ai hoặc "Bản nháp") |
| GET | `/summary?date=` | `nursingreports.read` | Bảng tổng hợp: `{ reportDate, columns, rows: [{ departmentId, departmentCode, departmentName, isReporting, reportId, status, submittedBy, submittedAtUtc, cells }], totals, outpatient, procedures, imaging, situation: [{ key, label, text, issueDepartments }], incidents: [{ departmentId, departmentCode, departmentName, text }], statistics: { hisAvailable, hasValues, source, updatedAtUtc, updatedBy, entries, usesDepartmentEntries }, submittedCount, reportingCount, reporters: { outpatient, procedures, imaging, situation, incidents } }`. Chỉ báo cáo đã gửi được tính. `departmentCode` là tên viết tắt của khoa, chưa đặt thì mã khoa (in ở cột khoa phòng; quyết định 44, 45). `rows` theo thứ tự Phòng Điều dưỡng xếp (`PUT /departments`), khoa chưa xếp theo `departmentCode`; `incidents` và người báo cáo của mục C, E, F cùng thứ tự. `submittedBy` là cột "Người báo cáo". Ô của dòng mẫu thêm sau khi khoa gửi (`since` lớn hơn phiên bản mẫu của báo cáo) là `null`. Dòng mục B, C, D: `{ key, label, value, enteredBy }`; `enteredBy` là tên viết tắt (hoặc mã) của khoa đã nhập tay số đó khi HIS lỗi. `reporters`: người báo cáo mục B–F, dạng "Họ tên (tên viết tắt hoặc mã khoa)" cách nhau bởi "; " (B, D: người khoa nhập tay hoặc "Họ tên (lấy từ HIS)"; C, E, F: người gửi báo cáo của khoa có số PTTT, báo "Không ổn", có phần nhập thêm, không khoa nào có thì "Các khoa đã gửi báo cáo (cột Người báo cáo, mục A)"); `null` khi mục chưa có số liệu. `entries`: các khoa phải nhập tay khi HIS lỗi `[{ departmentId, departmentName, keys, enteredAtUtc, enteredBy, enteredByDelegator }]` (`enteredAtUtc: null` là chưa nhập; `enteredByDelegator`: người ủy quyền khi người nhập làm theo ủy quyền, không thì `null`), để Phòng Điều dưỡng nhắc khoa. Ủy quyền (quyết định 48): `submittedBy` và `reporters` ghi người được ủy quyền kèm "được … ủy quyền", ví dụ "Điều dưỡng B (NOI, được Điều dưỡng A ủy quyền)" (cả PDF và Excel); `delegations`: ủy quyền còn hiệu lực (chưa hủy) trong ngày tổng hợp `[{ departmentId, departmentCode, departmentName, delegateName, delegatorName, startDate, endDate, contents }]`, theo tên viết tắt của khoa. Số lấy từ HIS dùng trước; ô HIS không có số mới dùng số khoa nhập |
| GET | `/summary/pdf?date=`, `/summary/xlsx?date=` | `nursingreports.read` | Bảng tổng hợp dạng PDF (bố cục bản giấy) và Excel (`.xlsx`, số ghi dạng số) |
| GET | `/dashboard?to=&days=` | `nursingreports.read` | Dashboard điều dưỡng (quyết định 47): báo cáo **đã gửi** của `days` ngày (1–92, mặc định 30) đến hết ngày `to` (bỏ trống là hôm nay; ngày sau hôm nay → `400 to`; `days` ngoài 1–92 → `400 days`). Trả `{ from, to, reportingCount, days: [{ date, submitted, values, patientChange, beds, bedPatients, issueDepartments, incidents }], departments: [{ departmentId, code, name, isReporting, bedCount, submittedDays, submitted, values, issues, hasIncident }], checks: [{ key, label, issueCount, lastDayDepartments }] }`. `values`: tổng các chỉ số `previousDayPatients`, `currentPatients`, `admissions` (nhập khoa từ PK + do CK; báo cáo trước quyết định 38 dùng số tổng cũ), `admissionsFromClinic`, `admissionsByTransfer`, `dischargesYesterday`, `transfersOutYesterday`, `careLevel1`, `ventilated`, `monitored`, `oxygen`, `noBed`, `adr`; ô trống của báo cáo đã gửi tính 0, dòng mẫu thêm sau khi khoa gửi và ngày chưa khoa nào gửi là `null`. `patientChange`: Số NB hiện tại trừ Số NB ngày hôm trước trên các báo cáo có cả hai số. `beds`, `bedPatients`: số giường (đang cài) và Số NB hiện tại của các khoa đã gửi có số giường. `issueDepartments`: số khoa báo "Không ổn" ít nhất một dòng (cả 8 dòng tick); `incidents`: số báo cáo có phần nhập thêm (không trả nội dung). `departments`: khoa phải báo cáo và khoa đã gửi trong kỳ, theo thứ tự bảng tổng hợp; số liệu của ngày cuối kỳ (`submitted: false` thì `values` rỗng), `issues` là khóa dòng tick "Không ổn" ngày cuối, `submittedDays` là số ngày đã gửi trong kỳ. `checks`: số lượt "Không ổn" trong kỳ theo dòng tick (mỗi báo cáo một lượt), `lastDayDepartments` là tên viết tắt các khoa báo ngày cuối |
| POST | `/statistics/refresh` | `nursingreports.manage` | `{ reportDate }`: lấy số liệu HIS của ngày (thay số HIS cũ của ngày) và lưu lại. Số khoa nhập tay vẫn giữ, chỉ dùng cho ô HIS không có số. Trả `{ summary, unmatchedDepartmentCodes }`. Chưa cấu hình API thông tin người bệnh → `422 nursing_reports.his_disabled`; HIS lỗi hoặc chưa có câu truy vấn → `422 nursing_reports.his_unavailable` |
| GET | `/departments` | `nursingreports.manage` | Các khoa: `[{ departmentId, code, name, shortName, isActive, isReporting, bedCount, hisIndicators, formKind, listedInOutpatientTables }]` (`formKind`, `listedInOutpatientTables`: quyết định 131, xem **Mẫu theo loại khoa**); `shortName`: tên viết tắt in trên bảng tổng hợp (`null` thì in `code`; quyết định 45); `hisIndicators`: các chỉ số mục B, D khoa được giao nhập khi HIS lỗi. Khoa phải báo cáo đứng trước theo thứ tự trên bảng tổng hợp, rồi các khoa khác theo tên. Gồm khoa đang dùng và khoa ngừng sử dụng còn trong danh sách báo cáo hoặc còn được giao chỉ số (`isActive: false`, ví dụ khoa không còn trong danh mục lấy từ HIS); khi lưu phải bỏ các khoa này |
| PUT | `/departments` | `nursingreports.manage` | `{ items: [{ departmentId, bedCount, formKind?, listedInOutpatientTables? }], hisEntry?: { chỉ số: departmentId \| null }, shortNames?: { departmentId: tên viết tắt \| null } }` (`formKind`, `listedInOutpatientTables`: quyết định 131, xem **Mẫu theo loại khoa**): danh sách khoa phải báo cáo và số giường thực kê (khoa không có trong danh sách thì bỏ ra); thứ tự trong `items` là thứ tự trên bảng tổng hợp (quyết định 45). `shortNames`: chỉ các khoa đổi tên viết tắt (bỏ khoảng trắng hai đầu, chuẩn Unicode dựng sẵn; trống hoặc `null` là bỏ, in lại mã khoa; khoa không có trong `shortNames` giữ nguyên). Tên viết tắt quá 20 ký tự, có ký tự điều khiển, của khoa ngừng sử dụng, hoặc trùng tên viết tắt/mã của khoa đang dùng khác (không phân biệt hoa thường) → `400 shortNames.{departmentId}`, ví dụ: Tên viết tắt "kb" trùng với Khoa Khám bệnh (KKB). Có lỗi thì không lưu gì. `hisEntry`: khoa nhập tay từng chỉ số mục B, D khi HIS lỗi, gửi đủ cả bảng (chỉ số không có hoặc `null` là chưa giao; bỏ cả `hisEntry` thì giữ nguyên). Chỉ số lạ hoặc khoa ngừng dùng → `400 hisEntry.{chỉ số}`; khoa không có, ngừng sử dụng, lặp → `400 items[i].departmentId`, số giường ngoài 0–10.000 → `400 items[i].bedCount`. Lỗi khoa ngừng sử dụng ghi tên và mã khoa, ví dụ "Khoa A (KA) đã ngừng sử dụng (không còn trong danh mục khoa/phòng), bỏ chọn khoa này." |
| GET | `/delegations?all=` | `nursingreports.submit` (ủy quyền mình tạo hoặc được giao); `all=true`: `nursingreports.read`/`manage` | Ủy quyền báo cáo điều dưỡng (quyết định 48), mới tạo trước, tối đa 300: `[{ id, departmentId, departmentCode, departmentName, delegatorUserId, delegatorName, delegateUserId, delegateName, startDate, endDate, contents, reason, status, createdAtUtc, revokedBy, revokedAtUtc, canRevoke }]`. `contents`: `report` (báo cáo của khoa) và/hoặc `hisEntry` (số liệu HIS khi HIS lỗi). `status` so với hôm nay: `Upcoming` (chưa tới ngày), `Active`, `Expired`, `Revoked`. `canRevoke`: người xem hủy được (người ủy quyền hoặc `nursingreports.manage`; ủy quyền chưa hủy, chưa hết hạn). Không có quyền nào → `403` |
| GET | `/delegations/candidates` | `nursingreports.submit` | Người có thể được ủy quyền: tài khoản đang dùng, thuộc một khoa, có vai trò được quyền `nursingreports.submit` (khoa bất kỳ), trừ chính mình: `[{ userId, fullName, title, departmentName }]`, theo tên |
| POST | `/delegations` | `nursingreports.submit` | `{ departmentId?, delegateUserId, startDate, endDate, report, hisEntry, reason? }`: ủy quyền một khoa của mình (bỏ trống là khoa chính) cho người khác, từ ngày đến ngày (tính cả hai ngày). Lỗi `400`: khoa không phải khoa của mình hoặc ngừng sử dụng → `departmentId`; không chọn nội dung, ủy quyền báo cáo cho khoa chưa có trong danh sách khoa báo cáo, ủy quyền số liệu HIS cho khoa không có dòng phải nhập → `contents`; chính mình hoặc không phải người có thể được ủy quyền → `delegateUserId`; ngày bắt đầu trước hôm nay → `startDate`; ngày kết thúc trước ngày bắt đầu hoặc quá 366 ngày → `endDate`; lý do quá 200 ký tự → `reason`. Trả ủy quyền như `GET /delegations` |
| POST | `/delegations/{id}/revoke` | người ủy quyền, hoặc `nursingreports.manage` | Hủy ủy quyền: người được ủy quyền không làm được nữa; báo cáo đã gửi theo ủy quyền vẫn ghi ủy quyền. Không phải người trong ủy quyền và không có quyền xem mọi ủy quyền → `404 nursing_delegations.not_found`; người được ủy quyền tự hủy, hoặc Phòng Điều dưỡng chỉ có quyền xem → `403 nursing_delegations.forbidden`; đã hủy → `422 nursing_delegations.revoked`; đã hết hạn → `422 nursing_delegations.expired` |

Từ quyết định 35, Phòng Điều dưỡng không còn nhập tay số liệu HIS: `PUT /statistics` đã bỏ (`404`/`405`).

**Mẫu theo loại khoa (quyết định 131):** mỗi khoa phải báo cáo dùng một mẫu báo cáo: `Clinical` (Lâm sàng; mặc định, là mẫu có từ trước, không đổi), `Outpatient` (khoa Khám bệnh), `DayTreatment` (khoa Điều trị ban ngày) hoặc `Procedure` (bộ phận Thủ thuật, quyết định 168). Phòng Điều dưỡng chọn mẫu cho từng khoa ở `PUT /departments` (`items[].formKind`; cột `FormKind` của bảng `NursingReportDepartments`, migration `AddNursingReportFormKind`).

- **`GET /form?kind=`:** tên hoặc số không phải một trong bốn mẫu → `400` (`errors.kind`). Dòng có `sumOf: [khóa]` là **dòng tổng tự cộng, khoa sửa được**: khoa để trống thì máy chủ ghi tổng các dòng `sumOf` có số (không dòng nào có số thì để trống); khoa nhập số thì giữ số khoa nhập, kể cả khi khác tổng. Mục có `wardTables: [{ key, title }]` có các **bảng số liệu theo khoa** in sau các dòng của mục: mỗi khoa trong `wards` của báo cáo một ô số; `key` là tên ô (`waiting`, `noBed`).
- **Mẫu `DayTreatment`:** như `Clinical`, khác ba chỗ ở mục III: dòng `after16h` ghi "NB còn sau 16h00:" và là dòng tổng (`sumOf`) của bốn dòng con `after16hTt` "1/ NB còn sau 16h00 (TT)", `after16hTm` "2/ NB còn sau 16h00 (TM)", `after16hHtl` "3/ NB còn sau 16h00 (HTL)", `after16hPhlebotomy` "4/ NB còn sau 16h00 (Rút máu)" (hai dòng sau là dòng mới); dòng `chemicalInfusion` ghi "NB tiêm truyền hóa chất". Tổng quá 99.999 → `400 values.after16h`.
- **Mẫu `Outpatient`:** `category` là "Khoa Khám bệnh". Mục I như `Clinical`; mục II không có `shift1`, `shift2`; mục III có 7 dòng (`transfusedToday`, `bloodProductsToday`, `visits` "TSNB đến khám", `phlebotomy`, `injections`, `after1530` "NB còn sau 15h30", `chemicalInfusion`) và hai bảng theo khoa (`waiting` "Số lượng BN chờ nhập viện:", `noBed` "Số lượng người bệnh chưa có giường"); mục V như `Clinical`; không có mục IV (ADR) và mục VI (số mục nhảy từ III sang V như bản giấy). Phần tick 5 dòng: `professional`, `patientFeedback`, `security`, `facilities`, `speakers`.
- **Số chưa có giường (quyết định 191):** ô `noBed` của bảng tổng hợp và dashboard lấy từ `wards[].noBed` của báo cáo `Outpatient` **đã gửi** trong ngày (ô trống tính 0), kể cả khi khoa đó chưa gửi báo cáo; chưa có báo cáo `Outpatient` đã gửi hoặc khoa không có trong `wards` thì `null`. Dòng `noBed` của mẫu `Clinical`, `DayTreatment` là dòng cũ (`legacy`). Ngày mà báo cáo `Outpatient` gửi bằng phiên bản mẫu trước 6 giữ số khoa tự nhập.
- **Mẫu `Procedure` (quyết định 168):** dòng của mẫu `Clinical`, chỉ có mục I; mục II không có `shift1`, `shift2`; mục III có 17 dòng (`oxygen`, `monitored`, `apheresisWbc`, `apheresisStemCell`, `apheresisLymphocyte`, `boneMarrow`, `marrowBiopsy`, `lymphNodeBiopsy`, `skinBiopsy`, `lumbarPuncture`, `hickman`, `btdd`, `catheterRemoval`, `anesthesia`, `cvp`, `paracentesis`, `thoracentesis`). Không có mục IV, V, VI, nên gửi không cần `previousDayPatients` và các cột người bệnh nội trú trên bảng tổng hợp để trống. Phần tick 6 dòng: `professional`, `drugSupply`, `hospitalFees`, `patientFeedback`, `security`, `facilities`.
- **Mẫu của một báo cáo không đổi:** báo cáo ghi mẫu lúc lập (`FiguresJson` thêm `"kind"` khi mẫu khác `Clinical`; báo cáo mẫu `Clinical` lưu đúng như trước). `GET /daily` trả `formKind` là mẫu của báo cáo đã có, hoặc mẫu khoa đang cài khi chưa có báo cáo; giao diện gọi `GET /form?kind=<formKind>` để dựng màn hình. Phòng Điều dưỡng đổi mẫu của khoa thì báo cáo đã lập (kể cả bản nháp) vẫn đọc, kiểm tra, in theo mẫu cũ; báo cáo lập sau đó dùng mẫu mới. Báo cáo mới chỉ điền sẵn các dòng `carryOver` mà mẫu của nó có.
- **`PUT /daily`:** `formKind` (tùy chọn) là mẫu màn hình đang hiện; khác mẫu của báo cáo → `409 nursing_reports.form_changed` ("Mẫu báo cáo của khoa vừa được đổi. Vui lòng tải lại trang rồi nhập lại."), không lưu gì; bỏ trống thì không kiểm tra. `values`, `checks` chỉ nhận khóa của mẫu của báo cáo: khóa của mẫu khác → `400 values.{key}` ("Dòng số liệu không có trong mẫu báo cáo."), `400 checks.{key}`. Gửi báo cáo phải chọn đủ phần tick **của mẫu đó** (mẫu `Outpatient`: 5 dòng); công thức `currentPatients` chỉ áp dụng cho mẫu có dòng đó.
- **`wards` (chỉ mẫu `Outpatient`; mẫu khác luôn là `[]`):** `GET /daily` trả `wards: [{ departmentId, name, waiting, noBed }]` là các dòng của hai bảng theo khoa, theo thứ tự in; `name` là tên viết tắt của khoa (chưa đặt thì mã khoa). Báo cáo **chưa gửi** (kể cả chưa có): các khoa Phòng Điều dưỡng đang chọn (`listedInOutpatientTables`; khoa phải báo cáo, đang dùng, không dùng mẫu `Outpatient`) theo thứ tự và tên hiện tại trên bảng tổng hợp, kèm số đã lưu; rồi các khoa đã lưu còn số mà nay không còn được chọn (tên lúc lưu), để không giấu số đã nhập. Báo cáo **đã gửi**: đúng các dòng và tên lúc gửi, nên bản in không đổi khi khoa đổi tên viết tắt hay bị bỏ khỏi bảng. `PUT /daily` nhận `wards: [{ departmentId, waiting, noBed }]` (số 0–99.999 hoặc `null`), chỉ các khoa `GET /daily` đang trả: khoa khác → `400 wards[i].departmentId` ("Khoa không có trong bảng của mẫu Khám bệnh."), khoa lặp → `400 wards[i].departmentId`, số ngoài khoảng → `400 wards[i].waiting`, `wards[i].noBed`; mẫu không có bảng theo khoa mà gửi `wards` có dòng → `400 wards` ("Mẫu báo cáo này không có bảng theo khoa."). Bỏ `wards`, hoặc không gửi một khoa, thì hai ô của khoa đó để trống. Số liệu quá dài vì bảng có quá nhiều khoa → `400 wards`.
- **`/departments`:** `GET` trả `formKind` và `listedInOutpatientTables` của từng khoa (khoa không phải báo cáo: `Clinical`, `false`). `PUT` nhận `items[].formKind` và `items[].listedInOutpatientTables`; bỏ trống thì khoa đang có trong danh sách giữ nguyên, khoa mới thêm dùng `Clinical` và không có trong bảng (yêu cầu của bản giao diện cũ, không có hai trường này, không làm mất cài đặt). Khoa dùng mẫu `Outpatient` mà được chọn vào bảng → `400 items[i].listedInOutpatientTables` ("Khoa dùng mẫu Khám bệnh không nằm trong bảng của chính mẫu này."); khoa đang có trong bảng chuyển sang mẫu `Outpatient` thì tự ra khỏi bảng; `formKind` là số không ứng với mẫu nào → `400 items[i].formKind` (tên lạ bị từ chối ngay khi đọc yêu cầu, `400`).
- **Bảng tổng hợp, dashboard, số liệu HIS không đổi nguồn (trừ số chưa có giường, quyết định 191):** số của bảng `waiting` và dòng `visits`, `after1530` **chỉ in trên báo cáo của khoa Khám bệnh**, không cộng vào bảng tổng hợp; cột "NB PK chờ nhập viện", mục B "TSNB đến khám" vẫn lấy từ HIS hoặc số khoa nhập khi HIS lỗi (`PUT /his-entry`) như trước. Ô của dòng mà mẫu của khoa không có là `null` (để trống, không ghi 0); cột "Số ca đi ngoại viện" chỉ `null` khi mẫu không có dòng nào của mục V. Mục E và dashboard duyệt phần tick của mọi mẫu; khoa dùng mẫu `Outpatient` chỉ tính 5 dòng của mẫu. PDF báo cáo khoa in theo mẫu của báo cáo (tên khoa ở góc phải, các mục, hai bảng theo khoa, phần tick).

**Làm theo ủy quyền (quyết định 48):** người được ủy quyền (có quyền `nursingreports.submit`) dùng `GET /daily`, `PUT /daily`, `PUT /his-entry`, `GET /{id}/pdf` với `departmentId` là khoa được ủy quyền, chỉ khi **hôm nay và ngày báo cáo đều trong thời gian ủy quyền** và đúng nội dung được ủy quyền (`report` cho báo cáo của khoa, `hisEntry` cho số liệu HIS); ngoài thời gian, đã hủy hoặc sai nội dung → `403`. Báo cáo gửi và số liệu HIS nhập theo ủy quyền lưu mã ủy quyền (`SubmittedDelegationId`, `DelegationId`) để bảng tổng hợp ghi "được … ủy quyền" kể cả sau khi ủy quyền hết hạn hoặc bị hủy. Phòng Điều dưỡng trả lại khoa như thường.

**Chỉ số HIS** (cột `Indicator` của câu truy vấn `PatientInfo__DailyStatisticsQuery`): `outpatientVisits` (B. TSNB đến khám), `ultrasound`, `echocardiography`, `ecg`, `xray`, `ct`, `mri` (D. CĐHA) tính toàn viện (trả theo khoa thì cộng lại); `waitingAdmission` (NB PK chờ nhập viện) theo khoa, cột `DepartmentCode` trùng mã khoa trong phần mềm phiếu (không phân biệt hoa thường; mã không khớp được trả lại ở `unmatchedDepartmentCodes`).

**Bảng tổng hợp:** "Số ca đi ngoại viện" là tổng 4 dòng mục V. Mục E: "Ổn" khi mọi khoa đã gửi báo ổn, "Không ổn: <mã khoa>" khi có khoa báo sự cố, trống khi chưa khoa nào gửi. Mục F: phần nhập thêm của khoa có ghi. PDF và Excel có cột "Người báo cáo" cuối bảng A, dòng "Người báo cáo: …" dưới mỗi mục B–F và chỗ ký "PHÒNG ĐIỀU DƯỠNG" cuối bảng (quyết định 44). `columns` của bảng A có 15 cột số; cột `admissions` ("Nhập mới", quyết định 194) là tổng `admissionsFromClinic` và `admissionsByTransfer` của báo cáo khoa (báo cáo trước quyết định 38: số tổng cũ); cột `privateRoomPatients` ("Bao phòng") ngay sau `foreignPatients` (quyết định 54). Mục F trong PDF và Excel: phần nhập thêm của một khoa được chia thành nhiều dòng bảng, mỗi dòng tối đa 1.000 ký tự và 20 dòng chữ, chia ở chỗ xuống dòng hoặc dấu cách (không cắt giữa từ, trừ từ dài hơn 1.000 ký tự); dòng đầu ghi mã khoa, các dòng sau ghi `<mã khoa> (tiếp)` (quyết định 56). Lý do: một dòng bảng PDF không tách sang trang sau, một dòng Excel cao tối đa 409 điểm; để cả phần nhập thêm trong một dòng thì chỉ in được khoảng 5.000 ký tự đầu. API `GET /summary` không đổi (`incidents[].text` là cả phần nhập thêm). Số liệu khoa lưu ở `FiguresJson` dạng `{ "values": {…}, "checks": {…}, "form": 6 }`; `form` là phiên bản mẫu lúc lưu (hiện là 6; báo cáo lưu trước quyết định 44 không có, tính là 1); cột của dòng mẫu thêm sau phiên bản đó (`since` lớn hơn `form`) để trống (`null`), không ghi 0. Phần nhập thêm có thể có thông tin người bệnh: lưu mã hóa (cột `NotesEncrypted`), nhật ký chỉ ghi `***`.


## 6i. Phân công kiểm thử (`/api/v1/testing/assignments`, quyết định 49)

Người quản lý kiểm thử (`testing.manage`) phân công từng tính năng mới cho từng người, mỗi người một khoảng thời gian; người được phân công gửi báo cáo bắt buộc. Ngày là ngày của bệnh viện (`yyyy-MM-dd`). Phân công `{ id, version, feature, instructions, assigneeUserId, assigneeName, assigneeDepartment, startDate, dueDate, status, result, findings, suggestions, reportedAtUtc, late, reviewNote, reviewedBy, reviewedAtUtc, createdBy, createdAtUtc, cancelledBy, cancelledAtUtc, canReport, canEdit }`: `status` so với hôm nay `Upcoming` (chưa tới ngày bắt đầu), `InProgress`, `Overdue` (quá hạn chưa báo cáo), `Reported`, `Cancelled`; `result` `Passed`, `PartiallyPassed`, `Failed` hoặc `null`; `late`: báo cáo gửi sau hạn; `canReport`: người xem là người được phân công và gửi (sửa) được báo cáo; `canEdit`: người quản lý còn sửa, hủy được (chưa báo cáo).

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `?version=` | `testing.manage` | Phân công của một đợt (bỏ trống là mọi đợt), mới tạo trước, tối đa 2.000: `{ items, versions }`; `versions`: các đợt đã có, đợt mới phân công trước |
| GET | `/mine` | Đăng nhập | Việc kiểm thử của người đang đăng nhập: chưa báo cáo trước (hạn gần trước), rồi đã báo cáo, đã hủy |
| GET | `/candidates` | `testing.manage` | Người có thể được phân công: tài khoản đang dùng có vai trò, trừ tài khoản kiosk: `[{ userId, fullName, title, departmentName }]`, theo tên |
| POST | `` | `testing.manage` | `{ version, feature, instructions?, assignees: [{ userId, startDate, dueDate }] }`: phân công một tính năng cho nhiều người (1–50), mỗi người một thời gian. Trả các phân công vừa tạo. Lỗi `400`: thiếu hoặc quá dài `version` (≤ 100), `feature` (≤ 200), `instructions` (≤ 4.000); không có người hoặc quá 50 → `assignees`; người không phải tài khoản đang dùng có vai trò (hoặc là kiosk), hoặc lặp lại → `assignees[i].userId`; hạn trước ngày bắt đầu, hạn trước hôm nay, quá 366 ngày → `assignees[i].dueDate` |
| PUT | `/{id}` | `testing.manage` | `{ version, feature, instructions?, startDate, dueDate }`: sửa phân công chưa báo cáo. Đã báo cáo → `422 testing.reported`; đã hủy → `422 testing.cancelled`; lỗi ngày → `400 dueDate` |
| POST | `/{id}/cancel` | `testing.manage` | Hủy phân công chưa báo cáo (`422 testing.reported`, `422 testing.cancelled`) |
| PUT | `/{id}/report` | Người được phân công | `{ result, findings?, suggestions? }`: gửi hoặc sửa báo cáo. Người khác → `404`; trước ngày bắt đầu → `422 testing.not_started`; đã có hướng xử lý → `422 testing.reviewed`; đã hủy → `422 testing.cancelled`; thiếu kết quả → `400 result`; chưa đạt mà không ghi lỗi → `400 findings`; `findings`, `suggestions` ≤ 4.000 ký tự. Gửi sau hạn vẫn nhận (`late: true`) |
| POST | `/{id}/review` | `testing.manage` | `{ note }` (≤ 2.000 ký tự): ghi hoặc sửa hướng xử lý; người kiểm thử không sửa báo cáo được nữa. Chưa có báo cáo → `422 testing.not_reported` |
| GET | `/xlsx?version=` | `testing.manage` | Excel phân công và báo cáo của một đợt (bỏ trống là mọi đợt): đợt, tính năng, nội dung, người kiểm thử, khoa/phòng, từ ngày, hạn, trạng thái, kết quả, lỗi, đề xuất, giờ gửi (giờ Việt Nam), trễ hạn, hướng xử lý, người ghi hướng xử lý; trang 2 ghi đợt, số phân công, người xuất, thời điểm xuất |

Lỗi phát hiện và đề xuất lưu mã hóa (cột `FindingsEncrypted`, `SuggestionsEncrypted`), vì người kiểm thử tự ghi và có thể nhắc tới người bệnh khi kiểm thử trên dữ liệu thật. Mỗi lần tạo, sửa, hủy, báo cáo, ghi hướng xử lý ghi nhật ký hệ thống.

## 6j. Sổ nội kiểm đường huyết tại giường (`/api/v1/qc`, quyết định 57)

Sổ theo dõi kết quả nội kiểm theo mẫu giấy CT-ĐHTG/BM01 (lần ban hành 03): mỗi máy đo của một khoa có một **sổ tháng**. Danh mục khai báo theo từng khoa (`qc.manage`: khoa mình; có thêm `qc.review` hoặc `scope.all_departments` thì mọi khoa; quyết định 138); khoa lâm sàng ghi kết quả của khoa mình (`qc.record`; có thêm `scope.all_departments` thì mọi khoa); Khoa HSH xem xét từng ngày, trả lại ngày hoặc sổ, xác nhận sổ tháng (`qc.review`, mọi khoa). Ngày là ngày của bệnh viện (`yyyy-MM-dd`), tháng dạng `yyyy-MM`. Không có lệnh xóa. Mọi thay đổi ghi nhật ký hệ thống (`QcMeter`, `QcLot`, `QcBook`, `QcRun`, `QcDayReview`). Vi phạm quy tắc của sổ trả `422 qc.rule` kèm lời nhắn; hai người cùng lúc thay đổi một sổ thì người sau nhận `409` (tải lại rồi làm lại). Tài khoản không có `qc.record` lẫn `qc.review` → `403`; sổ của khoa khác (không có `qc.review`) → `404`.

**Danh mục.** Máy `{ id, departmentId, departmentName, model, serialNumber, isActive, createdAtUtc }`: số seri không trùng. Lô `{ id, departmentId, departmentName, kind, productName, lotNumber, expiryDate, level, rangeLow, rangeHigh, unit, isActive, createdAtUtc }`: `kind` `TestStrip` (que thử: `level`, `rangeLow`, `rangeHigh`, `unit` là `null`) hoặc `ControlSolution` (dung dịch chứng: `level` 1–3, ngưỡng chấp nhận `rangeLow` < `rangeHigh`, số > 0, tối đa 9999.9, một chữ số thập phân; `unit` `MgPerDl` hoặc `MmolPerL`); số lô không trùng trong cùng khoa, loại và mức; `departmentId` `null` là lô dùng chung cũ chưa gán khoa, chỉ người quản lý mọi khoa thấy. Sửa lô chỉ áp dụng cho kết quả ghi sau; kết quả đã ghi giữ số lô, hạn dùng, ngưỡng lúc ghi.

**Kết quả** (`run`): ngày thực hiện, que thử `{ lotId, lotNumber, expiryDate, openedOn }`, hai mức dung dịch chứng `control1`, `control2` `{ lotId, level, lotNumber, expiryDate, openedOn, low, high, unit, value, passed, repeatValue, repeatPassed }` (mức thấp hơn ở `control1`), `passed` (cả hai mức trong ngưỡng, tính cả hai đầu), `failureReason`, `hasRepeat`, `repeatPassed`, `performedBy`, `recordedAtUtc`, `late` (ghi sau ngày thực hiện), `replacesRunId`; kết quả đã hủy có `cancelReason`, `cancelledBy`, `cancelledAtUtc`. `canFollowUp`, `canCorrect`: người xem ghi được nguyên nhân và chạy lại, ghi điều chỉnh.

**Sổ** `{ id, meterId, meterLabel, departmentId, departmentName, year, month, status, submittedBy, submittedAtUtc, confirmedBy, confirmedAtUtc, returnReason, returnedBy, returnedAtUtc, header, days, availableLots, defaults, actions }`: `status` `Open` (khoa đang ghi), `Submitted` (khoa đã gửi), `Confirmed` (Khoa HSH đã xác nhận, khóa hẳn); `header` `{ strips, controls1, controls2 }`: lô đã dùng trong tháng (theo kết quả còn hiệu lực) như phần đầu sổ giấy; `days`: mỗi ngày của tháng `{ date, run, cancelledRuns, review, returnedReviews, suggestedOutcome, allowedOutcomes, canRecord, canReview, canReturn }`; `review` `{ id, outcome, note, reviewedBy, reviewedAtUtc, returnReason, returnedBy, returnedAtUtc }` với `outcome` `Passed` ("Đã kiểm - ĐẠT"), `NoQc` ("Đã kiểm - Không có QC ngày này"), `FailedNotRepeated` ("Đã kiểm - KHÔNG ĐẠT, KHÔNG CHẠY LẠI QC"), `FailedRepeatedAfterReminder` ("Đã kiểm - KHÔNG ĐẠT, đã chạy lại QC sau nhắc nhở"); `availableLots`, `defaults` (lô và ngày mở theo kết quả ghi gần nhất của máy): chỉ có khi người xem ghi được kết quả; `actions` `{ record, submit, review, confirm, return }`.

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/catalog` | `qc.manage` | `{ meters, lots, departments, allDepartments }`, kể cả ngưng sử dụng, chỉ của khoa trong phạm vi; `departments` `{ id, name }` là khoa được chọn khi khai báo; `allDepartments` là quản lý mọi khoa |
| POST | `/meters` | `qc.manage` | `{ departmentId, model, serialNumber }`. Lỗi `400`: khoa không tồn tại, ngưng hoạt động hoặc ngoài phạm vi → `departmentId`; thiếu, quá dài `model` (≤ 100), `serialNumber` (≤ 50) hoặc seri trùng → `serialNumber` |
| PUT | `/meters/{id}` | `qc.manage` | `{ departmentId, model, serialNumber, isActive }`: sửa, chuyển khoa, ngưng hoặc dùng lại máy; máy của khoa ngoài phạm vi → `404`. Chuyển khoa: sổ tháng này của khoa cũ giữ nguyên, khoa mới mở sổ mới |
| POST | `/lots` | `qc.manage` | `{ departmentId, kind, productName, lotNumber, expiryDate, level?, rangeLow?, rangeHigh?, unit? }`. Lỗi `400` theo từng trường; trùng → `lotNumber` |
| PUT | `/lots/{id}` | `qc.manage` | Như thêm, kèm `isActive`; không đổi được `kind` (`400 kind`); lô của khoa ngoài phạm vi → `404` |
| GET | `/books?month=&departmentId=` | `qc.record` hoặc `qc.review` | Sổ của tháng (mặc định tháng này), theo khoa rồi theo máy: `{ month, items: [{ bookId, meterId, meterLabel, departmentId, departmentName, status, recordedDays, failedDays, reviewedDays, daysToReview, canOpen }] }`; máy đang dùng chưa mở sổ tháng này có `bookId: null`. Khoa chỉ thấy khoa của mình |
| POST | `/books` | `qc.record` (khoa của máy) hoặc `qc.review` | `{ meterId, month }`: mở sổ tháng của máy cho khoa đang giữ máy; đã có thì trả sổ đó. Tháng sau hoặc quá 12 tháng trước → `400 month` |
| GET | `/books/{id}` | Như trên | Sổ đầy đủ |
| POST | `/books/{id}/runs` | `qc.record` (khoa của sổ) | `{ runDate, stripLotId, stripOpenedOn, control1LotId, control1OpenedOn, control1Value, control2LotId, control2OpenedOn, control2Value }`: ghi kết quả của một ngày chưa có kết quả. Thiếu trường → `400`; `422 qc.rule`: sổ đã gửi hoặc đã xác nhận, ngày ngoài tháng hoặc chưa tới, ngày đã được xem xét, ngày đã có kết quả, lô của khoa khác, lô sai loại, ngưng sử dụng, hết hạn trước ngày thực hiện, ngày mở sau ngày thực hiện, hai mức trùng hoặc mức cao ở cột đầu, kết quả không hợp lệ, máy ngưng hoặc đã chuyển khoa |
| POST | `/books/{id}/runs/{runId}/follow-up` | `qc.record` | `{ reason, control1RepeatValue?, control2RepeatValue? }`: kết quả không đạt, ghi nguyên nhân (bắt buộc, ≤ 500 ký tự) và kết quả chạy lại hai mức (bỏ trống cả hai nếu không chạy lại); một lần cho mỗi kết quả |
| POST | `/books/{id}/runs/{runId}/correction` | `qc.record` | `{ reason, replacement? }`: ghi điều chỉnh. Kết quả cũ được hủy (giữ lại, `cancelReason`), `replacement` (cùng dạng như ghi kết quả; ngày có thể khác) là kết quả thay thế; không có `replacement` là chỉ hủy. Thiếu lý do → `400 reason`; ngày đã được xem xét → `422 qc.rule` |
| POST | `/books/{id}/reviews` | `qc.review` | `{ days: [{ date, outcome, note? }] }` (1–31 ngày): xem xét các ngày đến hôm nay chưa xem xét. `outcome` phải khớp dữ liệu (`allowedOutcomes`); người ghi kết quả (hoặc ghi chạy lại) ngày đó không tự xem xét; sổ đã xác nhận → `422 qc.rule` |
| POST | `/books/{id}/reviews/return` | `qc.review` | `{ date, reason }`: trả lại một ngày đã xem xét (lần xem xét cũ giữ lại); sổ đã gửi thì sổ cũng trở về `Open` với lý do này |
| POST | `/books/{id}/submit` | `qc.record` | Khoa gửi sổ tháng, từ ngày cuối tháng |
| POST | `/books/{id}/confirm` | `qc.review` | Xác nhận sổ đã gửi khi mọi ngày đã xem xét; người gửi sổ không tự xác nhận. Sổ khóa hẳn |
| POST | `/books/{id}/return` | `qc.review` | `{ reason }`: trả lại sổ đã gửi |
| GET | `/books/{id}/pdf` | Như xem sổ | PDF theo mẫu giấy (A4 ngang): đầu trang có logo, tên đơn vị (Cấu hình hệ thống), mã số mẫu; phần đầu sổ; bảng mỗi ngày một dòng; kết quả đã hủy và lần xem xét đã trả lại in chữ xám gạch ngang kèm lý do; kết quả ghi sau ngày thực hiện có dấu `*`. Tên file `so-noi-kiem-<mã khoa>-<yyyy>-<MM>-<seri>.pdf` |
| GET | `/dashboard?month=` | `qc.review` hoặc `qc.monitor` (mọi khoa); `qc.record` (khoa của mình) | Dashboard giám sát của tháng (mặc định tháng này; quyết định 59), xem bên dưới. Tháng sau, quá 24 tháng trước hoặc sai dạng → `400 month`; không có quyền nào ở trên → `403`. `qc.monitor` không mở được sổ: `/books`, `/books/{id}` vẫn `403` |

**Dashboard** `{ month, today, totals, departments, trend, alerts }` (chỉ đọc, chỉ khoa người xem thấy):

- Số liệu `figures` `{ requiredDays, recordedDays, missingDays, lateDays, failedDays, repeatPassedDays, repeatFailedDays, notRepeatedDays, reviewedDays, daysToReview }`.
- `requiredDays` (ngày phải thực hiện) tính **mọi ngày** của tháng cho mỗi máy:
  - tháng này đến hôm qua, hôm nay chỉ tính khi đã có kết quả; tháng đã qua tính cả tháng;
  - máy khai báo giữa tháng tính từ ngày khai báo (hoặc từ kết quả đầu tiên nếu ghi bù sớm hơn);
  - máy đã ngưng hoặc đã chuyển khoa: sổ của khoa cũ tính đến kết quả cuối của sổ; khoa nhận máy trong tháng tính từ ngày sau kết quả cuối của khoa cũ;
  - máy đang dùng chưa có sổ nào trong tháng là một dòng `bookId: null`, mọi ngày là chưa ghi.
- Các số khác:
  - `lateDays`: ngày có kết quả ghi sau ngày thực hiện (`late`);
  - `failedDays`: không đạt ở lần chạy đầu, trong đó `repeatPassedDays`, `repeatFailedDays`, `notRepeatedDays` (chưa chạy lại);
  - `reviewedDays`, `daysToReview`: như danh sách sổ.
- `totals` `{ departments, meters, figures, books }`.
- `books` `{ open, returned, submitted, confirmed, notOpened }`; `returned` là Khoa HSH đã trả lại sổ, khoa đang ghi tiếp.
- `departments` (theo tên khoa) `{ departmentId, departmentName, figures, books, latestFailure, meters }`.
- `meters` (theo tên máy) `{ meterId, meterLabel, meterActive, bookId, status, returned, canOpen, figures, missingDates, latestFailure }`; `latestFailure` `{ date, meterLabel, reason }` (`reason` `null` là khoa chưa ghi nguyên nhân).
- `trend`: 6 tháng, tháng đang xem ở cuối, `{ month, requiredDays, recordedDays, failedDays, lateDays }`.
- `alerts` tính đến hôm nay, không theo tháng đang xem: `{ currentMonth, lots, lotShortages, metersWithoutBook, pendingBooks }`.
  - `lots`: lô đang dùng đã hết hạn hoặc còn ≤ 30 ngày, `{ lotId, kind, productName, lotNumber, level, expiryDate, daysLeft, departmentName }`; `daysLeft` âm là đã hết hạn; khoa chỉ thấy lô của khoa mình.
  - `lotShortages`: khoa có máy đang dùng nhưng thiếu lô còn hạn, `{ departmentId, departmentName, controlLevels, stripLots }`: các mức dung dịch chứng và số lô que thử khoa còn dùng được (dưới hai mức, hoặc không còn que thử).
  - `metersWithoutBook`: máy đang dùng mà khoa đang giữ máy chưa mở sổ tháng này.
  - `pendingBooks`: sổ của 5 tháng trước chưa xác nhận, `{ bookId, month, departmentId, departmentName, meterLabel, status, returned, canOpen }`.

## 6k. Kết quả nguy cấp (`/api/v1/critical-results`, quyết định 60, 68, 134)

Thay sổ giấy của quy trình thông báo kết quả nguy cấp: sổ khoa cận lâm sàng (ST01), sổ khoa điều trị (ST02), sổ Khoa Vi sinh. Khoa cận lâm sàng gọi điện báo khoa điều trị rồi ghi **một lần**; sổ của khoa báo và sổ ST02 của khoa nhận cùng lấy từ hồ sơ. Chưa gọi được thì báo khoa nhận **trên phần mềm** lúc lưu (lần báo `method: "App"`, quyết định 68), gọi sau để ghi người nhận thông tin (`POST /{id}/call`). Quyền:

- `critical.record`: khoa cận lâm sàng ghi kết quả, lần báo, cuộc gọi xác nhận, hủy hồ sơ báo nhầm của khoa mình;
- `critical.receive`: khoa điều trị xem kết quả gửi đến khoa mình, xác nhận đã nhận, trả lại lần báo;
- `critical.treat`: bác sĩ ghi hướng xử trí cho hồ sơ gửi đến khoa mình;
- `critical.display`: màn hình theo dõi tại khoa, chỉ đọc cảnh báo;
- `critical.monitor`: xem hồ sơ, sổ, dashboard mọi khoa;
- `critical.manage`: danh mục và thông số vận hành.

"Khoa mình" là khoa chính hoặc khoa khác của tài khoản; có `scope.all_departments` thì mọi khoa. Giờ gửi lên là UTC (ISO 8601), ngày là ngày của bệnh viện (`yyyy-MM-dd`), tháng dạng `yyyy-MM`. Không có lệnh xóa. Mọi thay đổi ghi nhật ký hệ thống (`CriticalResults.CriticalResult`, `CriticalResults.CriticalNotification`, `CriticalResults.CriticalTest`, `CriticalResults.SettingsUpdated` kèm giá trị cũ và mới, `CriticalResults.LogbookPrinted`).

Lỗi:

- vi phạm quy tắc của quy trình (sai bước, giờ không hợp lệ, hủy khi chưa báo khoa nhận về việc hủy…) → `422 critical.rule` kèm lời nhắn;
- hai người cùng lúc thay đổi một hồ sơ → người sau nhận `409` (tải lại rồi làm lại);
- không có quyền với khoa của hồ sơ → `403 critical.forbidden`; không tìm thấy → `404 critical.not_found`.

**Hồ sơ** `{ id, number, status, sendingDepartmentId/Name, receivingDepartmentId/Name, patientCode, patientName, patientInitials, patientDateOfBirth, patientGender, patientAddress, patientSource, testId, testName, testAdultRange, testChildRange, logbook, textResult, value, unit, additionalItems, orderDate, resultAtUtc, sampleId, urgent, notifyDeadlineMinutes, actionDeadlineMinutes, notifyDueAtUtc, notifiedAtUtc, actionDueAtUtc, recordedByName, recordedAtUtc, acknowledgedByName/AtUtc, actionByName, actionAtUtc, actionSummary, recordedInMedicalRecord, actionRecordedAtUtc, cancelledByName/AtUtc, cancelReason, receivingDepartmentInformed, notifiedOnTime, actedOnTime, lateEntry, callPending, notifications, can, doctorReceivedByName, doctorReceivedAtUtc, actionNote, noOrderReason, orders }`:

**Lưu tạm và y lệnh HIS (quyết định 135).** `doctorReceivedByName`, `doctorReceivedAtUtc`: bác sĩ đầu tiên ghi nhận đã nhận thông tin (lưu tạm hoặc kết thúc) và giờ ghi nhận; `actionNote`: ghi chú lúc lưu tạm hoặc ghi chú thêm cạnh y lệnh; `orders`: các y lệnh HIS đã chọn `{ orderId, orderedAtUtc, content, orderedBy }`, cũ trước (bản chép lúc kết thúc, HIS đổi sau đó không ảnh hưởng); `noOrderReason`: lý do kết thúc mà không chọn y lệnh. Mục cảnh báo (`/alerts`) có `doctorReceivedAtUtc`. Thông số `requireTreatmentOrder` mặc định `false`.

**Một hồ sơ nhiều chỉ số (quyết định 134).** `testId … unit` là chỉ số đầu; `additionalItems` là các chỉ số ghi thêm theo thứ tự ghi, mỗi mục `{ testId, testName, testAdultRange, testChildRange, textResult, value, unit }` (tên và khoảng nguy cấp chép từ danh mục lúc ghi); hồ sơ một chỉ số trả mảng rỗng. Mục cảnh báo (`/alerts`) và dòng quá hạn của dashboard cũng có `additionalItems`. Ngày chỉ định, giờ có kết quả, SID, lần báo, xác nhận và hướng xử trí chung cho cả hồ sơ. Sổ (`/logbook`) in mỗi chỉ số một dòng trong ô (ngăn bằng ký tự xuống dòng `\n`), các cột tên, kết quả, đơn vị cùng thứ tự.

- `number` dạng `KQNC-yyyy-000001` (sequence `CriticalResultNumbers`).
- `status`: `AwaitingNotification` (chưa báo hoặc bị trả lại), `AwaitingAcknowledgement`, `AwaitingAction`, `Completed`, `Cancelled`.
- Hạn: `notifyDueAtUtc` = giờ có kết quả + `notifyDeadlineMinutes`; `actionDueAtUtc` = giờ báo (`notifiedAtUtc`: giờ gọi báo, hoặc lúc lưu khi báo trên phần mềm) + `actionDeadlineMinutes`. Hai thời hạn và ngưỡng ghi bù chép từ thông số lúc ghi; sửa thông số sau này không đổi hồ sơ đã có.
- `lateEntry`: có bước ghi sau giờ sự việc quá ngưỡng ghi bù (kể cả cuộc gọi xác nhận ghi sau giờ gọi).
- `callPending`: đã báo khoa nhận trên phần mềm, khoa báo chưa ghi cuộc gọi xác nhận (hồ sơ chưa hủy), ở bước nào cũng vậy.
- `notifications[].escalations`: các bước tự báo qua Trao đổi nội bộ (quyết định 156) `{ step (Department|OnDuty|Head|Leadership), atUtc, recipients }`. Audit `Critical.Escalated`, chỉ có bước và số người.
- `notifications`: các lần báo `{ id, attemptNo, receivingDepartmentId/Name, method (Phone|InPerson|App), notifiedAtUtc, receiverName, incorrectReadBacks, repeatedTwice, notifiedByName, recordedAtUtc, rejectedAtUtc, rejectedByName, rejectReason, calledAtUtc, callRecordedByName, callRecordedAtUtc, callPending }`. Lần báo trên phần mềm chưa gọi: `method` là `App`, `receiverName` là `null`. Ghi cuộc gọi xong: `method` là cách gọi (`Phone`, `InPerson`), có `receiverName`, `calledAtUtc` (giờ gọi), `callRecordedByName`, `callRecordedAtUtc`; `notifiedAtUtc` giữ nguyên.
- `can` `{ notify, acknowledge, reject, act, cancel, confirmCall }`: người xem làm được gì (giao diện ẩn nút; máy chủ vẫn kiểm tra).

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/settings` | Một quyền `critical.*` bất kỳ | Thông số vận hành `{ notifyMinutes, actionMinutes, warnMinutes, pollSeconds, soundEnabled, soundRepeatSeconds, flashEnabled, flashPeriodMs, keepHours, lateEntryMinutes, requireAddress, displayFullName, targetNotifyPercent, targetActionPercent, targetReadBackPercent, targetCompletePercent, codeLaboratory, codeClinical, codeMicrobiology, requireTreatmentOrder }` kèm lần sửa cuối |
| PUT | `/settings` | `critical.manage` | Lưu cả bộ thông số (khóa `Critical.*` trong `SystemSettings`). Lỗi `400` theo từng trường: ngoài khoảng (ví dụ thời hạn 1–120 phút, nhịp chớp tắt 1000–3000 ms, mục tiêu 50–100%); `warnMinutes` phải nhỏ hơn cả hai thời hạn; mã sổ bắt buộc, ≤ 50 ký tự |
| GET | `/tests` | Một quyền `critical.*` bất kỳ | Danh mục `{ id, name, adultRange, childRange, unit, section, logbook (Laboratory\|Microbiology), textResult, sortOrder, isActive }`; người có `critical.manage` thấy cả mục ngưng dùng |
| POST | `/tests` | `critical.manage` | `{ name, adultRange, childRange?, unit?, section?, logbook, textResult, sortOrder, isActive }`; kết quả chữ (`textResult`) bỏ qua `unit`. Thiếu tên, khoảng nguy cấp, quá dài → `422 critical.rule` |
| PUT | `/tests/{id}` | `critical.manage` | Như thêm; ngưng dùng bằng `isActive: false` (không xóa để giữ hồ sơ đã ghi) |
| GET | `/patient?code=` | `critical.record` | Tra người bệnh trên HIS qua API thông tin người bệnh để điền sẵn: `{ status (Found\|NotFound\|Unavailable…), code, fullName, dateOfBirth, gender, address }`; HIS lỗi hoặc chưa cấu hình thì giao diện cho nhập tay |
| GET | `/sent?departmentId=` | `critical.record` (khoa mình) hoặc `critical.monitor` | Bàn làm việc khoa báo: hồ sơ đang mở và vừa xong (trong `keepHours`), `{ serverTimeUtc, items }`; hồ sơ hoàn tất mà chưa gọi xác nhận (`callPending`) luôn có |
| GET | `/received?departmentId=` | `critical.receive`, `critical.treat` (khoa mình) hoặc `critical.monitor` | Bàn làm việc khoa nhận, cùng dạng |
| GET | `/alerts?departmentId=&allDepartments=` | Một quyền `critical.*` bất kỳ (`critical.monitor` từ quyết định 66) | Cảnh báo của tài khoản (dải cảnh báo, màn hình theo dõi), giao diện hỏi lại mỗi `pollSeconds`. Bỏ trống hai tham số: các khoa của mình (như dải cảnh báo). Màn hình theo dõi (quyết định 66): `departmentId` là một khoa (khoa của mình; `critical.monitor`, `scope.all_departments` thì khoa bất kỳ; khoa khác → `403`, khoa không có → `400 departmentId`); `allDepartments=true` là mọi khoa (chỉ `critical.monitor`, `scope.all_departments`; khác → `403`). Trả `{ serverTimeUtc, settings { warnMinutes, pollSeconds, soundEnabled, soundRepeatSeconds, flashEnabled, flashPeriodMs }, receivingDepartmentNames, awaitingAcknowledgement, awaitingAction, recentlyCompleted, todayReceived, todayActedOnTime, todayActed, awaitingNotification, overdueNotification }`. Mỗi hồ sơ chỉ có thông tin cần theo dõi (`receiverName` là `null`, `callPending` là `true` khi khoa báo đã báo trên phần mềm, chưa gọi); tài khoản chỉ có `critical.display` nhận **tên viết tắt** (trừ khi `displayFullName`), năm sinh, 4 số cuối mã người bệnh. `awaitingNotification` chỉ đếm hồ sơ chưa báo (hồ sơ đã báo trên phần mềm đã là báo) |
| GET | `/{id}` | Khoa báo, khoa nhận của hồ sơ hoặc `critical.monitor` | Hồ sơ đầy đủ |
| POST | `/` | `critical.record` (khoa báo là khoa mình) | `{ sendingDepartmentId, testId, patient { code, fullName, dateOfBirth, gender?, address?, source (His\|Manual) }, value, unit?, orderDate, resultAtUtc, sampleId?, urgent, notification?, additionalItems? }`. `additionalItems: [{ testId, value, unit? }]` (quyết định 134, tối đa 9 mục, tức hồ sơ tối đa 10 chỉ số) là các chỉ số ghi thêm trong cùng hồ sơ: quá 9 mục → `400` ở `additionalItems`; mục danh mục không tồn tại → `400` ở `additionalItems[i].testId`; khác mẫu sổ với chỉ số đầu, trùng xét nghiệm trong hồ sơ, ngưng dùng, thiếu giá trị hoặc đơn vị → `422 critical.rule`, không lưu gì. Có `notification` (gọi điện xong mới ghi) thì ghi luôn lần báo; `notification: { receivingDepartmentId, method: "App" }` (nút "Lưu, gọi sau") thì báo khoa nhận trên phần mềm lúc lưu; không có thì hồ sơ `AwaitingNotification`. Sổ Vi sinh bắt buộc `sampleId`. Khoa báo, mục danh mục, khoa nhận không tồn tại hoặc ngưng dùng → `400` ở trường đó; thiếu thông tin, quá dài, mục danh mục ngưng dùng, giờ có kết quả chưa tới hoặc quá 31 ngày, ngày chỉ định sau ngày có kết quả, khoa nhận trùng khoa báo… → `422 critical.rule` |
| POST | `/{id}/notifications` | `critical.record` (khoa báo) | Lần báo `{ receivingDepartmentId, method (Phone\|InPerson), notifiedAtUtc, receiverName, readBackCorrect, incorrectReadBacks, repeatedTwice }` cho hồ sơ chưa báo hoặc bị trả lại. Chỉ lưu khi `readBackCorrect` (người nhận đọc lại đúng); sổ Vi sinh bắt buộc `repeatedTwice`; giờ báo sau giờ có kết quả, không sau giờ hiện tại (cho phép lệch 2 phút); khoa nhận khác khoa báo. `{ receivingDepartmentId, method: "App" }` (quyết định 68): báo trên phần mềm, giờ báo là lúc lưu (giờ có kết quả nhập sớm hơn giờ máy chủ thì lấy giờ có kết quả), các trường của cuộc gọi bỏ qua; hồ sơ sang `AwaitingAcknowledgement`, `callPending: true` |
| POST | `/{id}/call` | `critical.record` (khoa báo) | Cuộc gọi xác nhận người nhận (quyết định 68) `{ method (Phone\|InPerson), calledAtUtc, receiverName, readBackCorrect, incorrectReadBacks, repeatedTwice }` cho hồ sơ đã báo trên phần mềm, chưa gọi xác nhận. Kiểm tra như lần báo: người nhận đọc lại đúng, sổ Vi sinh nhắc lại 2 lần, giờ gọi không trước giờ có kết quả và không sau giờ hiện tại (lệch 2 phút); giờ gọi có thể sớm hơn giờ báo (đồng hồ máy trạm). Ghi được ở bước nào cũng vậy (kể cả `Completed`), trừ hồ sơ đã hủy; không đổi `status`, không đổi `notifiedAtUtc`. Hồ sơ chưa báo, lần báo đã có người nhận (gọi rồi, hoặc báo qua điện thoại) → `422 critical.rule` |
| POST | `/{id}/acknowledge` | `critical.receive` (khoa nhận) | Người nghe máy xác nhận đã nhận bằng tài khoản của mình (báo trên phần mềm thì không chờ cuộc gọi); hồ sơ sang `AwaitingAction` |
| POST | `/{id}/reject` | `critical.receive` (khoa nhận) | `{ reason }` (bắt buộc): không phải khoa của người bệnh, thông tin không khớp; hồ sơ trở về `AwaitingNotification` để khoa báo báo lại. Khoa đã xác nhận thì không trả lại được |
| GET | `/{id}/treatment-orders` | `critical.treat` (khoa nhận) | **Y lệnh điều trị trên HIS** (quyết định 135) của người bệnh từ giờ báo khoa nhận đến hiện tại → `200 { status: Found\|Unavailable\|Disabled, items: [{ orderId, orderedAtUtc, content, orderedBy }] }`, cũ trước, tối đa 100. `Unavailable`: HIS lỗi hoặc chưa đặt câu truy vấn y lệnh; `Disabled`: chưa kết nối HIS. `403` không phải bác sĩ khoa nhận hoặc hồ sơ không còn chờ xử trí |
| POST | `/{id}/action-draft` | `critical.treat` (khoa nhận) | `{ note? }` (≤ 1000 ký tự): **lưu tạm**, ghi bác sĩ và giờ bác sĩ đã nhận thông tin (`doctorReceivedByName`, `doctorReceivedAtUtc`, giữ theo lần đầu), `actionNote`; hồ sơ vẫn `AwaitingAction` (đang `AwaitingAcknowledgement` thì tính là khoa đã nhận) |
| POST | `/{id}/action` | `critical.treat` (khoa nhận) | `{ summary, actionAtUtc, recordedInMedicalRecord, orderIds?, note?, noOrderReason? }`: bác sĩ kết thúc bước xử trí, hồ sơ `Completed`. **Có `orderIds`** (1–10 mã y lệnh HIS, không trùng): máy chủ đọc lại HIS, chỉ nhận y lệnh của chính người bệnh từ giờ báo khoa nhận; `actionSummary` = nội dung các y lệnh nối bằng `; ` (+ `. Ghi chú: {note}`, cắt còn 1000 ký tự), `actionAtUtc` = giờ y lệnh sớm nhất, `orders` lưu bản chép y lệnh; `summary`, `actionAtUtc` gửi lên bị bỏ qua. `422 critical.orders_unavailable` HIS không đọc được, `422 critical.order_missing` y lệnh không còn trên HIS. **Không có `orderIds`**: `summary` (≤ 1000 ký tự) bắt buộc, giờ xử trí không trước giờ báo khoa nhận, không sau giờ hiện tại; thông số `requireTreatmentOrder` bật thì bắt buộc `noOrderReason` (≤ 500 ký tự). Hồ sơ còn `AwaitingAcknowledgement` thì tính là khoa đã nhận lúc bác sĩ lưu |
| POST | `/{id}/cancel` | `critical.record` (khoa báo) | `{ reason, receivingDepartmentInformed }`: hủy hồ sơ báo nhầm (bắt buộc lý do). Hồ sơ đã báo khoa nhận thì phải `receivingDepartmentInformed: true`. Hồ sơ không bị xóa: sổ in gạch ngang kèm lý do, dashboard đếm riêng |
| GET | `/logbook?form=&departmentId=&month=` | `form=Clinical`: `critical.receive`/`critical.treat` (khoa mình); `Laboratory`, `Microbiology`: `critical.record` (khoa mình); mọi sổ: `critical.monitor` | Sổ một khoa một tháng (mặc định tháng này) `{ form, code, departmentId, departmentName, month, columns, rows: [{ cells, cancelled, note }] }`, đúng cột của sổ giấy |
| GET | `/logbook/pdf?form=&departmentId=&month=` | Như trên | PDF A4 ngang theo mẫu sổ: logo, tên đơn vị (Cấu hình hệ thống), mã số sổ (thông số), dòng đã hủy chữ xám gạch ngang kèm ghi chú. Tên file `ket-qua-nguy-cap-so-<ST01\|ST02\|vi-sinh>-<yyyy>-<MM>.pdf`; ghi nhật ký `CriticalResults.LogbookPrinted` |
| GET | `/dashboard?month=&period=&departmentId=` | `critical.monitor` (toàn viện, mọi khoa); `critical.record`, `critical.receive`, `critical.treat` (khoa của mình; có thêm `scope.all_departments` thì như `critical.monitor`) | Dashboard tháng (mặc định) hoặc quý (`period=quarter`, quý chứa `month`), xem bên dưới. `departmentId` (quyết định 64): dashboard một khoa, chỉ tính hồ sơ khoa đó báo đi hoặc gửi đến khoa đó; bỏ trống là toàn viện; khoa không có → `400 departmentId`. Tài khoản của khoa (quyết định 65) phải gửi `departmentId` là khoa của mình: bỏ trống, khoa khác hoặc khoa không có → `403` |

**Dashboard** `{ period, month, label, from, to, serverTimeUtc, targets, kpis, trend, senders, receivers, late, departmentId, departmentName }`:

- `departmentId`, `departmentName`: khoa đang xem khi gọi kèm `departmentId`; toàn viện thì `null`. Mọi số bên dưới (kể cả `trend`, `senders`, `receivers`, `late`) chỉ tính hồ sơ của khoa đó.

- `kpis` `{ total, cancelled, notifyOnTime, actionOnTime, readBackFirstTime, complete, medianNotifyMinutes, notifyQ1Minutes, notifyQ3Minutes, medianActionMinutes, actionQ1Minutes, actionQ3Minutes }`. Tỷ lệ là `{ numerator, denominator, percent }` (`percent` làm tròn một chữ số thập phân, 0,05 làm tròn lên; mẫu số 0 thì `null`). Hồ sơ đã hủy không tính vào tỷ lệ.
  - `notifyOnTime`: báo đúng hạn trên hồ sơ đã báo hoặc đã quá hạn báo;
  - `actionOnTime`: bác sĩ xử trí đúng hạn trên hồ sơ đã xử trí hoặc đã quá hạn xử trí;
  - `readBackFirstTime`: lần báo hiện hành có người nhận đọc lại đúng ngay lần đầu; lần báo trên phần mềm chưa gọi xác nhận không tính vào tử số, mẫu số;
  - `complete`: hồ sơ hoàn tất trên hồ sơ đã hoàn tất hoặc đã quá hạn.
- Trung vị, Q1, Q3 tính theo nội suy tuyến tính.
- `trend`: 12 tháng đến tháng đang xem `{ month, total, notifyOnTimePercent, actionOnTimePercent }`.
- `senders` (khoa báo), `receivers` (khoa nhận) `{ departmentId, name, total, onTime, medianMinutes, open }`.
- `late`: tối đa 50 trường hợp quá hạn gần nhất (báo chậm, bác sĩ xử trí chậm, đang quá hạn) `{ id, number, resultAtUtc, patientInitials, patientCode, testName, value, unit, sendingDepartmentName, receivingDepartmentName, miss }`.
- `targets` `{ notifyPercent, actionPercent, readBackPercent, completePercent, notifyMinutes, actionMinutes }` từ thông số vận hành.

---

## 6l. Trang thiết bị (`/api/v1/equipment`, quyết định 70, 72, 74, 75)

Phân hệ quản lý trang thiết bị (thiết bị CNTT và thiết bị y tế, quyết định 74; tài sản, thiết bị của Phòng HCQT, quyết định 76): hồ sơ tài sản và cấu hình, tem QR, báo hỏng và phiếu sửa chữa, bảo trì định kỳ, kiểm định và hiệu chuẩn, kiểm kê, điều chuyển, thanh lý, dashboard. Mỗi loại thiết bị thuộc nhóm `group`: `It` (CNTT), `Medical` (y tế) hoặc `Facility` (HCQT); tài sản, phiếu sửa chữa, lịch kiểm định, dashboard lọc theo nhóm (`?group=It|Medical|Facility`, giá trị khác bỏ qua). Phòng CNTT, Phòng VT-TBYT và Phòng HCQT dùng chung các quyền dưới đây (vai trò hệ thống `IT_EQUIPMENT`, `MEDICAL_EQUIPMENT`, `FACILITY_EQUIPMENT` cùng quyền; `IT_TECHNICIAN`, `MEDICAL_TECHNICIAN`, `FACILITY_TECHNICIAN` cùng quyền). Quyền:

- `equipment.report`: nhân viên khoa xem thiết bị, phiếu của khoa mình, báo hỏng;
- `equipment.approve`: trưởng khoa nghiệm thu phiếu sửa chữa của khoa, lập và duyệt cấp khoa của phiếu điều chuyển tài sản của khoa;
- `equipment.repair`: kỹ thuật viên xử lý phiếu sửa chữa, phiếu bảo trì, ghi kết quả kiểm định, quét kiểm kê, bàn giao điều chuyển, ghi nhận tháo ổ khi thanh lý;
- `equipment.manage`: phòng quản lý thiết bị (Phòng CNTT, Phòng VT-TBYT) quản lý tài sản, danh mục, tham số, giao phiếu, kế hoạch bảo trì, lịch kiểm định, đợt kiểm kê, duyệt cấp phòng quản lý thiết bị, lập và ghi giảm thanh lý;
- `equipment.director`: lãnh đạo duyệt điều chuyển từ ngưỡng giá trị, duyệt thanh lý; xem toàn viện;
- `equipment.finance`: Phòng TCKT quản lý hao mòn tài sản cố định (mục 6t); xem thiết bị mọi khoa.

Phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo (và người có `scope.all_departments`) thấy mọi khoa và kho thiết bị; người khác chỉ thấy khoa mình. Vi phạm quy tắc nghiệp vụ → `422` (`equipment.rule` hoặc mã riêng như `equipment.transfer_busy`, `equipment.inventory_open`, `equipment.repair_open`); hai người cùng sửa một phiếu → `409`. Số phiếu lấy từ sequence: `SC-` sửa chữa, `BT-` bảo trì, `DC-` điều chuyển, `TL-` thanh lý (dạng `XX-yyyy-000001`).

| Phương thức, đường dẫn | Quyền | Mô tả |
|---|---|---|
| `GET /dashboard?group=` | mọi quyền thiết bị (theo khoa) | Dashboard (quyết định 75), không tính tài sản đã thanh lý: `{ group, assets, totalCost, byStatus, byGroup, byType, byDepartment, warrantyExpiringSoon, warrantyWarnDays, overLifespan, inspections, inspectionAttention, repairsOpen, repairsOverdue, repairsAwaitingAcceptance, repairsByMonth, maintenanceOpen, maintenanceOverdue }`. Các danh sách đếm `{ key, label, count }`: `byStatus` theo trạng thái (khóa là trạng thái), `byGroup` theo nhóm (đủ ba nhóm `It`, `Medical`, `Facility` theo thứ tự đó, kể cả nhóm 0 thiết bị; rỗng khi đã lọc nhóm), `byType` theo loại (khóa là mã loại), `byDepartment` theo khoa (khóa là mã khoa, `kho` là kho thiết bị); `byType`, `byDepartment` nhiều nhất trước, tối đa 10 dòng. `overLifespan`: số năm sử dụng (từ ngày đưa vào sử dụng, không có thì ngày mua) từ tuổi thọ của loại trở lên. `inspections` như `GET /inspections/summary`; `inspectionAttention`: tối đa 8 lịch hết hạn, đến hạn, gần hạn, không đạt, hạn sớm nhất trước (dòng như `GET /inspections`). `repairsByMonth`: 12 tháng (tháng này cuối) `{ month: "yyyy-MM", reported, completed }` theo giờ Việt Nam (báo theo lúc báo, kể cả phiếu đã hủy; hoàn thành theo lúc báo hoàn thành). Phiếu sửa chữa, bảo trì theo khoa của phiếu, lọc nhóm theo thiết bị của phiếu. Trước khi đếm, như `GET /repairs/summary` và `GET /maintenance/summary`: tự nghiệm thu phiếu quá hạn nghiệm thu, sinh phiếu bảo trì đến kỳ |
| `GET/POST /types`, `PUT /types/{id}` | xem: mọi quyền thiết bị; sửa: `manage` | Loại thiết bị (mã loại, nhóm `group` (`It` mặc định, `Medical`, `Facility`; `PUT` không gửi thì giữ nhóm cũ), có ổ lưu trữ, tuổi thọ, `inspectionKinds`: các loại lịch thiết bị của loại phải có (quyết định 82), mảng `Verification`, `Calibration`, `RadiationSafety`, `CompulsoryInsurance`, `VoluntaryInsurance`; bỏ trùng, trả theo thứ tự đó; `POST` không gửi là không cần lịch nào, `PUT` không gửi thì giữ như cũ; giá trị khác → `400` ở `inspectionKinds`) |
| `GET/PUT /settings` | `manage` | Tham số: mẫu mã tài sản, báo hết bảo hành, hạn xử lý sửa chữa, giờ làm việc, tự nghiệm thu, `transferDirectorThreshold` (ngưỡng cần lãnh đạo duyệt điều chuyển, mặc định 30.000.000), `inspectionWarnDays` (nhắc kiểm định trước bấy nhiêu ngày: hạn trong bấy nhiêu ngày tới là gần hạn; 0–365, mặc định 30; 0 là chỉ nhắc từ ngày đến hạn), `inspectionDueDays` (báo đến hạn trước bấy nhiêu ngày, kể cả hôm nay; 0–365, mặc định 7, quyết định 82; nhiều hơn `inspectionWarnDays` → `400` ở `inspectionDueDays`; giá trị đã lưu lớn hơn thì dùng bằng `inspectionWarnDays`). `PUT` chỉ đổi khóa gửi lên |
| `GET /assets?group=`, `GET /assets/{id}`, `GET /assets/lookup?code=` | mọi quyền thiết bị (theo khoa) | Danh sách, hồ sơ (kèm lý lịch, `group` của loại), tra mã trên tem QR |
| `POST /assets`, `PUT /assets/{id}`, `PUT /assets/{id}/configuration`, `POST /assets/labels` | `manage` (cấu hình: `manage` hoặc `repair`) | Lập, sửa hồ sơ, cấu hình máy (gồm `detail`: chi tiết cấu hình nhiều dòng, tối đa 4.000 ký tự; lý lịch chỉ ghi "nhập mới", "cập nhật", "xóa", không chép nội dung), dữ liệu in tem |
| `GET /assets/export?search=&departmentId=&warehouse=&typeId=&status=` | mọi quyền thiết bị (theo khoa) | Excel danh sách tài sản theo bộ lọc của danh sách (không chia trang, tối đa 20.000 tài sản), cùng cột với file mẫu nhập (loại, khoa ghi bằng tên); trang 2 "Thông tin xuất": người xuất, thời điểm, điều kiện lọc, số tài sản. Khoa chỉ xuất được khoa mình (`403` khi lọc khoa khác hoặc kho) |
| `GET /assets/import-template` | `manage` | File mẫu nhập `mau-nhap-thiet-bi.xlsx`: trang "Thiết bị" (dòng tiêu đề), trang "Hướng dẫn" (cách ghi từng cột, mã và tên các loại, các khoa đang dùng, trạng thái, mẫu mã tự sinh) |
| `POST /assets/import` | `manage` | Nhập tài sản mới từ Excel `{ fileName, contentBase64, commit }` (.xlsx tối đa 1 MB, 1.000 dòng; Base64 có hoặc không có tiền tố `data:…;base64,`). Kiểm tra cả file: cột nhận theo tên (thêm, bỏ, đổi thứ tự được; dòng tiêu đề tìm trong 10 dòng đầu), loại và khoa theo mã hoặc tên, mã và serial không trùng phần mềm và không lặp trong file. `commit=false` chỉ kiểm tra; `commit=true` mà có lỗi thì **không nhập dòng nào**. Trả `{ committed, rowCount, errors: [{ row, column, message }], rows: [{ row, code, name, typeName, departmentName, status }] }` (tối đa 300 lỗi, lỗi xếp theo dòng; `code` null là sẽ tự sinh); lỗi của cả file (không phải .xlsx, quá 1 MB, quá 1.000 dòng, không thấy dòng tiêu đề, không có dòng nào) → `400` `errors.file`. Mỗi tài sản nhập ghi lý lịch "Lập hồ sơ tài sản (nhập từ file Excel, dòng N)" |
| `GET /repairs?group=`, `GET /repairs/summary`, `GET /repairs/{id}` | mọi quyền thiết bị (theo khoa) | Phiếu sửa chữa (lọc nhóm theo thiết bị của phiếu), số liệu 30 ngày |
| `POST /repairs` | mọi quyền thiết bị (thiết bị trong phạm vi) | Báo hỏng |
| `POST /repairs/{id}/receive|start|pause|complete|cancel` | `repair`, `manage` | Tiếp nhận, giao, xử lý, chờ linh kiện/gửi hãng, hoàn thành, hủy |
| `POST /repairs/{id}/accept|return` | người báo hoặc `approve` của khoa | Nghiệm thu, trả lại kỹ thuật viên |
| `GET /technicians` | `repair`, `manage` | Kỹ thuật viên để giao phiếu |
| `GET /holidays`, `GET /critical-departments`; `POST /holidays`, `DELETE /holidays/{date}`, `PUT /critical-departments` | xem: mọi quyền thiết bị; sửa: `manage` | Ngày nghỉ của lịch tính hạn, khoa trọng yếu |
| `GET/POST /maintenance-plans`, `PUT /maintenance-plans/{id}` | xem: `repair`, `manage`, `director`; sửa: `manage` | Kế hoạch bảo trì định kỳ |
| `GET /maintenance`, `GET /maintenance/summary`, `GET /maintenance/{id}`, `POST /maintenance/{id}/complete|skip` | xem: mọi quyền thiết bị (theo khoa); làm: `repair`, `manage` | Phiếu bảo trì (tự sinh khi đến kỳ), tỷ lệ tuân thủ |
| `GET /inspections?search=&view=Attention|Active|Paused|All&departmentId=&warehouse=&group=&kind=&page=&pageSize=` | mọi quyền thiết bị (theo khoa) | Lịch kiểm định, hiệu chuẩn, kiểm xạ (quyết định 74) của thiết bị chưa thanh lý. `view=Attention` (mặc định): hết hạn, đến hạn, gần hạn (trong `inspectionWarnDays` ngày), không đạt, hạn sớm nhất trước. Dòng `{ id, assetId, assetCode, assetName, typeName, group, departmentId, departmentName, assetStatus, kind, intervalMonths, dueDate, daysLeft, state, lastPerformedOn, lastResult, lastCertificateNumber, note }`; `kind`: `Verification` (kiểm định), `Calibration` (hiệu chuẩn), `RadiationSafety` (kiểm xạ), `CompulsoryInsurance` (bảo hiểm bắt buộc của xe), `VoluntaryInsurance` (bảo hiểm tự nguyện của xe; quyết định 77); `state`: `Valid` (còn hạn), `DueSoon` (gần hạn: hạn trong `inspectionWarnDays` ngày tới), `Due` (đến hạn: hạn trong `inspectionDueDays` ngày tới, kể cả hôm nay; quyết định 82), `Overdue` (hết hạn: đã qua hạn), `Failed`, `Paused`. Tìm theo mã, tên, serial thiết bị, số giấy chứng nhận |
| `GET /inspections/summary?group=` | mọi quyền thiết bị (theo khoa) | `{ overdue, due, dueSoon, failed, missing, active, warnDays, dueDays }` (lịch đang theo dõi; dải nhắc trang Tổng quan). `missing`: số lịch chưa lập như `GET /inspections/missing` |
| `GET /inspections/missing?search=&departmentId=&warehouse=&group=&kind=&page=&pageSize=` | mọi quyền thiết bị (theo khoa) | Lịch chưa lập (quyết định 82): mỗi dòng một thiết bị chưa thanh lý thuộc loại đã ghi cần loại lịch `kind` (trong `inspectionKinds` của loại) mà chưa có lịch loại đó (lịch tạm ngưng tính là đã có) `{ assetId, assetCode, assetName, typeName, group, departmentId, departmentName, assetStatus, kind }`, xếp theo mã thiết bị rồi loại lịch. Tìm theo mã, tên, serial thiết bị; `kind` chỉ lấy một loại lịch (ô chọn thiết bị khi thêm lịch) |
| `GET /assets/{assetId}/inspections` | mọi quyền thiết bị (thiết bị trong phạm vi, khác thì `403`) | Lịch và các lần đã ghi (mới nhất trước) của một thiết bị `{ assetId, schedules, records, canManage, canRecord, warnDays, requiredKinds, dueDays }`; `requiredKinds`: `inspectionKinds` của loại thiết bị |
| `POST /inspections` | `manage` | Lập lịch cho 1–200 thiết bị một lần `{ assetIds, kind, intervalMonths (1–120), dueDate, note }` → `{ created }`. Thiết bị đã thanh lý, đã có lịch cùng loại, thuộc loại thiết bị chưa ghi cần `kind` (quyết định 82; câu báo nêu mã loại cần đánh dấu ở danh mục) → `400` `errors.assetIds`. Lý lịch thiết bị ghi "Thêm lịch kiểm định…" |
| `PUT /inspections/{id}`, `DELETE /inspections/{id}` | `manage` | Sửa chu kỳ, hạn, tạm ngưng theo dõi (`isActive`), ghi chú; xóa lịch lập nhầm (đã có kết quả → `422`) |
| `POST /inspections/{id}/results` | `manage`, `repair` | Ghi kết quả theo giấy chứng nhận `{ performedOn, result: Pass|Fail, validUntil, organization, certificateNumber, note, markBroken }`: ngày không sau hôm nay, không trước lần đã ghi; đạt thì `validUntil` (sau ngày kiểm định, tối đa 10 năm) thành hạn mới; không đạt thì hạn là ngày kiểm định, `markBroken` chuyển thiết bị đang sử dụng hoặc trong kho sang Hỏng. Lịch tạm ngưng → `422`. Bảo hiểm (`CompulsoryInsurance`, `VoluntaryInsurance`): ghi lần cấp mới, gia hạn, `performedOn` là ngày cấp giấy chứng nhận, `organization` là công ty bảo hiểm, `result` không cần gửi (gửi `Fail` → `400` ở ô `result`), bắt buộc `validUntil`. Lý lịch thiết bị ghi sự kiện `Inspection` |
| `GET/POST /inventories`, `GET /inventories/{id}`, `POST /inventories/{id}/scan|unknown|close` | xem: `repair`, `manage`, `director`; lập, khóa sổ: `manage`; quét: `repair`, `manage` | Đợt kiểm kê, quét tem, tài sản thừa, khóa sổ |
| `GET /transfers?view=Active|Mine|AwaitingHandover|Closed|All`, `GET /transfers/counts`, `GET /transfers/{id}` | mọi quyền thiết bị (khoa đi hoặc khoa đến) | Phiếu điều chuyển, "chờ tôi duyệt", số phiếu chờ |
| `POST /transfers` | `manage` (mọi tài sản) hoặc `approve` (tài sản ở khoa mình) | Lập phiếu `{ assetIds, toDepartmentId | toWarehouse, toLocation, receiverName, reason, expectedDate }` |
| `POST /transfers/{id}/approve|reject` | cấp đang chờ: `approve` của khoa đi, `manage`, `director` | Duyệt (`comment`), từ chối (`reason`); người lập không tự duyệt, mỗi người một cấp |
| `POST /transfers/{id}/cancel` | người lập, `manage` | Hủy phiếu chưa bàn giao (`reason`) |
| `POST /transfers/{id}/complete` | `repair`, `manage` | Bàn giao `{ items: [{ assetId, condition }], note }`: tài sản sang nơi đến |
| `GET /disposals?view=Active|Closed|All`, `GET /disposals/{id}`, `GET /disposals/disks?stored=` | `repair`, `manage`, `director` | Hồ sơ thanh lý, ổ lưu trữ thu hồi |
| `POST /disposals`, `POST /disposals/{id}/cancel`, `POST /disposals/{id}/complete` | `manage` | Lập hồ sơ `{ assetIds, reason }`, hủy, ghi giảm `{ method, disposedOn, recipient, proceeds, note }` |
| `POST /disposals/{id}/disks/{assetId}` | `repair`, `manage` | Ghi nhận tháo ổ `{ serial, removedBy, removedOn, storagePlace, handling: Stored|Destroyed, destroyedOn, destructionMinutes }` (QĐ-03) |
| `POST /disposals/{id}/approve|reject` | `director` | Duyệt `{ decisionNumber, decisionDate }`, không duyệt `{ reason }` |

Quy tắc chính: tài sản đang trong phiếu điều chuyển còn hiệu lực không vào phiếu khác (chỉ mục duy nhất có lọc trên `EquipmentTransferItems`); tài sản đang sửa chữa chỉ điều chuyển về kho; tài sản thuộc đợt kiểm kê đang mở không điều chuyển, thanh lý; ghi giảm thanh lý bị chặn khi còn thiết bị có ổ lưu trữ chưa ghi nhận tháo ổ; thanh lý xong thì phiếu bảo trì chưa làm của tài sản tự bỏ qua. Mỗi thao tác ghi vào lý lịch thiết bị (`events` của hồ sơ tài sản).

## 6m. Nghỉ phép năm (`/api/v1/leave`, quyết định 78)

Quyền chi tiết do nghiệp vụ kiểm tra: `leave.request` (đơn của mình), `leave.approve` (Ban phụ trách các khoa/phòng của mình), `leave.nursing` (đơn của điều dưỡng trưởng, kỹ thuật viên trưởng), `leave.manage` (Phòng TCCB: mọi đơn, hồ sơ, số phép), `leave.director` (Giám đốc: mọi đơn). Người làm đơn không tự quyết định đơn của mình.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/leave/me?year=` | Hồ sơ, số phép (`entitlement`, `suggestedDays`, `overridden`, `usedDays`, `pendingDays`, `remainingDays`), các đơn của người đăng nhập trong năm |
| GET | `/leave/requests?view=AwaitingMe\|All&year=&departmentId=&status=&search=&page=&pageSize=` | Đơn chờ người xem quyết định, hoặc mọi đơn trong phạm vi được xem |
| GET | `/leave/requests/counts` | `{ awaitingMe }` |
| GET | `/leave/requests/{id}` | Chi tiết: các cấp (`steps`: `Department`, `Nursing`, `Hr`, `Director` với `Waiting`/`Current`/`Approved`/`Declined`), nhật ký, thao tác được phép, số phép của người làm đơn |
| POST | `/leave/requests` | Làm đơn `{ fromDate, toDate, days, reason }` (`leave.request`); số ngày theo nửa ngày, không quá số ngày của khoảng, cùng một năm; trùng ngày với đơn đang chờ hoặc đã duyệt trả 400 ở `fromDate` |
| POST | `/leave/requests/{id}/decision` | `{ approve, note }`: quyết định ở cấp đang chờ; không đồng ý bắt buộc `note` |
| POST | `/leave/requests/{id}/escalate` | Người làm đơn trình Giám đốc khi Ban phụ trách khoa/phòng không đồng ý (một lần) |
| POST | `/leave/requests/{id}/cancel` | `{ reason }`: người làm đơn rút đơn đang chờ (lý do không bắt buộc) hoặc hủy đơn đã duyệt chưa đến ngày nghỉ; Phòng TCCB hủy đơn đang chờ, đã duyệt (bắt buộc lý do) |
| GET | `/leave/staff?year=&departmentId=&search=&page=&pageSize=` | Phòng TCCB, Giám đốc: nhân viên có quyền làm đơn, hồ sơ, số phép |
| PUT | `/leave/staff/{userId}/profile?year=` | `{ employeeCode, position, jobTitle, hireDate, annualLeaveDays, leaveTrack }` (`leave.manage`); `leaveTrack`: `Staff`, `HeadNurse`, `DepartmentLeader`, `BoardMember`; mã nhân viên không trùng |
| PUT | `/leave/staff/{userId}/entitlements/{year}` | `{ days, note }` (`leave.manage`): chốt số phép năm (nửa ngày, 0–99,5); `days` null thì dùng lại số tạm tính |
| POST | `/leave/forms/export` | `{ year, userIds }` (tối đa 100): file Excel Đơn xin nghỉ phép năm theo mẫu, mỗi người một trang tính; nhân viên chỉ xuất đơn của mình |

## 6n. Chấm công (`/api/v1/attendance`, quyết định 81a)

Quyền chi tiết do nghiệp vụ kiểm tra: `attendance.self` (công của mình), `attendance.department` (người chấm công: các khoa/phòng của tài khoản), `attendance.manage` (Phòng TCCB: mọi khoa). Bảng của khoa không được xem trả 404 khi truy cập theo mã bảng. Ô là nửa ngày (`half`: `Morning`, `Afternoon`); ký hiệu không phân biệt chữ hoa, chữ thường; ký hiệu có nhóm biến thể (`family`) tự đổi theo loại ngày (`Weekday`, `Weekend`, `Holiday`).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/attendance/symbols` | Danh mục ký hiệu (`code`, `name`, `category`, `hazard`, `family`, `dayKind`, `sortOrder`, `isActive`) |
| POST, PUT | `/attendance/symbols`, `/attendance/symbols/{id}` | Thêm, sửa ký hiệu (`attendance.manage`); mã chỉ gửi khi thêm, không đổi sau đó |
| GET, POST, DELETE | `/attendance/holidays?year=`, `/attendance/holidays`, `/attendance/holidays/{id}` | Ngày lễ `{ date, name }` (thêm, xóa: `attendance.manage`) |
| GET, PUT | `/attendance/settings` | `{ periodStartDay }` (1–28; sửa: `attendance.manage`) |
| GET | `/attendance/sheets?year=&month=` | Các khoa/phòng được xem và bảng của tháng (`sheetId`, `status`: `Draft`, `Submitted`, `Approved`; chưa tạo thì trống) |
| GET | `/attendance/sheets/{departmentId}/{year}/{month}` | Bảng: kỳ, ngày (`kind`), dòng nhân viên (ô `code`, `source`: `Default`/`Holiday`/`Leave`/`Manual`, `locked`; tổng theo cột của mẫu), xác nhận công từng người (`confirmed`, `late`, `missing`), thao tác được phép; chưa tạo trả 404 |
| POST | `/attendance/sheets` | `{ departmentId, year, month }`: tạo bảng với nhân viên có khoa/phòng chính là khoa này (người chấm công của khoa) |
| PUT | `/attendance/sheets/{id}/marks` | `{ cells: [{ userId, date, half, code, clear }] }`: ghi tất cả hoặc không ghi ô nào; `clear` về mặc định; ô nghỉ phép đã duyệt trả 422 |
| GET | `/attendance/staff?search=` | Tìm nhân viên (tối đa 20) để thêm vào bảng (người chấm công, Phòng TCCB) |
| POST, DELETE, PUT, POST | `/attendance/sheets/{id}/members`, `/members/{userId}`, `/members/order`, `/members/refresh` | Thêm `{ userId }`, bỏ, sắp thứ tự `{ userIds }`, thêm nhân viên mới của khoa |
| POST | `/attendance/sheets/{id}/submit`, `/approve`, `/return` | Khoa gửi Phòng TCCB; Phòng TCCB duyệt (lưu ảnh chụp lưới) hoặc trả lại `{ reason }` |
| GET | `/attendance/sheets/{departmentId}/{year}/{month}/export` | File Excel bảng chấm công của khoa theo mẫu (trang Bảng chấm công, trang Ký hiệu) |
| GET | `/attendance/sheets/export?year=&month=` | File Excel mọi bảng được xem của tháng, mỗi khoa một khối (Phòng TCCB: toàn viện); chưa có bảng nào trả 422 |
| GET | `/attendance/me?year=&month=` | Công của tôi (mặc định kỳ đang chạy): ô hai buổi từng ngày, cần xác nhận, hạn, đã xác nhận, muộn; tổng; đề nghị sửa công của tôi |
| POST | `/attendance/me/confirmations` | `{ date }`: xác nhận công một ngày (hôm nay hoặc đã qua; trùng trả 409; ngày nghỉ phép, ngày không có công trả 422) |
| POST | `/attendance/me/corrections` | `{ date, part, code, reason }` (`part`: `Morning`, `Afternoon`, `WholeDay`): đề nghị sửa công |
| GET | `/attendance/corrections?status=` | Đề nghị sửa công của các khoa được xem (`Pending`, `Approved`, `Rejected`, `Cancelled`) |
| POST | `/attendance/corrections/{id}/approve`, `/reject`, `/cancel` | Người chấm công duyệt `{ note }` (ghi ô vào bảng còn ở khoa) hoặc không duyệt `{ note }` bắt buộc; người đề nghị hủy. Không ai duyệt đề nghị của chính mình (422 `attendance.correction.own`, quyết định 88); Phòng TCCB duyệt đề nghị của người chấm công khoa/phòng, Trưởng khoa |

## 6o. Điểm danh vào/ra (`/api/v1/attendance`, quyết định 81b)

Quyền: `attendance.self` (điểm danh, điện thoại của mình, giải trình), `attendance.department` (người chấm công: theo dõi, duyệt giải trình của các khoa/phòng của tài khoản), `attendance.manage` (Phòng TCCB: cơ sở, giờ làm việc, khoa/phòng, miễn điểm danh, ngày áp dụng, duyệt điện thoại; xem mọi khoa), `attendance.station` (tài khoản màn hình đặt tại khoa: chỉ lấy mã QR), `attendance.overview` (Ban Giám đốc: chỉ xem dashboard toàn viện và từng khoa/phòng, danh sách khoa/phòng; quyết định 89). Giờ dạng `HH:mm`, giờ Việt Nam. Điểm danh, đăng ký điện thoại phải gửi từ **dải địa chỉ mạng của bệnh viện** (quyết định 80, triển khai mục 5.26; kiểm tra cả khi chưa bật giới hạn truy cập theo mạng). Điện thoại đã đăng ký gửi mã thiết bị trong header `X-Attendance-Device` (mã ngẫu nhiên 43 ký tự máy chủ cấp một lần khi đăng ký; máy chủ chỉ lưu SHA-256 của mã).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/attendance/campuses` | Cơ sở và giờ làm việc (`name`, `morningStart`, `morningEnd`, `afternoonStart`, `afternoonEnd`, `graceMinutes`, `sortOrder`) |
| POST, PUT, DELETE | `/attendance/campuses`, `/attendance/campuses/{id}` | Thêm, sửa, xóa cơ sở (`attendance.manage`); giờ sáng trước giờ chiều, cho phép trễ, sớm 0–120 phút; cơ sở đang có khoa/phòng hoặc cơ sở cuối cùng không xóa được (422) |
| GET | `/attendance/departments` | Khoa/phòng (người chấm công: khoa của mình) với cơ sở (`campusId`, trống là cơ sở đầu tiên) và thứ Bảy (`saturday`: `None`, `Morning`, `FullDay`) |
| PUT | `/attendance/departments/{departmentId}` | `{ campusId, saturday }` (`attendance.manage`) |
| GET, POST, DELETE | `/attendance/exemptions`, `/attendance/exemptions/{userId}` | Người được miễn điểm danh `{ userId, note }` (`attendance.manage`): ngày làm việc mặc định X |
| GET, PUT | `/attendance/punch-settings` | `{ punchFromDate }`: ngày bắt đầu tính công theo điểm danh (trống là chưa áp dụng; ngày mới phải từ hôm nay; sửa: `attendance.manage`); `networksConfigured` cho biết đã khai báo dải mạng chưa |
| GET | `/attendance/devices?status=` | Điện thoại đăng ký điểm danh (`Pending`, `Approved`, `Rejected`, `Revoked`; `attendance.manage`) |
| POST | `/attendance/devices/{id}/approve`, `/reject`, `/revoke` | Phòng TCCB duyệt (điện thoại đã duyệt trước của người đó bị gỡ), không duyệt `{ note }` bắt buộc, gỡ `{ note }` |
| POST | `/attendance/me/device` | `{ name }`: đăng ký điện thoại này (phải dùng mạng của bệnh viện); trả `{ device, token }`, token chỉ trả một lần; đăng ký lại thay đơn đang chờ duyệt |
| DELETE | `/attendance/me/device/{id}` | Gỡ điện thoại của mình |
| GET | `/attendance/me/punch` | Điểm danh hôm nay: điểm danh được không (`canPunch`, `insideNetwork`, `networksConfigured`, điện thoại, `thisDevice`), cơ sở, giờ làm việc, buổi phải làm, tình trạng ngày (`status`, `in`, `out`, trễ, sớm, giải trình), các lượt hôm nay |
| POST | `/attendance/me/punch` | `{ qr }` (`qr`: `{ departmentId, step, code, seq }` khi quét mã QR, `seq` là số thứ tự mã trong bước, thiếu thì 0; trống khi bấm trên điện thoại): ngoài mạng bệnh viện 403, chưa khai báo dải mạng 422, điện thoại chưa đăng ký, chờ duyệt, đã gỡ 422, mã QR sai 422, hết hạn (quá 2 phút) 422, mã đã có người dùng 422 `attendance.punch.qr_used` (mã dùng một lần, quyết định 94); bấm lại trong 1 phút trả lượt cũ (`duplicate: true`) |
| GET | `/attendance/station/code` | Mã QR của khoa/phòng chính của tài khoản màn hình (`attendance.station`): `{ departmentId, departmentName, step, code, expiresAtUtc, serverTimeUtc, stepSeconds, seq }`; mã đổi mỗi 30 giây và ngay khi có người điểm danh bằng mã đang hiện (`seq` tăng 1), là HMAC-SHA256 (khóa chỉ mục tìm kiếm) của khoa, bước thời gian và số thứ tự |
| GET | `/attendance/board?departmentId=&date=` | Điểm danh trong ngày của nhân viên một khoa/phòng (người chấm công của khoa, Phòng TCCB). Mỗi người có thêm `group` (`NotRequired`, `Present`, `Excused`, `Missing`), `notDueYet`, `reasons` (`source` `Leave`, `Duty`, `Manual`) như dashboard (quyết định 90): chưa điểm danh mà mọi buổi phải làm có lý do (nghỉ phép, lịch trực, ký hiệu khoa ghi trên bảng chấm công của khoa/phòng chính) là vắng có lý do |
| GET | `/attendance/dashboard?departmentId=&date=` | Dashboard một ngày (quyết định 89; `date` trống là hôm nay, ngày tương lai 400 `errors.date`): không có `departmentId` là toàn viện (`attendance.manage`, `attendance.overview`; khác 403), có thì một khoa/phòng (thêm người chấm công của khoa; khoa không có 404). Trả `totals` (`staff`, `required`, `present`, `late`, `early`, `excused`, `missing`, `notDueYet`, `rate`: % có mặt = present ÷ (required − excused), một chữ số thập phân, `null` khi không ai phải có mặt), `departments` (toàn viện: từng khoa/phòng có nhân viên), `people` (một khoa/phòng: `group` `NotRequired`, `Present`, `Excused`, `Missing`; `late`, `early`, `notDueYet`, giờ vào/ra, `reasons` từng buổi với `source` `Leave`, `Duty`, `Manual`), `log` (300 lượt mới nhất, mới nhất trước: `isIn` lượt đầu trong ngày, nơi quét mã QR, `lateMinutes`, `earlyMinutes` quá số phút cho phép), `logTotal`, `punchFromDate`, `generatedAtUtc` |
| GET | `/attendance/dashboard/trend?departmentId=&date=` | `days`: `totals` của 7 ngày đến `date` (quyền như trên) |
| POST | `/attendance/me/explanations` | `{ date, kind, reason }` (`kind`: `Late`, `Early`): giải trình đi trễ, về sớm quá số phút cho phép; mỗi ngày mỗi loại một lần (trùng 409) |
| GET | `/attendance/explanations?status=` | Giải trình của các khoa/phòng được xem (`Pending`, `Accepted`, `Rejected`); `canDecide` khi duyệt được (người chấm công của khoa, trừ giải trình của chính mình; Phòng TCCB với giải trình của người chấm công khoa/phòng, Trưởng khoa) |
| POST | `/attendance/explanations/{id}/accept`, `/reject` | Người chấm công của khoa/phòng chính của người giải trình chấp nhận `{ note }` hoặc không chấp nhận `{ note }` bắt buộc. Không ai duyệt giải trình của chính mình (422 `attendance.explanation.own`, quyết định 88); Phòng TCCB duyệt giải trình của người chấm công khoa/phòng, Trưởng khoa, giải trình khác chỉ xem |

Từ ngày áp dụng, bảng chấm công (`GET /attendance/sheets/...`) điền ô mặc định theo điểm danh (`source`: `Punch`: buổi có mặt là X, không có đủ vào, ra để trống; người miễn điểm danh X), trả thêm `punchFromDate` và `punchSummaries` (`lateDays`, `earlyDays`, `unaccepted`: trễ, sớm quá số phút cho phép chưa được chấp nhận giải trình, `incomplete`: ngày thiếu điểm danh còn để trống); `GET /attendance/me` trả thêm `punchFromDate`, `explanations`, `punch` từng ngày và `punchMissing` (thiếu điểm danh mà ô vẫn để trống theo điểm danh: cần đề nghị sửa công; ngày đã có ký hiệu khác thì `false`).

## 6p. Phòng họp (`/api/v1/meetings`, quyết định 85a)

Quyền: `meetings.use` (nhân viên), `meetings.manage` (Phòng HCQT); quyền theo cuộc họp do nghiệp vụ kiểm tra: người tổ chức, thư ký sửa, hủy, mời thêm, bỏ tên (khác trả 403 `meetings.not_organizer`); chủ trì, thư ký duyệt người dự thay (`meetings.not_lead`); người không có tên chỉ xem được họp mở (`meetings.not_invited`). Họp kín với người không có tên: `title` là "Họp kín", `hidden: true`, không có nội dung, chủ trì, thư ký, danh sách người. Thời gian gửi kèm múi giờ (ISO 8601), ngày dạng `yyyy-MM-dd` theo giờ Việt Nam. Enum dạng chữ: `kind` (`Invited`, `Open`), `status` (`Scheduled`, `Cancelled`), `roomStatus` (`None`, `Pending`, `Approved`, `Rejected`), `response` (`Pending`, `Accepted`, `Declined`, `Replaced`), `substituteStatus` (`None`, `Pending`, `Approved`, `Rejected`), `source` (`Lead`, `Individual`, `Department`, `Group`, `Role`, `SelfRegistered`, `Substitute`), `repeat` (`None`, `Weekly`, `Monthly`). Lỗi nghiệp vụ trả 422 (`code` `meetings.rule`, câu báo ở `title`) hoặc 400 theo ô (`errors.<ô>`); cuộc họp vừa bị người khác cập nhật trả 409 `meetings.changed`.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/meetings/rooms?includeInactive=` | Phòng họp (`name`, `location`, `capacity`, `equipment`, `note`, `isActive`); `includeInactive` gồm phòng ngưng sử dụng |
| POST, PUT | `/meetings/rooms`, `/meetings/rooms/{id}` | Thêm, sửa phòng họp (`meetings.manage`); tên không trùng |
| GET | `/meetings/rooms/schedule?from=&to=` | Lịch phòng họp (tối đa 31 ngày): `rooms`, `bookings` (`meetingId`, `roomId`, giờ, `title`, `hidden`, `departmentName`, `roomStatus`, `mine`) của cuộc họp đang giữ phòng (chờ duyệt, đã duyệt) |
| GET | `/meetings/groups?includeInactive=` | Nhóm mời đặt sẵn kèm thành viên |
| POST, PUT | `/meetings/groups`, `/meetings/groups/{id}` | `{ name, note, memberIds, isActive }` (`meetings.manage`; tối đa 500 người, người dùng được phòng họp) |
| GET | `/meetings/people?search=&departmentId=` | Tìm nhân viên dùng được phòng họp (tài khoản đang sử dụng, vai trò có `meetings.use`; tối đa 50) |
| GET | `/meetings/roles` | Vai trò có `meetings.use` kèm số người (mời theo vai trò) |
| GET | `/meetings/mine?from=&to=` | Cuộc họp tôi tổ chức, chủ trì, làm thư ký, có tên (mặc định hôm nay đến 60 ngày tới, tối đa 400 ngày): `me` (vai trò, câu trả lời, người dự thay), `changed`, `pendingSubstitutes` |
| GET | `/meetings/open` | Họp mở chưa kết thúc để đăng ký |
| GET | `/meetings/counts` | `{ pendingInvitations, today, changed, substitutesToDecide, roomsRejected, roomRequests }` (số trên menu, dải nhắc trang Tổng quan; `roomRequests` chỉ với `meetings.manage`) |
| GET | `/meetings/room-requests` | Đặt phòng chờ duyệt (`meetings.manage`), sớm trước; `seriesPending`: số buổi chờ của cùng cuộc họp định kỳ |
| GET | `/meetings/{id}` | Chi tiết: `summary`, `content`, chủ trì, thư ký, hủy, duyệt phòng, `seriesIndex`/`seriesTotal`, `invitees`, `actions` (thao tác người xem làm được) |
| POST | `/meetings` | Tạo `{ title, content, kind, isConfidential, capacity, startsAt, endsAt, roomId, location, departmentId, chairUserId, secretaryUserId, repeat, repeatInterval, repeatUntil, invitees: { userIds, departmentIds, groupIds, roleIds } }`; họp định kỳ tạo mọi buổi (trả buổi đầu); phòng trùng giờ trả lỗi ô `roomId` |
| PUT | `/meetings/{id}` | Sửa một buổi (như trên, trừ `departmentId`, lặp lại, người mời); đổi giờ, phòng thì đặt phòng chờ duyệt lại |
| POST | `/meetings/{id}/cancel` | `{ reason }` bắt buộc |
| POST | `/meetings/series/{seriesId}/cancel` | `{ fromMeetingId, reason }`: hủy các buổi chưa diễn ra từ buổi `fromMeetingId` |
| POST, DELETE | `/meetings/{id}/invitees`, `/meetings/{id}/invitees/{inviteeId}` | Mời thêm (bốn cách như khi tạo; người đã có tên bỏ qua), bỏ tên (không bỏ chủ trì, thư ký) |
| POST | `/meetings/{id}/answer` | `{ response: Accepted \| Declined, note }` (vắng phải có `note`); chủ trì, thư ký không trả lời |
| POST | `/meetings/{id}/substitute` | `{ substituteUserId, note }`: đề nghị cử người dự thay (người chưa có tên) |
| POST | `/meetings/{id}/invitees/{inviteeId}/substitute-decision` | `{ approve, note }` (không đồng ý phải có `note`): chủ trì, thư ký |
| POST, DELETE | `/meetings/{id}/registration` | Đăng ký, hủy đăng ký họp mở (hết chỗ trả 422; người khác đăng ký cùng lúc trả 409 `meetings.register_busy`, bấm lại) |
| POST | `/meetings/{id}/seen` | Người có tên đã xem cuộc họp (bỏ dấu `changed`); 204 |
| POST | `/meetings/{id}/room-decision` | `{ approve, note }` (`meetings.manage`; không duyệt phải có `note`) |
| POST | `/meetings/series/{seriesId}/room-decision` | Duyệt, không duyệt mọi buổi đang chờ của cuộc họp định kỳ; trả `{ count }` |
| POST | `/meetings/{id}/room-revoke` | `{ reason }`: Phòng HCQT thu hồi phòng đã duyệt |

**Điểm danh họp (quyết định 85b).** Mở từ 15 phút trước giờ họp; đến sau giờ họp quá `lateAfterMinutes` (trường mới của `POST /meetings`, `PUT /meetings/{id}`, 0–60, mặc định 10) là đi trễ. Chi tiết cuộc họp có thêm `checkIn` (`lateAfterMinutes`, `opensAtUtc`, `open`; `expected`, `present`, `late`, `absent` chỉ với người tổ chức, chủ trì, thư ký; từ quyết định 85c `expected` là số người có tên (trừ người đã có người dự thay), kể cả người đã báo vắng, như danh sách dự họp) và `actions.checkInCode`, `actions.markAttendance`; mỗi người trong `invitees` có `attendance` (`status`: `NotChecked`, `Present`, `Absent`; `checkedInAtUtc`, `method`: `None`, `RoomCode`, `PersonalCode`, `Secretary`; `lateMinutes`, `byName`, `note`) với người tổ chức, chủ trì, thư ký, người khác chỉ có của mình (`null` với người khác); `summary.me` có `attendance`, `checkedInAtUtc`, `lateMinutes`. Nguồn mời mới `WalkIn` (thư ký thêm khi quét mã cá nhân). Phòng họp có thêm `screenUserId`. Mã QR, mã cá nhân: 20 ký tự hex đầu của HMAC-SHA256 (khóa chỉ mục mù) với `meeting-qr:{id}:{bước}` hoặc `meeting-person:{userId}:{bước}`, bước 30 giây, nhận 4 bước đã qua.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/meetings/screen-accounts` | Tài khoản màn hình phòng họp (`meetings.manage`): `userId`, `fullName`, `userName`, `roomId`, `roomName` (vai trò có `meetings.screen`, trừ Quản trị hệ thống) |
| GET | `/meetings/screen` | Màn hình phòng họp (`meetings.screen`, tài khoản đã gán phòng; chưa gán trả 422 `meetings.screen.no_room`): `roomName`, `current` (mã của cuộc họp đã duyệt phòng đang mở điểm danh; họp kín chỉ "Họp kín"), `today` |
| GET | `/meetings/{id}/checkin-code` | Mã điểm danh để mở trên máy chiếu (người tổ chức, thư ký; khác trả 403 `meetings.not_marker`): `open`, `step`, `code`, `seq` (số thứ tự mã, mã dùng một lần), `expiresAtUtc`, `present`, `expected` (số người dự kiến đến, không tính người đã báo vắng); chưa đến giờ thì `open: false`, không có mã |
| POST | `/meetings/checkin` | `{ meetingId, step, code, seq }` (`seq` thiếu thì 0), header `X-Attendance-Device`: người dự quét mã (mạng bệnh viện, điện thoại đã duyệt; lỗi như điểm danh vào/ra `attendance.punch.*`; mã sai 422 `meetings.checkin.qr_invalid`, hết hạn `meetings.checkin.qr_expired`, mã đã có người dùng `meetings.checkin.qr_used`); trả `checkedInAtUtc`, `lateMinutes`, `duplicate`, `registered` |
| GET | `/meetings/my-code` | Mã cá nhân của tôi (`userId`, `step`, `code`, `seq`, `expiresAtUtc`); thư ký quét xong thì `seq` tăng 1 |
| POST | `/meetings/{id}/attendance/scan` | `{ userId, step, code, seq }`: người tổ chức, thư ký quét mã cá nhân (mã sai 422 `meetings.checkin.personal_invalid`, mã đã dùng `meetings.checkin.qr_used`); trả `meeting`, `fullName`, `checkedInAtUtc`, `lateMinutes`, `duplicate`, `added` |
| PUT | `/meetings/{id}/invitees/{inviteeId}/attendance` | `{ attendance: Present \| Absent \| NotChecked, arrivedAt, note }`: người tổ chức, thư ký ghi trên danh sách (có mặt phải có `arrivedAt` trong giờ điểm danh, không sau lúc ghi) |

**Bắt đầu, kết thúc, đổi giờ họp; chọn mọi nhân viên (quyết định 95).** `GET /meetings/people`, `/meetings/roles`, `/meetings/rooms`, `/meetings/groups` và các thao tác của người có tên trong cuộc họp (`/mine`, `/counts`, chi tiết, trả lời, điểm danh, việc sau họp; thư ký sửa, mời thêm) mở cho **mọi nhân viên** (tài khoản có ít nhất một quyền không phải quyền màn hình); tài khoản chỉ có quyền màn hình trả 403. `POST /meetings`, `/meetings/open`, lịch phòng họp vẫn cần `meetings.use`. `people` trả mọi nhân viên đang dùng (không còn lọc theo `meetings.use`). `summary` thêm `startedAtUtc` (null: chưa bắt đầu); chi tiết thêm `progress` (`startedAtUtc`, `startedByName`, `endedAtUtc`, `endedByName`, `rescheduleNote`, `rescheduledByName`, `rescheduledAtUtc`; null với người không xem được nội dung họp kín) và `actions.start`, `actions.end`, `actions.reschedule`; `checkin-code`, mã trên màn hình phòng họp thêm `startedAtUtc`. `lateMinutes` tính từ `startedAtUtc` cộng `lateAfterMinutes` (chưa bắt đầu: 0).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| POST | `/meetings/{id}/start` | Bắt đầu họp (người tổ chức, thư ký; từ lúc mở điểm danh, một lần; 422 `meetings.rule` khi chưa đến giờ, đã bắt đầu, đã kết thúc, đã hủy); trả chi tiết cuộc họp |
| POST | `/meetings/{id}/end` | Kết thúc họp (người tổ chức, thư ký; đã bắt đầu): `endsAtUtc` thành lúc bấm, đóng điểm danh bằng mã; trả chi tiết |
| POST | `/meetings/{id}/reschedule` | `{ startsAt, endsAt, reason }` (lý do bắt buộc, lỗi ở ô `reason`): người tổ chức, thư ký đổi giờ trước khi kết thúc; đã bắt đầu thì chỉ đổi `endsAt`; giờ kết thúc phải sau lúc đổi; tối đa 12 giờ; trùng phòng trả 422 ở ô `startsAt`; giữ trạng thái đặt phòng; người có tên thấy `changed` |

**Sau họp (quyết định 85c).** Chi tiết cuộc họp có thêm `checkIn.locked`, `lockedAtUtc`, `lockedByName`, `reopenNote`, `reopenedByName`, `reopenedAtUtc`; `minutes` (biên bản: `status` `Draft`, `Submitted`, `Approved`; `body`, `conclusion`, `writtenByName`, `updatedAtUtc`, người, giờ gửi duyệt, trả lại kèm `returnNote`, duyệt), `files` (file kèm biên bản: `id`, `taskId`, `fileName`, `contentType`, `sizeBytes`, `uploadedByName`, `uploadedAtUtc`, `canDelete`), `tasks` (việc giao sau họp); người có tên khác người tổ chức, chủ trì, thư ký chỉ thấy `minutes`, `files` khi biên bản đã duyệt (`null`, rỗng khi chưa). `actions` thêm `lockAttendance`, `reopenAttendance`, `exportAttendance`, `writeMinutes`, `decideMinutes`, `reopenMinutes`, `printMinutes`, `assignTasks`. `GET /meetings/mine` thêm `attendanceLocked`, `minutesStatus` (người tổ chức, chủ trì, thư ký); `GET /meetings/counts` thêm `tasksToDo` (việc của tôi mới giao chưa xem, đến hạn trong 2 ngày, quá hạn), `tasksToConfirm` (việc đã báo xong chờ tôi xác nhận), `minutesToApprove` (chủ trì), `attendanceToLock` (cuộc họp kết thúc trong 14 ngày qua chưa chốt; người tổ chức, thư ký). Một việc (`MeetingTaskDto`): `meetingId`, `meetingTitle` (họp kín với người nhận không có tên: "Họp kín", `meetingHidden: true`), `title`, `detail`, người nhận, `dueDate` (`yyyy-MM-dd`), `status` (`Assigned`, `InProgress`, `Reported`, `Done`, `Cancelled`), `overdue`, `dueSoon`, `unseen`, người, giờ giao, `lastNote`, `reportedAtUtc`, `confirmedByName`, `completedAtUtc`, `actions` (`edit`, `cancel`, `confirm`, `return`, `progress`, `report`, `attach`), `events` (`kind`: `Assigned`, `Edited`, `Progress`, `Reported`, `Returned`, `Confirmed`, `Cancelled`; `note`, `byName`, `atUtc`) và `files` (danh sách việc không kèm `events`, `files`). Lỗi quyền trả 403: `meetings.not_marker` (người tổ chức, thư ký), `meetings.not_overseer` (người tổ chức, chủ trì, thư ký), `meetings.not_chair`, `meetings.not_task_lead`, `meetings.not_assignee`, `meetings.task_forbidden`, `meetings.task_upload_forbidden`, `meetings.file_forbidden` (biên bản chưa duyệt), `meetings.file_delete_forbidden`; không thấy trả 404 `meetings.task_not_found`, `meetings.minutes_not_found`, `meetings.file_not_found`, `meetings.upload_not_found`; việc vừa bị người khác cập nhật trả 409 `meetings.task_changed`; lỗi nghiệp vụ 422: `meetings.rule`, `meetings.tasks_limit` (300 việc một cuộc họp), `meetings.files_limit` (biên bản 20 file, một việc 10 file), `meetings.minutes_empty`, `meetings.no_minutes`, `meetings.upload_invalid`, `meetings.upload_incomplete`, `meetings.file_unavailable` (file trong thư mục tài liệu mất hoặc hỏng).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| POST | `/meetings/{id}/attendance/lock` | Chốt điểm danh (người tổ chức, thư ký; sau giờ kết thúc): người chưa điểm danh thành `Absent` (`note` "Không điểm danh" hoặc lý do đã báo vắng); trả chi tiết cuộc họp |
| POST | `/meetings/{id}/attendance/reopen` | `{ note }` bắt buộc: mở lại điểm danh đã chốt (người tổ chức, chủ trì, thư ký); người đã thành `Absent` khi chốt vẫn là `Absent` |
| GET | `/meetings/{id}/attendance/pdf`, `/meetings/{id}/attendance/excel` | Danh sách dự họp (người tổ chức, chủ trì, thư ký): PDF A4 có cột Ký tên (in được trước giờ họp), Excel có giờ đến, đi trễ, cách điểm danh, người ghi, ghi chú |
| PUT | `/meetings/{id}/minutes` | `{ body, conclusion }` (tối đa 20.000, 4.000 ký tự): lưu bản nháp biên bản (người tổ chức, thư ký; từ giờ bắt đầu; biên bản là bản nháp) |
| POST | `/meetings/{id}/minutes/submit` | Gửi chủ trì duyệt (bắt buộc có nội dung, kết luận; chưa có biên bản trả 422 `meetings.no_minutes`). Khi bật ký số (`actions.minutesSigning`, quyết định 96): thân `{ serial, pin }` bắt buộc, chỉ thư ký cuộc họp gửi được (403 `meetings.sign_secretary_only`); thư ký ký PDF biên bản trước khi đổi trạng thái |
| POST | `/meetings/{id}/minutes/approve`, `/meetings/{id}/minutes/return` | Chủ trì duyệt; trả lại `{ note }` bắt buộc, tối đa 500 ký tự (biên bản về bản nháp) |
| | | Ký số khi duyệt (quyết định 96): `approve` nhận thân `{ serial, pin }` (serial chữ và số, tối đa 64 ký tự; PIN tối đa 32 ký tự, không lưu, không ghi nhật ký), chủ trì ký vào bản thư ký đã ký. Lỗi: 400 trường `serial`/`pin` (thiếu, sai PIN, chứng thư số không ký được), 422 `meetings.sign_failed` (dịch vụ ký số báo lỗi), 503 `meetings.sign_unavailable` (không kết nối được dịch vụ ký số); ký lỗi thì biên bản giữ nguyên. `minutes` có thêm `signingEnabled`, `secretarySignedByName/AtUtc`, `chairSignedByName/AtUtc`; `GET /meetings/{id}/minutes/pdf` trả bản PDF đã ký số khi biên bản đã duyệt và đã ký |
| POST | `/meetings/{id}/minutes/reopen` | `{ note }` bắt buộc, tối đa 500 ký tự: chủ trì mở lại biên bản đã duyệt (về bản nháp) |
| GET | `/meetings/{id}/minutes/pdf` | Biên bản (PDF A4; chưa duyệt in chữ "Bản nháp"): người tổ chức, chủ trì, thư ký; người có tên khi đã duyệt (chưa duyệt trả 404 `meetings.minutes_not_found`; chưa có nội dung trả 422 `meetings.minutes_empty`) |
| POST | `/meetings/{id}/uploads` | `{ fileName, size, taskId }`: bắt đầu tải một file (kèm biên bản khi `taskId` trống: người tổ chức, thư ký, biên bản là bản nháp; của một việc: người nhận, người giao, việc chưa xong). Tối đa 10 MB, tên tối đa 200 ký tự, đuôi `.pdf`, `.docx`, `.xlsx`, `.pptx`, `.doc`, `.xls`, `.ppt`, `.jpg`, `.jpeg`, `.png`; trả `{ uploadId, chunkBytes, chunkCount }`. Mỗi người tối đa 5 lượt tải dở; lượt tải quá 1 ngày bị xóa |
| PUT | `/meetings/uploads/{uploadId}/chunks/{index}` | `{ content }` (Base64 của phần thứ `index`, từ 0, đúng `chunkBytes` byte trừ phần cuối): người bắt đầu lượt tải |
| POST | `/meetings/uploads/{uploadId}/complete` | Ghép các phần, kiểm tra phần đầu file đúng loại (PDF, Office, ảnh JPG, PNG), lưu mã hóa trong thư mục tài liệu; trả file (`MeetingFileDto`) |
| GET, DELETE | `/meetings/files/{fileId}` | Tải file (người xem được biên bản hoặc việc); bỏ file (file biên bản: người tổ chức, thư ký khi biên bản là bản nháp; file của việc: người tải lên, người giao khi việc chưa xong), 204 |
| POST | `/meetings/{id}/tasks` | `{ title, detail, assigneeUserIds, dueDate }` (người tổ chức, chủ trì, thư ký; từ giờ bắt đầu): mỗi người một việc; người nhận có quyền `meetings.use`, trong hay ngoài cuộc họp; hạn từ hôm nay đến 2 năm; tên việc tối đa 500, nội dung 2.000 ký tự; trả các việc đã giao |
| GET | `/meetings/tasks?assigned=` | `assigned=false`: việc của tôi; `assigned=true`: việc của các cuộc họp tôi tổ chức, chủ trì, làm thư ký (500 việc giao gần nhất, mới trước) |
| GET, PUT | `/meetings/tasks/{taskId}` | Một việc kèm lịch sử, file; sửa `{ title, detail, dueDate }` (người giao, việc chưa xong) |
| POST | `/meetings/tasks/{taskId}/seen` | Người nhận đã mở việc (bỏ dấu `unseen`) |
| POST | `/meetings/tasks/{taskId}/progress`, `/report` | `{ note }` (tối đa 1.000 ký tự) bắt buộc: người nhận ghi tiến độ (`InProgress`), báo xong kèm kết quả (`Reported`) |
| POST | `/meetings/tasks/{taskId}/confirm`, `/return`, `/cancel` | Người giao: xác nhận hoàn thành `{ note }` không bắt buộc (`Done`); trả lại việc đã báo xong `{ note }` bắt buộc (`InProgress`); hủy `{ note }` bắt buộc (`Cancelled`) |

## 6q. Lịch trực (`/api/v1/duty`, quyết định 81c)

Quyền chi tiết do nghiệp vụ kiểm tra: `attendance.self` (nhân viên: lịch đã duyệt của các khoa/phòng của mình, lịch đã duyệt có mình, lịch toàn viện đã duyệt; lịch của tôi; đổi trực), `duty.plan` (người lập lịch: lịch của các khoa/phòng của tài khoản ở mọi trạng thái), `duty.approve` (Phòng KHTH: mọi lịch, lịch toàn viện, lịch trực toàn viện theo ngày, duyệt đổi trực). Không có quyền nào trong ba quyền trả 403 `duty.forbidden`; lịch không được xem trả 404 `duty.roster.not_found`. Lịch theo tháng dương lịch (`fromDate`–`toDate`); `kind`: `Department` (lịch của khoa/phòng), `Hospital` (lịch toàn viện có tên); `status`: `Draft` (đang lập; lịch bị trả lại về `Draft`, có `returnReason`), `Submitted` (khoa đã gửi), `Approved`. Ô là cả ngày; ký hiệu là ký hiệu trực (nhóm `Duty24`, `DutyShift`) hoặc nghỉ bù (`CompensatoryRest`) đang dùng của danh mục chấm công (mục 6n), không phân biệt chữ hoa, chữ thường, tự đổi sang biến thể đúng loại ngày (T thứ Bảy thành T1). Hai người cùng sửa một lịch: người lưu sau nhận 409 `duty.roster.changed` (tải lại rồi làm lại).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/duty/rosters?year=&month=` | Lịch của tháng: `departments` (các khoa/phòng được xem, khoa chưa lập lịch vẫn có dòng với `rosterId` trống; `status`, `memberCount`, `entryCount`, lúc gửi, lúc duyệt, `returnReason`, `canCreate`), `hospital` (lịch toàn viện; người không phải Phòng KHTH chỉ thấy lịch đã duyệt), `canCreateHospital` |
| GET | `/duty/rosters/{id}` | Một lịch: `days` (ngày, loại ngày), `rows` (người trên lịch: `codes` theo thứ tự ngày, trống là chưa xếp), `conflicts` (ô trùng ngày với lịch khác đã duyệt: người, ngày, ký hiệu, lịch kia), người, giờ gửi, duyệt, trả lại, các thao tác được phép (`canEdit`, `canSubmit`, `canApprove`, `canReturn`, `canDelete`, `canRename`, `canRequestSwap`) |
| POST | `/duty/rosters` | `{ departmentId, year, month }`: lập lịch khoa/phòng (`duty.plan` của khoa đó; có sẵn nhân viên có khoa/phòng chính là khoa này; đã có trả 409 `duty.roster.exists`); `{ title, year, month }`: lập lịch toàn viện (`duty.approve`; tên tối đa 100 ký tự, trùng tên trong tháng trả 409 `duty.roster.title_exists`) |
| PUT | `/duty/rosters/{id}/entries` | `{ cells: [{ userId, date, code }] }` (1–5.000 ô; `code` trống là xóa ô): ghi tất cả hoặc không ghi ô nào (người không có trên lịch, ngày ngoài tháng, ký hiệu không phải trực, nghỉ bù trả 400 ô `cells`); lịch đã gửi, đã duyệt trả 422 `duty.roster.locked` |
| POST, DELETE, PUT, POST | `/duty/rosters/{id}/members`, `/members/{userId}`, `/members/order`, `/members/refresh` | Thêm `{ userId }` (người ở mọi khoa/phòng; tối đa 500 người), bỏ người (xóa các ô của người đó), sắp thứ tự `{ userIds }`, thêm nhân viên mới của khoa (lịch toàn viện trả 422 `duty.roster.hospital`) |
| PUT | `/duty/rosters/{id}/title` | `{ title }`: đổi tên lịch toàn viện còn đang lập (lịch khoa trả 422 `duty.roster.department`) |
| DELETE | `/duty/rosters/{id}` | Xóa lịch đang lập; lịch đã từng có đề nghị đổi trực trả 422 `duty.roster.history`; 204 |
| POST | `/duty/rosters/{id}/submit` | Người lập lịch gửi lịch khoa cho Phòng KHTH (sai trạng thái trả 422 `duty.roster.state`) |
| POST | `/duty/rosters/{id}/approve` | Phòng KHTH duyệt lịch khoa đã gửi hoặc lịch toàn viện đang lập; còn ô trùng với lịch khác đã duyệt trả 422 `duty.roster.conflict` (liệt kê vài ô trùng) |
| POST | `/duty/rosters/{id}/return` | `{ reason }` bắt buộc, tối đa 500 ký tự: Phòng KHTH trả lại lịch đã gửi hoặc đã duyệt (lịch toàn viện: mở lại để sửa); đề nghị đổi trực còn chờ của lịch tự hủy |
| GET | `/duty/rosters/{id}/pdf` | In lịch (PDF A4, theo ngày: người trực, người nghỉ bù; chỗ ký người lập lịch, trưởng khoa/phòng, Phòng KHTH): người xem được lịch |
| GET | `/duty/staff?search=` | Tìm nhân viên ở mọi khoa/phòng (tối đa 30) để thêm vào lịch (`duty.plan`, `duty.approve`) |
| GET | `/duty/hospital?year=&month=` | Lịch trực toàn viện theo ngày (`duty.approve`): `days` (mỗi ngày: `groups` theo lịch đã duyệt, lịch toàn viện trước, mỗi nhóm `duty`, `rest`), `approvedCount`, `pending` (lịch chưa duyệt nên chưa có trong lịch toàn viện) |
| GET | `/duty/hospital/pdf?year=&month=`, `/duty/hospital/export?year=&month=` | Lịch trực toàn viện (`duty.approve`): PDF A4 dọc để Giám đốc ký (tên đơn vị theo cấu hình hệ thống; chỗ ký Phòng Kế hoạch tổng hợp, Giám đốc); Excel mỗi người mỗi ngày một dòng |
| GET | `/duty/me?year=&month=` | Lịch của tôi: `days` (ngày, ký hiệu, lịch) trên các lịch đã duyệt, `rosters` (lịch đã duyệt có tôi, để đề nghị đổi trực) |
| GET | `/duty/swaps?year=&month=` | Đề nghị đổi trực của tháng có tôi (Phòng KHTH: mọi đề nghị): `items` (ngày, ký hiệu của hai người), `status` (`PendingCounterpart`, `PendingApproval`, `Approved`, `Declined`, `Rejected`, `Cancelled`), ý kiến, người, giờ xử lý, thao tác được phép |
| POST | `/duty/swaps` | `{ rosterId, counterpartUserId, dates, reason }`: người trên lịch đã duyệt đề nghị đổi với người cùng lịch (1–31 ngày hai người khác ký hiệu; lịch chưa duyệt trả 422 `duty.swap.roster`; mình không có trên lịch trả 422 `duty.swap.member`; ngày đang có đề nghị khác chờ trả 422 `duty.swap.pending`) |
| POST | `/duty/swaps/{id}/accept`, `/decline`, `/cancel` | Người được đề nghị đồng ý (chuyển Phòng KHTH), không đồng ý `{ note }` không bắt buộc; người đề nghị rút đề nghị còn chờ |
| POST | `/duty/swaps/{id}/approve`, `/reject` | Phòng KHTH duyệt `{ note }` không bắt buộc (hai người đổi ký hiệu của các ngày đó trên lịch, bảng chấm công đổi theo) hoặc không duyệt `{ note }` bắt buộc; sai bước trả 422 `duty.swap.state` |
| GET | `/duty/counts` | `{ swapsToAnswer, swapsToApprove, rostersToApprove }` (số trên menu; hai số sau chỉ với `duty.approve`) |

Bảng chấm công (mục 6n) đọc lịch đã duyệt khi mở bảng: ô `source` = `Duty` là ô theo lịch trực (cả hai buổi của ngày, mọi lịch đã duyệt có người đó); ô người chấm công ghi (`Manual`) và ngày nghỉ phép (`Leave`) được giữ; bảng đã duyệt trả số liệu lúc duyệt.

## 6r. Làm thêm giờ (`/api/v1/overtime`, quyết định 81d)

Quyền chi tiết do nghiệp vụ kiểm tra: `attendance.self` (làm thêm giờ của tôi), `attendance.department` (người chấm công: lập, hủy đề nghị của các khoa/phòng của tài khoản), `overtime.approve` (Trưởng khoa: duyệt đề nghị của nhân viên các khoa/phòng của tài khoản; xem đề nghị, bảng tổng hợp của các khoa đó), `overtime.director` (Ban Giám đốc: duyệt làm thêm giờ của Trưởng khoa và của khoa/phòng chưa có tài khoản Trưởng khoa; xem mọi khoa/phòng), `attendance.manage` (Phòng TCCB: xem mọi khoa/phòng, bảng tổng hợp toàn viện, đặt mức cảnh báo), `attendance.overview` (Ban Giám đốc chấm công: xem mọi khoa/phòng). Không có quyền nào hoặc khoa/phòng không được xem trả 403 `overtime.forbidden`; khoa/phòng không có trả 404 `overtime.department.not_found`.

- **Đề nghị**: một khoảng giờ (`date`, `startTime`, `endTime` dạng `HH:mm`, giờ Việt Nam, tính theo phút; giờ kết thúc trước giờ bắt đầu là sáng hôm sau; hai giờ bằng nhau trả 400 `errors.endTime`) cho một hay nhiều người (`userIds`, tối đa 300) chọn từ nhân viên có khoa/phòng chính là khoa này hoặc có trên bảng chấm công của khoa trong kỳ; các đề nghị lập cùng lần có chung `batchId`. `content` bắt buộc, tối đa 500 ký tự; `compensation`: `Pay` (thanh toán) hoặc `Rest` (nghỉ bù). Ngày lập được: từ ngày đầu kỳ chấm công trước đến 366 ngày sau hôm nay (400 `errors.date`). `isLate`: lập sau (giờ bắt đầu đã qua lúc lập, việc đột xuất).
- **Cấp duyệt** (`level`): `Department` (Trưởng khoa duyệt) hoặc `Director` (Ban Giám đốc duyệt: người làm thêm có quyền `overtime.approve` của khoa/phòng đó, hoặc khoa/phòng chưa có tài khoản Trưởng khoa). Không ai duyệt đề nghị của chính mình. `status`: `Pending`, `Approved`, `Rejected`, `Cancelled`.
- **Khóa theo bảng chấm công** của khoa/phòng trong kỳ của ngày làm thêm: lập, hủy khi chưa có bảng hoặc bảng còn ở khoa (`Draft`); duyệt, không duyệt khi Phòng TCCB chưa duyệt bảng; sai trả 422 `overtime.locked`. Phòng TCCB trả lại bảng thì mở lại.
- **Giờ được tính** (`count`, đề nghị chờ duyệt, đã duyệt): giao của khoảng đề nghị với thời gian có mặt (lượt điểm danh đầu tiên đến lượt cuối cùng; ca qua đêm nhận lượt đến 4 giờ sau giờ kết thúc), làm tròn xuống 15 phút mỗi lần; số phút tách `workdayDay`, `workdayNight`, `restDayDay`, `restDayNight`, `holidayDay`, `holidayNight` (ban đêm 22:00–06:00; loại ngày theo lịch làm việc của khoa/phòng lập và ngày lễ Phòng TCCB khai báo). `state`: `Counted`, `NoPunch`, `NoPunchAfterStart`, `ArrivedAfterEnd`, `SinglePunch`, `UnderRounding`; `final` false là tạm tính (còn nhận lượt điểm danh). Không điểm danh thì không có giờ (kể cả người miễn điểm danh).
- **Cảnh báo** (`warnings`): `excesses` (`kind` `Day`, `Month`, `Year`: tổng giờ dự kiến các đề nghị chờ duyệt, đã duyệt của người đó, mọi khoa/phòng lập, vượt mức cảnh báo), `duties` (ô lịch trực đã duyệt trong ngày làm thêm, trừ nghỉ bù), `regularOverlap` (buổi hành chính trùng khoảng làm thêm). Vượt mức vẫn lập, duyệt được; người duyệt phải ghi lý do (`decidedOverLimit`).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/overtime/options` | Mở trang: `departments` (khoa/phòng xem được, `canCreate`), `limits`, `currentYear`, `currentMonth`, `periodStartDay`, `canApprove`, `canApproveDirector`, `canManage`, `seesAll` |
| GET | `/overtime/staff?departmentId=&date=` | Người chọn được khi lập (người chấm công của khoa): `userId`, `fullName`, `title`, `level` |
| POST | `/overtime/check` | Thân như khi lập; kiểm tra trước, không lưu: `isLate`, `plannedMinutes`, `regularOverlap`, `people` (mỗi người: `level`, `excesses`, `duties`, `conflict`: đã có đề nghị chờ duyệt, đã duyệt trùng giờ) |
| POST | `/overtime/requests` | `{ departmentId, date, startTime, endTime, userIds, content, compensation }`: lập cho tất cả hoặc không ai (người chấm công của khoa); có người đã có đề nghị trùng giờ trả 422 `overtime.overlap`, người không chọn được 400 `errors.userIds`; trả các đề nghị đã lập |
| GET | `/overtime/requests?departmentId=&year=&month=` | Đề nghị của khoa/phòng trong kỳ: `sheetStatus`, `canCreate`, `requests` (kèm `count`, `warnings`, `canDecide`, `canCancel`) |
| GET | `/overtime/requests/pending` | Đề nghị chờ tôi duyệt, mọi kỳ (`overtime.approve`: cấp `Department` của các khoa/phòng của tài khoản; `overtime.director`: cấp `Director`); không có hai quyền này trả 403 |
| POST | `/overtime/requests/decide` | `{ ids, approve, note }` (1–300 đề nghị, tất cả hoặc không đề nghị nào): không duyệt phải có `note`; duyệt đề nghị vượt mức cảnh báo phải có `note` (400 `errors.note`). Lỗi: 404 `overtime.not_found`; 403 `overtime.head_only` (cấp `Department` của khoa không phải của mình), `overtime.director_only` (cấp `Director`), `overtime.own`; 422 `overtime.decided`, `overtime.locked` |
| POST | `/overtime/requests/{id}/cancel` | Hủy đề nghị chờ duyệt hoặc đã duyệt (người chấm công của khoa hoặc người lập; khác 403 `overtime.cancel_forbidden`); đã không duyệt, đã hủy trả 422 `overtime.inactive`; xử lý cùng lúc trả 409 `overtime.conflict` |
| GET | `/overtime/mine?year=&month=` | Làm thêm giờ của tôi trong kỳ (mọi khoa/phòng lập, không có cảnh báo) |
| GET | `/overtime/summary?departmentId=&year=&month=` | Bảng tổng hợp, chỉ đề nghị đã duyệt: `rows` (mỗi người, mỗi khoa/phòng một dòng: `pay` theo loại, `restMinutes`, `totalMinutes`, `requestCount`, `overMonthLimit` theo giờ được tính, `hasOverLimitApproval`, `hasProvisional`), `payTotal`, `restTotal`, `total`, `pendingCount` (còn chờ duyệt, chưa có trong bảng), `details`, `sheetStatus`, `limits`. Không có `departmentId` là toàn viện (`attendance.manage`, `attendance.overview`, `overtime.director`) |
| GET | `/overtime/summary/export?departmentId=&year=&month=&format=&detail=` | `format=xlsx`: một khoa/phòng cùng khung bản in, có chỗ ký (`lam-them-gio-{năm}-{tháng}.xlsx`); toàn viện hoặc `detail=true` (mỗi đề nghị đã duyệt một dòng) là bảng dữ liệu (`lam-them-gio[-toan-vien][-chi-tiet]-{năm}-{tháng}.xlsx`). `format=pdf`: một khoa/phòng, A4 ngang, chỗ ký Người lập, Trưởng khoa, Phòng TCCB, Giám đốc (`lam-them-gio-{năm}-{tháng}.pdf`; toàn viện trả 400 `errors.departmentId`, `detail=true` trả 400 `errors.detail`). Định dạng khác trả 400 `errors.format`; `Cache-Control: no-store` |
| GET, PUT | `/overtime/limits` | Mức cảnh báo `{ workdayHours, restDayHours, monthHours, yearHours }` (mặc định 4, 12, 40, 200; lưu trong tham số chấm công). Sửa: `attendance.manage`; mỗi ngày thường, mỗi ngày nghỉ hằng tuần hoặc lễ, Tết 1–24 giờ, mỗi kỳ 1–744 giờ, mỗi năm 1–8784 giờ, sai trả 400 ở trường đó |

Công của tôi (`GET /attendance/me`, mục 6n) không đổi; trang Công của tôi gọi thêm `GET /overtime/mine` để hiện làm thêm giờ của tôi.

## 6s. Thu nhập tăng thêm, trang TH1 và TH2 (`/api/v1/attendance/bonus`, quyết định 81e)

Xem (mọi `GET`, kể cả xuất file): `attendance.manage` (Phòng TCCB) hoặc `attendance.overview` (Ban Giám đốc); khác trả 403 `bonus.forbidden`. Ghi (lập, sửa, chốt, mở chốt, nhóm, hồ sơ, nhập Excel): chỉ `attendance.manage`, khác trả 403 `bonus.manage_only`. Mức hưởng là số từ 0 đến 1, hai chữ số thập phân (0,7 là 70%); số ngày tính theo nửa ngày. Phần mềm không tính tiền.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/attendance/bonus/options` | `year`, `month` (kỳ chấm công hiện tại), `periodStartDay`, `canManage` |
| GET | `/attendance/bonus/months/{year}/{month}` | Trạng thái tháng: `fromDate`, `toDate`, `pending` (khoa/phòng chưa có bảng chấm công được Phòng TCCB duyệt), `changed` (khoa/phòng có bảng được duyệt sau lần lập gần nhất), `sheet` (null khi chưa lập): `status` (`Draft`, `Locked`), người và giờ lập, chốt, mở chốt, `unlockReason`, `pages` (`Th1`, `Th2`; mỗi trang có `groups` với các dòng và `summary`) |
| POST | `/attendance/bonus/build` | `{ year, month }`: lập hoặc lập lại; giữ các chỗ đã sửa tay của người còn trên bảng. Còn khoa/phòng chưa duyệt trả 422 `bonus.pending`; không có ai trả 422 `bonus.empty`; bảng đã chốt trả 422 `bonus.locked` |
| PUT | `/attendance/bonus/months/{year}/{month}/rows/{rowId}` | `{ rate, rateNote, excludedDays, excludedReason, note }`: mức hưởng khác số phần mềm tính phải có `rateNote`; số ngày khác số phần mềm tính phải có `excludedReason` (0 đến số ngày của kỳ, bội của 0,5); sai trả 400 `errors.<tên ô>`; 404 `bonus.row.not_found`; 422 `bonus.locked` |
| POST | `/attendance/bonus/months/{year}/{month}/lock` | Chốt; còn khoa/phòng chưa duyệt trả 422 `bonus.pending`, có bảng chấm công duyệt sau lần lập trả 422 `bonus.changed` |
| POST | `/attendance/bonus/months/{year}/{month}/unlock` | `{ reason }` bắt buộc (400 `errors.reason`); bảng chưa chốt trả 422 `bonus.not_locked` |
| GET | `/attendance/bonus/months/{year}/{month}/export?format=` | `format=xlsx` (hai trang TH1, TH2) hoặc `pdf` (A4 dọc, chỗ ký Người lập, Phòng Tổ chức cán bộ, Giám đốc): `thu-nhap-tang-them-{năm}-{tháng}.xlsx|pdf`; bảng chưa chốt thì file ghi rõ chưa chốt và tên có `-chua-chot`; chưa lập trả 404 `bonus.not_found` |
| GET, POST | `/attendance/bonus/groups` | Nhóm: `{ name, page, sortOrder, departmentIds, isActive }`; trùng tên hoặc khoa/phòng đã thuộc nhóm khác trả 400 `errors.name`, `errors.departmentIds` |
| PUT, DELETE | `/attendance/bonus/groups/{id}` | Sửa, xóa; 404 `bonus.group.not_found`; còn người chọn làm nhóm riêng thì không xóa được (422 `bonus.group.in_use`) |
| GET | `/attendance/bonus/staff` | Hồ sơ: `employeeCode`, `hireDate` (đặt ở hồ sơ phép năm), `financeCode`, `bonusRate`, `terminationDate`, `bonusGroupId`, `bonusGroupName` |
| PUT | `/attendance/bonus/staff/{userId}` | `{ financeCode, bonusRate, terminationDate, bonusGroupId }`; Mã TCKT trùng người khác trả 400 `errors.financeCode`; 404 `bonus.staff.not_found` |
| POST | `/attendance/bonus/staff/finance-codes/import` | `{ fileName, contentBase64, commit }`: file `.xlsx` tối đa 1 MB có cột **Mã nhân viên** và **Mã TCKT**; `commit=false` chỉ kiểm tra, trả `rows` (mã đang có, mã mới) và `errors` theo dòng; `commit=true` nhập tất cả hoặc không dòng nào (`imported`) |

`GET /attendance/sheets/export` (mục 6n) thêm hai trang **TH1**, **TH2** sau trang Ký hiệu khi bảng thu nhập tăng thêm của tháng đã chốt. Ký hiệu chấm công (`/attendance/symbols`) thêm `fullPeriodBonusRate` (null hoặc 0 đến 1; chỉ nhận với ký hiệu thuộc `StudyNoWork`, `UnpaidLeave`, `SocialInsurance`): nghỉ cả kỳ bằng ký hiệu này thì hưởng mức đó, không trừ ngày.

## 6t. Hao mòn tài sản cố định (`/api/v1/equipment`, quyết định 91)

Theo Thông tư 141/2025/TT-BTC. Xem (mọi `GET`, kể cả xuất file, trừ file số dư): một trong `equipment.finance` (Phòng TCKT), `equipment.manage` (phòng quản lý thiết bị), `equipment.director` (lãnh đạo); khác trả 403 `equipment.forbidden`. Ghi (bộ quy định, danh mục, gắn loại, tính, chốt, mở chốt, thông tin kế toán, thay đổi nguyên giá, nhập Excel) và `GET /depreciation/balances/export`: chỉ `equipment.finance`. Người xem thấy tài sản của mọi nhóm thiết bị. Số tiền là đồng, số nguyên; tỷ lệ là phần trăm một năm.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/equipment/depreciation/regulations` | Các bộ quy định: `name`, `documentNumber`, `effectiveFrom`, `appliesFromYear`, `appliesToYear` (null: đang áp dụng), `minCost`, `minLifeYears`, `transitionMethod` (`RemainingValueOverRemainingYears`, `CostTimesRate`), `categoryCount`, `locked` (đã dùng để chốt năm), `closedYears` |
| GET | `/equipment/depreciation/regulations/{id}` | `regulation`, `categories` (`code`, `name`, `groupName`, `lifeYears`, `ratePercent`, `sortOrder`), `mappings` (mỗi loại thiết bị một dòng, `categoryId` null là chưa gắn), `canManage`; 404 `equipment.regulation_not_found` |
| POST | `/equipment/depreciation/regulations` | Thêm bộ: các trường trên và `copyFromId` (chép danh mục, gắn loại từ bộ khác). Sai trả 400 `equipment.regulation_invalid`; trùng năm bắt đầu trả 409 `equipment.regulation_year_exists`; năm bắt đầu rơi vào năm đã chốt trả 422 `equipment.regulation_year_closed` |
| PUT, DELETE | `/equipment/depreciation/regulations/{id}` | Sửa, xóa; bộ đã dùng để chốt năm thì không sửa được (422 `equipment.regulation_locked`); bộ đã dùng để tính hao mòn thì không xóa được (422 `equipment.regulation_in_use`) |
| POST | `/equipment/depreciation/regulations/{id}/categories` | Thêm loại tài sản; trùng mã trả 409 `equipment.category_code_exists`; sai trả 400 `equipment.category_invalid` |
| PUT, DELETE | `/equipment/depreciation/regulations/{id}/categories/{categoryId}` | Sửa, xóa loại; 404 `equipment.category_not_found` |
| PUT | `/equipment/depreciation/regulations/{id}/mappings` | `{ items: [{ typeId, categoryId }] }`: gắn loại thiết bị với loại tài sản; sai trả 400 `equipment.mapping_invalid` |
| GET | `/equipment/depreciation/regulations/{id}/categories/export` | Danh mục dạng Excel (cũng là file mẫu để nhập) |
| POST | `/equipment/depreciation/regulations/{id}/categories/import` | `{ fileName, contentBase64, commit }`: file `.xlsx` tối đa 1 MB; `commit=false` chỉ kiểm tra, trả `rows`, `errors` theo dòng; `commit=true` nhập tất cả hoặc không dòng nào (`added`, `updated`); mã đã có thì sửa, mã mới thì thêm |
| GET | `/equipment/depreciation/periods` | Các năm đã tính: `year`, `status` (`Draft`, `Closed`), bộ quy định dùng, người và giờ tính, chốt, mở chốt, `reopenReason` |
| GET | `/equipment/depreciation/years/{year}` | Tổng hợp năm: `period` (null: chưa tính, `estimated=true`, số là ước tính theo dữ liệu hiện tại), `total`, `byCategoryGroup`, `byDepartment`, `toolCount`, `missingCount`, `canCompute`, `computeBlockedReason` |
| GET | `/equipment/depreciation/years/{year}/lines` | Từng tài sản, phân trang (`page`, `pageSize`); lọc `search`, `group`, `departmentId`, `categoryGroup`, `basis`. Mỗi dòng: `classification` (`FixedAsset`, `Tool`, `Special`), loại tài sản, `startYear`, `lifeYears`, `ratePercent`, `cost`, `costIncrease`, `costDecrease`, `openingAccumulated`, `annualAmount`, `amount`, `closingAccumulated`, `remainingValue`, `basis` (`Rate`, `Transition`, `FinalYear`, `Expired`, `FullyDepreciated`, `NotUsable`, `Special`, `Disposed`, `Missing`), `issue` |
| POST | `/equipment/depreciation/years/{year}/compute` | Tính hoặc tính lại (kỳ nháp). Chưa có bộ quy định của năm, năm trước chưa chốt (trừ năm đầu tiên) trả 422 `equipment.depreciation_blocked`; năm đã chốt trả 422 `equipment.depreciation_closed` |
| POST | `/equipment/depreciation/years/{year}/close` | Chốt; chưa tính trả 422 `equipment.depreciation_not_computed`; còn tài sản thiếu thông tin trả 422 `equipment.depreciation_missing` |
| POST | `/equipment/depreciation/years/{year}/reopen` | `{ reason }` bắt buộc (400 `equipment.depreciation_reopen_invalid`); đã tính năm sau trả 422 `equipment.depreciation_later_exists` |
| DELETE | `/equipment/depreciation/years/{year}` | Xóa kỳ nháp; kỳ đã chốt trả 422 `equipment.depreciation_closed`; 404 `equipment.depreciation_not_found` |
| GET | `/equipment/depreciation/years/{year}/export`, `/pdf`, `/ledger` | Bảng tính hao mòn năm dạng Excel, PDF có chỗ ký (`bang-tinh-hao-mon-{năm}.pdf`), sổ tài sản cố định của năm dạng Excel; kỳ chưa chốt thì file ghi rõ chưa chốt |
| GET | `/equipment/depreciation/alerts?group=` | Tài sản đã tính đủ hao mòn còn dùng và tài sản hết thời gian sử dụng trong năm nay hoặc năm sau: `fullyDepreciatedCount`, `expiringCount`, `items` |
| GET | `/equipment/depreciation/alerts/export?group=` | Danh sách trên dạng Excel |
| GET | `/equipment/depreciation/balances` | Mỗi tài sản: `cost`, `startYear`, `openingYear`, `openingAccumulated`, `categoryCode`, `lifeYears` (ghi riêng), `special`, `locked` (đã có năm chốt) |
| GET | `/equipment/depreciation/balances/export` | File Excel số dư theo mã tài sản để điền rồi nhập lại |
| POST | `/equipment/depreciation/balances/import` | `{ fileName, contentBase64, commit, openingYear }`: nhập nguyên giá, năm bắt đầu, hao mòn lũy kế đến 31/12 `openingYear`; kiểm tra rồi nhập như danh mục; thiếu file hoặc năm trả 400 `errors.file`, `errors.openingYear` |
| GET | `/equipment/assets/{assetId}/depreciation` | Thẻ hao mòn của tài sản: `classification` (null: năm nay chưa có bộ quy định), `current`, `finance` (`kind`: `Auto`, `Special`; `categoryCode`, `lifeYears`, `startYear`, `openingYear`, `openingAccumulated`, `note`), `costChanges`, `years`, `categories`, `lastClosedYear`, `canManage`; 404 `equipment.asset_not_found` |
| PUT | `/equipment/assets/{assetId}/depreciation` | Sửa thông tin kế toán (`cost` null là giữ nguyên); sai trả 400 `equipment.finance_invalid`; tài sản đã có năm chốt mà đổi nguyên giá, năm bắt đầu, số dư trả 422 `equipment.finance_locked` |
| POST | `/equipment/assets/{assetId}/cost-changes` | `{ changedOn, reason, amount, documentNumber, note }`; `reason`: `Upgrade`, `Dismantle`, `AddPart`, `Damage`, `Revaluation`, `Other`; `amount` dương là tăng, âm là giảm; sai trả 400 `equipment.cost_change_invalid`; ngày thuộc năm đã chốt trả 422 `equipment.cost_change_closed` |
| DELETE | `/equipment/assets/{assetId}/cost-changes/{changeId}` | Xóa lần thay đổi; đã vào năm chốt hoặc không phải lần mới nhất trả 422 `equipment.cost_change_locked`; 404 `equipment.cost_change_not_found` |
| GET | `/equipment/assets/{assetId}/depreciation/card` | Thẻ tài sản cố định (PDF, `the-tai-san-{mã}.pdf`) |

Cách tính một năm: tài sản đủ tiêu chuẩn của bộ quy định áp dụng năm đó (nguyên giá từ `minCost`, thời gian sử dụng từ `minLifeYears` năm) là tài sản cố định, còn lại là công cụ, dụng cụ (không tính hao mòn). Hao mòn năm = nguyên giá × tỷ lệ; tài sản đã dùng từ trước khi bộ quy định áp dụng tính theo `transitionMethod` (mặc định giá trị còn lại ÷ số năm sử dụng còn lại); năm cuối tính bằng giá trị còn lại. Năm đã chốt giữ nguyên số và bộ quy định đã dùng.

## 6u. Trình ký văn bản (`/api/v1/documents`, quyết định 93)

Cần một trong `documents.use`, `documents.assign`, `documents.issue`, `documents.monitor`. Người gọi chỉ thấy hồ sơ có tên mình (người giao, người soạn, người ký); `documents.issue` và `documents.monitor` thấy mọi hồ sơ. Hồ sơ không xem được trả 404 `documents.not_found`. Sai dữ liệu nhập trả 400 kèm lỗi theo ô (`title`, `docType`, `summary`, `dueDate`, `drafterUserId`, `signerUserIds`, `note`, `number`, `issuedDate`, `fileName`); trái quy tắc nghiệp vụ trả 422 `documents.rule`; không đủ quyền trả 403 (`documents.assign_forbidden`, `documents.issue_forbidden`, `documents.file_forbidden`); hai người thao tác cùng lúc trả 409 `documents.changed`. Enum là chuỗi.

Trạng thái `status`: `Requested` (chờ nhận việc), `Drafting`, `InReview`, `Returned`, `Approved` (ký đủ, chờ ban hành), `Issued`, `Cancelled`. Bước ký `Waiting`, `Current`, `Approved`, `Returned`, `Skipped`. Loại file `Draft`, `Signed`, `Issued`.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/documents/summary` | `todo` (số hồ sơ chờ người gọi xử lý), `canAssign`, `canIssue`, `canSeeAll` |
| GET | `/documents?box=&status=&text=` | Danh sách (tối đa 300). `box`: `Todo`, `Mine` (tôi soạn), `Assigned` (tôi giao), `Signing` (trình tôi ký), `All`. Mỗi dòng: `code` (TK-năm-số), `title`, `docType`, `status`, `round`, `drafterName`, `requestedByName`, `dueDate`, `isOverdue`, `currentSignerName`, `stepsDone`, `stepsTotal`, các mốc `createdAtUtc`, `submittedAtUtc`, `waitingSinceUtc`, `approvedAtUtc`, `issuedAtUtc`, `issuedNumber`, `issuedDate`, `needsMe` |
| GET | `/documents/people?text=` | Tìm nhân viên dùng được phân hệ (ít nhất 2 ký tự, tối đa 30 người) để chọn người soạn, người ký |
| GET | `/documents/{id}` | Chi tiết: `info`, `summary`, `steps` (từng lần trình, `receivedAtUtc`, `decidedAtUtc`, `comment`, `canAttach`), `files` (`canRemove`), `events` (nhật ký: `kind`, `round`, `note`, `byName`, `atUtc`), `can` (thao tác người gọi làm được) |
| POST | `/documents` | Lập hồ sơ: `{ title, docType, summary, dueDate, drafterUserId }`. Có `drafterUserId` là giao người khác soạn (cần `documents.assign`, bắt buộc `dueDate`); trống là tự soạn |
| PUT | `/documents/{id}` | Sửa khi chưa trình hoặc bị trả lại (người giao, người soạn; chỉ người giao hoặc người tự lập đổi hạn) |
| POST | `/documents/{id}/accept` | Người soạn nhận việc |
| POST | `/documents/{id}/submit` | Trình ký: `{ signerUserIds (theo thứ tự, 1–10 người), note }`; phải có bản thảo |
| POST | `/documents/{id}/approve`, `/return` | Người đang giữ lượt ký đồng ý hoặc trả lại: `{ note }` (trả lại bắt buộc có ý kiến) |
| POST | `/documents/{id}/withdraw` | Người soạn rút hồ sơ đang trình: `{ note }` |
| POST | `/documents/{id}/issue` | Văn thư ban hành: `{ number, issuedDate }`; phải có bản ban hành đính kèm |
| POST | `/documents/{id}/cancel` | Người giao (hoặc người tự lập) hủy: `{ note }` |
| POST | `/documents/{id}/uploads` | Bắt đầu tải file: `{ fileName, size, kind, stepId }` (`stepId` chỉ với `Signed`) → `uploadId`, `chunkBytes`, `chunkCount` |
| PUT | `/documents/uploads/{uploadId}/chunks/{index}` | Một phần của file: `{ content }` (Base64) |
| POST | `/documents/uploads/{uploadId}/complete` | Ghép, kiểm tra nội dung đầu file, lưu mã hóa; trả chi tiết hồ sơ |
| GET, DELETE | `/documents/files/{fileId}` | Tải file về; bỏ file (người tải lên, khi còn được thêm loại file đó) |

## 6v. Thông báo đẩy về điện thoại (`/api/v1/push`, quyết định 98)

Mọi tài khoản nhân viên đã đăng nhập (không phải kiosk, màn hình). Mỗi người chỉ thấy, sửa, gỡ máy của chính mình. Loại thông báo `topics`: `critical` (kết quả nguy cấp, luôn có), `meetings` (phòng họp), `personnel` (nghỉ phép, làm thêm giờ, đổi trực), `work` (trình ký văn bản, việc sau họp), `chat` (tin nhắn Trao đổi nội bộ, quyết định 145). Nội dung thông báo không có tên, mã người bệnh, không có tên họp kín, không có trích yếu văn bản (chỉ mã TK-năm-số).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/push` | `enabled` (máy chủ đã đặt khóa VAPID), `publicKey` (khóa công khai để trình duyệt đăng ký), `devices` (`endpoint`, `deviceName`, `topics`, `updatedAtUtc`) |
| POST | `/push/subscriptions` | Bật trên máy này: `{ endpoint, p256dh, auth, deviceName, topics }`. Địa chỉ nhận phải là HTTPS của dịch vụ thông báo được phép (`WebPush:AllowedHosts`); địa chỉ đã thuộc tài khoản khác thì chuyển sang người gọi |
| PUT | `/push/subscriptions/topics` | Đổi loại nhận: `{ endpoint, topics }` |
| POST | `/push/subscriptions/remove` | Gỡ một máy: `{ endpoint }`; gọi lại nhiều lần không lỗi (phần mềm gọi khi đăng xuất) |
| POST | `/push/subscriptions/test` | Gửi thông báo thử "Thông báo thử" tới máy đó, trả kết quả gửi |

## 6w. Gửi mẫu cận lâm sàng (`/api/v1/sample-registrations`, `/api/v1/sample-units`, `/api/v1/sample-settings`, quyết định 118, 119)

Đơn vị gửi mẫu cận lâm sàng (phòng khám, cơ sở y tế gửi mẫu tới bệnh viện, người bệnh không tới khám) lập **phiếu đăng ký thông tin người bệnh** (mẫu QT-KNGT/BM03 lần 08, 12 mục, không có chữ ký) trước khi gửi mẫu. Bệnh viện **nhận mẫu** theo phiếu (quyết định 119): chỉ phiếu còn chờ nhận mẫu mới nhận được. Quyền do nghiệp vụ kiểm tra:

| Quyền | Ai | Làm được |
|---|---|---|
| `samples.register` | Tài khoản của đơn vị gửi mẫu (vai trò `SAMPLE_UNIT`, gắn với một đơn vị qua `sampleUnitId`, mục 4) | Lập, sửa, thu hồi, xem, in phiếu và xuất danh sách **của đơn vị mình** |
| `samples.read` | Bệnh viện | Xem, in phiếu, xuất danh sách của mọi đơn vị, lọc theo đơn vị, tra phiếu theo số; xem danh mục đơn vị, hạn nhận mẫu |
| `samples.receive` | Người nhận mẫu của bệnh viện | Như `samples.read` (không cần có thêm quyền đó), thêm: nhận mẫu theo phiếu |
| `samples.manage` | Bộ phận nhận mẫu (vai trò `SAMPLE_RECEIVER` có cả ba quyền trên) | Như `samples.read`, thêm: thu hồi phiếu của mọi đơn vị; hủy nhận mẫu ghi nhầm; đặt hạn nhận mẫu; thêm, sửa, ngưng dùng đơn vị gửi mẫu |

**Trạng thái phiếu** (`status`, tính lúc đọc, không lưu): `Pending` (chờ nhận mẫu: chưa thu hồi, chưa nhận, chưa quá hạn), `Expired` (quá hạn: chưa nhận mẫu mà đã quá `receiveDeadlineUtc` = giờ lập + hạn nhận mẫu), `Received` (đã nhận mẫu), `Cancelled` (đã thu hồi). Hạn nhận mẫu (giờ, mặc định 24, từ 1 đến 720) đặt ở `/sample-settings`; đổi hạn có hiệu lực ngay với mọi phiếu chưa nhận mẫu, kể cả phiếu đã lập.

**Tài khoản đơn vị gửi mẫu là người ngoài bệnh viện.** Tài khoản có `samples.register`, hoặc mang vai trò `SAMPLE_UNIT` (tài khoản còn phải đổi mật khẩu tạm chưa có quyền nào trong token, nhận ra bằng vai trò), chỉ gọi được các endpoint `/sample-registrations` ở bảng dưới (trừ `by-number`, `receive`, `undo-receive` chỉ dành cho bệnh viện), `GET /auth/me`, `POST /auth/change-password`, `GET /features` và các endpoint không cần đăng nhập (đăng nhập, làm mới phiên, đăng xuất, logo, nhãn môi trường, trạng thái bảo trì). Mọi endpoint khác, kể cả `/sample-registrations/by-number`, `/sample-registrations/{id}/receive`, `/sample-registrations/{id}/undo-receive`, `/sample-settings`, `/sample-units`, `/departments`, `/users`, `/roles`, `/patients` và endpoint thêm sau này, trả `403 samples.unit_scope` (`SampleUnitAccessMiddleware`: mặc định từ chối, endpoint được phép gắn `[AllowSampleUnit]`). Đơn vị của tài khoản đọc từ CSDL ở mỗi lần gọi: đổi đơn vị, ngưng dùng đơn vị, ngưng sử dụng tài khoản có hiệu lực ngay, không chờ hết phiên. Khi đang giới hạn truy cập theo mạng (quyết định 80), tài khoản đơn vị đăng nhập, làm mới phiên và gọi các endpoint trên từ ngoài mạng bệnh viện được, kể cả lúc còn phải đổi mật khẩu tạm (lúc đó `/sample-registrations` trả `403 samples.forbidden` cho tới khi đổi mật khẩu).

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/sample-registrations/context` | Việc tài khoản làm được: `{ canRegister, canReadAll, canManage, canReceive, unit, validHours }`. `unit` (`id`, `code`, `name`, `isActive`) là đơn vị của tài khoản đơn vị, `null` với tài khoản bệnh viện. `canRegister` chỉ `true` khi tài khoản có `samples.register`, đã gắn đơn vị và đơn vị đang dùng. `validHours`: hạn nhận mẫu đang đặt (giờ) |
| GET | `/sample-registrations?unitId=&from=&to=&keyword=&state=&page=1&pageSize=20` | Danh sách, mới lập trước. `unitId` chỉ có tác dụng với bệnh viện (tài khoản đơn vị luôn chỉ nhận phiếu của đơn vị mình, kể cả khi gửi `unitId` khác). `from`, `to` (`yyyy-MM-dd`) là ngày lập theo giờ Việt Nam, tính cả hai đầu. `keyword` (tối đa 100 ký tự) khớp số phiếu, họ tên (đủ mọi chữ, thứ tự nào cũng được, không phân biệt dấu, như quyết định 116) hoặc đúng cả số căn cước, số hộ chiếu (tìm qua chỉ mục mù). `state`: `Active` (chưa thu hồi: chờ nhận mẫu, quá hạn, đã nhận mẫu), `Pending`, `Expired`, `Received`, `Cancelled`, bỏ trống là tất cả; giá trị khác → `400` ở `State`. Mỗi dòng: `id`, `number`, `sampleUnitId`, `sampleUnitCode`, `sampleUnitName`, `fullName`, `gender`, `dateOfBirth`, `citizenIdMasked`, `phoneNumberMasked` (che bớt), `createdByName`, `createdAtUtc`, `isCancelled`, `status`, `receiveDeadlineUtc`, `receivedAtUtc`, `receivedByName` |
| GET | `/sample-registrations/{id}` | Chi tiết đủ 12 mục (số căn cước, mã thẻ BHYT, số điện thoại đầy đủ), `sampleUnitIsActive`, `createdByName`, `createdAtUtc`, `updatedAtUtc`, `isCancelled`, `cancelledAtUtc`, `cancelledByName`, `cancelReason`, `status`, `receiveDeadlineUtc`, `receivedAtUtc`, `receivedByName`, `canEdit`, `canCancel`, `canReceive`, `canUndoReceive`. Ghi nhật ký `SampleRegistrations.Viewed`. Phiếu của đơn vị khác → `404 samples.not_found` (không lộ là có phiếu) |
| GET | `/sample-registrations/by-number?number=` | Bệnh viện (`samples.read`, `samples.receive` hoặc `samples.manage`) tra phiếu theo số ghi kèm mẫu: đủ số (`CLS-2026-000015`, không phân biệt hoa thường, bỏ khoảng trắng) hoặc chỉ số ở cuối (`15`, `000015`). Trả chi tiết như trên, ghi nhật ký `SampleRegistrations.Viewed`. Không có → `404 samples.not_found`; nhiều phiếu cùng số cuối (các năm) → `422 samples.number_ambiguous`; bỏ trống → `400` ở `number` |
| POST | `/sample-registrations/{id}/receive` | `samples.receive`. Nhận mẫu theo phiếu (không có dữ liệu gửi lên): ghi giờ, người nhận. Chỉ phiếu `Pending`: phiếu đã thu hồi → `422 samples.cancelled`, quá hạn → `422 samples.expired`, đã nhận mẫu → `422 samples.received`; hai người nhận cùng lúc thì một người nhận được, người kia `409` hoặc `422 samples.received`. Phiếu của đơn vị đã ngưng dùng vẫn nhận được khi còn hạn. Ghi nhật ký `SampleRegistrations.Received` |
| POST | `/sample-registrations/{id}/undo-receive` | `samples.manage`. Hủy nhận mẫu ghi nhầm `{ "reason": "…" }` (bắt buộc, tối đa 500 ký tự, thiếu → `422 samples.rule`): phiếu trở lại `Pending` (hoặc `Expired` nếu đã quá hạn). Phiếu chưa nhận mẫu → `422 samples.not_received`. Ghi nhật ký `SampleRegistrations.ReceiptUndone` (số phiếu, lý do, người và giờ đã nhận) |
| POST | `/sample-registrations` | Lập phiếu (chỉ tài khoản đơn vị). Số phiếu `CLS-{năm}-{6 chữ số}` do máy chủ cấp (sequence, không trùng khi lập đồng thời); phiếu sai dữ liệu không làm mất số. Đơn vị gửi mẫu lấy theo tài khoản, không nhận từ dữ liệu gửi lên |
| PUT | `/sample-registrations/{id}` | Sửa phiếu còn chờ nhận mẫu (`Pending`) của đơn vị mình (đơn vị đang dùng), gửi đủ các trường. Sửa không kéo dài hạn nhận mẫu (hạn tính từ giờ lập). Phiếu quá hạn → `422 samples.expired` (lập phiếu mới); đã nhận mẫu → `422 samples.received` |
| POST | `/sample-registrations/{id}/cancel` | Thu hồi phiếu `{ "reason": "…" }` (bắt buộc, tối đa 500 ký tự): đơn vị lập phiếu, hoặc `samples.manage`. Thu hồi được phiếu chờ nhận mẫu và phiếu quá hạn; phiếu đã nhận mẫu → `422 samples.received`. Phiếu giữ lại (ghi người thu hồi, giờ thu hồi, lý do), không sửa, không nhận mẫu được nữa. Không có API xóa phiếu |
| GET | `/sample-registrations/{id}/pdf` | In một phiếu theo mẫu (PDF A4, `Cache-Control: no-store`): tên đơn vị chủ quản, tên bệnh viện, logo lấy ở Cấu hình hệ thống; ô mã số `QT-KNGT/BM03`, lần ban hành `08`; số phiếu, đơn vị gửi mẫu, người lập và giờ lập; dòng hạn nhận mẫu (phiếu chờ nhận mẫu) hoặc giờ, người nhận mẫu (phiếu đã nhận mẫu); phiếu đã thu hồi có dòng đỏ **ĐÃ THU HỒI** kèm lý do, phiếu quá hạn có dòng đỏ **ĐÃ QUÁ HẠN NHẬN MẪU**. Ghi nhật ký `SampleRegistrations.Printed` |
| GET | `/sample-registrations/pdf?…` | In mọi phiếu khớp bộ lọc (cùng tham số với danh sách, không phân trang), mỗi phiếu một trang, xếp theo mã đơn vị rồi giờ lập. Quá 200 phiếu → `422 samples.too_many`; không có phiếu nào → `422 samples.nothing_to_print` |
| GET | `/sample-registrations/export?…` | Excel (`.xlsx`) mọi phiếu khớp bộ lọc, xếp theo mã đơn vị rồi giờ lập: STT, số phiếu, mã và tên đơn vị gửi mẫu, ngày lập, đủ 12 mục (số căn cước, mã thẻ BHYT, số điện thoại đầy đủ), người lập, trạng thái (kèm lý do thu hồi), hạn nhận mẫu, giờ và người nhận mẫu; trang *Thông tin xuất* ghi bộ lọc, hạn nhận mẫu, số phiếu, người xuất. Quá 20.000 phiếu → `422 samples.too_many`. Ghi nhật ký `SampleRegistrations.Exported` (dạng `xlsx`, bộ lọc, số dòng; không ghi từ khóa) |
| GET | `/sample-registrations/export-pdf?…` | Danh sách PDF (quyết định 119; A4 ngang, `Cache-Control: no-store`) mọi phiếu khớp bộ lọc: mỗi đơn vị gửi mẫu một bảng (STT, số phiếu, họ tên, giới tính, ngày sinh, số căn cước/hộ chiếu, mã thẻ BHYT, điện thoại, địa chỉ thường trú, giờ lập, tình trạng), số phiếu theo trạng thái của từng đơn vị và dòng tổng cộng; đầu danh sách ghi bộ lọc, hạn nhận mẫu; chân trang ghi người xuất, giờ xuất, số trang. Không có chữ ký, mã QR. Quá 2.000 phiếu → `422 samples.too_many`; không có phiếu nào → `422 samples.nothing_to_export`. Tài khoản đơn vị chỉ xuất phiếu của đơn vị mình. Ghi nhật ký `SampleRegistrations.Exported` (dạng `pdf`) |
| GET | `/sample-settings` | Bệnh viện (`samples.read`, `samples.receive` hoặc `samples.manage`). Hạn nhận mẫu: `{ validHours, minValidHours, maxValidHours, defaultValidHours, updatedAtUtc, updatedBy }` (`updatedBy` là họ tên và tên đăng nhập người sửa lần cuối, `null` khi chưa sửa) |
| PUT | `/sample-settings` | `samples.manage`. `{ "validHours": 48 }`, số nguyên từ 1 đến 720, sai hoặc thiếu → `400` ở `validHours`. Có hiệu lực ngay. Ghi nhật ký `SampleRegistrations.SettingsUpdated` (`{ "validHours": [cũ, mới] }`) |
| GET | `/sample-units` | Danh mục đơn vị gửi mẫu, cả đơn vị ngưng dùng, xếp theo tên: `id`, `code`, `name`, `note`, `isActive`, `accountCount` (số tài khoản chưa xóa gắn với đơn vị), `updatedAtUtc`. Cần `samples.read`, `samples.manage`, `users.read` hoặc `users.manage` (để gắn tài khoản với đơn vị) |
| POST | `/sample-units` | `samples.manage`. `{ "code", "name", "note"?, "isActive" }`. `code` tối đa 20 ký tự (chữ không dấu, chữ số, `.`, `-`, `_`; tự viết hoa), trùng → `409 samples.unit_code_exists`; `name` tối đa 200 ký tự; `note` tối đa 500 ký tự |
| PUT | `/sample-units/{id}` | `samples.manage`. Sửa mã, tên, ghi chú, ngưng dùng hoặc dùng lại (`isActive`). Không có API xóa đơn vị: phiếu đã lập vẫn ghi đơn vị. Đơn vị ngưng dùng: tài khoản của đơn vị vẫn đăng nhập, xem, in, xuất phiếu cũ, nhưng không lập, sửa, hủy được |

Dữ liệu lập, sửa phiếu:

```json
{
  "fullName": "NGUYỄN VĂN AN (giả lập)",
  "gender": "Male",
  "dateOfBirth": "1985-03-12",
  "ethnicity": "Kinh",
  "religion": "Không",
  "educationLevel": "12/12",
  "citizenId": null,
  "healthInsuranceNumber": null,
  "occupation": "Công nhân",
  "permanentAddress": "Số 1 đường Mẫu, phường Mẫu (giả lập)",
  "currentAddress": null,
  "phoneNumber": "0900000000"
}
```

Bắt buộc: `fullName` (tối đa 200 ký tự), `gender` (`Male`, `Female`), `dateOfBirth` (từ năm 1900 đến hôm nay theo giờ Việt Nam), `ethnicity` (`Kinh` hoặc dân tộc khác ghi rõ, tối đa 50 ký tự), `religion` (`Phật giáo`, `Không`, `Thiên chúa giáo` hoặc tôn giáo khác ghi rõ, tối đa 50 ký tự), `permanentAddress` (tối đa 300 ký tự), `phoneNumber` (8 đến 15 chữ số, cho phép dấu `+` đầu số; khoảng trắng, dấu chấm, gạch ngang, ngoặc được bỏ). Không bắt buộc: `educationLevel` (50), `occupation` (100), `currentAddress` (300), `healthInsuranceNumber` (kiểm tra như hồ sơ người bệnh), `citizenId`: 12 chữ số là số căn cước, mã số định danh cá nhân (kiểm tra mã tỉnh, năm sinh, giới tính như hồ sơ người bệnh); có chữ là số hộ chiếu (6 đến 20 ký tự, chữ không dấu và chữ số, có ít nhất một chữ số). Số căn cước, mã thẻ BHYT, số điện thoại lưu dạng bản mã như hồ sơ người bệnh.

Lỗi: `403 samples.forbidden` (không có quyền; tài khoản bệnh viện lập, sửa phiếu; thu hồi phiếu khi không phải đơn vị lập hay `samples.manage`; nhận mẫu khi không có `samples.receive`; hủy nhận mẫu, đặt hạn nhận mẫu khi không có `samples.manage`), `403 samples.no_unit` (tài khoản đơn vị chưa gắn đơn vị), `422 samples.unit_inactive` (đơn vị đã ngưng dùng, không lập phiếu mới), `422 samples.rule` (dữ liệu phiếu sai, thiếu lý do; `detail` ghi rõ mục nào), `422 samples.cancelled` (phiếu đã thu hồi), `422 samples.expired` (phiếu quá hạn nhận mẫu), `422 samples.received` (phiếu đã nhận mẫu), `422 samples.not_received`, `422 samples.number_ambiguous`, `422 samples.unit_rule` (dữ liệu đơn vị sai), `404 samples.unit_not_found`, `400` ở `to` (ngày kết thúc trước ngày bắt đầu), `keyword`, `State`, `number`, `validHours`.

## 6x. Phiếu nhận định ban đầu ngoại trú (`/api/v1/outpatient-assessments`, quyết định 137)

Phiếu **Sàng lọc và nhận định ban đầu người bệnh ngoại trú** (QT-KNGT/BM10) do điều dưỡng lập sau khi người bệnh đã được tiếp nhận. Nội dung phiếu là một định nghĩa cùng định dạng với mẫu phiếu (mục 6b) nhưng **đóng kèm phần mềm, có số phiên bản**, quản trị không sửa; mỗi phiếu ghi phiên bản định nghĩa lúc lập. Trạng thái: `Draft` → `Completed`; mở lại (`reopen`) đưa về `Draft`. Số phiếu `NDNT-{năm}-{6 chữ số}`.

Quyền: `assessments.record` (lập, nhập, ký hoàn tất, mở lại, xóa nháp; mặc định vai trò Điều dưỡng), `assessments.read` (xem, in; mặc định Điều dưỡng, Bác sĩ, Trưởng khoa). Phạm vi theo khoa/phòng của tài khoản như phiếu đồng thuận (tài khoản có `scope.all_departments` thấy mọi khoa). Tài khoản đơn vị gửi mẫu không gọi được nhóm API này.

**Phiếu dành cho bác sĩ** (quyết định 165) dùng cùng các đường dẫn, `kind` = `Doctor` (bỏ trống khi lập là `Nurse`). Với phiếu bác sĩ, "record" trong bảng dưới là quyền `assessments.record_doctor` (mặc định vai trò Bác sĩ); quyền của loại này không sửa, ký, mở lại, xóa được phiếu loại kia (`403`).

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/context` | record hoặc read | `{ canRecord, canRecordDoctor, canRead, encountersRequired }` (`encountersRequired`: cấu hình gắn lượt tiếp nhận đang bật) |
| GET | `/` | record hoặc read | Danh sách phân trang trong phạm vi khoa/phòng: `keyword` (số phiếu, họ tên, mã người bệnh, số lượt tiếp nhận), `status`, `kind` (`Nurse`, `Doctor`), `departmentId`, `from`, `to` (ngày lập, giờ Việt Nam), `page`, `pageSize` |
| GET | `/encounters?patientId=&date=&kind=` | record | Lượt tiếp nhận của người bệnh trong ngày (`date` bỏ trống = hôm nay theo giờ Việt Nam), đọc từ HIS qua API thông tin người bệnh. Trả `{ status, date, items, suggestedByName, message, priorSteps }`; `status`: `found`, `disabled` (cấu hình tắt), `unavailable` (không đọc được HIS), `noPatientKey` (hồ sơ chưa có mã người bệnh, số CCCD để tra). Mỗi lượt kèm `assessmentId`, `assessmentNumber`, `assessmentStatus` nếu lượt đã có phiếu cùng loại `kind` (`assessmentId` là `null` khi phiếu ngoài phạm vi của tài khoản) và `priorSteps` (xem dưới) |
| GET | `/{id}` | record hoặc read | Chi tiết: `definition`, `data`, `scores`, `patient`, lượt tiếp nhận (`encounterNo`, `encounterReceivedAt`, `encounterPlace`, `encounterReceivedBy`) hoặc `noEncounterReason`, `inherited`, người lập, người ký hoàn tất, lần mở lại, `hasSpecimen`, `actions` (`canEdit`, `canComplete`, `canReopen`, `canDelete`). Ghi audit |
| GET | `/{id}/pdf` | record hoặc read | PDF song ngữ theo mẫu giấy; phiếu nháp là bản xem trước (có ghi chú, chưa có chữ ký). Ghi audit |
| POST | `/` | record | `{ patientId, departmentId?, encounterNo?, encounterDate?, noEncounterReason?, lateReason?, kind? }` → phiếu nháp |
| PUT | `/{id}` | record | `{ data }`: lưu nháp (chuẩn hóa, tính lại giá trị tự tính; chưa kiểm tra bắt buộc) |
| POST | `/{id}/complete` | record | `{ data, useSpecimen, image? }`: kiểm tra đầy đủ rồi ký hoàn tất |
| POST | `/{id}/reopen` | record | `{ reason }` (5–500 ký tự): phiếu `Completed` về `Draft`, bỏ chữ ký |
| DELETE | `/{id}` | record | Xóa phiếu nháp **chưa từng hoàn tất** (lập nhầm). `204` |

**Bước trước còn thiếu** (quyết định 179): `priorSteps` = `[{ issue, id, number }]`, có ở mỗi lượt của `/encounters`, ở cấp ngoài khi lập không gắn lượt (`disabled`, `unavailable`) và ở chi tiết phiếu còn nháp. Chỉ để nhắc, không chặn lập hay ký. `issue`: `RegistrationMissing`, `RegistrationUnsigned` (người bệnh chưa ký), `RegistrationUnconfirmed` (chưa ký hoàn tất nên chưa gắn lượt), `RegistrationNotAttached`, và với phiếu bác sĩ `NurseMissing`, `NurseUnsigned`. `id` là `null` khi tài khoản không mở được phiếu đó.

**Lập phiếu (`POST /`):**

- `departmentId` bỏ trống thì lấy khoa chính của tài khoản; chỉ lập cho khoa/phòng của mình (`400` theo trường `departmentId`).
- Cấu hình gắn lượt tiếp nhận **bật**: phải gửi `encounterNo` (kèm `encounterDate` nếu không phải hôm nay). Máy chủ **tự tra lại HIS**, lượt phải thuộc đúng người bệnh trong ngày đó; không tin thông tin lượt từ trình duyệt. Chỉ khi chính lần tra của máy chủ không đọc được HIS thì nhận `noEncounterReason` (5–500 ký tự) thay cho lượt; HIS đọc được thì lý do bị từ chối.
- **Lập trễ, lập bù** (quyết định 183): lượt trong `/encounters` có `late` (phải gửi `lateReason`, 5–500 ký tự, thiếu → `400` ở trường `lateReason`) và `tooOld` (quá số ngày được lập bù, lập → `400` ở trường `encounterNo`). Chi tiết phiếu trả `lateReason`.
- Cấu hình **tắt**: phiếu không gắn lượt, không cần lý do.
- Mỗi lượt tiếp nhận của một người bệnh chỉ một phiếu: lượt đã có phiếu → `409 assessments.encounter_taken` (kèm `assessmentId` nếu phiếu trong phạm vi của tài khoản). Ràng buộc duy nhất trong CSDL chặn hai người lập cùng lúc.
- **Nhóm sàng lọc dinh dưỡng** (quyết định 141): máy chủ tự xếp `nutritionGroup` lúc lập, lưu nháp và ký, **bỏ qua giá trị gửi lên**. Số tháng từ tháng sinh đến tháng lập phiếu (không xét ngày) nhỏ hơn `pediatricMonths` đang đặt → `pediatric`, ngược lại `adult`. Phiếu nháp trả thêm `ageGroup` = `{ ageMonths, pediatricMonths }`; phiếu đã hoàn tất giữ nhóm và số tháng lúc ký (`ageGroup` = `null`). Số tuổi trong `definition` và trên PDF ("< 16 tuổi") = phần nguyên của (`pediatricMonths` − 1) / 12, cộng 1.
- **Kế thừa** từ phiếu `Completed` gần nhất của người bệnh (mọi khoa): `allergies`, 6 mục trở ngại chăm sóc, `livingStatus`, `height` (kèm ô "ghi rõ" tương ứng); `weight` của phiếu cũ thành `weight3MonthsAgo` khi phiếu cũ hoàn tất cách nay 60–120 ngày. `inherited` = `{ id, number, completedAtUtc, keys }` ghi phiếu nguồn và các trường đã điền; các mục sàng lọc té ngã, truyền nhiễm, lý do đến khám, tâm thần, đau, cân nặng, sàng lọc dinh dưỡng, giáo dục sức khỏe không kế thừa.
- **Hạn kế thừa** (quyết định 147): phiếu cũ hoàn tất quá `inheritanceDays` ngày (hoặc đặt 0) thì chỉ kế thừa `allergies` = `yes` và ô ghi rõ. Bệnh nhi không kế thừa `height`.
- **Chọn sẵn "Không"** (quyết định 146): phiếu mới đặt `no` (`allergies`: `none`) cho mọi câu Có/Không không có dữ liệu kế thừa, trừ `mentalStatusAppropriate`.

**Phiếu bác sĩ** (quyết định 165):

- Số phiếu `NDBS-{năm}-{6 chữ số}`, chung dãy số thứ tự với `NDNT`. Mỗi lượt tiếp nhận một phiếu bác sĩ, độc lập với phiếu điều dưỡng. Không kế thừa phiếu lần trước.
- Phiếu mới đặt `notNeeded` cho `dietCounseling`, `eduFall`, `eduWound`, `eduPain`, `eduNewPatient`, `eduOther`.
- Phiếu điều dưỡng cùng lượt (phiếu không gắn lượt: phiếu điều dưỡng ký cùng ngày) **đã ký** thì điền sẵn `adultNutritionLevel` (`none`, `moderate`, `high`, `veryHigh`) hoặc `pediatricNutritionLevel` (`low`, `risk`).
- Phiếu nháp trả `nurseForm` = `{ id, number, status, completedByName, completedAtUtc, score, bmi, suggestedLevel }`, tính lại mỗi lần đọc; `null` khi chưa có phiếu điều dưỡng; `id` là `null` khi phiếu ngoài phạm vi; `suggestedLevel` là `null` khi điều dưỡng chưa ký hoặc phiếu xếp nhóm tuổi khác. Máy chủ không tự đổi mức bác sĩ đã chọn.
- Xuất PDF: `templateCode` và thư mục là `QT-KNGT-BM10-BS`.

**Ký hoàn tất (`POST /{id}/complete`):** thiếu mục bắt buộc → `400 assessments.incomplete` kèm `errors` theo từng trường. `useSpecimen: true` dùng chữ ký mẫu đã lưu của tài khoản; không có chữ ký mẫu hoặc `useSpecimen: false` thì bắt buộc `image` (PNG data URL chữ ký vẽ tay, kiểm tra như chữ ký nhân viên của phiếu đồng thuận). Phiếu lưu ảnh chữ ký, họ tên, chức danh của tài khoản và thời điểm ký; chụp lại thông tin hành chính của người bệnh tại thời điểm ký. Phiếu chỉ có chữ ký của điều dưỡng (phiếu bác sĩ: của bác sĩ), không có ô ký của người bệnh.

Lỗi khác: `403 assessments.forbidden` (thiếu quyền), `404 assessments.not_found` (không có hoặc ngoài phạm vi khoa/phòng), `409 assessments.invalid_status` (sửa, ký phiếu đã hoàn tất; mở lại phiếu nháp; xóa phiếu đã hoàn tất hoặc đã từng hoàn tất).

Audit: `OutpatientAssessments.Viewed`, `.Created`, `.Completed`, `.Reopened` (kèm lý do), `.Deleted`, `.Printed`, `.PdfExported` (xuất ra thư mục, quyết định 142). Nội dung phiếu, lý do và ảnh chữ ký được mã hóa khi lưu như dữ liệu phiếu đồng thuận.

## 6y. Thông báo toàn hệ thống (`/api/v1/announcements`, quyết định 144)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/active` | Đăng nhập | Thông báo đang hiện mà người gọi chưa đọc, mới đăng trước, tối đa 10: `[{ id, kind, title, icon, theme, blocks, publishedAtUtc }]` |
| POST | `/{id}/read` | Đăng nhập | Ghi nhận đã đọc; gọi lại không lỗi. Bản nháp → `404` |
| GET | `/images/{id}` | Đăng nhập | Hình (PNG/JPG). Không có quyền quản lý thì chỉ hình của thông báo đang hiện, còn lại `404` |
| GET | `` | `announcements.manage` | Mọi thông báo (tối đa 200), kèm `status` (`Draft`, `Scheduled`, `Showing`, `Expired`, `Stopped`), `startsAtUtc`, `endsAtUtc`, `releaseThrough`, `readCount` |
| POST | `/images` | `announcements.manage` | `{ image }` (Base64, PNG/JPG, ≤ 1 MB) → `{ id }` |
| POST | `` | `announcements.manage` | Tạo bản nháp: `{ kind, title, icon?, theme, blocks, startsAtUtc, endsAtUtc, releaseThrough? }` |
| PUT | `/{id}` | `announcements.manage` | Sửa (như tạo, không đổi `kind`); `showAgain: true` xóa ghi nhận đã đọc |
| POST | `/{id}/publish` | `announcements.manage` | Đăng, đăng lại. Hết thời gian → `422 announcements.ended`; đang đăng → `422 announcements.published` |
| POST | `/{id}/stop` | `announcements.manage` | Dừng (`422 announcements.not_published`) |
| DELETE | `/{id}` | `announcements.manage` | Xóa bản nháp; đã đăng → `422 announcements.published` |

`kind`: `Update` hoặc `General`. `theme`: `blue`, `green`, `orange`, `red`, `purple`, `pink`. Mỗi phần tử `blocks` (tối đa 200): `{ type: "Paragraph" | "Heading" | "Bullet", align: "Left" | "Center", runs: [{ text, bold, italic, underline, color, size }] }` hoặc `{ type: "Image", align, imageId, width: "Small" | "Medium" | "Full" }`. `color`: `Red`, `Orange`, `Green`, `Blue`, `Purple`, `Pink`, `Gray`; `size`: `Small`, `Large`, `Huge`. Tổng chữ ≤ 10.000 ký tự, tối đa 10 hình. Tài khoản đơn vị gửi mẫu bị từ chối (`403 samples.unit_scope`).

## 6z. Trao đổi nội bộ (`/api/v1/chat`, quyết định 145)

Mọi tài khoản nhân viên đã đăng nhập; tài khoản đơn vị gửi mẫu, kiosk, màn hình bị từ chối. Trao đổi nội bộ đang tắt thì chỉ `GET /status` trả lời, còn lại bị từ chối với mã `chat.disabled`. Không phải thành viên cuộc trò chuyện → `404 chat.not_found`.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `/status` | `{ enabled, unread, priority, allowReveal, escalateMinutes }`: số tin chưa đọc, số tin ưu tiên chưa đọc, có cho mở phần che của hình không |
| GET | `/people?search=` | Tìm nhân viên theo tên, khoa/phòng: `[{ id, fullName, title, departmentName, teamsEmail, canChat, busyUntilUtc }]` |
| GET | `/on-duty` | Ai đang trực theo lịch trực đã duyệt: `[{ title, isHospital, people: [{ person, untilUtc }] }]` |
| GET | `/emergency-teams` | Nhóm cấp cứu gọi được: `[{ id, name, memberCount }]` |
| POST | `/emergency-teams/{id}/call` | `{ clientId, place }` → `{ id }` cuộc trò chuyện của lần gọi. Trùng `clientId` của chính mình thì trả lại lần gọi đó; của người khác → `409 chat.emergency_sent` |
| GET, POST | `/emergency-teams/manage`, `/emergency-teams` | `settings.manage`: nhóm kèm người trong nhóm; lập nhóm `{ name, memberIds }` (tối đa 10 nhóm) |
| PUT, DELETE | `/emergency-teams/{id}` | `settings.manage`: sửa, xóa nhóm |
| GET | `/conversations` | Cuộc trò chuyện của tôi và nhóm khoa/phòng |
| POST | `/direct/{userId}` | Mở (tạo nếu chưa có) cuộc nhắn riêng → `{ id }` |
| POST | `/groups` | `{ name, memberIds }`, tối đa 200 người → `{ id }` |
| PUT | `/groups/{id}` | `{ name }`, người quản lý nhóm |
| POST, DELETE | `/groups/{id}/members`, `/groups/{id}/members/{userId}` | Thêm `{ memberIds }`; bớt người, hoặc tự rời nhóm |
| GET | `/conversations/{id}/members` | Thành viên |
| GET | `/conversations/{id}/messages?take=&version=` | Tin mới nhất. `version` trùng phiên bản hiện tại → `messages: null`. Tin có `revealUntilUtc` khi còn mở được phần che. `readers[]` có `lastReadSequence`, `fromSequence` để đếm người đã đọc. Tin trả lời có `replyTo: { sequence, senderName, text }`; `sequence`, `senderName` là `null` khi tin gốc không còn hoặc gửi trước lúc người gọi vào nhóm. `escalations[]` (chỉ tin của người gọi): `{ messageId, step, people: [{ fullName, step, read }] }`, tin ưu tiên đã tự chuyển cho ai; `escalated` ở tin là bản tự chuyển. Tin tự gửi cho kết quả nguy cấp có `critical: { resultId, state (Waiting\|Received\|Returned\|Cancelled), by, atUtc }`. Tin tự nhắc bác sĩ lập phiếu nhận định (quyết định 181) có `examination: { patientId, done }`; tin tự nhắn người duyệt thời gian ký (quyết định 182) có `signingTime` là trạng thái đề xuất. Hai trạng thái này lấy lúc xem; cuộc trò chuyện có tin loại này trong 24 giờ thì luôn trả `messages` dù `version` trùng Tin tự động về phiếu nhận định có `examination: { patientId, done, task, assessmentId }`; `task`: `DoctorMissing`, `NurseMissing`, `NurseUnsigned` (quyết định 184) |
| POST | `/conversations/{id}/messages` | `{ clientId, text?, image?, original?, priority, replyToId? }` → `204`. `replyToId` là tin cùng cuộc trò chuyện, chưa thu hồi, người gọi xem được; không thì `404 chat.message_not_found`. `original` là hình chưa che, chỉ nhận khi đã bật `allowReveal` (`422 chat.reveal_disabled`). Chữ ≤ 4.000 ký tự; hình PNG/JPG Base64 ≤ 1 MB nhận dạng từ nội dung. Trùng `clientId` thì không tạo tin thứ hai |
| POST | `/conversations/{id}/search` | `{ text }` (2–100 ký tự), không phân biệt dấu, hoa thường → `{ items: [{ id, sequence, senderName, sentAtUtc, text, matchAt, openTake }], hasMore, complete }`, mới nhất trước, tối đa 50 tin. `openTake`: tải mấy tin mới nhất thì tới tin này (`null`: quá xa). `complete: false`: chỉ mới tìm trong 20.000 tin mới nhất |
| POST | `/conversations/{id}/messages/{messageId}/forward` | `{ clientId, targetId }`: người gọi phải thuộc cả hai cuộc |
| POST | `/conversations/{id}/messages/{messageId}/recall` | Thu hồi tin của mình: xóa nội dung và hình. Tin phần mềm tự gửi (kết quả nguy cấp, nhắc bác sĩ, đề xuất thời gian ký) → `422 chat.critical_message` |
| POST | `/conversations/{id}/messages/{messageId}/reveal` | `{ password }` (mật khẩu của người gọi) → `{ image }` (data URL hình gốc). Sai → `400`; sai 5 lần → `422 chat.reveal_locked` trong 15 phút; hết hạn, đã thu hồi → `404` |
| GET | `/conversations/{id}/messages/{messageId}/reveals` | Người gửi xem ai đã mở: `[{ fullName, count, lastAtUtc }]` |
| POST | `/conversations/{id}/read` | `{ sequence }` |
| GET | `/images/{id}` | Hình của tin, chỉ thành viên xem được tin đó |
| GET | `/preferences` | `{ busyUntilUtc, quickReplies }` của tôi |
| PUT | `/preferences/busy`, `/preferences/quick-replies` | `{ hours }` (1–24, `null` để tắt); `{ replies }` (tối đa 5 câu, `null` để dùng câu có sẵn) |

Gửi, chuyển tiếp và tìm: tổng cộng tối đa 60 lần mỗi phút mỗi người (`429`). Cấu hình: `GET`, `PUT /api/v1/settings/chat` (`settings.manage`) `{ enabled, retentionDays, teamsDomain, allowReveal, dayShiftStart, nightShiftStart, escalateMinutes, criticalEnabled, criticalMinutes, officeStart, officeEnd, leaderRoster }`, `retentionDays` 7–365, `escalateMinutes` 0–30 (0 là không chuyển), `criticalMinutes` 1–30, `leaderRoster` tối đa 100 ký tự, giờ dạng `HH:mm`; năm mục cuối không gửi thì giữ như đang đặt. Audit: `Chat.GroupCreated`, `.GroupRenamed`, `.MembersAdded`, `.MemberRemoved`, `.MemberLeft`, `.MessageRecalled`, `.ImageRevealed`, `.ImageRevealFailed`, `.MessageEscalated`, `.EmergencyCalled`, `.EmergencyTeamSaved`, `.EmergencyTeamDeleted`; không có nội dung tin.

## 6z1. Tài khoản HIS (`/api/v1/his-accounts`, quyết định 149)

Quyền `his_accounts.read`. Chỉ đọc, qua API thông tin người bệnh; phần mềm không lưu gì từ HIS.

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `` | `[{ accountName, fullName, employeeCode, department, isActive }]` theo tên đăng nhập |
| POST | `/permissions` | `{ accountName }` → `[{ columns, rows, truncated }]`. Ghi audit `HisAccounts.PermissionsViewed`; thiếu tên → `400` |

Lỗi `422`: `his_accounts.disabled` (không đọc HIS qua API), `his_accounts.not_configured`, `his_accounts.unavailable`.

## 6z2. Đề xuất thời gian ký (`/api/v1/signing-times`, quyết định 176)

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| GET | `?pending=true` | Người duyệt: đề xuất đang chờ, hoặc 200 đề xuất gần nhất không còn chờ (`pending=false`). Trưởng khoa chỉ thấy khoa mình |
| GET | `/subject/{ConsentForm\|Assessment}/{id}` | `{ canPropose, earliestAtUtc, backdateMinutes, limit, orderIssue, orderBlocks, current, items }` của một phiếu; ai xem được phiếu thì xem được |
| POST | `` | `{ subject, subjectId, proposedAt, reason }`: người đang đến lượt ký đề xuất |
| POST | `/{id}/decide` | `{ approve, reason }`: duyệt (`reason` là ý kiến, không bắt buộc, tối đa 500 ký tự) hoặc không duyệt (bắt buộc lý do) bước đang chờ |
| POST | `/{id}/withdraw` | Người đề xuất rút |

Quyền đề xuất: `signingtime.propose` (thiếu quyền: `canPropose` = false, POST trả `403 signing_times.propose_forbidden`). Quyền duyệt: `signingtime.approve_department` (Trưởng khoa, bước 1), `signingtime.approve_planning` (Phòng KHTH, bước 2). Trạng thái: `PendingDepartment` → `PendingPlanning` → `Approved` → `Used`; hoặc `Rejected`, `Closed`. Lỗi: `400` giờ ngoài khoảng cho phép hoặc thiếu lý do; `403` `signing_times.forbidden`, `own_request`, `same_approver`; `409` `already_open`, `not_pending`, `subject_changed`, `not_your_turn`. Khi ký phiếu: `409 signing_times.pending` (đang chờ duyệt), `signing_times.outdated` (giờ đã duyệt không còn hợp lệ), `signing_times.overdue` (quá hạn ký, chưa có đề xuất được duyệt; quyết định 178). Chữ ký có thêm `approvedAtUtc`, phiếu nhận định có thêm `approvedSigningAtUtc`; `signedAtUtc`, `completedAtUtc` luôn là giờ thực tế. Audit: `SigningTimes.Requested`, `Approved`, `Rejected`, `Closed`.

**Hạn ký** (quyết định 178): `limit` = `{ minutes, startAtUtc, fromEncounter, deadlineAtUtc, overdue, blocked }`, `null` khi không giới hạn. Tính từ giờ tiếp nhận của lượt (`fromEncounter` = true), phiếu chưa gắn lượt thì từ lúc lập. Phiếu người bệnh ký chỉ biết lượt khi ký hoàn tất, nên máy chủ kiểm tra lại theo lượt vừa chọn. Không áp dụng cho chữ ký người bệnh. `backdateMinutes` > 0: giờ đề xuất lùi quá số phút này bị từ chối (`400`).

**Thứ tự thời gian** (quyết định 185, 186): `orderIssue` là câu mô tả chỗ sai thứ tự nếu ký phiếu nhận định lúc này, `null` khi đúng hoặc không áp dụng. `orderBlocks` = true khi quản trị đặt `Block`. Ký khi sai thứ tự mà chưa được duyệt: `Block` → `409 signing_times.out_of_order`; `Warn` → `409 signing_times.out_of_order_warning`, người ký xác nhận chịu trách nhiệm thì gửi lại kèm `"acceptOutOfOrder": true` (ở `POST /consent-forms/{id}/complete`, `/consent-forms/bundles/{bundleId}/confirm`, `/outpatient-assessments/{id}/complete`) và được ký với giờ thực tế, ghi audit `SigningTimes.OrderAccepted`. `acceptOutOfOrder` không bỏ qua được `Block`. Ký cả bộ: báo trước khi ký phiếu nào. Phiếu đăng ký khám bệnh kiểm tra khi `POST /consent-forms/{id}/complete` theo lượt vừa chọn: giờ người bệnh ký không được sau giờ tiếp nhận.

## 7. Nhật ký audit (`/api/v1/audit-logs`)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/audit-logs?userId=&action=&entityType=&entityId=&fromUtc=&toUtc=&page=1&pageSize=50` | `audit.read` | Tra cứu, mới nhất trước |

**Không có API sửa hoặc xóa nhật ký.** Bảng `AuditLogs` còn được bảo vệ bằng trigger trong SQL Server (mọi lệnh UPDATE/DELETE đều bị từ chối).

Hành động (`action`) được ghi:

| Hành động | Nguồn |
|---|---|
| `Create`, `Update`, `Delete` | Tự động cho mọi thay đổi trên khoa, người dùng, vai trò, gán vai trò, gán quyền, người bệnh, người đại diện, mẫu phiếu, phiên bản mẫu, phiếu đồng thuận, chữ ký, cấu hình hệ thống. `details` chứa giá trị (tạo/xóa) hoặc `{ "Trường": { "old": …, "new": … } }` (sửa); dữ liệu nhạy cảm (mật khẩu đã băm, số CCCD, số điện thoại, mã BHYT, nội dung phiếu, ảnh chữ ký và ảnh dấu vân tay) luôn hiển thị `***` |
| `Auth.LoginSucceeded`, `Auth.LoginFailed`, `Auth.LockedOut` | Đăng nhập (`details.reason`: `unknown_user`, `invalid_password`, `locked_out`, `inactive`, `maintenance` (đúng mật khẩu nhưng đang bảo trì, quyết định 53)) |
| `Auth.Logout`, `Auth.PasswordChanged`, `Auth.RefreshTokenReuseDetected` | Phiên đăng nhập |
| `Patients.Viewed`, `Patients.LookedUp` | Xem hồ sơ người bệnh; tra cứu theo CCCD (không ghi số CCCD) |
| `Patients.Deactivated`, `Patients.Reactivated`, `Patients.Deleted` | Quyết định 164: ngưng sử dụng, mở lại, xóa hồ sơ (`details.reason` là lý do ngưng, xóa) |
| `Patients.CodeFilledFromHis` | Quyết định 127: hồ sơ chưa có mã y tế nhận mã người bệnh trên HIS của lượt tiếp nhận đã gắn vào phiếu (`entityId` = hồ sơ; `details`: `patientCode`, `encounter` (số tiếp nhận), `trigger`: `complete` lúc ký hoàn tất, `pdfExport` ở trang Xuất PDF); kèm bản ghi `Update` của hồ sơ như mọi lần sửa |
| `ConsentForms.Viewed`, `ConsentForms.PdfViewed` | Xem chi tiết phiếu; tải/xem PDF phiếu |
| `ConsentForms.CopyOpened` | Quyết định 197: mở khung chép thông tin của phiếu trên danh sách phiếu (không có `details`: không ghi ô nào được chép) |
| `ConsentForms.SigningStarted`, `ConsentForms.PatientSigned`, `ConsentForms.Completed`, `ConsentForms.Revoked` | Mở phiên ký; người bệnh ký (kèm quyết định, người ký; thiết bị lưu ở chữ ký; điểm chỉ, tại kiosk hay ở chế độ ký, ghi thêm `fingerprint: { finger, consentVersion }`, không bao giờ ghi ảnh, quyết định 130, 132); phía bệnh viện xác nhận (kèm SHA-256 của PDF); thu hồi |
| `Exports.ConsentForms` | Xuất dữ liệu phiếu (`details`: định dạng, số dòng, cột, kèm nội dung, dữ liệu nhạy cảm, bộ lọc, SHA-256 của file; `entityId` = mã lần xuất) |
| `ConsentForms.PdfExported` | Tải PDF đã ký của phiếu để xuất ra thư mục (quyết định 113; `details.fileName`: tên file theo quy tắc) |
| `OutpatientAssessments.PdfExported` | Tải PDF phiếu nhận định ngoại trú để xuất ra thư mục (quyết định 142; `details.number`, `details.fileName`) |
| `SampleRegistrations.Viewed`, `SampleRegistrations.Printed`, `SampleRegistrations.Exported` | Phân hệ gửi mẫu (quyết định 118, 119): xem chi tiết, tra theo số phiếu đăng ký; in PDF (`details.numbers` khi in một phiếu; bộ lọc và số phiếu khi in nhiều phiếu); xuất Excel, danh sách PDF (`details.format`, bộ lọc, số dòng; từ khóa ghi `***`). Lập, sửa, thu hồi phiếu và thêm, sửa đơn vị gửi mẫu được ghi tự động (`Create`, `Update`; số căn cước, mã thẻ BHYT, số điện thoại hiển thị `***`) |
| `SampleRegistrations.Received`, `SampleRegistrations.ReceiptUndone`, `SampleRegistrations.SettingsUpdated` | Quyết định 119: nhận mẫu theo phiếu (`details.number`); hủy nhận mẫu ghi nhầm (số phiếu, lý do, người và giờ đã nhận); sửa hạn nhận mẫu (`{ "validHours": [cũ, mới] }`) |
| `Maintenance.Enabled`, `Maintenance.Updated`, `Maintenance.Disabled` | Bật, sửa (lý do, giờ dự kiến xong), tắt chế độ bảo trì (quyết định 53). `details`: `reason`, `expectedEndAtUtc` (bật, sửa); `reason`, `startedAtUtc`, `startedBy` (tắt). Các dòng `SystemSetting` (`Maintenance.*`) cũng được ghi tự động như mọi cấu hình |
| `Maintenance.TrialDataPurged` | Xóa dữ liệu chạy thử bằng script `xoa-du-lieu-chay-thu.ps1` trên máy chủ (quyết định 52, không có API). `userName` = tài khoản Windows chạy script, `userId` trống; `details`: `keepPatients`, `restartFormNumbers`, `deleted` (số dòng đã xóa từng bảng). Các dòng nhật ký cũ giữ nguyên |

Mỗi bản ghi có thời điểm (UTC), người thực hiện, địa chỉ IP, mã truy vết (`correlationId`).

---

## 8. Hệ thống

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/health` | Không cần đăng nhập | Tiến trình còn chạy |
| GET | `/health/ready` | Không cần đăng nhập | Kết nối được SQL Server (`503` nếu không) |
| GET | `/openapi/v1.json` | Không cần đăng nhập | Chỉ có ở môi trường Development |
| GET | `/api/v1/environment` | Không cần đăng nhập | Nhãn môi trường (quyết định 50): `{ label }`, lấy từ cấu hình `App:EnvironmentLabel` (bỏ ký tự điều khiển, khoảng trắng hai đầu, tối đa 30 ký tự). Môi trường kiểm thử (UAT) đặt `"UAT"` để giao diện hiện dải báo trên mọi trang; môi trường chạy thật không đặt nên `label: null` |
| GET | `/api/v1/version` | `system.maintenance` | Phiên bản API đang chạy (quyết định 67): `{ package, commit, builtAtUtc }` (số gói = số lần chạy quy trình *Gói triển khai IIS*, mã commit đầy đủ 40 ký tự, thời điểm đóng gói). Đọc file `version.json` cạnh `Consent.Api.dll` **một lần lúc khởi động**: file chép đè khi API đang chạy chỉ có hiệu lực sau khi khởi động lại. Không có file (bản phát triển, cài từ gói chưa ghi phiên bản), file quá 4 KB hoặc không phải JSON thì cả ba là `null`; giá trị sai định dạng thì giá trị đó `null` (số gói phải là số nguyên dương, mã commit đúng 40 ký tự `0-9a-f`, thời điểm dạng `2026-11-28T07:05:09Z`) |

## 8a. Chế độ bảo trì (`/api/v1/maintenance`, quyết định 53)

| Phương thức | Đường dẫn | Quyền | Mô tả |
|---|---|---|---|
| GET | `/api/v1/maintenance` | Không cần đăng nhập, vẫn trả lời khi đang bảo trì | `{ enabled, reason, expectedEndAtUtc }`: giao diện hiện màn hình "Hệ thống đang bảo trì" kèm lý do, giờ dự kiến xong. Không có ai bật, lúc nào bật |
| GET | `/api/v1/maintenance/settings` | `system.maintenance` | `{ enabled, reason, expectedEndAtUtc, startedAtUtc, startedBy }` (`startedBy`: "Họ tên (tên đăng nhập)" của người bật), đọc thẳng từ CSDL |
| PUT | `/api/v1/maintenance/settings` | `system.maintenance` | `{ enabled, reason?, expectedEndAtUtc? }`, có hiệu lực ngay. Bật: `reason` bắt buộc (ký tự xuống dòng, khoảng trắng liền nhau gộp thành một khoảng trắng; 1–200 ký tự → lỗi `400 reason`); `expectedEndAtUtc` để trống được, có thì phải sau thời điểm hiện tại và trong vòng 30 ngày (`400 expectedEndAtUtc`), chỉ để hiển thị (hết giờ không tự tắt). Đang bật thì gửi lại để sửa lý do, giờ dự kiến (giữ thời điểm và người bật). `{ "enabled": false }`: tắt (đang tắt thì không làm gì). Trả như `GET settings` |

**Khi đang bảo trì**, mọi yêu cầu của người không có quyền `system.maintenance` (kể cả tài khoản kiosk, token phiên ký trên máy tính bảng, người bệnh ký qua mã QR không đăng nhập) nhận:

```json
{
  "title": "Hệ thống đang bảo trì. Vui lòng quay lại sau.",
  "status": 503,
  "code": "system.maintenance",
  "reason": "Nâng cấp phần mềm",
  "expectedEndAtUtc": "2026-11-21T04:30:00+00:00",
  "traceId": "…"
}
```

kèm header `Retry-After: 30`. Vẫn trả lời như thường: `/health`, `/health/ready` (script cài đặt, công cụ giám sát), `GET /api/v1/environment`, `GET /api/v1/maintenance`, `POST /api/v1/auth/login`, `refresh`, `logout` (đăng nhập, làm mới phiên tự từ chối tài khoản không có quyền, mục 2). Token đăng nhập hết hạn hoặc sai thì vẫn trả `401` (để giao diện làm mới phiên); token còn hạn nhưng không có quyền thì `503`. Quyền `system.maintenance` lấy từ access token: tài khoản còn phải đổi mật khẩu chưa có quyền nào nên không vào được khi đang bảo trì.

Trạng thái lưu ở cấu hình hệ thống (các dòng `SystemSettings` có khóa `Maintenance.Reason`, `Maintenance.ExpectedEndAtUtc`, `Maintenance.StartedAtUtc`, `Maintenance.StartedBy`; có dòng `Maintenance.Reason` là đang bảo trì) và được giữ trong bộ nhớ của API 5 giây: bật/tắt qua API có hiệu lực ngay, sửa thẳng trong CSDL (tắt khẩn cấp bằng SQL, `docs/trien-khai.md` mục 5.12) có hiệu lực sau tối đa 5 giây.
