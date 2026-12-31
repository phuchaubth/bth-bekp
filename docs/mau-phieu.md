# Mẫu phiếu của bệnh viện (khởi tạo sẵn)

> **Hai mẫu khởi tạo sẵn:** **`QT-KNGT-BM03` – Phiếu đăng ký khám bệnh ngoại trú** (quyết định 104, 11/12/2026; bản giấy
> QT-KNGT/BM03 lần ban hành 08, bản tiếng Việt kèm bản tiếng Anh, mục 0) và **`40-BV2` – Giấy cung cấp thông tin và cam kết
> chung về nhập viện nội trú** của Khoa Cấp cứu (quyết định 202, 31/12/2026, mục 0b). Bốn mẫu mô tả ở các mục 1, 2 (`QT-KNGT-BM02`, `TTNB-NGOAITRU`, `QT-KNGT-BM10`, `TUVAN-CONGTT`) không còn được khởi tạo; định nghĩa của chúng
> chuyển sang `backend/tests/SampleTemplates` làm mẫu minh họa cho kiểm thử. Trên máy chủ đang chạy, các mẫu này vẫn còn
> (giữ phiếu đã ký) cho đến khi quản trị tắt **Đang sử dụng** (mẫu hiện nhãn *Ngừng sử dụng*).

## 0. QT-KNGT-BM03 – Phiếu đăng ký khám bệnh ngoại trú (từ 11/12/2026)

- **Nguồn:** bản Word tiếng Việt và tiếng Anh bệnh viện gửi ngày 11/12/2026 (không đưa vào mã nguồn, kể cả logo). Định nghĩa
  ở `backend/src/Consent.Application/ConsentTemplates/Defaults/QT-KNGT-BM03.json`; bản tiếng Anh nằm trong thuộc tính
  `english` của cùng định nghĩa.
- **Phía bệnh viện xác nhận:** Tiếp đón ("Nhân viên tiếp nhận", đã đối chiếu thông tin trên giấy tờ tùy thân). Người bệnh
  chỉ ký xác nhận ("Người khai"), không chọn Đồng ý/Từ chối.
- **Chọn ngôn ngữ:** khi lập phiếu (máy tính, kiosk, xem phiếu khi ký) chọn *Tiếng Việt* hoặc *English*; chỉ đổi chữ hiển
  thị, câu trả lời giữ nguyên. **PDF luôn có cả hai bản**: bản tiếng Việt (trang đầu) rồi bản tiếng Anh (sang trang mới), cùng
  dữ liệu và chữ ký.
- **Bản giấy mới (quyết định 170, 29/12/2026):** bảng và phần II dưới đây đã theo bản này. Bản tiếng Anh theo
  bản tiếng Anh bệnh viện gửi cùng ngày.
- **Bản giấy trình Giám đốc bệnh viện (quyết định 203, 31/12/2026):** thêm hai ghi chú chi phí cho hai hình thức khám có thẻ BHYT
  (xem phần II) và in theo đúng cách trình bày của tờ giấy này (`paperFormStyle`): logo bên trái, mã số, lần ban hành, ngày hiệu lực
  bên phải, tên phiếu ở dòng riêng bên dưới; các ô lựa chọn thẳng cột, chỗ trống kẻ chấm tới lề phải, dòng phụ in nghiêng. Mỗi bản
  luôn 2 trang (cả hai bản là 4 trang): trang 1 gồm phần I, mục 1 của phần II và các ghi chú; trang 2 từ mục "2. Cổng thông tin chính
  thức của bệnh viện" tới chữ ký. Khai dài thì dòng in khít lại để vẫn đúng 2 trang.
- **Phần I. Đăng ký thông tin** (17 dòng đánh số như bản giấy):

| Dòng | Lấy từ | Bắt buộc (*) |
|---|---|---|
| 1. Họ và tên, 2. Giới tính, 3. Ngày sinh | Hồ sơ người bệnh (quét QR căn cước) | Có |
| 4. Dân tộc (ô Kinh / Khác, ghi rõ) | Tự điền từ hồ sơ, chưa có thì mặc định Kinh; *Khác* thì chọn trong danh sách (`choices`: 54 dân tộc và người nước ngoài) | Có |
| 5. Quốc tịch (Việt Nam / Khác, ghi rõ) | Lựa chọn; "Khác" phải ghi rõ | Có |
| 6. Tôn giáo (Phật giáo / Không / Thiên chúa giáo / Khác) | Lựa chọn; "Khác" phải ghi rõ | Có |
| 7. Trình độ văn hóa | Trường chữ, điền sẵn "12/12", sửa được (`defaultValue`) | Có |
| 8. Số căn cước/mã số định danh cá nhân/số hộ chiếu | Hồ sơ người bệnh (quét QR căn cước) | Không |
| 9. Mã thẻ Bảo hiểm y tế | Trường chữ, tự điền số thẻ trong hồ sơ; chưa có thì số CCCD | Không |
| 10. Nghề nghiệp | Tự điền từ hồ sơ, chưa có thì chọn trong danh mục nghề nghiệp của bệnh viện (`choices`, `searchList`), không chọn sẵn | Có |
| 11. Địa chỉ thường trú | Trường chữ, tự điền từ hồ sơ (địa chỉ trên căn cước) | Có |
| 12. Chỗ ở hiện nay | Trường chữ, tự điền từ hồ sơ nếu đã khai; để trống thì PDF in địa chỉ thường trú | Không |
| 13. Số điện thoại liên lạc | Trường chữ, tự điền từ hồ sơ | Có |
| 14–16. Người nhà (họ tên, quan hệ, số điện thoại) | Trường chữ | Không |
| 17. Có phải người liên hệ khẩn cấp không? (Không → họ tên, quan hệ, số điện thoại người liên hệ khẩn cấp) | Lựa chọn | Không |

- **Phần II. Tư vấn:** 1. Lựa chọn hình thức khám bệnh (một câu xác nhận đã được tư vấn, ba chế độ khám); 2. Cổng thông tin
  chính thức của bệnh viện; lời cam kết.
- **Ghi chú chi phí (quyết định 203):** *Khám Bảo hiểm y tế* có ghi chú (\*\*), *Khám theo yêu cầu (có sử dụng thẻ BHYT)* có ghi chú
  (\*\*\*), nói người bệnh phải trả những khoản nào. Màn hình ký, kiosk và trang phiếu hiện ghi chú **ngay dưới lựa chọn**, đọc được trước
  khi chọn; bản in đặt dấu chữ nhỏ màu đỏ sau tên lựa chọn và in ghi chú màu đỏ ở cuối trang 1 như bản giấy. Trong định nghĩa mẫu, ghi
  chú nằm ở `mark` và `note` của lựa chọn, nên tên lựa chọn, file Excel và *Chép thông tin* không đổi.
- **"Tôi đã hiểu rõ và lựa chọn khám chữa bệnh theo chế độ"** (quyết định 105): **người ký chọn khi ký** (`signerChoice`),
  bắt buộc: *Khám Bảo hiểm y tế*, *Khám theo yêu cầu (có sử dụng thẻ BHYT)* hoặc *Khám theo yêu cầu (không có thẻ
  BHYT)*. Nhân viên không điền câu này; màn hình ký hiện các lựa chọn, người ký
  chọn rồi mới ký được; lựa chọn in lên PDF. Muốn đổi chữ, thêm hoặc xóa lựa chọn: *Mẫu phiếu → QT-KNGT-BM03 → Tạo phiên
  bản mới*, sửa `options` của câu `examType` ở cả bản tiếng Việt và bản tiếng Anh (cùng `value`, cùng dấu `mark`), rồi phát hành.
- **Quyết định 171 (29/12/2026):** bỏ `languageBy` (quyết định 107, 112): phiếu mở ra bằng tiếng Việt, người dùng tự chọn ngôn
  ngữ, PDF luôn in cả hai bản. Dòng 12 để trống thì PDF in địa chỉ thường trú (`printWhenEmpty`). Dòng 9 không phải 12, 15 hay 17 ký tự (quyết định 177) thì
  màn hình cảnh báo, vẫn lưu và ký được (`warnPattern`).
- **Giả định (quyết định 104, bệnh viện đã đồng ý):** lựa chọn chế độ khám bắt buộc dù bản giấy không có dấu (*); bản tiếng Anh thêm ô "None"
  của tôn giáo và ô Vietnam/Other của quốc tịch để hai bản cùng lựa chọn; sửa lỗi chính tả nhỏ của bản Word tiếng Anh
  (dấu ngoặc thừa ở "Ho Chi Minh City)", "Full Name of Emergency Contact)"). Ngày hiệu lực để trống như bản giấy.
- **Chỗ sửa so với bản giấy (quyết định 203):** bỏ dấu cách thừa trước dấu hỏi ("khẩn cấp không ?"), thêm dấu cách sau dấu ba chấm ("kỹ
  thuật…Người bệnh").
- **Cần bệnh viện xác nhận (quyết định 203):** bản giấy mới chỉ có tiếng Việt, nên lời tiếng Anh của hai ghi chú chi phí là bản dịch của
  nhóm phát triển.

## 0b. 40-BV2 – Giấy cung cấp thông tin và cam kết chung về nhập viện nội trú (từ 31/12/2026)

- **Nguồn:** bản Word song ngữ bệnh viện gửi ngày 31/12/2026 cho Khoa Cấp cứu, rồi bản cập nhật gửi cùng ngày (quyết định 204); không đưa
  vào mã nguồn, kể cả logo. Định nghĩa ở `backend/src/Consent.Application/ConsentTemplates/Defaults/40-BV2.json`. Tiếng Anh in xen
  dưới tiếng Việt như bản giấy, không có bản tiếng Anh riêng nên màn hình không có nút *Tiếng Việt / English*.
- **Bản cập nhật (quyết định 204)** khác bản đầu ở ba chỗ: bỏ mục *Lựa chọn hình thức khám bệnh*; cam kết của cơ sở khám bệnh chuyển lên
  phần II; phần III chỉ còn giới thiệu cổng thông tin chính thức của bệnh viện.
- **Thứ tự ký:** người bệnh (hoặc thân nhân) ký trước, ở cuối phần IV; sau đó nhân viên y tế ký ô "Người cung cấp thông tin" ở
  cuối phần II và chọn lượt tiếp nhận trên HIS, như phiếu đăng ký khám của Khoa Khám bệnh. Người bệnh chỉ ký: không chọn hình thức
  khám, không chọn Đồng ý/Từ chối. Vai trò ký phía bệnh viện mặc định là Điều dưỡng, đổi ở *Sửa thông tin mẫu*.
- **Phần I. Thông tin hành chính** (17 mục đánh số). Mục 1 đến 16 lấy và tự điền như phiếu đăng ký khám ở mục 0: cùng trường, cùng
  danh mục dân tộc, nghề nghiệp, cùng mục bắt buộc. Mục 17 là của riêng mẫu này, không bắt buộc:

| Mục 17. Các giấy tờ người bệnh/thân nhân nộp khi nhập viện | Cách nhập |
|---|---|
| Bản sao căn cước/hộ chiếu; Thẻ Bảo hiểm y tế; Giấy chuyển viện | Có / Không cho từng loại |
| Khác | Ghi tên giấy tờ |

- **Phần II. Cam kết của cơ sở khám bệnh, chữa bệnh** (8 điều, 3 điều xác nhận của người cung cấp thông tin). **Phần III. Giới thiệu cổng
  thông tin chính thức của bệnh viện.** **Phần IV. Cam kết của người bệnh** (5 điều).
- **Bản in** 4 trang A4 như bản giấy (`medicalRecordStyle`): logo kèm dòng khoa, quốc hiệu hai thứ tiếng, mã "MS: 40/BV2"; tên phần trên
  dải nền xám. Dòng in khít hơn bản giấy; khai nhiều, có khung chữ ký, thân nhân ký thay hay ký chung với phiếu khác thì khít thêm để vẫn
  gọn trong 4 trang. Số phiếu và lượt tiếp nhận ở chân trang.
- **Chỗ sửa so với bản Word:** "Indepence" → "Independence"; điều 3 trong 8 điều cam kết của cơ sở khám bệnh (phần II) bị cụt ("trong
  khám bệnh,") → "trong khám bệnh, chữa bệnh."; thừa dấu cách ở "minh /Căn cước"; "Bệnh viện truyền máu" → "Bệnh viện Truyền máu"; dấu
  chấm, dấu hai chấm, dấu ngoặc và dấu nháy của phần tiếng Anh viết cho thống nhất. Không chỗ nào đổi nghĩa.
- **Cần bệnh viện xem lại (quyết định 204):** câu cuối phần III của bản cập nhật vẫn ghi "đã được tư vấn đầy đủ và tự nguyện lựa chọn hình
  thức khám chữa bệnh nêu trên" dù mục lựa chọn đã bỏ. Phần mềm in đúng câu này; muốn bỏ thì sửa trong định nghĩa mẫu.
- **Giả định (quyết định 202), cần bệnh viện xác nhận:** mục Tôn giáo có thêm ô "Không (None)", bản giấy chỉ có Phật giáo, Thiên chúa giáo
  và Khác (mục này bắt buộc nên người không theo đạo cần một ô để chọn, giống phiếu đăng ký khám); các mục bắt buộc giống phiếu đăng ký
  khám dù bản giấy này không có dấu (*); mục 9 để trống thì tự điền số CCCD như phiếu đăng ký khám.

> Cập nhật 18/11/2026. Bốn mẫu dưới đây được chuyển từ bản Word bệnh viện gửi (song ngữ Việt – Anh) sang định nghĩa
> mẫu phiếu của ứng dụng (`backend/src/Consent.Application/ConsentTemplates/Defaults/*.json`), rồi chỉnh theo bản giấy
> bệnh viện gửi sau (BM02 15/11, TTNB 16/11, BM10 và phiếu tư vấn 18/11). Bản Word, bản giấy gốc **không** được đưa vào
> mã nguồn.
>
> Nội dung các mẫu là văn bản công khai của bệnh viện (tên bệnh viện, số đường dây nóng, website, email chăm sóc
> khách hàng), không chứa dữ liệu người bệnh. Mọi dữ liệu trong kiểm thử là giả lập.

| Mã mẫu | Bản Word gốc | Tên phiếu | Phía bệnh viện xác nhận | Người bệnh chọn ý kiến? |
|---|---|---|---|---|
| `QT-KNGT-BM02` | 19. SONG NGỮ QT-KNGT-BM02 | Giấy đồng thuận về chế độ thanh toán và quyền lợi khám chữa bệnh BHYT | Tiếp đón ("Nhân viên hướng dẫn") | Không, chỉ ký xác nhận |
| `TTNB-NGOAITRU` | 27. BV Phiếu thông tin người bệnh ngoại trú; bản giấy PDF mã QT-KNGT/BM03 (16/11/2026) | Phiếu thông tin người bệnh ngoại trú | Tiếp đón ("Nhân viên tiếp nhận") | Không, chỉ ký xác nhận |
| `QT-KNGT-BM10` | 30. JCI Phiếu nhận định ban đầu NB ngoại trú (02.08.2024); bản giấy PDF mã QT-KNGT/BM10, lần ban hành 08 (18/11/2026) | Lần lượt: nhân viên hướng dẫn (Tiếp đón) → điều dưỡng → **bác sĩ xác nhận cuối** | Không, chỉ ký xác nhận |
| `TUVAN-CONGTT` | 24. JCI Phiếu tư vấn tham gia và sử dụng cổng thông tin; bản giấy PDF mã QĐ-VHTT-BM02, lần ban hành 01 (18/11/2026) | **Người tư vấn xác nhận cuối** (vai trò ở *Sửa thông tin mẫu*, mặc định Điều dưỡng) | Có: "Đồng ý (Agree)" / "Không đồng ý (Disagree)" |

Mã `TTNB-NGOAITRU` và `TUVAN-CONGTT` do nhóm phát triển đặt vì bản Word không ghi mã biểu mẫu; bệnh viện đã đồng ý dùng
hai mã này (13/11/2026). Bản giấy TTNB gửi ngày 16/11/2026 có mã tài liệu QT-KNGT/BM03, bản giấy phiếu tư vấn gửi ngày
18/11/2026 có mã QĐ-VHTT-BM02: các mã này in ở đầu PDF; mã mẫu trong phần mềm vẫn là `TTNB-NGOAITRU`, `TUVAN-CONGTT` để
giữ các phiếu đã lập và cấu hình kiosk.

## 1. Cách chuyển từ bản giấy

- **Thông tin hành chính** (họ tên, ngày sinh, giới tính, mã người bệnh, CCCD, điện thoại, địa chỉ) in tự động ở mục
  "I. Thông tin người bệnh" từ hồ sơ, nên không lặp lại trong nội dung riêng của mẫu.
- **Đầu phiếu và mục I** (bệnh viện yêu cầu 15/11/2026, quyết định 28): `TTNB-NGOAITRU` và `TUVAN-CONGTT` không in dòng
  "Khoa/phòng: …" dưới tên bệnh viện (`hideDepartment`), vì bản giấy không có dòng này. Phiếu tư vấn in mục
  "I. Thông tin người bệnh" song ngữ (`bilingual`): "Họ và tên (Full name)", "Mã người bệnh (Patient ID)"… Từ khi có bản
  giấy (BM02, TTNB, BM10, phiếu tư vấn), cả bốn mẫu in các dòng thông tin người bệnh như bản giấy (`patientLines`) thay cho
  mục I, không in dòng khoa.
- **Ngày tháng và chữ ký** do hệ thống in: người bệnh ký tay trên điện thoại; nhân viên phía bệnh viện đăng nhập bằng tài khoản và cũng ký tay khi xác nhận (quyết định 17). PDF có ảnh chữ ký, họ tên, chức danh và thời điểm của từng người.
  Các dòng "Ngày … tháng … năm …" trên giấy được thay bằng ngày lập và thời điểm ký.
- **Ô đánh dấu** chuyển thành câu hỏi chọn một hoặc chọn nhiều. Dòng "Có, ghi rõ…" mở thêm ô nhập chỉ khi chọn "Có".
- **Song ngữ** giữ nguyên: nhãn tiếng Việt kèm tiếng Anh trong ngoặc, hoặc sau dấu "/" như bản giấy BM02
  ("Ngày sinh/ Date of birth"). Trên PDF và trên màn hình, **tiếng Việt màu đen, tiếng Anh màu xanh (`#0070C0`) và chữ
  nghiêng**. Hệ thống tự nhận phần tiếng Anh:
  - đoạn trong ngoặc gần như không có chữ có dấu (cho phép tên riêng tiếng Việt trong ngoặc kép “…”);
  - phần sau dấu "/" đến hết dòng, khi sau dấu "/" là khoảng trắng hoặc chữ hoa không dấu và phần đó là tiếng Anh
    ("Nam/Male"); dấu "/" giữa hai chữ tiếng Việt ("người bệnh/người nhà") hay trong mã ("QT-KNGT/BM02") không tách;
  - dòng riêng của tiêu đề/phụ đề không có chữ có dấu nào ("Consent Form").

  Đơn vị viết thường như "(kg)", điểm số, mã mẫu và dữ liệu người dùng nhập giữ màu thường. Khi soạn mẫu mới, cứ ghi tiếng
  Anh trong ngoặc như hiện nay, không cần đánh dấu gì thêm.
- **Tự điền từ hồ sơ khi lập phiếu:** số thẻ BHYT (BM02); dân tộc, nghề nghiệp, địa chỉ thường trú, chỗ ở hiện nay
  (phiếu thông tin ngoại trú). Người lập vẫn sửa được trước khi trình ký.

Để in đúng các phiếu này, định nghĩa mẫu được mở rộng (xem [API, mục 6b](api.md)):

- `signatures.decision = "none"`: người bệnh chỉ ký xác nhận, không có câu hỏi Đồng ý/Từ chối trên máy tính bảng và PDF.
- `signatures.decisionLabel`, `agreeLabel`, `refuseLabel`: câu hỏi và nhãn riêng, dùng cho phiếu tư vấn cổng thông tin.
- Nguồn tự điền mới: `patient.permanentAddress`, `patient.currentAddress`, `patient.ethnicity`, `patient.occupation`.
- `signatures.statement`: **ô lời xác nhận của người ký** ở khung ký (bệnh viện yêu cầu 14/11/2026), ví dụ "Tôi đã nghe,
  hiểu và đồng ý": các câu gợi ý hiện thành nút bấm chọn nhanh, vẫn sửa hoặc tự gõ được; có thể bắt buộc. Lời xác nhận in
  trên PDF ngay trên chữ ký (chữ đỏ, đậm nghiêng) và hiện trong lịch sử phiếu. Cả 4 mẫu thật bật ô này (bắt buộc); sửa ở
  thẻ *Cấu hình ký*.
- `signatures.steps`: **nhiều bước xác nhận theo vai trò** (bệnh viện đồng ý 13/11/2026). Sau khi người bệnh ký, nhân viên
  đúng vai trò của từng bước lần lượt bấm "Xác nhận: …" trên trang chi tiết phiếu; người có vai trò xác nhận cuối hoàn tất
  phiếu khi đủ các bước. Mỗi bước một người khác nhau (một tài khoản không xác nhận hai phần trên cùng phiếu). PDF in một
  ô chữ ký cho mỗi người, kèm họ tên, chức danh và thời điểm xác nhận.

## 2. Từng mẫu

### 2.1. QT-KNGT-BM02 – Giấy đồng thuận (chế độ thanh toán, quyền lợi BHYT)

- Toàn văn nội dung tư vấn: trường hợp không BHYT, trường hợp có BHYT với ba ý con.
- Câu hỏi bắt buộc **chế độ khám chữa bệnh**: Bảo hiểm y tế / Không Bảo hiểm y tế.
- Chọn BHYT thì bắt buộc **số thẻ BHYT** (mã thẻ mới 17 ký tự; mã cũ 15 ký tự vẫn nhận, phiếu nháp hiện cảnh báo nhẹ), tự điền từ hồ sơ.
- Cam đoan "không khiếu kiện gì về sau" in ngay trước khối chữ ký.
- **PDF in theo bản giấy bệnh viện gửi 15/11/2026** (quyết định 29):
  - đầu phiếu: logo bên trái, quốc hiệu ở giữa, ô "Mã số (Code No): QT-KNGT/BM02 / Lần ban hành (Issue No): 09 / Ngày hiệu
    lực (Effective Date):" bên phải (`documentControl`; ngày hiệu lực bản giấy để trống);
  - tiêu đề 4 dòng: "GIẤY ĐỒNG THUẬN", "(Về chế độ … Bảo hiểm y tế)", "CONSENT FORM", "(Regarding …)";
  - thông tin người bệnh như bản giấy (`patientLines`): họ tên; ngày sinh và giới tính có ô Nam/Male, Nữ/Female; mã BN;
    số thẻ BHYT (trường của phiếu, in ở đầu phiếu, không BHYT thì để chấm trống);
  - không còn tiêu đề phần; câu chọn chế độ chỉ in hai ô, chữ đậm (`printOptionsOnly`);
  - song ngữ kiểu "Tiếng Việt/ English"; dòng ngày tháng và ghi chú ô ký kèm tiếng Anh (`bilingual`);
  - ô ký: "Nhân viên hướng dẫn/ Counseling Staff" bên trái, "Người thỏa thuận/ Declarant" bên phải, tên ô ký giữ chữ thường
    (`hospitalFirst`, `plainTitles`).
  - Khác bản giấy: sửa "chênh lệnh" thành "chênh lệch" (điểm 4 mục 4), bỏ dấu ")" thừa ở cuối câu "… as follows):"; giữ
    "Độc lập - Tự do - Hạnh phúc" theo thể thức. Dòng ngày tháng in ngày lập phiếu; phiếu đã ký có ảnh chữ ký, họ tên,
    thời điểm ký, số phiếu ở chân trang.
  - Địa danh ở dòng ngày tháng lấy từ *Cấu hình hệ thống*; muốn in "TP. Hồ Chí Minh (Ho Chi Minh city)" như bản giấy thì
    ghi đúng như vậy ở ô địa danh.

### 2.2. TTNB-NGOAITRU – Phiếu thông tin người bệnh ngoại trú

- Nhập liệu: dân tộc (tự điền từ hồ sơ), tôn giáo (Phật giáo / Thiên chúa giáo / Khác, ghi rõ), trình độ văn hóa, nghề
  nghiệp, địa chỉ thường trú, chỗ ở hiện nay (tự điền từ hồ sơ). Người nhà: họ tên, quan hệ, số điện thoại. Hỏi "Đây có phải
  người liên hệ khẩn cấp không?"; chọn "Không" thì bắt buộc họ tên, quan hệ, số điện thoại của người liên hệ khẩn cấp. Lời
  cam đoan của người khai.
- **PDF in theo bản giấy bệnh viện gửi 16/11/2026** (mã QT-KNGT/BM03, lần ban hành 08; quyết định 33):
  - đầu phiếu một hàng: logo bên trái, tên phiếu ở giữa ("PHIẾU THÔNG TIN NGƯỜI BỆNH NGOẠI TRÚ", dòng tiếng Anh màu xanh), ô
    "Mã số (Code): QT-KNGT/BM03 / Lần ban hành (Issue number): 08 / Ngày hiệu lực (Effective date):" bên phải; không có quốc
    hiệu, tên đơn vị, dòng khoa (`documentControl` với `titleInHead`; ngày hiệu lực bản giấy để trống);
  - 15 mục đánh số như bản giấy (`patientLines`, `numberedPatientLines`): họ tên, giới tính (ô Nam/Nữ), ngày sinh, số căn
    cước và số điện thoại lấy từ hồ sơ; dân tộc in ô "Kinh" / "Khác, ghi rõ" theo giá trị đã nhập; tôn giáo in ba ô và phần
    ghi rõ sau ô "Khác"; mục 15 in hai ô Có/Không và ba dòng của người liên hệ khẩn cấp thụt vào, để chấm khi người nhà là
    người liên hệ khẩn cấp; không còn mục "I. Thông tin người bệnh" và tiêu đề phần;
  - dòng ngày tháng canh giữa, chữ đứng, kèm "(day)", "(month)", "(year)";
  - ô ký: "Nhân viên tiếp nhận" bên trái với ghi chú "(đã đối chiếu thông tin trên giấy tờ tùy thân)", "(Patient Admission
    Staff)", "(verified against identification documents)" (dòng đối chiếu màu đỏ như bản giấy, giữ nguyên sau khi xác nhận);
    "Người khai (ký tên, ghi rõ họ tên)" bên phải với "(Declarant (signature, full name))", "Nếu không phải người bệnh, ghi rõ
    quan hệ với người bệnh", "(If not the patient, state relationship to the patient)". Người đại diện ký thì họ tên kèm quan
    hệ in dưới chữ ký.
  - Phiếu đã ký (kể cả người đại diện ký, có khung chữ ký) vừa một trang A4 như bản giấy.
  - Khác bản giấy: lề trang của phiếu điện tử rộng hơn nên tên phiếu cỡ 12 (bản giấy cỡ 14), ô mã tài liệu cỡ 9 (bản giấy cỡ
    10), ghi chú ô ký cỡ 11; không in các dòng chấm để viết tay mà in giá trị đã nhập (ô trống thì in dòng chấm); thêm dấu
    ")" còn thiếu ở "(Date of Birth (as per ID Card / Citizen ID))"; dấu ngoặc của phần tiếng Anh cùng màu xanh với chữ (bản
    giấy để ngoặc màu đen); dòng "(đã đối chiếu…)" in nghiêng; người đại diện ký thì in thêm một dòng "Người ký thay mặt người
    bệnh" (họ tên, quan hệ, số CCCD) dưới mục 15, như các mẫu khác.

### 2.3. QT-KNGT-BM10 – Phiếu nhận định ban đầu và nhu cầu GDSK

Một phiếu điện tử gồm đủ các phần của bản giấy, theo thứ tự:

1. **Người bệnh tự khai:** phòng khám; nguy cơ té ngã (2 câu); tầm soát bệnh lây nhiễm (câu 2, 3 chỉ hiện khi câu 1 là
   "Có").
2. **Nhân viên hướng dẫn:** 2 câu té ngã, hành động can thiệp; xử trí tầm soát lây nhiễm (chỉ hiện khi người bệnh có
   triệu chứng). Nhân viên hướng dẫn xác nhận phần này bằng tài khoản (bước 1).
3. **Điều dưỡng:** dấu hiệu sinh tồn và chỉ số đo (mạch, nhiệt độ, huyết áp dạng `120/80`, nhịp thở, chiều cao, cân
   nặng bắt buộc; SpO₂, vòng đầu, cân nặng 3 tháng trước, % sụt cân không bắt buộc), có kiểm tra định dạng số.
   **BMI tự tính** = cân nặng (kg) / [chiều cao (m)]², làm tròn 1 chữ số thập phân (ví dụ 58,5 kg, 165 cm → 21,5),
   hiện ngay khi nhập; không nhập tay được, máy chủ tính lại khi lưu (khối `computed`, công thức `bmi`).
   Dấu hiệu cần cấp cứu: chọn "Có" thì ghi rõ và **bỏ qua toàn bộ phần đánh giá** (đúng ghi chú "chỉ thực hiện nếu mục A
   không có dấu hiệu cần cấp cứu").
4. **Đánh giá:** lý do đến khám, dị ứng, trạng thái tinh thần, 6 trở ngại chăm sóc (mỗi mục "Có" thì giải thích), tình
   trạng sinh sống, đánh giá đau (thời gian, vị trí, điểm 0–10, thang NRS / Wong-Baker / FLACC / CRIES), nguy cơ té ngã
   cao.
5. **Sàng lọc dinh dưỡng**, chọn đối tượng:
   - Người lớn: điểm BMI (0/1/2; **tự chọn theo BMI tự tính**: ≥ 20 → 0, 18,5 đến dưới 20 → 1, dưới 18,5 → 2, so với BMI đã
     làm tròn như in trên phiếu; chưa có BMI thì chọn tay), % sụt cân (0/1/2), bệnh lý cấp hoặc gần như không ăn > 5 ngày (0/2). Hệ thống tự cộng
     tổng 0–6 và xếp mức: 0 không nguy cơ, 1 trung bình, 2–4 cao, ≥ 5 rất cao.
   - Bệnh nhi < 16 tuổi (PNST): 4 câu Có/Không, tự đếm số yếu tố nguy cơ; 0–1 kết thúc đánh giá, ≥ 2 có nguy cơ.
6. **Nhu cầu GDSK do điều dưỡng thực hiện** (phòng ngừa té ngã, chăm sóc vết thương). Điều dưỡng xác nhận bằng tài
   khoản (bước 2).
7. **Phần bác sĩ:** mức nguy cơ suy dinh dưỡng và giải pháp (người lớn hoặc nhi), tư vấn chế độ ăn (6 lựa chọn, "Khác"
   thì ghi rõ), nhu cầu GDSK khác (té ngã, vết thương, đau, người bệnh mới, khác).

Bác sĩ chọn mức nguy cơ dinh dưỡng cuối cùng, vì bản giấy có điều kiện ngoài tổng điểm (BMI < 16,0 hoặc > 30 là nguy cơ
rất cao).

**PDF in theo bản giấy bệnh viện gửi 18/11/2026** (mã QT-KNGT/BM10, lần ban hành 08; quyết định 43):

- đầu phiếu: cột trái in cơ quan chủ quản và tên bệnh viện phía trên logo (`unitInHead`), tên phiếu 6 dòng ở giữa (dòng
  "(Outpatient – Department of Medical Examination)" chữ thường, nghiêng), ô "Mã số (Code): QT-KNGT/BM10 / Lần ban hành
  (Issue No): 08 / Ngày hiệu lực (Effective Date):" bên phải; không có dòng khoa;
- thông tin người bệnh như bản giấy: họ tên; ngày sinh và giới tính (ô Nam/Nữ); phòng khám (trường của phiếu); địa chỉ;
- **bốn phần như bản giấy**, mỗi phần một trang, tên phần trong dải nền màu (`banner`, `newPage`): người bệnh tự khai (té
  ngã, tầm soát lây nhiễm); nhân viên hướng dẫn (té ngã, hành động can thiệp, xử trí lây nhiễm); điều dưỡng (A. dấu hiệu
  sinh tồn, B. đánh giá 1–8 gồm cả sàng lọc dinh dưỡng, C. nhu cầu GDSK); bác sĩ (A. đánh giá dinh dưỡng, B. nhu cầu GDSK
  khác). Mục 4–7 ở trên nay nằm trong phần điều dưỡng, như bản giấy;
- tiêu đề mục ("A - NGUY CƠ TÉ NGÃ (FALL RISK)"…) in đậm, canh giữa (`heading`); câu hỏi Có/Không, PNST và nhu cầu GDSK
  in thành **bảng kẻ ô**, mỗi lựa chọn một ô (`layout: "row"`); phần "ghi rõ", "giải thích" in tiếp trên dòng câu hỏi;
- **mỗi phần kết thúc bằng ô ký của người thực hiện** (`signer`): người bệnh, nhân viên hướng dẫn, điều dưỡng, bác sĩ;
  dòng "Ngày (Day) … tháng (month) … năm (year) …" là ngày người đó ký hoặc xác nhận (chưa ký thì để chấm); tên ô ký đậm,
  giữ chữ thường (`boldTitles`). Không còn khối chữ ký cuối phiếu;
- 6 trang như bản giấy, kể cả khi in khung chữ ký. Người đại diện ký và khung chữ ký cao (ví dụ tỉ lệ 4:3) thì phần 1
  dài hơn một trang: ô ký phần 1 sang trang sau, ở cả bản xem trước và bản đã ký.
- Khác bản giấy: dấu hiệu sinh tồn mỗi chỉ số một dòng (bản giấy hai cột); phần "ghi rõ" in kèm nhãn của trường, ví dụ
  "☒ Có, ghi rõ (Yes, specify) Ghi rõ (Specify): Penicillin"; câu đang ẩn (ví dụ PNST khi đánh giá người lớn) không in;
  mã trường, điều kiện hiển thị và cách tính điểm giữ như trước, nên phiếu đã lập, kế thừa phiếu lần trước vẫn dùng được.

### 2.4. TUVAN-CONGTT – Phiếu tư vấn tham gia và sử dụng cổng thông tin

- Phần tư vấn: đoạn giới thiệu, 5 đường dây nóng, 6 kênh cung cấp thông tin và đăng ký khám, khung "Xin Quý người bệnh và
  thân nhân lưu ý" 3 điều.
- Phần ý kiến: khi ký, người bệnh/người đại diện chọn "Đồng ý (Agree)" hoặc "Không đồng ý (Disagree)" cho câu hỏi "Ông/bà
  đã xem và đồng ý tham gia sử dụng các Cổng thông tin chính thức tại bệnh viện?". Ý kiến được thống kê như các phiếu
  đồng ý/từ chối khác.
- **PDF in theo bản giấy bệnh viện gửi 18/11/2026** (mã QĐ-VHTT-BM02, lần ban hành 01; quyết định 43):
  - đầu phiếu một hàng như TTNB: logo, tên phiếu 4 dòng ở giữa, ô "Mã số (Code): QĐ-VHTT-BM02 / Lần ban hành (Issue
    number): 01 / Ngày hiệu lực (Effective date):" bên phải; không có dòng khoa;
  - họ tên, ngày sinh, giới tính (ô Nam/Nữ), địa chỉ mỗi mục một dòng (`patientLines`), không còn mục "I. Thông tin người
    bệnh" (nên không còn hai mục số I);
  - khung lưu ý nền xám viền xanh (`box`), các điều đánh số chữ nghiêng; câu "Xin vui lòng đánh dấu chéo "X" …";
  - **hai ô ký như bản giấy**: "Người bệnh/Người đại diện của người bệnh (Patient/Patient’s Representative)" với ghi chú
    "(Ký và ghi rõ họ tên)", "(Ghi rõ quan hệ với người bệnh)", và "Người tư vấn (*) (Consultant)"; tên ô ký đậm, giữ chữ
    thường. Người tư vấn là **người xác nhận cuối**: bỏ bước trung gian "Người tư vấn" (Tiếp đón) và ô "Điều dưỡng khoa" của
    bản trước. Bản giấy ghi người tư vấn là nhân viên chăm sóc khách hàng (người bệnh ngoại trú khám lần đầu) hoặc điều dưỡng
    nội trú (người bệnh nội trú nhập viện lần đầu): đặt vai trò xác nhận cuối ở *Sửa thông tin mẫu*, ví dụ một vai trò tự tạo
    "Người tư vấn" gán thêm cho các nhân viên này (quyết định 40);
  - "Hướng dẫn thực hiện phiếu (Instructions for completing the form)" in cuối phiếu, chữ nhỏ nghiêng (`footnote`);
  - 3 trang như bản giấy.
  - Khác bản giấy: mã QR (mã đáp ứng nhanh, tải ứng dụng) chưa in, vì định nghĩa mẫu chưa hỗ trợ hình ảnh; câu "Chân thành
    cám ơn sự hợp tác của ông (bà)" in trước câu hỏi ý kiến (ô Đồng ý/Không đồng ý do khối chữ ký in ngay sau); dòng ngày
    tháng in ngày lập phiếu, giờ ký in dưới từng chữ ký (bản giấy để "…giờ…phút" viết tay); dòng Facebook dùng email
    ctxh@benhvien.example (điểm khác 2 ở mục 4).

## 3. Giới hạn hiện tại

| Nội dung | Bản giấy | Ứng dụng hiện nay | Đề xuất |
|---|---|---|---|
| Nhập liệu theo từng phần (BM10) | Mỗi người tự ghi phần của mình vào phiếu giấy | Nội dung điền ở bản nháp (nhân viên cùng khoa đều sửa được), khóa khi trình ký; sau khi người bệnh ký, từng người xác nhận phần của mình bằng tài khoản | Khóa riêng từng phần theo vai trò nếu bệnh viện cần |
| Phạm vi khoa | | Người xác nhận phải thấy được phiếu: cùng khoa với phiếu, hoặc có quyền toàn viện. Nhân viên hướng dẫn, điều dưỡng, bác sĩ cần thuộc cùng khoa (ví dụ Khoa Khám bệnh) | |
| Mã QR, logo trên phiếu | Có | Logo tải ở *Quản trị → Cấu hình hệ thống* in ở đầu phiếu; mẫu có `documentControl` (cả bốn mẫu) in thêm ô mã tài liệu như bản giấy. Mã QR chưa in | Bổ sung khối hình ảnh nếu cần |
| Bố cục bảng, ô vuông | Bảng nhiều cột | Câu hỏi Có/Không in thành bảng kẻ ô (`layout: "row"`, BM10); câu hỏi khác tuần tự; PDF dùng ô ☐, ô đã chọn có dấu X ☒ như đánh dấu trên giấy (quyết định 30) | |
| Số trang PDF | BM02: 1 trang | BM02: 2 trang, vì khối chữ ký luôn nằm trọn một trang. Phiếu tư vấn 3 trang, BM10 6 trang như bản giấy (cả khi in khung chữ ký; người đại diện ký và khung cao thì 7 trang) | Thu gọn bố cục nếu bệnh viện yêu cầu |

## 4. Điểm khác so với bản Word

> Bệnh viện đã đồng ý các cách hiểu dưới đây (13/11/2026), gồm cả hai mã `TTNB-NGOAITRU`, `TUVAN-CONGTT`.

1. **BM10, bảng BMI người lớn:** ô điểm 0 ghi "≥ 20%". Ứng dụng hiểu là BMI ≥ 20 (không có dấu %).
2. **Phiếu tư vấn cổng thông tin:** email ghi "ctxh@benhvienn.example" ở một chỗ, "ctxh@benhvien.example" ở chỗ khác. Ứng
   dụng dùng **ctxh@benhvien.example** (trùng tên miền website). Bản giấy QĐ-VHTT-BM02 (18/11/2026) vẫn ghi
   "ctxh@benhvienn.example" ở dòng Facebook; ứng dụng vẫn dùng ctxh@benhvien.example.
3. **Phiếu tư vấn cổng thông tin:** dòng ứng dụng di động bị ghi nhầm nhãn "Đường dây nóng bệnh viện" ở cột bên (bản giấy
   QĐ-VHTT-BM02 cũng vậy). Ứng dụng ghi đúng nội dung "Đăng ký khám chữa bệnh qua ứng dụng di động".
4. **BM02:** sửa lỗi chính tả "chênh lệnh" thành "chênh lệch".
5. **BM10, trạng thái tinh thần:** bản giấy ghi "Đáp ứng phù hợp: ☐ Không ☐ Có, ghi rõ". Ứng dụng giữ nguyên (chọn "Có"
   thì ghi rõ). Nếu ý đúng là "Không thì ghi rõ", cần sửa mẫu.
6. Mã chính thức cho hai phiếu chưa có mã (`TTNB-NGOAITRU`, `TUVAN-CONGTT`), và lần ban hành, ngày hiệu lực in trên PDF.
   Cả bốn mẫu đã in mã số, lần ban hành theo bản giấy (`documentControl`): BM02 (lần 09), TTNB (QT-KNGT/BM03, lần 08), BM10
   (lần 08), phiếu tư vấn (QĐ-VHTT-BM02, lần 01); ngày hiệu lực để trống như bản giấy.

## 5. Khi bệnh viện muốn sửa

- Sửa câu chữ, thêm/bớt câu hỏi, đổi ngưỡng điểm: người quản lý mẫu tạo **phiên bản mới** ở màn hình *Mẫu phiếu* (soạn
  JSON, xem trước), rồi phát hành. Phiếu đã lập giữ đúng phiên bản cũ.
- Cách in trên PDF (bỏ dòng khoa ở đầu phiếu, mục I song ngữ, in hai trường cùng dòng, in theo bản giấy có mã tài liệu,
  mỗi phần một trang và người ký riêng, bảng Có/Không, khung lưu ý, ghi chú cuối phiếu): thêm `hideDepartment`, `bilingual`,
  `sameLine`, `documentControl`, `patientLines`, `banner`, `newPage`, `signer`, `layout: "row"`, `box`, `heading`,
  `footnote`… khi soạn JSON của phiên bản mới (xem [API, mục 6b](api.md)).
- **Cấu hình ký** (thẻ *Cấu hình ký* của phiên bản nháp, không cần sửa JSON): thêm, xóa, đổi thứ tự các bước xác nhận
  (tối đa 5, mỗi bước chọn vai trò và tên ô ký), chọn hỏi Đồng ý/Không đồng ý hay chỉ ký xác nhận, câu hỏi và nhãn lựa
  chọn, tên các ô ký trên PDF. Ô để trống dùng nhãn mặc định. Lưu xong phải **phát hành** phiên bản thì phiếu mới mới áp
  dụng; phiếu đã lập ký theo phiên bản của nó.
- **Vai trò xác nhận cuối** (người bấm "Xác nhận và hoàn tất"), tên mẫu, đang sử dụng hay không: nút **Sửa thông tin
  mẫu**. Vai trò xác nhận cuối gắn với mẫu, không theo phiên bản, nên đổi là **áp dụng ngay** cho cả phiếu đang chờ xác
  nhận (màn hình có cảnh báo).
- Cơ sở dữ liệu đã chạy với ba mẫu đề xuất cũ (CK-01, TT-01, TN-01): khởi động lại sẽ **thêm** bốn mẫu mới, không xóa mẫu
  cũ. Quản trị viên đặt các mẫu cũ thành "ngừng dùng" để không còn được chọn khi lập phiếu; phiếu đã lập theo mẫu cũ vẫn
  xem và in được.
