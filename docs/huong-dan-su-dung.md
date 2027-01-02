# Hướng dẫn sử dụng — BTH-DOP

**BTH-DOP** (*Digital Operations Platform*, nền tảng quản trị và vận hành số bệnh viện) là phần mềm dùng chung cho nhiều phân hệ: phiếu đồng thuận, gửi mẫu cận lâm sàng, báo cáo điều dưỡng, nội kiểm đường huyết, kết quả nguy cấp, trang thiết bị, chấm công và nghỉ phép, phòng họp, trình ký văn bản. **Phiếu đồng thuận** là một phân hệ (nhóm menu cùng tên).

> Dành cho nhân viên bệnh viện: tiếp đón, điều dưỡng, bác sĩ, trưởng khoa, quản lý mẫu phiếu, báo cáo, kiểm tra, Phòng Điều dưỡng và quản trị hệ thống. Phần 1 dành cho mọi người. Các phần sau dành cho từng nhóm người dùng. Nhân viên của **đơn vị gửi mẫu cận lâm sàng** (không thuộc bệnh viện) chỉ cần đọc mục 18.1 đến 18.5.
>
> Ảnh minh họa được chụp trên máy thử nghiệm với **dữ liệu giả lập**: tên người bệnh có chữ "(giả lập)", số CCCD, số điện thoại, số tiếp nhận đều là số thử. Tên đơn vị trên phiếu đang là giá trị mẫu. Màn hình của bạn có thể khác một chút: có logo và khung chữ ký của bệnh viện, hoặc ít mục menu hơn tùy vai trò. Từ quyết định 62, các mục phiếu đồng thuận nằm chung menu **Phiếu đồng thuận** (mục 1.3); một số ảnh chụp trước đó vẫn thấy các mục này nằm riêng trên thanh menu. Từ quyết định 73, menu nằm ở cột bên trái (mục 1.3); phần lớn ảnh chụp trước đó vẫn thấy menu ngang ở trên cùng, phần nội dung trang không đổi. Từ quyết định 121, phần mềm tên **BTH-DOP** (trước đây là *Quản lý Phiếu đồng thuận*); ảnh chụp trước đó vẫn ghi tên cũ ở góc trên bên trái.

## Mục lục

1. [Phần chung (mọi người)](#phan-chung): đăng nhập, đổi mật khẩu lần đầu, menu, trang Tổng quan, tài khoản và chữ ký mẫu, đăng xuất, [Hỗ trợ: hướng dẫn ngay trong phần mềm](#ho-tro), [cài phần mềm lên màn hình chính điện thoại](#cai-dien-thoai), thông báo trên điện thoại, dùng phần mềm từ ngoài bệnh viện, [Trao đổi nội bộ](#chat)
2. [Tiếp đón, Điều dưỡng, Bác sĩ](#nhan-vien): người bệnh, lập phiếu, bộ phiếu, trình ký (trên máy bệnh viện hoặc mã QR cho điện thoại người bệnh), xác nhận, PDF, hủy, phiếu thay thế, [chép thông tin sang phần mềm khác](#chep-thong-tin), [giấy cam kết nhập viện nội trú](#cam-ket-nhap-vien)
3. [Người bệnh](#nguoi-benh): ký trên điện thoại (của bệnh viện hoặc của mình, quét mã QR), tự làm phiếu tại kiosk
4. [Trưởng khoa](#truong-khoa): thu hồi phiếu, báo cáo, xuất dữ liệu
5. [Quản lý mẫu phiếu](#quan-ly-mau-phieu): phiên bản, định nghĩa (JSON), cấu hình ký, phát hành
6. [Báo cáo / Xuất dữ liệu](#bao-cao): báo cáo thống kê, xuất Excel/CSV, lịch sử xuất, [xuất PDF phiếu ra thư mục](#xuat-pdf)
7. [Kiểm tra](#kiem-tra): nhật ký hệ thống, xem phiếu
8. [Quản trị hệ thống](#quan-tri): người dùng, vai trò và quyền, khoa/phòng, cấu hình hệ thống, chữ ký mẫu, bảo trì hệ thống, [truy cập từ ngoài bệnh viện](#truy-cap-ngoai)
9. [Báo cáo điều dưỡng hằng ngày](#bao-cao-dieu-duong): điều dưỡng khoa lập và gửi báo cáo, ủy quyền khi vắng; Phòng Điều dưỡng tổng hợp, trả lại khoa, in PDF, xuất Excel, dashboard
10. [Kiểm thử tính năng mới](#kiem-thu): phân công kiểm thử theo người và thời gian, báo cáo kiểm thử, hướng xử lý
11. [Sổ nội kiểm đường huyết tại giường](#noi-kiem): khoa ghi kết quả từng ngày, Khoa HSH xem xét và xác nhận sổ tháng, in PDF theo mẫu; [dashboard giám sát](#dashboard-noi-kiem)
12. [Kết quả nguy cấp](#ket-qua-nguy-cap): khoa cận lâm sàng ghi kết quả và lần báo, khoa điều trị xác nhận đã nhận, bác sĩ ghi hướng xử trí, cảnh báo đỏ chớp tắt và chuông, [màn hình theo dõi tại khoa](#man-hinh-kqnc), sổ ST01, ST02, sổ Vi sinh in PDF, dashboard QLCL
13. [Trang thiết bị](#thiet-bi): thiết bị CNTT, thiết bị y tế, tài sản và thiết bị HCQT; dashboard, tài sản và cấu hình, tem QR, báo hỏng và sửa chữa, bảo trì định kỳ, kiểm định, hiệu chuẩn và hạn bảo hiểm xe, kiểm kê, điều chuyển duyệt theo cấp, thanh lý và ổ lưu trữ thu hồi, danh mục và tham số
14. [Nghỉ phép năm](#nghi-phep): nhân viên làm đơn nghỉ phép, Ban phụ trách khoa/phòng, Phòng Điều dưỡng, Phòng TCCB, Giám đốc duyệt theo cấp, trình Giám đốc khi khoa không đồng ý; Phòng TCCB ghi hồ sơ nhân viên, chốt số phép năm, xuất Đơn xin nghỉ phép năm ra Excel theo mẫu
15. [Chấm công](#cham-cong): công của tôi (xác nhận công hằng ngày, đề nghị sửa công); người chấm công khoa/phòng ghi bảng chấm công theo nửa ngày, gửi Phòng TCCB; Phòng TCCB duyệt, trả lại, xuất Excel theo mẫu bảng chấm công; danh mục ký hiệu, ngày lễ, kỳ chấm công; điểm danh vào/ra; [lịch trực](#lich-truc) (khoa lập, Phòng KHTH duyệt, tự điền vào bảng chấm công, đổi trực, lịch trực toàn viện); [làm thêm giờ](#lam-them-gio) (khoa lập đề nghị, Trưởng khoa duyệt, giờ tính theo điểm danh, bảng tổng hợp in PDF có chỗ ký, xuất Excel)
16. [Phòng họp](#phong-hop): tạo cuộc họp, đặt phòng (Phòng HCQT duyệt), họp mời và họp mở, họp kín, họp định kỳ; mời từng người, cả khoa/phòng, nhóm đặt sẵn, vai trò; trả lời tham dự, vắng, cử người dự thay; lịch phòng họp; số việc cần chú ý trên menu và trang Tổng quan; điểm danh họp bằng mã QR tại phòng họp, mã cá nhân, thư ký điểm danh; màn hình tại phòng họp
17. [Trình ký văn bản](#trinh-ky): lãnh đạo giao soạn văn bản có hạn, người soạn đính kèm bản thảo và trình ký theo thứ tự người ký, đồng ý hoặc trả lại, đính kèm bản đã ký từng bước, văn thư ghi số và ban hành, sổ văn bản đã ban hành, nhật ký các mốc thời gian
18. [Gửi mẫu cận lâm sàng](#gui-mau-cls): đơn vị gửi mẫu (người bệnh không tới khám) lập phiếu đăng ký thông tin người bệnh trước khi gửi mẫu, trên máy tính, máy tính bảng, điện thoại; in phiếu theo mẫu, thu hồi phiếu, xuất danh sách ra Excel, PDF; bệnh viện nhận mẫu theo phiếu còn hạn (mặc định 24 giờ kể từ lúc lập), xem theo đơn vị gửi mẫu, quản lý đơn vị, hạn nhận mẫu và tài khoản của đơn vị
19. [Phiếu nhận định ban đầu ngoại trú](#nhan-dinh-ngoai-tru): điều dưỡng lập phiếu sàng lọc và nhận định ban đầu cho lượt tiếp nhận, kế thừa thông tin lần trước, ký hoàn tất, in PDF, mở lại
20. [Câu hỏi thường gặp](#hoi-dap)

### Một số từ dùng trong hướng dẫn

- **Phiếu**: một phiếu đồng thuận/cam kết của một người bệnh, lập theo một mẫu phiếu. Mỗi phiếu có số riêng, dạng `PDT-2026-000001`.
- **Bộ phiếu**: nhiều phiếu lập cùng lúc cho một người bệnh. Người bệnh ký **một lần** cho cả bộ.
- **Trình ký**: khóa nội dung phiếu để chuyển sang bước ký.
- **Người ký phía người bệnh**: người bệnh tự ký, hoặc người đại diện ký thay.
- **Xác nhận phía bệnh viện**: nhân viên đúng vai trò ký xác nhận sau khi người bệnh ký. Một phiếu có thể có nhiều bước xác nhận. Bước cuối cùng gọi là **xác nhận cuối** (nút **Xác nhận và hoàn tất**).
- **Lượt tiếp nhận**: lần người bệnh được tiếp nhận trên HIS (có số tiếp nhận). Chỉ dùng khi quản trị bật chức năng gắn phiếu với lượt tiếp nhận.
- **Chữ ký mẫu**: chữ ký của nhân viên, ký sẵn một lần, dùng lại khi ký xác nhận phiếu.

Trạng thái của phiếu:

| Trạng thái | Ý nghĩa |
|---|---|
| **Nháp** | Đang soạn, còn sửa được. |
| **Chờ ký** | Đã trình ký. Nội dung đã khóa. Đang chờ người bệnh ký hoặc chờ bệnh viện xác nhận. |
| **Hoàn tất** | Đủ chữ ký. Phiếu bị khóa, PDF đã ký được lưu. |
| **Đã hủy** | Phiếu nháp hoặc chờ ký đã bị hủy (có ghi lý do). |
| **Đã thu hồi** | Phiếu hoàn tất đã bị thu hồi (có ghi lý do). Có thể lập phiếu thay thế. |

---

<a id="phan-chung"></a>

## 1. Phần chung (mọi người)

### 1.1. Đăng nhập

1. Mở địa chỉ phần mềm do phòng CNTT cung cấp. Trên máy tính dùng Chrome hoặc Edge bản mới. Trên điện thoại dùng Safari (iPhone) hoặc Chrome (Android).
2. Nhập **Tên đăng nhập** và **Mật khẩu**.
3. Bấm **Đăng nhập**.

![Trang đăng nhập](huong-dan-su-dung/01-dang-nhap.png)

*Hình 1.1. Trang đăng nhập: trên cùng là tên phần mềm **BTH-DOP**; nhập tên đăng nhập, mật khẩu rồi bấm **Đăng nhập**.*

Lưu ý:

- Nhập sai mật khẩu 5 lần thì tài khoản bị tạm khóa (mặc định 15 phút). Chờ hết thời gian, hoặc nhờ quản trị hệ thống mở khóa.
- Sau 3 lần sai, lần đăng nhập kế tiếp có thể chậm thêm một hai giây: máy tự kiểm tra để chống đăng nhập hàng loạt (quyết định 175), không phải gõ thêm gì. Nếu phần mềm báo **tải lại trang** thì tải lại rồi đăng nhập lại.
- Quên mật khẩu: liên hệ bộ phận CNTT để được đặt lại mật khẩu tạm.
- Khi phiên đăng nhập hết hạn, phần mềm đưa bạn về trang đăng nhập. Đăng nhập lại, phần mềm mở lại đúng trang bạn đang làm.
- Khung vàng **Đang ở ngoài mạng của bệnh viện** (quyết định 80): bệnh viện đã giới hạn, tài khoản của bạn chỉ dùng được trên máy tính, điện thoại kết nối mạng của bệnh viện (kể cả Wi-Fi nội bộ). Điện thoại đang dùng 4G thì chuyển sang Wi-Fi của bệnh viện. Đang dùng mà mang máy ra ngoài thì phần mềm đóng phiên, về trang đăng nhập; vào lại mạng bệnh viện, đăng nhập lại là làm tiếp đúng trang đang mở. Cần dùng từ ngoài bệnh viện: gửi yêu cầu dùng từ ngoài ngay trên trang đăng nhập, hoặc đề nghị quản trị gán vai trò **Truy cập từ ngoài bệnh viện** (mục 1.10).
- Đầu trang có **dải vàng "UAT: môi trường kiểm thử"** (tab trình duyệt ghi `[UAT]`): bạn đang ở **môi trường kiểm thử**, dùng để thử bản mới trước khi đưa vào chạy thật (quyết định 50). Phiếu, báo cáo lập ở đây không có giá trị; không dùng cho người bệnh thật. Môi trường chạy thật không có dải này. Tài khoản và mật khẩu trên hai môi trường là riêng.

  ![Trang đăng nhập trên môi trường kiểm thử UAT: dải vàng UAT ở đầu trang](huong-dan-su-dung/uat-dang-nhap.png)

  *Hình 1.1a. Môi trường kiểm thử UAT: dải vàng ở đầu mọi trang, kể cả trang đăng nhập.*

### 1.2. Đổi mật khẩu lần đầu

Tài khoản mới, hoặc tài khoản vừa được quản trị đặt lại mật khẩu, phải đổi mật khẩu ngay sau khi đăng nhập. Trang **Đổi mật khẩu** tự hiện ra.

1. Nhập **Mật khẩu hiện tại** (mật khẩu tạm được cấp).
2. Nhập **Mật khẩu mới**, rồi nhập lại ở ô **Nhập lại mật khẩu mới**.
3. Bấm **Đổi mật khẩu**. Phần mềm chuyển sang trang **Tổng quan**.

<img src="huong-dan-su-dung/02-doi-mat-khau-lan-dau.png" alt="Trang đổi mật khẩu lần đầu" width="420">

*Hình 1.2. Đổi mật khẩu bắt buộc ở lần đăng nhập đầu tiên.*

Mật khẩu mới phải:

- dài từ 10 ký tự trở lên;
- có chữ hoa, chữ thường, chữ số và ký tự đặc biệt;
- không chứa tên đăng nhập.

Sau khi đổi mật khẩu, các phiên đăng nhập của bạn trên máy khác bị đăng xuất. Bạn có thể đổi mật khẩu bất cứ lúc nào ở **Tài khoản của tôi** (mục 1.5).

### 1.3. Giao diện và menu

Trên máy tính, menu nằm ở **cột bên trái, nền xanh đậm** (quyết định 73):

- trên cùng: tên phần mềm **BTH-DOP** và khoa/phòng của bạn (tài khoản không thuộc khoa nào thì ghi **Toàn viện**). Bấm vào đây để về **Tổng quan**;
- ở giữa: menu, mỗi phân hệ một nhóm: **Tổng quan**, **Ngoại trú**, **Nội trú** (giấy cam kết nhập viện, mục 2.17), **Gửi mẫu CLS** (mục 18), **Báo cáo điều dưỡng**, **Nội kiểm đường huyết**, **Kết quả nguy cấp**, **Trang thiết bị**, **Chấm công, nghỉ phép**, **Phòng họp**; dưới nhãn **HỆ THỐNG** là **Nhật ký hệ thống**, **Quản trị** và **Hỗ trợ** (hướng dẫn sử dụng, mục 1.7);
- dưới cùng: tên và vai trò của bạn. Bấm vào tên để mở **Tài khoản của tôi**, **Việc kiểm thử của tôi** hoặc **Đăng xuất**. Nút hình cửa ra bên cạnh tên là **Đăng xuất**.

Bấm tên nhóm để mở hoặc đóng các mục con, bấm mục con để mở trang. Nhóm chứa trang đang xem tự mở, mục đang xem có nền xanh ngọc. Nhóm **Ngoại trú** (trước đây là *Phiếu đồng thuận*, quyết định 176) gồm **Phiếu đăng ký khám bệnh ngoại trú** (danh sách phiếu người bệnh ký, trừ giấy cam kết nhập viện ở nhóm **Nội trú**), **Nhận định ban đầu** (phần 19), **Duyệt thời gian ký** (mục 1.13), **Người bệnh**, **Mẫu phiếu**, **Xuất dữ liệu**, **Xuất PDF**, **Báo cáo thống kê**. Một số hình trong hướng dẫn chụp ở bản trước nên còn tên cũ. Trong hướng dẫn này, "bấm **Ngoại trú** → **Mẫu phiếu**" nghĩa là bấm tên nhóm rồi bấm mục con. Đường dẫn các trang không đổi: liên kết đã lưu trên trình duyệt vẫn mở đúng trang.

Thanh trên của trang có nút thu gọn menu và **đường dẫn vị trí** (ví dụ *Tổng quan / Ngoại trú / Mẫu phiếu*). Đang ở trang con (một phiếu, một hồ sơ) thì bấm tên mục trên đường dẫn để về danh sách.

Thanh trên không còn nút **Hướng dẫn** và **Lập phiếu mới** (quyết định 140): xem hướng dẫn ở menu **Hỗ trợ** (mục 1.7); lập phiếu ở **Ngoại trú → Phiếu đăng ký khám bệnh ngoại trú**, nút **Lập phiếu**, hoặc trong hồ sơ người bệnh. Một số hình trong hướng dẫn chụp ở bản trước nên còn thấy hai nút này.

![Menu bên trái của quản trị hệ thống, đang ở trang Mẫu phiếu](huong-dan-su-dung/03-menu-ben-trai.png)

*Hình 1.3. Menu bên trái: nhóm **Ngoại trú** tự mở, mục **Mẫu phiếu** đang xem có nền xanh ngọc. Thanh trên có đường dẫn vị trí.*

Cần màn hình rộng hơn (bảng nhiều cột) thì bấm nút thu gọn menu ở góc trái thanh trên: menu chỉ còn một cột biểu tượng. Di chuột vào biểu tượng để xem tên; di chuột vào biểu tượng của nhóm thì các mục con hiện bên cạnh. Bấm nút lần nữa để mở rộng menu. Máy nhớ lựa chọn này cho lần mở sau (riêng từng máy, từng trình duyệt).

<img src="huong-dan-su-dung/03b-menu-thu-gon.png" alt="Menu thu gọn, đang hiện các mục con của nhóm Ngoại trú" width="480">

*Hình 1.3b. Menu thu gọn: di chuột vào biểu tượng nhóm **Ngoại trú** để hiện các mục con.*

<img src="huong-dan-su-dung/04-menu-tai-khoan.png" alt="Menu tài khoản" width="330">

*Hình 1.4. Bấm vào tên của bạn ở cuối menu để mở **Tài khoản của tôi**, **Việc kiểm thử của tôi** hoặc **Đăng xuất**.*

Mỗi người chỉ thấy các mục menu được phép dùng. Với phân quyền mặc định:

| Mục menu | Tiếp đón, Điều dưỡng, Bác sĩ | Trưởng khoa | Quản lý mẫu phiếu | Báo cáo / Xuất dữ liệu | Kiểm tra | Quản trị hệ thống |
|---|---|---|---|---|---|---|
| **Tổng quan** | có | có | có | có | có | có |
| **Ngoại trú** → **Phiếu đăng ký khám bệnh ngoại trú** | có | có | chỉ xem | chỉ xem | chỉ xem | có |
| **Ngoại trú** → **Người bệnh** | có | có | không | chỉ xem | chỉ xem | có |
| **Ngoại trú** → **Mẫu phiếu** | chỉ xem | chỉ xem | có | chỉ xem | chỉ xem | có |
| **Ngoại trú** → **Xuất dữ liệu** | không | có | không | có | không | có |
| **Ngoại trú** → **Báo cáo thống kê** | không | có | không | có | có | có |
| **Nội trú** → **Giấy cam kết nhập viện nội trú** (mục 2.17) | có, khi khoa dùng mẫu này | như cột bên trái | chỉ xem | chỉ xem | chỉ xem | có |
| **Báo cáo điều dưỡng** (mục 9) | chỉ Điều dưỡng: **Báo cáo của khoa** | không | không | không | không | có |
| **Trang thiết bị** (mục 13) | **Dashboard**, **Tài sản**, **Sửa chữa**, **Bảo trì định kỳ**, **Kiểm định, bảo hiểm**, **Điều chuyển** của khoa | như cột bên trái | không | không | không | có |
| **Chấm công, nghỉ phép** (mục 14, 15) | **Điểm danh**, **Công của tôi**, **Lịch trực**, **Đơn nghỉ phép của tôi** | thêm **Bảng chấm công**, **Duyệt nghỉ phép** (khoa mình); lập **Lịch trực** của khoa | **Điểm danh**, **Công của tôi**, **Lịch trực**, **Đơn nghỉ phép của tôi** | **Điểm danh**, **Công của tôi**, **Lịch trực**, **Đơn nghỉ phép của tôi** | **Điểm danh**, **Công của tôi**, **Lịch trực**, **Đơn nghỉ phép của tôi** | có |
| **Phòng họp** (mục 16) | **Cuộc họp của tôi**, **Lịch phòng họp**, **Điểm danh họp** | như cột bên trái | như cột bên trái | như cột bên trái | như cột bên trái | có |
| **Nhật ký hệ thống** | không | không | không | không | có | có |
| **Quản trị** | không | không | không | không | chỉ **Người dùng** (xem) | có |
| **Hỗ trợ** (mục 1.7) | có | có | có | có | có | có |

Vai trò **Phòng Điều dưỡng** thấy **Tổng quan** và **Báo cáo điều dưỡng** → **Dashboard** (bảng tổng hợp hằng ngày nằm trong Dashboard, mục 9.2), **Ủy quyền báo cáo**.

Vai trò **Phòng CNTT (thiết bị)**, **Kỹ thuật viên CNTT**, **Phòng VT-TBYT (thiết bị y tế)**, **Kỹ thuật viên thiết bị y tế**, **Phòng HCQT (tài sản)**, **Nhân viên kỹ thuật HCQT**, **Lãnh đạo (trang thiết bị)** thấy **Trang thiết bị** (mục 13). Máy đã cài trước khi có phân hệ thiết bị: các vai trò cũ giữ nguyên quyền, quản trị thêm quyền thiết bị cho vai trò của khoa ở *Vai trò và quyền* (mục 8.3) thì khoa mới thấy menu **Trang thiết bị**.

Vai trò **Phòng TCCB (nghỉ phép)**, **Giám đốc (nghỉ phép)** thấy **Chấm công, nghỉ phép** → **Đơn nghỉ phép của tôi**, **Duyệt nghỉ phép**, **Phép năm** (mục 14); vai trò **Phòng Điều dưỡng** thấy thêm **Duyệt nghỉ phép** (đơn của điều dưỡng trưởng, kỹ thuật viên trưởng). Vai trò **Người chấm công khoa/phòng** thấy **Công của tôi**, **Bảng chấm công** (khoa mình); vai trò **Phòng TCCB (chấm công)** thấy **Công của tôi**, **Bảng chấm công**, **Theo dõi điểm danh**, **Tổng hợp chấm công**, **Danh mục chấm công**, **Đơn nghỉ phép của tôi** (mục 15); vai trò **Ban Giám đốc (chấm công)** thấy **Điểm danh**, **Công của tôi**, **Lịch trực**, **Theo dõi điểm danh** (chỉ thẻ Dashboard: toàn viện và từng khoa/phòng, mục 15.7), **Đơn nghỉ phép của tôi**. Máy đã cài trước khi có nghỉ phép, chấm công: các vai trò cũ giữ nguyên quyền, quản trị thêm quyền nghỉ phép, chấm công ở *Vai trò và quyền* (mục 8.3) thì nhân viên mới thấy các mục này. Vai trò **Người lập lịch trực khoa/phòng** thấy **Lịch trực** (lập lịch của khoa mình), **Điểm danh**, **Công của tôi**; vai trò **Phòng KHTH (lịch trực)** thấy **Lịch trực** (duyệt lịch mọi khoa, lịch trực toàn viện, đổi trực) và các mục của nhân viên (mục 15.9). Máy đã cài trước khi có lịch trực: vai trò **Trưởng khoa** giữ nguyên quyền, quản trị thêm quyền `duty.plan` ở *Vai trò và quyền* thì trưởng khoa mới lập được lịch trực. Mục **Làm thêm giờ** (mục 15.10): người chấm công, Trưởng khoa lập đề nghị; Trưởng khoa duyệt; Phòng TCCB, Ban Giám đốc xem bảng tổng hợp. Máy đã cài trước khi có làm thêm giờ: quản trị thêm quyền `overtime.approve` cho vai trò **Trưởng khoa**, `overtime.director` cho vai trò **Ban Giám đốc (chấm công)** ở *Vai trò và quyền* thì mới duyệt được.

Vai trò **Phòng HCQT (phòng họp)** thấy thêm **Phòng họp** → **Duyệt đặt phòng**, **Phòng họp và nhóm mời** (mục 16). Máy đã cài trước khi có phòng họp: các vai trò cũ giữ nguyên quyền, quản trị thêm quyền `meetings.use` cho các vai trò nhân viên ở *Vai trò và quyền* (mục 8.3) thì nhân viên mới thấy menu **Phòng họp**.

Có việc cần chú ý thì mục menu có **số màu đỏ** bên phải: **Cuộc họp của tôi** đếm lời mời chưa trả lời, đề nghị cử người thay chờ bạn duyệt, phòng không được duyệt, cuộc họp có thay đổi chưa xem; **Duyệt đặt phòng** đếm đặt phòng chờ duyệt. Nhóm **Phòng họp** cộng số của các mục con nên nhóm đang đóng vẫn thấy.

Quản trị hệ thống có thể đổi quyền của từng vai trò (mục 8.3), nên menu của bạn có thể khác bảng trên.

Trên điện thoại hoặc máy tính bảng, menu ẩn vào nút ☰ (**Mở menu**) ở góc trên bên trái. Bấm nút để mở menu (cùng kiểu xanh đậm, tài khoản và **Đăng xuất** ở cuối); chọn một mục thì menu tự đóng.

<img src="huong-dan-su-dung/05-menu-dien-thoai.png" alt="Menu trên điện thoại" width="300">

*Hình 1.5. Menu trên điện thoại: bấm ☰ ở góc trên bên trái, chọn mục cần mở. Bấm × hoặc chạm ra ngoài menu để đóng.*

**Watermark trên màn hình (quyết định 115).** Mọi trang có menu (và màn hình theo dõi kết quả nguy cấp tại khoa, mục 12.7) hiện mờ, nghiêng, lặp khắp màn hình dòng **Họ tên · tên đăng nhập** của người đang đăng nhập và ngày giờ hiện tại (tự cập nhật mỗi 30 giây). Nhờ vậy ảnh chụp hay ảnh quay màn hình luôn cho biết ai đang xem và lúc nào. Watermark nằm trên nội dung nhưng không cản thao tác: bấm, gõ, cuộn, chọn chữ như bình thường. Watermark không có khi in trang. Các màn hình sau không có watermark:

- trang **Đăng nhập** và **Đổi mật khẩu lần đầu** (chưa vào phần mềm);
- máy **kiosk** và trang người bệnh ký (người bệnh tự thao tác);
- màn hình hiện **mã QR** để quét: trạm điểm danh, màn hình phòng họp, trang chiếu mã điểm danh họp (watermark có thể làm khó quét mã);
- trang **in** (tem nhãn tài sản, biên bản in A4).

**Dòng "Phần mềm đã có bản mới"** (quyết định 154) hiện ở đầu trang khi bệnh viện vừa cài bản mới mà máy của bạn còn chạy bản cũ. **Lưu việc đang làm**, rồi bấm **Tải lại**. Phần mềm không tự tải lại để khỏi mất phần bạn đang nhập.

### 1.4. Trang Tổng quan

Trang **Tổng quan** mở ra ngay sau khi đăng nhập. Muốn quay lại trang này, bấm **Tổng quan** trên menu hoặc bấm tên phần mềm ở góc trên bên trái.

![Trang Tổng quan gom số liệu các chức năng](huong-dan-su-dung/06-tong-quan.png)

*Hình 1.6. Trang Tổng quan (số liệu giả lập) của tài khoản có nhiều quyền: mỗi chức năng một thẻ số liệu; bên dưới là bảng **Chờ tôi xác nhận**, **Phiếu tôi lập chưa hoàn tất**, **Trạng thái hệ thống** và biểu đồ 14 ngày.*

Trang có:

- **Thẻ số liệu của từng chức năng**: tài khoản được cấp quyền chức năng nào thì có thẻ của chức năng đó, không có quyền thì không hiện. Số liệu theo đúng phạm vi bạn xem được ở trang của chức năng (khoa của bạn, hoặc cả bệnh viện với vai trò toàn viện), tự làm mới mỗi phút. Số màu nâu cam là việc cần chú ý. Bấm **Xem** ở góc thẻ để mở trang của chức năng. Thẻ nào báo lỗi thì các thẻ khác vẫn dùng bình thường.

  | Thẻ | Số liệu |
  |---|---|
  | Phiếu đăng ký khám bệnh ngoại trú | Phiếu nháp, chờ ký, hoàn tất hôm nay, thu hồi 30 ngày qua |
  | Giấy cam kết nhập viện nội trú (khoa dùng mẫu này) | Phiếu nháp, chờ ký, hoàn tất hôm nay, thu hồi 30 ngày qua |
  | Nhận định ban đầu | Phiếu nháp, phiếu lập hôm nay, trong đó đã hoàn tất |
  | Duyệt thời gian ký (Trưởng khoa, Phòng KHTH) | Đề xuất chờ tôi duyệt, đang chờ duyệt |
  | Đẩy lên HIS (người có quyền gửi, khi bệnh viện dùng chức năng này) | Phiếu ký hôm nay: đã lên HIS, đang chờ, lỗi, chưa đủ điều kiện; bản cần gỡ trên HIS mọi ngày. Bấm vào số để mở đúng các phiếu đó |
  | Gửi mẫu CLS (nhân viên bệnh viện) | Chờ nhận mẫu, quá hạn nhận mẫu, phiếu lập hôm nay |
  | Báo cáo điều dưỡng | Phòng Điều dưỡng: số khoa đã gửi hôm nay, số NB hiện tại, số khoa có nội dung không ổn. Người lập báo cáo: khoa mình đã gửi hôm nay chưa |
  | Nội kiểm đường huyết | Tháng này: ngày đã ghi trên ngày phải ghi, ngày không đạt, không đạt chưa chạy lại, ngày chờ xem xét |
  | Kết quả nguy cấp | Khoa nhận, QLCL: chờ khoa xác nhận nhận, chờ xử trí, đã báo hôm nay. Khoa báo: chưa báo khoa điều trị, quá hạn báo |
  | Trang thiết bị | Tài sản, phiếu sửa chữa đang mở, sửa chữa quá hạn, bảo trì quá hạn, kiểm định và bảo hiểm hết hạn |
  | Chấm công, nghỉ phép | Theo quyền: điểm danh hôm nay của khoa hoặc toàn viện, đơn nghỉ phép và làm thêm giờ chờ bạn duyệt, việc lịch trực chờ bạn, phép năm còn lại của bạn |
  | Phòng họp | Cuộc họp hôm nay, lời mời chưa trả lời, việc sau họp cần làm; Phòng HCQT có thêm đặt phòng chờ duyệt |
  | Trình ký văn bản | Hồ sơ chờ bạn xử lý |

- **Ngoại trú: thời gian thực hiện phiếu** (quyết định 180): chọn loại phiếu (đăng ký khám bệnh, nhận định của điều dưỡng, của bác sĩ) và **Hôm nay**, **7 ngày** hoặc **30 ngày**. Bạn chỉ thấy loại phiếu và khoa mình có quyền xem.
  - **Số phiếu qua từng mốc**: bao nhiêu phiếu đã qua mốc, bao nhiêu phiếu đang chờ, thường mất bao lâu từ mốc trước (một nửa số phiếu nhanh hơn, một nửa chậm hơn). Ô cuối là thời gian từ tiếp nhận đến hoàn tất và số phiếu quá hạn ký (mục 1.13).
  - **Theo giờ trong ngày**: số phiếu lập và ký hoàn tất ở từng giờ.
  - **Mốc thời gian từng phiếu**: 10 phiếu mới nhất, bấm số phiếu để mở. Phiếu đăng ký ghi *Chưa gắn lượt* đến khi nhân viên chọn lượt tiếp nhận và ký hoàn tất.
- **Chờ tôi xác nhận**: bảng các phiếu người bệnh đã ký và **bước xác nhận đang chờ thuộc vai trò của bạn** (bước giữa hoặc bước cuối), gồm số phiếu, người bệnh, mẫu phiếu, lúc người bệnh ký; tài khoản làm ở nhiều khoa có thêm cột **Khoa**. Tên mẫu dài được rút gọn bằng dấu "…", di chuột vào để xem đủ. Phiếu còn chờ một bước trước của vai trò khác chưa hiện ở đây; phiếu bạn đã xác nhận một bước cũng không hiện nữa (mỗi bước một người khác nhau). Bấm số phiếu để mở.
- **Phiếu tôi lập chưa hoàn tất**: phiếu bạn lập còn ở trạng thái nháp hoặc chờ ký. Nhiều phiếu hơn số đang hiện thì bấm **Xem tất cả** để mở danh sách phiếu; khoa dùng giấy cam kết nhập viện thì có hai liên kết **Ngoại trú** và **Nội trú**, mỗi liên kết mở một danh sách.
- **Trạng thái hệ thống**: **Máy chủ đang hoạt động** nghĩa là phần mềm kết nối bình thường.
- Dải nhắc **tài khoản HIS**: hiện khi phiếu bạn đã ký đang chờ bạn liên kết để lên HIS. Bấm **Liên kết ngay** (mục 1.5).
- Dải nhắc **Phòng họp** (khi có việc): số cuộc họp hôm nay, lời mời chưa trả lời, đề nghị cử người thay chờ bạn duyệt, cuộc họp không được duyệt phòng, cuộc họp có thay đổi; Phòng HCQT thấy thêm số đặt phòng chờ duyệt. Bấm **Cuộc họp của tôi** hoặc **Duyệt đặt phòng** ở cuối dải để mở (mục 16).
- **Phiếu lập và hoàn tất – 14 ngày gần nhất**: số phiếu lập (cột xanh dương) và số phiếu hoàn tất (cột cam) mỗi ngày; tổng của 14 ngày ghi ở góc phải. Di chuột vào cột để xem số.

### 1.5. Tài khoản của tôi và chữ ký mẫu

Bấm vào tên của bạn ở cuối menu bên trái, chọn **Tài khoản của tôi**. Trang có năm phần:

- **Thông tin tài khoản**: họ tên, tên đăng nhập, chức danh, khoa/phòng chính (và các khoa/phòng khác nếu bạn làm ở nhiều khoa), vai trò.
- **Hình đại diện**: hình vẽ hiện cạnh tên bạn (xem cuối mục này).
- **Chữ ký mẫu**: chữ ký của bạn, dùng khi ký xác nhận phiếu.
- **Thông báo trên điện thoại**: bật thông báo có chuông, chọn loại nhận (mục 1.9).
- **Đổi mật khẩu**: đổi mật khẩu như mục 1.2.

Người ký phiếu và người có quyền đẩy PDF lên HIS có thêm phần **Tài khoản HIS** khi bệnh viện dùng chức năng này (xem cuối mục này).

![Trang Tài khoản của tôi](huong-dan-su-dung/07-tai-khoan-cua-toi.png)

*Hình 1.7. Trang **Tài khoản của tôi**. Phần **Chữ ký mẫu** ở bên phải.*

Ký chữ ký mẫu (nên làm một lần trước khi bắt đầu xác nhận phiếu):

1. Trong phần **Chữ ký mẫu**, bấm **Ký chữ ký mẫu** (đã có chữ ký mẫu thì nút là **Ký lại chữ ký mẫu**).
2. Ký vào khung bằng ngón tay, bút cảm ứng hoặc chuột, như khi ký giấy tờ thường ngày. Ký hỏng thì bấm **Ký lại**.
3. Bấm **Lưu chữ ký mẫu**.

<img src="huong-dan-su-dung/08-ky-chu-ky-mau.png" alt="Hộp ký chữ ký mẫu" width="560">

*Hình 1.8. Ký chữ ký mẫu rồi bấm **Lưu chữ ký mẫu**.*

Hoặc tải ảnh chụp chữ ký (nhanh hơn nếu vẽ bằng chuột khó):

1. Ký bằng bút bi xanh hoặc đen lên một tờ giấy trắng. Chụp thẳng, đủ sáng, chữ ký chiếm phần lớn ảnh (hoặc scan).
2. Trong phần **Chữ ký mẫu**, bấm **Tải ảnh chữ ký**, rồi **Chọn ảnh** (JPG, PNG hoặc WebP, tối đa 15 MB). Trên điện thoại có thể chụp ngay.
3. Phần mềm tự xóa nền giấy (kể cả chỗ bị bóng), cắt sát chữ ký và cho xem trước bằng mực xanh như khi in. Nền còn vết bẩn thì kéo **Độ đậm nét** sang trái; nét bị đứt hoặc mờ thì kéo sang phải. Ảnh bị nằm ngang thì bấm **Xoay ảnh**.
4. Bấm **Lưu chữ ký mẫu**.

<img src="huong-dan-su-dung/08b-tai-anh-chu-ky.png" alt="Hộp tải ảnh chữ ký" width="560">

*Hình 1.8b. Tải ảnh chữ ký: xem trước đã xóa nền, chỉnh độ đậm rồi bấm **Lưu chữ ký mẫu**.*

Chỉ tải ảnh chữ ký của chính bạn: chữ ký mẫu là chữ ký của tài khoản đang đăng nhập. Ảnh gốc không gửi lên máy chủ, chỉ gửi ảnh chữ ký đã xử lý; máy chủ kiểm tra lại như chữ ký vẽ trong khung. Ảnh tải lên thay chữ ký mẫu cũ (vẽ hay ảnh đều thay được nhau).

Khi đã có chữ ký mẫu (vẽ hay tải ảnh), mỗi lần ký xác nhận phiếu bạn chỉ cần bấm nút xác nhận, không phải ký lại (xem mục 2.10). Muốn bỏ chữ ký mẫu, bấm **Xóa** rồi xác nhận. Phiếu đã ký giữ nguyên chữ ký đã ký.

**Hình đại diện** (quyết định 157, không bắt buộc): trong phần **Hình đại diện**, bấm **Chọn hình**, rồi bấm một trong 70 hình vẽ: nhân viên y tế (bác sĩ, điều dưỡng, kỹ thuật viên, dược sĩ, cấp cứu, tiếp đón, chăm sóc khách hàng, CNTT, bảo vệ, hộ lý, hành chính), nam, nữ, 12 con giáp, thú vui. Phần mềm lưu ngay. Muốn đổi thì bấm **Đổi hình**; muốn bỏ thì bấm **Dùng chữ viết tắt**.

<img src="huong-dan-su-dung/hinh-dai-dien.png" alt="Hộp chọn hình đại diện trên điện thoại" width="300">

*Hình 1.8c. Bấm một hình vẽ để chọn.*

Hình hiện ở Trao đổi nội bộ (danh sách trò chuyện, tìm người, người đang trực, tin trong nhóm) và cuối menu. Máy của người khác đang mở sẵn phần mềm thấy hình mới sau vài phút. Chưa chọn thì hiện chữ viết tắt của tên, mỗi người một màu.

Phần mềm chỉ có hình vẽ sẵn, **không tải lên, không chụp ảnh người thật** để tránh lưu dữ liệu cá nhân nhạy cảm.

**Tài khoản HIS** (quyết định 196, 206). Khi bệnh viện bật tự gửi, phiếu ngoại trú bạn ký hoàn tất tự lên HIS và đứng tên bạn, nên mỗi người ký liên kết tài khoản HIS của mình **một lần**. Chưa bật thì người có quyền gửi phải gửi tay, đứng tên người đó; người gửi cũng liên kết một lần.

1. Trong phần **Tài khoản HIS**, bấm **Liên kết tài khoản HIS**. Khi có phiếu bạn đã ký đang chờ liên kết, trang phiếu cũng có nút này, trang Tổng quan có liên kết **Liên kết ngay**.
2. Nhập tài khoản, mật khẩu HIS của chính bạn, bấm **Liên kết**. HIS kiểm tra tài khoản. Phần mềm chỉ giữ mã và tên nhân viên, **không lưu mật khẩu**.

Báo *"HIS báo sai tài khoản hoặc mật khẩu."* thì nhập lại; chắc chắn đúng mà vẫn báo thì hỏi phòng CNTT, có thể tài khoản HIS đang bị khóa. Báo *"Không xác thực được với HIS (…)"* thì mật khẩu không có lỗi: gửi câu trong ngoặc cho phòng CNTT.

**Phiếu đã lên HIS chưa?** Mở phiếu, xem dòng ngay dưới khung thông tin phiếu: *Chờ gửi lên HIS, dự kiến từ …*, *Đã lên HIS lúc …*, *Chưa gửi lên HIS* (phải có người gửi tay), hoặc vì sao chưa gửi được. Không có dòng này là bệnh viện chưa dùng chức năng. HIS tạm ngưng không ảnh hưởng việc ký: phiếu đang chờ tự gửi thì HIS chạy lại sẽ tự lên.

### 1.6. Đăng xuất

Bấm nút **Đăng xuất** (hình cửa ra) cạnh tên của bạn ở cuối menu bên trái. Hoặc bấm vào tên của bạn rồi chọn **Đăng xuất**.

Máy dùng chung (ví dụ điện thoại ký phiếu của khoa): đăng xuất khi đổi ca để người sau đăng nhập bằng tài khoản của mình.

<a id="ho-tro"></a>

### 1.7. Hỗ trợ: hướng dẫn sử dụng ngay trong phần mềm

Hướng dẫn này có sẵn trong phần mềm, không cần mở tài liệu riêng (quyết định 79). Bấm menu **Hỗ trợ** (cuối menu, dưới nhãn **HỆ THỐNG**; trên điện thoại bấm ☰ trước) để mở trang Hỗ trợ, rồi chọn phần ở mục lục hoặc gõ từ khóa vào ô tìm. Đang nhập dở ở một trang thì **lưu trước**, hoặc mở phần mềm ở một thẻ khác của trình duyệt để xem hướng dẫn: chuyển trang có thể mất dữ liệu chưa lưu.

Trang Hỗ trợ chỉ hiện **phần, mục hướng dẫn của tính năng tài khoản của bạn được cấp quyền** (quyết định 122), giống menu bên trái:

- Phần giới thiệu, phần 1 (Phần chung) và phần 20 (Câu hỏi thường gặp) mọi tài khoản của bệnh viện đều đọc được, kể cả tài khoản chưa được gán vai trò công việc nào. Tài khoản đơn vị gửi mẫu (người ngoài bệnh viện) chỉ đọc phần 18. Các phần khác chỉ hiện khi bạn được dùng tính năng của phần đó: không có quyền quản trị thì không thấy phần 8 Quản trị hệ thống.
- Trong phần được đọc, mục của trang quản lý, danh mục, cấu hình chỉ hiện với người được dùng trang đó: nhân viên thấy mục 15.1 Công của tôi, không thấy mục 15.4 Danh mục chấm công của Phòng TCCB.
- Mục lục, ô tìm, nút **Phần trước**, **Phần sau** chỉ có các phần, mục này. Mục lục ở đầu hướng dẫn giữ đúng số phần (ví dụ 1, 2, 3, 4, 5, 10…). Tên mục chưa được đọc nhắc trong một dòng của mục lục là chữ thường, không bấm được.
- Mở địa chỉ một mục của tính năng chưa được cấp quyền (ví dụ đồng nghiệp gửi), trang báo **Bạn chưa được cấp quyền xem mục …** và mở phần giới thiệu.
- Cần dùng tính năng khác thì nhờ quản trị hệ thống cấp quyền. Quyền mới có hiệu lực khi phiên đăng nhập được làm mới (tối đa 15 phút) hoặc đăng nhập lại; khi đó trang Hỗ trợ hiện thêm hướng dẫn của tính năng đó.

![Trang Hỗ trợ mở đúng mục 2.14 Danh sách phiếu](huong-dan-su-dung/ht-02-trang-ho-tro.png)

*Hình 1.9. Trang **Hỗ trợ**: bên trái là ô tìm và mục lục (phần đang xem mở các mục con, mục đang xem có nền xanh nhạt); bên phải là nội dung.*

Trên trang Hỗ trợ:

1. **Đọc theo mục lục**: bấm tên phần ở cột bên trái. Mỗi lần trang hiện một phần; phần đang xem mở các mục con, bấm mục con để đi thẳng tới mục đó. Cuối mỗi phần có nút **Phần trước**, **Phần sau**.
2. **Tìm**: gõ vào ô **Tìm trong hướng dẫn**, gõ không dấu cũng được (gõ `ky tren dien thoai` vẫn ra *Ký trên điện thoại*). Cột bên trái đổi thành danh sách các mục có đủ các từ đã gõ: mục có các từ ngay ở tên mục đứng trước; dưới tên mục là đoạn chữ trích trong mục. Bấm vào mục để mở. Bấm dấu × ở cuối ô tìm để về mục lục.
3. **Xem ảnh lớn**: bấm vào ảnh minh họa. Cửa sổ xem ảnh có nút phóng to, thu nhỏ, xoay và mũi tên sang ảnh khác cùng nhóm; bấm × hoặc nhấn Esc để đóng.
4. **Gửi đúng mục cho đồng nghiệp**: địa chỉ trang Hỗ trợ có số mục, ví dụ `<địa chỉ phần mềm>/ho-tro?muc=2.14`. Chép địa chỉ gửi đồng nghiệp, họ mở ra (sau khi đăng nhập) là đúng mục đó.

<img src="huong-dan-su-dung/ht-03-tim-kiem.png" alt="Kết quả tìm trong hướng dẫn" width="300">

*Hình 1.10. Tìm "ky tren dien thoai" (không dấu): các mục có từ ở tên mục đứng trước, dưới mỗi mục là đoạn chữ trích.*

Trên điện thoại, mục lục ở trên, nội dung ở dưới; chọn một phần thì trang tự cuộn xuống nội dung.

<img src="huong-dan-su-dung/ht-05-dien-thoai-muc.png" alt="Trang Hỗ trợ trên điện thoại" width="300">

*Hình 1.11. Trang Hỗ trợ trên điện thoại, đang mở mục 2.1 Tìm người bệnh.*

Lưu ý:

- Hướng dẫn đi kèm bản cài phần mềm: cài bản mới thì hướng dẫn cũng mới theo, đúng với bản đang dùng.
- Ai đăng nhập cũng mở được **Hỗ trợ**, không cần quyền riêng. Tài khoản kiosk và tài khoản màn hình theo dõi (TV) chỉ dùng màn hình riêng của mình nên không có.
- Trang Hỗ trợ báo **Bản cài này chưa kèm hướng dẫn sử dụng**: báo phòng CNTT cài lại gói cài đầy đủ.

<a id="cai-dien-thoai"></a>

### 1.8. Cài phần mềm lên màn hình chính điện thoại

Phần mềm cài được lên màn hình chính của điện thoại như một ứng dụng (quyết định 97). Sau khi cài, điện thoại có biểu tượng chữ thập xanh ngọc tên **BTH-DOP**; bấm vào là mở thẳng phần mềm, toàn màn hình, không có thanh địa chỉ của trình duyệt. Không cần tải từ App Store hay Google Play. Phần mềm cài bản mới trên máy chủ thì ứng dụng trên điện thoại cũng mới theo, không phải cài lại.

Điện thoại đã cài trước khi đổi tên (quyết định 121) có thể vẫn ghi tên cũ **Phiếu đồng thuận** dưới biểu tượng: vẫn mở đúng phần mềm, **không cần cài lại**. Android thường tự đổi tên sau khi mở ứng dụng (điện thoại có thể hỏi trước khi đổi). iPhone không tự đổi tên; muốn có tên mới thì xóa biểu tượng rồi thêm lại, nhưng sau đó phải đăng nhập lại, bật lại thông báo (mục 1.9) và đăng ký lại điện thoại điểm danh rồi chờ Phòng TCCB duyệt (mục 15), nên chỉ làm khi thật cần.

**iPhone (Safari):**

1. Mở **Safari** (không dùng Chrome hay Zalo trên iPhone), vào địa chỉ phần mềm `<địa chỉ phần mềm>`.
2. Bấm nút **Chia sẻ** (ô vuông có mũi tên lên) ở thanh dưới.
3. Kéo xuống, chọn **Thêm vào MH chính** (*Add to Home Screen*), rồi bấm **Thêm**.
4. Mở phần mềm từ biểu tượng mới trên màn hình chính và **đăng nhập lại một lần**: trên iPhone, ứng dụng ở màn hình chính có bộ nhớ riêng, không dùng chung với Safari.

**Android (Chrome):**

1. Mở **Chrome**, vào địa chỉ phần mềm.
2. Bấm nút **⋮** (góc phải trên), chọn **Cài đặt ứng dụng** (*Install app*) hoặc **Thêm vào màn hình chính**, rồi bấm **Cài đặt**.
3. Mở phần mềm từ biểu tượng mới. Thường không phải đăng nhập lại.

Lưu ý:

- **Điểm danh trên iPhone:** điện thoại điểm danh đăng ký trong Safari thì ứng dụng ở màn hình chính chưa nhận ra (bộ nhớ riêng). Mở **Chấm công, nghỉ phép → Điểm danh** trong ứng dụng, bấm **Đăng ký điện thoại này** rồi chờ Phòng TCCB duyệt lại (mục 15). Từ đó điểm danh bằng ứng dụng, không điểm danh bằng Safari nữa. Android không phải đăng ký lại.
- Ứng dụng chỉ chạy khi có mạng: phần mềm không lưu dữ liệu trên điện thoại để dùng khi mất mạng.
- Điện thoại dùng chung của khoa vẫn đăng xuất khi đổi ca (mục 1.6).
- Không thấy mục **Cài đặt ứng dụng** trên Android: kiểm tra địa chỉ phần mềm bắt đầu bằng `https://`. Vẫn không thấy thì dùng **Thêm vào màn hình chính**.
- Gỡ: nhấn giữ biểu tượng trên màn hình chính, chọn **Xóa ứng dụng** (iPhone) hoặc **Gỡ cài đặt** (Android). Dữ liệu trên máy chủ không mất.

### 1.9. Thông báo trên điện thoại (chuông, rung)

Phần mềm gửi thông báo về điện thoại, máy tính của bạn kể cả khi đang không mở phần mềm (quyết định 98). Điện thoại **kêu chuông và rung** theo âm thanh thông báo của máy; bấm vào thông báo là mở đúng màn hình cần làm. Mỗi người tự bật trên máy của mình và chọn loại muốn nhận:

| Loại | Khi nào có thông báo |
|---|---|
| **Kết quả nguy cấp** (luôn nhận) | Khoa có kết quả nguy cấp mới; người báo biết khoa nhận đã trả lại. Rung dài, thông báo nằm lại trên màn hình đến khi bấm |
| **Phòng họp** | Lời mời họp, đổi giờ, hủy họp; đặt phòng chờ duyệt (Phòng HCQT), kết quả duyệt, thu hồi phòng; biên bản chờ duyệt, cần sửa, đã duyệt |
| **Nghỉ phép, làm thêm giờ, đổi trực** | Đơn chờ bạn duyệt; kết quả duyệt đơn của bạn; đề nghị đổi trực gửi tới bạn |
| **Trình ký văn bản, việc sau họp** | Việc soạn được giao, hồ sơ chờ bạn ký, hồ sơ bị trả lại, đã ký duyệt, chờ ban hành (văn thư), đã ban hành; việc mới giao sau họp. Người nhận báo lỗi đẩy lên HIS (mục 8.5): phiếu lỗi, phiếu chưa lên HIS, bản cần gỡ |
| **Tin nhắn Trao đổi nội bộ** | Mỗi tin mới, kể cả khi còn tin chưa đọc (trừ khi bạn đang mở đúng cuộc trò chuyện đó, hoặc đang bật Không làm phiền: khi đó chỉ báo tin ưu tiên). Thông báo chỉ ghi "Bạn có tin nhắn mới", không có nội dung |

Thông báo **không có tên, mã người bệnh**; họp kín không hiện tên cuộc họp; trình ký chỉ ghi mã hồ sơ (TK-năm-số). Bạn tự thao tác thì không nhận thông báo của chính thao tác đó.

**Bật thông báo:**

1. **iPhone, iPad:** cài phần mềm lên màn hình chính trước (mục 1.8) và mở phần mềm **từ biểu tượng trên màn hình chính** (cần iOS 16.4 trở lên). Mở bằng Safari thường thì không bật được. Android, máy tính: dùng Chrome, Edge hoặc Firefox như bình thường.
2. Bấm vào tên của bạn ở cuối menu bên trái (trên điện thoại: mở menu ☰) → **Tài khoản của tôi**, tìm thẻ **Thông báo trên điện thoại**.
3. Chọn loại muốn nhận (Kết quả nguy cấp luôn chọn, không bỏ được).
4. Bấm **Bật thông báo trên máy này**, trình duyệt hỏi thì chọn **Cho phép**.
5. Bấm **Gửi thử**: trong ít giây điện thoại kêu chuông và hiện thông báo **Thông báo thử**.

Đổi loại thông báo: đánh dấu hoặc bỏ dấu, phần mềm lưu ngay cho máy này. Dùng nhiều máy (điện thoại và máy tính): bật trên từng máy; danh sách **Các máy đã bật** cho biết các máy đang nhận, bấm biểu tượng thùng rác để gỡ máy không dùng nữa (ví dụ điện thoại cũ).

Lưu ý:

- **Số trên biểu tượng phần mềm** ở màn hình chính là số tin Trao đổi nội bộ chưa đọc (quyết định 150); đọc hết trên điện thoại thì số mất. Đọc trên máy tính thì số trên điện thoại cập nhật khi mở phần mềm hoặc có tin mới. Cần đã cài lên màn hình chính và đã bật thông báo; iPhone cần iOS 16.4 trở lên. Điện thoại **Android**: trình duyệt không cho phần mềm đặt số, máy tự hiện số, dấu chấm hoặc không hiện gì tùy hãng; tin vẫn báo bình thường và số đúng nằm trên nút **Trao đổi**. iPhone vẫn không có số: kiểm tra **Cài đặt → Thông báo →** phần mềm, mục **Biểu tượng** đang bật; rồi vào **Tài khoản của tôi**, tắt và bật lại thông báo.
- **Không nghe chuông:** tắt chế độ im lặng, **Không làm phiền** / **Tập trung** của điện thoại; kiểm tra **Cài đặt → Thông báo** của điện thoại cho phép ứng dụng **BTH-DOP** (iPhone; điện thoại cài trước quyết định 121 có thể vẫn ghi **Phiếu đồng thuận**) hoặc Chrome (Android) phát âm thanh. Âm chuông là âm thông báo của điện thoại, phần mềm không đổi được.
- Đang mở phần mềm trên máy tính thì phần mềm cũng kêu chuông (sau khi bạn đã bấm chuột một lần trên trang).
- Trình duyệt báo **đang chặn thông báo**: mở cài đặt trang (biểu tượng ổ khóa cạnh địa chỉ) hoặc **Cài đặt → Thông báo** của điện thoại, cho phép lại rồi bấm **Bật thông báo**.
- **Đăng xuất** thì máy đó thôi nhận thông báo của tài khoản vừa đăng xuất. Điện thoại dùng chung của khoa: người đăng nhập sau bật lại cho mình.
- Thẻ báo **Máy chủ chưa bật thông báo đẩy**: báo phòng CNTT (tài liệu triển khai, mục 5.46).

### 1.10. Dùng phần mềm từ ngoài bệnh viện

Bệnh viện có thể giới hạn: **nhân viên chỉ dùng được phần mềm trên máy tính, điện thoại kết nối mạng của bệnh viện** (kể cả Wi-Fi nội bộ), còn người được giao (lãnh đạo, quản lý theo dõi, giám sát) dùng được cả từ ngoài bệnh viện (quyết định 80). Quản trị hệ thống bật giới hạn và chọn người được dùng từ ngoài (mục 8.8). Người bệnh ký trên điện thoại riêng qua mã QR (mục 3.1) không bị giới hạn.

**Tài khoản không được dùng từ ngoài thấy gì:**

- Đăng nhập từ ngoài mạng bệnh viện: trang đăng nhập báo **Đang ở ngoài mạng của bệnh viện**. Sai mật khẩu từ ngoài cũng nhận đúng câu này, để người dò mật khẩu từ Internet không biết tài khoản nào có thật; lần thử từ ngoài không làm khóa tài khoản.
- Đang dùng trong bệnh viện rồi mang máy ra ngoài: ở thao tác kế tiếp, phần mềm đóng phiên, về trang đăng nhập và báo lý do. Vào lại mạng bệnh viện, đăng nhập lại là làm tiếp đúng trang đang mở.

<img src="huong-dan-su-dung/ta-02-dang-nhap-ngoai-mang.png" alt="Đăng nhập từ ngoài mạng bệnh viện bị từ chối" width="300"> <img src="huong-dan-su-dung/ta-03-ra-ngoai-mang.png" alt="Mang máy ra ngoài mạng bệnh viện" width="300">

*Hình 1.12. Trái: điều dưỡng (giả lập) đăng nhập trên điện thoại dùng 4G. Phải: máy đang dùng bị mang ra ngoài mạng bệnh viện.*

**Xin dùng từ ngoài cho một máy, có thời hạn (quyết định 92).** Người không có vai trò **Truy cập từ ngoài bệnh viện** nhưng cần dùng từ ngoài một đợt (trực từ xa, đi công tác) gửi yêu cầu ngay trên trang đăng nhập:

1. Ở khung **Đang ở ngoài mạng của bệnh viện**, bấm **Gửi yêu cầu dùng từ ngoài**.
2. Kiểm tra **Tên đăng nhập**, **Mật khẩu** (phần mềm điền sẵn theo ô đã nhập), ghi **Lý do cần dùng từ ngoài**, bấm **Gửi yêu cầu**.
3. Phần mềm tự gửi **địa chỉ máy đang dùng** tới quản trị hệ thống và hiện địa chỉ đó. Người gửi không phải tự tìm hay nhập địa chỉ.
4. Chờ quản trị duyệt (nên gọi điện báo quản trị), rồi đăng nhập lại **trên chính máy và mạng đó**.

<img src="huong-dan-su-dung/ta-05-gui-yeu-cau.png" alt="Gửi yêu cầu dùng từ ngoài ở trang đăng nhập" width="300"> <img src="huong-dan-su-dung/ta-06-da-gui-yeu-cau.png" alt="Đã gửi yêu cầu, hiện địa chỉ máy" width="300">

*Hình 1.13. Trái: điều dưỡng (giả lập) gửi yêu cầu trên điện thoại dùng 4G. Phải: phần mềm báo đã gửi kèm địa chỉ máy.*

Sau khi quản trị duyệt: **đúng tài khoản của bạn** dùng được trên **đúng địa chỉ máy đã gửi**, tới hết thời hạn quản trị chọn (từ 8 giờ tới 30 ngày). Mạng di động (4G), Wi-Fi nhà riêng có thể đổi địa chỉ: bị chặn lại thì gửi yêu cầu mới. Phần mềm trả lời như nhau dù tên đăng nhập, mật khẩu đúng hay sai; gửi sai mật khẩu ở đây không làm khóa tài khoản. Địa chỉ được duyệt không thành mạng của bệnh viện: không điểm danh được từ đó. Cần dùng từ ngoài thường xuyên thì đề nghị quản trị gán vai trò **Truy cập từ ngoài bệnh viện**.

### 1.11. Nhập bằng giọng nói (tiếng Việt)

Khi quản trị đã bật (mục **Cấu hình hệ thống**), bạn đọc tiếng Việt để điền vào các ô nhập chữ thay cho gõ phím (quyết định 136).

1. Đặt con trỏ vào ô muốn nhập (ô ghi chú, hướng xử trí, nội dung…). Nút **micro** tròn hiện ở góc dưới bên phải màn hình.
2. Bấm nút micro. Lần đầu trình duyệt hỏi quyền dùng micro: chọn **Cho phép**. Nút chuyển màu đỏ là đang nghe.
3. Đọc rõ, từng câu. Hết mỗi câu, chữ được điền vào **vị trí con trỏ** của ô; phần mềm nghe tiếp câu sau.
4. Bấm nút lần nữa để dừng. Bấm sang ô khác, hoặc im lặng một lúc, phần mềm cũng tự dừng.
5. **Đọc lại và sửa** trước khi lưu: tên thuốc, thuật ngữ, số liệu có thể bị nhận sai.

Phần mềm **tự kiểm tra máy đang dùng**. Nút micro bị khóa (màu xám, có dấu gạch) thì đưa chuột hoặc chạm vào nút để xem lý do:

| Lý do | Cách xử lý |
|---|---|
| Không tìm thấy micro trên máy này | Cắm micro hoặc tai nghe có micro; nút tự dùng được, không phải tải lại trang |
| Trình duyệt đang chặn micro | Bấm biểu tượng ổ khóa cạnh địa chỉ trang, cho phép **Micro**, rồi tải lại trang |
| Trình duyệt này không nhận giọng nói | Dùng Chrome, Edge hoặc Safari (Firefox chưa có) |
| Máy chủ web chưa cho phép dùng micro | Báo phòng CNTT (tài liệu triển khai, mục 5.60) |

Lưu ý:

- Nút micro không hiện ở ô mật khẩu, ô số, ô ngày, ô chọn trong danh sách, và không có ở kiosk người bệnh.
- Việc nhận giọng nói do **trình duyệt** làm, thường qua dịch vụ của hãng trình duyệt (Google, Apple, Microsoft), nên máy cần Internet. Phần mềm không ghi âm, không lưu âm thanh. **Hạn chế đọc họ tên, mã người bệnh**; các thông tin đó nên gõ tay hoặc lấy từ HIS.
- Không thấy nút micro ở ô nào cả: quản trị chưa bật, hoặc vừa bật thì tải lại trang.
- Trên điện thoại, nút micro của **bàn phím** vẫn dùng được như trước, không phụ thuộc chức năng này.

<a id="chat"></a>

### 1.12. Trao đổi nội bộ

Khi quản trị đã bật (mục **Cấu hình hệ thống**), nút **Trao đổi nội bộ** (trên điện thoại ghi là **Trao đổi**) hiện ở góc trên bên phải mọi trang, nền tím, kèm số tin chưa đọc (quyết định 145). Có tin ưu tiên chưa đọc thì nút chuyển nền đỏ. Chỉ nhân viên bệnh viện dùng được; tài khoản đơn vị gửi mẫu, kiosk và màn hình treo không có.

> **Không gửi tên, mã hay hình hồ sơ của người bệnh.** Việc khẩn cấp thì gọi điện; kết quả nguy cấp vẫn báo theo quy trình ở mục Kết quả nguy cấp. Trao đổi nội bộ không thay thế hai việc này.

**Nhắn tin.** Bấm **Trao đổi nội bộ**, chọn cuộc trò chuyện có sẵn, hoặc bấm **Nhắn tin mới** rồi tìm theo tên hay khoa/phòng. Gõ tin, bấm **Gửi** (trên máy tính: Enter để gửi, Shift+Enter để xuống dòng). Tin mới tự hiện, không cần tải lại trang.

- **Trả lời nhanh:** bấm một câu có sẵn phía trên ô nhập là gửi ngay.
- **Tin ưu tiên:** bấm nút **!** rồi gửi. Tin có viền đỏ, đứng đầu danh sách của người nhận, chuông nhắc lại mỗi 2 phút trong 20 phút tới khi đọc. Chỉ dùng khi thật cần. Điện thoại chỉ kêu khi người nhận đã bật thông báo (mục 1.9) và đang có mạng.
- **Đã xem:** nhắn riêng thì ghi *Đã xem*; trong nhóm thì ghi số người đã đọc, ví dụ *2/5 đã đọc*, bấm vào để xem tên.
- **Trả lời một tin:** bấm **Trả lời** dưới tin đó, gõ rồi gửi (hoặc bấm một câu trả lời nhanh). Người nhận thấy đoạn trích của tin bạn đang trả lời; bấm vào đoạn trích thì tới tin gốc. Đổi ý thì bấm **✕** ở dòng *Trả lời …*. Tin gốc bị thu hồi thì đoạn trích cũng mất.
- **Chuyển tiếp:** gửi lại tin cho người hoặc nhóm khác. Người nhận thấy chữ *Tin chuyển tiếp*, không thấy ai viết tin gốc.
- **Thu hồi:** xóa hẳn tin của mình, kể cả hình. Người đã đọc trước đó thì đã biết nội dung.
- **Mở Teams:** nút này hiện cạnh tên người có email Teams của bệnh viện, dùng khi cần gọi hoặc gửi file.

<img src="huong-dan-su-dung/chat-01-tin.png" alt="Cuộc trò chuyện trên điện thoại, có tin ưu tiên" width="300">

*Hình 1.14. Cuộc trò chuyện trên điện thoại (giả lập): tin ưu tiên viền đỏ, các câu trả lời nhanh ở phía dưới.*

**Tìm tin cũ** (quyết định 154). Mở cuộc trò chuyện, bấm nút **kính lúp** ở góc trên, gõ chữ cần tìm (không cần dấu), bấm **Tìm**. Bấm một kết quả thì tới đúng tin đó, tin được viền vàng. Chỉ tìm trong cuộc trò chuyện đang mở và các tin còn lưu; không tìm được chữ trong hình.

**Nhắn người đang trực** (quyết định 152). Không cần nhớ tên: bấm **Nhắn người đang trực**, tìm khoa/phòng, bấm vào người đang trực. Danh sách lấy từ **lịch trực đã được duyệt**; khoa chưa có lịch duyệt thì không có trong danh sách.

**Tin ưu tiên tự chuyển.** Tin ưu tiên **nhắn riêng** mà sau 5 phút người nhận chưa đọc thì phần mềm tự gửi cho những người khác đang trực; thêm 5 phút vẫn chưa ai đọc thì gửi cho Trưởng khoa. Có một người đọc là dừng. Dưới tin của bạn ghi đã chuyển cho ai, ai đã xem; ghi *Hãy gọi điện thoại* nghĩa là không còn ai để chuyển. Người được chuyển trả lời thẳng cho bạn. Tin thường và tin trong nhóm không tự chuyển.

**Kết quả nguy cấp tự báo** (quyết định 156, khi quản trị đã bật). Khoa cận lâm sàng vừa báo thì nhóm của khoa nhận có tin ưu tiên *KẾT QUẢ NGUY CẤP*. Bấm **Mở hồ sơ** rồi bấm xác nhận đã nhận trong hồ sơ. **Đọc tin chưa phải là đã nhận.** Trả lời *Đã nhận* trong cuộc trò chuyện cũng chưa tính. Dưới tin ghi *Khoa chưa xác nhận trong hồ sơ*; khi đã nhận thì ghi ai nhận, lúc nào. Khoa chưa nhận thì cứ sau 3 phút phần mềm tự báo tiếp: người đang trực của khoa, Trưởng khoa, rồi Phòng KHTH (giờ hành chánh) hoặc trực lãnh đạo (ngoài giờ), đồng thời nhắc khoa cận lâm sàng gọi điện lại. Không phải người bệnh của khoa mình thì mở hồ sơ và trả lại, phần mềm dừng báo. Tin không có tên người bệnh và kết quả; người không có quyền thì không thấy nút **Mở hồ sơ**. **Vẫn gọi điện theo quy trình.**

**Nhắc bác sĩ lập phiếu nhận định** (quyết định 181, khi quản trị đã bật). Đã bắt đầu khám quá số phút quy định mà lượt đó chưa có phiếu nhận định của bác sĩ thì bác sĩ khám nhận một tin nhắn ghi số tiếp nhận, điện thoại báo như tin thường. Bấm **Lập phiếu nhận định** dưới tin để mở trang lập phiếu, người bệnh được chọn sẵn. Mỗi lượt chỉ nhắc một lần; đã có phiếu (kể cả phiếu nháp) thì không nhắc.

**Nhắc điều dưỡng về phiếu nhận định** (quyết định 184, khi quản trị đã bật). Hai trường hợp, mỗi phiếu, mỗi lượt chỉ nhắc một lần:

- Phiếu **đã lập mà chưa ký** quá số phút quy định: người lập phiếu nhận tin, bấm **Mở phiếu** để ký.
- Lượt **đã ký xong phiếu đăng ký khám bệnh mà chưa có phiếu** của điều dưỡng: điều dưỡng của khoa (hoặc Trưởng khoa, tùy quản trị đặt) nhận tin, bấm **Lập phiếu nhận định**. Một người lập rồi thì tin của mọi người ghi *Đã có phiếu*.

**Gọi nhóm cấp cứu.** Bấm **Gọi nhóm cấp cứu** (nút đỏ, có khi quản trị đã lập nhóm), chọn nhóm, ghi nơi cần hỗ trợ (khoa, phòng, giường; không ghi tên người bệnh), bấm **Gọi nhóm cấp cứu** rồi **Gọi ngay**. Mọi người trong nhóm nhận thông báo, trả lời trong cuộc trò chuyện của lần gọi đó. **Vẫn gọi điện thoại, báo động theo quy trình của bệnh viện:** máy tắt hoặc mất mạng thì không nhận được tin.

**Gửi hình.** Bấm nút hình (hoặc dán hình đã chép). Trước khi gửi luôn có bước **Xem lại hình**:

1. Máy tự tìm và **che sẵn** những chỗ giống tên, ngày sinh, mã, số giấy tờ, địa chỉ, số điện thoại. Thường mất vài giây, lâu nhất 25 giây.
2. **Xem kỹ cả hình.** Còn sót thì kéo ngón tay hoặc chuột trên hình để che thêm.
3. Máy che nhầm thì chạm (bấm) vào chỗ đó để bỏ che. Có thể bấm **Bỏ chỗ che vừa vẽ** hoặc **Bỏ che hết**.
4. Bấm **Đã kiểm tra, dùng hình này**, rồi bấm **Gửi**.

Chỗ che là màu đen đặc nằm luôn trong hình. Với kiểu che thông thường (**Che hẳn**), hình gốc không rời khỏi máy của bạn. Vị trí và giờ chụp lưu kèm trong hình cũng được bỏ. Việc tìm chỗ cần che làm ngay trên máy của bạn, hình không gửi đi đâu để tìm.

**Máy có thể bỏ sót**, nhất là hình mờ, tối, chụp nghiêng. Máy **không nhận ra chữ viết tay, khuôn mặt, mã vạch, mã QR**: những chỗ này bạn phải tự che.

![Che thông tin trên hình trước khi gửi](huong-dan-su-dung/chat-02-che-hinh.png)

*Hình 1.15. Che thông tin trước khi gửi (phiếu giả lập).*

**Cho mở phần che.** Chỉ có khi quản trị đã cho phép. Che xong, chọn một trong hai:

- **Che hẳn** (chọn sẵn): không ai mở lại được.
- **Che, cho mở xem**: hình gốc được lưu mã hóa trên máy chủ 7 ngày, sau đó tự xóa. Chỉ chọn khi người nhận thật sự cần thông tin đó.

Người nhận bấm **Mở phần che**, nhập **mật khẩu đăng nhập của chính mình**. Hình hiện 30 giây, có tên người xem chìm trên hình, rồi tự che lại; chuyển sang cửa sổ khác thì che lại ngay. Nhập sai 5 lần thì 15 phút sau mới thử lại được, tài khoản không bị khóa. Mỗi lần mở đều ghi nhật ký; người gửi bấm **Ai đã mở** để xem. Thu hồi tin thì hình gốc cũng bị xóa. Chuyển tiếp chỉ gửi hình đã che. Phần mềm không ngăn được việc chụp màn hình: không chụp, không gửi lại hình đã mở.

**Nhóm.** Mỗi khoa/phòng có sẵn một nhóm, gồm những người đang thuộc khoa/phòng đó; người mới về khoa xem được tin còn lưu. Bấm **Tạo nhóm** để lập nhóm riêng (tối đa 200 người). Người tạo nhóm đổi tên, thêm, bớt người ở nút **Thành viên**; ai cũng tự rời nhóm được. Người vào nhóm riêng sau thì không xem được tin trước đó.

**Không làm phiền.** Trong danh sách, bấm nút bánh răng rồi chọn 1, 4, 8 hoặc 24 giờ. Điện thoại không báo tin thường, đồng nghiệp thấy bạn đang bận trước khi nhắn. **Tin ưu tiên vẫn báo.** Cũng ở đây, bạn đổi được 5 câu trả lời nhanh của mình.

**Lưu trữ.** Tin tự xóa sau số ngày quản trị đặt (mặc định 90 ngày). Chỉ người trong cuộc trò chuyện xem được; phần mềm không có màn hình để quản trị đọc tin của người khác.

### 1.13. Đề xuất và duyệt thời gian ký

Dùng khi nhân viên **quên ký hoặc ký trễ** (quyết định 176). Áp dụng cho phần ký của nhân viên trên phiếu đăng ký khám bệnh, các phiếu người bệnh ký khác và phiếu nhận định ban đầu. Người bệnh luôn ký theo giờ thực tế. Không đề xuất thì ký bình thường, phiếu ghi giờ thực tế.

**Quá hạn ký** (quyết định 178): bệnh viện có thể đặt số phút được ký kể từ lúc tiếp nhận. Quá số phút đó, trang phiếu báo **Quá hạn ký** và nhân viên không ký được. Đề xuất thời gian ký, được duyệt đủ hai bước thì ký như thường lệ. Người bệnh vẫn ký được. Phiếu đăng ký khám bệnh tính theo lượt tiếp nhận bạn chọn khi ký hoàn tất.

**Sai thứ tự thời gian** (quyết định 185, khi quản trị đã bật). Các phiếu ngoại trú phải đúng thứ tự:

- Người bệnh ký **phiếu đăng ký khám bệnh** trước giờ tiếp nhận.
- **Điều dưỡng** ký phiếu nhận định trước giờ khám và trước phiếu của bác sĩ.
- **Bác sĩ** ký phiếu nhận định trước giờ khám.

Sai thứ tự thì phần mềm ghi rõ sai ở đâu. Quản trị đặt mỗi quy định một mức (quyết định 186):

- **Cảnh báo**: khi ký, đọc câu cảnh báo rồi bấm **Đồng ý, tôi chịu trách nhiệm** là ký được; bấm **Không ký** thì phiếu giữ nguyên. Tên bạn, giờ ký và chỗ sai được ghi vào nhật ký hệ thống.
- **Chặn**: chưa ký được. Đề xuất thời gian ký kèm lý do, được duyệt đủ hai bước thì ký như thường lệ.

Giờ người bệnh ký luôn là giờ thực tế, không sửa được.

**Người ký** (tài khoản có quyền *Đề xuất thời gian ký*; không có quyền thì không thấy nút, báo quản trị khi cần):

1. Mở phiếu đang chờ mình ký, bấm nút **⋯** (Thao tác khác) cạnh nút ký → **Đề xuất thời gian ký**.
2. Chọn thời gian và ghi lý do, bấm **Gửi đề xuất**. Thời gian phải từ lúc lập phiếu (hoặc lúc người bệnh ký, bước trước ký, phiếu được mở lại) đến hiện tại.
3. Trong lúc chờ duyệt thì chưa ký được. Muốn ký ngay theo giờ thực tế thì bấm **Rút đề xuất**.
4. Duyệt đủ hai bước thì ký như thường lệ. Phiếu in ghi giờ được duyệt; giờ ký thực tế xem trong phần mềm.

**Người duyệt** (menu **Ngoại trú → Duyệt thời gian ký**):

- **Trưởng khoa** duyệt trước, chỉ thấy đề xuất của khoa mình. **Phòng KHTH** duyệt sau.
- Đến lượt duyệt thì có tin trong **Trao đổi nội bộ**, điện thoại báo như tin nhắn thường (quyết định 182, khi quản trị đã bật Trao đổi nội bộ). Bấm **Mở để duyệt** dưới tin. Tin ghi số phiếu và đề xuất đang ở bước nào; trả lời tin là nhắn cho người đề xuất, **chưa phải là duyệt**.
- Bấm **Duyệt** (ghi thêm ý kiến nếu cần, không bắt buộc), hoặc **Không duyệt** kèm lý do. Người đề xuất đọc được ý kiến ở phiếu. Trang không hiện thông tin người bệnh.
- Không ai duyệt đề xuất của chính mình, và một người không duyệt cả hai bước. Trưởng khoa tự đề xuất thì cần người khác có quyền duyệt của khoa, ví dụ phó khoa.

Người bệnh ký lại sau giờ đã duyệt, hoặc phiếu được mở lại, thì giờ đó không dùng được nữa: rút rồi đề xuất lại. Giờ ký thực tế, giờ đề xuất, lý do và người duyệt luôn lưu ở phiếu (khung **Thời gian ký được đề xuất**) và Nhật ký hệ thống.

---

<a id="nhan-vien"></a>

## 2. Tiếp đón, Điều dưỡng, Bác sĩ

Ba vai trò này có cùng các chức năng: tìm và thêm người bệnh, lập phiếu, cho người bệnh ký, ký xác nhận phía bệnh viện. Bạn thấy phiếu của khoa mình và phiếu do chính mình lập. Tài khoản làm ở nhiều khoa (quản trị đặt ở mục 8.1) thấy phiếu của mọi khoa đó; khi lập phiếu, ô **Khoa của phiếu** mặc định là khoa chính.

Quy trình thường gặp:

1. Tìm người bệnh hoặc thêm người bệnh mới (mục 2.1–2.3).
2. Lập phiếu hoặc lập bộ phiếu, soạn nội dung, bấm **Trình ký** (mục 2.4–2.7).
3. Đưa máy cho người bệnh ký (mục 2.8; phía người bệnh xem phần 3).
4. Nhân viên đúng vai trò ký xác nhận; người xác nhận cuối bấm **Xác nhận và hoàn tất** (mục 2.9–2.11).
5. Xem hoặc in PDF đã ký (mục 2.12).

### 2.1. Tìm người bệnh

1. Bấm **Ngoại trú** → **Người bệnh** trên menu.
2. Gõ vào ô tìm kiếm: họ tên (gõ không dấu cũng được), mã người bệnh, hoặc số CCCD đủ 12 số. Nhấn Enter.
3. Bấm tên người bệnh để mở hồ sơ.

Danh sách chỉ có người bệnh **liên quan đến khoa của bạn**: có phiếu ở khoa của bạn, có phiếu bạn lập, hoặc hồ sơ bạn tiếp nhận. Người bệnh khoa khác chuyển đến (chưa có phiếu ở khoa bạn): tìm bằng **đúng mã người bệnh** hoặc **đủ 12 số CCCD** (hoặc quét CCCD), rồi lập phiếu; từ đó người bệnh có trong danh sách của khoa. Tài khoản có quyền xem toàn viện thấy mọi người bệnh.

![Danh sách người bệnh](huong-dan-su-dung/10-danh-sach-nguoi-benh.png)

*Hình 2.1. Danh sách người bệnh. Số CCCD được che bớt. Nút **Tiếp nhận người bệnh** ở góc phải để thêm người bệnh mới.*

### 2.2. Thêm người bệnh mới (Tiếp nhận người bệnh)

Bấm **Ngoại trú** → **Người bệnh**, rồi bấm nút **Tiếp nhận người bệnh**. Có ba cách điền thông tin.

**Cách 1: quét mã QR trên CCCD bằng máy quét 2D**

1. Bấm vào ô *"Đặt con trỏ vào đây rồi quét mã QR trên CCCD (máy quét 2D)"*.
2. Quét mã QR trên thẻ CCCD. Phần mềm tự điền họ tên, ngày sinh, giới tính, số CCCD, số CMND cũ, nơi thường trú, ngày cấp.
3. Kiểm tra lại thông tin. Bổ sung số điện thoại, dân tộc, nghề nghiệp, mã thẻ BHYT, mã người bệnh nếu có.
4. Bấm **Lưu hồ sơ**.

Không có máy quét: bấm **Quét bằng camera**. Lần đầu, trình duyệt hỏi quyền dùng camera: chọn **Cho phép**. Hộp thoại ghi *"Đang mở camera…"* cho tới khi camera bật. Đưa mã QR ở mặt trước thẻ vào **khung vuông** giữa khung hình, cách camera khoảng một gang tay, giữ yên 1–2 giây. Hình bị mờ thì đưa thẻ ra xa hơn một chút. Với webcam máy tính, hình được lật như soi gương: đưa thẻ sang trái thì hình cũng sang trái. Đọc được mã thì hộp thoại tự đóng và thông tin được điền như cách 1. Camera chỉ hoạt động khi phần mềm chạy qua địa chỉ an toàn (HTTPS).

Trên máy tính bảng, điện thoại có đèn hoặc phóng to được, dưới khung hình có nút **Bật đèn** (quầy thiếu sáng) và **Phóng to** (1×, 1,5×, 2×…). Mã nhỏ khó lấy nét thì chọn 2× rồi đưa thẻ ra xa hơn một chút. Chrome trên Android dùng bộ đọc mã QR của máy, nhanh và nhạy hơn.

Máy có từ hai camera (máy tính bảng, điện thoại có camera trước và camera sau), dưới khung hình có nút đổi camera. Phần mềm ưu tiên camera sau, nhưng trên một số máy tính bảng trình duyệt vẫn mở camera trước: bấm **Đổi sang camera sau**, camera trước tắt và camera sau bật ngay trong khung hình (hình camera sau không lật). Máy có nhiều ống kính sau (góc siêu rộng, tele) thì nút chuyển sang camera sau chính, lấy nét gần tốt hơn ống kính phụ. Camera sau bật được thì máy nhớ lựa chọn: từ lần sau, mọi chỗ quét bằng camera của nhân viên trên máy đó (tiếp nhận, phiếu, chấm công, điểm danh họp, thiết bị) mở luôn camera sau. Muốn quay lại thì bấm **Đổi sang camera trước**. Camera vừa chọn không bật được (ví dụ đang bị ứng dụng khác dùng) thì máy mở lại camera đang dùng, báo *"Không mở được camera sau (…). Máy dùng lại camera vừa dùng."* và không nhớ camera đó. Trình duyệt không cho biết camera nào ở mặt nào (ví dụ webcam và camera USB) thì nút ghi **Đổi camera**, mỗi lần bấm chuyển sang camera kế tiếp. Camera hồng ngoại (nhận diện khuôn mặt của Windows) và ống kính phụ không có trong lượt đổi. Máy chỉ có một camera dùng được thì không có nút. Lựa chọn chỉ lưu trong trình duyệt của máy đó, không gửi lên máy chủ; xóa dữ liệu duyệt web hoặc tháo camera đã chọn thì máy quay về camera mặc định, bấm đổi lại một lần.

Quét camera mãi không được: bấm **Chụp ảnh mã QR**. Máy tính bảng, điện thoại mở ứng dụng camera: chụp mặt trước thẻ, để mã QR ở giữa ảnh, chiếm khoảng một phần ba khung hình, rõ nét, không lóa đèn, rồi bấm dùng ảnh. Ảnh chụp nét hơn khung hình quét nên thường đọc được mã mà quét bị trượt. Trên máy tính, nút này mở hộp chọn file ảnh. Ảnh chỉ được đọc ngay trên máy, **không lưu, không gửi lên máy chủ**. Không đọc được thì phần mềm hướng dẫn chụp lại.

![Tiếp nhận người bệnh sau khi quét CCCD](huong-dan-su-dung/11-tiep-nhan-quet-cccd.png)

*Hình 2.2. Sau khi quét CCCD: thông tin trên thẻ được điền sẵn. Hình chụp trước gói 285: từ gói 285, quét CCCD không còn hiện khung xanh **Đã lấy thông tin từ hệ thống bệnh viện**.*

Quét CCCD chỉ lấy thông tin trên mã QR, không tra hệ thống bệnh viện. Mã người bệnh, số điện thoại, mã thẻ BHYT không có trên thẻ: nhập tay, hoặc dùng cách 2.

Khi bệnh viện đã kết nối hệ thống thông tin người bệnh, sau khi quét thẻ, phần mềm tự lấy thêm thông tin còn thiếu (mã người bệnh, số điện thoại…). Phần mềm chỉ điền vào ô còn trống, thông tin trên thẻ được ưu tiên.

Máy quét chưa cài đọc tiếng Việt thường gõ chữ có dấu thành ký tự lạ (kiểu *"Ä‘Æ°á»ng"* thay cho *"đường"*). Phần mềm tự sửa lại các chữ này. Có máy quét bỏ hẳn chữ có dấu (kiểu *"ng"* thay cho *"Đường"*): chữ đã mất thì không sửa được. Địa chỉ không sửa được, hoặc bị mất chữ có dấu, thì phần mềm để trống, kèm cảnh báo *"Địa chỉ trong mã QR bị lỗi chữ có dấu…"*: nhập bổ sung. Nếu thấy khung vàng **Cần kiểm tra lại** (ví dụ *"Họ tên có ký tự lạ"*), hãy đối chiếu với thẻ và sửa lại, rồi báo bộ phận CNTT cài lại máy quét. Camera (**Quét bằng camera**) đọc đúng chữ có dấu trong mã QR.

**Cách 2: Lấy thông tin từ hệ thống bệnh viện**

Chỉ có khi bệnh viện đã kết nối hệ thống thông tin người bệnh. Khi đó, phần đầu trang có tên **1. Lấy thông tin người bệnh**.

1. Chọn **Mã người bệnh** hoặc **Số CCCD**.
2. Nhập mã hoặc 12 số CCCD.
3. Bấm **Lấy thông tin**.
4. Đọc khung **Đã lấy thông tin từ hệ thống bệnh viện**: khung cho biết ô nào còn phải nhập. Nhập phần còn thiếu rồi bấm **Lưu hồ sơ**.

![Lấy thông tin theo mã người bệnh](huong-dan-su-dung/13-lay-thong-tin.png)

*Hình 2.3. Lấy thông tin theo mã người bệnh: thông tin hành chính được điền sẵn vào phần **2. Thông tin người bệnh**.*

Nếu phần mềm báo không tìm thấy người bệnh, hoặc chưa kết nối được hệ thống thông tin người bệnh, hãy kiểm tra lại mã hoặc nhập trực tiếp (cách 3).

**Cách 3: nhập trực tiếp**

Dùng cho người bệnh không có CCCD (trẻ em, người nước ngoài…). Nhập thẳng vào phần **2. Thông tin người bệnh**, rồi bấm **Lưu hồ sơ**.

Các ô bắt buộc: **Họ và tên**, **Ngày sinh**, **Giới tính**. Phần mềm kiểm tra:

- **Số CCCD** gồm 12 chữ số và phải khớp năm sinh, giới tính;
- **Số điện thoại** đúng dạng, ví dụ 0912345678;
- **Mã thẻ BHYT** gồm 17 ký tự (2 chữ và 15 số). Mã thẻ cũ 15 ký tự vẫn lưu được nhưng có cảnh báo nhắc cập nhật sang mã mới;
- **Địa chỉ hiện tại**: để trống nếu giống nơi thường trú, hoặc bấm **Giống nơi thường trú** để chép.

**Người bệnh đã có hồ sơ**

Khi quét CCCD của người đã có hồ sơ, phần mềm báo **Người bệnh đã có hồ sơ trong hệ thống**:

- bấm **Cập nhật hồ sơ theo CCCD** để cập nhật hồ sơ cũ theo thông tin trên thẻ, rồi bấm **Lưu thay đổi**;
- hoặc bấm **Mở hồ sơ** để mở hồ sơ đã có.

![Cảnh báo người bệnh đã có hồ sơ](huong-dan-su-dung/12-da-co-ho-so.png)

*Hình 2.4. Quét CCCD của người đã có hồ sơ: chọn cập nhật hồ sơ cũ hoặc mở hồ sơ. Phần mềm không tạo hồ sơ trùng.*

### 2.3. Hồ sơ người bệnh và người đại diện

Hồ sơ người bệnh có ba phần:

- **Thông tin nhân thân**. Số CCCD, số điện thoại, mã thẻ BHYT được che bớt. Bấm biểu tượng con mắt bên cạnh để xem đầy đủ. Bấm **Sửa thông tin** để sửa.
- **Người đại diện / người ký thay**: người ký thay cho người bệnh (cha mẹ của trẻ em, người giám hộ…).
- **Phiếu đăng ký khám, cam kết nhập viện**: các phiếu của người bệnh, và nút **Lập phiếu**.

![Hồ sơ người bệnh có người đại diện](huong-dan-su-dung/14-ho-so-nguoi-benh.png)

*Hình 2.5. Hồ sơ người bệnh: thông tin nhân thân, người đại diện và danh sách phiếu.*

Thêm người đại diện:

1. Bấm **Thêm người đại diện**.
2. Quét CCCD của người đại diện vào ô quét ở đầu hộp (hoặc nhập tay).
3. Chọn **Quan hệ với người bệnh**: Cha, Mẹ, Vợ/Chồng, Con, Anh/chị/em ruột, Người giám hộ, Người thân khác, Khác.
4. Nhập số điện thoại nếu có, rồi bấm **Lưu**.

<img src="huong-dan-su-dung/15-them-nguoi-dai-dien.png" alt="Thêm người đại diện" width="620">

*Hình 2.6. Hộp **Thêm người đại diện / người ký thay**: thông tin được điền sẵn sau khi quét CCCD của người đại diện; chọn quan hệ rồi bấm **Lưu**.*

**Ngưng sử dụng, xóa hồ sơ** (quyết định 164; chỉ quản trị hoặc người được cấp quyền *Ngưng sử dụng, mở lại, xóa hồ sơ người bệnh* thấy các nút này ở góc phải trang hồ sơ):

- **Hồ sơ chỉ sai thông tin** (ngày sinh, họ tên, số thẻ…): bấm **Sửa thông tin**, không cần ngưng hay xóa.
- **Ngưng sử dụng**: nhập lý do. Hồ sơ không hiện khi tìm, không lập phiếu mới được; kiosk mời người bệnh đến quầy. Phiếu đã lập vẫn xem, ký tiếp và in được.
- **Mở lại hồ sơ**: ở trang **Người bệnh**, đánh dấu **Hiện cả hồ sơ ngưng sử dụng**, mở hồ sơ rồi bấm **Mở lại hồ sơ**.
- **Xóa hồ sơ**: nhập lý do. Chỉ xóa được hồ sơ **chưa có phiếu nào** (kể cả phiếu nháp, đã hủy); xóa rồi không khôi phục được.
- **Hồ sơ trùng**: số CCCD và mã người bệnh của hồ sơ ngưng vẫn được giữ, hồ sơ khác chưa dùng được. Muốn chuyển sang hồ sơ kia thì xóa hồ sơ thừa (nếu chưa có phiếu), hoặc bấm **Sửa thông tin** bỏ số CCCD, mã người bệnh ở hồ sơ thừa rồi mới ngưng.

Mỗi lần ngưng, mở lại, xóa đều ghi nhật ký (ai, lúc nào, lý do).

### 2.4. Lập phiếu

1. Bấm **Ngoại trú** → **Phiếu đăng ký khám bệnh ngoại trú**, bấm **Lập phiếu**. (Hoặc mở hồ sơ người bệnh, bấm **Lập phiếu**: người bệnh được chọn sẵn.)
2. Ở phần **1. Người bệnh**, chọn người bệnh:
   - gõ họ tên, mã người bệnh hoặc số CCCD vào ô tìm, rồi bấm **Chọn** ở dòng đúng người. Gõ đúng mã người bệnh hoặc đủ 12 số CCCD mà phần mềm chưa có hồ sơ thì phần mềm tự lấy từ hệ thống bệnh viện (khi đã kết nối);
   - hoặc dùng **Lấy từ hệ thống bệnh viện** (khi bệnh viện đã kết nối): nhập mã người bệnh hoặc số CCCD, bấm **Lấy thông tin**. Người đã có hồ sơ được chọn ngay. Người chưa có hồ sơ: hộp **Lưu hồ sơ người bệnh** mở ra với thông tin điền sẵn; nhập phần còn thiếu rồi bấm **Lưu và chọn người bệnh**;
   - hoặc bấm **Tiếp nhận người bệnh mới** để thêm người bệnh như mục 2.2. Lưu xong (nút **Lưu và lập phiếu**), phần mềm quay lại trang lập phiếu.
3. Ở phần **2. Mẫu phiếu**, kiểm tra **Khoa của phiếu**. Mặc định là khoa của bạn. Chọn khoa đang điều trị người bệnh: nhân viên khoa đó (ví dụ điều dưỡng khoa) sẽ thấy phiếu để xác nhận. Bạn vẫn thấy phiếu mình lập.
4. Bấm **Lập phiếu** ở dòng mẫu cần dùng. Phần mềm tạo phiếu nháp và mở trang soạn nội dung (mục 2.6).

![Bước chọn người bệnh khi lập phiếu](huong-dan-su-dung/16-lap-phieu-chon-nguoi-benh.png)

*Hình 2.7. Lập phiếu, bước 1: lấy thông tin từ hệ thống bệnh viện, hoặc tìm hồ sơ đã có rồi bấm **Chọn**.*

<img src="huong-dan-su-dung/17-luu-nhanh-ho-so.png" alt="Lưu nhanh hồ sơ người bệnh" width="700">

*Hình 2.8. Người bệnh chưa có hồ sơ: kiểm tra thông tin điền sẵn, nhập phần còn thiếu, bấm **Lưu và chọn người bệnh**.*

Chỉ các mẫu đang phát hành mới có trong danh sách. Không có mẫu nào cho khoa đã chọn thì phần mềm báo *"Chưa có mẫu phiếu nào đang phát hành cho khoa này."*

### 2.5. Lập bộ phiếu (người bệnh ký một lần cho cả bộ)

Khi khoa có từ 2 mẫu trở lên, mỗi mẫu có ô đánh dấu. Mặc định tất cả các mẫu được chọn. Máy nhớ lựa chọn lần trước của bạn theo từng khoa. Riêng giấy cam kết nhập viện nội trú không chọn sẵn: người bệnh nhập viện thì đánh dấu thêm.

1. Đánh dấu các mẫu cần làm cho người bệnh.
2. Bấm **Lập bộ phiếu (… mẫu)**.
3. Phần mềm mở phiếu đầu tiên của bộ. Soạn nội dung rồi bấm **Trình ký**: phần mềm tự chuyển sang phiếu nháp tiếp theo.
4. Lặp lại đến khi trình ký hết các phiếu.

![Chọn mẫu và lập bộ phiếu](huong-dan-su-dung/18-chon-mau-lap-bo-phieu.png)

*Hình 2.9. Lập phiếu, bước 2: chọn **Khoa của phiếu**, đánh dấu các mẫu, bấm **Lập bộ phiếu (4 mẫu)**. Muốn lập một phiếu lẻ, bấm **Lập phiếu** ở dòng mẫu đó.*

Trên mỗi phiếu của bộ có thanh **Bộ phiếu của … (… phiếu)**: liệt kê các phiếu, trạng thái từng phiếu. Bấm tên phiếu để chuyển nhanh.

### 2.6. Soạn nội dung phiếu và trình ký

![Trang soạn phiếu nháp](huong-dan-su-dung/19-soan-phieu.png)

*Hình 2.10. Phiếu nháp: chọn **Người ký phía người bệnh**, điền nội dung, rồi bấm **Lưu nháp** hoặc **Trình ký** ở góc phải phần **Nội dung phiếu**.*

1. Ở **Người ký phía người bệnh**, chọn:
   - **Người bệnh tự ký**; hoặc
   - **Người đại diện ký thay**, rồi chọn người đại diện trong danh sách. Lựa chọn này chỉ bấm được khi hồ sơ người bệnh đã có người đại diện (thêm như mục 2.3).
2. Điền nội dung phiếu:
   - một số ô được điền sẵn từ hồ sơ người bệnh (ví dụ dân tộc, nghề nghiệp, địa chỉ, số thẻ BHYT). Bạn vẫn sửa được;
   - một số ô do phần mềm tự tính (ví dụ BMI), không nhập tay;
   - một số câu chỉ hiện khi chọn một câu trả lời nhất định (ví dụ chọn "Có" thì phải ghi rõ).
3. Bấm **Lưu nháp** để lưu dở, làm tiếp sau.
4. Kiểm tra xong, bấm **Trình ký**. Nội dung phiếu và thông tin người bệnh được khóa, phiếu chuyển sang **Chờ ký**.

Nếu còn thiếu thông tin, phần mềm báo *"Còn … mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ."* Sửa các ô đỏ rồi bấm **Trình ký** lại.

<img src="huong-dan-su-dung/20-chon-nguoi-dai-dien.png" alt="Chọn người đại diện ký thay" width="800">

*Hình 2.11. Người bệnh là trẻ em: chọn **Người đại diện ký thay** và chọn người đại diện trong hồ sơ.*

Bấm **Xem PDF** bất cứ lúc nào để xem trước bản in. Phiếu chưa hoàn tất có dòng *"BẢN XEM TRƯỚC – CHƯA CÓ CHỮ KÝ"*.

### 2.7. Kế thừa phiếu lần trước

Chức năng này chỉ chạy khi quản trị đã đặt số ngày ở **Cấu hình hệ thống → Kế thừa phiếu lần trước** (mục 8.5).

Khi người bệnh làm lại **cùng mẫu phiếu**, **ở cùng khoa**, trong số ngày đó, phiếu mới được điền sẵn câu trả lời của phiếu **đã hoàn tất** gần nhất. Áp dụng cả khi lập phiếu lẻ và lập bộ phiếu.

- Trên trang phiếu nháp có khung vàng *"Đã điền sẵn theo phiếu … (hoàn tất …): kiểm tra lại trước khi trình ký."* Khung còn đó khi mở lại phiếu hoặc tải lại trang, cho đến khi trình ký. Với bộ phiếu, thanh bộ phiếu cũng ghi phiếu nào được điền sẵn.
- Hãy kiểm tra lại từng câu trước khi bấm **Trình ký**.
- Không kế thừa: ý kiến Đồng ý/Không đồng ý, câu người ký chọn khi ký (hình thức khám chữa bệnh), lời xác nhận và chữ ký. Người bệnh vẫn chọn và ký lại.
- Phiếu nháp, phiếu đã hủy, phiếu đã thu hồi không được dùng để điền sẵn.

![Thông báo đã điền sẵn theo phiếu lần trước](huong-dan-su-dung/21-ke-thua-phieu.png)

*Hình 2.12. Khung vàng trên phiếu nháp: phiếu mới được điền sẵn theo phiếu PDT-2026-000001 đã hoàn tất.*

### 2.8. Trình ký: cho người bệnh ký trên điện thoại

Sau khi trình ký, phiếu ở trạng thái **Chờ ký** và có khung *"Phiếu đang chờ ký"*.

![Bộ phiếu đang chờ ký](huong-dan-su-dung/22-bo-phieu-cho-ky.png)

*Hình 2.13. Cả bộ phiếu đã trình ký: nút **Ký cả bộ trên điện thoại (4 phiếu)** ở thanh bộ phiếu.*

Có hai cách cho người bệnh ký:

- **Cách 1: trên máy của bệnh viện.** Người bệnh ký ngay trên máy bạn đang dùng (điện thoại, máy tính bảng hoặc máy tính). Bạn mở chế độ ký rồi đưa máy cho người bệnh.
- **Cách 2: trên điện thoại của người bệnh (mã QR).** Bạn hiện mã QR trên màn hình; người bệnh quét bằng điện thoại của mình, nhập ngày sinh rồi ký. Máy của bạn không phải chuyển chế độ (xem phần **Cách 2** bên dưới).

#### Cách 1: ký trên máy của bệnh viện

1. Mở phiếu trên máy sẽ đưa cho người bệnh (thường là điện thoại ký phiếu của khoa).
2. Bấm:
   - **Ký trên điện thoại** nếu là phiếu lẻ;
   - **Ký cả bộ trên điện thoại (… phiếu)** nếu là bộ phiếu. Khi đó người bệnh ký một lần cho mọi phiếu đang chờ ký của bộ.
3. Đọc hộp thông báo, bấm **Bắt đầu ký**.
4. Máy chuyển sang màn hình ký, không còn menu. **Phiên đăng nhập của bạn trên máy này được đóng.** Đưa máy cho người bệnh (hoặc người đại diện). Cách ký: xem phần 3.1.
5. Người bệnh ký xong và đưa máy lại. Bấm **Nhân viên: thoát chế độ ký** nếu khung đăng nhập chưa hiện. Nhập mật khẩu của bạn ở khung **Nhân viên đăng nhập để thoát chế độ ký**, bấm **Đăng nhập và thoát chế độ ký**. Máy mở lại trang phiếu.

<img src="huong-dan-su-dung/23-ky-ca-bo-hop-thoai.png" alt="Hộp Ký cả bộ trên điện thoại" width="520">

*Hình 2.14. Hộp **Ký cả bộ trên điện thoại**: bấm **Bắt đầu ký** để chuyển máy sang màn hình ký.*

<img src="huong-dan-su-dung/24-chuyen-che-do-ky.png" alt="Hộp chuyển sang chế độ ký trên điện thoại" width="300">

*Hình 2.15. Phiếu lẻ: hộp **Chuyển sang chế độ ký** trên điện thoại.*

Lưu ý:

- Nên bật khóa ứng dụng của điện thoại trước khi đưa máy: **Truy cập được hướng dẫn** (Guided Access) trên iPhone, **Ghim ứng dụng** trên Android. Người bệnh sẽ không thoát được ra ngoài trình duyệt.
- Màn hình ký chỉ nhận chữ ký cho đúng phiếu (hoặc bộ phiếu) đó. Không ai làm được việc khác trên máy cho đến khi nhân viên đăng nhập lại.
- Phiên ký có thời hạn (mặc định 30 phút). Nếu tải lại trang hoặc phiên hết hạn, màn hình báo *"Không có phiên ký đang mở"* hoặc *"Phiên ký đã kết thúc"*. Bấm **Đăng nhập**, mở lại phiếu và bấm **Ký trên điện thoại** (hoặc **Ký cả bộ trên điện thoại**) lần nữa.
- Bộ phiếu chỉ ký chung được khi các phiếu chờ ký **cùng một người ký** (cùng là người bệnh tự ký, hoặc cùng một người đại diện). Nếu khác nhau, thanh bộ phiếu báo không ký chung được. Hãy trả phiếu về nháp để chọn cùng người ký, hoặc ký riêng từng phiếu bằng nút **Ký trên điện thoại**.
- Phiếu còn nháp không có trong phiên ký của cả bộ. Thanh bộ phiếu nhắc *"Còn … phiếu nháp chưa trình ký…"*.
- **Máy tính Windows có máy đọc vân tay** (quyết định 132; chỉ khi bộ phận CNTT đã bật và đã cài máy đọc cho máy đó): hộp **Chuyển sang chế độ ký** (và hộp **Ký cả bộ trên điện thoại**) có thêm dòng **Máy đọc vân tay**. Bấm **Kiểm tra** để biết máy đọc dùng được chưa: **Sẵn sàng (…)** là được; câu khác thì báo bộ phận CNTT. Kiểm tra không lấy dấu vân tay. Máy đọc chưa sẵn sàng vẫn bấm **Bắt đầu ký** được, người bệnh ký tay. Người bệnh điểm chỉ thế nào: mục 3.1. Lau mặt kính máy đọc giữa hai người bệnh theo quy định của khoa kiểm soát nhiễm khuẩn.

#### Cách 2: người bệnh ký trên điện thoại của mình (mã QR)

Dùng khi người bệnh muốn ký trên điện thoại riêng, hoặc khi không tiện đưa máy của bệnh viện. Điện thoại của người bệnh phải vào được địa chỉ của phần mềm (ví dụ bắt Wi-Fi của bệnh viện; xem với phòng CNTT).

1. Mở phiếu (hoặc phiếu bất kỳ trong bộ) đang chờ ký. Bấm:
   - **Mã QR cho người bệnh** nếu là phiếu lẻ;
   - **Mã QR ký cả bộ** trên thanh bộ phiếu nếu là bộ phiếu. Người bệnh ký một lần cho mọi phiếu đang chờ ký của bộ.

   ![Nút Mã QR cho người bệnh](huong-dan-su-dung/25-ma-qr-nut.png)

   *Hình 2.15a. Phiếu đang chờ ký: nút **Mã QR cho người bệnh** cạnh nút **Ký trên điện thoại**.*

2. Đọc hộp thông báo, bấm **Tạo mã QR**. Mã QR hiện ra.
3. Mời người bệnh (hoặc người đại diện) mở camera điện thoại, quét mã, chạm vào đường dẫn hiện ra. Cách làm trên điện thoại: xem phần 3.1.

   <img src="huong-dan-su-dung/38-ma-qr-hop-thoai.png" alt="Hộp mã QR cho người bệnh quét" width="320">

   *Hình 2.15b. Mã QR dùng được 15 phút nếu chưa quét, mở được trên **một** điện thoại.*

4. Hộp tự cập nhật: *"Đã mở trên điện thoại lúc …"* khi người bệnh đã nhập đúng ngày sinh, rồi *"Người bệnh đã ký xong"*. Bấm **Xong**. Trang phiếu hiện chữ ký của người bệnh; bạn xác nhận phiếu như thường lệ (mục 2.10).

   <img src="huong-dan-su-dung/39-ma-qr-da-ky.png" alt="Người bệnh đã ký xong trên điện thoại" width="320">

   *Hình 2.15c. Người bệnh đã ký xong trên điện thoại của mình.*

Lưu ý:

- Máy của bạn vẫn giữ phiên đăng nhập, không chuyển sang chế độ ký. Bạn có thể bấm **Đóng** để làm việc khác; mã vẫn dùng được đến giờ ghi trên hộp.
- Muốn dừng (ví dụ người bệnh đổi ý, muốn ký trên máy của bệnh viện): bấm **Hủy mã**. Điện thoại đã mở mã cũng không ký được nữa. Mở phiên ký khác (tạo mã mới, hoặc bấm **Ký trên điện thoại**) thì mã cũ hết hiệu lực.
- Người bệnh nhập sai ngày sinh 5 lần thì mã bị hủy: kiểm tra lại ngày sinh trong hồ sơ người bệnh, rồi bấm **Tạo mã mới**.
- Mỗi lần tạo mã, mở mã (kèm địa chỉ IP và trình duyệt của điện thoại), nhập sai ngày sinh, hủy mã đều được ghi nhật ký hệ thống.

### 2.9. Sau khi người bệnh ký

Phiếu vẫn ở trạng thái **Chờ ký** nhưng có khung xanh *"… đã ký lúc …"*. Khung cho biết:

- **Đã có …/… chữ ký**: số chữ ký đã có trên tổng số chữ ký cần có (người bệnh, các bước xác nhận, xác nhận cuối);
- danh sách các bước xác nhận: bước nào đã xác nhận (ai, lúc nào), bước nào **đang chờ**, bước nào **chưa đến lượt**;
- việc bạn cần làm tiếp, ví dụ *"Bấm “Xác nhận: …” và ký vào khung để xác nhận phần của bạn."*

![Phiếu nhiều bước xác nhận đang chờ điều dưỡng](huong-dan-su-dung/26-cho-xac-nhan-nhieu-buoc.png)

*Hình 2.16. Phiếu có 3 bước phía bệnh viện: bước 1 đã xác nhận, bước 2 (điều dưỡng) đang chờ. Nút **Xác nhận: Điều dưỡng thực hiện (Nurse in charge)** ở đầu trang.*

### 2.10. Xác nhận phía bệnh viện

Mỗi mẫu phiếu quy định ai xác nhận. Với các mẫu hiện có:

| Mẫu phiếu | Người bệnh chọn ý kiến? | Các bước xác nhận phía bệnh viện |
|---|---|---|
| QT-KNGT-BM03 – Phiếu đăng ký khám bệnh ngoại trú (mẫu hiện hành, có bản tiếng Anh) | Không, chỉ ký | Tiếp đón (xác nhận cuối) |
| 40-BV2 – Giấy cung cấp thông tin và cam kết chung về nhập viện nội trú (Khoa Cấp cứu, mục 2.17) | Không, chỉ ký | Điều dưỡng (xác nhận cuối; đổi ở *Sửa thông tin mẫu*) |
| QT-KNGT-BM02 – Giấy đồng thuận về chế độ thanh toán và quyền lợi khám chữa bệnh BHYT (mẫu cũ, ngừng sử dụng) | Không, chỉ ký | Tiếp đón (xác nhận cuối) |
| TTNB-NGOAITRU – Phiếu thông tin người bệnh ngoại trú (mẫu cũ, ngừng sử dụng) | Không, chỉ ký | Tiếp đón (xác nhận cuối) |
| QT-KNGT-BM10 – Phiếu nhận định ban đầu và nhu cầu giáo dục sức khỏe người bệnh ngoại trú (mẫu cũ, ngừng sử dụng) | Không, chỉ ký | Tiếp đón → Điều dưỡng → Bác sĩ (xác nhận cuối) |
| TUVAN-CONGTT – Phiếu tư vấn tham gia và sử dụng cổng thông tin chính thức của bệnh viện (mẫu cũ, ngừng sử dụng) | Có: Đồng ý (Agree) / Không đồng ý (Disagree) | Người tư vấn (xác nhận cuối; mặc định vai trò Điều dưỡng, đổi ở *Sửa thông tin mẫu*) |

Người quản lý mẫu phiếu có thể đổi cấu hình này (phần 5).

**Phiếu có bản tiếng Anh (QT-KNGT-BM03, quyết định 104).** Phía trên nội dung phiếu có nút **Tiếng Việt / English**: chọn
English để người bệnh nước ngoài đọc và trả lời bằng tiếng Anh (ở kiosk nút nằm trên câu hỏi). Câu trả lời giữ nguyên khi
đổi ngôn ngữ. **Từ quyết định 171:** phiếu luôn mở ra bằng tiếng Việt, ngôn ngữ do người dùng chọn; chọn quốc tịch nước ngoài
không tự đổi sang tiếng Anh nữa. PDF luôn in **cả hai bản**: tiếng Việt rồi tiếng Anh. Chỉ bắt buộc **địa chỉ thường trú**;
*Chỗ ở hiện nay* để trống thì bản in tự lấy địa chỉ thường trú, có khai thì in đúng địa chỉ đã khai. *Mã thẻ BHYT* tự điền số thẻ
trong hồ sơ, chưa có thì lấy số CCCD; số không phải 12 (CCCD), 15 (thẻ cũ) hay 17 ký tự (thẻ mới) thì màn hình nhắc *Mã thẻ BHYT có đủ 17 ký tự*, vẫn lưu được (quyết định 177).
**Dân tộc** (quyết định 172) chọn sẵn *Kinh*; bấm *Khác* thì chọn trong danh sách, gõ vài chữ để tìm. **Trình độ văn hóa** (quyết định 174) điền sẵn *12/12*, sửa được. **Nghề nghiệp** (quyết định 190) chọn trong danh mục của bệnh viện, gõ vài chữ để tìm, không cần dấu; không chọn sẵn nghề nào. Kiosk cũng vậy. Từ quyết định 170, trình độ văn hóa và nghề nghiệp là mục bắt buộc. Trường có dấu **(\*)** là bắt buộc nhập. Câu
"Tôi đã hiểu rõ và lựa chọn khám chữa bệnh theo chế độ" do **người ký chọn trên màn hình ký** (Khám Bảo hiểm y tế, Khám theo
yêu cầu có sử dụng thẻ BHYT, hoặc Khám theo yêu cầu không có thẻ BHYT); khi soạn phiếu câu này ghi "Người ký chọn khi ký" và không chọn được. Chưa chọn thì nút *Xác nhận chữ ký* chưa
bấm được. Lựa chọn in lên PDF. **Từ quyết định 203:** dưới hai lựa chọn có thẻ BHYT có dòng chữ nhỏ ghi người bệnh phải trả những khoản nào; nhắc người bệnh đọc trước khi chọn. Bản in ghi lại các
dòng này bằng chữ đỏ ở cuối trang 1 và mỗi bản (tiếng Việt, tiếng Anh) dài 2 trang.
Thông tin hành chính (họ tên, giới tính, ngày sinh, số căn cước, địa chỉ thường trú) lấy từ hồ sơ: quét QR căn cước khi
tiếp nhận để điền đúng. Khung trên trang phiếu luôn cho biết bước nào đang chờ, vai trò nào cần xác nhận.

Điều kiện để thấy nút xác nhận:

- bạn có đúng vai trò của bước đang chờ;
- bạn thấy được phiếu (phiếu thuộc khoa của bạn, hoặc do bạn lập);
- mỗi bước một người khác nhau: một tài khoản không xác nhận hai phần trên cùng một phiếu;
- các bước trước đã xác nhận xong. Bước xác nhận cuối chỉ mở khi mọi bước giữa đã xong.

Các bước xác nhận:

1. Mở phiếu. Bấm **Xác nhận: <tên bước>** (bước giữa) hoặc **Xác nhận và hoàn tất** (bước cuối).
2. Ký trong hộp vừa mở:
   - nếu đã có chữ ký mẫu (vẽ hoặc tải ảnh ở mục 1.5): hộp hiện **Ký bằng chữ ký mẫu của bạn**. Không cần ký lại. Muốn ký tay riêng lần này, bấm **Ký tay lần này**;
   - nếu chưa có chữ ký mẫu: ký vào khung bằng ngón tay, bút cảm ứng hoặc chuột. Nút xác nhận chỉ bấm được sau khi đã ký.
3. Nếu là bước cuối và quản trị đã bật gắn phiếu với lượt tiếp nhận: chọn lượt tiếp nhận (mục 2.11).
4. Bấm **Ký và xác nhận** (bước giữa) hoặc **Ký và hoàn tất** (bước cuối).

<img src="huong-dan-su-dung/27-ky-bang-chu-ky-mau.png" alt="Ký xác nhận bằng chữ ký mẫu" width="640">

*Hình 2.17. Ký xác nhận bằng chữ ký mẫu: bấm **Ký và hoàn tất** (bước giữa là **Ký và xác nhận**). Bấm **Ký tay lần này** nếu muốn ký tay.*

Chữ ký của bạn được in vào ô của bạn trên phiếu, kèm họ tên và thời điểm theo tài khoản đang đăng nhập.

**Xác nhận cả bộ.** Với bộ phiếu, bấm **Xác nhận cả bộ (… phiếu)** trên thanh bộ phiếu. Bạn ký một lần cho mọi phiếu đang đến lượt mình. Phiếu nào còn bước giữa thì được xác nhận bước đó. Phiếu nào đến bước cuối thì được hoàn tất. Bấm **Ký và xác nhận cả bộ**.

<img src="huong-dan-su-dung/28-xac-nhan-ca-bo.png" alt="Hộp xác nhận cả bộ phiếu" width="700">

*Hình 2.18. **Xác nhận cả bộ phiếu**: hộp liệt kê các phiếu đến lượt bạn. Chọn lượt tiếp nhận (nếu có), ký vào khung, rồi bấm **Ký và xác nhận cả bộ** ở cuối hộp.*

### 2.11. Chọn lượt tiếp nhận khi ký hoàn tất

Phần này chỉ có khi quản trị đã bật **Gắn phiếu với lượt tiếp nhận (HIS)** ở **Cấu hình hệ thống**. Khi đó, hộp ký hoàn tất (và hộp **Xác nhận cả bộ** khi có phiếu được hoàn tất) có bảng **Lượt tiếp nhận hôm nay (bắt buộc)**.

1. Xem bảng các lượt tiếp nhận của người bệnh trên HIS, mới nhất ở trên. Mỗi dòng có thời gian tiếp nhận, số tiếp nhận, nơi tiếp nhận, người tiếp nhận và **Các phiếu đã gắn vào** lượt đó.
2. Bấm vào dòng đúng lượt tiếp nhận mà phiếu thuộc về.
3. Phiếu thuộc lượt của ngày khác: bấm **Chọn ngày khác**, chọn từ ngày đến ngày. Bấm **Hôm nay** để quay về danh sách hôm nay. Bấm nút làm mới (biểu tượng mũi tên tròn) để tải lại danh sách.
4. Ký rồi bấm **Ký và hoàn tất** (hoặc **Ký và xác nhận cả bộ**).

<img src="huong-dan-su-dung/29-hoan-tat-chon-luot.png" alt="Ký hoàn tất có chọn lượt tiếp nhận và chữ ký mẫu" width="700">

*Hình 2.19. Ký hoàn tất: dòng lượt tiếp nhận đã chọn được tô màu. Cột **Các phiếu đã gắn vào** giúp tránh chọn nhầm lượt.*

<img src="huong-dan-su-dung/30-hoan-tat-ky-tay.png" alt="Ký hoàn tất khi chưa có chữ ký mẫu" width="700">

*Hình 2.20. Tài khoản chưa có chữ ký mẫu: chọn lượt tiếp nhận rồi ký vào khung bên dưới. Nút **Ký và hoàn tất** ở cuối hộp chỉ bấm được khi đã chọn lượt và đã ký.*

Lưu ý:

- Phần mềm tra lượt tiếp nhận trên HIS theo **mã người bệnh** (mã y tế) trong hồ sơ người bệnh. Hồ sơ chưa có mã người bệnh, hoặc tra theo mã không thấy lượt nào trong các ngày đang xem (ví dụ HIS đã cấp mã mới mà hồ sơ còn giữ mã cũ), thì phần mềm tự tra tiếp theo **số CCCD** trong hồ sơ (quyết định 125). Hồ sơ nên có ít nhất một trong hai: không có cả hai mà cũng không có gợi ý (bên dưới) thì phần mềm báo cần bổ sung hồ sơ.
- Theo mã người bệnh và số CCCD vẫn không thấy lượt nào (hoặc hồ sơ không có cả hai), phần mềm **gợi ý** các lượt của người trùng **họ tên và năm sinh** với hồ sơ (quyết định 126, khi bệnh viện đã cài đặt). Bảng gợi ý có cảnh báo vàng **Gợi ý theo họ tên và năm sinh** và thêm cột **Người bệnh trên HIS** (họ tên, mã người bệnh, năm sinh trên HIS). Các lượt này **có thể là của người khác trùng tên**: đối chiếu mã người bệnh trên HIS, thời gian và nơi tiếp nhận với người bệnh rồi mới chọn. Không đúng người thì không chọn; báo bộ phận tiếp nhận kiểm tra mã người bệnh, số CCCD trong hồ sơ. Phiếu hoàn tất bằng lượt gợi ý được ghi lại trong nhật ký hệ thống.
- Tên viết không dấu (trên HIS hoặc trong hồ sơ) vẫn được gợi ý; hai tên đều có dấu thì dấu phải giống nhau (*Dung* và *Dũng* là hai tên khác nhau). Không phân biệt chữ hoa, chữ thường và khoảng trắng thừa.
- Số tiếp nhận, thời gian, nơi tiếp nhận và người tiếp nhận được in ở chân mỗi trang PDF.
- Hồ sơ người bệnh **chưa có mã người bệnh** (mã y tế) thì khi ký hoàn tất, phần mềm tự điền mã người bệnh trên HIS của lượt vừa chọn vào hồ sơ (quyết định 127), để xuất PDF đặt được tên file. Chỉ điền ngay khi lượt đó là lượt duy nhất đã gắn với hồ sơ; hồ sơ đã có phiếu gắn lượt khác thì trang **Xuất PDF** tra lại mọi lượt đã gắn rồi mới điền. Mã có sẵn trong hồ sơ không bị thay; mã trên HIS đã thuộc hồ sơ khác thì không điền. PDF đã ký giữ thông tin người bệnh lúc trình ký.
- Bảng báo lỗi (không lấy được danh sách từ HIS): bấm **Thử lại**. Nếu chưa khắc phục ngay được, báo quản trị tạm tắt chức năng này. Sau khi tắt, bấm **Thử lại** là ký hoàn tất được (phiếu hoàn tất lúc tắt không gắn lượt tiếp nhận).
- Hôm nay chưa có lượt nào và phiếu thuộc lượt trước: bấm **Chọn ngày khác**.

### 2.12. Phiếu đã hoàn tất, xem và in PDF

Sau bước xác nhận cuối, phiếu chuyển sang **Hoàn tất**: phiếu bị khóa, không sửa được, PDF đã ký được lưu kèm mã băm (SHA-256) để phát hiện nếu file bị sửa.

![Phiếu đã hoàn tất](huong-dan-su-dung/31-phieu-hoan-tat.png)

*Hình 2.21. Phiếu hoàn tất: dòng **Lượt tiếp nhận** (khi có gắn lượt) và khung **Phiếu đã hoàn tất**. Nút **Xem PDF đã ký** ở góc phải.*

Phần **Lịch sử phiếu** ở cuối trang ghi: ai lập phiếu, lúc trình ký, người bệnh ký (kèm lời xác nhận), từng nhân viên ký xác nhận, lúc hoàn tất, và mã SHA-256 của PDF đã ký.

![Lịch sử phiếu](huong-dan-su-dung/32-lich-su-phieu.png)

*Hình 2.22. **Lịch sử phiếu**: lời xác nhận của người bệnh in đỏ; dưới cùng là mã SHA-256 của PDF đã ký.*

Xem và in PDF:

1. Bấm **Xem PDF** (phiếu chưa hoàn tất) hoặc **Xem PDF đã ký** (phiếu hoàn tất).
2. PDF hiện trong cửa sổ. Dùng nút in hoặc tải trên thanh công cụ của PDF, hoặc bấm **Tải PDF** ở cuối cửa sổ rồi in file đã tải.
3. Trên điện thoại, máy tính bảng Android (Chrome, Samsung Internet), trình duyệt không hiện được PDF ngay trong trang: cửa sổ báo *Trình duyệt trên thiết bị này không hiện được PDF ngay trong trang*. Bấm **Tải PDF**, rồi mở file vừa tải (thông báo tải xuống của trình duyệt, hoặc thư mục *Tải xuống*) bằng ứng dụng xem PDF của máy để xem hoặc in (quyết định 124). Máy dùng chung thì xem xong nên xóa file đã tải.

![Cửa sổ xem PDF](huong-dan-su-dung/33-xem-pdf.png)

*Hình 2.23. Cửa sổ xem PDF: thanh công cụ của PDF có nút tải và in. Nút **Tải PDF** ở góc dưới bên phải.*

<img src="huong-dan-su-dung/34-pdf-trang-chu-ky.png" alt="Trang chữ ký trên PDF đã ký" width="620">

*Hình 2.24. Phần chữ ký trên PDF: chữ ký người bệnh kèm lời xác nhận (chữ đỏ), dòng "Ký chung một lần cho 4 phiếu", chữ ký từng nhân viên. Chân trang có số phiếu và lượt tiếp nhận (phần giữa trang trống đã được lược bớt).*

### 2.13. Trả về nháp, hủy phiếu

**Trả về nháp** (phiếu đang **Chờ ký**, chưa hoàn tất): dùng khi cần sửa nội dung.

1. Bấm **Trả về nháp**, rồi bấm **Trả về nháp** trong hộp hỏi lại.
2. Nếu người bệnh đã ký, chữ ký của người bệnh bị bỏ. Sau khi sửa, phải trình ký và ký lại.

**Hủy phiếu** (phiếu **Nháp** hoặc **Chờ ký**): dùng khi phiếu lập nhầm, không dùng nữa.

1. Bấm **Hủy phiếu**.
2. Nhập lý do (ít nhất 5 ký tự).
3. Bấm **Hủy phiếu** trong hộp.

<img src="huong-dan-su-dung/35-huy-phieu.png" alt="Hộp hủy phiếu" width="520">

*Hình 2.25. Hủy phiếu: phải ghi lý do. Phiếu đã hủy không dùng được nữa; muốn làm lại thì lập phiếu mới.*

Phiếu đã **Hoàn tất** không trả về nháp, không hủy được. Muốn thay đổi, trưởng khoa (hoặc quản trị) thu hồi phiếu, rồi lập phiếu thay thế (mục 4.1, 4.2).

### 2.14. Danh sách phiếu

Bấm **Ngoại trú** → **Phiếu đăng ký khám bệnh ngoại trú** trên menu để xem các phiếu bạn được phép xem. Giấy cam kết nhập viện nội trú có danh sách riêng ở menu **Nội trú** (mục 2.17), dùng giống danh sách này.

- Ô tìm: gõ **họ tên** người bệnh, **số CCCD** (đủ 12 số), số phiếu hoặc mã người bệnh, rồi nhấn **Enter**. Tìm theo họ tên (quyết định 116): gõ có dấu hay không dấu đều được, gõ một phần họ tên cũng được, các chữ không cần liền nhau hay đúng thứ tự. Ví dụ `pham dung`, `Dung Phạm` hay `thi dung` đều ra phiếu của *Phạm Thị Dung*.
- **Quét CCCD**: bấm nút rồi quét mã QR trên CCCD của người bệnh (máy quét 2D, camera hoặc chụp ảnh, như khi lập phiếu). Danh sách chỉ còn phiếu của người bệnh đó, phía trên ghi tên người bệnh vừa quét.
- **Xác nhận ký nhanh**: tài khoản có quyền ký phiếu phía bệnh viện thấy nút **Xác nhận** nền cam ở cuối dòng phiếu người bệnh đã ký xong, đang chờ bệnh viện xác nhận. Bấm nút là mở ngay hộp ký xác nhận (chữ ký mẫu hoặc ký tay, chọn lượt tiếp nhận nếu bệnh viện bật), không phải mở phiếu. Chưa đến lượt bạn thì hộp nói rõ phiếu đang chờ vai trò nào, tài khoản của bạn có vai trò đó chưa (quyết định 205), và có liên kết **Mở phiếu**. Phiếu người bệnh chưa ký thì chưa có nút (quyết định 117).
- Lọc theo **Trạng thái**, **Mẫu phiếu**, khoảng ngày lập (**Từ ngày** – **Đến ngày**).
- **Phiếu chờ bệnh viện ký xác nhận** (quyết định 117): ở ô **Trạng thái**, chọn **Chờ bệnh viện ký xác nhận** để chỉ còn phiếu người bệnh đã ký xong mà bệnh viện chưa ký xác nhận. Bấm **Xác nhận** ở từng dòng để ký, chọn lượt tiếp nhận khi bệnh viện bật gắn lượt tiếp nhận. Chọn **Chờ người bệnh ký** để xem phiếu người bệnh chưa ký, **Chờ ký (tất cả)** để xem cả hai. Cột **Trạng thái** của phiếu chờ ký ghi rõ dòng nhỏ **Chờ người bệnh ký** hay **Chờ bệnh viện xác nhận**.
- Bấm số phiếu (hoặc bấm đúp vào dòng) để mở phiếu.
- **Chép thông tin**: nút viền xanh dương ở cuối dòng của phiếu, để đưa thông tin trên phiếu sang HIS mà không phải gõ lại. Cách dùng và hình nút này ở [mục 2.16](#chep-thong-tin).

![Danh sách phiếu đăng ký khám bệnh ngoại trú](huong-dan-su-dung/36-danh-sach-phieu.png)

*Hình 2.26. Danh sách phiếu: bộ lọc ở trên, cột **Trạng thái** có màu để dễ phân biệt. Cuối dòng có nút **Chép thông tin** viền xanh dương; phiếu chờ bệnh viện xác nhận có thêm nút **Xác nhận** nền cam (quyết định 199).*

### 2.15. Phiếu người bệnh tự làm tại kiosk

Phiếu người bệnh tự làm tại kiosk (phần 3.2) đã có chữ ký người bệnh, thuộc khoa đặt máy kiosk và chờ nhân viên xác nhận. Trên thanh bộ phiếu và trang phiếu có nhãn:

- **Lập tại kiosk · quét CCCD** hoặc **Lập tại kiosk · nhập mã y tế/CCCD**: đối chiếu CCCD của người bệnh trước khi xác nhận;
- **Lập tại kiosk · tự khai** (màu cam): người bệnh tự khai, chưa đối chiếu hồ sơ. Kiểm tra kỹ giấy tờ tùy thân và thông tin hành chính trước khi xác nhận.

Kiểm tra xong, bấm **Xác nhận cả bộ (… phiếu)** như mục 2.10.

Người bệnh báo kiosk ghi *"Máy chưa nhận được kết quả lưu phiếu"* (quyết định 129: kiosk không nhận được trả lời rõ ràng khi lưu, ví dụ chờ quá 40 giây, mất kết nối giữa chừng, máy chủ báo lỗi): mở **Danh sách phiếu**, lọc **Chờ bệnh viện ký xác nhận**, tìm theo họ tên người bệnh. Thấy bộ phiếu lập tại kiosk đúng lúc người bệnh làm là phiếu **đã lưu**, người bệnh không cần ký lại. Không thấy thì mời người bệnh làm lại trên kiosk (hoặc lập phiếu tại quầy). Người bệnh đã ký lại nên có hai bộ giống nhau thì giữ một bộ, **Hủy phiếu** các phiếu của bộ thừa (mục 2.13, lý do ví dụ *"Trùng do kiosk ký lại"*). Người bệnh tự khai không có số CCCD mà ký lại thì còn thêm một hồ sơ người bệnh trùng (cùng họ tên, ngày sinh), phần mềm chưa xóa hay gộp được hồ sơ: vì vậy luôn kiểm tra trước khi cho ký lại. Lỗi này lặp lại thì báo bộ phận CNTT (hướng dẫn triển khai mục 11: xem lỗi ở máy chủ hay ở đường mạng, hay gặp nhất là Wi-Fi tại chỗ đặt máy).

![Bộ phiếu lập tại kiosk](huong-dan-su-dung/37-phieu-tu-kiosk.png)

*Hình 2.27. Bộ phiếu do người bệnh tự làm tại kiosk: nhãn **Lập tại kiosk · quét CCCD** và lời nhắc đối chiếu CCCD.*

<a id="chep-thong-tin"></a>

### 2.16. Chép thông tin sang phần mềm khác

Sao chép (copy) thông tin trên phiếu đăng ký khám bệnh sang màn hình tiếp nhận của HIS (hệ thống bệnh viện) mà không phải gõ lại (quyết định 197). Phần mềm chỉ chép nội dung, không chép tên ô. Các ô xếp theo thứ tự của màn hình tiếp nhận. Ai xem được phiếu thì dùng được.

#### Cách chép hằng ngày

1. Vào **Ngoại trú → Phiếu đăng ký khám bệnh ngoại trú**. Tìm người bệnh (gõ họ tên rồi nhấn **Enter**, hoặc bấm **Quét CCCD**), bấm nút viền xanh dương **Chép thông tin** ở cuối dòng. Khung chép mở ra bên phải. Có người trùng họ tên thì xem mã người bệnh dưới tên, hoặc quét CCCD cho chắc. Một người có nhiều phiếu thì lấy dòng trên cùng, đó là phiếu mới nhất.
2. Đối chiếu **họ tên, ngày sinh** ở đầu khung với hồ sơ đang mở trên HIS. Khác người thì không dán. Người bệnh mới, HIS còn trống, thì đối chiếu với CCCD hoặc hỏi lại người bệnh.
3. Nhấn **Enter**, hoặc bấm nút xanh **Chép tiếp**. Ô ghi trên nút được chép và có dấu ✓, nút chuyển ngay sang ô kế tiếp. Dòng **Vừa chép** dưới nút cho biết sắp dán ô nào.
4. Nhấn **Alt+Tab** sang HIS, bấm vào ô cần dán, nhấn **Ctrl+V**. Họ tên người bệnh dán vào ô vàng bên phải **Mã người bệnh**, không dán vào ô **Họ và tên** của người liên hệ. Ô nào trên HIS mang tên khác thì xem bảng *Ô nào dán vào ô nào của HIS* ở dưới.
5. Nhấn **Alt+Tab** quay lại, nhấn **Enter** để chép ô kế tiếp. Các nhóm nằm dưới **Thẻ BHYT** (**Thông tin khác trên phiếu**, và **Người đại diện ký thay** nếu có) không có trên màn hình tiếp nhận, không phải chép.

![Danh sách phiếu và khung Chép thông tin](huong-dan-su-dung/chep-thong-tin.png)

*Hình 2.28. Số 1: nút **Chép thông tin** viền xanh dương ở cuối dòng. Số 2: họ tên, ngày sinh để đối chiếu. Số 3: nút **Chép tiếp**, ghi ô sắp chép.*

#### Để không nhầm người bệnh

- **Khung chép không tự đổi theo HIS.** HIS sang người khác thì về danh sách bấm **Chép thông tin** ở dòng của người đó.
- **Đổi người bệnh thì chép ô mới rồi mới dán.** Khung báo *Bộ nhớ tạm vẫn là … của …* nghĩa là nội dung chờ dán vẫn là của lần chép trước.
- Phiếu để trống ô nào thì khung bỏ qua ô đó: xem dòng **Vừa chép** trước khi dán.
- Đầu khung ghi **Đã hủy**, **Đã thu hồi**: tìm phiếu khác. Ghi **Nháp**: phiếu chưa hoàn tất, xem lại trước khi nhập.
- Tìm hoặc quét CCCD người khác thì khung thôi hiện người trước, chờ bấm **Chép thông tin** ở dòng của người cần chép.

#### Cửa sổ nhỏ nổi trên HIS, không cần Alt+Tab

1. Bấm **Cửa sổ nhỏ** ở cuối khung chép. Khung tách ra và luôn nằm trên HIS. Nó che ô cần dán thì kéo thanh trên cùng sang chỗ khác.
2. Bấm nút xanh trên cửa sổ nhỏ, bấm vào ô của HIS, nhấn **Ctrl+V**. Lặp lại cho ô kế tiếp.
3. HIS sang người khác thì về trang danh sách bấm **Chép thông tin** ở dòng của người đó, rồi xem lại họ tên, ngày sinh trên cửa sổ nhỏ.
4. Xong thì bấm **Về trang** ở cuối cửa sổ nhỏ. Không thấy nút này thì cuộn xuống.

![Cửa sổ nhỏ nổi trên màn hình tiếp nhận](huong-dan-su-dung/chep-thong-tin-cua-so-nho.png)

*Hình 2.29. Cửa sổ nhỏ nổi trên màn hình tiếp nhận (màn hình vẽ giả lập, dữ liệu giả; màn hình HIS của bạn trông khác).*

Có trên Chrome và Edge ở máy tính. Giữ nguyên trang danh sách phiếu: chuyển sang trang khác thì cửa sổ nhỏ tự đóng.

#### Ô nào dán vào ô nào của HIS

| Khung chép | Màn hình tiếp nhận của HIS |
|---|---|
| Họ và tên | Ô vàng bên phải **Mã người bệnh** |
| Ngày sinh | **Sinh ngày** |
| Số nhà, đường | **Địa chỉ**, ô đầu |
| Phường/xã, tỉnh | **Địa chỉ**, ô thứ hai |
| Địa chỉ thường trú (khi phiếu không ghi rõ xã, phường nên khung không tách thành hai ô trên) | **Địa chỉ**, ô đầu; ô thứ hai chọn hoặc gõ tay |
| Số CCCD, Ngày cấp CCCD | **CMND/CCCD**, **Ngày cấp** |
| Họ tên, quan hệ, điện thoại người nhà | **Thông tin người liên hệ**: **Họ và tên**, **Quan hệ GĐ**, **Điện thoại** |
| Người liên hệ khẩn cấp (chỉ có khi khác người nhà) | Không có ô riêng, không dán đè lên người nhà. Bấm thẳng vào **Mã thẻ BHYT** trên khung để chép tiếp |
| Mã thẻ BHYT | **Số BHYT** |

Các ô còn lại trùng tên. Ô nào của HIS không nhận nội dung dán (ô chọn từ danh sách) thì chọn tay, rồi báo Phòng CNTT tên ô đó.

#### Khung chép: khi cần làm khác

| Muốn | Làm |
|---|---|
| Chép riêng một ô | Bấm vào ô đó, ví dụ **Số CCCD**. Nhấn **Enter** tiếp thì chép ô chưa chép nằm dưới. Còn sót ô ở trên thì bấm vào ô trên cùng chưa có dấu ✓, rồi nhấn **Enter** tiếp |
| Bỏ qua một ô | Nhấn **↓**, rồi **Enter** |
| Dán nhầm một ô | Xóa chỗ dán nhầm trên HIS, bấm vào ô đó trên khung để chép lại. Khung vẫn giữ chỗ đang dở |
| Dán nhầm nhiều ô liền nhau | Xóa chỗ dán nhầm trên HIS. Trên khung nhấn **↑** lùi về ô sai đầu tiên, rồi **Enter**. Khung đi tiếp từ ô đó |
| Xem đủ số CCCD, thẻ BHYT, điện thoại | Bấm **Hiện đủ số**. Trên khung số được che bớt, chép ra vẫn đủ số |
| Phiếu vừa được sửa | Bấm lại **Chép thông tin** ở dòng đó để lấy nội dung mới. Ô nào đổi nội dung thì mất dấu ✓: bấm vào ô đó để chép lại |
| Sang phiếu ở dòng trên, dòng dưới | Bấm **‹**, **›** ở cuối khung |
| Khung che mất nút **Chép thông tin**, **Quét CCCD** (màn hình nhỏ) | Bấm **×** đóng khung, rồi bấm nút cần dùng. Hoặc dùng **Cửa sổ nhỏ**, kéo sang chỗ không che nút |
| Dán vào Excel | Ở **Kiểu chép khối** chọn **Một hàng Excel**, bấm **Chép cả khối** hoặc **Chép cả phiếu**, sang Excel bấm một ô rồi **Ctrl+V**: mỗi nội dung một cột, ô trống vẫn giữ cột. Chép riêng số CCCD, điện thoại sang Excel sẽ mất số 0 đầu |
| Đóng khung | Bấm **×** ở đầu khung |
| Rời máy dùng chung | Bấm đúp vào chữ **Số phiếu** ở đầu bảng danh sách để bôi đen, rồi nhấn **Ctrl+C**, để thay nội dung còn chờ dán. Đừng bôi chữ trên khung chép. Đăng xuất không xóa nội dung này |
| Không thấy nút **Chép thông tin** | Trên máy tính, nhấn **Ctrl+F5** để tải giao diện mới. Trên điện thoại, nút chỉ có biểu tượng hai tờ giấy |

Trên HIS, **Chép cả khối** và **Chép cả phiếu** dồn hết vào một ô đang chọn, nên nhập HIS thì chép từng ô. Mỗi lần mở khung được ghi vào nhật ký hệ thống.

#### Đặt phím tắt cho khung chép

1. Bấm **Phím tắt** ở cuối khung chép. Đang ở cửa sổ nhỏ thì bấm **Về trang** trước.
2. Ở dòng cần đặt, bấm **Đặt phím**, rồi nhấn phím muốn dùng. Ví dụ **F2** cho *Họ và tên*, **F3** cho *Số CCCD*. Đổi phím thì bấm vào tên phím đang ghi ở dòng đó rồi nhấn phím mới. Bỏ phím thì bấm **Bỏ**.
3. Bấm **Xong**. Từ đó nhấn **F2** là chép họ tên.

<img src="huong-dan-su-dung/chep-thong-tin-phim-tat.png" alt="Hộp Phím tắt của khung chép" width="420">

*Hình 2.30. Hộp **Phím tắt của khung chép**: F2 cho Họ và tên, F3 cho Số CCCD.*

- Dùng được F1 đến F10 (trừ F5), chữ và số; giữ thêm được **Alt** hoặc **Shift**. Phím được nhớ theo tài khoản của bạn trên máy đó.
- Phím chỉ chạy khi khung đang mở và đang đứng ở trang danh sách hoặc ở cửa sổ nhỏ. **Đang ở HIS mà nhấn thì không chép được gì, Ctrl+V sẽ dán nội dung cũ.**
- Trên khung, **Ctrl+C** khi không bôi chữ nào cũng là chép ô kế tiếp.

<a id="cam-ket-nhap-vien"></a>

### 2.17. Giấy cam kết nhập viện nội trú

Dùng khi người bệnh từ Khoa Cấp cứu vào nội trú (mẫu 40/BV2). **Người bệnh ký trước, nhân viên y tế ký sau** và gắn giấy vào lượt tiếp nhận, giống phiếu đăng ký khám. Các bước, nút bấm cũng giống, chỉ khác menu.

1. Bấm **Nội trú** → **Giấy cam kết nhập viện nội trú**, bấm **Lập phiếu**. Chọn người bệnh, rồi bấm **Lập phiếu** ở dòng mẫu 40-BV2 (chi tiết ở mục 2.4).
2. Điền nội dung. Dân tộc, nghề nghiệp, địa chỉ, điện thoại, thẻ BHYT tự điền từ hồ sơ nếu hồ sơ đã có: xem lại, rồi điền các ô có dấu **(\*)** còn trống, thường là **Quốc tịch** và **Tôn giáo**. Ở các ô **Giấy tờ nộp khi nhập viện**, chọn **Có** hoặc **Không** cho từng loại.
3. Bấm **Trình ký**, đưa máy cho người bệnh hoặc hiện mã QR (mục 2.8). Người bệnh đọc giấy rồi ký, không phải chọn gì thêm.
4. Nhân viên bấm **Xác nhận và hoàn tất**, chọn lượt tiếp nhận (mục 2.11), rồi bấm **Ký và hoàn tất**. Chữ ký này in ở ô **Người cung cấp thông tin**, cuối phần II của giấy.

![Lập giấy cam kết nhập viện nội trú](huong-dan-su-dung/cam-ket-nhap-vien.png)

*Hình 2.31. Điền giấy cam kết nhập viện (dữ liệu giả lập).*

- **Thân nhân ký thay:** thêm người đại diện vào hồ sơ (mục 2.3), rồi chọn **Người đại diện ký thay** trước khi trình ký.
- **Không thấy menu Nội trú:** tải lại trang. Vẫn không thấy thì mẫu chưa phát hành hoặc chưa mở cho khoa của bạn, báo người quản lý mẫu phiếu.
- **Không thấy giấy đã lập:** tìm ở menu **Nội trú**. Lập bằng nút **Lập phiếu** của danh sách phiếu đăng ký khám hay của hồ sơ người bệnh thì giấy vẫn nằm ở menu **Nội trú**, không nằm trong danh sách phiếu đăng ký khám.
- **Chọn lượt tiếp nhận:** lấy lượt người bệnh vào Cấp cứu lần này. Vào viện từ hôm trước thì bấm **Chọn ngày khác**, đừng tiếp nhận lại trên HIS: giấy gắn lượt khác thì không tìm được bệnh án nội trú để đẩy lên.
- **Đẩy lên HIS** (mục 6.5): giấy nằm trong bệnh án nội trú, nên gửi sau khi khoa đã làm bệnh án nội trú trên HIS.
- Bản in dài 4 trang A4. Chép thông tin, hủy, thu hồi, phiếu thay thế, xuất PDF dùng như phiếu đăng ký khám.

---

<a id="nguoi-benh"></a>

## 3. Người bệnh

Phần này mô tả màn hình người bệnh (hoặc người đại diện) nhìn thấy. Nhân viên nên đọc để hướng dẫn người bệnh.

### 3.1. Ký trên điện thoại

Nhân viên mở chế độ ký (mục 2.8) rồi đưa máy cho người bệnh, hoặc hiện mã QR để người bệnh ký trên điện thoại của mình. Màn hình ký không có menu. Có thể cầm dọc. Xoay ngang thì khung ký rộng hơn.

**Ký trên điện thoại của mình (quét mã QR)**

1. Mở camera điện thoại, quét mã QR trên màn hình của nhân viên, chạm vào đường dẫn hiện ra.
2. Nhập **ngày sinh của người bệnh** (người đại diện ký thay cũng nhập ngày sinh của người bệnh), ví dụ gõ 12031985 cho 12/03/1985. Chạm **Mở phiếu**. Nhập sai thì màn hình báo còn mấy lần thử; sai 5 lần thì mã bị hủy, nhờ nhân viên tạo mã mới.
3. Đọc phiếu, chọn ý kiến (nếu phiếu có hỏi), ghi lời xác nhận và ký như hướng dẫn bên dưới.
4. Màn hình *"Đã ghi nhận chữ ký"* hiện ra là xong. Có thể đóng trang. Mã chỉ dùng một lần; điện thoại khác quét lại mã cũng không mở được.

<p>
<img src="huong-dan-su-dung/48-dt-rieng-ngay-sinh.png" alt="Điện thoại người bệnh: nhập ngày sinh để mở phiếu" width="200">
<img src="huong-dan-su-dung/48-dt-rieng-noi-dung.png" alt="Điện thoại người bệnh: nội dung phiếu" width="200">
<img src="huong-dan-su-dung/49-dt-rieng-ky-ten.png" alt="Điện thoại người bệnh: lời xác nhận và chữ ký" width="200">
<img src="huong-dan-su-dung/49-dt-rieng-ky-xong.png" alt="Điện thoại người bệnh: đã ký xong" width="200">
</p>

*Hình 3.1a. Trên điện thoại của người bệnh, từ trái sang: nhập ngày sinh; đọc phiếu; ghi lời xác nhận và ký; đã ký xong. Lỡ tải lại trang thì phiếu mở lại, không phải nhập lại ngày sinh.*

**Ký một bộ phiếu (nhiều phiếu, ký một lần)**

1. Màn hình **Ký … phiếu một lần** liệt kê **Các phiếu cần ký**. Chạm **Xem nội dung phiếu** để đọc từng phiếu. Chạm lần nữa để thu gọn.
2. Phiếu nào có câu hỏi ý kiến thì chọn câu trả lời, ví dụ **Đồng ý (Agree)** hoặc **Không đồng ý (Disagree)**.
3. Ở phần **Chữ ký của người bệnh cho cả … phiếu**, ghi lời xác nhận: chạm một câu gợi ý (ví dụ *"Tôi đã nghe, hiểu và đồng ý"*), hoặc tự viết vào ô bên dưới. Ô có dấu * đỏ là bắt buộc.
4. Ký vào khung bằng ngón tay hoặc bút cảm ứng. Ký hỏng thì chạm **Ký lại**.
5. Chạm **Xác nhận chữ ký cho cả … phiếu**. Nút chỉ chạm được khi đã chọn đủ ý kiến, đã ghi lời xác nhận (nếu bắt buộc) và đã ký. Dòng chữ dưới nút cho biết còn thiếu gì.
6. Màn hình báo **Đã ký xong … phiếu**. Đưa máy lại cho nhân viên.

<p>
<img src="huong-dan-su-dung/40-ky-ca-bo-dien-thoai.png" alt="Danh sách phiếu cần ký trên điện thoại" width="260">
<img src="huong-dan-su-dung/41-xem-noi-dung-dien-thoai.png" alt="Xem nội dung một phiếu trên điện thoại" width="260">
</p>

*Hình 3.1. Trái: danh sách phiếu cần ký. Phải: chạm **Xem nội dung phiếu** để đọc nội dung (chỉ đọc).*

<p>
<img src="huong-dan-su-dung/42-chon-y-kien-dien-thoai.png" alt="Chọn ý kiến Đồng ý hoặc Không đồng ý" width="260">
<img src="huong-dan-su-dung/43-ky-ten-dien-thoai.png" alt="Lời xác nhận và khung ký trên điện thoại" width="260">
</p>

*Hình 3.2. Trái: phiếu có hỏi ý kiến, đã chọn **Đồng ý (Agree)**. Phải: chọn lời xác nhận (hiện chữ đỏ trong ô), ký vào khung, chạm **Xác nhận chữ ký cho cả 2 phiếu**.*

<p>
<img src="huong-dan-su-dung/44-ky-xong-dien-thoai.png" alt="Đã ký xong" width="260">
<img src="huong-dan-su-dung/45-thoat-che-do-ky.png" alt="Nhân viên đăng nhập để thoát chế độ ký" width="260">
</p>

*Hình 3.3. Trái: **Đã ký xong 4 phiếu**, đưa máy lại cho nhân viên. Phải: nhân viên nhập mật khẩu, bấm **Đăng nhập và thoát chế độ ký**.*

**Ký một phiếu lẻ**

Giống như trên nhưng chỉ có một phiếu: phần **Nội dung phiếu (chỉ đọc)** ở trên, phần ký ở dưới. Phiếu có câu hỏi ý kiến thì chọn **Đồng ý** hoặc **Từ chối** (hoặc nhãn riêng của phiếu). Chạm **Xác nhận chữ ký**. Màn hình báo **Đã ghi nhận chữ ký**.

Khi người đại diện ký thay, dòng **Người ký** ghi rõ *"…, ký thay cho người bệnh …"*.

<p>
<img src="huong-dan-su-dung/46-ky-mot-phieu-dien-thoai.png" alt="Ký một phiếu: nội dung chỉ đọc" width="260">
<img src="huong-dan-su-dung/47-ky-ten-nguoi-dai-dien.png" alt="Người đại diện ký thay" width="260">
</p>

*Hình 3.4. Trái: phiếu lẻ, nội dung chỉ đọc ở trên. Phải: người đại diện ký thay cho người bệnh là trẻ em.*

**Điểm chỉ thay chữ ký trên máy tính của bệnh viện** (quyết định 132)

Khi nhân viên mở chế độ ký trên máy tính Windows có máy đọc vân tay, dưới khung ký có thêm nút **Điểm chỉ thay chữ ký**. Nút chỉ có khi **chính người bệnh ký** (phiếu do người đại diện ký thì ký tay) và máy đọc sẵn sàng; không có nút thì ký tay như thường. Ký trên điện thoại (của bệnh viện hoặc của người bệnh qua mã QR) không điểm chỉ được.

Người bệnh không ký được, hoặc quen điểm chỉ, chạm nút này (nét đã ký trong khung bị bỏ) rồi làm như ở kiosk (mục 3.2, *Điểm chỉ thay chữ ký*):

1. Đọc màn hình **Đồng ý lấy dấu vân tay để điểm chỉ**, chạm **Tôi đồng ý**. Không muốn điểm chỉ thì chạm **Ký tay thay**.
2. Đặt ngón tay ghi trên màn hình (mặc định **ngón trỏ phải**) lên mặt kính máy đọc, chạm **Lấy dấu**. Chưa rõ thì **Lấy lại**; muốn ngón khác thì **Dùng ngón khác**.
3. Chọn đồng ý hoặc không đồng ý, lời xác nhận (nếu phiếu có) như khi ký tay, rồi chạm **Xác nhận bằng điểm chỉ** (bộ phiếu: **Xác nhận bằng điểm chỉ cho cả … phiếu**).

Màn hình báo *"Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay."*, *"Chỉ người bệnh tự ký mới điểm chỉ được…"*, *"Nội dung đồng ý đã thay đổi. Vui lòng ký tay."* hoặc *"Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay."* thì màn hình tự quay về khung ký tay: người bệnh ký tên như thường. Phiếu in và trang chi tiết phiếu ghi như điểm chỉ tại kiosk.

### 3.2. Tự làm phiếu tại kiosk

Máy kiosk là màn hình cảm ứng 32 inch đặt dọc, có máy quét mã QR gắn bên dưới, camera, hoặc cả hai. Kiosk cũng chạy trên máy tính bảng hoặc điện thoại; khi đó người bệnh gõ bằng bàn phím của máy (xem **Kiosk trên máy tính bảng, điện thoại** bên dưới). Người bệnh làm 3 bước: **Nhận diện**, **Trả lời**, **Ký tên**. Thanh bước ở đầu màn hình cho biết đang ở bước nào.

**Bước 1: Nhận diện.** Trên màn hình đầu, chạm một trong ba cách:

- **Quét CCCD** (nhanh nhất): lật thẻ sang mặt có mã QR, đưa mã QR lại gần đèn đỏ của máy quét, giữ yên 1–2 giây. Nghe tiếng "bíp" là xong, máy tự chuyển sang bước sau. Máy chỉ đọc chữ trong mã QR, không chụp hay lưu ảnh thẻ.
  Kiosk có camera thì màn hình hiện khung hình camera: đưa mã QR vào khung vuông trên màn hình, cách camera khoảng một gang tay, giữ yên 1–2 giây. Đọc xong máy tự chuyển sang bước sau. Máy quét bên dưới (nếu có) vẫn dùng được cùng lúc. Hình từ camera chỉ dùng để đọc mã ngay trên máy, không lưu, không gửi đi.
  Quét khoảng 8 giây (quản trị đổi được ở *Cài đặt → Kiosk*, 0–60 giây) chưa được thì dưới khung camera hiện dòng chữ nhỏ **"Quét mãi chưa được? Chạm để chụp ảnh mã QR"**: chạm vào, màn hình đếm ngược 3–2–1 (giữ yên thẻ, mã QR trong khung vuông), kiosk chụp ảnh từ chính camera đó rồi đọc mã. Không mở thư mục hay ứng dụng khác của máy; ảnh chỉ đọc ngay trên máy, không lưu, không gửi đi. Chưa đọc được thì kiosk hướng dẫn chụp lại.
  Kiosk là máy tính bảng (có camera trước và camera sau): kiosk mở camera trước, hướng về người bệnh; người bệnh không đổi được camera. Muốn dùng camera sau (ví dụ máy đặt trên giá, camera sau hướng xuống chỗ đặt thẻ), nhân viên **giữ biểu tượng bệnh viện 3 giây**, trong hộp **Dành cho nhân viên** chọn **Camera sau** ở mục **Camera quét thẻ căn cước**, rồi bấm **Đóng** (Hình 3.10). Kiosk dùng ngay camera vừa chọn và nhớ cho mọi lượt sau, riêng với lựa chọn ở màn hình nhân viên. Camera đã chọn đang bận thì lượt đó kiosk mở camera trước, không báo lỗi. Kiosk chỉ có một camera (màn hình 32 inch có webcam) thì hộp không có mục chọn camera.
  Mã QR căn cước trên ứng dụng VNeID cũng quét được như mã trên thẻ. Máy quét gõ sai chữ có dấu thì kiosk tự sửa; địa chỉ không sửa được hoặc bị mất chữ có dấu thì kiosk bỏ qua, không lưu chữ hỏng vào hồ sơ và phiếu. Họ tên bị mất chữ có dấu mà bệnh viện chưa có hồ sơ thì kiosk báo *"Máy chưa đọc đúng họ tên có dấu trên thẻ…"* và mời chọn **Nhập thông tin**; đã có hồ sơ thì kiosk dùng họ tên trong hồ sơ.
- **Nhập mã y tế hoặc số CCCD**: chọn **Mã y tế** hoặc **Số CCCD**, nhập bằng bàn phím số trên màn hình, chạm **Ô tiếp**, nhập **Ngày sinh (ngày/tháng/năm)**, chạm **Lấy thông tin**. Máy chỉ hiện thông tin khi ngày sinh khớp hồ sơ. Trên máy tính bảng, điện thoại: bàn phím số của máy tự mở; gõ mã, chạm phím Enter của bàn phím (phím **Tiếp**, **Đi** hoặc mũi tên, tùy máy) để sang ô ngày sinh; gõ ngày sinh rồi chạm phím Enter để lấy thông tin (iPhone không có phím này trên bàn phím số, xem **Kiosk trên máy tính bảng, điện thoại** bên dưới).
- **Nhập thông tin** (khi không quét được thẻ hoặc chưa có mã y tế): nhập **Số CCCD** (nếu có) và **Ngày sinh** trước. Đủ hai ô thì máy tự tìm hồ sơ trong phần mềm và trên HIS (quyết định 192). Có hồ sơ thì hiện màn hình xác nhận thông tin, không phải nhập tiếp. Chưa có thì nhập tiếp **Họ và tên**, **Giới tính**, **Số điện thoại**, **Địa chỉ thường trú**, rồi chạm **Tiếp tục**. Ngày sinh phải khớp hồ sơ thì máy mới hiện thông tin. Máy báo **Số CCCD này đã có hồ sơ với ngày sinh khác** thì kiểm tra lại hai ô; đã đúng thì xóa ô **Số CCCD** để tự khai, hoặc đến quầy để nhân viên xem lại ngày sinh trong hồ sơ (quyết định 195). Bàn phím trên màn hình giống bàn phím điện thoại: gõ Telex (*nguyeenx* thành *nguyễn*), phím mũi tên lên để viết hoa một chữ, phím **123** để gõ số và ký hiệu, phím xóa ở góc phải. Không quen Telex thì gõ chữ rồi chạm phím dấu ở hàng trên cùng (*ă â đ…*, *sắc, huyền, hỏi, ngã, nặng*). Đầu câu, đầu mỗi từ của họ tên và địa chỉ tự viết hoa. Trên máy tính bảng, điện thoại: gõ bằng bộ gõ tiếng Việt của máy như khi nhắn tin; phím Enter của bàn phím sang ô sau, ở ô **Địa chỉ thường trú** thì gửi thông tin.

<p>
<img src="huong-dan-su-dung/50-kiosk-trang-dau.png" alt="Kiosk: màn hình đầu" width="250">
<img src="huong-dan-su-dung/51-kiosk-quet-cccd.png" alt="Kiosk: quét CCCD" width="250">
<img src="huong-dan-su-dung/51b-kiosk-quet-camera.png" alt="Kiosk có camera: quét CCCD bằng camera" width="250">
</p>

*Hình 3.5. Trái: màn hình đầu, chọn cách lấy thông tin. Giữa: kiosk chỉ có máy quét, hướng dẫn đưa mã QR trên thẻ vào máy quét. Phải: kiosk có camera, khung hình camera (lật như soi gương) với khung vuông chỉ chỗ đưa mã QR.*

<p>
<img src="huong-dan-su-dung/52-kiosk-nhap-ma.png" alt="Kiosk: nhập mã y tế và ngày sinh" width="250">
<img src="huong-dan-su-dung/53-kiosk-tu-khai.png" alt="Kiosk: tự nhập thông tin" width="250">
</p>

*Hình 3.6. Trái: nhập mã y tế và ngày sinh bằng bàn phím số. Phải: tự nhập thông tin; ô có dấu * là bắt buộc.*

Sau khi nhận diện, màn hình hỏi **Đây có phải thông tin của ông/bà?**. Chạm **Đúng, tiếp tục**. Nếu không đúng, chạm **Không phải tôi** để về màn hình đầu. Hồ sơ chưa có số điện thoại thì máy yêu cầu nhập số điện thoại.

Nếu ông/bà đã làm các phiếu này gần đây, máy hỏi **Thông tin của ông/bà có thay đổi so với lần trước không?**:

- **Không thay đổi, giữ như lần trước**: máy dùng lại câu trả lời lần trước (không hiện lại câu trả lời cũ), chỉ hỏi các câu còn lại;
- **Có thay đổi, trả lời lại**: trả lời lại từ đầu.

Câu Đồng ý/Không đồng ý, câu người ký chọn khi ký (hình thức khám chữa bệnh) và chữ ký luôn làm lại.

<p>
<img src="huong-dan-su-dung/54-kiosk-xac-nhan-thong-tin.png" alt="Kiosk: xác nhận thông tin" width="250">
<img src="huong-dan-su-dung/55-kiosk-lan-truoc.png" alt="Kiosk: hỏi thông tin có thay đổi so với lần trước" width="250">
</p>

*Hình 3.7. Trái: kiểm tra thông tin của mình, chạm **Đúng, tiếp tục**. Phải: câu hỏi giữ như lần trước hay trả lời lại.*

**Bước 2: Trả lời.** Mỗi màn hình một câu hỏi.

- Phía trên có danh sách **Phiếu của ông/bà hôm nay** (đã trả lời, đang làm, chưa làm) và thứ tự câu hỏi, ví dụ **Câu 2/6**.
- Câu có lựa chọn: chạm vào nút lớn. Câu cần gõ chữ: dùng bàn phím trên màn hình. Câu chỉ nhận số (mạch, nhiệt độ, huyết áp, chiều cao, cân nặng, số điện thoại…): máy chỉ hiện bàn phím số; ô huyết áp có thêm phím **/** (gõ 120/80), ô có số lẻ có thêm phím **,** (gõ 37,5). Trên máy tính bảng, điện thoại: dùng bàn phím của máy; câu chỉ nhận số mở bàn phím số của máy, ô huyết áp mở bàn phím chữ để gõ được dấu **/**; số lẻ gõ dấu **.** hay **,** đều được, máy tự đổi theo ô.
- Câu hỏi ý kiến (Đồng ý/Không đồng ý): chạm **Xem nội dung phiếu** để đọc phiếu trước khi chọn.
- Câu chọn **một** đáp án (và câu đồng ý/không đồng ý, câu xác nhận): chạm đáp án là máy **tự sang câu sau**, không cần chạm **Tiếp tục**. Câu chọn nhiều đáp án, câu nhập chữ, số, ngày: chạm **Tiếp tục** khi xong (trên máy tính bảng, điện thoại: chạm phím Enter của bàn phím cũng được). Câu ngày gõ đủ ngày, tháng, năm (năm 4 chữ số); gõ chưa đủ thì máy báo *"Vui lòng nhập đủ ngày, tháng, năm (năm có 4 chữ số)."*
- Chạm **Tiếp tục** để sang câu sau, **Quay lại** để về câu trước, **Làm lại từ đầu** (góc trên bên phải) để xóa hết và bắt đầu lại.
- Câu đã có trong hồ sơ thì máy không hỏi lại.

<p>
<img src="huong-dan-su-dung/56-kiosk-cau-hoi.png" alt="Kiosk: câu hỏi có lựa chọn" width="250">
<img src="huong-dan-su-dung/57-kiosk-ban-phim.png" alt="Kiosk: câu hỏi nhập chữ với bàn phím tiếng Việt" width="250">
<img src="huong-dan-su-dung/58-kiosk-dong-y.png" alt="Kiosk: câu hỏi Đồng ý hoặc Không đồng ý" width="250">
</p>

*Hình 3.8. Trái: câu có lựa chọn. Giữa: câu nhập chữ, có bàn phím giống bàn phím điện thoại. Phải: câu hỏi Đồng ý/Không đồng ý, có nút **Xem nội dung phiếu**.*

**Bước 3: Ký tên.** Màn hình **Ký tên cho các phiếu**:

1. Xem lại danh sách phiếu và tóm tắt câu trả lời. Chạm **Xem nội dung** để đọc lại từng phiếu.
2. Chọn lời xác nhận (câu đầu tiên được chọn sẵn), hoặc chạm **Tự nhập nội dung khác** để tự gõ.
3. Ký vào khung.
4. Chạm **Ký xác nhận cho cả … phiếu** (một phiếu thì nút là **Ký xác nhận**).

**Điểm chỉ thay chữ ký** (quyết định 130): kiosk Windows đã cài máy đọc vân tay có thêm nút **Điểm chỉ thay chữ ký** dưới khung ký (nút chỉ hiện khi kiosk kiểm tra thấy máy đọc sẵn sàng; không có nút thì người bệnh ký tay như trên). Kiosk màn hình ngang đã cài điểm chỉ thì khung ký thấp hơn để thấy nút mà không cuộn; người bệnh đang tự nhập lời xác nhận bằng bàn phím của kiosk thì phải cuộn xuống mới thấy khung ký và nút, chọn một lời gợi ý là bàn phím đóng lại. Người bệnh không ký được, hoặc quen điểm chỉ, chạm nút này (nét đã ký trong khung bị bỏ):

1. Màn hình **Đồng ý lấy dấu vân tay để điểm chỉ**: đọc các điều ghi trên màn hình (ảnh dấu vân tay chỉ để in vào ô ký các phiếu hôm nay, lưu mã hóa, không dùng để nhận dạng; điểm chỉ là tự nguyện) rồi chạm **Tôi đồng ý**. Không muốn điểm chỉ thì chạm **Ký tay thay** để quay lại khung ký. Nội dung đồng ý hiện là bản nháp chờ pháp chế duyệt.
2. Màn hình **Điểm chỉ cho các phiếu**: chọn lời xác nhận như khi ký tay. Đặt ngón tay ghi trên màn hình (mặc định **ngón trỏ phải**) lên mặt kính của máy đọc rồi chạm **Lấy dấu**; máy chờ ngón tay tối đa 15 giây (*Đang chờ ngón tay…*). Dấu vân tay hiện trên màn hình để xem lại; chưa rõ thì chạm **Lấy lại**. Muốn dùng ngón khác: chạm **Dùng ngón khác**, chọn ngón ở **Tay phải** hoặc **Tay trái** (cái, trỏ, giữa, áp út, út); đổi ngón thì dấu vừa lấy bị bỏ, lấy dấu lại.
3. Chạm **Xác nhận bằng điểm chỉ cho cả … phiếu** (một phiếu thì nút là **Xác nhận bằng điểm chỉ**). Trước khi xác nhận, lúc nào cũng chạm được **Ký tay thay** để quay về ký tên.

Phiếu in ra có ảnh dấu vân tay (màu xám) trong ô ký; dưới họ tên ghi *Điểm chỉ (ngón trỏ phải)* (hoặc ngón đã dùng) và giờ; bộ nhiều phiếu ghi *Điểm chỉ chung một lần cho … phiếu*. Trang chi tiết phiếu ghi *điểm chỉ (ngón trỏ phải)*. Dấu vân tay chỉ để in vào phiếu, không dùng để nhận dạng người bệnh: nhân viên vẫn đối chiếu giấy tờ khi xác nhận như phiếu ký tay.

Màn hình báo **Ông/bà đã ký xong … phiếu** và mời đến **quầy tiếp đón** để nhân viên kiểm tra và xác nhận. Màn hình hiện tên người bệnh, mã y tế (nếu có) và số phiếu. Sau 15 giây, máy tự về trang đầu và xóa thông tin khỏi màn hình. Muốn thay đổi nội dung, người bệnh báo nhân viên tại quầy.

<p>
<img src="huong-dan-su-dung/59-kiosk-ky-ten.png" alt="Kiosk: ký tên một lần cho các phiếu" width="250">
<img src="huong-dan-su-dung/60-kiosk-xong.png" alt="Kiosk: đã ký xong" width="250">
</p>

*Hình 3.9. Trái: chọn lời xác nhận, ký một lần cho cả bộ. Phải: đã ký xong, mời đến quầy tiếp đón.*

Lưu ý về kiosk:

- **60 giây không chạm** thì máy tự xóa thông tin và về trang đầu. 10 giây cuối có dòng nhắc *"Màn hình sẽ tự về trang đầu sau … giây"* (kiosk trên máy tính bảng, điện thoại đóng bàn phím của máy để thấy dòng này). Chạm vào màn hình để tiếp tục.
- **Lưu phiếu** (quyết định 129): chạm **Ký xác nhận** thì nút đổi thành **Đang lưu…**, thường xong trong vài giây; trong lúc này nút **Quay lại** và **Làm lại từ đầu** tạm khóa. Không có trả lời rõ ràng (quá **40 giây** chưa có trả lời vì Wi-Fi yếu, mạng chập chờn; mất kết nối giữa chừng; máy chủ hoặc thiết bị mạng báo lỗi) thì kiosk thôi chờ, xóa chữ ký trong khung và báo *"Máy chưa nhận được kết quả lưu phiếu. Mời ông/bà đến quầy tiếp đón để nhân viên kiểm tra trước khi ký lại."* Phiếu có thể đã được lưu: nhân viên kiểm tra như mục 2.15 rồi mới cho người bệnh ký lại. Máy chủ từ chối (ví dụ ảnh chữ ký không hợp lệ) thì kiosk báo lý do như trước, giữ chữ ký; người bệnh sửa rồi chạm nút lại. Đang bảo trì thì kiosk hiện thông báo bảo trì, giữ chữ ký, hết bảo trì thì chạm nút lại; bảo trì lâu hơn khoảng 1 phút (kiosk tự về trang đầu sau 60 giây không chạm màn hình) hoặc máy chủ dừng để cài gói (hết thì kiosk tự tải lại trang) thì người bệnh làm lại từ đầu: phiếu chưa được lưu, không lo trùng.
- Màn hình quét ghi *"Camera của kiosk chưa dùng được (…)"*: người bệnh dùng máy quét bên dưới màn hình; nhân viên báo bộ phận CNTT (cần cho phép trình duyệt của kiosk dùng camera, xem hướng dẫn triển khai mục 9b).
- Kiosk là máy tính bảng mà khung hình dùng nhầm camera: nhân viên giữ biểu tượng bệnh viện 3 giây, chọn lại ở mục **Camera quét thẻ căn cước**. Hộp ghi *"trình duyệt chưa cho biết máy có những camera nào"*: chạm **Quét CCCD** để mở camera một lần (lần đầu trình duyệt hỏi quyền, chọn **Cho phép**), rồi giữ biểu tượng 3 giây để mở lại hộp.
- **Kiosk trên máy tính bảng, điện thoại** (bàn phím của máy): kiosk tự nhận điện thoại, máy tính bảng (Android, iPhone, iPad) và không hiện bàn phím trên màn hình của phần mềm; chạm vào ô là bàn phím của máy mở ra (nếu chưa mở). Máy tính (kiosk màn hình lớn) vẫn dùng bàn phím trên màn hình như trên. Nhân viên đổi được trong hộp **Dành cho nhân viên** (bên dưới).
  - Phím Enter của bàn phím (phím **Tiếp**, **Đi**, **Xong** hoặc mũi tên, tùy máy) sang ô hoặc câu sau, ở ô cuối thì gửi. Riêng ô số điện thoại ở màn hình **Đây có phải thông tin của ông/bà?** và ô lời xác nhận tự nhập ở bước **Ký tên**: phím Enter chỉ đóng bàn phím; người bệnh xem lại rồi chạm **Đúng, tiếp tục** (ký rồi chạm **Ký xác nhận**). Câu còn thiếu, chưa đúng thì máy đóng bàn phím để người bệnh thấy dòng báo lỗi.
  - Bàn phím số, bàn phím điện thoại của iPhone (ô mã, ngày sinh, số điện thoại, số CCCD, câu nhập số, ngày) không có phím Enter: chạm mũi tên **∨** trên thanh phía trên bàn phím để sang ô sau, hoặc chạm **Xong** (chỉ đóng bàn phím) rồi chạm nút trên màn hình (**Lấy thông tin**, **Tiếp tục**). iPad, Android có phím Enter.
  - Ngày gõ liền 8 số (12031985) hoặc có dấu ngăn (12/3/1985); máy hiện dần 12/03/1985. Phím xóa của bàn phím xóa từng số. Sửa giữa ô: chạm sau số cần sửa, xóa rồi gõ số đúng (lúc xóa, các số sau dồn lên; gõ số mới là về đúng chỗ), hoặc chọn cả ngày, tháng rồi gõ lại. Năm gõ đủ 4 số.
  - Họ tên, địa chỉ, họ tên người nhà: gõ chữ thường cũng được; xong ô, máy viết hoa chữ đầu mỗi từ và bỏ dấu cách thừa. Mã (như số thẻ BHYT) tự viết hoa; gõ theo nhóm có dấu cách cũng được, xong câu máy bỏ dấu cách.
  - Ô nhập tắt gợi ý từ, tự sửa chữ và tự điền, để người sau không thấy thông tin người trước. Bộ phận CNTT tắt thêm mục học từ, gợi ý cá nhân hóa trong cài đặt bàn phím của máy (hướng dẫn triển khai, mục 9b).
- **Kiosk báo "Ngày sinh trên thẻ khác với hồ sơ đã có"** (quyết định 163): hồ sơ có cùng số CCCD đang ghi ngày sinh khác thẻ. So với thẻ thật, mở **Ngoại trú → Người bệnh**, tìm bằng đủ 12 số CCCD, sửa ngày sinh, lưu, rồi cho người bệnh quét lại.
- Nhập mã/CCCD kèm ngày sinh sai **5 lần** thì máy tạm khóa tra cứu **5 phút**. Trong lúc này, quét thẻ cũng phải chờ. Người bệnh vẫn chọn **Nhập thông tin** (không kèm số CCCD) được, hoặc đến quầy tiếp đón. Quản trị mở khóa sớm được: **Quản trị → Người dùng**, tài khoản kiosk có trạng thái **Tạm khóa tra cứu**, bấm **⋯** → **Mở khóa**.
- **Điểm chỉ** (quyết định 130): chỉ có trên kiosk Windows đã cài máy đọc vân tay; máy tính bảng, điện thoại và kiosk chưa cài thì người bệnh ký tay như trên. Kiosk báo khi lấy dấu:
  - *"Chưa thấy ngón tay trên máy đọc…"*: đặt ngón tay lên mặt kính rồi chạm **Lấy dấu** lại, hoặc chạm **Ký tay thay**.
  - *"Dấu vân tay chưa rõ…"*: lau khô ngón tay, đặt phẳng rồi chạm **Lấy dấu** lại.
  - *"Máy đọc chưa nhận được dấu vân tay…"*: thử lại hoặc ký tay.
  - *"Máy đọc đang bận…"*: chờ vài giây rồi thử lại.
  - *"Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay."*: máy đọc hoặc chương trình điểm chỉ có lỗi; kiosk tự quay về khung ký tay và không mời điểm chỉ nữa trong lượt đó. Nhân viên kiểm tra máy đọc (hộp **Dành cho nhân viên** bên dưới).
  - *"Nội dung đồng ý đã thay đổi…"*: kiosk mở lại màn hình đồng ý để người bệnh đọc lại và chạm **Tôi đồng ý**, rồi lấy dấu lại. Kiosk chưa tải được nội dung đồng ý mới (mạng chập chờn) thì báo *"Chưa tải được nội dung đồng ý mới. Vui lòng ký tay."*, về khung ký tay và không mời điểm chỉ nữa trong lượt đó.
  - *"Kiosk chưa bật điểm chỉ. Vui lòng ký tay."*: máy chủ vừa tắt điểm chỉ; kiosk về khung ký tay, người bệnh ký tên như thường.
  - Lưu không được vì lý do nào khác thì dấu vừa lấy bị xóa: người bệnh lấy dấu lại trước khi chạm xác nhận lần nữa (không rõ phiếu đã lưu chưa thì hỏi nhân viên như phần **Lưu phiếu** ở trên).
  - Nhân viên lau mặt kính máy đọc giữa hai người bệnh theo quy định của khoa kiểm soát nhiễm khuẩn.
- Các phiếu chuyên môn khác (nếu có) do điều dưỡng làm cùng người bệnh tại phòng khám.

**Dành cho nhân viên: đăng nhập, chọn camera, chọn bàn phím và đăng xuất máy kiosk**

- Mỗi sáng, nhân viên bật máy và đăng nhập bằng **tài khoản kiosk** do quản trị cấp (lần đầu phải đổi mật khẩu). Phiên đăng nhập giữ trong ngày.
- **Giữ biểu tượng bệnh viện ở góc trên bên trái 3 giây** (ô vuông màu có dấu +, cạnh chữ *Làm phiếu tự phục vụ*; đặt một ngón, giữ đến khi hộp hiện, ngón nhích nhẹ vẫn được; các ngón khác không chạm màn hình; máy có chuột hoặc bút thì nhấn giữ chuột, bút lên biểu tượng cũng được): hộp **Dành cho nhân viên** hiện ra. Chạm hai ngón, tì cả bàn tay lên góc màn hình, hoặc đặt ngón lên biểu tượng rồi vuốt đi thì hộp không mở; đang giữ mà có ngón khác chạm màn hình thì nhấc hết tay rồi giữ lại. Bấm **Đóng** nếu mở nhầm; chạm ra ngoài hộp không đóng hộp. Quên đóng thì hộp tự đóng sau 60 giây không ai chạm màn hình, kiosk về trang đầu, để người bệnh sau không thấy hộp. Đóng hộp xong máy quét đọc thẻ được ngay, không cần chạm màn hình.
- Đăng xuất máy: trong hộp, bấm **Đăng xuất máy kiosk**.
- Chọn camera quét thẻ (kiosk là máy tính bảng có camera trước và camera sau): trong hộp, mục **Camera quét thẻ căn cước**, chọn **Camera trước** hoặc **Camera sau**. Kiosk nhớ lựa chọn cho mọi lượt sau. Máy chỉ có một camera thì không có mục này.
- Chọn bàn phím cho người bệnh: trong hộp, mục **Bàn phím cho người bệnh**:
  - **Tự động** (mặc định): điện thoại, máy tính bảng dùng bàn phím của máy; máy tính dùng bàn phím trên màn hình của phần mềm. Dòng chữ dưới các nút cho biết máy này được nhận là loại nào.
  - **Bàn phím trên màn hình**: chọn khi máy tính bảng có gắn máy quét mã QR (cổng USB hoặc Bluetooth). Nhiều máy coi máy quét là bàn phím rời nên không mở bàn phím của máy.
  - **Bàn phím của máy**: chọn khi kiosk là máy tính bảng chạy Windows (phần mềm nhận là máy tính) mà muốn dùng bàn phím của máy. Kiosk màn hình lớn 32 inch để **Tự động**: chọn mục này thì kiosk ẩn bàn phím trên màn hình, mà Windows không tự mở bàn phím ảo khi có máy quét, người bệnh không có bàn phím để gõ.

  Kiosk đổi ngay, chữ đã nhập vẫn giữ, và nhớ lựa chọn cho mọi lượt sau.
- Kiểm tra máy đọc vân tay (kiosk Windows, quyết định 130): mục **Máy đọc vân tay** chỉ có trong hộp khi bộ phận CNTT đã bật điểm chỉ trên máy chủ (chưa bật thì hộp như hình dưới). Trong mục, bấm **Kiểm tra** để biết kiosk này điểm chỉ được chưa (kiểm tra không lấy dấu vân tay). **Sẵn sàng (…)** là người bệnh thấy nút **Điểm chỉ thay chữ ký**. Các câu báo khác:
  - *Trình duyệt chưa được phép kết nối máy đọc (cần chính sách trình duyệt)*, *Trang web chưa cho phép kết nối máy đọc (CSP trên máy chủ)*, *Không kết nối được chương trình điểm chỉ trên máy này*, *Chương trình điểm chỉ khác phiên bản*, *Chưa cài thư viện SecuGen*: báo bộ phận CNTT (hướng dẫn triển khai, mục 5.56, 9b và 11).
  - *Chỉ dùng trên kiosk Windows*: máy tính bảng, điện thoại không điểm chỉ được.
  - *Chưa cắm máy đọc*: cắm lại dây máy đọc vào cổng USB rồi bấm **Kiểm tra** lại.
  - *Máy đọc đang bận (đang lấy dấu)…*: chờ vài giây rồi bấm **Kiểm tra** lại.
  - *Máy đọc báo lỗi*: rút ra cắm lại máy đọc, bấm **Kiểm tra** lại; vẫn báo thì báo bộ phận CNTT.

<img src="huong-dan-su-dung/61-kiosk-dang-xuat.png" alt="Kiosk: hộp dành cho nhân viên, chọn camera quét thẻ, chọn bàn phím và đăng xuất máy" width="250">

*Hình 3.10. Hộp dành cho nhân viên trên kiosk máy tính bảng, mở bằng cách giữ biểu tượng bệnh viện 3 giây: chọn camera quét thẻ, chọn bàn phím cho người bệnh, đăng xuất máy.*

---

<a id="truong-khoa"></a>

## 4. Trưởng khoa

Trưởng khoa có mọi chức năng của mục 2, thêm **Thu hồi** phiếu đã ký, **Báo cáo** và **Xuất dữ liệu**. Số liệu và phiếu trong phạm vi khoa của trưởng khoa (và phiếu do trưởng khoa lập).

### 4.1. Thu hồi phiếu đã hoàn tất

Dùng khi phiếu đã ký có sai sót. Phiếu thu hồi hết hiệu lực nhưng vẫn được lưu nguyên, kể cả PDF đã ký.

1. Mở phiếu đã **Hoàn tất**.
2. Bấm **Thu hồi**.
3. Nhập lý do thu hồi (ít nhất 5 ký tự).
4. Bấm **Thu hồi** trong hộp.

<img src="huong-dan-su-dung/65-thu-hoi-phieu.png" alt="Hộp thu hồi phiếu" width="520">

*Hình 4.1. Thu hồi phiếu: bắt buộc ghi lý do.*

Phiếu chuyển sang **Đã thu hồi**, trang phiếu ghi **Lý do thu hồi** và thời điểm.

### 4.2. Lập phiếu thay thế

1. Mở phiếu **Đã thu hồi**.
2. Bấm **Lập phiếu thay thế**. Phần mềm tạo phiếu nháp mới, chép nội dung từ phiếu cũ, giữ khoa của phiếu cũ.
3. Sửa nội dung cho đúng, rồi trình ký và cho người bệnh ký như mục 2.6–2.10.

Mỗi phiếu thu hồi chỉ lập phiếu thay thế được một lần. Phiếu mới ghi **Thay thế cho phiếu …**, phiếu cũ ghi **Phiếu thay thế …** (bấm để mở). Người có quyền lập phiếu (tiếp đón, điều dưỡng, bác sĩ…) cũng bấm **Lập phiếu thay thế** được.

![Phiếu đã thu hồi](huong-dan-su-dung/66-phieu-da-thu-hoi.png)

*Hình 4.2. Phiếu đã thu hồi: trạng thái **Đã thu hồi**, dòng **Lý do thu hồi**, nút **Lập phiếu thay thế** ở góc phải.*

![Phiếu thay thế ở trạng thái nháp](huong-dan-su-dung/67-phieu-thay-the.png)

*Hình 4.3. Phiếu thay thế: dòng **Thay thế cho phiếu** dẫn về phiếu cũ, nội dung đã được chép sẵn.*

### 4.3. Báo cáo thống kê và xuất dữ liệu của khoa

Cách dùng như phần 6. Khác biệt: trưởng khoa chỉ thấy số liệu của khoa mình. Trang **Báo cáo thống kê** ghi *"Số liệu trong phạm vi khoa của bạn."* Trang **Xuất dữ liệu** ghi *"Bạn chỉ xuất được phiếu của khoa mình và phiếu do mình lập."* Số CCCD, số điện thoại, số thẻ BHYT trong file xuất được che một phần. Trang **Xuất PDF** (mục 6.4) cũng chỉ liệt kê phiếu của khoa mình và phiếu do mình lập.

Trưởng khoa phụ trách nhiều khoa (tài khoản có **Khoa/phòng khác**, mục 8.1): số liệu gồm mọi khoa đó, trang ghi *"Số liệu trong phạm vi các khoa của bạn."* và có ô **Khoa/phòng (các khoa của bạn)** để xem hoặc xuất riêng từng khoa.

![Báo cáo thống kê của trưởng khoa](huong-dan-su-dung/68-bao-cao-truong-khoa.png)

*Hình 4.4. Báo cáo của trưởng khoa: không có ô chọn khoa, số liệu chỉ của khoa mình.*

---

<a id="quan-ly-mau-phieu"></a>

## 5. Quản lý mẫu phiếu

Người quản lý mẫu phiếu tạo và sửa mẫu, quản lý phiên bản và phát hành. Mỗi lần sửa là một **phiên bản mới**. Phiếu đã lập luôn giữ đúng phiên bản lúc lập.

### 5.1. Danh sách mẫu phiếu

Bấm **Ngoại trú** → **Mẫu phiếu** trên menu. Bảng có: mã và tên mẫu, **Xác nhận phía bệnh viện** (vai trò xác nhận cuối), **Phạm vi**, **Đang phát hành** (phiên bản nào, từ khi nào), **Nháp**, **Trạng thái** (**Đang dùng** hoặc **Ngừng sử dụng**). Bấm tên mẫu để mở.

![Danh sách mẫu phiếu](huong-dan-su-dung/70-danh-sach-mau.png)

*Hình 5.1. Danh sách mẫu phiếu. Nút **Thêm mẫu phiếu** ở góc phải.*

### 5.2. Xem mẫu

Trang chi tiết mẫu có:

- dòng thông tin: **Xác nhận phía bệnh viện**, **Phạm vi**, nút **Sửa thông tin mẫu**;
- bảng **Các phiên bản**: trạng thái (**Nháp**, **Đang phát hành**, **Ngừng dùng**), ngày cập nhật, ngày phát hành; nút **Xem**, **Phát hành**, **Ngừng dùng**;
- phần của phiên bản đang xem, có ba thẻ: **Xem trước** (thử điền để kiểm tra điều kiện hiển thị và cách tính điểm, dữ liệu thử không được lưu), **Cấu hình ký**, **Định nghĩa (JSON)**.

![Chi tiết mẫu phiếu](huong-dan-su-dung/71-chi-tiet-mau.png)

*Hình 5.2. Chi tiết mẫu phiếu: bảng **Các phiên bản** và thẻ **Xem trước** của phiên bản đang phát hành.*

### 5.3. Tạo phiên bản mới

1. Mở mẫu cần sửa.
2. Bấm **Tạo phiên bản mới**. Phần mềm chép phiên bản mới nhất thành phiên bản nháp. Nút này bị mờ khi mẫu đã có một phiên bản nháp.
3. Sửa phiên bản nháp ở thẻ **Soạn định nghĩa (JSON)** (mục 5.4) hoặc **Cấu hình ký** (mục 5.5).
4. Kiểm tra ở thẻ **Xem trước**.
5. Phát hành (mục 5.6).

Chỉ phiên bản nháp sửa được.

![Phiên bản nháp mới trong bảng các phiên bản](huong-dan-su-dung/72-phien-ban-nhap.png)

*Hình 5.3. Phiên bản 2 ở trạng thái **Nháp**, có nút **Phát hành**. Phiên bản 1 vẫn **Đang phát hành** cho đến khi phát hành phiên bản 2.*

### 5.4. Soạn định nghĩa (JSON)

Thẻ **Soạn định nghĩa (JSON)** chứa toàn bộ nội dung mẫu: tiêu đề, các phần, đoạn văn, câu hỏi, điều kiện hiển thị, cách tính điểm, tùy chọn in. Cấu trúc chi tiết xem tài liệu API ([docs/api.md](api.md), mục 6b) và [docs/mau-phieu.md](mau-phieu.md).

1. Mở thẻ **Soạn định nghĩa (JSON)** của phiên bản nháp.
2. Sửa nội dung trong ô soạn.
3. Bấm **Lưu phiên bản nháp**.
4. Nếu có lỗi, phần mềm liệt kê ở khung **Định nghĩa chưa hợp lệ** (hoặc báo *"Nội dung không phải JSON hợp lệ."*). Sửa rồi lưu lại.
5. Mở thẻ **Xem trước** để kiểm tra kết quả.

![Soạn định nghĩa JSON](huong-dan-su-dung/73-soan-json.png)

*Hình 5.4. Thẻ **Soạn định nghĩa (JSON)** của phiên bản nháp. Nút **Lưu phiên bản nháp** ở dưới ô soạn.*

Mẹo: ghi tiếng Anh trong ngoặc như các mẫu hiện có, ví dụ "Dân tộc (Ethnicity)". Phần mềm tự in phần tiếng Anh màu xanh, chữ nghiêng.

### 5.5. Cấu hình ký

Thẻ **Cấu hình ký** của phiên bản nháp cho phép cấu hình việc ký mà không cần sửa JSON:

- **Thứ tự ký**: các bước xác nhận trung gian, tối đa 5 bước. Mỗi bước chọn **Vai trò xác nhận** và nhập **Tên ô ký trên phiếu**, thêm **Ghi chú dưới tên ô ký** nếu cần. Bấm **Thêm bước xác nhận** để thêm. Dùng các nút mũi tên để đổi thứ tự, nút thùng rác để xóa. Bước xác nhận cuối do vai trò ở **Sửa thông tin mẫu** đảm nhận.
- **Ý kiến của người bệnh khi ký**: **Hỏi Đồng ý / Không đồng ý** (có thể đặt câu hỏi và nhãn riêng) hoặc **Chỉ ký xác nhận (không hỏi)**.
- **Lời xác nhận của người ký**: đánh dấu **Có ô lời xác nhận**, đặt tiêu đề ô, chọn **Bắt buộc ghi lời xác nhận trước khi ký**, thêm **Câu gợi ý (bấm chọn nhanh)**.
- **Tên các ô ký trên PDF**: tên ô người bệnh, người đại diện, ô xác nhận cuối. Ô để trống thì dùng nhãn mặc định.

Bấm **Lưu cấu hình ký**. Cấu hình chỉ áp dụng cho phiếu mới sau khi **phát hành** phiên bản. Phiếu đã lập vẫn ký theo phiên bản của nó.

![Cấu hình ký của phiên bản nháp](huong-dan-su-dung/74-cau-hinh-ky.png)

*Hình 5.5. Thẻ **Cấu hình ký** của một mẫu chỉ ký xác nhận, không có bước trung gian, có ô lời xác nhận bắt buộc.*

![Cấu hình ký có hai bước xác nhận](huong-dan-su-dung/75-cau-hinh-ky-nhieu-buoc.png)

*Hình 5.6. Ví dụ mẫu có hai bước xác nhận trung gian (Tiếp đón, rồi Điều dưỡng) trước bước xác nhận cuối của Bác sĩ.*

### 5.6. Phát hành, ngừng dùng

**Phát hành** phiên bản nháp:

1. Trong bảng **Các phiên bản**, bấm **Phát hành** ở dòng phiên bản nháp.
2. Bấm **Phát hành** trong hộp hỏi lại.

Từ lúc này, phiếu mới dùng phiên bản vừa phát hành. Phiên bản phát hành trước đó ngừng dùng cho phiếu mới. Phiếu đã lập giữ nguyên phiên bản cũ.

![Xác nhận phát hành phiên bản](huong-dan-su-dung/76-phat-hanh.png)

*Hình 5.7. Hộp hỏi lại trước khi phát hành phiên bản 2.*

**Ngừng dùng**: bấm **Ngừng dùng** ở phiên bản đang phát hành, rồi xác nhận. Mẫu không dùng được để lập phiếu mới cho đến khi phát hành phiên bản khác.

### 5.7. Sửa thông tin mẫu, thêm mẫu mới

**Sửa thông tin mẫu**: bấm **Sửa thông tin mẫu** để đổi **Tên mẫu**, **Khoa dùng mẫu này**, **Vai trò xác nhận cuối (Xác nhận và hoàn tất)** và công tắc **Đang sử dụng** (tắt để không lập phiếu mới từ mẫu này). Bấm **Lưu**.

**Khoa dùng mẫu này** để *Toàn viện* thì phiếu của khoa nào cũng dùng được mẫu; chọn một khoa thì chỉ lập được phiếu này cho khoa đó (ô **Khoa của phiếu** khi lập). Phiếu đã lập giữ nguyên. Khi khoa đổi, người dùng tải lại trang mới thấy thay đổi.

Đổi vai trò xác nhận cuối có hiệu lực **ngay**, cho cả phiếu đang chờ xác nhận của mẫu. Phần mềm hiện cảnh báo trước khi lưu.

<img src="huong-dan-su-dung/77-sua-thong-tin-mau.png" alt="Sửa thông tin mẫu" width="520">

*Hình 5.8. Đổi vai trò xác nhận cuối: cảnh báo *"Áp dụng ngay cho mọi phiếu chưa hoàn tất của mẫu này"*.*

**Thêm mẫu phiếu**: bấm **Thêm mẫu phiếu**, nhập **Mã mẫu** (in ở góc phiếu), **Tên mẫu**, chọn **Vai trò xác nhận phía bệnh viện**, bấm **Tạo**. Phần mềm tạo phiên bản nháp 1. Soạn nội dung (mục 5.4), cấu hình ký (mục 5.5) rồi phát hành.

### 5.8. Nơi lưu trên HIS

Khi bệnh viện dùng chức năng đẩy PDF lên HIS (mục 6.5), mỗi mẫu phiếu cần chọn PDF nằm ở đâu trong bệnh án trên HIS. Chưa chọn thì phiếu của mẫu đó chưa gửi được.

Vào **Mẫu phiếu**, bấm **Nơi lưu trên HIS** (không thấy nút là máy chủ chưa cấu hình nối HIS), rồi làm ba bước trên trang:

1. **Xác thực với HIS.** Bấm **Liên kết tài khoản HIS**, nhập tài khoản và mật khẩu HIS của chính bạn. HIS kiểm tra, phần mềm không lưu mật khẩu. Chỉ làm một lần, lần sau trang tự vào bước 2.
2. **Lấy danh mục từ HIS.** Loại tài liệu và cây bệnh án tự tải về ngay khi xác thực xong. HIS vừa thêm loại tài liệu hay thư mục thì bấm **Lấy lại**.
3. **Chọn nơi lưu cho từng mẫu phiếu.** Ở dòng của mẫu, bấm **Chọn nơi lưu** (đã chọn thì nút là **Đổi**), chọn lần lượt **Loại tài liệu**, **Nhóm hồ sơ**, **Vị trí trên cây bệnh án**, bấm **Lưu**. Ô vị trí chỉ hiện các mục nằm dưới nhóm hồ sơ đã chọn (quyết định 207); nhóm không có mục con thì vị trí là chính nhóm đó. Khi loại tài liệu là các mục trên cùng của cây bệnh án thì ô **Nhóm hồ sơ** cũng chỉ hiện các nhóm của loại đã chọn; loại ghi *không có vị trí cho mẫu này* thì không chọn được (quyết định 208). Chỉ có một loại tài liệu hay một vị trí thì phần mềm điền sẵn. Cây chỉ có một thư mục gốc thì ô **Nhóm hồ sơ** điền sẵn thư mục đó, ô vị trí hiện cả cây: chọn nhóm nhỏ hơn để thu hẹp. Gõ vào ô để tìm nhanh. Cây có hai nhánh **Ngoại trú** và **Nội trú** (quyết định 205): giấy cam kết nhập viện chỉ chọn được vị trí nội trú; phiếu đăng ký khám và phiếu nhận định chỉ chọn được vị trí ngoại trú.

![Trang Nơi lưu trên HIS](huong-dan-su-dung/noi-luu-tren-his.png)

*Hình 5.9. Trang **Nơi lưu trên HIS** nối HIS giả lập (dữ liệu giả lập).*

![Hộp chọn nơi lưu](huong-dan-su-dung/noi-luu-tren-his-chon.png)

*Hình 5.10. Chọn nhóm hồ sơ xong, ô vị trí chỉ hiện các mục bên dưới nhóm đó (dữ liệu giả lập).*

- Báo *"HIS báo sai tài khoản hoặc mật khẩu."*: nhập lại; chắc chắn đúng mà vẫn báo thì hỏi phòng CNTT, có thể tài khoản HIS đang bị khóa.
- Báo *"Không xác thực được với HIS (…)"* hoặc *"Không lấy được danh mục từ HIS (…)"*: gửi nguyên câu trong ngoặc cho phòng CNTT, câu đó cho biết phải sửa chỗ nào.
- Không có ô **Nhóm hồ sơ**: cây lấy từ HIS chỉ có một cấp. Chọn thẳng vị trí.
- Không thấy vị trí cần chọn: bấm **Lấy lại**. Vẫn không thấy thì báo phòng CNTT: ô vị trí có thể chỉ có các mục ngay dưới nhóm hồ sơ, mục nằm sâu hơn không hiện.
- Hiện *Không còn trên HIS, chọn lại*: HIS đã bỏ loại tài liệu hoặc thư mục đó, hoặc phòng CNTT vừa đổi danh mục lấy từ HIS. Bấm **Đổi** để chọn lại.
- Hiện *Chỉ là nhóm hồ sơ, chọn vị trí bên trong*: nơi chọn từ trước nay là thư mục gốc, chỉ để chia nhóm. Bấm **Đổi** để chọn một vị trí bên trong, nếu không phiếu vẫn vào chỗ cũ.
- Hiện *Phải nằm ở nội trú, chọn lại*: nơi lưu chọn từ trước nằm sai nhánh nên phiếu của mẫu chưa gửi được. Bấm **Đổi** để chọn lại.
- Hiện *HIS đã đổi nhánh của vị trí này, chọn lại*: thư mục đó vừa chuyển sang nhánh kia. Bấm **Đổi** để chọn lại, nếu không phiếu vẫn ghi theo nhánh cũ.
- Báo *"Chưa lấy được vị trí nội trú (…)"*: máy chủ chưa đọc được cây nội trú, gửi câu trong ngoặc cho phòng CNTT. Mẫu ở ngoại trú vẫn chọn và gửi như thường.

Đổi nơi lưu chỉ áp dụng cho phiếu gửi sau đó. File đã lên HIS nằm nguyên chỗ cũ, trang **Đẩy lên HIS** vẫn ghi chỗ cũ đó.

Khi loại tài liệu là mục trên cùng của cây bệnh án, file trên HIS có thể mang loại tài liệu tên khác, do phòng CNTT đặt. Tìm file trên HIS thì theo lượt tiếp nhận và vị trí.

---

<a id="bao-cao"></a>

## 6. Báo cáo / Xuất dữ liệu

Vai trò này xem báo cáo và xuất dữ liệu của toàn viện. Trưởng khoa dùng cùng các trang này nhưng chỉ trong phạm vi khoa mình (mục 4.3).

### 6.1. Báo cáo thống kê

1. Bấm **Ngoại trú** → **Báo cáo thống kê** trên menu.
2. Chọn khoảng ngày lập phiếu (mặc định từ đầu tháng đến hôm nay), **Mẫu phiếu**, **Khoa/phòng** nếu cần.

Báo cáo đếm phiếu theo **ngày lập** và theo **trạng thái hiện tại** của phiếu. Trang có:

- các ô **Tổng số phiếu**, **Hoàn tất**, **Chờ ký**, **Nháp**, **Đã hủy**, **Đã thu hồi**;
- **Ý kiến của người bệnh (phiếu hoàn tất)**: **Đồng ý**, **Từ chối**, **Tỉ lệ từ chối**;
- **Người ký phía người bệnh (phiếu hoàn tất)**: **Người bệnh tự ký**, **Người đại diện ký**;
- **Thời gian từ lập đến hoàn tất**: **Trung bình**, **Trung vị**, **90% phiếu dưới**, số phiếu theo từng mốc thời gian;
- biểu đồ **Số phiếu lập theo ngày**;
- bảng **Theo khoa/phòng** và **Theo mẫu phiếu**.

![Báo cáo thống kê toàn viện](huong-dan-su-dung/80-bao-cao.png)

*Hình 6.1. Báo cáo thống kê: bộ lọc ở trên, các ô số liệu, biểu đồ theo ngày và hai bảng theo khoa, theo mẫu.*

### 6.2. Xuất dữ liệu (Excel, CSV)

1. Bấm **Ngoại trú** → **Xuất dữ liệu** trên menu.
2. Ở **Bộ lọc**, chọn **Trạng thái**, **Mẫu phiếu**, **Khoa/phòng**, khoảng ngày lập. Để trống là lấy tất cả.
3. Ở **Định dạng và dữ liệu**, chọn **Excel (.xlsx)** hoặc **CSV (.csv)**.
4. Muốn có nội dung từng phiếu (mỗi câu hỏi một cột), đánh dấu **Kèm nội dung phiếu theo mẫu**. Ô này chỉ chọn được khi đã chọn đúng một mẫu ở bộ lọc.
5. Ở **Cột xuất**, đánh dấu các cột cần lấy. Bấm **Mặc định** để về bộ cột mặc định, **Chọn tất cả** để lấy mọi cột.
6. Bấm **Xuất file**. Trình duyệt tải file về. Phần mềm báo *"Đã xuất … phiếu: <tên file>"*.

![Trang xuất dữ liệu](huong-dan-su-dung/81-xuat-du-lieu.png)

*Hình 6.2. Xuất dữ liệu: bộ lọc và định dạng bên trái, chọn cột bên phải, nút **Xuất file** ở dưới.*

Lưu ý:

- Số CCCD, số điện thoại, số thẻ BHYT được che một phần (ví dụ `0790******12`). Cột có nhãn **che** là cột bị che. Chỉ người được cấp quyền riêng (mặc định là quản trị hệ thống) mới thấy ô **Xuất đầy đủ số CCCD, số điện thoại, số thẻ BHYT (dữ liệu nhạy cảm)**. Lần xuất đầy đủ được ghi nhật ký.
- Mỗi lần xuất tối đa 100.000 phiếu. Nhiều hơn thì thu hẹp bộ lọc.
- Xuất quá nhiều lần trong một phút (quá 10 lần), phần mềm báo *"Bạn thao tác quá nhiều lần"*. Chờ một phút rồi thử lại.
- File không lưu lại trên máy chủ. Hãy giữ file theo đúng quy định bảo mật của bệnh viện.

### 6.3. Lịch sử xuất

Phần **Lịch sử xuất của tôi** ở cuối trang **Xuất dữ liệu** liệt kê các lần bạn đã xuất: thời điểm, định dạng, bộ lọc, số phiếu, dữ liệu **Đã che** hay **Nhạy cảm đầy đủ**, **Kèm nội dung**, tên file, dung lượng, số cột, thời gian xuất và mã SHA-256 của file. Người có quyền xem nhật ký thấy **Lịch sử xuất (toàn hệ thống)**, có thêm cột **Người xuất**.

![Lịch sử xuất](huong-dan-su-dung/82-lich-su-xuat.png)

*Hình 6.3. **Lịch sử xuất của tôi**: một lần xuất Excel kèm nội dung và một lần xuất CSV, cả hai đều **Đã che**.*

<a id="xuat-pdf"></a>

### 6.4. Xuất PDF phiếu ra thư mục

Ghi PDF đã ký của nhiều phiếu hoàn tất vào một thư mục trên máy tính (ví dụ thư mục để đưa vào hồ sơ bệnh án): mỗi mẫu phiếu một thư mục con đặt tên theo **mã mẫu** (ví dụ `CK-01`), mỗi phiếu một file, tên file theo quy tắc đặt tên của bệnh viện. Phần mềm ghi nhớ phiếu nào đã xuất để lần sau chỉ xuất phiếu mới (quyết định 114). Cần quyền xuất dữ liệu; trưởng khoa chỉ thấy phiếu của khoa mình và phiếu do mình lập (mục 4.3).

Dùng **Google Chrome** hoặc **Microsoft Edge** trên máy tính và mở phần mềm bằng địa chỉ **https**. Trình duyệt khác (Firefox, Safari, trình duyệt trên điện thoại) không chọn được thư mục để ghi: trang hiện khung vàng, nút xuất bị mờ, chỉ tải được từng file.

1. Bấm **Ngoại trú** → **Xuất PDF** trên menu.
2. Ở đầu dòng lọc chọn **Chưa xuất** (mặc định), **Đã xuất** hoặc **Tất cả**; chọn khoảng **ngày hoàn tất** (mặc định hôm nay, dài nhất 31 ngày), **Mẫu phiếu**, **Khoa/phòng** nếu cần. Bảng liệt kê phiếu hoàn tất:
   - cột **Tên file** là nơi sẽ ghi trong thư mục bạn chọn: thư mục con theo mã mẫu (chữ mờ, ví dụ `CK-01\`) rồi tên file;
   - cột **Đã xuất** ghi **Chưa xuất**, hoặc **Đã xuất** (**Đã xuất 2 lần**…) kèm thời điểm lần gần nhất; phiếu đã đẩy lên HIS (mục 6.5) có thêm dòng *Đã lên HIS …*, không cần nhập lại vào HIS bằng tay. Đưa chuột vào để xem người xuất và nơi đã ghi file (tên thư mục đã chọn, thư mục con, tên file).
3. Mặc định chọn mọi phiếu xuất được. Bỏ dấu ở phiếu không cần xuất (mũi tên cạnh ô đầu bảng có **Chọn tất cả**, **Bỏ chọn tất cả**).
4. Bấm **Chọn thư mục và xuất … phiếu**. Nếu trong các phiếu đã chọn có phiếu **đã xuất** trước đây (lọc **Đã xuất** hoặc **Tất cả**), hộp **Xuất lại phiếu đã xuất?** hiện số phiếu và danh sách các phiếu đó (tối đa 10 phiếu, kèm lần xuất gần nhất) để xác nhận trước khi xuất:
   - **Chỉ xuất … phiếu chưa xuất**: bỏ phiếu đã xuất, chỉ xuất phiếu chưa xuất (không có nút này khi mọi phiếu đã chọn đều đã xuất);
   - **Xuất lại cả … phiếu**: xuất cả phiếu đã xuất;
   - **Hủy**: không xuất gì.
5. Chọn thư mục trong hộp thoại của trình duyệt, rồi đồng ý khi trình duyệt hỏi có cho trang chỉnh sửa (ghi) file trong thư mục đó không. Lần sau hộp thoại mở sẵn thư mục đã chọn lần trước. Phần mềm tự tạo thư mục con theo mã mẫu khi chưa có; các phiếu cùng mẫu ghi chung vào thư mục con đó (xuất một mẫu cũng vậy).
6. Hộp **Xuất … phiếu vào thư mục "…"** hiện tiến độ và kết quả từng phiếu (kèm thư mục con): **Đã ghi** (file mới), **Đã có trong thư mục** (lần xuất trước đã ghi file của phiếu này, không ghi lại), **Lỗi** (kèm lý do). Bấm **Dừng** để dừng sau phiếu đang ghi. Xuất xong, bảng tự tải lại: phiếu vừa xuất chuyển sang **Đã xuất** (với lọc **Chưa xuất** thì không còn trong bảng). Bấm **Đóng** để đóng hộp.

Lưu ý:

- Phiếu được tính là **Đã xuất** khi file đã ghi vào thư mục, hoặc thư mục đã có đúng file của phiếu (kết quả **Đã ghi** hay **Đã có trong thư mục**). Phiếu **Lỗi** vẫn là **Chưa xuất**. Nút tải ở cuối dòng không tính là đã xuất.
- Ghi file xong mà không ghi nhận được trạng thái đã xuất (ví dụ mất mạng) thì phiếu báo **Lỗi**, lý do bắt đầu bằng *"Đã ghi file…"*: xuất lại phiếu đó vào cùng thư mục để ghi nhận, file đã có không bị ghi thêm.
- Thư mục đã chọn có sẵn một **file** (không phải thư mục) trùng tên mã mẫu thì không tạo được thư mục con của mẫu đó: phiếu báo **Lỗi**; đổi tên hoặc chuyển file đó đi rồi xuất lại.
- Phiếu xuất bằng bản phần mềm trước quyết định 114 (file nằm ngay trong thư mục đã chọn, chưa có thư mục con) chưa được ghi nhận nên hiện **Chưa xuất**. Xuất lại thì file ghi vào thư mục con theo mã mẫu; file cũ ở ngoài vẫn còn, xóa tay nếu không cần.
- Phần mềm không ghi đè file nào trong thư mục. Phiếu đã có file của chính phiếu đó trong thư mục con của mẫu (lần xuất trước) thì bỏ qua, nên xuất lại cùng khoảng ngày vào cùng thư mục không sinh file thừa; xuất lại vào **thư mục khác** thì có thêm một bản file. Tên file đã có file khác trong cùng thư mục con (ví dụ hai phiếu cùng mẫu, cùng lượt tiếp nhận khi dùng quy tắc mặc định) thì thêm **_2**, **_3**… vào cuối tên; bảng đánh dấu **Trùng tên** cho các phiếu này trước khi xuất.
- Phiếu thiếu thông tin để đặt tên (ví dụ chưa gắn lượt tiếp nhận, người bệnh chưa có mã y tế) hiện **Không xuất được** kèm lý do và không chọn được. Bổ sung thông tin cho phiếu hoặc đổi quy tắc đặt tên.
- Phiếu **đã gắn lượt tiếp nhận** mà hồ sơ người bệnh **chưa có mã y tế** (quyết định 127): khi mở trang, phần mềm tự lấy mã người bệnh của lượt đó trên HIS (khung xanh *Đang lấy mã y tế từ HIS…*, dòng phiếu ghi **Đang lấy mã y tế**), điền vào hồ sơ người bệnh rồi tải lại bảng: phiếu có tên file, chọn được, và trang báo *Đã cập nhật mã y tế từ HIS cho … hồ sơ người bệnh*. Phần mềm xét **mọi lượt đã gắn với hồ sơ** (cả phiếu ngày khác, khoa khác không hiện trong bảng; phiếu đã thu hồi không tính) và chỉ điền khi mọi lượt đều tra lại được trên HIS và cùng một mã. Phiếu chưa lấy được mã vẫn **Không xuất được**, kèm lý do: HIS không trả mã của một lượt đã gắn với hồ sơ; các lượt đã gắn với hồ sơ mang mã khác nhau; mã trên HIS đã thuộc một hồ sơ khác (có thể trùng hồ sơ: kiểm tra ở trang **Người bệnh**); hồ sơ vừa được cập nhật cùng lúc (bấm **Tải lại**); HIS không phản hồi (bấm **Tải lại** sau ít phút). Khi đó nhập mã y tế trong hồ sơ người bệnh như trước. Mã có sẵn trong hồ sơ không bị thay; mã tự điền sai thì người có quyền quản lý người bệnh sửa hoặc xóa trong hồ sơ. Rời trang khi đang lấy mã thì phần mềm dừng lấy; mở lại trang thì lấy tiếp. Mỗi lần điền được ghi nhật ký hệ thống (**Tự điền mã y tế theo lượt tiếp nhận trên HIS**).
- Mỗi lần trang hiện tối đa 500 phiếu (phiếu hoàn tất sớm hơn trước). Nhiều hơn thì trang báo: thu hẹp khoảng ngày hoặc lọc theo mẫu, khoa. Với lọc **Chưa xuất**, xuất xong 500 phiếu đầu thì bảng tự hiện các phiếu chưa xuất tiếp theo.
- Nút tải ở cuối dòng tải riêng một file về thư mục tải xuống của trình duyệt (dùng được trên mọi trình duyệt).
- Mỗi file xuất (cả tải riêng) là PDF đã ký của phiếu **có đóng watermark** (quyết định 115): trên mọi trang có dòng chữ mờ, nghiêng, lặp khắp trang **Họ tên · tên đăng nhập** của người xuất và **Xuất PDF ngày giờ** (giờ Việt Nam). Nội dung, chữ ký trên phiếu vẫn đọc rõ. PDF đã ký lưu trên máy chủ không đổi; xem, tải phiếu ở trang chi tiết phiếu không có watermark xuất.
- Trước khi ghi, phần mềm kiểm tra file tải về đúng là PDF đã ký của phiếu (so mã băm SHA-256 của PDF đã ký lưu trên máy chủ, ghi kèm trong file). Nhờ vậy file đã xuất trước đây, dù có watermark của người khác, lúc khác, hay xuất bằng bản phần mềm trước quyết định 115 (chưa có watermark), vẫn được nhận là **Đã có trong thư mục** và không ghi thêm bản mới. Mỗi file xuất (cả tải riêng) ghi vào nhật ký hệ thống (**Xuất PDF phiếu ra thư mục**) kèm tên file.
- File đã ghi ra thư mục không còn do phần mềm quản lý: giữ theo đúng quy định bảo mật của bệnh viện.
- **Phiếu nhận định ngoại trú** (quyết định 142, 187): tài khoản có thêm quyền xem phiếu nhận định (phần 19) thấy chung mọi loại phiếu trong một bảng (**Tất cả phiếu**, mặc định); đầu trang có nút chọn riêng **Phiếu đăng ký khám, cam kết nhập viện** hoặc **Phiếu nhận định ngoại trú**. Ô lọc **Mẫu phiếu** chỉ có khi xem riêng phiếu đăng ký khám, cam kết nhập viện; giới hạn 500 phiếu tính riêng cho mỗi loại. Phiếu nhận định chỉ khác:
  - thư mục con là `QT-KNGT-BM10`, phiếu dành cho bác sĩ là `QT-KNGT-BM10-BS`; chỉ hiện phiếu nhận định của khoa/phòng mình (toàn viện khi có quyền xem mọi khoa);
  - phiếu **mở lại rồi ký lại** sau khi đã xuất thì trở về **Chưa xuất**, cột **Đã xuất** ghi **Ký lại, cần xuất lại**. Xuất lại vào cùng thư mục thì file mới thêm **_2** vào tên, file cũ không bị ghi đè: bỏ file cũ bằng tay;
  - mỗi file xuất ghi nhật ký hệ thống (**Xuất PDF phiếu nhận định ra thư mục**).
- Khung xanh đầu trang nhắc *"PDF xuất ra có thể có ảnh điểm chỉ của người bệnh (dữ liệu sinh trắc học). Chỉ lưu vào thư mục đã phân quyền, không chép ra USB."* (quyết định 130): phiếu người bệnh điểm chỉ tại kiosk có ảnh vân tay trong ô ký, và file xuất ra không mã hóa, như phiếu ký tay.

**Quy tắc đặt tên file.** Dòng **Quy tắc đặt tên** ở đầu trang cho biết quy tắc đang dùng và tên file ví dụ. Người có quyền cấu hình hệ thống (mặc định là quản trị hệ thống) bấm **Sửa quy tắc**:

1. Gõ quy tắc: chữ cố định xen các trường trong ngoặc nhọn, ví dụ `{SoTiepNhan}-{MaNguoiBenh}` (mặc định) hoặc `PDT_{NgayHoanTat}_{SoPhieu}`. Bấm tên trường bên dưới ô nhập để thêm vào cuối quy tắc. Dòng **Ví dụ** dưới ô nhập hiện tên file mẫu.
2. Bấm **Lưu**. Quy tắc áp dụng ngay cho lần xuất sau; mỗi lần đổi ghi vào nhật ký hệ thống. Bấm **Dùng mặc định** để về quy tắc mặc định.

| Trường | Giá trị | Ví dụ |
|---|---|---|
| `{SoTiepNhan}` | Số lượt tiếp nhận gắn với phiếu | TN0001 |
| `{MaNguoiBenh}` | Mã y tế của người bệnh | YT000123 |
| `{SoPhieu}` | Số phiếu | PDT-2026-000123 |
| `{MaMau}` | Mã mẫu phiếu | QT-KNGT-BM02 |
| `{MaKhoa}` | Mã khoa/phòng của phiếu | KKB |
| `{NgayHoanTat}` | Ngày hoàn tất (năm tháng ngày, giờ Việt Nam) | 20261212 |
| `{GioHoanTat}` | Giờ hoàn tất (giờ phút giây, giờ Việt Nam) | 093015 |

Không ghi đuôi `.pdf` (phần mềm tự thêm) và không dùng các ký tự `\ / : * ? " < > |` trong quy tắc. Giá trị của phiếu có các ký tự này (ví dụ số tiếp nhận có dấu `/`) thì ký tự đó được thay bằng `_`. Quy tắc dài tối đa 150 ký tự.

### 6.5. Đẩy PDF lên HIS

PDF phiếu đã ký vào bệnh án của đúng lượt tiếp nhận trên HIS, không phải in hay tải lên bằng tay. Giấy cam kết nhập viện vào **bệnh án nội trú**, phiếu đăng ký khám và phiếu nhận định vào hồ sơ ngoại trú. Dùng cho **phiếu đăng ký khám bệnh**, **giấy cam kết nhập viện nội trú** và **phiếu nhận định ban đầu** (điều dưỡng, bác sĩ), khi quản trị đã bật chức năng (mục 8.5).

Có hai cách, dùng cùng lúc được:

- **Phần mềm tự gửi** (quyết định 206): phiếu ngoại trú ký xong 15 phút (bệnh viện đổi được) thì tự lên HIS, đứng tên **người ký hoàn tất phiếu**. Quản trị phải bật riêng phần này.
- **Gửi tay**: người có quyền *Đẩy PDF phiếu đã ký lên HIS* chọn phiếu rồi bấm gửi, file đứng tên **người bấm gửi**. Giấy cam kết nhập viện luôn gửi tay.

Người ký phiếu và người gửi tay liên kết tài khoản HIS **một lần** ở *Tài khoản của tôi* (mục 1.5). Trang phiếu có một dòng cho biết phiếu đã lên HIS chưa.

**Gửi tay.**

1. Vào **Ngoại trú** → **Đẩy lên HIS**. Trang hiện phiếu ký xong hôm nay; đổi ngày (có nút **Hôm qua và hôm nay**, **7 ngày qua**), loại phiếu hoặc khoa ở phía trên.
2. Ở mục **Chờ gửi** (hoặc **Lỗi**), chọn các phiếu rồi bấm **Gửi … phiếu lên HIS**, bấm **Gửi**. Phiếu đang chờ tự gửi cũng gửi ngay được.
3. Xem kết quả từng phiếu. **Đã lên HIS** là xong.

![Trang Đẩy PDF lên HIS](huong-dan-su-dung/day-len-his.png)

*Hình 6.4. Trang **Đẩy PDF lên HIS** nối HIS giả lập (dữ liệu giả lập).*

| Trạng thái | Nghĩa là | Cần làm |
|---|---|---|
| **Chờ tự gửi** | Phần mềm sẽ tự gửi; dòng nhỏ ghi giờ dự kiến, và lý do nếu lần thử trước chưa được | Không cần làm gì |
| **Chờ liên kết** | Người ký chưa liên kết tài khoản HIS; dòng nhỏ ghi tên người ký | Nhắc người ký liên kết, hoặc chọn và gửi tay |
| **Chưa gửi** | Đủ điều kiện nhưng phần mềm không tự gửi | Chọn và gửi |
| **Chưa đủ điều kiện** | Còn thiếu lượt tiếp nhận, mã y tế hoặc nơi lưu của mẫu phiếu, hoặc nơi lưu phải chọn lại; dòng nhỏ ghi rõ thiếu gì | Bổ sung rồi bấm **Tải lại**. Phiếu không cần lên HIS thì chọn rồi bấm **Không gửi** |
| **Gửi lỗi** | HIS không nhận, phần mềm không tự gửi lại; dòng nhỏ ghi lý do | Sửa theo lý do rồi gửi lại. Vẫn lỗi thì gửi dòng lý do cho phòng CNTT (dòng có số tiếp nhận hoặc mã y tế thì chỉ gửi trong kênh nội bộ của bệnh viện) |
| **Đã lên HIS** | HIS đã có file. Có chữ *(tự gửi)* là do phần mềm gửi | Bấm **Xem PDF đã gửi** để xem đúng bản đã gửi |
| **Không gửi** | Có người đánh dấu không gửi phiếu này; dòng nhỏ ghi lý do | Đổi ý thì chọn rồi gửi tay |

- Mỗi phiếu chỉ lên HIS **một lần**. Bấm gửi lại không sinh file trùng.
- Phần mềm chỉ tự gửi phiếu ký **từ lúc bật tự gửi**. Phiếu ký trước đó, hoặc ký quá 30 ngày mà chưa lên thì gửi tay.
- Phiếu không cần đưa lên HIS (HIS đã có file do khoa tải lên, người bệnh không nhập viện…): chọn phiếu, bấm **Không gửi**, chọn lý do. Phần mềm thôi tự gửi phiếu đó.
- Ký nhầm mà phần mềm chưa gửi thì mở lại hoặc thu hồi phiếu trong thời gian chờ, bản đó không lên HIS.
- Báo *HIS chưa có bệnh án nội trú của lượt tiếp nhận …* (chỉ gặp ở phiếu lưu trong bệnh án nội trú, như **giấy cam kết nhập viện**): không phải lỗi, khoa làm bệnh án trên HIS xong thì gửi lại. Giấy vẫn ở mục **Chờ gửi** (đã có lần gửi lỗi trước đó thì ở mục **Lỗi**); sang hôm khác thì bấm **7 ngày qua** để thấy lại giấy. Khoa đã làm bệnh án mà vẫn báo thì xem lại số tiếp nhận của phiếu: gắn nhầm lượt thì thu hồi rồi lập phiếu thay thế (mục 4.1, 4.2); đúng lượt thì báo phòng CNTT, gửi câu báo trong kênh nội bộ của bệnh viện.
- Báo **Chờ bạn xác nhận**: lượt tiếp nhận đã có file cùng loại ở đúng vị trí đó trên HIS, không phải do phần mềm gửi, hoặc phần mềm gửi từ trước khi có ô **Nhóm hồ sơ** (quyết định 207) hay trước khi phòng CNTT đổi danh mục loại tài liệu (quyết định 208). Mở HIS xem file đó trước, vẫn cần thêm thì bấm **Vẫn gửi**. Lúc tự gửi mà gặp vậy thì phiếu vào mục **Lỗi** để có người xem.
- Dải chữ đầu trang cho biết đang nối HIS **giả lập**, **thử nghiệm** hay **đang chạy**. Bên dưới là tình trạng tự gửi: chạy từ lúc nào, có đang dừng vì HIS lỗi không.

**Cần gỡ trên HIS.** Phiếu đã lên HIS rồi bị thu hồi, mở lại hoặc ký lại thì bản cũ vẫn nằm trên HIS, phần mềm **không gỡ được**. Thẻ **Cần gỡ trên HIS** liệt kê các bản đó, kèm lý do và **mã đối chiếu** để tìm đúng file.

1. Gỡ file trên HIS, hoặc gửi mã đối chiếu cho người quản lý HIS gỡ. Gửi nhầm phiếu thì cũng báo người quản lý HIS.
2. Gỡ xong mới bấm **Đã gỡ trên HIS** → **Đã gỡ**. Phần mềm ghi nhật ký người đánh dấu.

**Đối chiếu theo ngày.** Thẻ **Đối chiếu theo ngày** đếm phiếu ký xong từng ngày: bao nhiêu phiếu đã lên HIS, đang chờ, lỗi, chưa đủ điều kiện, không gửi. Bấm vào số để mở danh sách phiếu ngày đó; ba cột chờ tự gửi, chờ liên kết, chưa gửi cùng mở mục **Chờ gửi**, xem cột trạng thái để phân biệt. Ngày nào **Ký xong** bằng **Đã lên HIS** cộng **Không gửi** là ngày đó xong.

**Người nhận báo lỗi** (chọn ở mục 8.5) nhận thông báo trên thiết bị (loại **Trình ký văn bản, việc sau họp**, mục 1.9) khi có phiếu lỗi, phiếu ký quá 24 giờ chưa lên HIS hoặc bản cần gỡ: mỗi ngày nhiều nhất một tin nhắc, từ 8 giờ đến 20 giờ; có bản mới cần gỡ thì báo ngay trong giờ đó. Phiếu của mẫu chưa chọn nơi lưu trên HIS không tính vào tin nhắc. Tin chỉ có số lượng, không có thông tin người bệnh.

---

<a id="kiem-tra"></a>

## 7. Kiểm tra

Vai trò Kiểm tra (thanh tra, pháp chế, quản lý chất lượng) chỉ đọc: xem phiếu và hồ sơ người bệnh của toàn viện, xem mẫu phiếu, báo cáo, danh sách người dùng và nhật ký hệ thống. Mỗi lần xem phiếu, mở khung **Chép thông tin**, xem hồ sơ người bệnh, tải PDF đều được ghi nhật ký.

### 7.1. Nhật ký hệ thống

1. Bấm **Nhật ký hệ thống** trên menu.
2. Lọc theo **Hành động**, **Loại đối tượng**, **Mã đối tượng (Id)**, khoảng thời gian (**Từ thời điểm** – **Đến thời điểm**).
3. Bấm dấu **+** ở đầu dòng để xem chi tiết: **Mã yêu cầu** và nội dung thay đổi.
4. Với phiếu và người bệnh, bấm mã đối tượng để mở phiếu hoặc hồ sơ đó.

![Nhật ký hệ thống, một dòng đang mở chi tiết](huong-dan-su-dung/85-nhat-ky.png)

*Hình 7.1. Nhật ký hệ thống: mỗi dòng ghi thời điểm, người dùng, hành động, đối tượng, địa chỉ IP. Dòng đầu đang mở chi tiết.*

Nhật ký chỉ ghi thêm, không ai sửa hay xóa được. Giá trị nhạy cảm (số CCCD, số điện thoại, nội dung phiếu, mật khẩu) đã được che khi ghi.

### 7.2. Xem phiếu

Mở **Ngoại trú → Phiếu đăng ký khám bệnh ngoại trú** (giấy cam kết nhập viện: **Nội trú → Giấy cam kết nhập viện nội trú**), tìm và mở phiếu như mục 2.14. Người kiểm tra chỉ xem: không có nút sửa, xác nhận hay thu hồi. Bấm **Xem PDF đã ký** để xem bản đã ký. Phần **Lịch sử phiếu** cho biết ai làm gì, lúc nào, và mã SHA-256 của PDF đã ký.

![Người kiểm tra xem phiếu đã hoàn tất](huong-dan-su-dung/86-xem-phieu-kiem-tra.png)

*Hình 7.2. Người kiểm tra xem phiếu: chỉ có nút **Xem PDF đã ký**.*

---

<a id="quan-tri"></a>

## 8. Quản trị hệ thống

Quản trị hệ thống có toàn quyền: mọi chức năng ở các phần trên, cùng menu **Quản trị** gồm **Người dùng**, **Vai trò và quyền**, **Khoa/phòng**, **Cấu hình hệ thống**.

### 8.1. Người dùng

Bấm **Quản trị** → **Người dùng**. Danh sách chia hai thẻ: **Đang sử dụng** và **Ngưng sử dụng** (số trong ngoặc là số tài khoản của thẻ, quyết định 51). Tìm theo họ tên, tên đăng nhập, chức danh; lọc theo **Khoa/phòng**. Cột **Trạng thái** (thẻ Đang sử dụng): **Hoạt động**, **Tạm khóa** (nhập sai mật khẩu nhiều lần), **Tạm khóa tra cứu** (tài khoản kiosk).

![Danh sách người dùng](huong-dan-su-dung/90-nguoi-dung.png)

*Hình 8.1. Thẻ **Đang sử dụng**: khoa chính (dưới đó là dòng "Khoa khác: …" nếu có), vai trò, trạng thái, lần đăng nhập gần nhất. Cột **Thao tác** ở bên phải.*

Thêm người dùng:

1. Bấm **Thêm người dùng**.
2. Nhập **Tên đăng nhập** (chữ không dấu, số, dấu chấm, gạch ngang, gạch dưới), **Họ tên**, **Chức danh**.
3. Chọn **Khoa/phòng chính** (khoa mặc định khi lập phiếu, lập báo cáo điều dưỡng) và **Vai trò** (chọn được nhiều vai trò). Nhân viên làm ở nhiều khoa: chọn thêm ở ô **Khoa/phòng khác** (tối đa 20 khoa).
4. Nhập **Email**, **Số điện thoại** nếu có.
5. Nhập **Mật khẩu ban đầu** (theo quy tắc mật khẩu ở mục 1.2). Người dùng phải đổi mật khẩu ở lần đăng nhập đầu tiên.
6. Bấm **Lưu**. Báo tên đăng nhập và mật khẩu ban đầu cho người dùng theo cách an toàn.

Tài khoản cho **đơn vị gửi mẫu cận lâm sàng** (người ngoài bệnh viện) tạo cũng ở đây, với vai trò **Đơn vị gửi mẫu CLS** và ô **Đơn vị gửi mẫu** thay cho khoa/phòng: xem mục 18.8.

<img src="huong-dan-su-dung/91-them-nguoi-dung.png" alt="Hộp thêm người dùng" width="620">

*Hình 8.2. Hộp **Thêm người dùng**: điều dưỡng khoa chính Khoa Khám bệnh, làm thêm ở Khoa Nội tổng hợp.*

Sửa, ngưng sử dụng, mở khóa, đặt lại mật khẩu (thẻ **Đang sử dụng**):

- Bấm **Sửa** để sửa họ tên, chức danh, khoa/phòng chính, khoa/phòng khác, vai trò, email, số điện thoại. Không đổi được tên đăng nhập.
- Bấm nút **⋯** ở cột **Thao tác** để chọn:
  - **Ngưng sử dụng**: khi nhân viên nghỉ việc, chuyển công tác, nghỉ dài ngày. Người dùng bị đăng xuất khỏi mọi thiết bị, không đăng nhập được; tài khoản chuyển sang thẻ **Ngưng sử dụng**. Phiếu, báo cáo, nhật ký đã có vẫn giữ nguyên;
  - **Mở khóa**: chỉ có khi tài khoản đang **Tạm khóa** (nhập sai mật khẩu) hoặc là tài khoản kiosk đang **Tạm khóa tra cứu** (người bệnh nhập sai ngày sinh nhiều lần). Mở khóa tài khoản kiosk thì máy tra cứu lại được ngay;
  - **Đặt lại mật khẩu**: đặt mật khẩu tạm. Mọi phiên đăng nhập của người dùng bị đăng xuất. Người dùng phải đổi mật khẩu ở lần đăng nhập tiếp theo.

<img src="huong-dan-su-dung/92-thao-tac-nguoi-dung.png" alt="Menu thao tác khác của một người dùng" width="600">

*Hình 8.3. Menu **⋯**: **Ngưng sử dụng**, **Đặt lại mật khẩu** (và **Mở khóa** khi tài khoản đang tạm khóa).*

Thẻ **Ngưng sử dụng** (quyết định 51): các tài khoản đã ngưng sử dụng, mỗi dòng có **Sửa**, **Sử dụng lại**, **Xóa**.

- **Sử dụng lại**: khi nhân viên quay lại làm việc. Người dùng đăng nhập lại được ngay với mật khẩu hiện tại (quên mật khẩu thì **Đặt lại mật khẩu** ở thẻ **Đang sử dụng**). Nên kiểm tra lại khoa, vai trò bằng nút **Sửa** trước khi sử dụng lại.
- **Xóa**: khi tài khoản tạo nhầm, trùng, hoặc không còn cần giữ trong danh sách. Chỉ xóa được tài khoản đã ngưng sử dụng (ngưng sử dụng trước, rồi xóa ở thẻ này). Bấm **Xóa**, đọc hộp xác nhận rồi bấm **Xóa**:
  - tài khoản biến khỏi cả hai thẻ, không đăng nhập và không sử dụng lại được; vai trò, khoa của tài khoản được gỡ;
  - **tên đăng nhập đó không tạo lại được** (để nhật ký không nhầm người); cần tài khoản mới thì đặt tên đăng nhập khác;
  - phiếu đã ký, báo cáo, nhật ký vẫn giữ tên người này; nhật ký hệ thống ghi người xóa, lúc xóa;
  - **không hoàn tác được**.

![Thẻ Ngưng sử dụng: các tài khoản đã ngưng, nút Sửa, Sử dụng lại, Xóa](huong-dan-su-dung/92a-ngung-su-dung.png)

*Hình 8.3a. Thẻ **Ngưng sử dụng**: tài khoản nghỉ việc, chuyển công tác và một tài khoản tạo nhầm (dữ liệu giả lập).*

![Hộp xác nhận xóa tài khoản](huong-dan-su-dung/92b-xoa-tai-khoan.png)

*Hình 8.3b. Hộp xác nhận **Xóa tài khoản**: tài khoản tạo nhầm được xóa; tên đăng nhập không tạo lại được.*

Dữ liệu theo khoa:

- Tài khoản thấy phiếu, trang Tổng quan, báo cáo thống kê, xuất dữ liệu và báo cáo điều dưỡng của **khoa chính và các khoa khác** của mình, cùng phiếu do mình lập. Danh sách người bệnh cũng theo khoa (mục 2.1): người bệnh có phiếu ở các khoa đó, phiếu mình lập hoặc hồ sơ mình tiếp nhận; người bệnh khác tìm bằng đúng mã người bệnh hoặc đủ 12 số CCCD.
- Danh sách người dùng ghi khoa chính, dưới đó là *Khoa khác: …*. Lọc theo **Khoa/phòng** tìm cả người có khoa đó là khoa khác.
- Người cần xem mọi khoa (Kế hoạch tổng hợp, ban giám đốc, kiểm tra): không cần chọn hết các khoa, hãy gán vai trò có quyền **Xem dữ liệu toàn viện** (mục 8.3).
- Đổi khoa của tài khoản có hiệu lực sau tối đa 15 phút, hoặc ngay khi người dùng đăng xuất rồi đăng nhập lại.
- Khoa đang gán cho tài khoản nào (khoa chính hay khoa khác) thì không xóa được, chỉ chuyển sang ngừng sử dụng (mục 8.4).

**Mã HIS** (quyết định 181). Mã của người này trên HIS, dùng để báo đúng bác sĩ khám. Mỗi mã chỉ gắn với một tài khoản. Không dùng để đăng nhập; để trống nếu không cần.

### 8.2. Tài khoản cho máy kiosk

Mỗi máy kiosk dùng một tài khoản riêng:

1. **Thêm người dùng**, ví dụ tên đăng nhập `kiosk.kkb`.
2. Chọn **Khoa/phòng chính** là khoa đặt máy. Phiếu lập trên kiosk thuộc khoa này. Tài khoản kiosk không có khoa/phòng khác.
3. Chọn **chỉ một** vai trò **Kiosk người bệnh**. Phần mềm từ chối nếu thêm vai trò khác hoặc không chọn khoa.
4. Đặt mật khẩu ban đầu, bấm **Lưu**. Nhân viên đăng nhập máy kiosk lần đầu và đổi mật khẩu.
5. Chọn các mẫu dùng trên kiosk ở **Cấu hình hệ thống** (mục 8.5).

Tài khoản kiosk chỉ dùng được màn hình kiosk. Mở trang khác cũng bị đưa về kiosk.

<img src="huong-dan-su-dung/93-tao-tai-khoan-kiosk.png" alt="Tạo tài khoản kiosk" width="620">

*Hình 8.4. Tài khoản kiosk: một vai trò **Kiosk người bệnh** và khoa đặt máy.*

### 8.3. Vai trò và quyền

Bấm **Quản trị** → **Vai trò và quyền**. Cột trái liệt kê các vai trò, mỗi vai trò ghi mã và số quyền. Vai trò có sẵn của phần mềm mang nhãn **Có sẵn**; vai trò quản trị thêm mang nhãn **Tự tạo**.

**Sửa quyền của vai trò:**

1. Chọn vai trò ở cột trái.
2. Đánh dấu hoặc bỏ dấu các quyền theo nhóm: **Hệ thống**, **Người bệnh**, **Mẫu phiếu**, **Phiếu đăng ký khám, cam kết nhập viện**, **Báo cáo và xuất dữ liệu**, **Báo cáo điều dưỡng**, **Phạm vi dữ liệu**, **Kiểm thử**, **Nội kiểm đường huyết** (mục 11), **Kết quả nguy cấp** (mục 12).
3. Bấm **Lưu thay đổi** (hoặc **Hủy thay đổi** để bỏ).

**Thêm vai trò** (ví dụ vai trò cho Ban giám đốc, Dược sĩ lâm sàng):

1. Bấm **Thêm vai trò** ở góc phải.
2. Nhập **Tên vai trò** (không trùng tên vai trò khác) và **Mô tả** nếu cần.
3. Muốn bắt đầu từ quyền của một vai trò có sẵn thì chọn vai trò đó ở ô **Lấy sẵn quyền từ vai trò**. Không chọn thì vai trò mới chưa có quyền nào.
4. Bấm **Lưu**. Vai trò mới được chọn ngay ở cột trái. Đánh dấu, bỏ dấu quyền cho đúng việc rồi bấm **Lưu thay đổi**.
5. Gán vai trò cho nhân viên ở **Quản trị → Người dùng** (mục 8.1).

Mã vai trò được tạo tự động từ tên, bắt đầu bằng `VT_` (ví dụ `VT_DUOC_SI_LAM_SANG`), và không đổi về sau.

**Bước xác nhận của mẫu phiếu chỉ chọn được bốn vai trò có sẵn:** Bác sĩ, Điều dưỡng, Tiếp đón, Trưởng khoa; ô chọn không có vai trò tự tạo. Nhân viên cần ký xác nhận thì gán thêm vai trò có sẵn đó cho tài khoản, cùng với vai trò tự tạo.

**Sửa tên, mô tả:** chọn vai trò, bấm **Sửa tên, mô tả**, sửa rồi bấm **Lưu**. Đổi được cả tên vai trò có sẵn. Mã vai trò giữ nguyên, nên tài khoản và mẫu phiếu đang dùng vai trò không bị ảnh hưởng.

**Xóa vai trò:** chỉ xóa được vai trò **Tự tạo**. Chọn vai trò, bấm **Xóa vai trò** rồi **Xóa**. Phần mềm không cho xóa khi:

- vai trò còn gán cho tài khoản nào, kể cả tài khoản đã khóa: bỏ vai trò khỏi các tài khoản đó ở **Quản trị → Người dùng** trước;
- vai trò đang dùng trong cấu hình ký của mẫu phiếu (bước xác nhận cuối hoặc bước xác nhận trung gian, kể cả phiên bản cũ): chọn vai trò khác cho mẫu đó trước.

Người dùng nhận quyền mới khi phiên đăng nhập được làm mới (tối đa 15 phút). Vai trò **Quản trị hệ thống** luôn có toàn bộ quyền, trừ quyền **Dùng phần mềm từ ngoài mạng bệnh viện** (mục 8.8). Vai trò **Kiosk người bệnh** có quyền cố định. Quyền của hai vai trò này không sửa được, và quyền **Dùng kiosk người bệnh tự làm phiếu** chỉ dành cho vai trò Kiosk người bệnh. Vai trò **Đơn vị gửi mẫu CLS** (mục 18.8) cũng có quyền cố định, không sửa được: quyền *Đơn vị gửi mẫu (người ngoài bệnh viện): lập, sửa, thu hồi phiếu đăng ký người bệnh của đơn vị mình…* (nhóm **Gửi mẫu cận lâm sàng**) chỉ dành cho vai trò này, không đánh dấu được cho vai trò khác (Quản trị hệ thống cũng không có).

Quyền **Xem dữ liệu toàn viện** cho phép xem phiếu của mọi khoa. Không có quyền này thì chỉ thấy phiếu của các khoa của mình (khoa chính và khoa khác, mục 8.1) và phiếu mình lập.

<img src="huong-dan-su-dung/94a-them-vai-tro.png" alt="Hộp Thêm vai trò" width="420">

*Hình 8.5a. Hộp **Thêm vai trò**: tên, mô tả, lấy sẵn quyền từ vai trò **Điều dưỡng**.*

![Vai trò và quyền](huong-dan-su-dung/94-vai-tro-quyen.png)

*Hình 8.5. Vai trò **Dược sĩ lâm sàng** vừa thêm (nhãn **Tự tạo**, mã `VT_DUOC_SI_LAM_SANG`), quyền lấy sẵn từ vai trò Điều dưỡng; có nút **Sửa tên, mô tả** và **Xóa vai trò**.*

### 8.4. Khoa/phòng

Bấm **Quản trị** → **Khoa/phòng**.

**Khi phần mềm đã kết nối API thông tin người bệnh**, danh mục khoa/phòng **lấy từ HIS**. Trang có dòng *"Danh mục khoa/phòng lấy từ HIS: không thêm, sửa, xóa ở đây."* và không có nút thêm, sửa, xóa. Khi HIS thêm, đổi tên hoặc ngừng dùng khoa/phòng, bấm **Lấy danh mục từ HIS**:

- Khoa/phòng trùng mã trên HIS: cập nhật tên theo HIS. Khoa/phòng nhập tay trước đây có tên trùng tên trên HIS: nhận mã HIS, người dùng và phiếu đã gắn giữ nguyên. Khoa/phòng chỉ có trên HIS: thêm mới.
- Khoa/phòng không còn trên HIS: chuyển sang **Ngừng sử dụng**. Màn hình ghi tên các khoa này; chuyển người dùng của khoa đó sang khoa mới ở **Người dùng** (mục 8.1).
- Màn hình báo lỗi (API chưa có câu truy vấn danh mục khoa/phòng, HIS không trả lời) thì danh mục giữ nguyên. Báo phòng CNTT (`docs/trien-khai.md` mục 5.9).

**Khi chưa kết nối API thông tin người bệnh**, quản trị tự quản lý danh mục:

- **Thêm khoa/phòng**: nhập **Mã khoa** (ví dụ KKB), **Tên khoa/phòng**, chọn **Trạng thái** (**Đang sử dụng** hoặc **Ngừng sử dụng**), bấm **Lưu**.
- **Sửa**: đổi mã, tên, trạng thái.
- **Xóa**: chỉ xóa được khoa chưa có người dùng (không là khoa chính hay khoa khác của tài khoản nào). Khoa không dùng nữa thì đặt **Ngừng sử dụng**.

![Danh sách khoa/phòng](huong-dan-su-dung/95-khoa-phong.png)

*Hình 8.6. Danh sách khoa/phòng khi chưa kết nối API thông tin người bệnh (có nút thêm, sửa, xóa).*

### 8.5. Cấu hình hệ thống

Bấm **Quản trị** → **Cấu hình hệ thống**. Mọi thay đổi ở đây được ghi nhật ký hệ thống.

**Tên đơn vị in trên phiếu.** Nhập **Cơ quan chủ quản**, **Tên bệnh viện**, **Địa danh** (in ở dòng ngày tháng, ví dụ "Hà Nội, ngày … tháng … năm …"), bấm **Lưu**. Phiếu in sau khi lưu dùng tên mới. PDF đã ký giữ nguyên. Khi chưa nhập, phiếu dùng giá trị mẫu như trong ảnh. Hãy nhập tên đơn vị thật trước khi đưa vào sử dụng.

**Logo bệnh viện.** Bấm **Tải logo lên** (hoặc **Thay logo**), chọn ảnh PNG hoặc JPG, tối đa 1 MB, nên là ảnh vuông nền trắng hoặc trong suốt, rộng từ 300 điểm ảnh. Bấm **Bỏ logo** để bỏ. Logo dùng ở:

- góc trên bên trái PDF phiếu đồng thuận, sổ nội kiểm, sổ kết quả nguy cấp tạo sau khi lưu;
- **logo của phần mềm trên web** (quyết định 61): thanh trên cùng, trang đăng nhập, biểu tượng trên thẻ trình duyệt. Máy đang mở phần mềm thấy logo mới khi tải lại trang. Chưa có logo thì phần mềm dùng biểu tượng mặc định;
- giữa **mã QR điểm danh** trên màn hình đặt tại khoa (quyết định 84, mục 15.6). Đổi logo xong, thử quét mã điểm danh bằng vài điện thoại.

![Thanh trên cùng có logo bệnh viện](huong-dan-su-dung/logo-01-thanh-tren.png)

<img src="huong-dan-su-dung/logo-02-dang-nhap.png" alt="Trang đăng nhập có logo bệnh viện" width="320">

*Hình 8.6a. Logo bệnh viện (logo giả lập) trên thanh trên cùng và trang đăng nhập.*

![Cấu hình tên đơn vị và logo](huong-dan-su-dung/96-cau-hinh-ten-don-vi-logo.png)

*Hình 8.7. **Tên đơn vị in trên phiếu** (đang là giá trị mẫu) và **Logo bệnh viện** (chưa có logo).*

**Khung chữ ký.** Ảnh thiết kế của bệnh viện (logo, viền màu) làm nền khung ký trên điện thoại, kiosk, máy tính và khung chữ ký mẫu. Trên PDF, mỗi chỗ ký in khung này: đã ký thì chữ ký nằm giữa khung, chưa ký thì khung trống. Ảnh phải là **PNG**, tối đa 1 MB, nên ngang tỉ lệ 4:3, rộng từ 1200 điểm ảnh. Kiosk Windows màn hình ngang đã cài điểm chỉ (trình duyệt được phép kết nối chương trình điểm chỉ) thì khung ký thấp hơn và hẹp lại theo tỉ lệ ảnh, kể cả lúc máy đọc chưa sẵn sàng nên chưa có nút **Điểm chỉ thay chữ ký**; bệnh viện dùng điểm chỉ ở kiosk như vậy thì ảnh ngang hơn (khoảng 2,5:1) vừa khung hơn. Bấm **Tải khung lên** (hoặc **Thay khung**, **Bỏ khung**). Có hiệu lực ở màn hình ký mở sau khi lưu và PDF tạo sau khi lưu.

**Kiosk người bệnh tự làm phiếu.** Chọn các mẫu người bệnh tự làm trên kiosk, **theo thứ tự làm**, rồi bấm **Lưu mẫu kiosk**. Chỉ chọn được mẫu đã phát hành. Chỉ dùng mẫu người bệnh tự trả lời được (không có bảng nhiều dòng hay ngày giờ). Phiếu nhiều mục chuyên môn (ví dụ BM10) để điều dưỡng làm. Mẫu nào không dùng được trên kiosk thì có khung cảnh báo.

![Cấu hình khung chữ ký và kiosk](huong-dan-su-dung/97-cau-hinh-khung-chu-ky-kiosk.png)

*Hình 8.8. **Khung chữ ký** (chưa có khung) và **Kiosk người bệnh tự làm phiếu** với ba mẫu theo thứ tự làm.*

**Gắn phiếu với lượt tiếp nhận (HIS).** Bật công tắc **Bắt buộc chọn lượt tiếp nhận khi ký hoàn tất phiếu**: người ký hoàn tất phải chọn lượt tiếp nhận (mục 2.11). Có hiệu lực ngay, không cần khởi động lại.

**Trao đổi nội bộ.** Công tắc **Bật Trao đổi nội bộ** (quyết định 145), **mặc định tắt**. Bật thì nhân viên thấy nút **Trao đổi nội bộ** trong vòng 5 phút (tải lại trang thì thấy ngay). **Tự xóa tin sau (ngày)**: 7 đến 365, mặc định 90; giảm số ngày thì tin cũ hơn bị xóa hẳn. **Tên miền email Teams**: điền thì có nút **Mở Teams** cạnh người có email thuộc tên miền đó. Tắt Trao đổi nội bộ thì không ai nhắn hay đọc được, tin còn hạn vẫn giữ để dùng khi bật lại. **Cho mở phần che của hình** (mặc định tắt): bật thì người gửi được chọn *Che, cho mở xem*, hình gốc có thể có thông tin người bệnh và nằm trên máy chủ 7 ngày; máy chủ thật chỉ bật khi lãnh đạo bệnh viện và pháp chế đồng ý. **Ca trực ngày, đêm bắt đầu lúc** (mặc định 07:00 và 19:00): để biết ai đang trực theo lịch trực đã duyệt. **Tự chuyển tin ưu tiên chưa đọc sau (phút)**: mặc định 5, nhập 0 là không chuyển. **Nhóm cấp cứu** (hiện khi Trao đổi nội bộ đang bật): bấm **Thêm nhóm cấp cứu**, đặt tên, chọn người; tối đa 10 nhóm. Cách dùng: mục [Trao đổi nội bộ](#chat).

**Tự báo kết quả nguy cấp** (quyết định 156), cùng thẻ này, **mặc định tắt**. Đặt số phút chờ giữa các bước (mặc định 3), giờ hành chánh (mặc định 07:00–17:00), và **tên lịch trực lãnh đạo**: ghi đúng tên lịch trực toàn viện mà Phòng KHTH lập và duyệt hằng tháng. Tháng nào chưa duyệt lịch này thì ngoài giờ không có lãnh đạo để báo, chỉ còn khoa cận lâm sàng được nhắc gọi điện.

**Giao diện theo dịp lễ, kỷ niệm** (quyết định 159), **mặc định tắt**. Bật thì đến dịp, menu bên trái, trang Tổng quan và trang đăng nhập tự đổi màu, thêm hình và lời chào; hết dịp tự về như thường. Màn hình ký, kiosk, phiếu in và màu cảnh báo không đổi.

- **Ngày thành lập bệnh viện:** nhập thì có dịp kỷ niệm thành lập, lời chào ghi số năm.
- **Từng dịp:** bật hoặc tắt; **Trước**, **Sau** là số ngày đổi giao diện trước và sau ngày chính (0 đến 30). Tết Nguyên đán, Trung thu tự tính theo âm lịch.
- **Xem thử:** chỉ đổi trên máy đang mở; bấm **Thôi xem thử** hoặc tải lại trang là hết.
- Sửa xong bấm **Lưu giao diện dịp lễ**. Máy khác đổi trong vòng 30 phút, hoặc ngay khi tải lại trang.

![Giao diện theo dịp lễ](huong-dan-su-dung/giao-dien-dip-le.png)

*Hình 8.8b. Đang xem thử Tết Nguyên đán (dữ liệu giả lập).*

**Nhập liệu bằng giọng nói (tiếng Việt).** Công tắc **Cho nhập liệu bằng giọng nói** (quyết định 136), **mặc định tắt**. Bật thì nhân viên có nút micro ở các ô nhập chữ (mục 1.11). Âm thanh do trình duyệt nhận dạng, có thể đi qua dịch vụ của hãng trình duyệt: **chỉ bật khi bệnh viện đã đồng ý**. Tắt lại lúc nào cũng được; máy đang mở phần mềm thấy thay đổi sau khi tải lại trang. Mọi lần bật, tắt được ghi nhật ký hệ thống.

- Công tắc chỉ bật được khi phòng CNTT đã cấu hình kết nối hệ thống thông tin người bệnh. Chưa cấu hình thì công tắc bị mờ và có khung thông báo.
- **HIS lỗi thì tắt** để nhân viên hoàn tất phiếu tiếp (phiếu hoàn tất lúc tắt không gắn lượt tiếp nhận). HIS ổn định thì bật lại.

**Kế thừa phiếu lần trước.** Nhập số ngày (0–365, **0 là tắt**), bấm **Lưu**. Cách hoạt động: xem mục 2.7 và 3.2.

**Thời gian ký của nhân viên** (quyết định 178). Hai ô, tính bằng phút, **0 là không giới hạn** (mặc định):

- **Hạn ký**: quá số phút này kể từ lúc tiếp nhận thì nhân viên phải đề xuất và được duyệt mới ký được (mục 1.13).
- **Thời gian lùi tối đa**: giờ ký đề xuất không được sớm hơn hiện tại quá số phút này.

Trước khi đặt hạn ký, cấp quyền **Đề xuất thời gian ký** cho các vai trò có ký phiếu và kiểm tra Trưởng khoa, Phòng KHTH có quyền duyệt; thiếu quyền thì người ký quá hạn không có cách ký tiếp. Đổi số có hiệu lực ngay, kể cả với phiếu đang chờ ký.

**Báo bác sĩ chưa lập phiếu nhận định** (quyết định 181), **mặc định tắt**. Lượt đã có phiếu điều dưỡng, bác sĩ đã bắt đầu khám mà chưa có phiếu của bác sĩ thì tự nhắn bác sĩ đó qua Trao đổi nội bộ. Chỉ bật khi phòng CNTT đã cấu hình và đo thử trên HIS.

- **Báo sau giờ khám (phút)**: 1 đến 120, mặc định 5.
- **Hỏi HIS cách nhau (phút)**: 1 đến 30, mặc định 2. Không có lượt nào đang chờ thì không hỏi. HIS lỗi hoặc chậm thì tự giãn ra 5 phút, rồi 15 phút.
- **Chạy từ lúc**, **Ngưng lúc**: mặc định 07:00 đến 17:00.
- Cuối thẻ ghi lần hỏi HIS gần nhất và danh sách **bác sĩ chưa khai mã HIS**. Vào **Quản trị** → **Người dùng**, sửa tài khoản của bác sĩ, nhập đúng mã đó vào ô **Mã HIS** (mục 8.1). Từ lượt sau bác sĩ được báo.

**Ký sai thứ tự thời gian** (quyết định 185, 186). Ba quy định trong thẻ *Thời gian ký của nhân viên* (mục 1.13), chọn riêng từng quy định: **Tắt** (mặc định), **Cảnh báo** (người ký xác nhận chịu trách nhiệm thì ký được) hoặc **Chặn** (phải được duyệt thời gian ký). Với quy định của bác sĩ nên chọn **Cảnh báo**: chọn Chặn thì mọi phiếu bác sĩ ký sau khi đã bắt đầu khám đều phải duyệt. Xem ai đã xác nhận: **Nhật ký hệ thống**, thao tác *Ký sai thứ tự thời gian, đã xác nhận chịu trách nhiệm*. Hạn ký theo số phút không đổi: quá hạn vẫn phải duyệt.

**Nhắc điều dưỡng về phiếu nhận định** (quyết định 184), **mặc định tắt**. Bật riêng từng trường hợp và đặt số phút (1–480, mặc định 10): phiếu đã lập mà chưa ký, lượt đã ký xong phiếu đăng ký mà chưa có phiếu điều dưỡng. Trường hợp sau chọn báo **Điều dưỡng của khoa** hoặc **Trưởng khoa**; khoa lấy theo phiếu đăng ký khám bệnh. Cần bật Trao đổi nội bộ.

**Phiếu nhận định ngoại trú: lập trễ, lập bù** (quyết định 183). Hai số, **0 là không áp dụng** (mặc định): quá số phút này kể từ lúc tiếp nhận thì phải ghi lý do lập trễ; quá số ngày này thì không lập bù được (1 ngày là lượt hôm nay và hôm qua).

**Phiếu nhận định ngoại trú: nhóm bệnh nhi.** Nhập số tháng tuổi phân nhóm (12–252, mặc định **192**), bấm **Lưu**. Người bệnh có số tháng tuổi **nhỏ hơn** số này làm phần dinh dưỡng của bệnh nhi (PNST), còn lại làm phần của người lớn (mục 19.4). Số tuổi in trên phiếu ("bệnh nhi < 16 tuổi") tự tính theo số tháng này. Có hiệu lực ngay với phiếu mới và phiếu nháp; phiếu đã ký giữ nguyên.

**Phiếu nhận định ngoại trú: kế thừa phiếu lần trước.** Nhập số ngày (0–3650, mặc định **365**), bấm **Lưu**. Phiếu lần trước hoàn tất cách nay quá số ngày này thì không điền sẵn vào phiếu mới, trừ **dị ứng "Có"** luôn được điền sẵn. Đặt **0** là không kế thừa (vẫn giữ dị ứng "Có"). Áp dụng cho phiếu lập mới (mục 19.3).

![Cấu hình lượt tiếp nhận và kế thừa phiếu](huong-dan-su-dung/98-cau-hinh-luot-tiep-nhan-ke-thua.png)

*Hình 8.9. Công tắc gắn lượt tiếp nhận đang bật; kế thừa phiếu lần trước 30 ngày.*

**Đẩy PDF phiếu đã ký lên HIS** (quyết định 196). Công tắc **Cho đẩy PDF lên HIS**, mặc định tắt. Chỉ bật được khi phòng CNTT đã cấu hình máy chủ; dòng dưới công tắc cho biết đang nối HIS nào. Trước khi bật: chọn nơi lưu cho từng mẫu phiếu (mục 5.8) và cấp quyền *Đẩy PDF phiếu đã ký lên HIS* cho người gửi (mục 8.3). Tắt thì không ai gửi được nữa, các file đã lên HIS giữ nguyên.

Phần **Tự gửi phiếu ký xong** (quyết định 206) ở cùng thẻ, mặc định tắt, chỉ chỉnh được khi công tắc trên đang bật:

- **Tự gửi**: bật thì phiếu ngoại trú ký xong sẽ tự lên HIS. Chỉ tính phiếu ký từ lúc bật.
- **Tự gửi phiếu ký từ ngày**: hôm nay, hoặc một ngày trong 60 ngày tới.
- **Gửi sau khi ký (phút)**: mặc định 15, từ 1 đến 1440. Khoảng này để kịp mở lại hoặc thu hồi phiếu ký nhầm.
- **Người nhận báo lỗi**: 1 đến 10 người. Danh sách chỉ có người gửi được phiếu lên HIS và xem được phiếu mọi khoa. Người có ghi chú *chưa bật nhận thông báo* thì phải bật thông báo trên thiết bị và chọn loại **Trình ký văn bản, việc sau họp** (mục 1.9), nếu không sẽ không thấy tin báo.

Bấm **Lưu**. Tắt **Cho đẩy PDF lên HIS** thì tự gửi tắt theo; bật lại công tắc đó thì tự gửi vẫn tắt cho đến khi bạn bật lại. Máy chủ nối HIS giả lập có thêm ô **Diễn thử với HIS giả lập** để tập trước tình huống HIS lỗi.

**Truy cập từ ngoài bệnh viện.** Giới hạn nhân viên chỉ dùng phần mềm trong mạng của bệnh viện: xem mục 8.8.

**Cấu hình triển khai (chỉ đọc).** Thông tin do phòng CNTT đặt trên máy chủ. Không sửa được ở đây.

- **API thông tin người bệnh**: **Đã kết nối** thì có nút **Lấy thông tin**, chọn lượt tiếp nhận, lấy số liệu HIS cho báo cáo điều dưỡng; **Chưa cấu hình** thì các chức năng này ẩn hoặc nhập tay.
- **Tra cứu HIS tự động khi quét CCCD**: cách kết nối cũ, đang tạm hoãn. Ghi **Không dùng** là bình thường, kể cả khi API thông tin người bệnh đã kết nối.
- **Ký số VNPT SmartCA**, **Giới hạn mỗi lần xuất dữ liệu**, **Lưu trữ**.

<img src="huong-dan-su-dung/98-cau-hinh-trien-khai.png" alt="Cấu hình triển khai (chỉ đọc)" width="440">

*Hình 8.10. Cấu hình triển khai trên máy thử (chưa cấu hình API thông tin người bệnh).*

### 8.6. Chữ ký mẫu

Mỗi nhân viên tự ký hoặc tải ảnh chữ ký mẫu của mình ở **Tài khoản của tôi** (mục 1.5). Quản trị không ký thay, không tải ảnh chữ ký thay được. Khi xác nhận phiếu, tài khoản đã có chữ ký mẫu thì ký bằng chữ ký mẫu, không phải vẽ lại. Vẫn chọn **Ký tay lần này** được. Tài khoản chưa có chữ ký mẫu thì vẽ vào khung ký mỗi lần xác nhận. Hãy nhắc nhân viên xác nhận phiếu (tiếp đón, điều dưỡng, bác sĩ) ký chữ ký mẫu trước khi dùng.

<a id="bao-tri"></a>

### 8.7. Bảo trì hệ thống

Dùng khi cần điều chỉnh cấu hình, mẫu phiếu, dữ liệu mà không để người khác thao tác cùng lúc. Trong lúc bảo trì, người dùng khác **không đăng nhập, không thao tác được**, kể cả kiosk và người bệnh đang ký qua mã QR. Tài khoản quản trị vẫn làm việc như thường.

**Bật chế độ bảo trì.** Bấm **Quản trị** → **Bảo trì hệ thống**. Nhập **Lý do** (hiện cho người dùng, ví dụ "Nâng cấp phần mềm, cập nhật mẫu phiếu") và **Dự kiến xong lúc** (để trống nếu chưa rõ), bấm **Bật chế độ bảo trì**, đọc thông báo rồi bấm **Bật bảo trì**. Có hiệu lực ngay.

![Trang Bảo trì hệ thống](huong-dan-su-dung/bt-01-trang-bao-tri.png)

*Hình 8.11. Đang bảo trì: ghi lúc bật, người bật; sửa được lý do, giờ dự kiến xong.*

**Người dùng thấy gì.** Mọi máy đang mở phần mềm (máy tính, máy tính bảng, kiosk, điện thoại người bệnh) hiện màn hình **"Hệ thống đang bảo trì"** kèm lý do và giờ dự kiến xong, ngay khi họ thao tác (mở trang, bấm lưu…). Người chưa đăng nhập thấy màn hình này thay cho trang đăng nhập.

- Trang họ đang mở và **dữ liệu đang nhập vẫn giữ** dưới màn hình bảo trì. Màn hình tự kiểm tra lại mỗi 30 giây (hoặc bấm **Kiểm tra lại**). Bảo trì xong, màn hình tự đóng, làm tiếp được, không phải đăng nhập lại. Thao tác bấm lúc đang bảo trì chưa được lưu: bấm lưu lại.
- Kiosk và điện thoại người bệnh có lời mời chờ hoặc liên hệ nhân viên, không có nút của nhân viên.

![Màn hình Hệ thống đang bảo trì](huong-dan-su-dung/bt-02-man-hinh-bao-tri.png)

*Hình 8.12. Màn hình bảo trì trên máy của một điều dưỡng: trang đang mở (ô tìm người bệnh vừa gõ) vẫn giữ bên dưới.*

**Quản trị trong lúc bảo trì.** Tài khoản có quyền **Bảo trì hệ thống** (vai trò Quản trị hệ thống; thêm cho vai trò khác ở mục 8.3) vẫn đăng nhập, thao tác như thường, và thấy dải vàng **"Đang bật chế độ bảo trì"** ở đầu mọi trang. Máy đang hiện màn hình bảo trì mà quản trị cần đăng nhập: bấm **Đăng nhập bằng tài khoản quản trị** (máy đang giữ phiên của tài khoản khác thì bấm **Đăng xuất** trước). Tài khoản khác đăng nhập ở đây bị báo *Trong lúc bảo trì chỉ tài khoản có quyền bảo trì hệ thống đăng nhập được*.

![Dải báo đang bảo trì cho quản trị](huong-dan-su-dung/bt-03-dai-bao-quan-tri.png)

*Hình 8.13. Quản trị vẫn làm việc khi đang bảo trì, có dải vàng nhắc.*

**Tắt chế độ bảo trì.** Vào lại **Bảo trì hệ thống**, bấm **Tắt chế độ bảo trì**. Mọi người làm việc lại được ngay. Giờ dự kiến xong chỉ để thông báo: **hết giờ hệ thống không tự tắt**. Bảo trì lâu hơn dự kiến thì sửa giờ, bấm **Lưu lý do, giờ dự kiến** để người dùng thấy giờ mới.

Mọi lần bật, sửa, tắt đều ghi **Nhật ký hệ thống**. Không còn tài khoản quản trị nào đăng nhập được thì phòng CNTT tắt bảo trì theo hướng dẫn triển khai (mục 5.12). Khi phòng CNTT cài bản mới hoặc chạy script xóa dữ liệu chạy thử, người dùng cũng thấy màn hình bảo trì vài phút; xong thì trang tự tải lại.

**Phiên bản đã cài** (quyết định 67). Thẻ **Phiên bản đã cài** (dưới thẻ *Trong lúc bảo trì*) cho biết gói phần mềm đang chạy. Số gói trùng với số trong hướng dẫn cài ("Cài gói lần 97"): so số đang chạy với số của gói mới để biết đã cài gói mới chưa.

- **Máy chủ (API)**: số gói, mã (7 ký tự đầu của mã commit), ngày giờ đóng gói của bản đang chạy trên máy chủ.
- **Giao diện trên trình duyệt này**: bản giao diện mà máy đang mở trang chạy.
- Dòng xanh **Giao diện và máy chủ cùng gói …**: đã cài xong, máy này đã tải giao diện mới.
- Dòng vàng **Trình duyệt này đang chạy giao diện gói …, cũ hơn máy chủ**: nhấn **Ctrl+F5**. Tải lại rồi vẫn thấy dòng vàng thì báo phòng CNTT: thư mục giao diện trên máy chủ chưa được chép gói mới.
- Dòng vàng **Máy chủ (API) đang chạy gói …, cũ hơn giao diện** hoặc **Máy chủ (API) chưa có thông tin phiên bản**: báo phòng CNTT (thư mục API chưa được chép gói mới, hoặc API chưa khởi động lại).
- Không thấy thẻ này sau khi cài gói mới: máy đang chạy giao diện cũ, nhấn **Ctrl+F5**.

Phòng CNTT so gói vừa tải về với bản đang cài trên máy chủ bằng script `xem-phien-ban.ps1` có trong gói (hướng dẫn triển khai, mục 5.17).

![Phiên bản đã cài: cùng gói](huong-dan-su-dung/bt-04-phien-ban.png)

*Hình 8.14. Giao diện và máy chủ cùng gói 97.*

![Phiên bản đã cài: giao diện cũ hơn máy chủ](huong-dan-su-dung/bt-05-phien-ban-lech.png)

*Hình 8.15. Máy này chưa tải lại giao diện sau khi cài gói 97: nhấn Ctrl+F5.*

<a id="truy-cap-ngoai"></a>

### 8.8. Truy cập từ ngoài bệnh viện

Bệnh viện có thể giới hạn: **nhân viên chỉ dùng được phần mềm trên máy tính, điện thoại kết nối mạng của bệnh viện**, còn người được giao (lãnh đạo, quản lý theo dõi, giám sát) dùng được cả từ ngoài bệnh viện (quyết định 80). Mặc định chưa giới hạn: ai vào được địa chỉ phần mềm cũng dùng được.

Không bị giới hạn: người bệnh ký trên điện thoại riêng qua mã QR (mục 3.1), kể cả khi dùng 4G; trang đăng nhập; màn hình báo bảo trì.

**Bước 1. Chọn người được dùng từ ngoài.** Vai trò có sẵn **Truy cập từ ngoài bệnh viện** chỉ có một quyền: **Dùng phần mềm từ ngoài mạng bệnh viện**. Bấm **Quản trị → Người dùng**, sửa tài khoản, thêm vai trò này bên cạnh vai trò đang có, bấm **Lưu**. Muốn cả một nhóm (ví dụ mọi trưởng khoa) dùng được từ ngoài thì thêm quyền **Dùng phần mềm từ ngoài mạng bệnh viện** (nhóm **Hệ thống**) cho vai trò của nhóm ở **Vai trò và quyền** (mục 8.3).

- Vai trò **Quản trị hệ thống** không tự có quyền này. Tài khoản quản trị cần dùng từ ngoài cũng gán thêm vai trò **Truy cập từ ngoài bệnh viện**.
- Tài khoản còn phải đổi mật khẩu lần đầu chưa có quyền nào, nên lần đăng nhập đầu phải ở trong bệnh viện.
- Gán, bỏ vai trò có hiệu lực khi phiên đăng nhập được làm mới (tối đa 15 phút) hoặc đăng nhập lại.

![Gán thêm vai trò Truy cập từ ngoài bệnh viện](huong-dan-su-dung/ta-04-gan-vai-tro.png)

*Hình 8.16. Trưởng khoa (giả lập) được gán thêm vai trò **Truy cập từ ngoài bệnh viện**.*

**Bước 2. Nhập dải địa chỉ mạng của bệnh viện và bật giới hạn.** Làm trên một máy tính trong bệnh viện:

1. Bấm **Quản trị → Cấu hình hệ thống**, tìm thẻ **Truy cập từ ngoài bệnh viện**.
2. Xem dòng **Máy bạn đang dùng**: địa chỉ của máy đang mở trang, theo máy chủ thấy (ví dụ 192.168.4.20). Thấy **127.0.0.1** hoặc **::1** thì máy chủ chưa nhận đúng địa chỉ máy người dùng, chưa bật được: báo phòng CNTT (hướng dẫn triển khai, mục 5.26).
3. Ở ô **Dải địa chỉ mạng của bệnh viện**, nhập mỗi dòng một dải do phòng CNTT cung cấp: cả dải (`192.168.0.0/16` là mọi địa chỉ 192.168.x.x, `10.10.5.0/24` là mọi địa chỉ 10.10.5.x) hoặc một máy (`10.10.5.7`). Nhớ đủ mạng Wi-Fi nội bộ, mạng của kiosk và màn hình theo dõi tại khoa.
4. Bật công tắc **Chỉ cho dùng trong mạng bệnh viện**, bấm **Lưu cấu hình truy cập**, đọc thông báo rồi bấm **Bật giới hạn**. Có hiệu lực ngay.

Phần mềm không cho bật khi máy đang dùng không thuộc các dải vừa nhập (thêm dải chứa máy này, hoặc bật trên máy khác trong bệnh viện): tránh khóa nhầm cả bệnh viện vì gõ sai dải. Dòng sai (ví dụ thiếu số `192.168.1`) được báo ngay dưới ô nhập, kèm số dòng.

<img src="huong-dan-su-dung/ta-01-cau-hinh-truy-cap.png" alt="Thẻ Truy cập từ ngoài bệnh viện" width="440">

*Hình 8.17. Thẻ **Truy cập từ ngoài bệnh viện**: máy đang dùng 192.168.4.20 thuộc các dải đã nhập; công tắc vừa bật, chờ bấm **Lưu cấu hình truy cập**.*

**Người dùng thấy gì, cách xin dùng từ ngoài cho một máy, có thời hạn (quyết định 92):** mục 1.10.

Quản trị hệ thống duyệt ở **Quản trị → Cấu hình hệ thống**, thẻ **Yêu cầu dùng từ ngoài bệnh viện**. Số yêu cầu chờ duyệt hiện cạnh mục **Cấu hình hệ thống** trên menu.

- **Duyệt**: chọn thời hạn (8 giờ, 1 ngày, 3 ngày, 7 ngày, 30 ngày). Từ lúc đó tới hết hạn, **đúng tài khoản đó** dùng được phần mềm trên **đúng địa chỉ máy đã gửi**. Tài khoản khác ở cùng địa chỉ, hoặc tài khoản đó ở địa chỉ khác, vẫn bị chặn.
- **Không duyệt**: ghi chú lý do nếu cần. Người gửi vẫn bị chặn, gửi lại được.
- **Thu hồi** (bảng **Đang được dùng từ ngoài**): có hiệu lực ngay, kể cả khi người đó đang mở phần mềm.
- Quản trị không tự duyệt yêu cầu của chính mình.

![Thẻ Yêu cầu dùng từ ngoài bệnh viện](huong-dan-su-dung/ta-07-duyet-yeu-cau.png)

*Hình 8.18. Thẻ **Yêu cầu dùng từ ngoài bệnh viện**: một yêu cầu chờ duyệt, một tài khoản đang được dùng từ ngoài.*

Cần biết:

- Phần mềm trả lời người gửi như nhau dù tên đăng nhập, mật khẩu đúng hay sai. Yêu cầu chỉ tới quản trị khi **đúng cả hai** và tài khoản còn dùng. Gửi sai mật khẩu ở đây không làm khóa tài khoản.
- Mạng di động (4G) và Wi-Fi nhà riêng có thể đổi địa chỉ. Địa chỉ đổi thì bị chặn lại, người dùng gửi yêu cầu mới. Người cần dùng từ ngoài thường xuyên nên được gán vai trò **Truy cập từ ngoài bệnh viện** (bước 1).
- Nhiều người có thể chung một địa chỉ (cùng Wi-Fi quán, cùng nhà mạng). Vì vậy quyền gắn với cả tài khoản lẫn địa chỉ, và quản trị nên gọi điện xác nhận với người gửi trước khi duyệt.
- Địa chỉ được duyệt **không** thành mạng của bệnh viện: không điểm danh, không đăng ký điện thoại điểm danh được từ đó.
- Mỗi tài khoản có một yêu cầu chờ duyệt; gửi lại thì yêu cầu đó ghi địa chỉ và lý do mới. Gửi, duyệt, không duyệt, thu hồi đều ghi **Nhật ký hệ thống**.

**Sửa dải, tắt giới hạn.** Sửa các dòng rồi bấm **Lưu cấu hình truy cập** (đang bật thì máy đang dùng vẫn phải thuộc các dải mới). Tắt công tắc rồi bấm **Lưu cấu hình truy cập** để tắt: làm ở đâu cũng được, các dải vẫn giữ để lần sau bật lại. Mọi lần lưu và mọi lần đăng nhập bị từ chối vì ở ngoài (kèm địa chỉ máy) đều ghi **Nhật ký hệ thống**. Không còn tài khoản quản trị nào vào được để tắt thì phòng CNTT tắt bằng SQL (hướng dẫn triển khai, mục 5.26).

<a id="thong-bao-he-thong"></a>

### 8.9. Thông báo hệ thống

Hiện một hộp thông báo cho **mọi nhân viên đang dùng phần mềm**: tin cập nhật phần mềm, hoặc tin khác như lịch họp, lời chúc. Bấm **Quản trị → Thông báo hệ thống**.

**Thông báo cập nhật phần mềm.** Bấm **Tạo thông báo cập nhật**: phần mềm soạn sẵn các điểm mới chưa thông báo và số gói đang chạy. Xem lại, sửa nếu cần, rồi bấm **Lưu và đăng**.

**Thông báo khác.** Bấm **Soạn thông báo**:

1. Nhập **Tiêu đề**, chọn **Biểu tượng** và **Màu** của đầu thông báo.
2. Gõ **Nội dung**. Bôi đen chữ rồi bấm nút để làm đậm, nghiêng, gạch chân, đổi màu, đổi cỡ; có thêm tiêu đề nhỏ, gạch đầu dòng, canh giữa, bảng biểu tượng.
3. Bấm **Chèn hình** để chọn hình, hoặc dán hình đã chép. Bấm vào hình để đổi cỡ hoặc xóa.
4. Chọn **Thời gian hiện** (mặc định 7 ngày). Đặt giờ bắt đầu về sau thì tới giờ mới hiện.
5. Xem phần **Xem trước**, bấm **Lưu và đăng**. Chưa xong thì bấm **Lưu nháp**.

![Soạn thông báo, có phần xem trước](huong-dan-su-dung/tbht-01-soan.png)

*Hình 8.18. Soạn thông báo (nội dung giả lập): bên trái là khung soạn, bên phải là phần xem trước.*

**Nhân viên thấy gì.** Hộp thông báo hiện khi mở phần mềm; ai đang mở sẵn thì thấy trong khoảng 2 phút. Phần mềm chờ khi người dùng đang gõ, đang bấm chuột, đang chép thông tin phiếu, đang mở hộp thoại, đang cho người bệnh ký, hoặc đang có kết quả nguy cấp chờ xác nhận. Kiosk, màn hình treo và trang người bệnh ký không hiện thông báo.

- **Đã hiểu:** không hiện lại, trên máy nào cũng vậy.
- **Để sau:** lần mở phần mềm sau hiện lại.

![Hộp thông báo nhân viên thấy](huong-dan-su-dung/tbht-02-hop-thong-bao.png)

*Hình 8.19. Hộp thông báo (nội dung giả lập).*

**Sau khi đăng.** Danh sách ghi trạng thái và số người đã đọc. **Dừng** thì không ai thấy nữa. **Xem, sửa** để sửa nội dung; chọn **Hiện lại cho cả những người đã bấm Đã hiểu** khi nội dung mới quan trọng. Thông báo đã đăng thì không xóa được, chỉ xóa được bản nháp.

> Không ghi tên, mã hay hình của người bệnh trong thông báo: mọi nhân viên đều đọc được.

### 8.10. Tài khoản HIS

Xem tài khoản nào đang có trên HIS và mỗi tài khoản được làm gì (quyết định 149). Bấm **Quản trị → Tài khoản HIS**. Trang này **chỉ xem**: muốn khóa tài khoản hay đổi quyền thì làm trên HIS.

1. Tài khoản xếp trong thư mục theo **khoa/phòng**, số trong ngoặc là số tài khoản. Bấm một khoa/phòng để mở, bấm lần nữa để đóng. Tài khoản HIS chưa ghi khoa nằm ở thư mục cuối.
2. Tìm theo tên tài khoản, họ tên, mã nhân viên hoặc khoa/phòng: thư mục có kết quả tự mở. Chọn **Đang dùng** hay **Đã khóa** nếu HIS có trạng thái.
3. Bấm tên tài khoản. Phần mềm hỏi HIS, có thể mất nửa phút, rồi hiện từng nhóm quyền ở một thẻ (ví dụ màn hình, báo cáo, danh mục, khoa phòng, kho). Số trong ngoặc là số dòng. Quyền xếp trong thư mục theo **phân hệ**; bấm một màn hình để xem các nút bên trong (Lưu, Thêm…). Bảng không có phân hệ thì hiện dạng danh sách.
4. Gõ vào ô **Tìm trong tất cả các bảng quyền** để xem tài khoản có quyền đó không; số trên mỗi thẻ đổi theo.

- Mỗi lần xem quyền được ghi vào **Nhật ký hệ thống**: ai xem, xem tài khoản nào, lúc nào.
- Cột mật khẩu của HIS không bao giờ được đọc ra.
- **Ai xem được:** vai trò có quyền *Kiểm soát tài khoản HIS*; Quản trị hệ thống có sẵn, người khác thì cấp ở mục 8.3.
- Báo *"chưa cấu hình phần tài khoản HIS"* thì phòng CNTT làm theo hướng dẫn triển khai mục 5.70.

---

<a id="bao-cao-dieu-duong"></a>

## 9. Báo cáo điều dưỡng hằng ngày

Mỗi khoa lập một **Báo cáo công tác điều dưỡng** mỗi ngày theo mẫu giấy đang dùng, rồi gửi Phòng Điều dưỡng. Phòng Điều dưỡng xem **bảng tổng hợp** của các khoa theo mẫu giấy "Tổng kết báo cáo Phòng Điều dưỡng hằng ngày", in PDF và xuất Excel.

| Ai | Làm gì | Menu |
|---|---|---|
| Điều dưỡng của khoa | Lập, lưu nháp, gửi báo cáo của khoa mình (mục 9.1). Khi HIS lỗi: nhập số liệu HIS của khoa (mục 9.5). Khi vắng: ủy quyền cho người khác làm thay; được ủy quyền thì làm báo cáo của khoa khác trong thời gian được ủy quyền (mục 9.7) | **Báo cáo điều dưỡng** → **Báo cáo của khoa**, **Ủy quyền báo cáo** |
| Khoa được giao nhập số liệu HIS (ví dụ Khoa Khám bệnh, Khoa Chẩn đoán hình ảnh) | Khi HIS lỗi: nhập các chỉ số mục B, D được giao (mục 9.5) | **Báo cáo điều dưỡng** → **Báo cáo của khoa** |
| Phòng Điều dưỡng | Xem bảng tổng hợp; xem, in và trả lại báo cáo cho khoa; cài khoa báo cáo, số giường, khoa nhập số liệu HIS; lấy số liệu HIS (mục 9.2–9.5); xem biểu đồ nhiều ngày (mục 9.6); xem và hủy ủy quyền của các khoa (mục 9.7). Mọi việc trên bảng tổng hợp và biểu đồ làm ở một trang **Dashboard**. Không nhập số liệu thay khoa | **Báo cáo điều dưỡng** → **Dashboard**, **Ủy quyền báo cáo** |

### 9.1. Lập và gửi báo cáo của khoa (điều dưỡng)

1. Bấm **Báo cáo điều dưỡng** trên menu, chọn **Báo cáo của khoa**.

   <img src="huong-dan-su-dung/dd-00-menu.png" alt="Nhóm Báo cáo điều dưỡng trên menu của tài khoản điều dưỡng" width="420">

   *Hình 9.1. Nhóm **Báo cáo điều dưỡng** chỉ hiện với tài khoản được lập hoặc xem báo cáo điều dưỡng.*

2. Báo cáo lập cho khoa của tài khoản (ghi dưới tên phần mềm, góc trên bên trái). Tài khoản làm ở nhiều khoa có thêm ô chọn khoa cạnh ô ngày: mặc định khoa chính, chọn khoa khác để lập báo cáo của khoa đó. Ngày báo cáo mặc định là hôm nay. Muốn lập bù cho ngày trước, chọn ngày ở góc trên bên phải. Lập bù được trong vòng một năm; không chọn được ngày sau hôm nay.
3. Nhập số liệu theo mẫu giấy. Ô nào không có số thì để trống. Mục **I. Nhân sự** và ô **Số NB theo chỉ tiêu** được điền sẵn theo báo cáo khoa đã gửi gần nhất: kiểm tra lại cho đúng ngày hôm nay. Ở mục **VI. Số lượng NB**:
   - **Số NB ngày hôm trước** được điền sẵn bằng **Số NB hiện tại** của báo cáo khoa đã gửi gần nhất, thường là báo cáo hôm trước. Hôm trước khoa chưa gửi báo cáo (ngày nghỉ, quên gửi) thì phần mềm lấy báo cáo đã gửi trước đó; khung điền sẵn chuyển màu vàng, ghi ngày của báo cáo đó để khoa kiểm tra lại (quyết định 69). Số chưa đúng thì sửa trực tiếp ở ô này.
   - **Số NB hiện tại** không nhập: phần mềm tự tính = Số NB ngày hôm trước + Số ca nhập khoa từ PK + Số ca nhập khoa do CK + **Nhận mới** − Số ca xuất viện − Số ca chuyển khoa (các số ca đều của ngày hôm trước, riêng Nhận mới của ngày báo cáo). Người bệnh đã ghi ở **Nhận mới** hôm trước đã nằm trong Số NB ngày hôm trước: hôm sau không ghi lại ở hai dòng **nhập khoa**, để không cộng hai lần (có dòng nhắc dưới hai ô này). Số tự đổi khi nhập các ô này. Số âm có viền đỏ: có ô nhập nhầm. Gửi báo cáo thì phải có Số NB ngày hôm trước.
   - Số ca nhập viện ngày hôm trước nhập riêng hai dòng: **Số ca nhập khoa từ PK ngày hôm trước** (từ phòng khám) và **Số ca nhập khoa do CK ngày hôm trước** (khoa khác chuyển đến).
   - **Số NB người nước ngoài**: trong số NB hiện tại, số người bệnh là người nước ngoài. **Số ca chuyển khoa ngày hôm trước**: số người bệnh khoa chuyển sang khoa khác.
   - **Số NB bao phòng** (ngay sau Số NB người nước ngoài): trong số NB hiện tại, số người bệnh bao phòng. Khoa nhập mỗi ngày, không điền sẵn theo hôm trước.

   ![Báo cáo mới của khoa, có số điền sẵn](huong-dan-su-dung/dd-01-bao-cao-khoa.png)

   ![Mục VI: số NB ngày hôm trước điền sẵn, số NB hiện tại tự tính, dòng Số NB bao phòng](huong-dan-su-dung/dd-01b-so-luong-nb.png)

   *Hình 9.2. Báo cáo chưa lập (nhãn **Chưa lập**). Khung xanh cho biết các số đã được điền sẵn, gồm số NB ngày hôm trước. Ở mục VI, **Số NB hiện tại** tự tính theo công thức ghi dưới tên dòng, không nhập được; dòng **Số NB bao phòng** nằm ngay sau Số NB người nước ngoài.*

4. Ở **Phần tick**, mỗi dòng chọn **Có sự cố/ Không ổn** hoặc **Không có sự cố/ Ổn**. Phải chọn đủ mọi dòng mới gửi được.
5. Ở **Phần báo cáo (nhập thêm)**, ghi các vấn đề bất thường trong ngày (nếu có). Xuống dòng được. Tối đa 20.000 ký tự, kể cả dấu cách và xuống dòng; bộ đếm dưới ô cho biết đã gõ bao nhiêu ký tự.

   ![Phần tick và phần báo cáo nhập thêm](huong-dan-su-dung/dd-02-phan-tick.png)

   *Hình 9.3. Mỗi dòng của phần tick chọn một trong hai ô. Nút **Lưu nháp** và **Gửi báo cáo** ở cuối trang.*

6. Chưa xong thì bấm **Lưu nháp**. Báo cáo nháp chưa được tính vào bảng tổng hợp.
7. Xong thì bấm **Gửi báo cáo**, rồi bấm **Gửi** để xác nhận. Bấm **Xem lại** nếu muốn sửa tiếp.

   ![Hộp xác nhận gửi báo cáo](huong-dan-su-dung/dd-03-xac-nhan-gui.png)

   *Hình 9.4. Xác nhận gửi. Sau khi gửi, khoa không sửa được nữa.*

8. Gửi xong, báo cáo bị khóa và có nhãn **Đã gửi** kèm giờ gửi, người gửi. Bấm **In PDF** để xem, in hoặc tải báo cáo.

   ![Báo cáo đã gửi](huong-dan-su-dung/dd-04-da-gui.png)

   *Hình 9.5. Báo cáo đã gửi: các ô không sửa được, có nút **In PDF**.*

   <img src="huong-dan-su-dung/dd-11-pdf-bao-cao-khoa.png" alt="PDF báo cáo của khoa, trang 1" width="560">

   *Hình 9.6. PDF báo cáo của khoa (trang 1) theo bố cục mẫu giấy. Chân trang ghi giờ gửi và người gửi.*

Lưu ý:

- **Khoa Khám bệnh và Khoa Điều trị ban ngày có mẫu riêng** (quyết định 131): xem **Mẫu riêng của Khoa Khám bệnh và Khoa Điều trị ban ngày** ở cuối mục này. Bộ phận Thủ thuật cũng có mẫu riêng (quyết định 168). Các khoa khác dùng mẫu như các bước trên.
- Mục **III** có ba dòng chiết tách riêng: **NB chiết tách BC**, **NB chiết tách TBG**, **NB chiết tách TB Lympho**; sau **Sinh thiết tủy** có **Sinh thiết hạch** và **Sinh thiết da** (quyết định 167). Báo cáo lưu trước đó có số ở dòng gộp *NB chiết tách (BC, HT,...)* vẫn hiện và in dòng đó; báo cáo nháp hoặc bị trả lại thì chuyển số sang ba dòng mới rồi xóa trắng dòng gộp.
- Khoa, bộ phận dùng mẫu chung mà không có người bệnh nằm lại: ô **Số NB ngày hôm trước** nhập **0** để gửi được báo cáo.
- Cần sửa báo cáo đã gửi: đề nghị Phòng Điều dưỡng **trả lại khoa** (mục 9.3). Khi được trả lại, trang báo cáo hiện khung ghi ai trả lại và lý do. Sửa rồi bấm **Gửi báo cáo** lại.
- Dưới báo cáo có thẻ **Số liệu HIS khoa nhập khi HIS lỗi**. Chỉ nhập khi HIS lỗi (mục 9.5).
- Trang báo **Khoa chưa có trong danh sách khoa báo cáo điều dưỡng**: liên hệ Phòng Điều dưỡng để được thêm vào danh sách (mục 9.4). Trong lúc chờ, bạn chỉ xem được, không lưu được.
- Tài khoản ghi sai khoa: nhờ quản trị sửa khoa/phòng của tài khoản (mục 8.1).
- Phần nhập thêm có thể ghi tên người bệnh. Phần này được mã hóa khi lưu, và nhật ký hệ thống không ghi nội dung của nó. Mỗi lần lưu, gửi, trả lại khoa đều được ghi nhật ký.

**Mẫu riêng của Khoa Khám bệnh và Khoa Điều trị ban ngày** (quyết định 131)

Hai khoa này nhập báo cáo theo mẫu giấy riêng của khoa. Cách mở trang, **Lưu nháp**, **Gửi báo cáo**, **In PDF**, trả lại khoa giống các bước trên; chỉ khác các dòng phải nhập. Khoa dùng mẫu nào là do Phòng Điều dưỡng chọn (mục 9.4): chưa chọn thì khoa vẫn thấy mẫu chung. Các khoa khác không đổi gì.

*Mẫu Điều trị ban ngày* giống mẫu chung, khác ở dòng **NB còn sau 16h00** và dòng truyền hóa chất:

1. Dưới dòng **NB còn sau 16h00** có bốn dòng con: **TT**, **TM**, **HTL**, **Rút máu**. Nhập số từng dòng con; ô **NB còn sau 16h00** tự cộng bốn dòng đó. Ví dụ nhập 3, 2, 1, 0 thì ô tổng ghi 6.
2. Số tổng thực tế khác tổng bốn dòng con (ví dụ một người bệnh làm hai việc): gõ thẳng số đúng vào ô **NB còn sau 16h00**. Phần mềm giữ số bạn gõ, kể cả khi sửa dòng con sau đó. Muốn ô tự cộng lại thì xóa trắng ô đó rồi bấm ra ngoài ô.
3. Dòng truyền hóa chất ghi là **NB tiêm truyền hóa chất**, vẫn một ô số.

*Mẫu Khám bệnh* theo mẫu giấy của Khoa Khám bệnh:

1. Có các mục **I**, **II**, **III**, **V** (giữ số V như mẫu giấy). Mục II không chia ca 1, ca 2. Không có mục IV, VI.
2. Mục III có thêm **TSNB đến khám** và **NB còn sau 15h30**.
3. Cuối mục III có hai bảng theo khoa: **Số lượng BN chờ nhập viện** và **Số lượng người bệnh chưa có giường**. Mỗi khoa một dòng, mỗi dòng một ô số: nhập số người bệnh của Khoa Khám bệnh đang chờ vào khoa đó. Khoa không có người bệnh nào thì để trống.
4. Hai bảng dùng chung một danh sách khoa, do Phòng Điều dưỡng chọn ở cột **Bảng của KB** (mục 9.4). Bảng ghi *Phòng Điều dưỡng chưa chọn khoa cho bảng này (Khoa báo cáo và số giường).* là chưa có khoa nào được chọn: báo Phòng Điều dưỡng. Thiếu hoặc thừa khoa cũng báo Phòng Điều dưỡng sửa danh sách.
5. Số ở bảng **chưa có giường** lên cột **\*Chưa có giường** của bảng tổng hợp, đúng dòng của từng khoa, khi Khoa Khám bệnh **gửi** báo cáo (quyết định 191). Các khoa khác không nhập số này nữa. Số ở bảng **chờ nhập viện** chỉ in trên báo cáo của Khoa Khám bệnh; cột **NB PK chờ nhập viện** của bảng tổng hợp vẫn lấy như cũ (mục 9.5).

*Mẫu Thủ thuật* (quyết định 168) chỉ có các dòng bộ phận Thủ thuật nhập:

1. Mục **I**; mục **II** không có trực ca 1, ca 2; mục **III** có thở oxy, theo dõi monitor, ba dòng chiết tách và các dòng thủ thuật.
2. Không có mục IV, V, VI, nên không phải nhập **Số NB ngày hôm trước**. Ca khám ngoại viện hoặc phản ứng có hại của thuốc (nếu có) ghi ở **Phần báo cáo (nhập thêm)**.
3. Phần tick có 6 dòng, không có **ĐD thực hiện thuốc** và **Tình hình loa**.
4. Trên bảng tổng hợp, các cột về người bệnh nội trú của bộ phận này để trống; số thủ thuật vẫn cộng vào mục C.

Trang báo *"Mẫu báo cáo của khoa vừa được đổi. Vui lòng tải lại trang rồi nhập lại."*: Phòng Điều dưỡng vừa đổi mẫu của khoa trong lúc bạn đang mở trang. Tải lại trang (**F5**) rồi nhập theo mẫu mới. Báo cáo đã lưu từ trước (kể cả bản nháp) giữ mẫu lúc lập.

### 9.2. Bảng tổng hợp hằng ngày (Phòng Điều dưỡng)

Bảng tổng hợp nằm trong trang **Dashboard** điều dưỡng (không còn mục menu **Tổng hợp hằng ngày** riêng; đường dẫn cũ đã lưu trên trình duyệt tự mở Dashboard).

1. Bấm **Báo cáo điều dưỡng** trên menu, chọn **Dashboard**. Chọn ngày ở ô **Ngày báo cáo**, góc trên bên phải (mặc định hôm nay). Một ô ngày dùng cho cả trang: ô chỉ số, bảng tổng hợp, PDF, Excel và biểu đồ đều theo ngày này.
2. Phần trên cùng là **tám ô chỉ số** của ngày đó (mục 9.6), trong đó ô **Khoa đã gửi báo cáo** ghi số khoa đã gửi trên số khoa phải báo cáo, kèm tên viết tắt các khoa chưa gửi để nhắc. Dưới các ô chỉ số có hai thẻ: **Bảng tổng hợp** (mở sẵn) và **Biểu đồ** (mục 9.6).
3. Ở thẻ **Bảng tổng hợp**, ô đầu tiên ghi:
   - Số liệu HIS lấy lúc nào, bởi ai.
   - Khi HIS lỗi: dòng **Khoa nhập tay khi HIS lỗi** cho biết khoa nào đã nhập số liệu HIS, khoa nào chưa nhập (mục 9.5).
   - Các nút **In PDF**, **Xuất Excel** (bước 9), và với tài khoản Phòng Điều dưỡng: **Lấy số liệu HIS** (mục 9.5), **Khoa báo cáo và số giường** (mục 9.4).
4. **Mục A** có một dòng cho mỗi khoa phải báo cáo, ghi bằng **tên viết tắt** của khoa (khoa chưa đặt tên viết tắt thì ghi mã khoa), theo **thứ tự Phòng Điều dưỡng xếp**. Phòng Điều dưỡng đặt thứ tự và tên viết tắt ở mục 9.4. Rê chuột vào tên viết tắt để xem tên khoa. Mỗi dòng kèm trạng thái **Đã gửi**, **Nháp** hoặc **Chưa lập**. Chỉ báo cáo **đã gửi** được tính. Khoa chưa gửi thì để trống các ô do khoa báo cáo, chỉ có số giường, cột **NB PK chờ nhập viện** và cột **\*Chưa có giường** (Khoa Khám bệnh nhập). Dòng **Tổng** cộng các khoa.
   - Cột **Nhập mới** là tổng hai ô **Số ca nhập khoa từ PK ngày hôm trước** và **Số ca nhập khoa do CK ngày hôm trước** của báo cáo khoa (quyết định 194). Khoa vẫn nhập riêng hai ô. Cột này khác cột **Dự kiến Nhận mới**, lấy từ ô **Nhận mới**.
   - Cột **Người nước ngoài** và cột **Chuyển khoa** lấy từ hai dòng cùng tên ở mục VI của báo cáo khoa. Báo cáo gửi trước khi có hai dòng này thì hai cột để trống.
   - Cột **Bao phòng** (ngay sau cột Người nước ngoài) lấy từ dòng **Số NB bao phòng** ở mục VI của báo cáo khoa. Báo cáo gửi trước khi có dòng này thì cột để trống (không ghi 0); cần đủ số thì trả lại khoa (mục 9.3) để khoa nhập thêm rồi gửi lại.
   - Cột **Số NB ngày hôm trước** đứng trước **Số NB hiện tại**. Số NB hiện tại = Số NB ngày hôm trước + Nhập mới (nhập khoa từ PK, do CK) + Nhận mới − Xuất viện − Chuyển khoa; khoa không nhập, phần mềm tính khi khoa lưu báo cáo (mục 9.1). Báo cáo gửi trước khi có cách tính này để trống cột Số NB ngày hôm trước và giữ Số NB hiện tại khoa đã nhập.
   - Cột cuối **Người báo cáo** là người gửi báo cáo của khoa.
5. **Mục C** cộng số liệu thủ thuật các khoa đã gửi, có **Sinh thiết hạch**, **Sinh thiết da** (quyết định 167; ngày cũ chưa có hai dòng này thì để trống). **Mục B**, **mục D** và cột **NB PK chờ nhập viện** là số liệu HIS (mục 9.5).
6. Dưới mỗi mục B, C, D, E, F có dòng **Người báo cáo**, ghi họ tên kèm tên viết tắt của khoa:
   - Mục B, D: người của khoa đã nhập tay số liệu HIS, hoặc người đã bấm **Lấy số liệu HIS** (ghi *lấy từ HIS*).
   - Mục C, E, F: người gửi báo cáo của các khoa có số thủ thuật (mục C), báo **Không ổn** (mục E), có phần nhập thêm (mục F). Không khoa nào có thì ghi *Các khoa đã gửi báo cáo (cột Người báo cáo, mục A)*.
   - Mục chưa có số liệu thì ghi *chưa có*.

   ![Bảng tổng hợp](huong-dan-su-dung/dd-05-tong-hop.png)

   *Hình 9.7. Thẻ **Bảng tổng hợp** của Dashboard ngày HIS lỗi (kéo xuống dưới tám ô chỉ số). Ô đầu thẻ ghi khoa nào đã nhập, khoa nào chưa nhập số liệu HIS, và có các nút **In PDF**, **Xuất Excel**, **Lấy số liệu HIS**, **Khoa báo cáo và số giường** (hai nút sau chỉ có với tài khoản Phòng Điều dưỡng). Mục A ghi tên viết tắt của khoa theo thứ tự Phòng Điều dưỡng xếp (khoa HSTC chưa đặt tên viết tắt nên ghi mã khoa), có cột **Số NB ngày hôm trước**, **Người nước ngoài**, **Bao phòng**, **Chuyển khoa** và **Người báo cáo**.*

7. **Mục E** ghi **Ổn** khi mọi khoa đã gửi đều báo ổn. Có khoa báo sự cố thì ghi **Không ổn** kèm tên viết tắt của khoa, chữ màu đỏ. Dòng **ĐD thực hiện thuốc** của phần tick không có trong mục E (mẫu giấy tổng hợp không có dòng này); xem dòng này trong báo cáo của từng khoa.
8. **Mục F** là phần báo cáo nhập thêm của các khoa (cột **Khoa** ghi tên viết tắt), giữ nguyên xuống dòng như khoa đã ghi. Trong PDF và file Excel, phần nhập thêm dài được chia thành nhiều dòng (mỗi dòng khoảng 1.000 ký tự, chia ở chỗ xuống dòng hoặc giữa hai từ), các dòng sau ghi tên viết tắt kèm **(tiếp)** và tự sang trang, nên in đủ cả phần nhập thêm dài nhất.

   ![Mục E và mục F của bảng tổng hợp](huong-dan-su-dung/dd-06-tong-hop-e-f.png)

   *Hình 9.8. Mục E: một khoa báo sự cố về cung cấp thuốc. Mục F: phần nhập thêm của hai khoa. Dưới mỗi mục là người báo cáo.*

9. Bấm **In PDF** (ô đầu thẻ **Bảng tổng hợp**) để xem và in bảng tổng hợp theo mẫu giấy. Bấm **Xuất Excel** để tải file Excel. Cuối PDF và file Excel có chỗ **Phòng Điều dưỡng** ký, ghi rõ họ tên.

   <img src="huong-dan-su-dung/dd-12-pdf-tong-hop.png" alt="PDF bảng tổng hợp, trang 1" width="560">

   <img src="huong-dan-su-dung/dd-12b-pdf-tong-hop-ky.png" alt="PDF bảng tổng hợp, đầu trang 2: mục F, người báo cáo và chỗ Phòng Điều dưỡng ký" width="560">

   *Hình 9.9. PDF bảng tổng hợp: trang 1 và đầu trang 2. Dưới mỗi mục B–F là người báo cáo; cuối bảng có chỗ Phòng Điều dưỡng ký. Chân trang ghi giờ in, số khoa đã gửi và nguồn số liệu HIS: lấy từ HIS lúc nào, hoặc do khoa nhập tay.*

### 9.3. Xem và trả lại báo cáo cho khoa (Phòng Điều dưỡng)

1. Trong mục A của bảng tổng hợp (Dashboard, thẻ **Bảng tổng hợp**), bấm **tên viết tắt** của khoa. Báo cáo của khoa ngày ở ô **Ngày báo cáo** mở ở bên phải, chỉ xem. Bấm **In PDF** để in báo cáo của khoa.

   ![Báo cáo của một khoa mở từ bảng tổng hợp](huong-dan-su-dung/dd-07-xem-bao-cao-khoa.png)

   *Hình 9.10. Báo cáo của một khoa. Nút **Trả lại khoa** chỉ có khi khoa đã gửi.*

2. Khoa cần sửa: bấm **Trả lại khoa**, ghi lý do, bấm **Trả lại khoa** trong hộp. Báo cáo trở về nháp; khoa thấy ai trả lại và lý do, sửa rồi gửi lại.

   ![Hộp trả lại báo cáo cho khoa](huong-dan-su-dung/dd-08-tra-lai-khoa.png)

   *Hình 9.11. Bắt buộc ghi lý do. Lý do được ghi vào nhật ký và hiện cho khoa.*

### 9.4. Cài khoa báo cáo, thứ tự, tên viết tắt, số giường, mẫu báo cáo và khoa nhập số liệu HIS (Phòng Điều dưỡng, làm khi bắt đầu dùng)

1. Trên trang **Dashboard**, thẻ **Bảng tổng hợp**, bấm **Khoa báo cáo và số giường** (ô đầu thẻ).
2. Tick các khoa phải gửi báo cáo, nhập **số giường thực kê** (không tính băng ca).
3. Xếp **thứ tự** các khoa ở mục A của bảng tổng hợp. Các khoa được tick đứng đầu danh sách; cột **Thứ tự** ghi số thứ tự của khoa trên bảng tổng hợp.
   - Gõ số thứ tự mới rồi bấm **Enter** (hoặc bấm ra ngoài ô): khoa chuyển tới vị trí đó, các khoa khác dịch xuống. Gõ số lớn hơn số khoa thì khoa xuống cuối.
   - Bấm mũi tên **↑**, **↓** để đổi chỗ với khoa liền trên, liền dưới.
   - Khoa mới tick xếp cuối. Bỏ tick thì khoa ra khỏi thứ tự.
4. Đặt **tên viết tắt** của khoa ở cột **Tên viết tắt**, ví dụ *Nội TH*, tối đa 20 ký tự. Tên viết tắt in ở cột khoa phòng của mục A, ở mục E, mục F và dòng người báo cáo. Để trống thì in mã khoa (chữ mờ trong ô).
   - Hai khoa không được trùng tên viết tắt, kể cả trùng mã của khoa khác; chữ hoa, chữ thường coi như nhau. Ô bị trùng có viền đỏ và dòng **Trùng với** tên khoa kia. Bấm **Lưu** khi còn trùng thì phần mềm báo lỗi, không lưu gì.
   - Tên viết tắt không đổi khi quản trị lấy lại danh mục khoa/phòng từ HIS (mục 8.2). Phần mềm vẫn dùng mã khoa HIS để ghép số liệu.

   ![Hộp khoa báo cáo và số giường](huong-dan-su-dung/dd-09-khoa-bao-cao.png)

   *Hình 9.12. Các khoa được tick đứng đầu, theo thứ tự in ở mục A. Khoa HSTC để trống tên viết tắt nên bảng tổng hợp in mã khoa. Khoa chưa được tick thì chưa lập được báo cáo và không có dòng trên bảng tổng hợp.*

5. Kéo xuống phần **Khoa nhập số liệu HIS khi HIS lỗi**. Với mỗi chỉ số mục B, D, chọn khoa có nhiệm vụ nhập. Ví dụ: **TSNB đến khám** giao Khoa Khám bệnh; **TS X-quang**, **TS CT Scan** giao Khoa Chẩn đoán hình ảnh. Để trống là chưa giao.
6. Chọn **mẫu báo cáo** cho khoa có mẫu riêng (quyết định 131), ở cột **Mẫu báo cáo** của bảng khoa. Cột chỉ có ở khoa đã tick.
   - **Lâm sàng**: mẫu chung, mặc định cho mọi khoa. Không cần chọn gì cho các khoa dùng mẫu chung.
   - **Khám bệnh**: chọn cho Khoa Khám bệnh. **Điều trị ban ngày**: chọn cho Khoa Điều trị ban ngày. **Thủ thuật**: chọn cho bộ phận Thủ thuật (phải là một khoa/phòng trong danh mục). Mẫu khác mẫu chung ở đâu: xem cuối mục 9.1.
   - Đổi mẫu chỉ áp dụng cho báo cáo lập sau đó. Báo cáo đã lưu (kể cả bản nháp) giữ mẫu cũ, nên đổi **trước giờ khoa lập báo cáo** trong ngày. Khoa đang mở trang nhập lúc bạn đổi sẽ được nhắc tải lại trang.
7. Chọn khoa cho **hai bảng của mẫu Khám bệnh**, ở cột **Bảng của KB**. Mẫu Khám bệnh có hai bảng **Số lượng BN chờ nhập viện** và **Số lượng người bệnh chưa có giường**, mỗi khoa một dòng để Khoa Khám bệnh nhập số người bệnh đang chờ vào khoa đó. Cột này quyết định **khoa nào có dòng** trong hai bảng, và khoa nào có số ở cột **\*Chưa có giường** của bảng tổng hợp, nên chọn đủ các khoa nhận người bệnh.
   - Tick các khoa nhận người bệnh từ Khoa Khám bệnh (thường là các khoa nội trú). Hai bảng dùng chung danh sách này.
   - Dòng in **tên viết tắt** của khoa (để trống thì in mã khoa), theo thứ tự ở bước 3.
   - Chưa tick khoa nào thì hai bảng trên báo cáo của Khoa Khám bệnh không có dòng để nhập.
   - Khoa được tick không phải làm gì thêm; báo cáo của chính khoa đó không đổi. Số ở bảng **chưa có giường** lên bảng tổng hợp ở dòng của khoa đó; số ở bảng **chờ nhập viện** chỉ in trên báo cáo của Khoa Khám bệnh.
   - Khoa đang dùng mẫu Khám bệnh không tick được (không tự có dòng trong bảng của mình). Chưa có khoa nào dùng mẫu Khám bệnh thì cột này chưa có tác dụng.
8. Bấm **Lưu**.

   ![Phần giao khoa nhập số liệu HIS](huong-dan-su-dung/dd-09b-giao-khoa-nhap-his.png)

   *Hình 9.13. Giao khoa nhập từng chỉ số mục B, D khi HIS lỗi. Không cần giao **NB PK chờ nhập viện**: mỗi khoa phải báo cáo tự nhập số của khoa mình.*

7. Khi khoa đổi số giường, có khoa mới phải báo cáo, cần đổi thứ tự, tên viết tắt, hoặc đổi khoa nhập số liệu HIS, vào lại đây sửa.
8. Sau khi quản trị **lấy danh mục khoa/phòng từ HIS** (mục 8.2), khoa cũ không còn trên HIS chuyển sang ngừng sử dụng. Trong hộp này, khoa đó có nhãn **Ngừng sử dụng**, nằm cuối danh sách và không chọn được; đầu hộp có khung vàng ghi tên các khoa này. Bấm **Lưu** thì khoa ngừng sử dụng được bỏ khỏi danh sách khoa báo cáo. Chỉ số mục B, D đang giao cho khoa ngừng sử dụng để trống, có dòng nhắc; chọn khoa thay thế (thường là khoa cùng tên trên HIS) rồi lưu.

Người nhập số liệu HIS cho một khoa cần tài khoản thuộc đúng khoa đó, có vai trò **Điều dưỡng** (quyền **Lập và gửi báo cáo điều dưỡng của khoa**). Khoa được giao nhập không cần được tick báo cáo. Quản trị tạo hoặc sửa tài khoản ở mục 8.1.

### 9.5. Số liệu HIS (mục B, mục D, cột "NB PK chờ nhập viện")

**Khi HIS chạy bình thường.** Phòng CNTT cài câu truy vấn số liệu. Phòng Điều dưỡng bấm **Lấy số liệu HIS** (Dashboard, thẻ **Bảng tổng hợp**). Số liệu được lưu theo ngày. Số **NB PK chờ nhập viện** là số tại lúc bấm. Nếu có mã khoa trên HIS không khớp khoa nào, phần mềm báo để phòng CNTT kiểm tra.

**Khi HIS lỗi hoặc chưa cài câu truy vấn.** Nhiệm vụ khoa nào thì khoa đó nhập. Phòng Điều dưỡng không nhập thay, chỉ tổng hợp.

- Khoa phải báo cáo nhập **NB PK chờ nhập viện** của khoa mình.
- Khoa được giao (mục 9.4) nhập các chỉ số mục B, D được giao.

Cách nhập (người của khoa):

1. Bấm **Báo cáo điều dưỡng** → **Báo cáo của khoa**. Nhập cho ngày trước thì chọn ngày ở góc trên bên phải.
2. Kéo xuống thẻ **Số liệu HIS khoa nhập khi HIS lỗi**, dưới báo cáo. Khoa không phải gửi báo cáo (như Khoa Khám bệnh) thì trang chỉ có thẻ này.
3. Nhập số, bấm **Lưu số liệu HIS**. Dòng cuối thẻ ghi giờ nhập và người nhập. Nhập sai thì sửa rồi lưu lại, kể cả sau khi khoa đã gửi báo cáo.

   ![Khoa Nội nhập NB PK chờ nhập viện](huong-dan-su-dung/dd-10-khoa-nhap-his.png)

   *Hình 9.14. Khoa phải báo cáo nhập **NB PK chờ nhập viện** ở thẻ dưới báo cáo. Thẻ này không bị khóa khi khoa gửi báo cáo.*

   ![Khoa Khám bệnh nhập TSNB đến khám](huong-dan-su-dung/dd-13-khoa-kham-nhap-his.png)

   *Hình 9.15. Khoa Khám bệnh không phải gửi báo cáo, chỉ nhập **TSNB đến khám** được giao.*

Ngày đã có số liệu HIS (lấy được một phần) thì thẻ ghi rõ, và dưới mỗi ô có **Số lấy từ HIS**: chỉ cần nhập ô HIS không có số.

Bảng tổng hợp dùng số như sau:

- Số lấy từ HIS được dùng trước. Ô HIS không có số mới dùng số khoa nhập. Khi HIS chạy lại, bấm **Lấy số liệu HIS**: ô nào HIS có số thì dùng số HIS.
- Số do khoa nhập có dòng chữ nhỏ ghi tên viết tắt (hoặc mã) của khoa đã nhập, ví dụ *KKB nhập tay*. Dòng **Người báo cáo** dưới mục ghi người đã nhập.
- Chưa có khoa nào nhập thì ô để trống. Xem dòng **Khoa nhập tay khi HIS lỗi** ở ô đầu thẻ **Bảng tổng hợp** (Hình 9.7) để biết khoa nào chưa nhập và nhắc khoa đó.

![Mục B, C, D với số khoa nhập tay](huong-dan-su-dung/dd-05b-tong-hop-b-d.png)

*Hình 9.16. Mục B và mục D ghi tên viết tắt (hoặc mã) của khoa đã nhập từng số; dòng người báo cáo ghi người đã nhập. Hai dòng siêu âm tim và điện tâm đồ để trống vì khoa được giao chưa nhập.*

### 9.6. Dashboard điều dưỡng: ô chỉ số và biểu đồ (Phòng Điều dưỡng)

Trang **Dashboard** là trang làm việc hằng ngày của Phòng Điều dưỡng: bảng tổng hợp của một ngày (thẻ **Bảng tổng hợp**, mục 9.2) và số liệu nhiều ngày bằng các ô chỉ số và biểu đồ (thẻ **Biểu đồ**). Số liệu lấy từ báo cáo các khoa **đã gửi**, như bảng tổng hợp: khoa chưa gửi không được tính. Trang không sửa số liệu; số của khoa nào sai thì trả lại báo cáo cho khoa đó (mục 9.3, hoặc bước 6 dưới đây).

1. Bấm **Báo cáo điều dưỡng** → **Dashboard**. Chọn ngày ở ô **Ngày báo cáo** (mặc định hôm nay).
2. Phần trên cùng là **tám ô chỉ số của ngày đã chọn**, luôn hiện ở cả hai thẻ:
   - **Khoa đã gửi báo cáo**, kèm tên viết tắt các khoa chưa gửi để nhắc.
   - **Số NB hiện tại**, tăng hay giảm bao nhiêu so với ngày hôm trước (tính trên các báo cáo có Số NB ngày hôm trước).
   - **Công suất giường**: Số NB hiện tại chia số giường của các khoa đã gửi. Vượt 100% có biểu tượng cảnh báo và chữ **Vượt số giường**.
   - **NB chăm sóc cấp 1**, kèm số NB thở máy, theo dõi monitor, thở oxy.
   - **Nhập khoa**, **Xuất viện**, **Chuyển khoa**: số ca của ngày hôm trước.
   - **Khoa báo "Không ổn"**, kèm số ca ADR và số báo cáo có nội dung bất thường (phần nhập thêm).
3. Bấm thẻ **Biểu đồ**. Chọn khoảng thời gian **7 ngày**, **30 ngày** hoặc **90 ngày** ở góc phải của thẻ; kỳ là các ngày đến hết ngày ở ô **Ngày báo cáo** (dòng *Từ … đến …* ghi rõ). Đổi ngày hoặc khoảng thời gian thì số cũ mờ đi trong lúc tải số mới. Đổi khoảng thời gian không tải lại bảng tổng hợp.

   ![Dashboard điều dưỡng: ô chỉ số và thẻ Biểu đồ](huong-dan-su-dung/dd-14-dashboard.png)

   *Hình 9.17. Dashboard, thẻ **Biểu đồ**, 30 ngày. Tám ô chỉ số ở trên hai thẻ. Rê chuột vào biểu đồ để xem số của từng ngày: khung gợi ý ghi cả số khoa đã gửi và công suất giường của ngày đó.*

4. Bốn **biểu đồ theo ngày**: Số NB hiện tại; nhập khoa, xuất viện, chuyển khoa; NB chăm sóc cấp 1, thở máy, monitor; số khoa đã gửi báo cáo (đường đứt nét là số khoa phải báo cáo). Rê chuột, hoặc bấm vào biểu đồ rồi dùng phím mũi tên trái, phải, để xem số từng ngày. Bấm **Xem bảng** để đọc số dạng bảng (ngày mới nhất ở trên).
5. Phần dưới của thẻ **Biểu đồ**:
   - **Công suất giường theo khoa** của ngày cuối, khoa cao nhất ở trên.
   - **"Không ổn" theo nội dung**: số lượt khoa báo "Không ổn" trong cả kỳ theo từng dòng của phần tick (mỗi khoa, mỗi ngày, mỗi dòng tính một lượt), kèm khoa báo trong ngày cuối. Có tính cả dòng **ĐD thực hiện thuốc** (bảng tổng hợp giấy không có dòng này).
   - **Theo khoa**: số liệu từng khoa ngày cuối, và số ngày khoa đã gửi báo cáo trong kỳ.

   ![Dashboard điều dưỡng: công suất giường theo khoa, "Không ổn" theo nội dung và bảng theo khoa](huong-dan-su-dung/dd-14b-dashboard-khoa.png)

   *Hình 9.18. Phần dưới thẻ **Biểu đồ**. Khoa vượt số giường có biểu tượng cảnh báo; khoa chưa gửi ghi **Chưa gửi**. Tên viết tắt của khoa ở bảng **Theo khoa** (chữ xanh) bấm được.*

6. Ở bảng **Theo khoa**, bấm **tên viết tắt** của khoa. Báo cáo của khoa **ngày cuối** (ngày ở ô **Ngày báo cáo**) mở ở bên phải, chỉ xem, giống khi bấm ở mục A của bảng tổng hợp (Hình 9.10).
   - Bấm **In PDF** để xem và in báo cáo của khoa.
   - Khoa cần sửa: bấm **Trả lại khoa**, ghi lý do, bấm **Trả lại khoa** trong hộp (Hình 9.11). Nút này chỉ có khi khoa đã gửi, và chỉ với tài khoản được trả lại báo cáo (vai trò Phòng Điều dưỡng). Dashboard tính lại ngay, cả ô chỉ số, biểu đồ và bảng tổng hợp: khoa đó thành **Chưa gửi** cho tới khi khoa sửa và gửi lại.
   - Khoa chưa lập báo cáo ngày đó thì ghi **Khoa chưa lập báo cáo ngày này.**; khoa đang làm dở thì thấy báo cáo nháp.
   - Muốn xem báo cáo của ngày khác: đổi ngày ở ô **Ngày báo cáo** rồi bấm lại tên khoa.

Lưu ý khi đọc:

- Ngày ít khoa gửi báo cáo thì tổng Số NB hiện tại thấp hơn thực tế. Xem biểu đồ **Khoa đã gửi báo cáo** cùng ngày đó.
- Công suất giường dùng số giường đang cài trong hộp **Khoa báo cáo và số giường** (mục 9.4), kể cả khi xem ngày cũ.

### 9.7. Ủy quyền báo cáo khi vắng

Khi vắng (nghỉ phép, đi học, đi công tác…), người lập báo cáo của khoa **ủy quyền** cho người khác làm thay trong một khoảng ngày. Người được ủy quyền chỉ làm được **trong đúng thời gian đó** và **đúng nội dung được ủy quyền**. Bảng tổng hợp ghi rõ báo cáo nào do người được ủy quyền làm, được ai ủy quyền.

**Người ủy quyền (người lập báo cáo của khoa):**

1. Bấm **Báo cáo điều dưỡng** → **Ủy quyền báo cáo**, rồi bấm **Ủy quyền mới**.
2. Điền hộp **Ủy quyền báo cáo điều dưỡng**:
   - **Khoa**: khoa của mình (tài khoản thuộc nhiều khoa chọn khoa cần ủy quyền).
   - **Người được ủy quyền**: gõ tên để tìm. Danh sách chỉ có tài khoản đang dùng, thuộc một khoa, được quyền lập báo cáo điều dưỡng (điều dưỡng cùng khoa hoặc khoa khác).
   - **Thời gian ủy quyền**: từ ngày, đến ngày, tính cả hai ngày; bắt đầu từ hôm nay trở đi, tối đa 366 ngày.
   - **Nội dung ủy quyền**: **Báo cáo của khoa** (lập, lưu nháp, gửi báo cáo hằng ngày), **Số liệu HIS khi HIS lỗi** (nhập số liệu HIS của khoa, mục 9.5), hoặc cả hai.
   - **Lý do** (không bắt buộc), ví dụ "Nghỉ phép".
3. Bấm **Ủy quyền**.

   ![Hộp Ủy quyền mới: khoa, người được ủy quyền, thời gian, nội dung, lý do](huong-dan-su-dung/dd-15-uy-quyen-moi.png)

   *Hình 9.19. Điều dưỡng Khoa Nhi ủy quyền cho điều dưỡng Khoa Ngoại tổng hợp làm báo cáo và nhập số liệu HIS của Khoa Nhi trong hai ngày.*

4. Ủy quyền hiện ở bảng **Tôi đã ủy quyền**, có trạng thái **Sắp tới** (chưa tới ngày bắt đầu), **Đang hiệu lực**, **Đã hết hạn** hoặc **Đã hủy**. Đi làm lại sớm hoặc ủy quyền nhầm thì bấm **Hủy ủy quyền**: người được ủy quyền không làm được nữa; báo cáo đã gửi theo ủy quyền vẫn giữ nguyên và vẫn ghi là được ủy quyền.

**Người được ủy quyền:**

1. Bấm **Báo cáo điều dưỡng** → **Ủy quyền báo cáo**. Bảng **Tôi được ủy quyền** liệt kê các ủy quyền giao cho mình; ủy quyền đang hiệu lực có nút **Mở báo cáo của khoa**.

   ![Trang Ủy quyền của người được ủy quyền: ủy quyền đang hiệu lực có nút Mở báo cáo của khoa](huong-dan-su-dung/dd-15b-duoc-uy-quyen.png)

   *Hình 9.20. Điều dưỡng Khoa Nội được Khoa Nhi ủy quyền (đang hiệu lực); một ủy quyền khác đã bị hủy.*

2. Bấm **Mở báo cáo của khoa**, hoặc vào **Báo cáo của khoa** rồi chọn khoa có chữ **(được ủy quyền)** ở ô khoa đầu trang. Dòng xanh trên cùng ghi đang làm thay ai, thời gian và nội dung được ủy quyền. Ô ngày chỉ chọn được các ngày trong thời gian ủy quyền.

   ![Báo cáo của khoa khi làm thay theo ủy quyền](huong-dan-su-dung/dd-15c-bao-cao-thay.png)

   *Hình 9.21. Điều dưỡng Khoa Nội làm báo cáo của Khoa Nhi theo ủy quyền.*

3. Lập, lưu nháp và gửi báo cáo như mục 9.1; khi HIS lỗi, nhập số liệu HIS của khoa như mục 9.5. Người chỉ được ủy quyền số liệu HIS thì chỉ thấy thẻ số liệu HIS, không xem được báo cáo của khoa.
4. Hết thời gian ủy quyền hoặc ủy quyền bị hủy thì khoa đó không còn trong ô khoa, và phần mềm không cho xem, sửa báo cáo của khoa đó nữa, kể cả báo cáo của các ngày trong thời gian ủy quyền. Báo cáo đã gửi cần sửa thì Phòng Điều dưỡng **Trả lại khoa** (mục 9.3) để người của khoa sửa.

**Phòng Điều dưỡng:**

- Bảng tổng hợp (Dashboard, thẻ **Bảng tổng hợp**, mục 9.2) có ô **Ủy quyền báo cáo trong ngày**: khoa nào, ai làm thay, được ai ủy quyền, thời gian và nội dung. Báo cáo gửi theo ủy quyền ghi "Họ tên (được … ủy quyền)" ở cột **Người báo cáo**; dòng **Người báo cáo** dưới các mục B–F cũng ghi như vậy. PDF và Excel ghi giống màn hình.

   ![Bảng tổng hợp: ô Ủy quyền báo cáo trong ngày và cột Người báo cáo ghi được ủy quyền](huong-dan-su-dung/dd-15d-tong-hop-uy-quyen.png)

   *Hình 9.22. Báo cáo Khoa Nhi do Điều dưỡng Demo gửi theo ủy quyền của Điều dưỡng Nhi Demo.*

- Trang **Ủy quyền báo cáo** của Phòng Điều dưỡng có bảng **Mọi ủy quyền** của các khoa. Tài khoản có quyền quản lý báo cáo điều dưỡng (vai trò Phòng Điều dưỡng) hủy được ủy quyền chưa hết hạn.

   ![Mọi ủy quyền của các khoa](huong-dan-su-dung/dd-15e-moi-uy-quyen.png)

   *Hình 9.23. Phòng Điều dưỡng xem mọi ủy quyền: đang hiệu lực, sắp tới, đã hủy.*

---

<a id="kiem-thu"></a>

## 10. Kiểm thử tính năng mới

Mỗi bản cài mới được kiểm thử trên **môi trường kiểm thử UAT** (đầu trang có dải vàng **UAT**) trước khi đưa vào chạy thật (quyết định 50). Người quản lý kiểm thử **phân công từng tính năng mới cho từng người, mỗi người một khoảng thời gian**; người được phân công kiểm thử rồi **bắt buộc gửi báo cáo**. Báo cáo là căn cứ để sửa, nâng cấp phần mềm và quyết định đưa bản mới lên chạy thật (quyết định 49).

| Ai | Làm gì | Ở đâu |
|---|---|---|
| Người quản lý kiểm thử: vai trò **Quản trị hệ thống**, hoặc vai trò được thêm quyền *Phân công kiểm thử, xem và xử lý báo cáo kiểm thử* (mục 8.3) | Phân công, theo dõi, xem báo cáo, ghi hướng xử lý, xuất Excel | **Quản trị** → **Phân công kiểm thử** |
| Người được phân công (tài khoản bất kỳ) | Xem việc, kiểm thử, gửi báo cáo | Dòng nhắc trên trang **Tổng quan**, hoặc menu tài khoản (bấm tên của bạn ở cuối menu bên trái) → **Việc kiểm thử của tôi** |

### 10.1. Phân công kiểm thử (người quản lý)

1. Bấm **Quản trị** → **Phân công kiểm thử** → **Phân công mới**.
2. Điền:
   - **Đợt kiểm thử**: tên bản cài hoặc gói, ví dụ "Gói 72 – 25/11/2026". Gõ vài chữ để chọn lại đợt đã có.
   - **Tính năng cần kiểm thử**.
   - **Nội dung, cách kiểm thử**: các bước làm, dữ liệu dùng thử (giả lập), kết quả mong đợi.
   - **Người kiểm thử và thời gian của từng người**: chọn người (gõ tên để tìm), chọn **từ ngày** và **hạn báo cáo**. Bấm **Thêm người kiểm thử** để thêm người; mỗi người một thời gian riêng.
3. Bấm **Phân công**. Mỗi người có một việc riêng.

   ![Hộp Phân công kiểm thử: đợt, tính năng, cách kiểm thử, người kiểm thử và thời gian của từng người](huong-dan-su-dung/kt-01-phan-cong.png)

   *Hình 10.1. Phân công kiểm thử tính năng **Kiosk: quét CCCD bằng camera** cho hai người, mỗi người một thời gian.*

4. Trang **Phân công kiểm thử** có:
   - **Tổng hợp theo tính năng**: số người, số **Đạt**, **Đạt một phần**, **Không đạt**, **Chưa báo cáo** (kèm số quá hạn).
   - **Phân công**: từng người, thời gian, trạng thái (**Chưa tới ngày**, **Đang kiểm thử**, **Quá hạn**, **Đã báo cáo**, **Trễ hạn** khi gửi sau hạn, **Đã hủy**) và kết quả.

   Chọn đợt ở ô đầu trang để chỉ xem một đợt.

   ![Trang Phân công kiểm thử: tổng hợp theo tính năng và bảng phân công](huong-dan-su-dung/kt-02-tong-hop.png)

   *Hình 10.2. Tổng hợp một đợt kiểm thử: tính năng nào đã đạt, tính năng nào còn lỗi, ai chưa báo cáo.*

5. **Sửa** hoặc **Hủy** phân công được khi người kiểm thử chưa gửi báo cáo.

### 10.2. Kiểm thử và gửi báo cáo (người được phân công)

1. Trang **Tổng quan** nhắc *"Bạn có … việc kiểm thử chưa báo cáo (… quá hạn)"*. Bấm **Xem và báo cáo**, hoặc menu tài khoản → **Việc kiểm thử của tôi**.

   ![Trang Tổng quan nhắc việc kiểm thử chưa báo cáo](huong-dan-su-dung/kt-03-nhac-viec.png)

   *Hình 10.3. Dòng nhắc trên trang **Tổng quan**: bấm **Xem và báo cáo** để mở việc kiểm thử của mình.*

2. Mỗi việc ghi tính năng, đợt kiểm thử, thời gian và cách kiểm thử. Làm theo cách kiểm thử trên môi trường UAT.
3. Bấm **Gửi báo cáo**:
   - **Kết quả**: **Đạt**, **Đạt một phần** hoặc **Không đạt**.
   - **Lỗi, vấn đề phát hiện**: bắt buộc khi chưa đạt. Ghi cách làm để gặp lỗi, màn hình, thông báo hiện ra. Không ghi thông tin người bệnh thật.
   - **Đề xuất nâng cấp** (không bắt buộc).

   ![Hộp Báo cáo kiểm thử: kết quả, lỗi phát hiện, đề xuất nâng cấp](huong-dan-su-dung/kt-04-bao-cao.png)

   *Hình 10.4. Báo cáo kiểm thử "Không đạt" phải ghi lỗi phát hiện.*

4. Chỉ gửi được báo cáo từ ngày bắt đầu kiểm thử. Gửi sau hạn vẫn được nhưng ghi **Trễ hạn**. Sửa được báo cáo (nút **Sửa báo cáo**) cho tới khi người quản lý ghi hướng xử lý; sau đó việc đó hiện hướng xử lý.

### 10.3. Xem báo cáo, ghi hướng xử lý, xuất Excel (người quản lý)

1. Ở dòng đã báo cáo, bấm **Xem báo cáo**: kết quả, lỗi phát hiện, đề xuất.
2. Ghi **Hướng xử lý** (ví dụ "Sửa trong gói 73", "Giữ nguyên: đúng quy trình") rồi bấm **Lưu hướng xử lý**. Người kiểm thử thấy hướng xử lý và không sửa báo cáo được nữa.
3. Bấm **Xuất Excel** ở đầu trang: mọi phân công và báo cáo của đợt đang chọn (người, thời gian, trạng thái, kết quả, lỗi, đề xuất, giờ gửi, trễ hạn, hướng xử lý), gửi nhóm phát triển để sửa và nâng cấp.
4. Khi mọi tính năng của đợt đã **Đạt** (hoặc lỗi còn lại đã có hướng xử lý được chấp nhận), phòng CNTT cài **đúng gói đó** lên môi trường chạy thật ([hướng dẫn triển khai, mục 5.10](trien-khai.md)).

---

<a id="noi-kiem"></a>

## 11. Sổ nội kiểm đường huyết tại giường

Phần mềm thay **"Sổ theo dõi kết quả nội kiểm đường huyết tại giường"** giấy (mẫu CT-ĐHTG/BM01, lần ban hành 03) (quyết định 57). Mỗi máy đo của một khoa có **một sổ mỗi tháng**, mỗi ngày một dòng như sổ giấy. Khoa ghi kết quả; **Khoa Huyết học – Sinh hóa (Khoa HSH)** xem xét từng ngày và xác nhận sổ cuối tháng.

| Ai | Làm gì | Ở đâu |
|---|---|---|
| Người phụ trách nội kiểm của khoa (vai trò có quyền *Khai báo máy đo, lô que thử, lô dung dịch chứng của khoa mình*, mục 8.3) | Khai báo máy đo, lô que thử, lô dung dịch chứng **của khoa mình**; không thấy danh mục của khoa khác | **Nội kiểm đường huyết** → **Máy đo và lô vật tư** |
| Khoa HSH: vai trò **Khoa HSH (nội kiểm)** | Khai báo, sửa danh mục của mọi khoa; xem xét từng ngày; trả lại ngày hoặc sổ; xác nhận sổ tháng; in PDF; giám sát mọi khoa | **Nội kiểm đường huyết** → **Máy đo và lô vật tư**, **Sổ nội kiểm**, **Dashboard** |
| Điều dưỡng khoa (vai trò có quyền *Ghi kết quả nội kiểm đường huyết của khoa, gửi sổ tháng*, mục 8.3) | Mở sổ tháng, ghi kết quả từng ngày, ghi nguyên nhân và kết quả chạy lại, ghi điều chỉnh, gửi sổ tháng, in PDF; xem dashboard của khoa mình | **Nội kiểm đường huyết** → **Sổ nội kiểm**, **Dashboard** |
| Lãnh đạo, Phòng Điều dưỡng, QLCL (vai trò có quyền *Xem dashboard nội kiểm đường huyết mọi khoa (chỉ xem)*, mục 8.3) | Xem dashboard của mọi khoa. Không ghi, không xem xét, không mở được sổ | **Nội kiểm đường huyết** → **Dashboard** |

**Dữ liệu không bị sửa, có xác nhận giữa hai khoa:**

- Phần mềm **tự đánh giá** Đạt/Không đạt theo ngưỡng chấp nhận của lô dung dịch chứng (tính cả hai đầu ngưỡng).
- Kết quả đã ghi **không sửa được**. Ghi sai thì **ghi điều chỉnh** (bắt buộc lý do): kết quả cũ vẫn giữ, hiện và in **gạch ngang** kèm lý do, người điều chỉnh.
- Khoa HSH đã xem xét ngày nào thì khoa **không ghi, không điều chỉnh** ngày đó nữa. Cần sửa thì Khoa HSH **trả lại ngày** (bắt buộc lý do), khoa điều chỉnh, Khoa HSH xem xét lại. Lần xem xét cũ vẫn giữ (gạch ngang).
- Khoa **gửi sổ tháng** thì không ghi thêm được. Khoa HSH **xác nhận sổ tháng** thì sổ khóa hẳn.
- Người ghi kết quả của một ngày **không tự xem xét** ngày đó; người gửi sổ **không tự xác nhận** sổ.
- Mọi lần ghi, điều chỉnh, xem xét, trả lại, gửi, xác nhận được ghi **Nhật ký hệ thống** (mục 7.1). Không có nút xóa.

### 11.1. Khai báo máy đo và lô vật tư (làm trước)

Mỗi khoa có danh mục riêng (quyết định 138): người phụ trách của khoa chỉ thấy và sửa máy đo, que thử, dung dịch chứng của khoa mình; khi ghi kết quả cũng chỉ chọn được lô của khoa. Khoa HSH và quản trị thấy mọi khoa. Hai khoa dùng cùng một số lô thì mỗi khoa khai báo một lần.

1. Bấm **Nội kiểm đường huyết** → **Máy đo và lô vật tư**.
2. Tab **Máy đo** → **Thêm máy đo**: chọn **khoa dùng máy** (tài khoản của một khoa thì đã chọn sẵn), nhập **loại máy** (hãng, đời máy) và **số seri** (không trùng máy khác). Máy hỏng, thu hồi: bấm **Sửa**, tắt **Đang dùng**. Chuyển máy sang khoa khác (Khoa HSH làm): **Sửa**, chọn khoa mới; sổ tháng này của khoa cũ giữ nguyên, khoa mới mở sổ mới.
3. Tab **Lô que thử, dung dịch chứng** có hai nút, hộp nào cũng có ô **Khoa dùng lô**:
   - **Thêm lô que thử**: tên vật tư, số lô, hạn dùng. Que thử không có ngưỡng.
   - **Thêm lô dung dịch chứng**: tên vật tư, số lô, hạn dùng, **mức** (Level 1, 2 hoặc 3) và **ngưỡng chấp nhận**: ô **Từ** (ngưỡng dưới), ô **Đến** (ngưỡng trên) và **đơn vị** mg/dL hoặc mmol/L, lấy theo tờ hướng dẫn của lô cho đúng mức đó (có hãng in ngưỡng trên nhãn lọ que thử). Nhập số lớn hơn 0, nhiều nhất một chữ số thập phân; ngưỡng trên phải lớn hơn ngưỡng dưới. Kết quả nằm trong khoảng, **tính cả hai đầu**, là Đạt. Cùng số lô nhưng khác mức thì khai báo hai lần (mỗi mức một dòng).

   ![Danh mục lô que thử, dung dịch chứng](huong-dan-su-dung/nk-01-danh-muc.png)

   *Hình 11.1. Danh mục lô của khoa, xem bằng tài khoản người phụ trách của khoa: que thử, dung dịch chứng Level 1 và Level 2 kèm ngưỡng chấp nhận (dữ liệu giả lập). Hai nút **Thêm lô que thử**, **Thêm lô dung dịch chứng** ở đầu tab.*

   ![Hộp Thêm lô dung dịch chứng: mức, hạn dùng, ngưỡng chấp nhận, đơn vị](huong-dan-su-dung/nk-02-them-lo.png)

   *Hình 11.2. Bấm **Thêm lô dung dịch chứng**: hộp có sẵn khoa của tài khoản, ô **Mức (Level)** và **Ngưỡng chấp nhận** (từ – đến, đơn vị). Ví dụ lô Level 3, ngưỡng 280–380 mg/dL (dữ liệu giả lập).*

4. Lô ghi **Chưa gán khoa** (chỉ Khoa HSH và quản trị thấy): lô khai báo trước khi chia danh mục theo khoa mà chưa khoa nào dùng. Bấm **Sửa**, chọn khoa dùng lô, hoặc tắt **Đang dùng**.
5. Lô hết dùng: **Sửa**, tắt **Đang dùng**; khoa không chọn được lô đó nữa. Sửa lô (ví dụ ngưỡng) chỉ áp dụng cho kết quả ghi **sau** khi sửa; kết quả đã ghi giữ ngưỡng lúc ghi. Lô **hết hạn** trước ngày thực hiện thì khoa không ghi được kết quả với lô đó.

### 11.2. Mở sổ tháng (khoa)

1. Bấm **Nội kiểm đường huyết** → **Sổ nội kiểm**. Chọn **tháng** ở đầu trang (mặc định tháng này). Danh sách có máy của khoa mình, trạng thái sổ, số ngày đã ghi, không đạt, Khoa HSH đã xem xét, còn chờ xem xét.
2. Máy chưa có sổ tháng này: bấm **Mở sổ**. Sổ đã có: bấm **Xem sổ**. Mở được sổ của 12 tháng gần đây (ghi bù từ sổ giấy).

   ![Danh sách sổ nội kiểm tháng của khoa](huong-dan-su-dung/nk-03-danh-sach-so.png)

   *Hình 11.3. Danh sách sổ tháng 11 của khoa Nội: 21 ngày đã ghi, 1 ngày không đạt, Khoa HSH đã xem xét 15 ngày.*

### 11.3. Ghi kết quả hằng ngày (khoa)

1. Ở dòng ngày thực hiện, bấm **Ghi kết quả**.
2. **Lô que thử, ngày mở hộp, lô dung dịch chứng hai mức, ngày mở lọ** được điền sẵn theo lần ghi trước của máy. Mở hộp que, lọ dung dịch chứng mới thì chọn lô mới và ngày mở mới. Hai mức như hai cột kết quả của sổ giấy:
   - Ô **Mức thấp (cột đầu)**: lô mức thấp, thường là **Level 1**.
   - Ô **Mức cao**: chỉ có các lô mức cao hơn ô mức thấp (thường là **Level 2**). Đổi ô mức thấp sang mức bằng hoặc cao hơn thì ô mức cao tự bỏ chọn để chọn lại.
   - Mỗi lựa chọn ghi **Level**, số lô, tên, ngưỡng chấp nhận và hạn dùng. Danh mục chưa có đủ hai mức dung dịch chứng đang dùng thì hộp báo ngay: người phụ trách của khoa (hoặc Khoa HSH) khai báo mức còn thiếu (mục 11.1).
3. Nhập **kết quả** hai mức. Đánh giá **Đạt/ Pass** hoặc **Không đạt/ Fail** hiện ngay bên cạnh.
4. Bấm **Lưu kết quả**. Nhân viên thực hiện là người đăng nhập. Ghi sau ngày thực hiện (ghi bù) thì dòng đó có nhãn **Ghi muộn** (PDF có dấu `*`).

   ![Hộp Ghi kết quả nội kiểm: lô điền sẵn, đánh giá hiện ngay](huong-dan-su-dung/nk-04-ghi-ket-qua.png)

   *Hình 11.4. Ô **Mức thấp (cột đầu)** là Level 1, ô **Mức cao** là Level 2. Mức cao ngoài ngưỡng 100–140 mg/dL: phần mềm đánh giá **Không đạt**.*

5. Kết quả **không đạt**: bấm **Ghi nguyên nhân, chạy lại**, ghi **nguyên nhân không đạt** (bắt buộc), nhập **kết quả chạy lại** hai mức (đánh giá lại hiện ngay). Không chạy lại được thì bỏ chọn **Đã chạy lại QC** và ghi nguyên nhân. Mỗi kết quả ghi nguyên nhân và chạy lại một lần.

   ![Hộp ghi nguyên nhân không đạt và kết quả chạy lại](huong-dan-su-dung/nk-05-chay-lai.png)

   *Hình 11.5. Ghi nguyên nhân, kết quả chạy lại đạt.*

### 11.4. Ghi sai: ghi điều chỉnh (khoa)

1. Ở dòng kết quả ghi sai, bấm **Ghi điều chỉnh** (chỉ có khi Khoa HSH **chưa xem xét** ngày đó và sổ chưa gửi).
2. Ghi **lý do điều chỉnh** (bắt buộc). Kết quả cũ được điền sẵn: sửa chỗ sai (kết quả, lô, ngày mở, cả ngày thực hiện nếu ghi nhầm ngày) rồi bấm **Lưu điều chỉnh**. Ghi nhầm máy (không phải của máy này): đánh dấu **Chỉ hủy kết quả này**.

   ![Hộp Ghi điều chỉnh: lý do bắt buộc, kết quả cũ được giữ lại](huong-dan-su-dung/nk-06-dieu-chinh.png)

   *Hình 11.6. Ghi điều chỉnh kết quả mức 1 do đọc nhầm số trên máy.*

3. Kết quả cũ vẫn hiện trên sổ: chữ xám **gạch ngang**, kèm *Đã hủy: lý do (người điều chỉnh)*; kết quả mới ngay dưới.

   ![Sổ tháng của khoa: kết quả đã hủy gạch ngang, kết quả không đạt có nguyên nhân và chạy lại](huong-dan-su-dung/nk-07-so-thang.png)

   *Hình 11.7. Ngày 20 và 25: kết quả ghi sai gạch ngang, kèm lý do; ngày 26 không đạt, đã ghi nguyên nhân và chạy lại đạt.*

4. Ngày Khoa HSH đã xem xét thì không còn nút **Ghi điều chỉnh**: báo Khoa HSH **trả lại ngày** (mục 11.5).

### 11.5. Xem xét từng ngày (Khoa HSH)

1. Bấm **Nội kiểm đường huyết** → **Sổ nội kiểm**, chọn tháng (chọn khoa ở ô **Khoa** nếu cần), bấm **Xem sổ** ở dòng có số ngày **Chờ xem xét**.
2. Xem xét một ngày: bấm **Xem xét** ở dòng ngày đó. Xem xét nhiều ngày: đánh dấu các ngày (hoặc bấm **Chọn mọi ngày chờ xem xét**: chọn các ngày đã qua và các ngày đã có kết quả, không chọn hôm nay khi khoa chưa ghi), bấm **Xem xét … ngày đã chọn**.
3. Mỗi ngày chọn kết quả xem xét, như cột cuối của sổ giấy (điền sẵn theo gợi ý của phần mềm, chỉ có các lựa chọn khớp với kết quả khoa đã ghi):
   - **Đã kiểm - ĐẠT**: kết quả đạt, hoặc không đạt nhưng chạy lại đạt.
   - **Đã kiểm - Không có QC ngày này**: ngày khoa không ghi kết quả.
   - **Đã kiểm - KHÔNG ĐẠT, KHÔNG CHẠY LẠI QC**: không đạt, không chạy lại (hoặc chạy lại vẫn không đạt).
   - **Đã kiểm - KHÔNG ĐẠT, đã chạy lại QC sau nhắc nhở**: không đạt, khoa đã chạy lại sau khi Khoa HSH nhắc.

   Ghi chú (không bắt buộc) rồi bấm **Lưu xem xét**.

   ![Hộp xem xét nhiều ngày: kết quả khoa ghi và kết quả xem xét điền sẵn theo gợi ý](huong-dan-su-dung/nk-08-xem-xet.png)

   *Hình 11.8. Xem xét 11 ngày một lần (hôm nay khoa chưa ghi nên không được chọn sẵn); ngày 18 không đạt, không chạy lại.*

4. Người ghi kết quả (hoặc ghi chạy lại) của một ngày không tự xem xét ngày đó, kể cả khi có cả hai quyền.
5. **Trả lại ngày**: ở ngày đã xem xét, bấm **Trả lại ngày**, ghi lý do. Khoa ghi điều chỉnh ngày đó, rồi Khoa HSH xem xét lại. Sổ đã gửi thì sổ cũng được trả lại khoa.

### 11.6. Gửi sổ tháng, xác nhận sổ tháng

1. **Khoa**: từ **ngày cuối tháng**, bấm **Gửi sổ tháng** ở đầu trang sổ. Gửi rồi khoa không ghi thêm, không điều chỉnh được.
2. **Khoa HSH**: xem xét đủ **mọi ngày** trong tháng, rồi bấm **Xác nhận sổ tháng**. Sổ **khóa hẳn**, không ai thay đổi được nữa. Người gửi sổ không tự xác nhận được.
3. Sổ cần sửa: Khoa HSH bấm **Trả lại sổ** (ghi lý do). Khoa thấy lý do ở đầu trang sổ, ghi thêm hoặc điều chỉnh (với ngày đã xem xét thì Khoa HSH trả lại ngày đó), rồi gửi lại.

   ![Sổ tháng 10 đã được Khoa HSH xác nhận](huong-dan-su-dung/nk-09-xac-nhan.png)

   *Hình 11.9. Sổ đã xác nhận: ghi người xác nhận, thời điểm; không còn nút thao tác.*

### 11.7. In sổ theo mẫu giấy

Bấm **In PDF** ở đầu trang sổ (khoa và Khoa HSH đều in được). PDF khổ A4 ngang theo mẫu CT-ĐHTG/BM01: tên đơn vị, logo (lấy ở *Cấu hình hệ thống*), mã số mẫu; khoa, tháng, máy; que thử và dung dịch chứng đã dùng trong tháng (số lô, hạn dùng, ngày mở, ngưỡng chấp nhận; nhiều lô thì nối bằng " - " như sổ giấy); mỗi ngày một dòng. Kết quả đã hủy và lần xem xét đã trả lại in chữ xám **gạch ngang** kèm lý do. Cuối trang ghi trạng thái sổ (đang ghi, đã gửi, đã xác nhận: người, thời điểm).

![PDF sổ nội kiểm tháng 10 theo mẫu giấy](huong-dan-su-dung/nk-10-pdf.png)

*Hình 11.10. Trang đầu PDF sổ tháng 10 (đã xác nhận); ngày 9 không đạt, đã chạy lại.*

![PDF sổ tháng 11, trang 2: kết quả đã hủy in gạch ngang kèm lý do](huong-dan-su-dung/nk-11-pdf-dieu-chinh.png)

*Hình 11.11. Trang 2 PDF sổ tháng 11: ngày 20 và 25 có kết quả đã hủy (gạch ngang, kèm lý do), ngày 26 không đạt, đã chạy lại.*

<a id="dashboard-noi-kiem"></a>

### 11.8. Dashboard giám sát nội kiểm

Bấm **Nội kiểm đường huyết** → **Dashboard** (quyết định 59). Khoa HSH và người có quyền *Xem dashboard nội kiểm đường huyết mọi khoa (chỉ xem)* thấy mọi khoa; khoa thấy khoa của mình. Chọn **tháng** ở góc trên bên phải (mặc định tháng này, xem được 24 tháng gần đây).

**Cách tính tỷ lệ thực hiện:** mỗi máy, **mọi ngày** trong tháng (kể cả thứ bảy, chủ nhật) như sổ giấy.

- Tháng này tính đến hôm qua; **hôm nay** chỉ tính khi khoa đã ghi kết quả. Tháng đã qua tính cả tháng.
- Máy khai báo giữa tháng tính từ ngày khai báo. Khoa ghi bù kết quả trước ngày khai báo thì tính từ kết quả đầu tiên.
- Máy đã ngưng sử dụng hoặc đã chuyển sang khoa khác: phần mềm không lưu ngày ngưng, ngày chuyển, nên sổ của khoa cũ chỉ tính đến ngày có kết quả cuối cùng. Khoa nhận máy tính từ ngày sau đó.
- Máy đang dùng mà chưa mở sổ: mọi ngày đã qua là chưa ghi.

Trên cùng là tám ô chỉ số của tháng:

- **Tỷ lệ thực hiện**: số ngày có kết quả trên số ngày phải thực hiện.
- **Ngày chưa ghi**: ngày đã qua chưa có kết quả.
- **Ghi muộn**: ngày có nhãn Ghi muộn trong sổ.
- **Không đạt**: tính ở lần chạy đầu; ô ghi thêm số lần chạy lại đạt và chạy lại vẫn không đạt.
- **Không đạt, chưa chạy lại**: cần nhắc khoa chạy lại QC.
- **Chờ Khoa HSH xem xét**: ngày đến hôm nay chưa xem xét, như cột *Chờ xem xét* ở danh sách sổ.
- **Sổ đã xác nhận**: kèm số sổ chờ xác nhận, bị trả lại, đang ghi, máy chưa mở sổ.
- **Máy đo**: số máy và số khoa.

![Dashboard nội kiểm của Khoa HSH: ô chỉ số, cảnh báo, xu hướng 6 tháng](huong-dan-su-dung/nk-12-dashboard.png)

*Hình 11.12. Dashboard tháng 11 của Khoa HSH, 5 khoa, 7 máy (dữ liệu giả lập): ô chỉ số, khung **Cần xử lý**, hai biểu đồ 6 tháng (rê chuột vào tháng 10).*

Các phần dưới ô chỉ số:

1. **Cần xử lý – tính đến hôm nay** (không theo tháng đang xem):
   - lô que thử, dung dịch chứng **đã hết hạn** mà chưa ngưng sử dụng, hoặc **còn 30 ngày trở xuống**, kèm khoa của lô (khoa chỉ thấy lô của khoa mình);
   - khoa có máy đang dùng mà danh mục của khoa **chưa đủ hai mức** dung dịch chứng còn hạn, hoặc không còn lô que thử còn hạn (khoa không ghi được kết quả);
   - máy đang dùng **chưa mở sổ tháng này**;
   - sổ của 5 tháng trước **chưa được xác nhận**: khoa chưa gửi, bị trả lại, hoặc chờ Khoa HSH xác nhận (bấm **Xem sổ** để mở).
2. Hai biểu đồ 6 tháng (tháng đang xem ở cuối):
   - **Tỷ lệ thực hiện**;
   - **Tỷ lệ không đạt**: số ngày không đạt trên số ngày đã ghi.

   Rê chuột vào điểm để xem số ngày; bấm **Xem bảng** để đọc số.
3. Bảng **Theo khoa**: mỗi khoa một dòng, bấm dấu **+** để xem từng máy. Có tỷ lệ thực hiện, ngày chưa ghi (dòng máy ghi các ngày), ghi muộn, không đạt, chưa chạy lại, lần không đạt gần nhất kèm nguyên nhân (hoặc *khoa chưa ghi nguyên nhân*), chờ xem xét, trạng thái sổ. Bấm tiêu đề **Thực hiện** để xếp theo tỷ lệ (khoa thấp nhất lên đầu). Cột **Sổ tháng** của dòng máy có nút **Xem sổ** để mở sổ; người chỉ có quyền xem dashboard không có nút này.

![Bảng theo khoa, mở từng máy: ngày chưa ghi, không đạt gần nhất, trạng thái sổ](huong-dan-su-dung/nk-13-theo-khoa.png)

*Hình 11.13. Bảng theo khoa, mở khoa Khám bệnh và khoa Nội tổng hợp; khoa Nhi có máy mới chưa mở sổ (dữ liệu giả lập).*

Người chỉ có quyền xem dashboard (lãnh đạo, Phòng Điều dưỡng, QLCL) do quản trị gán ở *Vai trò và quyền* (mục 8.3), nhóm **Nội kiểm đường huyết**. Quyền này không cho ghi kết quả, không cho xem xét, không mở được sổ.

---

<a id="ket-qua-nguy-cap"></a>

## 12. Kết quả nguy cấp

Phần mềm thay các sổ giấy của quy trình thông báo kết quả nguy cấp (quyết định 60):

- sổ của khoa cận lâm sàng (ST01);
- sổ của khoa điều trị (ST02);
- sổ thông báo qua điện thoại của Khoa Vi sinh.

Khoa cận lâm sàng vẫn **gọi điện** báo khoa điều trị như hiện nay, rồi ghi **một lần** vào phần mềm. Sổ của khoa báo và sổ ST02 của khoa nhận cùng lấy từ hồ sơ đó. Người nghe máy ở khoa điều trị bấm xác nhận đã nhận. Bác sĩ tự ghi hướng xử trí bằng tài khoản của mình, thay chữ ký ở sổ ST02.

Chưa gọi được (máy bận, không ai nghe) thì khoa cận lâm sàng chọn khoa nhận rồi bấm **Lưu, gọi sau** (quyết định 68): khoa nhận được **báo ngay trên phần mềm** (dải đỏ, chuông, màn hình theo dõi), xác nhận đã nhận và bác sĩ xử trí được ngay. Khoa cận lâm sàng gọi sau chỉ để ghi **người nhận thông tin** (mục 12.2).

**Hai mốc thời gian** (thông số mặc định, QLCL sửa được ở mục 12.10):

- báo khoa điều trị trong **10 phút** kể từ giờ có kết quả;
- bác sĩ ghi hướng xử trí ban đầu trong **10 phút** kể từ giờ báo khoa điều trị (giờ gọi điện báo, hoặc lúc lưu khi báo trên phần mềm).

Mỗi hồ sơ giữ thời hạn áp dụng lúc ghi: sửa thông số sau này không làm đổi hạn của hồ sơ đã có.

| Ai | Làm gì | Ở đâu (menu **Kết quả nguy cấp**) |
|---|---|---|
| Khoa cận lâm sàng (xét nghiệm, vi sinh, giải phẫu bệnh, chẩn đoán hình ảnh): vai trò **Khoa cận lâm sàng (KQNC)** | Ghi kết quả và lần báo, ghi lần báo cho hồ sơ chưa báo hoặc bị trả lại, **Ghi cuộc gọi** cho hồ sơ đã báo trên phần mềm, hủy hồ sơ báo nhầm, in sổ của khoa, xem dashboard của khoa | **Khoa tôi báo**, **Sổ kết quả nguy cấp**, **Dashboard** |
| Điều dưỡng khoa điều trị (người nghe máy) | Xem kết quả gửi đến khoa, **Đã nhận cuộc gọi** (báo trên phần mềm: **Đã nhận thông báo**), **Không phải khoa tôi**, in sổ ST02, xem dashboard của khoa | **Gửi đến khoa tôi**, **Sổ kết quả nguy cấp**, **Dashboard** |
| Bác sĩ khoa điều trị | Ghi hướng xử trí ban đầu, xem kết quả gửi đến khoa, xem dashboard của khoa | **Gửi đến khoa tôi**, **Dashboard** |
| Phòng Quản lý chất lượng: vai trò **QLCL (kết quả nguy cấp)** | Xem hồ sơ, sổ của mọi khoa, dashboard toàn viện và từng khoa, màn hình theo dõi mọi khoa; sửa danh mục và thông số | Mọi trang, **Dashboard**, **Danh mục và cấu hình** |
| Màn hình đặt tại khoa: tài khoản vai trò **Màn hình theo dõi KQNC** | Chỉ xem kết quả gửi đến khoa, không thao tác | Tự mở **màn hình theo dõi** (mục 12.7) |

Quyền của điều dưỡng, bác sĩ do quản trị gán ở *Vai trò và quyền* (mục 8.3), nhóm **Kết quả nguy cấp**. Người dùng phải được đặt đúng khoa ở hồ sơ người dùng: mỗi khoa chỉ thấy hồ sơ của khoa mình.

**Trạng thái hồ sơ:**

- **Chờ gọi báo**: đã có kết quả, chưa báo khoa điều trị.
- **Chờ khoa xác nhận**: đã gọi báo (hoặc đã báo trên phần mềm), khoa điều trị chưa bấm **Đã nhận cuộc gọi** (**Đã nhận thông báo**).
- **Chờ bác sĩ xử trí**: khoa đã xác nhận, bác sĩ chưa ghi hướng xử trí.
- **Hoàn tất**.
- **Đã hủy**: báo nhầm. Hồ sơ không bị xóa (mục 12.6).

Hồ sơ đã báo trên phần mềm mà khoa cận lâm sàng chưa gọi để ghi người nhận có thêm nhãn cam **Chưa gọi xác nhận**, ở bước nào cũng vậy (kể cả đã hoàn tất), tới khi ghi cuộc gọi.

Mọi thao tác đều ghi **Nhật ký hệ thống** (mục 7.1). Không có nút xóa. Giờ hệ thống ghi riêng với giờ anh chị nhập. Một bước ghi sau giờ sự việc quá **30 phút** (ví dụ ghi bù khi mất mạng) thì hồ sơ có nhãn **Ghi bù**.

### 12.1. Khoa tôi báo (khoa cận lâm sàng)

Bấm **Kết quả nguy cấp** → **Khoa tôi báo**. Đây là bàn làm việc của khoa:

- Bốn ô trên cùng:
  - **Chờ gọi báo**, kèm số hồ sơ sắp quá hạn;
  - **Chưa gọi xác nhận**: hồ sơ đã báo trên phần mềm, chưa gọi để ghi người nhận (quyết định 68);
  - **Đã báo, khoa điều trị chưa xong**, kèm số hồ sơ bác sĩ quá hạn xử trí;
  - **Hôm nay đã báo**, kèm thời gian trung vị từ lúc có kết quả đến lúc báo.
- Danh sách **Đang chờ**: mỗi hồ sơ có **đồng hồ đếm ngược** đến hạn báo hoặc hạn bác sĩ xử trí. Đồng hồ màu cam khi còn ít hơn 3 phút, màu đỏ khi đã quá hạn.
- Bảng **Vừa xong**: hồ sơ hoàn tất hoặc đã hủy trong 24 giờ. Hồ sơ hoàn tất mà còn nhãn **Chưa gọi xác nhận** thì ở lại bảng này tới khi ghi cuộc gọi.

Hồ sơ **Chờ gọi báo** có nút **Ghi lần báo**. Gọi được rồi thì bấm nút này, ghi như phần 3 ở mục 12.2; chưa gọi được thì chọn khoa nhận rồi bấm **Lưu, gọi sau** trong hộp này. Hồ sơ bị khoa nhận trả lại cũng quay về đây để báo lại đúng khoa.

Hồ sơ có nhãn **Chưa gọi xác nhận** có nút **Ghi cuộc gọi** (mục 12.2, phần *Chưa gọi được*).

Có hồ sơ quá hạn báo thì mọi trang của tài khoản khoa báo hiện **dải màu cam** "… kết quả nguy cấp quá hạn báo", kèm nút **Xem ngay**.

![Khoa tôi báo: bốn ô số, hồ sơ đang chờ có đồng hồ đếm ngược, hồ sơ chưa gọi xác nhận có nút Ghi cuộc gọi](huong-dan-su-dung/kq-01-khoa-toi-bao.png)

*Hình 12.1. Khoa Huyết học – Sinh hóa: một hồ sơ chờ gọi báo; ba hồ sơ khoa điều trị chưa xong, trong đó một hồ sơ bác sĩ quá hạn xử trí và một hồ sơ báo trên phần mềm, chưa gọi xác nhận (dữ liệu giả lập).*

### 12.2. Ghi kết quả nguy cấp (khoa cận lâm sàng)

Bấm **Ghi kết quả nguy cấp**. Bên phải trang có:

- khung **Thời hạn báo**: đồng hồ đếm ngược, tính từ giờ có kết quả;
- khung **Kịch bản gọi điện**: 5 bước, câu nói được điền sẵn theo hồ sơ đang ghi. Đọc theo kịch bản khi gọi.

1. **Người bệnh**:
   - Nhập **Mã người bệnh**. Bệnh viện đã kết nối API thông tin người bệnh thì bấm **Tra HIS** để điền sẵn họ tên, ngày sinh, giới tính, địa chỉ; hồ sơ có nhãn **Lấy từ HIS**.
   - HIS lỗi, không tìm thấy, hoặc bệnh viện chưa kết nối HIS: nhập tay họ tên, ngày sinh, địa chỉ. Hồ sơ có nhãn **Nhập tay**.
   - Địa chỉ là thông tin đối chiếu thứ ba khi gọi điện (cùng họ tên, ngày sinh), mặc định bắt buộc.
2. **Kết quả nguy cấp**:
   - Chọn **xét nghiệm, kỹ thuật** trong danh mục. Khung bên dưới hiện **khoảng nguy cấp theo danh mục**. Người ghi tự đối chiếu như quy trình hiện nay; phần mềm không tự đánh giá giá trị.
   - Nhập **Giá trị**, **Ngày chỉ định**, **Giờ có kết quả**. Ô **Đơn vị** điền sẵn theo danh mục. Kết quả ghi bằng chữ (ví dụ cấy máu, siêu âm) thì không có đơn vị.
   - **Người bệnh có nhiều chỉ số nguy cấp trong cùng lần trả kết quả** (quyết định 134): bấm **Thêm chỉ số**, chọn xét nghiệm, kỹ thuật và nhập giá trị của **Chỉ số 2**, **Chỉ số 3**… Tất cả nằm trong **một hồ sơ**, gọi báo **một lần**:
     - ô chọn chỉ có các mục **cùng mẫu sổ** với chỉ số đầu và chưa có trong hồ sơ; mỗi mục ghi một lần. Chỉ số thuộc mẫu sổ khác (ví dụ một chỉ số của sổ Khoa Vi sinh) ghi thành hồ sơ riêng;
     - dưới ô chọn hiện khoảng nguy cấp của chỉ số đó; nút thùng rác bên phải để bỏ chỉ số ghi nhầm;
     - một hồ sơ ghi tối đa 10 chỉ số. Đổi chỉ số đầu sang mục thuộc mẫu sổ khác thì các chỉ số ghi thêm bị bỏ, phải chọn lại;
     - **Ngày chỉ định**, **Giờ có kết quả**, SID, lần báo, xác nhận của khoa nhận và hướng xử trí của bác sĩ là **chung cho cả hồ sơ**. Chỉ số có ngày chỉ định hoặc giờ có kết quả khác thì ghi hồ sơ riêng;
     - kịch bản gọi điện bên phải đọc đủ các chỉ số theo thứ tự ghi. Khoa nhận thấy đủ các chỉ số ở dải đỏ, trang **Gửi đến khoa tôi**, màn hình theo dõi và hồ sơ; sổ in mỗi chỉ số một dòng trong cùng dòng sổ; ô tìm ở **Khoa tôi báo** tìm được theo tên chỉ số ghi thêm.
   - Xét nghiệm của sổ Khoa Vi sinh có thêm ô **SID** (bắt buộc) và **Mẫu khẩn**.
3. **Đã báo cho khoa điều trị**:
   - Chọn **Cách báo**: **Gọi điện**, hoặc **Trực tiếp tại khoa** khi không liên lạc được qua điện thoại và phải cử người đến khoa.
   - Chọn **Khoa nhận**, nhập **Người nghe máy** (họ tên, chức danh như người nghe máy tự giới thiệu), **Giờ báo** (nút **Bây giờ**).
   - **Người nhận đọc lại tên kết quả, giá trị, đơn vị**: người nhận đọc lại sai thì bấm **Không chính xác**, đọc lại kết quả, nghe người nhận đọc lại lần nữa, đúng thì bấm **Chính xác**. Chỉ lưu được khi đã chọn **Chính xác**. Số lần đọc sai vẫn lưu trong lịch sử hồ sơ.
   - Sổ Khoa Vi sinh: đánh dấu **đã nhắc lại 2 lần** (bắt buộc).
   - **Người báo** là tài khoản đang đăng nhập.
4. Bấm **Lưu, đã báo**. Chưa gọi được thì chọn **Khoa nhận** rồi bấm **Lưu, gọi sau** (xem phần dưới).

![Ghi kết quả nguy cấp: người bệnh, kết quả, lần báo; bên phải là thời hạn báo và kịch bản gọi điện](huong-dan-su-dung/kq-02-ghi-ket-qua.png)

*Hình 12.2. Ghi kết quả Kali 6,7 mmol/L và lần báo cho Khoa Nội tổng hợp; kịch bản gọi điện điền sẵn theo hồ sơ (dữ liệu giả lập).*

**Chưa gọi được: Lưu, gọi sau rồi Ghi cuộc gọi** (quyết định 68):

1. Ghi phần 1, 2 như trên, chọn **Khoa nhận** ở phần 3. Không cần người nghe máy, đọc lại.
2. Bấm **Lưu, gọi sau**. Khoa nhận được **báo ngay trên phần mềm**: dải đỏ, chuông, màn hình theo dõi; điều dưỡng bấm **Đã nhận thông báo**, bác sĩ ghi hướng xử trí được ngay.
   - **Giờ báo** là lúc lưu. Hạn báo 10 phút tính đến giờ này; đồng hồ 10 phút của bác sĩ bắt đầu từ giờ này.
   - Hồ sơ có nhãn **Chưa gọi xác nhận**.
3. Gọi cho khoa nhận, đọc kết quả, nghe người nhận đọc lại như kịch bản gọi điện.
4. Bấm **Ghi cuộc gọi**: ngay ở màn hình vừa lưu, ở **Khoa tôi báo** hoặc ở chi tiết hồ sơ. Hộp **Ghi cuộc gọi** không có ô khoa nhận:
   - chọn **Cách báo** (**Gọi điện** hoặc **Trực tiếp tại khoa**), nhập **Người nghe máy** (hoặc **Người nhận tại khoa**), **Giờ gọi**;
   - **Người nhận đọc lại**: như phần 3 ở trên, chỉ lưu được khi **Chính xác**; sổ Vi sinh đánh dấu **đã nhắc lại 2 lần**;
   - **Người gọi** là tài khoản đang đăng nhập.
5. Bấm **Lưu cuộc gọi**. Nhãn **Chưa gọi xác nhận** mất. Giờ báo của hồ sơ giữ nguyên (lúc lưu); sổ ghi cả giờ báo trên phần mềm và giờ gọi (mục 12.8).

Gọi xác nhận được ở bước nào cũng vậy (khoa đã nhận, bác sĩ đã xử trí), trừ khi hồ sơ đã hủy. Khoa nhận trả lại (**Không phải khoa tôi**) thì hồ sơ về **Chờ gọi báo**, báo lại đúng khoa như cũ.

![Hộp Ghi cuộc gọi: cách báo, người nghe máy, giờ gọi, người nhận đọc lại](huong-dan-su-dung/kq-17-ghi-cuoc-goi.png)

*Hình 12.2a. Ghi cuộc gọi cho hồ sơ đã báo Khoa Nội tổng hợp trên phần mềm lúc lưu (dữ liệu giả lập).*

### 12.3. Gửi đến khoa tôi (khoa điều trị)

Bấm **Kết quả nguy cấp** → **Gửi đến khoa tôi**. Trang có ba cột:

- **Chờ khoa xác nhận** (đỏ). Mỗi thẻ ghi người bệnh, kết quả, khoảng nguy cấp, khoa báo, người báo, giờ có kết quả, giờ báo, người nghe máy. Thẻ có đồng hồ **BS xử trí** đếm ngược. Khoa báo đã báo trên phần mềm, chưa gọi: thẻ có nhãn **Chưa gọi xác nhận** và dòng *Báo trên phần mềm: khoa báo sẽ gọi sau để ghi người nhận thông tin*.
- **Chờ bác sĩ xử trí** (cam). Hồ sơ quá hạn có dòng nhắc: nhắc lại và báo trực tiếp bác sĩ.
- **Vừa xong**: hồ sơ hoàn tất hoặc đã hủy trong 24 giờ.

Khi quản trị đã bật tự báo qua Trao đổi nội bộ (quyết định 156), nhóm của khoa cũng có tin ngay lúc khoa báo lưu hồ sơ; xem mục 1.12. Các lần phần mềm tự báo hiện trong diễn tiến của hồ sơ. Hồ sơ phải báo tới lãnh đạo có trong danh sách của Dashboard, kể cả khi còn trong hạn.

Người nghe máy làm như sau:

1. Nghe máy, đọc lại kết quả cho người báo.
2. Mở thẻ hồ sơ mới, kiểm tra đúng người bệnh của khoa, bấm **Đã nhận cuộc gọi** bằng **tài khoản của mình**.
3. Báo ngay bác sĩ điều trị.

Hồ sơ khoa báo đã báo trên phần mềm (chưa gọi): không chờ cuộc gọi. Kiểm tra đúng người bệnh của khoa, bấm **Đã nhận thông báo** bằng tài khoản của mình, báo ngay bác sĩ. Khoa báo sẽ gọi sau để ghi người nhận thông tin.

![Thẻ hồ sơ báo trên phần mềm: nhãn Chưa gọi xác nhận, nút Đã nhận thông báo](huong-dan-su-dung/kq-18-bao-tren-phan-mem.png)

*Hình 12.3a. Hồ sơ Khoa Huyết học – Sinh hóa báo trên phần mềm cho Khoa Nội tổng hợp, chưa gọi (dữ liệu giả lập).*

Người bệnh không điều trị tại khoa, hoặc thông tin không khớp: bấm **Không phải khoa tôi**, chọn hoặc ghi lý do, bấm **Gửi trả khoa báo**. Hồ sơ trở về khoa báo để báo lại đúng khoa.

![Gửi đến khoa tôi: chờ khoa xác nhận, chờ bác sĩ xử trí, vừa xong; dải đỏ trên cùng](huong-dan-su-dung/kq-03-khoa-nhan.png)

*Hình 12.3. Khoa Nội tổng hợp: một hồ sơ mới chờ khoa xác nhận, một hồ sơ bác sĩ quá hạn xử trí, ba hồ sơ vừa xong (một hồ sơ đã hủy).*

**Tự cập nhật danh sách (quyết định 139).** Dòng đầu các trang **Khoa tôi báo**, **Gửi đến khoa tôi**, **Sổ kết quả nguy cấp**, **Dashboard** có:

- Công tắc **Tự cập nhật**: đang bật thì hồ sơ mới tự hiện, không cần tải lại trang (danh sách mỗi 15 giây theo cấu hình mục 12.10, sổ và dashboard mỗi 60 giây). Mở khóa điện thoại, quay lại trang thì tải ngay. Bấm công tắc để tắt hoặc bật; máy nhớ lựa chọn này, dùng chung cho bốn trang.
- **Cập nhật lúc …**: giờ có số liệu mới nhất. Chữ đỏ **Chưa cập nhật được, kiểm tra mạng** là máy đang mất kết nối.
- **Làm mới**: tải ngay một lần, dùng được cả khi đang tắt.

Tắt tự cập nhật **không** tắt dải cảnh báo và chuông. Trang **Gửi đến khoa tôi** khi đang tắt vẫn báo *Có … kết quả nguy cấp mới chưa hiện trong danh sách*; bấm **Tải ngay**.

**Cảnh báo trên mọi trang** cho tài khoản điều dưỡng, bác sĩ của khoa nhận (tự cập nhật mỗi 15 giây):

- Có hồ sơ chờ khoa xác nhận: **dải đỏ chớp tắt** "… kết quả nguy cấp chờ khoa xác nhận", ghi người bệnh, kết quả, khoa báo, thời gian bác sĩ còn lại. **Chuông** kêu khi có hồ sơ mới, nhắc lại mỗi 60 giây đến khi khoa xác nhận.
- Có hồ sơ bác sĩ quá hạn xử trí: **dải màu cam**.
- Bấm **Xem ngay** để mở trang **Gửi đến khoa tôi**.

Về chuông:

- Trình duyệt chỉ cho phát âm thanh sau khi người dùng bấm hoặc gõ phím trên trang. Sau khi đăng nhập, bấm một chỗ bất kỳ hoặc bấm nút **Bật chuông** trên dải đỏ.
- **Tắt tiếng** chỉ tắt chuông trên máy đang dùng (máy nhớ lựa chọn này). Bấm **Bật tiếng** để nghe lại. Dải đỏ vẫn hiện.
- Chuông, chớp tắt, nhịp nhắc lại do QLCL đặt (mục 12.10).

**Tài khoản xem nhiều khoa** (quyết định 63): tài khoản QLCL, tài khoản xem toàn viện, tài khoản thuộc từ hai khoa trở lên. Để biết ngay hồ sơ của khoa nào:

- Mỗi thẻ hồ sơ ở trang này (chờ khoa xác nhận, chờ bác sĩ xử trí, vừa xong) có **nhãn khoa của người bệnh**, ví dụ **Khoa Nội tổng hợp**. Khoa của người bệnh là khoa nhận (khoa được báo), như cột khoa ở sổ ST02.
- Dải đỏ ghi khoa sau tên người bệnh, ví dụ "Người Bệnh A (Khoa Nội tổng hợp)". Có nhiều hồ sơ chờ thì dải ghi thêm các khoa có hồ sơ chờ.
- Dải cam ghi các khoa có hồ sơ bác sĩ quá hạn xử trí.

Tài khoản chỉ thuộc một khoa không có nhãn này: hồ sơ nào cũng là của khoa mình.

![Tài khoản QLCL ở trang Gửi đến khoa tôi: mỗi thẻ có nhãn khoa của người bệnh](huong-dan-su-dung/kq-13-nhan-khoa.png)

*Hình 12.4a. Tài khoản QLCL xem hồ sơ gửi đến mọi khoa: nhãn xanh trên mỗi thẻ là khoa của người bệnh (dữ liệu giả lập).*

### 12.4. Bác sĩ ghi hướng xử trí

1. Mở hồ sơ: bấm **Bác sĩ ghi hướng xử trí** trên thẻ hồ sơ, hoặc **Xem ngay** trên dải cảnh báo. Dùng được trên điện thoại.
2. Nhập **Hướng xử trí ban đầu**.
3. **Giờ xử trí**: **Bây giờ**, hoặc **Đã xử trí lúc khác** rồi chọn giờ. Giờ xử trí phải sau giờ báo khoa nhận.
4. Đánh dấu **Đã ghi vào hồ sơ bệnh án** khi đã ghi.
5. Bấm **Lưu hướng xử trí**. Bác sĩ là tài khoản đang đăng nhập (thay chữ ký cột 9 sổ ST02). Hồ sơ chuyển **Hoàn tất**. Phần mềm báo đã lưu lúc nào, sau bao nhiêu phút kể từ giờ báo khoa nhận.

Chỉ tài khoản có quyền **Ghi hướng xử trí** (vai trò Bác sĩ) thuộc khoa nhận mới thấy và dùng được phần này.

**Lưu tạm, chọn y lệnh điều trị từ HIS (quyết định 135).**

- **Lưu tạm, chọn y lệnh sau**: bác sĩ đã nhận thông tin nhưng chưa ra y lệnh thì bấm nút này (có thể ghi chú vài chữ). Phần mềm ghi **tên bác sĩ và giờ bác sĩ đã nhận thông tin**; hồ sơ vẫn ở **Chờ bác sĩ xử trí**, thẻ hồ sơ ở **Gửi đến khoa tôi** và màn hình theo dõi ghi *BS đã nhận lúc …, chờ y lệnh*. Mở lại hồ sơ lúc nào cũng làm tiếp được; bác sĩ khác trong khoa cũng làm tiếp được, giờ đã nhận giữ theo lần lưu tạm đầu.
- **Y lệnh điều trị trên HIS**: khi phần mềm đã đọc được y lệnh từ HIS, mục này liệt kê các y lệnh của người bệnh **từ giờ báo khoa nhận** (giờ, nội dung, người ra y lệnh). Đánh dấu **một hoặc nhiều** y lệnh; vừa ra y lệnh trên HIS thì bấm **Tải lại y lệnh**. Khi đã chọn y lệnh:
  - hướng xử trí của hồ sơ là **nội dung các y lệnh đã chọn** (không sửa được), kèm **Ghi chú thêm** nếu bác sĩ nhập;
  - **giờ xử trí là giờ y lệnh sớm nhất đã chọn trên HIS**; đúng hạn hay quá hạn tính theo giờ này, không theo lúc bấm lưu.
- **Không chọn được y lệnh** (HIS lỗi, chưa có y lệnh, chỉ theo dõi): nhập hướng xử trí và giờ xử trí như trước. Khi bệnh viện bật thông số **Bác sĩ kết thúc phải chọn y lệnh điều trị trên HIS** thì phải ghi thêm **Lý do không chọn y lệnh trên HIS**; lý do hiện ở hồ sơ và ở cột hướng xử trí của sổ ST02.
- Phần mềm chỉ **đọc** HIS, không ghi gì vào HIS.

Bác sĩ ghi được ngay cả khi người nghe máy chưa bấm **Đã nhận cuộc gọi** (**Đã nhận thông báo**): nút là **Xác nhận đã nhận và lưu**, hồ sơ tính là khoa đã nhận lúc bác sĩ lưu. Hồ sơ báo trên phần mềm cũng vậy, không cần chờ khoa báo gọi.

<img src="huong-dan-su-dung/kq-04-bac-si-dien-thoai.png" alt="Bác sĩ ghi hướng xử trí trên điện thoại" width="360">

*Hình 12.4. Bác sĩ ghi hướng xử trí trên điện thoại; dải đỏ trên cùng báo còn một hồ sơ chờ khoa xác nhận.*

### 12.5. Chi tiết hồ sơ

Bấm **Xem hồ sơ** ở các danh sách. Trang chi tiết có:

- **Diễn biến**: có kết quả, từng lần báo (người báo, người nhận, đọc lại; lần báo trên phần mềm ghi *báo trên phần mềm*), cuộc gọi xác nhận ghi sau (người gọi, người nhận, đọc lại), trả lại, khoa xác nhận, bác sĩ xử trí, hủy. Mỗi mốc ghi giờ và người làm.
- **Hai mốc 10 phút**: báo, xử trí, mỗi mốc ghi số phút và đúng hạn hay trễ.
- **Ghi sổ**: sổ và tháng mà hồ sơ được ghi vào. Bấm để mở sổ.
- **Thông số áp dụng cho hồ sơ này**: thời hạn lúc ghi.
- Các nút làm tiếp theo bước của hồ sơ và quyền của người xem: **Ghi lần báo**, **Ghi cuộc gọi**, **Hủy hồ sơ báo nhầm** (khoa báo); **Đã nhận cuộc gọi** (hoặc **Đã nhận thông báo**), **Không phải khoa tôi** (khoa nhận); khung **Bác sĩ ghi hướng xử trí** (bác sĩ).

![Chi tiết hồ sơ hoàn tất: diễn biến, hai mốc 10 phút, ghi sổ](huong-dan-su-dung/kq-05-chi-tiet.png)

*Hình 12.5. Hồ sơ hoàn tất: báo sau 4 phút, bác sĩ xử trí sau 7 phút, đều đúng hạn (dữ liệu giả lập).*

### 12.6. Hủy hồ sơ báo nhầm (khoa báo)

Ghi nhầm người bệnh, nhầm kết quả: khoa báo mở hồ sơ, bấm **Hủy hồ sơ báo nhầm**, ghi **Lý do hủy** (bắt buộc), bấm **Hủy hồ sơ**.

- Hồ sơ đã báo khoa điều trị: **gọi ngay khoa nhận** để hủy thông tin đã báo, đánh dấu **Đã gọi báo … về việc hủy**, rồi mới hủy được.
- Hồ sơ không bị xóa. Sổ in dòng này **gạch ngang** kèm lý do, người hủy, giờ hủy. Dashboard đếm hồ sơ hủy riêng, không tính vào tỷ lệ đúng hạn.
- Ghi lại hồ sơ đúng như mục 12.2.

<img src="huong-dan-su-dung/kq-06-huy.png" alt="Hộp Hủy hồ sơ báo nhầm" width="420">

*Hình 12.6. Hủy hồ sơ báo nhầm: lý do và xác nhận đã gọi báo khoa nhận về việc hủy.*

<a id="man-hinh-kqnc"></a>

### 12.7. Màn hình theo dõi tại khoa (TV)

Màn hình đặt ở khoa điều trị (TV hoặc màn hình lớn) hiện kết quả nguy cấp gửi đến khoa, **tự cập nhật** mỗi 15 giây:

- **Chờ khoa xác nhận**, **Chờ bác sĩ xử trí**, mỗi hồ sơ có đồng hồ đếm ngược;
- danh sách vừa xong, số hồ sơ hôm nay và số đã xong, đồng hồ;
- **dải đỏ chớp tắt** "KẾT QUẢ NGUY CẤP MỚI" và chuông khi có hồ sơ chờ khoa xác nhận.

Màn hình chỉ để xem, không có nút thao tác với hồ sơ. Người nghe máy vẫn bấm **Đã nhận cuộc gọi** (báo trên phần mềm: **Đã nhận thông báo**) bằng tài khoản của mình trên máy tính hoặc điện thoại. Thẻ hồ sơ báo trên phần mềm ghi *… báo trên phần mềm* thay cho tên người nghe máy. Để giữ bí mật thông tin người bệnh, màn hình chỉ hiện **tên viết tắt** (ví dụ N.T.M), năm sinh và 4 số cuối mã người bệnh. QLCL bật được họ tên đầy đủ (mục 12.10).

**Màn hình của nhiều khoa** (quyết định 63, 66): màn hình dùng chung cho nhiều khoa (tài khoản màn hình gán từ hai khoa trở lên), màn hình của tài khoản thuộc nhiều khoa, và màn hình của QLCL.

- Mỗi thẻ ghi thêm khoa của người bệnh.
- Ô **Khoa** ở đầu màn hình: để trống là mọi khoa (QLCL: toàn viện; tài khoản khoa: các khoa của mình). Chọn một khoa thì các cột và số hôm nay chỉ tính khoa đó.
- Nút **Chạy lướt từng khoa**: màn hình lần lượt hiện từng khoa, mỗi khoa 15 giây (đổi ở ô **Mỗi khoa**: 10, 15, 30 hoặc 60 giây), hết lượt quay lại khoa đầu. Có **Tạm dừng** và **Dừng chạy lướt**. QLCL chạy lướt các khoa đang có hồ sơ trên màn hình; tài khoản nhiều khoa chạy lướt các khoa của mình.
- **Dải đỏ và chuông luôn tính mọi khoa của màn hình**, kể cả khi đang hiện một khoa. Dải đỏ ghi các khoa đang có hồ sơ chờ, nên chạy lướt không làm lỡ hồ sơ mới.

Màn hình của một khoa không có ô **Khoa** và nút chạy lướt.

Cách mở:

- **Máy đặt cố định ở khoa:** tài khoản chỉ có vai trò **Màn hình theo dõi KQNC** đăng nhập thì tự mở màn hình này. Phòng CNTT cài máy theo tài liệu triển khai, mục 5.14 (trình duyệt toàn màn hình khi bật máy, chuông tự bật, nút ghi **Chuông bật · thử chuông**).
- **Từ máy làm việc:** điều dưỡng, bác sĩ của khoa điều trị bấm nút **Mở màn hình theo dõi (TV)** ở trang **Gửi đến khoa tôi**, rồi bấm **F11** để toàn màn hình. Bấm vào màn hình một lần để bật chuông (dòng **Bấm để bật chuông**). Bấm **Về trang làm việc** ở chân trang để quay lại.
- **QLCL** (quyết định 66): bấm **Mở màn hình theo dõi (TV)** ở trang **Gửi đến khoa tôi** để mở màn hình của mọi khoa. Đang chọn một khoa ở ô **Khoa nhận** thì mở màn hình của khoa đó. Màn hình của QLCL hiện **họ tên đầy đủ** như trang Gửi đến khoa tôi: chỉ mở ở phòng làm việc, không đặt nơi đông người.

![Màn hình theo dõi tại khoa: tên viết tắt, đồng hồ đếm ngược, dải đỏ chớp tắt](huong-dan-su-dung/kq-07-man-hinh-khoa.png)

*Hình 12.7. Màn hình theo dõi của Khoa Nội tổng hợp (1920×1080): một hồ sơ mới chờ khoa xác nhận, một hồ sơ bác sĩ quá hạn (dữ liệu giả lập).*

![Màn hình theo dõi của QLCL đang chạy lướt: ô Khoa, Khoa 2/2, dải đỏ ghi hai khoa](huong-dan-su-dung/kq-16-man-hinh-chay-luot.png)

*Hình 12.7a. Màn hình theo dõi của QLCL đang chạy lướt (quyết định 66): đang hiện Khoa Nội tổng hợp (khoa 2/2, mỗi khoa 10 giây); dải đỏ vẫn đếm hồ sơ chờ của cả hai khoa (dữ liệu giả lập).*

### 12.8. Sổ kết quả nguy cấp, in PDF

Bấm **Kết quả nguy cấp** → **Sổ kết quả nguy cấp**:

1. Chọn **Mẫu sổ**:
   - **ST01**: sổ của khoa cận lâm sàng báo;
   - **ST02**: sổ của khoa điều trị nhận;
   - **Sổ Khoa Vi sinh**.

   Mỗi xét nghiệm trong danh mục ghi vào sổ ST01 hoặc sổ Khoa Vi sinh của khoa báo (mục 12.10).
2. Chọn **Khoa** và **Tháng**. Khoa chỉ xem sổ của khoa mình. QLCL xem mọi khoa.
3. Trang hiện sổ đúng các cột của sổ giấy, mỗi hồ sơ một dòng, lấy từ hồ sơ điện tử (không nhập lại). Hồ sơ đã hủy in **gạch ngang** kèm dòng ghi chú lý do.

   Hồ sơ báo trên phần mềm (quyết định 68): cột thời gian báo là lúc lưu. Chưa gọi xác nhận thì cột người nhận và cột xác nhận lại thông tin ghi **Chưa gọi xác nhận**, ghi chú *Báo trên phần mềm lúc …, chưa gọi xác nhận người nhận*. Đã gọi thì ghi người nhận, đọc lại như thường, ghi chú *Báo trên phần mềm lúc …, gọi xác nhận lúc … (người gọi)*.
4. Bấm **In PDF (A4 ngang)**. Tên đơn vị, logo lấy từ *Cấu hình hệ thống* (mục 8.5). Mã số sổ lấy từ thông số (mục 12.10).

![Sổ ST02 của khoa điều trị: mỗi hồ sơ một dòng như sổ giấy](huong-dan-su-dung/kq-09-so-st02.png)

*Hình 12.8. Sổ ST02 tháng 11 của Khoa Nội tổng hợp; dòng đã hủy in gạch ngang kèm lý do (dữ liệu giả lập).*

![PDF sổ ST01 của khoa cận lâm sàng, A4 ngang](huong-dan-su-dung/kq-12-pdf-st01.png)

*Hình 12.9. Trang 1 PDF sổ ST01 tháng 11 của Khoa Huyết học – Sinh hóa (tên đơn vị đang là giá trị mẫu, logo giả lập).*

### 12.9. Dashboard

Bấm **Kết quả nguy cấp** → **Dashboard**. Chọn **Tháng** hoặc **Quý**.

- **QLCL**: ô **Khoa** để trống là xem **toàn viện**; chọn khoa để xem từng khoa.
- **Tài khoản của khoa** (khoa báo, khoa nhận; quyết định 65): trang mở sẵn dashboard của khoa mình, không có toàn viện, không xem được khoa khác. Tài khoản thuộc nhiều khoa chọn khoa ở ô **Khoa**; ô này chỉ có các khoa của mình.

Các phần của trang:

- Năm ô chỉ số, so với mục tiêu (ô có dấu cảnh báo khi chưa đạt):
  - **Kết quả nguy cấp**: số hồ sơ, kèm số hồ sơ đã hủy (đếm riêng, không tính vào tỷ lệ);
  - **Báo trong 10 phút**: số hồ sơ báo đúng hạn trên số hồ sơ đã báo hoặc đã quá hạn báo;
  - **BS xử trí trong 10 phút**: số hồ sơ bác sĩ xử trí đúng hạn trên số hồ sơ đã xử trí hoặc đã quá hạn xử trí;
  - **Đọc lại chính xác lần đầu**: lần báo mà người nhận đọc lại đúng ngay lần đầu; lần báo trên phần mềm chưa gọi xác nhận thì chưa tính;
  - **Hồ sơ đủ các bước**: số hồ sơ hoàn tất trên số hồ sơ đã hoàn tất hoặc đã quá hạn.
- **Thời gian trung vị**: từ lúc có kết quả đến lúc báo, từ lúc khoa nhận đến lúc bác sĩ xử trí, kèm khoảng Q1–Q3.
- Hai biểu đồ 12 tháng (tỷ lệ báo đúng hạn, tỷ lệ bác sĩ xử trí đúng hạn), có đường nét đứt là mục tiêu. Rê chuột vào điểm để xem số; bấm **Xem bảng** để đọc số.
- Bảng **Theo khoa báo** (sổ ST01, sổ Vi sinh) và **Theo khoa nhận** (sổ ST02): số hồ sơ, tỷ lệ đúng hạn, trung vị, số hồ sơ đang chờ.
- **Trường hợp quá hạn trong kỳ**: tối đa 50 trường hợp gần nhất, tên người bệnh viết tắt, mốc quá hạn. Bấm **Xem hồ sơ** để mở. Dùng cho phân tích nguyên nhân hằng quý.

![Dashboard kết quả nguy cấp tháng 11](huong-dan-su-dung/kq-08-dashboard.png)

*Hình 12.10. Dashboard tháng 11: 17 hồ sơ, báo đúng hạn 93,8% (chưa đạt mục tiêu 95%), bác sĩ xử trí đúng hạn 80% (dữ liệu giả lập).*

**Dashboard từng khoa** (quyết định 64): chọn khoa ở ô **Khoa**. Tên khoa hiện ở đầu trang. Mọi phần của trang (ô chỉ số, trung vị, biểu đồ 12 tháng, hai bảng, trường hợp quá hạn) chỉ tính:

- hồ sơ khoa đó báo đi (khoa cận lâm sàng);
- hồ sơ gửi đến khoa đó (khoa điều trị).

Ví dụ: dashboard Khoa Nội tổng hợp có bảng **Theo khoa báo** là các khoa cận lâm sàng đã báo cho Khoa Nội. Bấm dấu **×** ở ô **Khoa** để về toàn viện.

**Chạy lướt từng khoa:** bấm nút **Chạy lướt từng khoa**. Trang lần lượt hiện dashboard của từng khoa có hồ sơ trong kỳ (khoa báo hoặc khoa nhận), xếp theo tên khoa, mỗi khoa **15 giây**. Tài khoản thuộc nhiều khoa chạy lướt các khoa của mình; tài khoản một khoa không có nút này. Hết lượt thì quay lại khoa đầu. Khung trên cùng ghi tên khoa đang hiện, thứ tự (ví dụ **Khoa 2/5**) và có các nút:

- ô **Mỗi khoa**: 10, 15, 30 hoặc 60 giây;
- **Tạm dừng**: đứng lại ở khoa đang xem; **Tiếp tục** để chạy tiếp;
- **Dừng chạy lướt**: thôi chạy lướt, ở lại khoa đang xem. Tự chọn một khoa ở ô **Khoa** cũng thôi chạy lướt.

Chạy lướt trên màn hình lớn (họp giao ban, phòng QLCL): bấm **F11** để toàn màn hình. Địa chỉ trang giữ khoa đang xem và số giây. Lưu dấu trang lúc đang chạy lướt thì lần sau mở dấu trang là chạy lướt tiếp. Khoa không có hồ sơ trong kỳ không có trong lượt chạy lướt, nhưng vẫn chọn xem được ở ô **Khoa**.

![Dashboard đang chạy lướt từng khoa: khung tên khoa, Khoa 2/3, mỗi khoa 15 giây](huong-dan-su-dung/kq-14-dashboard-khoa.png)

*Hình 12.10a. Chạy lướt từng khoa: đang hiện dashboard Khoa Ngoại tổng hợp, khoa thứ 2 trong 3 khoa có hồ sơ trong tháng; 6 hồ sơ, báo đúng hạn 83,3%, bác sĩ xử trí đúng hạn 80% (dữ liệu giả lập).*

Ai xem được dashboard:

- Toàn viện và mọi khoa: tài khoản có quyền **Xem hồ sơ, sổ, dashboard kết quả nguy cấp mọi khoa (chỉ xem)**, có sẵn trong vai trò **QLCL (kết quả nguy cấp)**. Lãnh đạo, Phòng KHTH cần xem thì quản trị thêm quyền này vào vai trò của họ ở *Vai trò và quyền* (mục 8.3), nhóm **Kết quả nguy cấp**.
- Khoa của mình: tài khoản có quyền ghi, nhận hoặc xử trí kết quả nguy cấp (khoa cận lâm sàng, điều dưỡng, bác sĩ). Không cần gán thêm quyền. Khoa của tài khoản là khoa đặt ở hồ sơ người dùng (mục 8.1).

![Dashboard của điều dưỡng Khoa Nội tổng hợp: số liệu của khoa mình, không có ô Khoa](huong-dan-su-dung/kq-15-dashboard-cua-khoa.png)

*Hình 12.10b. Điều dưỡng Khoa Nội tổng hợp mở Dashboard: trang mở sẵn dashboard của khoa mình, không có toàn viện, không chọn được khoa khác (dữ liệu giả lập).*

### 12.10. Danh mục và cấu hình (QLCL)

Bấm **Kết quả nguy cấp** → **Danh mục và cấu hình**. Sửa khi vận hành, không cần cài bản mới. Mỗi lần lưu đều ghi nhật ký hệ thống (giá trị cũ và mới).

**Tab Thông số vận hành.** Sửa rồi bấm **Lưu thay đổi**, hoặc bấm **Hoàn tác** để bỏ.

| Thông số | Mặc định | Ý nghĩa |
|---|---|---|
| Thời hạn báo kết quả | 10 phút | Tính từ giờ có kết quả |
| Thời hạn bác sĩ xử trí ban đầu | 10 phút | Tính từ giờ báo khoa nhận (gọi điện, hoặc lúc lưu khi báo trên phần mềm) |
| Ngưỡng ghi bù | 30 phút | Ghi sau giờ sự việc quá số phút này thì hồ sơ có nhãn **Ghi bù** |
| Báo sắp quá hạn khi còn | 3 phút | Đồng hồ chuyển màu cam; phải ít hơn cả hai thời hạn |
| Chu kỳ tự kiểm tra hồ sơ mới | 15 giây | Dải cảnh báo, bàn làm việc, màn hình theo dõi tự cập nhật theo chu kỳ này |
| Chuông báo; Nhắc lại chuông | Bật; 60 giây | Chuông khi có hồ sơ mới; nhắc lại khi còn hồ sơ chờ khoa xác nhận (0 là không nhắc lại) |
| Chớp tắt dải cảnh báo; Nhịp chớp tắt | Bật; 1200 ms | Từ 1000 ms trở lên (không quá một lần mỗi giây), an toàn cho người nhạy cảm với ánh sáng nhấp nháy. Máy đặt chế độ giảm chuyển động thì dải không chớp |
| Giữ hồ sơ hoàn tất trên bàn làm việc | 24 giờ | Sau thời gian này xem hồ sơ trong sổ |
| Màn hình theo dõi hiện họ tên đầy đủ | Tắt (tên viết tắt) | |
| Bắt buộc địa chỉ người bệnh | Bắt buộc | Thông tin đối chiếu thứ ba khi gọi điện |
| Bác sĩ kết thúc phải chọn y lệnh điều trị trên HIS | Không bắt buộc | Bật thì bác sĩ không chọn được y lệnh phải ghi lý do (quyết định 135). Chỉ bật khi phòng CNTT đã cấu hình đọc y lệnh từ HIS |
| Mục tiêu dashboard | 95%, 90%, 98%, 98% | Báo đúng hạn, bác sĩ xử trí đúng hạn, đọc lại chính xác lần đầu, hồ sơ đủ các bước |
| Mã số sổ (in trên PDF) | QT-KQNC/ST01, QT-KQNC/ST02, QT-VS-21/ST02 | Theo mã số sổ giấy bệnh viện đang dùng |

![Thông số vận hành](huong-dan-su-dung/kq-10-cau-hinh.png)

*Hình 12.11. Tab Thông số vận hành với giá trị mặc định.*

**Tab Danh mục kết quả nguy cấp.** Bấm **Thêm mục**, hoặc **Sửa** ở từng dòng:

- **Xét nghiệm, kỹ thuật**;
- **Khoảng nguy cấp: người lớn**, **trẻ em (nếu khác)**;
- **Kiểu kết quả**: số kèm **Đơn vị**, hoặc ghi bằng chữ;
- **Khoa thực hiện**, **Thứ tự**;
- **Ghi vào sổ của khoa báo**: sổ ST01 hoặc sổ Khoa Vi sinh;
- **Trạng thái**.

Khi cài mới, danh mục **trống**: QLCL nhập danh mục theo phụ lục danh mục kết quả nguy cấp của quy trình đang hiệu lực trước khi các khoa dùng (khoa cận lâm sàng chưa ghi được hồ sơ khi danh mục trống). Rà soát danh mục định kỳ theo quy trình. Mục cũ thì sửa hoặc tắt **Trạng thái** (ngưng dùng), không xóa, để giữ hồ sơ đã ghi.

![Danh mục kết quả nguy cấp](huong-dan-su-dung/kq-11-danh-muc.png)

*Hình 12.12. Danh mục kết quả nguy cấp trên máy thử (các mục ví dụ, giả lập).*

---

<a id="thiet-bi"></a>

## 13. Trang thiết bị

Menu **Trang thiết bị** quản lý thiết bị CNTT (máy tính, máy in, thiết bị mạng…), thiết bị y tế (máy X-quang, monitor theo dõi, máy thở…) và tài sản, thiết bị do Phòng Hành chính quản trị quản lý (điều hòa, máy phát điện, thang máy, xe ô tô, bàn ghế, tủ…) của bệnh viện (quyết định 70, 72, 74, 75, 76, 77, 82): dashboard, hồ sơ và cấu hình từng tài sản, xuất và nhập danh sách bằng Excel, tem QR dán trên máy, báo hỏng và sửa chữa, bảo trì định kỳ, kiểm định, hiệu chuẩn và hạn bảo hiểm xe, kiểm kê, điều chuyển giữa các khoa, thanh lý. Mọi việc trên một thiết bị đều ghi vào **lý lịch thiết bị** (mục 13.1).

Mỗi loại thiết bị thuộc nhóm **CNTT**, **Y tế** hoặc **HCQT** (mục 13.7). **Phòng quản lý thiết bị** trong mục này là Phòng CNTT (thiết bị CNTT), Phòng Vật tư – Thiết bị y tế (Phòng VT-TBYT, thiết bị y tế) hoặc Phòng Hành chính quản trị (Phòng HCQT, tài sản và thiết bị nhóm HCQT): ba phòng dùng chung các trang và quyền của phân hệ, mỗi phòng chọn ô **Nhóm thiết bị** (hoặc nút **CNTT**, **Y tế**, **HCQT** ở Dashboard) để xem thiết bị của mình. Khoa báo hỏng điều hòa, thang máy… cũng bằng nút **Báo hỏng** như máy tính (mục 13.2); phiếu thuộc nhóm của thiết bị nên Phòng HCQT lọc nhóm **HCQT** là thấy.

| Ai | Làm gì | Ở đâu (menu **Trang thiết bị**) |
|---|---|---|
| Nhân viên khoa (quyền `equipment.report`) | Xem thiết bị, phiếu, lịch kiểm định, bảo hiểm của khoa mình; **báo hỏng** (quét tem QR); nghiệm thu phiếu mình báo | **Dashboard**, **Tài sản**, **Sửa chữa**, **Bảo trì định kỳ**, **Kiểm định, bảo hiểm**, **Điều chuyển** |
| Trưởng khoa (quyền `equipment.approve`) | Như nhân viên khoa; nghiệm thu phiếu sửa chữa của khoa; lập phiếu điều chuyển tài sản của khoa, duyệt cấp **trưởng khoa đi** | như trên |
| Phòng quản lý thiết bị: vai trò **Phòng CNTT (thiết bị)**, **Phòng VT-TBYT (thiết bị y tế)** hoặc **Phòng HCQT (tài sản)** | Lập, sửa hồ sơ tài sản (cả nhập danh sách từ Excel), in tem; giao và xử lý phiếu sửa chữa; kế hoạch bảo trì; lịch kiểm định và ghi kết quả; đợt kiểm kê; duyệt cấp **phòng quản lý thiết bị**; lập, ghi giảm thanh lý; danh mục và tham số | mọi trang |
| Kỹ thuật viên: vai trò **Kỹ thuật viên CNTT**, **Kỹ thuật viên thiết bị y tế** hoặc **Nhân viên kỹ thuật HCQT** | Tiếp nhận, xử lý phiếu sửa chữa, phiếu bảo trì; ghi kết quả kiểm định, ghi gia hạn bảo hiểm; sửa cấu hình máy; quét kiểm kê; bàn giao điều chuyển; ghi nhận tháo ổ lưu trữ khi thanh lý | **Dashboard**, **Tài sản**, **Sửa chữa**, **Bảo trì định kỳ**, **Kiểm định, bảo hiểm**, **Điều chuyển**, **Kiểm kê**, **Thanh lý** |
| Lãnh đạo: vai trò **Lãnh đạo (trang thiết bị)** | Xem dashboard, thiết bị, phiếu toàn viện; duyệt điều chuyển giá trị lớn; duyệt thanh lý | **Dashboard**, **Điều chuyển**, **Thanh lý** và các trang xem |
| Phòng TCKT: vai trò **Phòng TCKT (tài sản)** | Xem thiết bị mọi khoa; nhập nguyên giá, số dư, tính và chốt **hao mòn tài sản cố định** (mục 13.11) | **Hao mòn tài sản**, **Dashboard**, **Tài sản** và các trang xem |

Quyền do quản trị gán ở *Vai trò và quyền* (mục 8.3), nhóm **Trang thiết bị**. Người dùng phải đặt đúng khoa: khoa chỉ thấy thiết bị, phiếu của khoa mình; phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo thấy mọi khoa và **Kho thiết bị**.

**Trạng thái tài sản:**

| Trạng thái | Ý nghĩa |
|---|---|
| **Trong kho** | Ở Kho thiết bị (hoặc khoa cất, chưa dùng) |
| **Đang sử dụng** | Đang dùng tại khoa |
| **Hỏng** | Hỏng, chưa sửa hoặc không sửa được |
| **Đang sửa chữa** | Có phiếu sửa chữa đang xử lý |
| **Chờ thanh lý** | Nằm trong hồ sơ thanh lý chưa xong |
| **Đã thanh lý** | Đã ghi giảm; không sửa, không điều chuyển được nữa |

Phòng quản lý thiết bị chỉ chọn được ba trạng thái đầu khi lập, sửa hồ sơ; ba trạng thái sau do phiếu sửa chữa, hồ sơ thanh lý tự đặt.

### 13.1. Tài sản, cấu hình, tem QR

Bấm **Trang thiết bị** → **Tài sản**: danh sách tài sản (khoa chỉ thấy của khoa mình), tìm theo mã, tên, serial, vị trí, người dùng, tên máy, IP; lọc theo khoa, kho, nhóm thiết bị (CNTT, Y tế, HCQT), loại, trạng thái. Cột **Loại** có nhãn nhóm **CNTT** (xanh dương), **Y tế** (xanh lá) hoặc **HCQT** (tím). Nhãn **Sắp hết bảo hành** hiện trước hạn bảo hành số ngày ở tham số (mục 13.7).

![Danh sách tài sản](huong-dan-su-dung/tb-01-tai-san.png)

*Hình 13.1. Danh sách tài sản trên máy thử (dữ liệu giả lập).*

- **Lập hồ sơ** (phòng quản lý thiết bị): tên, loại, hãng, model, serial, khoa sử dụng (để trống là **Kho thiết bị**), vị trí, người sử dụng, trạng thái, ngày mua, ngày đưa vào sử dụng, nguyên giá, nhà cung cấp, hạn bảo hành, số hợp đồng. Để trống **Mã tài sản** thì phần mềm tự sinh theo mẫu (ví dụ `PC-NOI-2026-00012`); mã không đổi sau khi lập.
- Mở một tài sản: thông tin, **Cấu hình máy** (tên máy, IP, MAC, CPU, RAM, ổ cứng, hệ điều hành, bản quyền, phần mềm, chi tiết cấu hình; phòng quản lý thiết bị và kỹ thuật viên sửa được, lấy tự động bằng công cụ: xem **Lấy cấu hình từ máy** bên dưới), các thẻ **Kiểm định, bảo hiểm** (mục 13.8), **Phiếu sửa chữa**, **Bảo trì định kỳ**, **Điều chuyển** và **Lý lịch thiết bị** (lập, sửa, đổi cấu hình, báo hỏng, sửa xong, bảo trì, kiểm định, kiểm kê, điều chuyển, thanh lý: ai, lúc nào). Thiết bị y tế chưa ghi cấu hình thì không hiện hộp **Cấu hình máy**.
- **In tem QR** (phòng quản lý thiết bị): ở danh sách, đánh dấu các tài sản rồi bấm **In tem QR** (ở hồ sơ cũng có nút **In tem QR**), in khổ A4, cắt dán lên máy. Mã QR mở hồ sơ thiết bị: bấm **Quét mã QR** ở danh sách rồi đưa tem vào camera, quét bằng camera điện thoại đã đăng nhập phần mềm, hoặc dùng máy quét 2D vào ô tìm kiếm.

![Hồ sơ tài sản](huong-dan-su-dung/tb-02-ho-so.png)

*Hình 13.2. Hồ sơ tài sản: thông tin, cấu hình, phiếu và lý lịch thiết bị (giả lập).*

**Xuất Excel** (ai xem được danh sách đều xuất được): chọn bộ lọc (tìm, khoa, loại, trạng thái) rồi bấm **Xuất Excel**. File có mọi tài sản theo bộ lọc (không chia trang), cùng cột với file mẫu nhập; trang thứ hai **Thông tin xuất** ghi người xuất, thời điểm, điều kiện lọc. Khoa chỉ xuất được thiết bị của khoa mình.

**Nhập danh sách từ Excel** (phòng quản lý thiết bị), dùng khi nhập sổ tài sản lần đầu hoặc nhận một lô máy mới:

1. Ở **Tài sản** bấm **Nhập Excel** → **Tải file mẫu**. Trang **Thiết bị** của file mẫu có dòng tiêu đề; trang **Hướng dẫn** ghi cách ghi từng cột, mã và tên các loại thiết bị, các khoa đang dùng, các trạng thái. File **Xuất Excel** cũng dùng làm mẫu được (xóa hoặc đổi **Mã tài sản** của các dòng đã có trên phần mềm).
2. Mỗi dòng ở trang **Thiết bị** là một tài sản mới. Bắt buộc **Tên tài sản** và **Loại thiết bị** (mã loại như `PC` hoặc tên loại). **Khoa sử dụng** ghi mã hoặc tên khoa, để trống là Kho thiết bị. **Trạng thái** để trống thì có khoa là Đang sử dụng, không có khoa là Trong kho. Ngày ghi `dd/mm/yyyy` (hoặc ô ngày của Excel). **Mã tài sản** để trống thì phần mềm tự sinh theo mẫu. Thêm, bỏ, đổi thứ tự cột đều được (phần mềm nhận cột theo tên). Tối đa 1.000 dòng mỗi lần, file `.xlsx` không quá 1 MB.
3. Bấm **Chọn file Excel**: phần mềm kiểm tra cả file. Có lỗi thì hiện bảng lỗi theo **Dòng** và **Cột** (ví dụ loại không có, số serial đã có ở tài sản khác, ngày sai) và **chưa nhập dòng nào**: sửa file rồi chọn lại.
4. File không lỗi: xem trước các tài sản (mã **Tự sinh** hoặc mã đã ghi, loại, khoa, trạng thái) rồi bấm **Nhập N thiết bị**. Lý lịch của mỗi tài sản ghi "Lập hồ sơ tài sản (nhập từ file Excel, dòng N)".

![Nhập Excel: file có lỗi](huong-dan-su-dung/tb-09-nhap-excel-loi.png)

*Hình 13.3. Nhập Excel: file có lỗi, phần mềm liệt kê lỗi theo dòng, cột và chưa nhập dòng nào (giả lập).*

![Nhập Excel: xem trước](huong-dan-su-dung/tb-10-nhap-excel.png)

*Hình 13.4. File hợp lệ: xem trước các tài sản rồi bấm Nhập (giả lập).*

**Lấy cấu hình từ máy** (phòng quản lý thiết bị, kỹ thuật viên; dùng cho máy tính Windows): ô **Chi tiết cấu hình** ghi được nhiều dòng (bo mạch chủ, khe RAM, ổ đĩa, card mạng…). Thay vì gõ tay, bấm **Lấy cấu hình từ máy** ở hộp **Cấu hình máy** của hồ sơ (hoặc phần **Cấu hình máy** khi lập hồ sơ):

1. Bấm **Tải công cụ** để tải file `lay-cau-hinh-may.ps1`, chép vào máy cần lấy cấu hình (USB hoặc thư mục dùng chung).
2. Trên máy đó, bấm chuột phải vào file → **Run with PowerShell**. Công cụ chỉ đọc thông tin phần cứng, hệ điều hành, mạng của máy; không sửa gì, không gửi gì qua mạng. Xong, công cụ chép kết quả vào Clipboard và lưu file `cau-hinh-<tên máy>.txt` trên Desktop.
3. Dán kết quả vào ô của hộp **Lấy cấu hình từ máy** (Ctrl+V; nếu mở phần mềm ở máy khác thì mở file `.txt`, chép toàn bộ nội dung). Phần mềm hiện các ô sẽ điền: tên máy, IP, MAC, CPU, RAM, ổ cứng, hệ điều hành, **Chi tiết cấu hình** (khi lập hồ sơ thêm hãng, model, số serial nếu ô đang trống).
4. Bấm **Điền vào hồ sơ**, xem lại rồi bấm **Lưu**. Lý lịch thiết bị ghi các ô đổi; riêng chi tiết cấu hình chỉ ghi "nhập mới", "cập nhật" hoặc "xóa".

![Lấy cấu hình từ máy](huong-dan-su-dung/tb-11-lay-cau-hinh.png)

*Hình 13.5. Dán kết quả của công cụ, xem trước các ô sẽ điền (giả lập).*

### 13.2. Báo hỏng và sửa chữa

**Báo hỏng** (nhân viên khoa): ở **Sửa chữa** bấm **Báo hỏng (quét tem)** rồi đưa mã QR trên tem vào camera, hoặc mở hồ sơ thiết bị bấm **Báo hỏng**. Ghi mô tả sự cố, mức ưu tiên, số điện thoại liên hệ, bấm **Gửi báo hỏng**. Phiếu có số `SC-năm-6 số`, thiết bị chuyển **Đang sửa chữa**. Mỗi thiết bị chỉ một phiếu chưa xong.

**Hạn xử lý** tính theo mức ưu tiên và **giờ làm việc** (mặc định Khẩn cấp 2 giờ, Cao 8, Trung bình 24, Thấp 72; 07:00–17:00 thứ Hai–thứ Bảy, trừ ngày nghỉ). Khoa trọng yếu (ví dụ Cấp cứu) hạn rút ngắn còn một nửa và tính cả ngoài giờ.

Các bước trên phiếu (nút hiện theo quyền):

1. **Tiếp nhận** (kỹ thuật viên nhận cho mình) hoặc **Giao kỹ thuật viên** (phòng quản lý thiết bị), chọn hình thức (bệnh viện tự sửa, bảo hành hãng, thuê ngoài), có thể đổi mức ưu tiên.
2. **Bắt đầu xử lý**. Chờ linh kiện hoặc gửi hãng thì bấm **Chờ linh kiện / gửi hãng**: đồng hồ hạn xử lý dừng, làm tiếp (**Làm tiếp**) thì hạn dời theo phần còn lại.
3. **Hoàn thành**: sửa được hay không, nhóm nguyên nhân, biện pháp khắc phục, giờ công, chi phí thuê ngoài. Sửa được thì thiết bị về trạng thái trước; không sửa được thì chuyển **Hỏng**.
4. **Nghiệm thu**: người báo hỏng hoặc trưởng khoa của thiết bị chấm 1–5 sao, ghi ý kiến (kỹ thuật viên không tự nghiệm thu). Chưa đạt thì **Không đồng ý nghiệm thu**, phiếu trả lại kỹ thuật viên. Khoa không phản hồi sau 3 ngày (tham số) thì phần mềm tự nghiệm thu.

Phiếu báo nhầm thì **Hủy phiếu** (ghi lý do). Trang **Sửa chữa** có các ô số liệu (đang mở, quá hạn, chờ nghiệm thu, hoàn thành 30 ngày và tỷ lệ đúng hạn), các nhóm **Còn việc**, **Quá hạn**, **Chờ nghiệm thu**…, ô lọc **Nhóm thiết bị**, xếp hạng 30 ngày theo khoa, nguyên nhân, kỹ thuật viên.

![Phiếu sửa chữa](huong-dan-su-dung/tb-03-phieu-sua-chua.png)

*Hình 13.6. Phiếu sửa chữa: thông tin, xử lý, nhật ký (giả lập).*

### 13.3. Bảo trì định kỳ

Phòng quản lý thiết bị lập **kế hoạch** ở **Bảo trì định kỳ** → thẻ **Kế hoạch**: tên, loại thiết bị (có thể chỉ một khoa), chu kỳ tháng (1 hằng tháng, 3 hằng quý, 12 hằng năm), kỳ đầu đến hạn, ngày kết thúc, sinh phiếu trước bấy nhiêu ngày, các **mục kiểm tra** (**Thêm mục**).

Đến kỳ, phần mềm tự sinh **phiếu bảo trì** `BT-năm-6 số` cho từng thiết bị đang sử dụng thuộc kế hoạch. Kỹ thuật viên mở phiếu, chọn **Đạt** hoặc **Không đạt** cho từng mục (ghi chú nếu cần), giờ công, bấm **Hoàn thành**. Có mục không đạt thì có thể lập ngay phiếu sửa chữa (thiết bị đang có phiếu sửa chữa chưa xong thì gắn phiếu đó). Không làm được kỳ này (máy cất kho, khoa nghỉ…) thì **Bỏ qua kỳ này**, ghi lý do. Ô **Tuân thủ 90 ngày** là tỷ lệ phiếu làm đúng hạn.

![Phiếu bảo trì](huong-dan-su-dung/tb-04-bao-tri.png)

*Hình 13.7. Phiếu bảo trì: các mục kiểm tra Đạt, Không đạt (giả lập).*

### 13.4. Kiểm kê

Ở **Kiểm kê** (phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo), phòng quản lý thiết bị bấm **Lập đợt kiểm kê**: tên đợt, các khoa, có Kho thiết bị không (không chọn gì là toàn viện). Lúc lập, phần mềm **chốt danh sách tài sản trên sổ**.

Tổ kiểm kê mở đợt, quét tem bằng camera (**Quét bằng camera**) hoặc máy quét 2D vào ô quét tem (gõ mã rồi bấm **Ghi nhận**), chọn **Nơi thấy** (mặc định đúng nơi trên sổ), **Tình trạng** (tốt, hỏng, không sử dụng), đánh dấu **Cần in lại tem** nếu tem mờ. Quét lại cùng tài sản thì cập nhật kết quả. Mã không có trong phần mềm thì bấm **Ghi tài sản thừa**, mô tả tài sản.

Phần mềm đối chiếu: **Khớp**, **Sai vị trí**, **Sai tình trạng**, **Thừa**, chưa kiểm; tiến độ theo khoa. Xong thì phòng quản lý thiết bị **Khóa sổ**: tài sản chưa thấy là **Thiếu**, kết quả ghi vào lý lịch từng thiết bị. **In biên bản** khổ A4 để các bên ký. Kết quả kiểm kê **không tự sửa** hồ sơ tài sản: phòng quản lý thiết bị sửa khoa, trạng thái hoặc làm điều chuyển, thanh lý theo biên bản. Trong lúc đợt còn mở, tài sản thuộc đợt không điều chuyển, thanh lý được.

![Đợt kiểm kê](huong-dan-su-dung/tb-05-kiem-ke.png)

*Hình 13.8. Đợt kiểm kê đang quét tem (giả lập).*

### 13.5. Điều chuyển

Ở **Điều chuyển**, phòng quản lý thiết bị (mọi tài sản) hoặc trưởng khoa (tài sản đang ở khoa mình) bấm **Lập phiếu điều chuyển**: **Nơi đi** (một khoa hoặc Kho thiết bị), các **Tài sản** ở nơi đó (gõ mã, tên để tìm), **Nơi đến**, **Vị trí mới**, **Người nhận**, **Lý do điều chuyển**, ngày dự kiến. Phiếu có số `DC-năm-6 số`.

Phiếu duyệt **lần lượt** (QĐ-02):

1. **Trưởng khoa đi**: khi tài sản ở một khoa và người lập không phải trưởng khoa đó (trưởng khoa tự lập phiếu thì bỏ qua cấp này).
2. **Phòng quản lý thiết bị**.
3. **Lãnh đạo**: khi tổng nguyên giá các tài sản **từ 30.000.000 đ** trở lên (tham số, mục 13.7).

**Người lập phiếu không tự duyệt**, mỗi người chỉ duyệt một cấp: phiếu do một cán bộ phòng quản lý thiết bị lập phải do người khác của phòng duyệt. Người đến lượt duyệt thấy phiếu ở nhóm **Chờ tôi duyệt** (kèm số phiếu), bấm **Duyệt** (ý kiến không bắt buộc) hoặc **Từ chối** (ghi lý do; từ chối là kết thúc phiếu, cần thì lập phiếu mới). Người lập hoặc phòng quản lý thiết bị **Hủy phiếu** khi chưa bàn giao.

Duyệt đủ thì kỹ thuật viên hoặc phòng quản lý thiết bị bấm **Bàn giao**, ghi tình trạng từng tài sản lúc giao: khoa, vị trí, người sử dụng của tài sản tự cập nhật theo phiếu (về kho thì Đang sử dụng chuyển Trong kho; từ kho ra khoa thì Trong kho chuyển Đang sử dụng), lý lịch thiết bị ghi điều chuyển. **In phiếu** (chưa bàn giao) hoặc **In biên bản bàn giao** khổ A4 để bên giao, bên nhận, phòng quản lý thiết bị ký.

Phần mềm **chặn** tài sản: đang nằm trong phiếu điều chuyển khác chưa xong; đang sửa chữa (chỉ điều chuyển về Kho thiết bị); thuộc đợt kiểm kê đang mở; chờ thanh lý hoặc đã thanh lý.

![Phiếu điều chuyển](huong-dan-su-dung/tb-06-dieu-chuyen.png)

*Hình 13.9. Phiếu điều chuyển chờ lãnh đạo duyệt: các cấp duyệt, tài sản, nhật ký. Trưởng khoa đi tự lập phiếu nên không có cấp trưởng khoa; máy thử đặt ngưỡng 10.000.000 đ (giả lập).*

### 13.6. Thanh lý

Ở **Thanh lý** (phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo):

1. Phòng quản lý thiết bị bấm **Lập hồ sơ thanh lý**, chọn tài sản (mọi khoa và kho), ghi lý do. Hồ sơ có số `TL-năm-6 số`, tài sản chuyển **Chờ thanh lý** (không điều chuyển, báo hỏng được). Tài sản đang có phiếu sửa chữa chưa xong, đang trong phiếu điều chuyển hoặc đợt kiểm kê đang mở thì chưa thanh lý được.
2. Thiết bị thuộc loại **có ổ lưu trữ** (máy tính, máy chủ…): kỹ thuật viên tháo ổ, bấm **Tháo ổ** ở dòng thiết bị, ghi **serial ổ**, người tháo, ngày tháo, nơi lưu (để trống là Kho thiết bị), xử lý **Lưu kho** hoặc **Hủy vật lý** (có ngày hủy và số biên bản) (QĐ-03).
3. Lãnh đạo bấm **Duyệt**, ghi **số quyết định**, **ngày quyết định**; hoặc **Không duyệt** (ghi lý do; tài sản về trạng thái trước).
4. Phòng quản lý thiết bị bấm **Ghi giảm**: hình thức (bán, tiêu hủy, chuyển giao, khác), ngày thực hiện, đơn vị mua hoặc tiếp nhận, giá trị thu về. Tài sản chuyển **Đã thanh lý**, phiếu bảo trì chưa làm của tài sản tự bỏ qua. Nút **Ghi giảm** bị khóa khi còn thiết bị có ổ lưu trữ chưa ghi nhận tháo ổ.

Phòng quản lý thiết bị **Hủy hồ sơ** khi chưa ghi giảm (tài sản về trạng thái trước). Thẻ **Ổ lưu trữ thu hồi** liệt kê các ổ đã tháo; ổ còn **Lưu kho** thì theo dõi đến khi hủy: mở hồ sơ, bấm **Ghi hủy ổ** ở dòng thiết bị (ghi được cả sau khi ghi giảm). **In hồ sơ** khổ A4 để ký.

![Hồ sơ thanh lý](huong-dan-su-dung/tb-07-thanh-ly.png)

*Hình 13.10. Hồ sơ thanh lý: tài sản, ghi nhận tháo ổ lưu trữ (giả lập).*

### 13.7. Danh mục và tham số (phòng quản lý thiết bị)

**Trang thiết bị** → **Danh mục và tham số**:

- Thẻ **Loại thiết bị**: mã loại (dùng trong mã tài sản tự sinh), tên, **nhóm** (**CNTT**, **Y tế** hoặc **HCQT**; loại có từ trước là CNTT, phòng quản lý sửa nhóm ở đây), **có ổ lưu trữ** (bắt buộc tháo ổ khi thanh lý), tuổi thọ, **cần theo dõi** (các lịch kiểm định, bảo hiểm mà thiết bị của loại phải có, xem dưới). Loại đã dùng thì không xóa, hết dùng thì ngưng. Thêm thiết bị y tế: thêm các loại nhóm **Y tế** (ví dụ `XQ` Máy X-quang, `MON` Monitor theo dõi, `MTH` Máy thở) rồi lập hồ sơ hoặc nhập Excel như thiết bị CNTT. Tài sản của Phòng HCQT: thêm các loại nhóm **HCQT** (ví dụ `DH` Điều hòa, `MPD` Máy phát điện, `TM` Thang máy, `OTO` Xe ô tô, `BAN` Bàn làm việc, `TU` Tủ hồ sơ), mỗi cái một hồ sơ, một tem QR (bàn ghế cùng loại cũng lập từng cái, nhập nhanh bằng Excel).
- Thẻ **Tham số tài sản**: mẫu mã tự sinh (`{LOAI}` mã loại, `{KHOA}` tên viết tắt khoa, trong kho là `KHO`, `{NAM}`, `{NAM2}`, `{STT:n}` số thứ tự n chữ số), tự sinh mã khi để trống, báo sắp hết bảo hành trước bao nhiêu ngày, **điều chuyển cần lãnh đạo duyệt từ tổng nguyên giá** (mặc định 30.000.000 đ; 0 là phiếu nào cũng cần), **nhắc kiểm định, bảo hiểm trước** bao nhiêu ngày (mặc định 30: lịch có hạn trong bấy nhiêu ngày tới là **Gần hạn**; 0 là chỉ nhắc từ ngày đến hạn), **báo đến hạn trước** bao nhiêu ngày (mặc định 7: lịch có hạn trong bấy nhiêu ngày tới, kể cả hôm nay, là **Đến hạn**, mức nhắc cao hơn; không được nhiều hơn số ngày nhắc trước; 0 là chỉ ngày hết hạn).
- Thẻ **Sửa chữa**: hạn xử lý theo mức ưu tiên, hệ số và cách tính cho khoa trọng yếu, giờ làm việc, thứ làm việc, dừng đồng hồ khi chờ linh kiện, số ngày tự nghiệm thu; danh sách **khoa trọng yếu**, **ngày nghỉ**.

**Cần theo dõi (kiểm định, bảo hiểm)** (quyết định 82): ở hộp **Thêm loại thiết bị** hoặc **Sửa** loại, đánh dấu các lịch mà mọi thiết bị thuộc loại này phải có: **Kiểm định**, **Hiệu chuẩn**, **Kiểm xạ**, **Bảo hiểm bắt buộc**, **Bảo hiểm tự nguyện**. Ví dụ máy X-quang: Kiểm định, Kiểm xạ; máy thở: Kiểm định; bơm tiêm điện, monitor theo dõi: Hiệu chuẩn; thang máy: Kiểm định; xe máy: Bảo hiểm bắt buộc; xe ô tô: Kiểm định (đăng kiểm), Bảo hiểm bắt buộc, Bảo hiểm tự nguyện. Loại không cần (máy tính, bàn ghế…) để trống.

- Chỉ lập được lịch loại đã đánh dấu (mục 13.8): khi **Thêm lịch**, ô chọn thiết bị chỉ có thiết bị thuộc loại cần lịch đó mà chưa có lịch.
- Thiết bị thuộc loại đã đánh dấu mà chưa có lịch hiện ở **Kiểm định, bảo hiểm** → **Chưa lập lịch** để phòng quản lý thiết bị lập.
- Bỏ đánh dấu: lịch đã lập vẫn theo dõi, nhắc như cũ (không cần nữa thì tạm ngưng ở hồ sơ thiết bị); chỉ không lập thêm được lịch loại đó, thiết bị không còn ở **Chưa lập lịch**.
- Cột **Cần theo dõi** của bảng loại thiết bị ghi các lịch đã đánh dấu (**Không cần** khi để trống); bấm biểu tượng lọc ở đầu cột để xem riêng các loại có lịch cần theo dõi.
- Máy đã dùng từ trước gói có quyết định 82: khi cài, phần mềm tự đánh dấu cho mỗi loại các lịch mà thiết bị của loại đó đang có (kể cả lịch tạm ngưng), nên lịch cũ và việc lập lịch như trước không bị ảnh hưởng. Phòng quản lý thiết bị rà lại cột **Cần theo dõi**, đánh dấu thêm loại còn thiếu.

![Thẻ Loại thiết bị](huong-dan-su-dung/tb-18-loai-thiet-bi.png)

*Hình 13.11. Thẻ Loại thiết bị, cột Cần theo dõi: xe ô tô cần kiểm định và hai loại bảo hiểm, máy X-quang cần kiểm định và kiểm xạ, máy tính không cần (giả lập).*

![Sửa loại thiết bị](huong-dan-su-dung/tb-19-sua-loai-thiet-bi.png)

*Hình 13.12. Sửa loại Bơm tiêm điện: đánh dấu Hiệu chuẩn ở Cần theo dõi (giả lập).*

![Tham số tài sản](huong-dan-su-dung/tb-08-tham-so.png)

*Hình 13.13. Tham số tài sản: nhắc kiểm định, bảo hiểm trước 30 ngày (Gần hạn), báo đến hạn trước 7 ngày (Đến hạn), ngưỡng lãnh đạo duyệt điều chuyển (giả lập).*

### 13.8. Kiểm định, hiệu chuẩn, kiểm xạ, bảo hiểm xe

Thiết bị phải kiểm định, hiệu chuẩn hoặc kiểm xạ định kỳ (nhất là thiết bị y tế; tài sản HCQT như thang máy, nồi hơi, bình chịu áp lực, xe ô tô) có **lịch** theo từng thiết bị: loại (**Kiểm định**, **Hiệu chuẩn**, **Kiểm xạ**; xe máy, xe ô tô còn có **Bảo hiểm bắt buộc**, **Bảo hiểm tự nguyện**, quyết định 77; mỗi thiết bị một lịch mỗi loại), chu kỳ (tháng), **hạn tiếp theo** (ngày hết hiệu lực của giấy chứng nhận đang có). Lịch chỉ lập cho thiết bị thuộc loại đã ghi **cần theo dõi** loại lịch đó ở **Danh mục và tham số** (mục 13.7, quyết định 82). Bấm **Trang thiết bị** → **Kiểm định, bảo hiểm**.

Phần mềm chia lịch đang theo dõi thành các mức theo hạn (quyết định 82); số ngày theo tham số ở mục 13.7:

| Mức (màu nhãn) | Khi nào | Việc cần làm |
|---|---|---|
| **Hết hạn** (đỏ) | Đã qua hạn mà chưa ghi lần mới | Kiểm định, mua bảo hiểm ngay, rồi ghi kết quả hoặc ghi gia hạn |
| **Đến hạn** (cam) | Hạn trong 7 ngày tới, kể cả hôm nay (tham số **Báo đến hạn trước**) | Liên hệ đơn vị kiểm định, công ty bảo hiểm, làm ngay trong tuần |
| **Gần hạn** (vàng) | Hạn trong 30 ngày tới (tham số **Nhắc kiểm định, bảo hiểm trước**) | Chuẩn bị, đặt lịch với đơn vị kiểm định, công ty bảo hiểm |
| **Không đạt** (đỏ) | Lần ghi gần nhất không đạt | Sửa rồi kiểm định lại |
| **Còn hạn** (xanh) | Hạn còn xa hơn số ngày nhắc trước | Không cần làm gì |

Lịch **Tạm ngưng** không bị nhắc.

- Ô số liệu: **Hết hạn**, **Đến hạn**, **Gần hạn**, **Không đạt**, **Chưa lập lịch** (thiết bị cần mà chưa có lịch), **Đang theo dõi** (lịch chưa tạm ngưng).
- Các mục **Cần xử lý** (hết hạn, đến hạn, gần hạn, không đạt; hạn sớm nhất trước), **Chưa lập lịch**, **Đang theo dõi**, **Tạm ngưng**, **Tất cả**; tìm theo mã, tên, serial, số giấy chứng nhận; lọc khoa, nhóm thiết bị, loại lịch.
- Trang **Tổng quan** của tài khoản có quyền phân hệ hiện dải nhắc khi có lịch hết hạn, đến hạn, gần hạn hoặc không đạt, ví dụ *Kiểm định, bảo hiểm thiết bị: 5 hết hạn, 1 đến hạn (trong 7 ngày tới), 5 gần hạn (trong 30 ngày tới), 1 không đạt, 2 chưa lập lịch.* Bấm **Xem danh sách** để mở trang này. Số lịch chưa lập chỉ nhắc tài khoản phòng quản lý thiết bị (người lập lịch). Khoa thấy lịch của thiết bị khoa mình.

![Kiểm định, hiệu chuẩn](huong-dan-su-dung/tb-12-kiem-dinh.png)

*Hình 13.14. Mục Cần xử lý: sáu ô số liệu; lịch hết hạn, không đạt (đỏ), đến hạn trong 7 ngày (cam), gần hạn (vàng), hạn sớm nhất trước (giả lập).*

**Chưa lập lịch**: thiết bị (chưa thanh lý) thuộc loại đã ghi cần theo dõi mà chưa có lịch loại đó, mỗi dòng một thiết bị và một lịch còn thiếu (cột **Cần lập lịch**), xếp theo mã thiết bị; lọc khoa, nhóm thiết bị, loại lịch, tìm theo mã, tên, serial. Phòng quản lý thiết bị bấm **Lập lịch** ở dòng: hộp **Thêm lịch** mở với thiết bị và loại lịch chọn sẵn, nhập chu kỳ và hạn theo giấy chứng nhận đang có (thiết bị mới: ngày phải kiểm định lần đầu). Khoa xem được thiết bị của khoa mình và báo phòng quản lý thiết bị lập lịch. Lịch tạm ngưng vẫn tính là đã lập.

![Chưa lập lịch](huong-dan-su-dung/tb-21-chua-lap-lich.png)

*Hình 13.15. Mục Chưa lập lịch: hai thiết bị thuộc loại cần hiệu chuẩn chưa có lịch, nút Lập lịch ở từng dòng (giả lập).*

**Thêm lịch** (phòng quản lý thiết bị): bấm **Thêm lịch**, chọn **Loại** trước rồi chọn một hoặc nhiều thiết bị ở ô **Thiết bị** (gõ mã, tên, serial để tìm): ô này chỉ có thiết bị thuộc loại đã ghi cần loại lịch đang chọn mà chưa có lịch đó (đổi loại thì chọn lại thiết bị). Nhập chu kỳ, hạn kiểm định tiếp theo (theo tem, giấy chứng nhận đang có), ghi chú. Phần mềm không lập trùng loại cho một thiết bị, không lập cho thiết bị đã thanh lý, không lập loại lịch mà loại thiết bị chưa ghi cần (báo mã loại cần đánh dấu ở **Danh mục và tham số**).

![Thêm lịch](huong-dan-su-dung/tb-20-them-lich.png)

*Hình 13.16. Thêm lịch: chọn Hiệu chuẩn, ô Thiết bị chỉ có thiết bị thuộc loại cần hiệu chuẩn mà chưa có lịch hiệu chuẩn (giả lập).*

Trên hồ sơ thiết bị, thẻ **Kiểm định, bảo hiểm** ghi các lịch mà loại thiết bị cần theo dõi. Thiếu lịch nào thì có khung vàng **Chưa lập lịch …**; phòng quản lý thiết bị bấm **Thêm lịch** ở thẻ (nút chỉ có khi còn thiếu lịch, chỉ chọn được loại còn thiếu). Loại chưa ghi cần lịch nào thì thẻ ghi *Loại thiết bị này chưa ghi cần kiểm định, bảo hiểm*.

![Thẻ Kiểm định, bảo hiểm trên hồ sơ thiết bị](huong-dan-su-dung/tb-22-ho-so-kiem-dinh.png)

*Hình 13.17. Hồ sơ bơm tiêm điện: loại thiết bị cần hiệu chuẩn, chưa lập lịch hiệu chuẩn (giả lập).*

Tài sản HCQT: đăng kiểm xe ô tô, kiểm định an toàn thang máy, nồi hơi, bình chịu áp lực đều chọn loại **Kiểm định**, hạn tiếp theo theo tem kiểm định hoặc giấy chứng nhận đăng kiểm. Việc bảo dưỡng định kỳ (vệ sinh điều hòa, chạy thử máy phát điện, kiểm tra bình chữa cháy) lập ở **Bảo trì định kỳ** (mục 13.3).

**Bảo hiểm xe máy, xe ô tô** (quyết định 77) dùng chung trang này:

- **Thêm lịch** (loại xe máy, xe ô tô đã ghi cần các loại bảo hiểm này, mục 13.7): chọn loại **Bảo hiểm bắt buộc** (trách nhiệm dân sự của chủ xe, xe nào cũng phải có) hoặc **Bảo hiểm tự nguyện** (vật chất xe, tai nạn người ngồi trên xe…), **thời hạn bảo hiểm** (tháng; thường 12, bảo hiểm bắt buộc xe máy có thể 24, 36), **ngày hết hạn bảo hiểm** theo giấy chứng nhận đang có. Chọn nhiều xe cùng lúc được nếu cùng thời hạn, cùng ngày hết hạn.
- **Ghi gia hạn** (thay cho Ghi kết quả) khi đã mua bảo hiểm mới: **ngày cấp giấy chứng nhận** (không sau hôm nay), **hiệu lực đến**, **công ty bảo hiểm**, **số giấy chứng nhận bảo hiểm**. Bảo hiểm không có Đạt, Không đạt. Mua gia hạn trước khi hết hạn thì phần mềm gợi ý hiệu lực nối tiếp hạn cũ (hạn cũ cộng thời hạn); sửa theo giấy chứng nhận.
- Phần mềm nhắc **gần hạn**, **đến hạn**, **hết hạn** như kiểm định (cùng tham số, ô số liệu, trang Tổng quan, Dashboard). Lọc **Loại lịch** để chỉ xem bảo hiểm, lọc **Nhóm thiết bị** HCQT để xem mọi hạn của Phòng HCQT (hình 13.21, 13.22 ở mục 13.10).

**Ghi kết quả** (phòng quản lý thiết bị, kỹ thuật viên), khi có giấy chứng nhận hoặc biên bản: bấm **Ghi kết quả** ở dòng lịch (hoặc ở thẻ trên hồ sơ thiết bị), ghi ngày kiểm định, **Đạt** hoặc **Không đạt**, **hiệu lực đến** (phần mềm gợi ý ngày kiểm định cộng chu kỳ, sửa theo giấy chứng nhận), đơn vị thực hiện, số giấy chứng nhận hoặc số tem, ghi chú.

- **Đạt**: hạn tiếp theo là ngày hiệu lực.
- **Không đạt**: lịch ở trạng thái **Không đạt** cho đến lần ghi đạt sau; ô **Chuyển thiết bị sang Hỏng** được chọn sẵn với thiết bị đang sử dụng hoặc trong kho (bỏ chọn nếu thiết bị vẫn dùng được trong lúc chờ xử lý).
- Ngày kiểm định không được sau hôm nay, không trước lần đã ghi gần nhất.

![Ghi kết quả kiểm định](huong-dan-su-dung/tb-13-ghi-ket-qua-kiem-dinh.png)

*Hình 13.18. Ghi kết quả theo giấy chứng nhận, hiệu lực gợi ý theo chu kỳ (giả lập).*

**Sửa lịch** (phòng quản lý thiết bị): đổi chu kỳ, hạn, ghi chú; **tạm ngưng theo dõi** khi thiết bị không dùng (cất kho dài ngày, gửi hãng) để không bị nhắc (lịch tạm ngưng vẫn tính là đã lập, thiết bị không hiện ở **Chưa lập lịch**), dùng lại thì bật theo dõi. Lịch lập nhầm (chưa ghi lần nào) thì **Xóa** được; lịch đã có kết quả thì giữ để tra lại. Mọi thao tác ghi vào lý lịch thiết bị (sự kiện **Kiểm định, bảo hiểm**) và nhật ký hệ thống.

### 13.9. Dashboard trang thiết bị

Bấm **Trang thiết bị** → **Dashboard** (mọi tài khoản có quyền phân hệ; khoa xem số liệu thiết bị của khoa mình, phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo xem toàn viện). Nút **Tất cả**, **CNTT**, **Y tế**, **HCQT** ở góc trên chọn nhóm thiết bị. Số liệu không tính thiết bị đã thanh lý.

- Bốn ô: **Thiết bị** (kèm tổng nguyên giá), **Sửa chữa đang mở** (số quá hạn, chờ nghiệm thu), **Kiểm định, bảo hiểm cần xử lý** (số lịch hết hạn, đến hạn, gần hạn, không đạt; có thiết bị cần mà chưa lập lịch thì ghi thêm số lịch chưa lập), **Bảo trì chưa làm** (số quá hạn).
- **Kiểm định, bảo hiểm cần xử lý**: 8 lịch có hạn sớm nhất; **Xem tất cả** mở trang Kiểm định, bảo hiểm.
- **Cần chú ý**: phiếu sửa chữa quá hạn, sửa xong chờ khoa nghiệm thu, kiểm định, bảo hiểm hết hạn, đến hạn, kiểm định không đạt, thiết bị cần kiểm định, bảo hiểm chưa lập lịch, bảo trì quá hạn, thiết bị hỏng chưa sửa, hết bảo hành trong số ngày ở tham số, đã quá tuổi thọ dự kiến của loại, chờ thanh lý. Bấm tên dòng (khi số lớn hơn 0) để mở danh sách đã lọc sẵn.
- **Sửa chữa 12 tháng gần đây**: số phiếu báo hỏng (theo tháng báo) và hoàn thành (theo tháng báo hoàn thành) từng tháng; di chuột lên cột để xem số.
- **Thiết bị** theo nhóm, trạng thái, loại, khoa (loại, khoa: 10 dòng nhiều nhất); bấm tên dòng mở danh sách tài sản đã lọc.

![Dashboard trang thiết bị](huong-dan-su-dung/tb-14-dashboard.png)

*Hình 13.19. Dashboard trang thiết bị, tất cả các nhóm: ô Kiểm định, bảo hiểm cần xử lý ghi số hết hạn, đến hạn, gần hạn, không đạt và số chưa lập lịch (giả lập).*

### 13.10. Tài sản, thiết bị của Phòng HCQT

Phòng Hành chính quản trị quản lý tài sản, thiết bị nhóm **HCQT** (điều hòa, máy phát điện, thang máy, xe ô tô, bàn ghế, tủ…) trên cùng các trang như thiết bị CNTT và thiết bị y tế (quyết định 76). Vai trò **Phòng HCQT (tài sản)** làm việc của phòng quản lý thiết bị, **Nhân viên kỹ thuật HCQT** làm việc của kỹ thuật viên (bảng đầu mục 13).

1. **Danh mục và tham số** → **Thêm loại thiết bị**: nhóm **HCQT**, ví dụ `DH` Điều hòa, `MPD` Máy phát điện, `TM` Thang máy, `OTO` Xe ô tô, `BAN` Bàn làm việc (không bật **Có ổ lưu trữ dữ liệu**). Ô **Cần theo dõi**: thang máy đánh dấu **Kiểm định**; xe máy **Bảo hiểm bắt buộc**; xe ô tô **Kiểm định** (đăng kiểm), **Bảo hiểm bắt buộc**, **Bảo hiểm tự nguyện** (nếu xe có mua).
2. **Tài sản** → **Lập hồ sơ** hoặc **Nhập Excel**, mỗi tài sản một hồ sơ, rồi **In tem QR** dán lên tài sản. Ô **Nhóm thiết bị** chọn **HCQT** để chỉ xem tài sản của phòng.
3. Khoa quét tem, bấm **Báo hỏng** khi điều hòa, thang máy… hỏng (mục 13.2); Phòng HCQT xem ở **Sửa chữa**, lọc nhóm **HCQT**, giao nhân viên kỹ thuật.
4. **Kiểm định, bảo hiểm**: đăng kiểm xe, kiểm định thang máy, nồi hơi, bình chịu áp lực; hạn **bảo hiểm bắt buộc**, **bảo hiểm tự nguyện** của xe máy, xe ô tô, bấm **Ghi gia hạn** khi mua bảo hiểm mới (mục 13.8). **Bảo trì định kỳ**: bảo dưỡng điều hòa, máy phát điện, bình chữa cháy (mục 13.3).
5. **Dashboard** bấm nút **HCQT** để xem số liệu của nhóm.

![Tài sản nhóm HCQT](huong-dan-su-dung/tb-15-tai-san-hcqt.png)

*Hình 13.20. Danh sách tài sản lọc nhóm HCQT, nhãn nhóm màu tím (giả lập).*

![Kiểm định, bảo hiểm nhóm HCQT](huong-dan-su-dung/tb-16-bao-hiem-xe.png)

*Hình 13.21. Trang Kiểm định, bảo hiểm lọc nhóm HCQT: đăng kiểm và bảo hiểm tự nguyện xe ô tô hết hạn, kiểm định thang máy gần hạn (giả lập).*

![Ghi gia hạn bảo hiểm](huong-dan-su-dung/tb-17-ghi-gia-han-bao-hiem.png)

*Hình 13.22. Ghi gia hạn bảo hiểm bắt buộc: mua trước khi hết hạn nên hiệu lực gợi ý nối tiếp hạn cũ (giả lập).*

### 13.11. Hao mòn tài sản cố định (Phòng TCKT)

Trang **Hao mòn tài sản** (menu **Trang thiết bị**) tính hao mòn tài sản cố định theo **Thông tư 141/2025/TT-BTC** của Bộ Tài chính (quyết định 91). Phần mềm chỉ tính **hao mòn** (ghi sổ mỗi năm một lần); **khấu hao** của tài sản dùng vào hoạt động kinh doanh, cho thuê, liên doanh chưa làm trên phần mềm.

| Ai | Làm gì |
|---|---|
| **Phòng TCKT**: vai trò **Phòng TCKT (tài sản)** (quyền `equipment.finance`) | Quản lý bộ quy định; gắn loại thiết bị với loại tài sản cố định; nhập nguyên giá, số dư đầu kỳ; ghi thay đổi nguyên giá; mỗi năm **Tính hao mòn**, **Chốt**; xuất Excel, in PDF. Xem được thiết bị của mọi khoa |
| Phòng quản lý thiết bị (CNTT, VT-TBYT, HCQT), lãnh đạo | Xem mọi số liệu hao mòn, xuất Excel, in PDF, in thẻ tài sản cố định; không sửa |
| Khoa | Không thấy trang này và không thấy thẻ **Hao mòn tài sản** trên hồ sơ |

**Tài sản cố định hay công cụ, dụng cụ.** Thiết bị có nguyên giá từ **10.000.000 đ** và thời gian sử dụng từ **1 năm** trở lên là **tài sản cố định**: tính hao mòn, vào sổ. Thiết bị dưới mức đó là **công cụ, dụng cụ**: vẫn quản lý ở trang Tài sản như mọi thiết bị (tem QR, sửa chữa, kiểm kê…), không tính hao mòn, không vào sổ tài sản cố định. Thiết bị dưới mức nhưng cần theo dõi như tài sản cố định thì Phòng TCKT đánh dấu **Tài sản cố định đặc thù** (có trên sổ, không tính hao mòn). Hai mức trên là tham số của bộ quy định, không cố định trong phần mềm.

**Cách tính của một năm:**

| Trường hợp | Hao mòn năm |
|---|---|
| Tài sản đưa vào dùng từ khi áp dụng bộ quy định | **Nguyên giá × tỷ lệ hao mòn** của loại tài sản |
| Tài sản đã dùng từ trước, loại tài sản đổi thời gian sử dụng | **Giá trị còn lại ÷ số năm sử dụng còn lại** (giá trị còn lại tại ngày 31/12 trước năm áp dụng; số năm còn lại = thời gian sử dụng mới − số năm đã dùng) |
| Năm cuối, hoặc đã hết thời gian sử dụng mà còn giá trị | Bằng **giá trị còn lại** (lũy kế không vượt nguyên giá) |
| Đã tính đủ hao mòn; tài sản đặc thù; hư hỏng chờ thanh lý; thanh lý trong năm | Không tính |
| Thiếu loại tài sản, năm bắt đầu hoặc thời gian sử dụng | Chưa tính được: phần mềm ghi rõ thiếu gì |

Số tiền làm tròn đến đồng. Nhãn màu dưới tên loại tài sản ở bảng **Từng tài sản** ghi trường hợp (cách tính) của từng tài sản.

**Làm lần đầu (Phòng TCKT), theo thứ tự:**

1. **Bộ quy định**: mở thẻ **Bộ quy định**. Phần mềm có sẵn bộ **Thông tư 141/2025/TT-BTC** áp dụng từ năm 2026 với danh mục loại tài sản theo Phụ lục I của thông tư và hai loại tài sản cố định vô hình (phần mềm, tài sản vô hình khác: 5 năm, 20%/năm theo quy định của Ủy ban nhân dân cấp tỉnh). Đối chiếu với văn bản đang áp dụng tại đơn vị; sai khác thì bấm **Sửa** từng loại hoặc **Nhập từ Excel**.
2. **Gắn loại thiết bị**: cũng ở thẻ **Bộ quy định**, bảng **Gắn loại thiết bị với loại tài sản cố định**: mỗi loại thiết bị (máy tính, máy in, máy thở, điều hòa…) chọn một loại tài sản cố định rồi bấm **Lưu phần gắn**. Loại thiết bị chưa gắn thì thiết bị thuộc loại đó chưa tính được hao mòn.

   ![Bộ quy định](huong-dan-su-dung/tb-24-bo-quy-dinh.png)

   *Hình 13.24. Thẻ Bộ quy định: thông số của bộ, danh mục loại tài sản cố định và bảng gắn loại thiết bị (giả lập).*

3. **Nguyên giá, số dư đầu kỳ**: thẻ **Nguyên giá, số dư đầu kỳ** → **Tải file số dư** (Excel, mỗi tài sản một dòng theo mã tài sản) → ghi **nguyên giá**, **năm bắt đầu tính hao mòn**, **hao mòn lũy kế** theo sổ kế toán → **Nhập từ Excel**, ô **Số dư tính đến 31/12 năm** ghi năm của số dư (ví dụ 2025) → chọn file. Phần mềm kiểm tra cả file, liệt kê lỗi theo dòng; không lỗi thì xem trước rồi bấm **Nhập**. Sửa một tài sản: bấm **Sửa** ở dòng đó. Nút **Chưa nhập số dư: …** lọc các tài sản chưa có số dư; công cụ, dụng cụ (dưới mức tài sản cố định) không cần nhập số dư nên có thể vẫn nằm trong số này.

   ![Nguyên giá, số dư đầu kỳ](huong-dan-su-dung/tb-25-so-du-dau-ky.png)

   *Hình 13.25. Thẻ Nguyên giá, số dư đầu kỳ (giả lập).*

   ![Nhập số dư từ Excel](huong-dan-su-dung/tb-26-nhap-so-du.png)

   *Hình 13.26. Nhập số dư từ Excel: file hợp lệ, xem trước rồi bấm Nhập (giả lập).*

4. **Tính hao mòn năm**: thẻ **Hao mòn năm**, chọn năm → xem số ước tính, xử lý các tài sản **Thiếu thông tin** → **Tính hao mòn năm** → xem lại → **Chốt**.

**Thẻ Hao mòn năm:**

- Chưa bấm tính, trang hiện **số ước tính** theo dữ liệu hiện tại (nhãn *Chưa tính: số ước tính*), dùng để xem trước trong năm.
- **Tính hao mòn năm …** lưu bảng tính của năm (nhãn *Đã tính, chưa chốt*); sửa hồ sơ xong bấm **Tính lại**. **Xóa kỳ tính** đưa năm về số ước tính.
- **Chốt** khóa số liệu của năm (nhãn *Đã chốt*): từ đó sửa hồ sơ tài sản, sửa bộ quy định không làm đổi số năm đã chốt. **Mở chốt** phải ghi lý do; lý do, người mở, thời điểm hiện ngay trên trang.
- Tính lần lượt từng năm: chốt năm trước rồi mới tính năm sau; năm chưa đến thì chưa tính được. Phần mềm ghi lý do khi chưa tính được.
- **Tổng hợp** theo nhóm tài sản hoặc theo khoa/phòng; bảng **Từng tài sản** lọc theo nhóm thiết bị, khoa/phòng, nhóm tài sản, cách tính.
- **Xuất Excel** (bảng tính hao mòn năm, cộng theo nhóm tài sản), **In PDF** (khổ ngang, có chỗ ký Người lập, Kế toán trưởng, Thủ trưởng đơn vị), **Sổ tài sản cố định** (Excel: nguyên giá đầu năm, tăng, giảm trong năm, hao mòn, giá trị còn lại).

![Hao mòn năm đã chốt](huong-dan-su-dung/tb-23-hao-mon-nam.png)

*Hình 13.23. Thẻ Hao mòn năm sau khi chốt: tổng hợp theo nhóm tài sản và bảng Từng tài sản, mỗi dòng ghi loại tài sản, thời gian sử dụng, cách tính (giả lập).*

**Thẻ Hao mòn tài sản trên hồ sơ tài sản** (trang *Tài sản* → mở một tài sản): phân loại, loại tài sản cố định, thời gian sử dụng, tỷ lệ, hao mòn năm nay, lũy kế, giá trị còn lại, hao mòn từng năm. Phòng TCKT có thêm:

- **Sửa thông tin kế toán**: nguyên giá theo sổ kế toán, năm bắt đầu tính hao mòn (trống: lấy năm đưa vào sử dụng), số dư đầu kỳ, **loại tài sản ghi riêng** cho tài sản này (trống: theo loại thiết bị), **thời gian sử dụng riêng** (dùng cho loại tài sản không quy định sẵn số năm), **Tài sản cố định đặc thù**.
- **Ghi thay đổi nguyên giá**: nâng cấp, tháo dỡ hoặc lắp thêm bộ phận, mất một phần, đánh giá lại…: ngày, lý do, số tiền tăng hoặc giảm, số chứng từ. Hao mòn tính lại từ năm của ngày thay đổi; năm đã chốt giữ nguyên. Lần ghi cuối cùng xóa được khi năm đó chưa chốt.
- **In thẻ tài sản cố định** (PDF): thông tin tài sản, các lần thay đổi nguyên giá, hao mòn từng năm.

![Thẻ Hao mòn tài sản trên hồ sơ](huong-dan-su-dung/tb-27-the-hao-mon.png)

*Hình 13.27. Thẻ Hao mòn tài sản trên hồ sơ một máy: nguyên giá tăng sau lần nâng cấp, hao mòn năm đã chốt (giả lập).*

**Thẻ Hết hao mòn, sắp hết thời gian sử dụng**: tài sản **đã tính đủ hao mòn mà còn dùng** và tài sản **sắp hết thời gian sử dụng**, để lập kế hoạch thay thế, thanh lý; lọc nhóm thiết bị, **Xuất Excel**. Hai số này cũng hiện ở thẻ **Cần chú ý** của Dashboard trang thiết bị.

![Hết hao mòn, sắp hết thời gian sử dụng](huong-dan-su-dung/tb-28-het-hao-mon.png)

*Hình 13.28. Thẻ Hết hao mòn, sắp hết thời gian sử dụng (giả lập).*

**Khi Nhà nước đổi quy định** (thông tư mới, đổi mức nguyên giá, đổi thời gian sử dụng, tỷ lệ):

1. Thẻ **Bộ quy định** → **Thêm bộ quy định**: tên, số văn bản, ngày có hiệu lực, **Áp dụng từ năm tài chính**, mức nguyên giá và thời gian sử dụng tối thiểu, cách tính với tài sản đang dùng dở; ô **Chép danh mục … từ** chọn bộ cũ để khỏi nhập lại.
2. Sửa các loại tài sản có thay đổi (hoặc **Nhập từ Excel**), xem lại bảng gắn loại thiết bị.
3. Từ năm áp dụng, phần mềm tính theo bộ mới; các năm trước vẫn tính và giữ số theo bộ cũ. Mỗi năm đã tính ghi rõ bộ quy định đã dùng.

![Thêm bộ quy định](huong-dan-su-dung/tb-29-them-bo-quy-dinh.png)

*Hình 13.29. Thêm bộ quy định mới khi Nhà nước đổi quy định; chép danh mục từ bộ cũ rồi sửa chỗ thay đổi (giả lập).*

Bộ quy định đã dùng để chốt một năm thì không sửa, không xóa được (muốn sửa phải mở chốt các năm đó), để số đã chốt luôn giải thích được.

---

<a id="nghi-phep"></a>

## 14. Nghỉ phép năm

Các mục nghỉ phép trong menu **Chấm công, nghỉ phép** (quyết định 78; từ quyết định 81a chung menu với chấm công, mục 15) thay cho Đơn xin nghỉ phép năm viết tay: mỗi lần nghỉ là một đơn, làm bằng tài khoản của chính người nghỉ, các cấp duyệt trên phần mềm; Phòng TCCB xuất đơn ra Excel đúng mẫu **ĐƠN XIN NGHỈ PHÉP NĂM** (13 cột, mỗi người một trang tính, ô ký ghi người quyết định và ngày) để in, lưu hồ sơ.

| Ai | Làm gì | Ở đâu (menu **Chấm công, nghỉ phép**) |
|---|---|---|
| Mọi nhân viên (quyền `leave.request`) | Xem số phép năm; làm đơn; rút đơn đang chờ; trình Giám đốc khi khoa không đồng ý; xuất đơn của mình | **Đơn nghỉ phép của tôi** |
| Ban phụ trách khoa/phòng (quyền `leave.approve`, vai trò **Trưởng khoa**) | Đồng ý hoặc không đồng ý đơn của nhân viên các khoa/phòng của mình | **Duyệt nghỉ phép** |
| Phòng Điều dưỡng (quyền `leave.nursing`, vai trò **Phòng Điều dưỡng**) | Ý kiến về đơn của điều dưỡng trưởng, kỹ thuật viên trưởng | **Duyệt nghỉ phép** |
| Phòng TCCB (vai trò **Phòng TCCB (nghỉ phép)**) | Xác nhận đơn (tham mưu với đơn trình Giám đốc); hồ sơ nhân viên; chốt số phép năm; xem, xuất đơn của mọi người; hủy đơn | **Duyệt nghỉ phép**, **Phép năm** |
| Giám đốc (vai trò **Giám đốc (nghỉ phép)**) | Phê duyệt đơn trình Giám đốc; xem đơn, phép năm toàn viện | **Duyệt nghỉ phép**, **Phép năm** |

**Các cấp duyệt** theo đối tượng ghi trong hồ sơ nhân viên (theo chú thích (*), (**) của mẫu):

| Đối tượng | Các cấp |
|---|---|
| Viên chức, người lao động | Ban phụ trách khoa/phòng → Phòng TCCB xác nhận |
| Điều dưỡng trưởng, kỹ thuật viên trưởng | Ban phụ trách khoa/phòng → Phòng Điều dưỡng → Phòng TCCB xác nhận. Phòng Điều dưỡng không đồng ý thì đơn sang Phòng TCCB tham mưu, trình Giám đốc quyết định |
| Lãnh đạo khoa/phòng | Phòng TCCB xác nhận → Giám đốc duyệt (kèm giấy ủy quyền như hiện nay) |
| Ban Giám đốc | Phòng TCCB xác nhận → Giám đốc duyệt |

Không đồng ý ở cấp nào cũng phải ghi lý do (ghi vào cột *Ghi chú lý do không đồng ý* của mẫu). Ban phụ trách khoa/phòng không đồng ý do yêu cầu công việc thì người làm đơn bấm **Trình Giám đốc** (một lần): Phòng TCCB ghi ý kiến tham mưu, Giám đốc quyết định. Người làm đơn không tự duyệt đơn của mình.

### 14.1. Làm đơn nghỉ phép (nhân viên)

1. Bấm **Chấm công, nghỉ phép → Đơn nghỉ phép của tôi**. Bốn ô đầu trang: **Số phép năm** (tạm tính theo hồ sơ hoặc Phòng TCCB đã chốt), **Đã nghỉ** (đơn đã duyệt), **Đang chờ duyệt**, **Còn lại**; dưới là hồ sơ (mã nhân viên, vị trí, chức vụ, ngày vào làm, đối tượng) và các đơn trong năm.
2. Bấm **Làm đơn nghỉ phép**, chọn **Từ ngày**, **Đến ngày**. Phần mềm gợi ý **Tổng số ngày nghỉ** là số ngày thứ Hai đến thứ Sáu; người làm theo ca sửa lại theo lịch của mình, nghỉ nửa ngày ghi **0,5**. Ghi **Lý do nghỉ phép**, bấm **Gửi đơn**.
3. Đơn trùng ngày với đơn đang chờ hoặc đã duyệt thì phần mềm báo, không gửi được. Nghỉ qua năm mới thì làm hai đơn (mỗi năm một đơn). Số ngày vượt số phép còn có thể xin thì phần mềm cảnh báo, đơn vẫn gửi được; Phòng TCCB xem xét khi xác nhận.
4. Mở đơn để xem các cấp duyệt, ý kiến, nhật ký. Đơn đang chờ: bấm **Hủy đơn** để rút. Đơn đã duyệt mà chưa đến ngày nghỉ: **Hủy đơn** kèm lý do; đã đến ngày nghỉ thì nhờ Phòng TCCB hủy. Khoa không đồng ý: bấm **Trình Giám đốc** nếu cần.
5. Bấm **Xuất đơn (Excel)** để tải Đơn xin nghỉ phép năm của mình theo mẫu.

![Đơn nghỉ phép của tôi](huong-dan-su-dung/nl-01-don-cua-toi.png)

*Hình 14.1. Đơn nghỉ phép của tôi: số phép năm Phòng TCCB đã chốt, đã nghỉ, đang chờ, còn lại; hồ sơ; các đơn trong năm (giả lập).*

![Làm đơn nghỉ phép](huong-dan-su-dung/nl-02-lam-don.png)

*Hình 14.2. Làm đơn: chọn ngày thì phần mềm gợi ý số ngày thứ Hai đến thứ Sáu, ghi số phép còn có thể xin (giả lập).*

### 14.2. Duyệt đơn (các cấp)

1. Bấm **Chấm công, nghỉ phép → Duyệt nghỉ phép**. Nhóm **Chờ tôi quyết định** chỉ có đơn đang chờ đúng cấp của bạn (Ban phụ trách khoa/phòng: đơn của khoa/phòng mình; Phòng Điều dưỡng: đơn của điều dưỡng trưởng, kỹ thuật viên trưởng; Phòng TCCB; Giám đốc). Nhóm **Tất cả đơn** có mọi đơn bạn được xem, lọc theo năm, trạng thái, khoa/phòng (Phòng TCCB, Giám đốc), tìm theo số đơn, họ tên, lý do.
2. Bấm số đơn để mở. Phần **Số phép năm** cho biết số phép, đã nghỉ, còn lại của người làm đơn trong năm.
3. Bấm nút quyết định của cấp mình: **Đồng ý** / **Không đồng ý** (Ban phụ trách khoa/phòng, Phòng Điều dưỡng), **Xác nhận** / **Không xác nhận** (Phòng TCCB), **Phê duyệt** / **Không phê duyệt** (Giám đốc). Không đồng ý phải ghi lý do.
4. Phòng TCCB hủy được đơn đang chờ hoặc đã duyệt (ví dụ không nghỉ nữa), ghi lý do.

![Duyệt nghỉ phép](huong-dan-su-dung/nl-03-duyet-nghi-phep.png)

*Hình 14.3. Duyệt nghỉ phép của Ban phụ trách khoa/phòng: đơn chờ quyết định (giả lập).*

![Chi tiết đơn nghỉ phép](huong-dan-su-dung/nl-04-chi-tiet-don.png)

*Hình 14.4. Đơn đang chờ khoa/phòng duyệt: nút Đồng ý, Không đồng ý; số phép của người làm đơn; các cấp duyệt; nhật ký (giả lập).*

### 14.3. Hồ sơ nhân viên, số phép năm, xuất đơn (Phòng TCCB)

1. Bấm **Chấm công, nghỉ phép → Phép năm**, chọn năm. Danh sách có mọi tài khoản đang sử dụng có quyền làm đơn nghỉ phép, kèm số phép (tạm tính hoặc đã chốt), đã nghỉ, đang chờ, còn lại. Lọc theo khoa/phòng, tìm theo họ tên, tài khoản, mã nhân viên.
2. Bấm **Hồ sơ** để ghi **Mã nhân viên** (không trùng), **Vị trí**, **Chức vụ**, **Ngày vào làm** (in lên đơn), **Số ngày phép năm cơ bản** (12 ngày; 14, 16 ngày với công việc nặng nhọc, độc hại, nguy hiểm) và **Đối tượng duyệt nghỉ phép**. Đơn đang chờ giữ đối tượng lúc làm đơn; đơn làm sau theo hồ sơ mới.
3. **Số phép tạm tính** = số ngày phép cơ bản + 1 ngày cho mỗi đủ 5 năm làm việc (tính đến 31/12); năm vào làm tính theo số tháng làm việc (vào làm từ ngày 15 trở về trước được tính cả tháng), làm tròn 0,5 lên 1 ngày. Bấm **Số phép** để chốt số khác (cộng phép năm trước chuyển sang, trừ nghỉ không lương dài…) kèm ghi chú; để trống thì dùng lại số tạm tính.
4. Tích chọn nhân viên (tối đa 100 người mỗi lần), bấm **Xuất đơn (Excel)**: mỗi người một trang tính theo mẫu, tên đơn vị lấy từ *Cấu hình hệ thống*, ít nhất 24 dòng đơn (dòng trống để ghi tay), mỗi đơn (trừ đơn đã hủy) một dòng, ô ký ghi người quyết định và ngày, cột ghi chú ghi lý do không đồng ý và cấp đang chờ; in khổ A4 ngang, dòng tiêu đề bảng lặp lại ở mỗi trang. Giám đốc cũng xem và xuất được.

![Phép năm](huong-dan-su-dung/nl-05-phep-nam.png)

*Hình 14.5. Phép năm của Phòng TCCB: hồ sơ, số phép tạm tính hoặc đã chốt, đã nghỉ, còn lại; chọn người để xuất đơn (giả lập).*

![Hồ sơ nhân viên](huong-dan-su-dung/nl-06-ho-so-nhan-vien.png)

*Hình 14.6. Hồ sơ nhân viên: mã nhân viên, vị trí, chức vụ, ngày vào làm, số ngày phép cơ bản, đối tượng duyệt (giả lập).*

---

<a id="cham-cong"></a>

## 15. Chấm công

Menu **Chấm công, nghỉ phép** (quyết định 81a) thay bảng chấm công Excel khoa/phòng gửi Phòng TCCB hằng tháng: người chấm công của khoa ghi công từng nửa ngày trên phần mềm; nhân viên tự xem và xác nhận công của mình; Phòng TCCB duyệt và xuất Excel đúng mẫu bảng chấm công (trang **Bảng chấm công** như trang Link của mẫu, trang **Ký hiệu**). Các mục nghỉ phép (mục 14) chung menu này.

| Ai | Làm gì | Ở đâu (menu **Chấm công, nghỉ phép**) |
|---|---|---|
| Mọi nhân viên (quyền `attendance.self`) | Điểm danh vào/ra trên điện thoại, xem công của mình, xác nhận công hằng ngày, giải trình đi trễ, về sớm, đề nghị sửa công | **Điểm danh**, **Công của tôi** |
| Người chấm công khoa/phòng (quyền `attendance.department`; vai trò **Người chấm công khoa/phòng**, **Trưởng khoa**) | Tạo bảng chấm công của tháng, ghi ô, thêm bớt nhân viên, duyệt đề nghị sửa công và giải trình của người khác trong khoa (không tự duyệt của mình), theo dõi xác nhận công và điểm danh (Dashboard của khoa), gửi Phòng TCCB, xuất Excel của khoa | **Bảng chấm công**, **Theo dõi điểm danh** |
| Phòng TCCB (quyền `attendance.manage`; vai trò **Phòng TCCB (chấm công)**) | Xem bảng của mọi khoa, duyệt hoặc trả lại; duyệt giải trình, đề nghị sửa công của người chấm công khoa/phòng và Trưởng khoa; xuất Excel toàn viện; danh mục ký hiệu, ngày lễ, kỳ chấm công; cơ sở và giờ làm việc, thứ Bảy của khoa/phòng, người được miễn điểm danh, ngày áp dụng điểm danh, duyệt điện thoại | **Bảng chấm công**, **Tổng hợp chấm công**, **Danh mục chấm công**, **Theo dõi điểm danh** (Dashboard toàn viện), **Cài đặt điểm danh** |
| Ban Giám đốc (quyền `attendance.overview`; vai trò **Ban Giám đốc (chấm công)**) | Xem Dashboard điểm danh toàn viện và từng khoa/phòng (chỉ xem; không xem bảng chấm công, không duyệt giải trình) | **Theo dõi điểm danh** (mục 15.7) |
| Màn hình điểm danh tại khoa (quyền `attendance.station`; vai trò **Màn hình điểm danh**) | Hiện mã QR điểm danh của khoa/phòng, đổi mỗi 30 giây | Tự mở màn hình mã QR khi đăng nhập |
| Trưởng khoa, người lập lịch trực khoa/phòng (quyền `duty.plan`; vai trò **Trưởng khoa**, **Người lập lịch trực khoa/phòng**) | Lập lịch trực tháng của khoa/phòng mình, gửi Phòng KHTH duyệt, in lịch của khoa (mục 15.9) | **Lịch trực** |
| Phòng KHTH (quyền `duty.approve`; vai trò **Phòng KHTH (lịch trực)**) | Duyệt hoặc trả lại lịch trực các khoa; lập, duyệt lịch trực toàn viện; duyệt đổi trực; in lịch trực toàn viện trình Giám đốc ký, xuất Excel (mục 15.9) | **Lịch trực** |
| Trưởng khoa/phòng (quyền `overtime.approve`; vai trò **Trưởng khoa**) | Duyệt đề nghị làm thêm giờ của nhân viên khoa/phòng mình; người chấm công, Trưởng khoa lập đề nghị (mục 15.10) | **Làm thêm giờ** |
| Ban Giám đốc (quyền `overtime.director`; vai trò **Ban Giám đốc (chấm công)**) | Duyệt làm thêm giờ của Trưởng khoa/phòng; xem, in bảng tổng hợp làm thêm giờ mọi khoa/phòng (mục 15.10) | **Làm thêm giờ** |
| Phòng TCCB (quyền `attendance.manage`); Ban Giám đốc (quyền `attendance.overview`) chỉ xem | Lập, chốt bảng thu nhập tăng thêm (trang TH1, TH2) từ bảng chấm công đã duyệt, xuất Excel, in PDF (mục 15.11) | **Thu nhập tăng thêm** |

Quy ước chung:

- **Kỳ chấm công**: tháng 10 là từ 21/09 đến 20/10 (như mẫu); Phòng TCCB đổi ngày bắt đầu kỳ ở mục 15.4.
- Mỗi ngày hai ô: **S** (sáng), **C** (chiều). Ô chưa ghi: ngày thường **X**, ngày lễ **L**, thứ Bảy, Chủ nhật để trống (khoa/phòng làm thứ Bảy thì sáng thứ Bảy hoặc cả ngày thứ Bảy cũng là ngày làm việc, mục 15.8).
- **Điểm danh vào/ra** (quyết định 81b, mục 15.5–15.8): từ ngày Phòng TCCB chọn, ô ngày làm việc của người không được miễn điểm danh tính theo điểm danh: có điểm danh vào và ra thì **X**, không điểm danh thì để trống; ngày chưa đến để trống. Ô người chấm công ghi và ngày nghỉ phép vẫn ưu tiên như trước.
- Ngày **nghỉ phép năm đã duyệt** (mục 14): ô là **P** và **khóa**, không chấm công, không đề nghị sửa được. Đơn có nửa ngày lẻ (ví dụ 1,5 ngày): đơn không ghi buổi nên nửa ngày lẻ là P buổi sáng, không khóa (người chấm công đổi buổi được).
- **Ký hiệu trực tự đổi theo ngày**: ghi **T** vào thứ Bảy, Chủ nhật thành **T1**, vào ngày lễ thành **T2** (tương tự N, Đ, HC).
- **Lịch trực đã duyệt** (quyết định 81c, mục 15.9) tự điền vào bảng chấm công: ngày có ký hiệu trên lịch thì cả hai ô sáng, chiều là ký hiệu đó (thay X, L hoặc ô theo điểm danh). Ô người chấm công ghi tay và ngày nghỉ phép đã duyệt vẫn ưu tiên; người chấm công sửa ô như trước.
- **Trạng thái bảng**: *Khoa đang chấm* → *Đã gửi Phòng TCCB* (khoa chỉ xem) → *Phòng TCCB đã duyệt* (khóa, giữ số liệu lúc duyệt). Phòng TCCB **trả lại khoa** kèm lý do thì khoa sửa và gửi lại.

### 15.1. Công của tôi (nhân viên)

1. Bấm **Chấm công, nghỉ phép → Công của tôi**. Trang mở tháng chấm công đang chạy; chọn tháng khác ở góc phải.
2. Dòng đầu ghi kỳ chấm công, khoa/phòng chính, tình trạng bảng chấm công của khoa (khoa chưa tạo bảng thì đang hiện công mặc định). Bốn ô: **Ngày công hưởng lương**, **Ngày công trực**, **Nghỉ phép, việc riêng có lương**, **Ngày chưa xác nhận**.
3. Bảng **Công từng ngày** có ký hiệu buổi sáng, buổi chiều (rê chuột lên ký hiệu để xem nội dung). Ngày có công (hôm nay hoặc đã qua) cần **xác nhận**: xem đúng thì bấm **Xác nhận**. Hạn xác nhận là hết ngày làm việc tiếp theo (công thứ Sáu hạn đến hết thứ Hai, không tính ngày lễ); quá hạn vẫn xác nhận được nhưng ghi **Xác nhận muộn**. Ngày nghỉ phép đã duyệt không cần xác nhận.
4. Công chưa đúng: bấm **Đề nghị sửa** ở ngày đó, chọn buổi (sáng, chiều, cả ngày), ký hiệu đúng, ghi lý do, bấm **Gửi đề nghị**. Người chấm công của khoa duyệt thì ô được ghi lại; không duyệt thì có lý do ở bảng **Đề nghị sửa công của tôi**. Đề nghị còn chờ: bấm **Hủy** để rút.

![Công của tôi](huong-dan-su-dung/cc-01-cong-cua-toi.png)

*Hình 15.1. Công của tôi: kỳ chấm công, tình trạng bảng chấm công của khoa, bốn ô tổng; công từng ngày với tình trạng xác nhận (đã xác nhận, xác nhận muộn, quá hạn, chưa xác nhận); trực T vào thứ Bảy thành T1 (giả lập).*

![Đề nghị sửa công](huong-dan-su-dung/cc-02-de-nghi-sua.png)

*Hình 15.2. Đề nghị sửa công: chọn buổi, ký hiệu đúng, ghi lý do. Phía sau: ngày nghỉ phép đã duyệt là P, không có nút xác nhận, đề nghị sửa (giả lập).*

### 15.2. Bảng chấm công của khoa (người chấm công)

1. Bấm **Chấm công, nghỉ phép → Bảng chấm công**, chọn tháng và khoa/phòng. Khoa chưa có bảng tháng này: bấm **Tạo bảng chấm công**. Bảng có sẵn nhân viên có khoa/phòng chính là khoa này: mọi tài khoản đang sử dụng, kể cả tài khoản có vai trò **Quản trị hệ thống**; trừ tài khoản chỉ dùng cho màn hình (kiosk, màn hình theo dõi KQNC, màn hình điểm danh, màn hình phòng họp). Ô điền sẵn X, L, P như trên.
2. **Ghi công**: bấm ô để chọn (bấm ô khác để chọn ô khác; giữ **Shift** rồi bấm để chọn cả vùng), chọn ký hiệu ở ô **Ký hiệu ghi vào ô đã chọn**, bấm **Ghi ký hiệu**. **Để trống** xóa trắng ô; **Về mặc định** bỏ ô đã ghi (trở lại X, L hoặc trống). Ô người chấm công đã ghi in đậm; ô ngày nghỉ phép có ổ khóa, không chọn được. Mỗi lần ghi, phần mềm kiểm tra mọi ô: có ô sai ký hiệu thì không ghi ô nào và báo ô sai.
3. **Nhân viên trên bảng**: mũi tên lên, xuống ở cột cuối đổi thứ tự dòng (như thứ tự trên bảng giấy); thùng rác bỏ người khỏi bảng (ô đã ghi vẫn giữ nếu thêm lại); **Cập nhật nhân viên của khoa** thêm người mới vào khoa (người đã bỏ ra không tự thêm lại); **Thêm nhân viên** tìm theo họ tên, tên đăng nhập (mọi khoa) để thêm người khoa khác làm việc ở khoa, hoặc thêm lại người đã bỏ.
4. Cột **Xác nhận công**: số ngày nhân viên đã xác nhận (số ngày muộn trong ngoặc) và số ngày chưa xác nhận tính đến hôm nay; rê chuột để xem chi tiết.
5. **Đề nghị sửa công chờ duyệt** (dưới bảng, gồm đề nghị của mọi tháng): bấm **Duyệt** (ghi chú không bắt buộc) thì ký hiệu đề nghị ghi vào bảng (phần mềm kiểm tra lại danh mục và ngày nghỉ phép lúc duyệt); **Không duyệt** phải ghi lý do. Chỉ duyệt được khi bảng còn ở khoa (chưa gửi hoặc đã được trả lại). Không ai duyệt được đề nghị của chính mình: dòng đề nghị của bạn không có nút, chỉ ghi *Của bạn: người chấm công khác, Trưởng khoa hoặc Phòng TCCB duyệt.* Người chấm công khác, Trưởng khoa của khoa hoặc Phòng TCCB duyệt đề nghị đó.
   Đề nghị ghi vào bảng chấm công **của kỳ chứa ngày đề nghị** (kỳ 21 → 20): ngày 12/10 vào bảng tháng 10 (21/09–20/10), ngày 26/10 vào bảng **tháng 11** (21/10–20/11). Bấm **Duyệt** mà phần mềm báo lỗi thì câu báo ghi rõ người, khoa/phòng, tháng và kỳ của bảng; làm theo câu báo:
   - *Chưa có bảng chấm công tháng …*: chọn đúng tháng đó ở góc phải, bấm **Tạo bảng chấm công**, rồi bấm **Duyệt** lại.
   - *… không có trên bảng chấm công tháng …*: mở bảng tháng đó, bấm **Thêm nhân viên** (ngay dưới bảng), gõ ít nhất 2 ký tự của họ tên hoặc tên đăng nhập, chọn người đó, bấm **Thêm**, rồi bấm **Duyệt** lại. Người đó không làm ở khoa/phòng trong kỳ này thì bấm **Không duyệt**, ghi lý do.
   - *Không ghi được vào bảng chấm công tháng … vì bảng đã gửi Phòng TCCB hoặc đã duyệt*: nhờ Phòng TCCB bấm **Trả lại khoa** (mục 15.3), rồi bấm **Duyệt** lại; không sửa nữa thì bấm **Không duyệt**, ghi lý do.
6. Chấm xong tháng: bấm **Gửi Phòng TCCB**. Sau khi gửi, khoa chỉ xem. Phòng TCCB trả lại thì trang ghi lý do, khoa sửa rồi gửi lại.
7. **Xuất Excel**: tải bảng của khoa theo mẫu (mục 15.3) để in, ký.

![Bảng chấm công của khoa](huong-dan-su-dung/cc-03-bang-cham-cong.png)

*Hình 15.3. Bảng chấm công của khoa: đã chọn 8 ô ngày 30/11 (bốn người, hai buổi), chọn ký hiệu rồi bấm Ghi ký hiệu; ô người chấm công đã ghi in đậm (T1 thứ Bảy, N1 Chủ nhật); đề nghị sửa công chờ duyệt ở dưới bảng (giả lập).*

### 15.3. Tổng hợp, duyệt và xuất Excel (Phòng TCCB)

1. Bấm **Chấm công, nghỉ phép → Tổng hợp chấm công**, chọn tháng. Bốn ô đếm số khoa **chưa tạo bảng**, **đang chấm**, **chờ duyệt**, **đã duyệt**; bảng các khoa/phòng ghi trạng thái, số nhân viên, lúc gửi, lúc duyệt, lý do trả lại.
2. Bấm tên khoa để mở bảng: **Duyệt** (bảng khóa, giữ số liệu lúc duyệt) hoặc **Trả lại khoa** kèm lý do (trả lại được cả bảng đã duyệt). Phòng TCCB xem, không ghi ô của khoa.
3. **Xuất Excel toàn viện**: mỗi khoa có bảng là một khối, khoa sau sang trang in mới (ở trang Bảng chấm công, nút **Xuất Excel** tải riêng khoa đang xem).
4. File Excel theo mẫu bảng chấm công của Phòng TCCB:
   - trang **Bảng chấm công**: tên đơn vị (lấy từ *Cấu hình hệ thống*), tên khoa, tháng ở ô **B4**, năm ở **B5**, tiêu đề **BẢNG CHẤM CÔNG THÁNG … NĂM …**, mỗi ngày của kỳ hai cột S, C (ngày, thứ), nhân viên từ dòng 10; cuối tuần, ngày lễ tô nền xám;
   - **14 cột tổng** (BK…BX khi kỳ 30 ngày, tự dời khi kỳ 28, 29, 31 ngày) là công thức **COUNTIF** đếm ký hiệu như mẫu (mỗi ô nửa ngày nên chia 2), mở file là có số; **B1**, **BL** tính vào nghỉ bù; **T16** tính vào trực ca 1, 2; **ĐH** tính vào hưởng lương thời gian và phụ cấp độc hại;
   - cuối mỗi khối có chỗ ký **Người chấm công**, **Trưởng khoa/phòng**; in A3 ngang vừa một trang theo chiều ngang;
   - trang **Ký hiệu**: ký hiệu, nội dung, cột tổng được tính vào.

![Tổng hợp chấm công](huong-dan-su-dung/cc-04-tong-hop.png)

*Hình 15.4. Tổng hợp chấm công của Phòng TCCB: số khoa chưa tạo bảng, đang chấm, chờ duyệt, đã duyệt; bấm tên khoa để mở bảng (giả lập).*

![File Excel bảng chấm công](huong-dan-su-dung/cc-05-file-excel.png)

*Hình 15.5. File Excel bảng chấm công của một khoa: phía trên là đầu bảng và các ngày đầu kỳ, phía dưới là các cột tổng (công thức COUNTIF, mở file là có số) (giả lập).*

### 15.4. Danh mục chấm công (Phòng TCCB)

1. Bấm **Chấm công, nghỉ phép → Danh mục chấm công**.
2. Thẻ **Ký hiệu**: có sẵn 33 ký hiệu theo bảng ký hiệu của bệnh viện. **Thêm ký hiệu** hoặc **Sửa**: nội dung, cột tổng được tính vào (quyết định công thức trong file Excel), độc hại, nhóm biến thể theo ngày (mã gốc T, N, Đ, HC và loại ngày), thứ tự, đang dùng. Mã không đổi được sau khi thêm. Ký hiệu ngưng dùng không ghi vào ô mới, ô cũ giữ nguyên. Ký hiệu thuộc cột *Đi học không làm việc*, *Nghỉ việc riêng không lương*, *Nghỉ hưởng BHXH* có thêm ô **Mức hưởng thu nhập tăng thêm khi nghỉ cả kỳ (%)**: người nghỉ ký hiệu đó trọn kỳ hưởng mức này và không trừ ngày (mục 15.11); để trống thì trừ ngày như thường.
3. Thẻ **Ngày lễ**: chọn năm, **Thêm ngày lễ** (ngày, tên), xóa ngày khai nhầm. Ngày lễ: ô mặc định L, ký hiệu trực đổi sang biến thể ngày lễ, hạn xác nhận công không tính ngày lễ.
4. Thẻ **Kỳ chấm công**: ngày bắt đầu kỳ (1–28), mặc định 21; 1 là tháng dương lịch. Đổi kỳ chỉ áp dụng cho bảng tạo sau.

![Danh mục chấm công](huong-dan-su-dung/cc-06-danh-muc.png)

*Hình 15.6. Danh mục chấm công, thẻ Ký hiệu: nội dung, cột tổng được tính vào, biến thể theo ngày (N ngày thường, N1 cuối tuần, N2 ngày lễ), thứ tự, trạng thái (giả lập).*

### 15.5. Điểm danh trên điện thoại (nhân viên)

Mỗi ngày làm việc điểm danh **hai lần**: vào buổi sáng, ra buổi chiều. Điều kiện để điểm danh được: điện thoại **đang dùng Wi-Fi của bệnh viện** và **đúng điện thoại đã đăng ký**, đã được Phòng TCCB duyệt (chống điểm danh hộ). Người không có điện thoại thông minh dùng máy chấm công (làm sau, khi có thông tin máy).

**Đăng ký điện thoại (làm một lần)**

1. Bật Wi-Fi của bệnh viện trên điện thoại (tắt 4G nếu cần). Mở phần mềm bằng trình duyệt của điện thoại (Chrome, Safari…) hoặc bằng biểu tượng đã cài trên màn hình chính (mục 1.8), đăng nhập tài khoản của mình. **iPhone:** nếu định dùng biểu tượng trên màn hình chính thì cài biểu tượng trước rồi đăng ký trong đó; đăng ký trong Safari thì biểu tượng trên màn hình chính phải đăng ký lại.
2. Bấm **Chấm công, nghỉ phép → Điểm danh**. Ở phần **Điện thoại điểm danh**, tên điện thoại có gợi ý sẵn (ví dụ *Android · Chrome*), sửa nếu muốn, bấm **Đăng ký điện thoại này**.
3. Trạng thái là *Chờ Phòng TCCB duyệt*. Phòng TCCB duyệt xong (mục 15.8) thì trạng thái là *Đã duyệt*, nút điểm danh bấm được.

<img src="huong-dan-su-dung/cc-07-dang-ky-dien-thoai.png" alt="Trang Điểm danh trên điện thoại chưa đăng ký: dùng mạng của bệnh viện, nút Đăng ký điện thoại này" width="300">

Lưu ý: mỗi người **một điện thoại**, mỗi điện thoại **một người**. Đổi điện thoại hoặc đổi trình duyệt thì đăng ký lại và chờ duyệt; điện thoại cũ hết hiệu lực khi điện thoại mới được duyệt. Không dùng chế độ ẩn danh, không xóa dữ liệu trình duyệt (mất khóa điểm danh thì phải đăng ký lại). Mất điện thoại: bấm **Gỡ điện thoại này khỏi điểm danh** trên điện thoại mới sau khi đăng ký, hoặc báo Phòng TCCB gỡ.

**Điểm danh**

1. Cách 1, **quét mã QR** trên màn hình điểm danh đặt tại khoa (mục 15.6): trên trang **Điểm danh** bấm **Quét mã QR tại khoa**, đưa mã vào khung. Hoặc mở camera của điện thoại quét mã: mã mở trang Điểm danh và điểm danh luôn (phải mở bằng đúng trình duyệt đã đăng ký). Nơi quét mã được ghi lại. Camera của điện thoại không nhận mã (một số điện thoại đời cũ đọc kém mã có logo ở giữa) thì dùng nút **Quét mã QR tại khoa**.
2. Cách 2, bấm nút **Điểm danh** trên trang (không cần quét mã).
3. Phần mềm báo *Đã điểm danh lúc …*. Bấm lại trong vòng 1 phút không ghi thêm lần nào.
4. Không điểm danh được thì trang ghi lý do: chưa dùng Wi-Fi của bệnh viện, điện thoại chưa đăng ký hoặc đang chờ duyệt, điện thoại đang mở trang không phải điện thoại đã đăng ký, mã QR đã hết hạn (quét lại mã đang hiện).

<img src="huong-dan-su-dung/cc-10-diem-danh.png" alt="Đã điểm danh bằng mã QR tại khoa: giờ vào, giờ ra hôm nay và các lần điểm danh" width="300">

**Cách tính công từ điểm danh**

- Giờ vào là lần điểm danh **đầu tiên** trong ngày, giờ ra là lần **cuối cùng**. Giờ làm việc theo **cơ sở của khoa/phòng chính** (ví dụ Cơ sở 1: sáng 7:30–11:30, chiều 13:30–17:00), thứ Bảy theo khoa/phòng (giờ như ngày thường).
- Một buổi được tính công (**X**) khi vào trước giờ kết thúc buổi và ra sau giờ bắt đầu buổi. Ví dụ vào 12:00, ra 17:00: chỉ buổi chiều có X.
- **Đi trễ, về sớm** quá số phút cho phép của cơ sở (ví dụ 5 phút): vẫn tính công nhưng **phải giải trình**. Trang Điểm danh (và trang Công của tôi) có nút **Giải trình đi trễ** / **Giải trình về sớm**: ghi lý do, bấm **Gửi giải trình**. Người chấm công của khoa chấp nhận hoặc không chấp nhận (kèm lý do); cuối tháng bảng chấm công đếm số lần chưa được chấp nhận. Không ai tự duyệt giải trình của mình: giải trình của người chấm công, Trưởng khoa do người chấm công khác, Trưởng khoa của khoa hoặc Phòng TCCB duyệt.
- **Quên điểm danh** (cả ngày chỉ một lần) hoặc **không điểm danh**: ngày đó chưa tính công (ô trống). Vào **Công của tôi**, bấm **Đề nghị sửa** ở ngày đó, chọn ký hiệu đúng (ví dụ X), ghi lý do; người chấm công duyệt thì ô được ghi.
- Ngày nghỉ phép năm đã duyệt vẫn là **P**; trực (T, N, Đ…), công tác (CT), đi học (H)… người chấm công ghi như trước. Người **được miễn điểm danh** (Phòng TCCB đánh dấu) không cần điểm danh, ngày làm việc tự là X.
- Trang **Công của tôi** có thêm cột **Vào – ra** và **Điểm danh** (tình trạng: đủ giờ vào, ra; thiếu giờ ra; thiếu giờ vào; không điểm danh; trễ, sớm và giải trình). Ngày người chấm công đã ghi ký hiệu khác (nghỉ bù, trực, công tác…) hoặc đã sửa công thì không báo thiếu điểm danh.

![Công của tôi theo điểm danh: giờ vào – ra, đi trễ, về sớm, thiếu giờ ra](huong-dan-su-dung/cc-11-cong-cua-toi-diem-danh.png)

<img src="huong-dan-su-dung/cc-12-giai-trinh.png" alt="Hộp Giải trình đi trễ" width="420">

### 15.6. Màn hình mã QR tại khoa

1. Quản trị tạo tài khoản cho màn hình (máy tính bảng, TV có trình duyệt) đặt tại khoa: **Quản trị → Người dùng → Thêm người dùng**, vai trò **Màn hình điểm danh**, khoa/phòng chính là khoa đặt màn hình. Tài khoản này không có trên bảng chấm công, không xem được dữ liệu nào khác. Không gán thêm vai trò khác cho tài khoản màn hình: tài khoản có thêm vai trò khác được tính là nhân viên và có tên trên bảng chấm công.
2. Trên màn hình, mở phần mềm và đăng nhập tài khoản đó: phần mềm tự mở **màn hình mã QR** toàn màn hình (tên khoa, giờ, mã QR, *Mã đổi sau … giây*). Mã QR nằm trong khung thẻ **ĐIỂM DANH** (mẫu bệnh viện chọn, quyết định 84), ở giữa mã là **logo bệnh viện** tải lên ở **Cấu hình hệ thống** (mục 8); chưa có logo thì là dấu chữ thập trắng trên nền xanh ngọc như ảnh dưới. Mã dùng mức sửa lỗi cao nhất nên có logo vẫn quét được.
3. Mã đổi mỗi 30 giây và chỉ nhận trong 2 phút sau khi đổi: chụp mã gửi cho người ở nơi khác thì mã đã hết hạn. **Mỗi mã chỉ dùng được một lần** (quyết định 94): người đầu tiên quét được ghi điểm danh, khoảng 1 giây sau màn hình hiện mã mới; người quét lại mã đã dùng (kể cả ảnh chụp mã) nhận *Mã QR này đã được dùng để điểm danh: quét mã mới đang hiện trên màn hình điểm danh*. Đông người thì lần lượt quét, mỗi người chờ mã mới khoảng 1 giây. Điện thoại quét mã vẫn phải dùng Wi-Fi của bệnh viện và đúng điện thoại đã đăng ký.
4. Màn hình mất mạng thì báo *Mất kết nối với máy chủ*; có mạng lại thì tự hiện mã mới. Để màn hình luôn sáng, cắm điện. Thoát tài khoản: nút **Thoát tài khoản màn hình** ở cuối màn hình.

![Màn hình mã QR điểm danh tại khoa trên máy tính bảng](huong-dan-su-dung/cc-09-man-hinh-qr.png)

### 15.7. Theo dõi điểm danh: Dashboard, bảng điểm danh và giải trình

Người xem: người chấm công, Trưởng khoa (các khoa/phòng của tài khoản); Phòng TCCB (toàn viện và mọi khoa/phòng); Ban Giám đốc có vai trò **Ban Giám đốc (chấm công)** (toàn viện và mọi khoa/phòng, chỉ xem số liệu).

1. Bấm **Chấm công, nghỉ phép → Theo dõi điểm danh**. Trang có hai thẻ: **Dashboard** (mở sẵn) và **Bảng điểm danh**. Ban Giám đốc chỉ có Dashboard, không xem bảng điểm danh và giải trình.
2. Ô **Khoa/Phòng** góc phải trên: người chấm công, Trưởng khoa mở sẵn khoa/phòng chính của tài khoản và chọn được các khoa/phòng của tài khoản; Phòng TCCB, Ban Giám đốc mở sẵn **Toàn viện** và chọn được từng khoa/phòng. Ô ngày bên cạnh mở sẵn hôm nay, chọn được ngày đã qua, không chọn được ngày tương lai. Hai thẻ dùng chung khoa/phòng và ngày; thẻ **Bảng điểm danh** luôn xem một khoa/phòng (đang chọn Toàn viện thì mở khoa/phòng chính của tài khoản, không có thì khoa/phòng đầu danh sách).

**Thẻ Dashboard** (quyết định 89):

3. Dòng đầu ghi khoa/phòng (hoặc **Toàn viện**) và ngày. Xem hôm nay: *Tự cập nhật mỗi 15 giây · Cập nhật lúc …*, số liệu và nhật ký tự làm mới, không cần tải lại trang. Xem ngày đã qua: *Ngày đã qua, không tự cập nhật*.
4. Bảy ô số liệu, tính theo **khoa/phòng chính** của nhân viên:
   - **Phải điểm danh**: nhân viên có ngày làm việc, trừ người được miễn điểm danh; Chủ nhật, ngày lễ, thứ Bảy khoa/phòng không làm thì không ai phải điểm danh. Dòng nhỏ ghi tổng số nhân viên.
   - **Đã vào**: có ít nhất một lượt điểm danh trong ngày. **Đi trễ**, **Về sớm**: trong số đã vào, trễ hoặc sớm quá số phút cho phép (mục 15.8).
   - **Vắng có lý do**: không điểm danh và buổi phải làm nào cũng có lý do: **đơn nghỉ phép đã duyệt**, **lịch trực đã duyệt** (trực, nghỉ bù…) hoặc **ký hiệu người chấm công ghi** trên bảng chấm công (ốm, công tác, học…; ký hiệu làm việc như X không phải lý do vắng). Người vắng có lý do không tính là chưa điểm danh.
   - **Chưa điểm danh**: phải điểm danh mà chưa có lượt nào, không có lý do vắng. Dòng nhỏ ghi số người **chưa đến giờ làm** (ví dụ người chỉ làm buổi chiều, xem lúc 9 giờ sáng).
   - **Tỉ lệ có mặt** = Đã vào ÷ (Phải điểm danh − Vắng có lý do).
5. Hai biểu đồ 7 ngày đến ngày đang xem: **Tỉ lệ có mặt**; số người **Đi trễ**, **Về sớm**. Ngày không ai phải điểm danh không có số. Rê chuột lên điểm để xem chi tiết; bấm **Xem bảng** để đọc số từng ngày.
6. Xem **Toàn viện**: bảng **Các khoa/phòng** ghi phải điểm danh, đã vào, đi trễ, về sớm, chưa điểm danh (kèm số người chưa đến giờ), vắng có lý do, % có mặt; bấm tiêu đề cột để sắp xếp. **Bấm tên khoa/phòng** để xem chi tiết khoa đó; bấm **Xem toàn viện** để quay lại.
7. Xem một khoa/phòng: nhân viên theo nhóm **Chưa điểm danh**, **Đi trễ**, **Về sớm**, **Vắng có lý do** (ghi lý do, ví dụ *Cả ngày: Phép năm (đơn nghỉ phép)*, *Sáng: Công tác (người chấm công ghi)*), **Đã vào**, **Không phải điểm danh**. Bấm một ô số liệu để chỉ xem nhóm đó; bấm lại ô đó, ô **Phải điểm danh** hoặc **Xem tất cả** để xem lại mọi nhóm.
8. **Giải trình chờ duyệt** (người chấm công, Trưởng khoa, Phòng TCCB): duyệt ngay trên Dashboard như ở thẻ Bảng điểm danh (bước 11). Xem một khoa/phòng thì có giải trình của nhân viên khoa/phòng đó; xem toàn viện thì có giải trình mình được duyệt.
9. **Nhật ký điểm danh**: mọi lượt điểm danh trong ngày, **mới nhất ở trên**: giờ, nhân viên (xem toàn viện thì thêm khoa/phòng chính), **Vào** hoặc **Ra** (lượt đầu tiên trong ngày là Vào), nơi điểm danh (*Quét mã QR tại* khoa/phòng nào, hoặc *Bấm trên điện thoại*), **Trễ … phút** ở lượt vào, **Sớm … phút** ở lượt ra cuối khi quá số phút cho phép. Trang hiện 300 lượt mới nhất (ghi tổng số lượt của ngày).

![Dashboard điểm danh của khoa: ô số liệu, xu hướng 7 ngày, nhân viên theo nhóm](huong-dan-su-dung/cc-18-dashboard-khoa.png)

![Dashboard điểm danh toàn viện (tài khoản Ban Giám đốc, chỉ có thẻ Dashboard): bảng các khoa/phòng và nhật ký điểm danh](huong-dan-su-dung/cc-19-dashboard-toan-vien.png)

Phòng TCCB chưa chọn ngày áp dụng điểm danh, hoặc ngày đang xem trước ngày áp dụng: Dashboard vẫn tính theo các lượt điểm danh đã ghi và ghi rõ số liệu chỉ để theo dõi (bảng chấm công ngày đó không tính theo điểm danh).

**Thẻ Bảng điểm danh:**

10. Bảng ghi từng nhân viên có khoa/phòng chính là khoa này, kể cả tài khoản có vai trò **Quản trị hệ thống**; không có tài khoản chỉ dùng cho màn hình. Người khoa khác được thêm vào bảng chấm công của khoa (nút **Thêm nhân viên**) có tên ở trang này khi chọn khoa/phòng chính của người đó. Mỗi dòng có giờ vào – ra, tình trạng (*Chưa điểm danh*, *Chưa đến giờ làm*, *Vắng có lý do*, *Trong ngày*, *Đủ giờ vào, ra*, *Thiếu giờ ra*, *Không điểm danh*, *Miễn điểm danh*…), số phút trễ, sớm (chữ đỏ là quá số phút cho phép) và trạng thái giải trình, các lần điểm danh (giờ, quét mã QR tại khoa nào hay bấm trên điện thoại). Người không điểm danh mà vắng có lý do (quyết định 90) ghi *Vắng có lý do* kèm lý do như Dashboard: nghỉ phép (đơn nghỉ phép đã duyệt), trực, nghỉ bù (lịch trực đã duyệt), ký hiệu người chấm công ghi trên bảng chấm công (ví dụ *Sáng: Nghỉ ốm (người chấm công ghi)*); chỉ vắng một buổi có lý do thì vẫn ghi lý do của buổi đó. Trước giờ làm của buổi đầu tiên ghi *Chưa đến giờ làm*.
11. **Giải trình chờ duyệt** (dưới bảng): bấm **Chấp nhận** (ghi chú không bắt buộc) hoặc **Không chấp nhận** (phải ghi lý do). Người duyệt:
   - Giải trình của nhân viên: người chấm công, Trưởng khoa của khoa/phòng chính của nhân viên.
   - Giải trình của người chấm công, Trưởng khoa: người chấm công khác, Trưởng khoa của khoa/phòng đó, hoặc Phòng TCCB. Khoa chỉ có một người chấm công vẫn có người duyệt.
   - Không ai duyệt được giải trình của chính mình: dòng của bạn không có nút, chỉ ghi *Của bạn: người chấm công khác, Trưởng khoa hoặc Phòng TCCB duyệt.*

![Thẻ Bảng điểm danh: điểm danh trong ngày của khoa, người vắng có lý do ghi lý do, giải trình chờ duyệt](huong-dan-su-dung/cc-13-theo-doi-diem-danh.png)

12. Trên **Bảng chấm công** của khoa, ô tính theo điểm danh có gạch chân chấm (rê chuột: *theo điểm danh*); cột **Điểm danh** ghi số lần trễ, sớm chưa được chấp nhận giải trình và số ngày thiếu điểm danh chưa sửa công (rê chuột xem chi tiết). Ghi ký hiệu vào ô (CT, H, T…) vẫn thay ô theo điểm danh như trước.

![Bảng chấm công theo điểm danh: ô X gạch chân là theo điểm danh, ô trống là thiếu điểm danh](huong-dan-su-dung/cc-14-bang-cham-cong-diem-danh.png)

![Cột Điểm danh cuối bảng chấm công: số lần trễ, sớm chưa được chấp nhận, số ngày thiếu](huong-dan-su-dung/cc-15-cot-diem-danh.png)

### 15.8. Cài đặt điểm danh (Phòng TCCB)

Bấm **Chấm công, nghỉ phép → Cài đặt điểm danh**:

1. Thẻ **Duyệt điện thoại**: danh sách điện thoại chờ duyệt (nhân viên, khoa/phòng, tên điện thoại, lúc đăng ký, mạng). Bấm **Duyệt**; nghi đăng ký hộ (một máy cho nhiều người, tên máy lạ) thì **Không duyệt** kèm lý do. Lọc **Đã duyệt** để **Gỡ** điện thoại của người mất máy, nghỉ việc. Duyệt điện thoại mới thì điện thoại cũ của người đó tự hết hiệu lực.

   ![Cài đặt điểm danh, thẻ Duyệt điện thoại](huong-dan-su-dung/cc-08-duyet-dien-thoai.png)
2. Thẻ **Ngày áp dụng**: chọn ngày bắt đầu tính công theo điểm danh (hôm nay hoặc ngày sau), bấm **Lưu**. Trước ngày này bảng chấm công điền sẵn như trước; nhân viên vẫn đăng ký điện thoại và điểm danh để làm quen. Để trống rồi Lưu là thôi tính công theo điểm danh. Thẻ báo nếu quản trị chưa khai báo dải mạng Wi-Fi của bệnh viện (**Quản trị → Cấu hình hệ thống**, thẻ **Truy cập từ ngoài bệnh viện**, mục 8.8): chưa khai báo thì chưa ai điểm danh được.
3. Thẻ **Cơ sở, giờ làm việc**: có sẵn **Cơ sở 1** (sáng 7:30–11:30, chiều 13:30–17:00, cho phép đi trễ, về sớm 5 phút). Bấm **Thêm cơ sở** để khai báo cơ sở 2 với giờ riêng; **Sửa** để đổi tên, giờ, số phút cho phép. Không xóa được cơ sở đang có khoa/phòng.

   ![Sửa giờ làm việc của cơ sở 2](huong-dan-su-dung/cc-16-co-so-gio-lam-viec.png)
4. Thẻ **Khoa/phòng**: chọn **Cơ sở** của từng khoa/phòng (chưa chọn thì dùng cơ sở đầu danh mục) và **Thứ Bảy**: không làm, làm sáng thứ Bảy, làm cả ngày thứ Bảy. Lưu ngay khi chọn.

   ![Khoa/phòng theo cơ sở và thứ Bảy](huong-dan-su-dung/cc-17-khoa-phong.png)
5. Thẻ **Miễn điểm danh**: **Thêm người được miễn** (tìm theo họ tên, ghi chú không bắt buộc); **Bỏ miễn** khi không còn miễn.

<a id="lich-truc"></a>

### 15.9. Lịch trực

Bấm **Chấm công, nghỉ phép → Lịch trực** (quyết định 81c). Lịch trực tháng của khoa/phòng do trưởng khoa hoặc người được giao lập trên phần mềm, gửi Phòng Kế hoạch tổng hợp (KHTH) duyệt; lịch đã duyệt tự điền vào bảng chấm công; đổi trực qua phần mềm. Phòng KHTH lập thêm lịch trực toàn viện (trực lãnh đạo…) và in lịch trực toàn viện trình Giám đốc ký.

| Ai | Làm gì |
|---|---|
| Trưởng khoa, người lập lịch trực khoa/phòng (quyền `duty.plan`) | Lập lịch trực tháng của khoa/phòng mình, gửi Phòng KHTH, in lịch của khoa |
| Phòng KHTH (quyền `duty.approve`) | Xem lịch mọi khoa/phòng, duyệt hoặc trả lại kèm lý do; lập, duyệt lịch trực toàn viện; duyệt đổi trực; in, xuất lịch trực toàn viện |
| Mọi nhân viên (quyền `attendance.self`) | Xem lịch trực đã duyệt của khoa/phòng mình và lịch trực toàn viện; xem lịch trực của tôi; đề nghị đổi trực, trả lời đề nghị đổi trực |

Quy ước:

- Lịch trực theo **tháng dương lịch** (ngày 1 đến hết tháng), không theo kỳ chấm công.
- Mỗi người mỗi ngày **một ký hiệu cả ngày**: ký hiệu trực (**T**, **N**, **Đ**, **HC**, **T16**) hoặc nghỉ bù (**B**, **B1**, **BL**) lấy từ danh mục ký hiệu chấm công (mục 15.4). Ký hiệu trực tự đổi theo ngày như bảng chấm công: ghi **T** vào thứ Bảy, Chủ nhật thành **T1**, vào ngày lễ thành **T2**.
- **Trạng thái lịch của khoa**: *Khoa đang lập* → *Đã gửi Phòng KHTH* (khoa chỉ xem) → *Phòng KHTH đã duyệt*. Phòng KHTH **trả lại khoa** kèm lý do (trả lại được cả lịch đã duyệt) thì khoa sửa rồi gửi lại. Lịch trực toàn viện: *Phòng KHTH đang lập* → *Phòng KHTH đã duyệt*, không qua bước gửi.
- Nhân viên chỉ thấy lịch **đã duyệt**. Lịch đã duyệt tự điền vào bảng chấm công (mục 15.2): ô điền từ lịch trực in nghiêng màu xanh ngọc, rê chuột thấy *theo lịch trực*. Lịch bị trả lại thì thôi điền cho đến khi được duyệt lại.
- Một người không trực hai lịch cùng một ngày: ô trùng ngày với lịch khác đã duyệt (ví dụ người đó đã có trên lịch trực lãnh đạo) tô đỏ, Phòng KHTH chỉ duyệt được lịch khi hết ô trùng.

**Lập lịch trực của khoa (trưởng khoa, người lập lịch trực)**

1. Thẻ **Lịch trực** mở lịch của khoa/phòng chính của tài khoản; chọn tháng ở góc phải, chọn khoa/phòng khác ở ô **Lịch trực**.
2. Khoa chưa có lịch tháng này: bấm **Lập lịch trực**. Lịch có sẵn nhân viên có khoa/phòng chính là khoa này.
3. **Xếp lịch**: bấm ô để chọn (giữ **Shift** rồi bấm ô khác để chọn cả vùng; giữ **Ctrl**, máy Mac là **Cmd**, rồi bấm để chọn thêm hoặc bỏ từng ô), chọn ký hiệu ở ô **Ký hiệu ghi vào ô đã chọn**, bấm **Ghi ký hiệu**. **Xóa ô** để trống các ô đã chọn. Cột **Ngày trực**, **Nghỉ bù** đếm theo từng người. Mỗi lần ghi, phần mềm kiểm tra mọi ô: có ô sai ký hiệu thì không ghi ô nào và báo ô sai. Màn hình rộng 1366 px: bấm nút thu gọn menu (bên trái thanh trên cùng) để thấy trọn tháng; màn hình từ khoảng 1536 px thấy trọn tháng cả khi mở menu; màn hình nhỏ hơn kéo thanh cuộn ngang dưới bảng (cột Stt, Họ tên đứng yên).
4. **Điền ca xoay vòng** (ví dụ trực ngày, trực đêm rồi nghỉ bù: N → Đ → B1): chọn các ô (ví dụ cả tháng của ba người), gõ mẫu vào ô **Mẫu ca xoay vòng** (ví dụ `N, Đ, B1`; dấu `-` là ngày để trống), bấm **Điền xoay vòng**. Mỗi người bắt đầu mẫu từ ô chọn đầu tiên của mình. Chọn **Người sau lệch một ngày** thì người thứ hai bắt đầu từ Đ, người thứ ba từ B1: ngày nào cũng đủ N, Đ, B1.

   ![Lập lịch trực tháng của khoa: chọn ô của ba điều dưỡng, gõ mẫu ca xoay vòng](huong-dan-su-dung/lt-01-xep-lich.png)

   *Hình 15.7. Lập lịch trực tháng 01/2027 của khoa: bác sĩ đã xếp trực T, nghỉ bù B (trực thứ Bảy, Chủ nhật tự thành T1), trưởng khoa trực hành chính HC cuối tuần; đã chọn 93 ô của ba điều dưỡng (giữ Shift), gõ mẫu `N, Đ, B1`, chọn Người sau lệch một ngày, bấm Điền xoay vòng là xếp xong cả tháng (giả lập).*

5. **Người trên lịch**: mũi tên lên, xuống ở cột cuối đổi thứ tự dòng; thùng rác bỏ người khỏi lịch (các ô đã xếp của người đó bị xóa); **Cập nhật nhân viên của khoa** thêm người mới vào khoa; **Thêm người** tìm theo họ tên, tên đăng nhập (mọi khoa/phòng) để thêm người khoa khác trực cùng khoa.
6. Xếp xong: bấm **Gửi Phòng KHTH**. Sau khi gửi, khoa chỉ xem. Phòng KHTH trả lại thì trang ghi lý do, khoa sửa rồi gửi lại. Lịch chưa gửi lập nhầm: **Xóa lịch** rồi lập lại.
7. **In lịch trực**: tải PDF lịch của khoa (lịch theo ngày, có chỗ ký người lập lịch, trưởng khoa/phòng, Phòng KHTH).

**Duyệt lịch trực (Phòng KHTH)**

1. Thẻ **Toàn viện** (số trên thẻ là số lịch khoa chờ duyệt): các ô đếm số lịch theo trạng thái (**Chưa lập lịch** là số khoa/phòng chưa lập; **Đang lập**, **Đã gửi Phòng KHTH, chờ duyệt**, **Đã duyệt** tính cả lịch toàn viện); bảng các lịch của tháng (lọc theo trạng thái ở cột **Trạng thái**). Bấm tên lịch để mở.

   ![Thẻ Toàn viện: số lịch theo trạng thái và bảng các lịch của tháng](huong-dan-su-dung/lt-02-toan-vien.png)

   *Hình 15.8. Thẻ Toàn viện của Phòng KHTH: số lịch theo trạng thái; bảng các lịch của tháng (lịch của khoa/phòng và lịch toàn viện Trực lãnh đạo) với số người, số ô đã xếp, lúc gửi, lúc duyệt; bấm tên lịch để mở (giả lập).*

2. Lịch đã gửi: bấm **Duyệt**, hoặc **Trả lại khoa** kèm lý do. Lịch còn ô trùng thì nút **Duyệt** mờ, trang liệt kê ô trùng: trả lại khoa sửa, hoặc sửa lịch kia.

   ![Lịch của khoa còn ô trùng với lịch khác đã duyệt: ô tô đỏ, nút Duyệt mờ](huong-dan-su-dung/lt-03-o-trung.png)

   *Hình 15.9. Lịch Khoa Khám bệnh đã gửi còn một ô trùng: Bác sĩ A (người Khoa Nội được thêm vào trực cùng Khoa Khám bệnh) được xếp HC ngày 05/12 trong khi đang nghỉ bù B ở lịch Khoa Nội đã duyệt. Ô tô đỏ, nút Duyệt mờ; Phòng KHTH trả lại khoa để sửa (giả lập).*

3. **Lập lịch toàn viện**: đặt tên lịch (ví dụ *Trực lãnh đạo*), **Thêm người** ở mọi khoa/phòng, xếp lịch như trên rồi bấm **Duyệt**. Lịch toàn viện đã duyệt cần sửa: **Mở lại để sửa** kèm lý do. **Đổi tên** khi lịch còn đang lập.
4. **Lịch trực toàn viện theo ngày** (cuối thẻ **Toàn viện**): mỗi ngày gồm người trực (kèm ký hiệu) và người nghỉ bù của mọi lịch đã duyệt. Lịch chưa duyệt chưa có trong lịch trực toàn viện (trang ghi tên các lịch đó). **In PDF** để trình Giám đốc ký (có chỗ ký Phòng KHTH, Giám đốc); **Xuất Excel** (mỗi người mỗi ngày một dòng, lọc, sắp xếp được).

   ![Lịch trực toàn viện theo ngày](huong-dan-su-dung/lt-04-theo-ngay.png)

   *Hình 15.10. Lịch trực toàn viện theo ngày: mỗi ngày gồm người trực của từng lịch đã duyệt (kèm ký hiệu), người nghỉ bù in nhạt; dải vàng ghi các lịch chưa duyệt nên chưa có trong lịch toàn viện (giả lập).*

   <img src="huong-dan-su-dung/lt-05-pdf-toan-vien.png" alt="Trang đầu bản PDF lịch trực toàn viện" width="455">

   *Hình 15.11. Trang đầu bản PDF lịch trực toàn viện (A4 dọc): tên đơn vị theo Cấu hình hệ thống, bảng theo ngày, mỗi lịch một dòng; thứ Bảy, Chủ nhật, ngày lễ tô nền (giả lập).*

   <img src="huong-dan-su-dung/lt-05b-pdf-ky.png" alt="Cuối bản PDF: chỗ ký Phòng Kế hoạch tổng hợp, Giám đốc" width="455">

   *Hình 15.12. Cuối bản PDF: chỗ ký Phòng Kế hoạch tổng hợp và Giám đốc (giả lập).*

**Lịch của tôi, đổi trực (mọi nhân viên)**

1. Thẻ **Lịch của tôi**: các ngày mình có trên lịch trực đã duyệt của tháng (ký hiệu, lịch nào), số ngày trực, số ngày nghỉ bù. Bấm tên lịch để xem cả lịch.

   ![Lịch trực của tôi trong tháng](huong-dan-su-dung/lt-06-lich-cua-toi.png)

   *Hình 15.13. Lịch của tôi: các ngày trực, nghỉ bù của tháng trên lịch đã duyệt, số ngày trực, số ngày nghỉ bù; nút Đề nghị đổi trực ở góc phải (giả lập).*

2. **Đề nghị đổi trực** (ở thẻ **Lịch của tôi**, **Đổi trực** hoặc trên lịch đã duyệt có mình): chọn lịch, người **Đổi với** (cùng lịch), **Ngày đổi** (chỉ hiện ngày hai người khác ký hiệu: đổi ca cho nhau, hoặc nhường ngày trực cho người ngày đó trống), ghi lý do, bấm **Gửi đề nghị**.
3. Người được đề nghị thấy số trên menu **Lịch trực** và thẻ **Đổi trực**: bấm **Đồng ý** hoặc **Không đồng ý** (ghi chú không bắt buộc). Đồng ý thì đề nghị chuyển Phòng KHTH.
4. Phòng KHTH bấm **Duyệt** (ghi chú không bắt buộc) thì hai người đổi ký hiệu của các ngày đó cho nhau trên lịch, bảng chấm công đổi theo; **Không duyệt** phải ghi lý do. Người đề nghị **Rút đề nghị** được khi chưa xử lý xong.

   ![Thẻ Đổi trực của Phòng KHTH](huong-dan-su-dung/lt-07-doi-truc.png)

   *Hình 15.14. Thẻ Đổi trực của Phòng KHTH: đề nghị người được đề nghị đã đồng ý chờ Phòng KHTH Duyệt hoặc Không duyệt; đề nghị còn chờ người được đề nghị đồng ý (giả lập).*

**Bảng chấm công theo lịch trực**

Lịch đã duyệt tự điền vào bảng chấm công của khoa/phòng chính của từng người (mục 15.2), kể cả ngày trực ở lịch khoa khác hoặc lịch toàn viện. Ô điền từ lịch trực in nghiêng màu xanh ngọc; rê chuột thấy *(theo lịch trực)*. Người chấm công ghi ký hiệu khác vào ô thì ô ghi tay được giữ.

![Bảng chấm công của khoa theo lịch trực đã duyệt](huong-dan-su-dung/lt-08-bang-cham-cong.png)

*Hình 15.15. Bảng chấm công tháng 12/2026 của khoa (kỳ 21/11–20/12): từ 01/12 ô theo lịch trực đã duyệt in nghiêng màu xanh ngọc, sáng và chiều cùng ký hiệu (T, B, N, Đ, B1; cuối tuần T1, N1, Đ1, HC; trưởng khoa có cả ngày trực lãnh đạo); trước 01/12 vẫn là X, cuối tuần để trống (giả lập).*

<a id="lam-them-gio"></a>

### 15.10. Làm thêm giờ

Bấm **Chấm công, nghỉ phép → Làm thêm giờ** (quyết định 81d). Khoa/phòng lập đề nghị làm thêm giờ trên phần mềm, Trưởng khoa/phòng duyệt; giờ làm thêm được tính lấy thẳng từ điểm danh; cuối kỳ khoa in bảng tổng hợp có chỗ ký gửi Phòng TCCB. Phần mềm chỉ tính giờ; Phòng TCCB, Phòng TCKT tính tiền.

| Ai | Làm gì |
|---|---|
| Người chấm công khoa/phòng, Trưởng khoa (quyền `attendance.department`) | Lập đề nghị cho một hay nhiều nhân viên của khoa/phòng; hủy đề nghị; xem, in bảng tổng hợp của khoa |
| Trưởng khoa/phòng (quyền `overtime.approve`) | Duyệt, không duyệt đề nghị của nhân viên khoa/phòng mình (thẻ **Chờ tôi duyệt**, số trên menu) |
| Ban Giám đốc (quyền `overtime.director`; vai trò **Ban Giám đốc (chấm công)**) | Duyệt làm thêm giờ của Trưởng khoa/phòng và của khoa/phòng chưa có tài khoản Trưởng khoa trên phần mềm; xem, in bảng tổng hợp mọi khoa/phòng, toàn viện |
| Phòng TCCB (quyền `attendance.manage`) | Xem đề nghị, bảng tổng hợp mọi khoa/phòng và toàn viện, xuất Excel; đặt mức cảnh báo |
| Mọi nhân viên (quyền `attendance.self`) | Xem làm thêm giờ của mình và giờ được tính ở trang **Công của tôi** (thẻ **Làm thêm giờ của tôi**) |

Quy ước:

- **Ai duyệt**: Trưởng khoa/phòng duyệt đề nghị của nhân viên khoa/phòng mình; duyệt là xong. Làm thêm giờ của Trưởng khoa/phòng (và của khoa/phòng chưa có tài khoản Trưởng khoa trên phần mềm) do Ban Giám đốc duyệt. Không ai duyệt đề nghị của chính mình.
- **Lập trước, đột xuất lập sau**: thường lập trước khi làm. Việc đột xuất lập sau được (ghi *Lập sau*) đến khi khoa gửi bảng chấm công của kỳ cho Phòng TCCB; lập bù được từ đầu kỳ chấm công trước.
- **Khóa theo bảng chấm công**: bảng chấm công của kỳ đã gửi Phòng TCCB thì không lập, hủy đề nghị của kỳ đó; đề nghị chờ duyệt vẫn duyệt được đến khi Phòng TCCB duyệt bảng. Phòng TCCB trả lại bảng thì làm tiếp được.
- **Giờ được tính** là phần trùng giữa khoảng giờ được duyệt và thời gian có mặt (từ lần điểm danh đầu đến lần cuối trong ngày). Ví dụ điểm danh vào 7:25, ra 19:50, khoảng được duyệt 17:00 – 20:00 thì giờ được tính là 17:00 – 19:50. Mỗi lần làm thêm làm tròn **xuống 15 phút** (2 giờ 52 phút thành 2 giờ 45 phút). Cả ngày không điểm danh, chỉ có một lần điểm danh, hoặc lần điểm danh cuối trước giờ bắt đầu thì không có giờ. Đến giờ trước hoặc bằng từ giờ là làm qua đêm (ví dụ 22:00 – 06:00), tính đến sáng hôm sau.
- **Loại giờ**: ngày thường, ngày nghỉ hằng tuần (ngày khoa/phòng không phải làm theo lịch làm việc), ngày lễ, Tết (danh mục ngày lễ, mục 15.4); tách ban ngày, ban đêm (22 giờ đến 6 giờ sáng).
- **Hình thức**: mỗi đề nghị chọn **Thanh toán** hoặc **Nghỉ bù**; bảng tổng hợp tách giờ thanh toán và giờ nghỉ bù. Nghỉ bù: khoa/phòng xếp ngày nghỉ bù, ghi ký hiệu nghỉ bù trên bảng chấm công như hiện nay (phần mềm không theo dõi số giờ nghỉ bù còn lại).
- **Mức cảnh báo** (Phòng TCCB đặt; mặc định 4 giờ mỗi ngày thường, 12 giờ mỗi ngày nghỉ hằng tuần, lễ, Tết, 40 giờ mỗi kỳ chấm công, 200 giờ mỗi năm): vượt mức vẫn lập, duyệt được, người duyệt phải ghi lý do duyệt. Người có **lịch trực** đã duyệt trùng ngày làm thêm: cảnh báo chữ đỏ lúc lập và lúc duyệt, vẫn duyệt được.

**Lập đề nghị (người chấm công, Trưởng khoa)**

1. Thẻ **Đề nghị của khoa/phòng** mở khoa/phòng chính của tài khoản; chọn kỳ chấm công ở góc phải, chọn khoa/phòng khác ở ô bên trái (tài khoản nhiều khoa/phòng), lọc theo trạng thái.

   ![Đề nghị làm thêm giờ của khoa trong kỳ chấm công: trạng thái, giờ được tính, cảnh báo](huong-dan-su-dung/ltg-01-de-nghi.png)

   *Hình 15.16. Thẻ Đề nghị của khoa/phòng, kỳ 12/2026 (21/11–20/12): đề nghị đã duyệt có giờ được tính theo điểm danh (Điều dưỡng C điểm danh ra 19:52 nên được 2,75 giờ, làm tròn xuống 15 phút); đề nghị không duyệt ghi lý do; đề nghị qua đêm vượt mức đã duyệt kèm lý do; nghỉ bù ngày Chủ nhật; làm thêm của Trưởng khoa do Ban Giám đốc duyệt; đề nghị lập sau có lịch trực trùng ngày (chữ đỏ); đề nghị chờ duyệt của hôm nay chưa có giờ (giả lập).*
2. Bấm **Lập đề nghị**: chọn **Ngày làm thêm**, **Từ giờ**, **Đến giờ**, **Người làm thêm** (gõ họ tên để tìm, chọn được nhiều người; **Chọn tất cả** chọn cả khoa), ghi **Nội dung công việc**, chọn **Thanh toán** hoặc **Nghỉ bù**.
3. Chọn xong ngày, giờ, người thì phần mềm kiểm tra ngay: thời lượng dự kiến; *Lập sau* (giờ bắt đầu đã qua); trùng giờ hành chính; từng người có lịch trực trùng ngày (chữ đỏ), vượt mức cảnh báo, đã có đề nghị trùng giờ (người này không lập được: bỏ chọn hoặc đổi giờ), người do Ban Giám đốc duyệt.

   <img src="huong-dan-su-dung/ltg-02-lap-de-nghi.png" alt="Hộp Lập đề nghị làm thêm giờ: ngày, giờ, nhiều người, kết quả kiểm tra" width="600">

   *Hình 15.17. Lập một đề nghị cho bốn người ngày thứ Bảy 05/12, 17:00 – 20:00: phần mềm kiểm tra ngay, Bác sĩ B có lịch trực T1 cùng ngày (chữ đỏ, vẫn lập được), làm thêm của Trưởng khoa do Ban Giám đốc duyệt (giả lập).*
4. Bấm **Lập đề nghị**: mỗi người một đề nghị, chờ duyệt. Đề nghị chờ duyệt, đã duyệt hủy được (nút **Hủy**) khi bảng chấm công của kỳ còn ở khoa; hủy đề nghị đã duyệt thì giờ làm thêm không còn được tính.

**Duyệt (Trưởng khoa/phòng, Ban Giám đốc)**

1. Thẻ **Chờ tôi duyệt** (số trên thẻ và trên menu **Làm thêm giờ** là số đề nghị chờ bạn duyệt): mỗi dòng có ngày, khoảng giờ, người, nội dung, hình thức, giờ được tính theo điểm danh (đề nghị lập sau đã có giờ), cảnh báo.

   ![Thẻ Chờ tôi duyệt của Trưởng khoa: đề nghị chờ duyệt, cảnh báo, nút Duyệt, Không duyệt](huong-dan-su-dung/ltg-03-cho-duyet.png)

   *Hình 15.18. Thẻ Chờ tôi duyệt của Trưởng khoa (số 4 trên thẻ và trên menu): đề nghị lập sau đã có giờ được tính; cảnh báo lịch trực (chữ đỏ), vượt mức 4 giờ/ngày; nút Duyệt, Không duyệt ở từng dòng, hoặc đánh dấu nhiều dòng rồi bấm nút phía trên (giả lập).*
2. Bấm **Duyệt** hoặc **Không duyệt** ở từng dòng; hoặc đánh dấu nhiều dòng rồi bấm **Duyệt đề nghị đã chọn**, **Không duyệt đề nghị đã chọn**. Không duyệt phải ghi lý do; duyệt đề nghị vượt mức cảnh báo phải ghi lý do duyệt (một lý do cho cả lần duyệt), đề nghị đó ghi *Duyệt khi vượt mức*.

   <img src="huong-dan-su-dung/ltg-04-duyet.png" alt="Hộp Duyệt 2 đề nghị: cảnh báo lịch trực, vượt mức, ô lý do duyệt" width="420">

   *Hình 15.19. Duyệt hai đề nghị cùng lúc: một trùng lịch trực (vẫn duyệt được), một vượt mức cảnh báo nên phải ghi lý do duyệt (giả lập).*

**Bảng tổng hợp (khoa, Phòng TCCB, Ban Giám đốc)**

1. Thẻ **Bảng tổng hợp**: chọn kỳ chấm công, khoa/phòng (Phòng TCCB, Ban Giám đốc mở sẵn **Toàn viện**). Mỗi người một dòng: giờ thanh toán ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết (tách ban ngày, ban đêm), cộng thanh toán, giờ nghỉ bù, tổng cộng; số giờ ghi thập phân (2,75 là 2 giờ 45 phút). Chỉ gồm đề nghị đã duyệt; còn đề nghị chờ duyệt thì trang báo số đề nghị chưa có trong bảng. Dưới bảng là chi tiết từng lần làm thêm đã duyệt.

   ![Bảng tổng hợp làm thêm giờ của khoa: giờ thanh toán theo loại ngày, ban ngày, ban đêm, giờ nghỉ bù](huong-dan-su-dung/ltg-05-tong-hop.png)

   *Hình 15.20. Bảng tổng hợp của khoa kỳ 12/2026: Hộ lý F làm 22:00 – 06:00 từ đêm thứ Bảy (khoa làm sáng thứ Bảy nên là ngày thường) sang Chủ nhật được tách 2 giờ ban đêm ngày thường, 6 giờ ban đêm ngày nghỉ hằng tuần; Điều dưỡng G làm Chủ nhật, nghỉ bù 4 giờ; dải vàng báo còn 5 đề nghị chờ duyệt chưa có trong bảng (giả lập).*
2. **In PDF** (một khoa/phòng): bảng A4 ngang có chỗ ký Người lập, Trưởng khoa/phòng, Phòng TCCB, Giám đốc; còn đề nghị chờ duyệt thì bản in ghi chữ đỏ *Chưa chốt*. **Xuất Excel**: khoa/phòng cùng khung bản in; toàn viện là bảng dữ liệu có cột khoa/phòng. **Excel chi tiết từng lần**: mỗi đề nghị đã duyệt một dòng (ngày, người, giờ được duyệt, nội dung, hình thức, lập sau, giờ được tính theo loại, người duyệt, ghi chú duyệt).
3. Cột **Ghi chú**: *Vượt … giờ/kỳ chấm công* (theo giờ được tính), *Có lần duyệt vượt mức cảnh báo*, *Có giờ tạm tính* (ngày làm thêm còn nhận điểm danh, số giờ có thể đổi).

   ![Bản PDF bảng tổng hợp làm thêm giờ của khoa, có chỗ ký](huong-dan-su-dung/ltg-06-pdf.png)

   *Hình 15.21. Bản PDF bảng tổng hợp của khoa (A4 ngang): tên đơn vị theo Cấu hình hệ thống; dòng đỏ báo chưa chốt vì còn đề nghị chờ duyệt; chỗ ký Người lập, Trưởng khoa/phòng, Phòng Tổ chức cán bộ, Giám đốc (giả lập).*

**Mức cảnh báo (Phòng TCCB)**: thẻ **Mức cảnh báo**, sửa số giờ rồi bấm **Lưu mức cảnh báo**.

**Làm thêm giờ của tôi (nhân viên)**: trang **Công của tôi**, thẻ **Làm thêm giờ của tôi** cuối trang: các đề nghị khoa/phòng lập cho mình trong kỳ, trạng thái, giờ được tính; tổng giờ đã duyệt (thanh toán, nghỉ bù).

![Thẻ Làm thêm giờ của tôi ở trang Công của tôi](huong-dan-su-dung/ltg-07-cua-toi.png)

*Hình 15.22. Làm thêm giờ của tôi (Hộ lý F): đề nghị qua đêm đã duyệt khi vượt mức; giờ được tính tách ban đêm ngày thường, ban đêm ngày nghỉ hằng tuần (giả lập).*

### 15.11. Thu nhập tăng thêm (trang TH1, TH2)

Bấm **Chấm công, nghỉ phép → Thu nhập tăng thêm** (quyết định 81e). Trang này thay hai trang TH1, TH2 của file bảng chấm công: sau khi duyệt xong bảng chấm công của mọi khoa/phòng, Phòng TCCB bấm lập bảng, phần mềm tự tính mức hưởng, số ngày không tính thu nhập tăng thêm và ghi chú của từng người; Phòng TCCB xem lại, sửa chỗ cần sửa, chốt, rồi xuất Excel hoặc in PDF có chỗ ký. Phần mềm chỉ lập danh sách và số ngày; Phòng TCKT tính tiền.

| Ai | Làm gì |
|---|---|
| Phòng TCCB (quyền `attendance.manage`) | Lập, lập lại, sửa, chốt, mở chốt bảng của tháng; xuất Excel, in PDF; đặt nhóm; sửa phần thu nhập tăng thêm của hồ sơ nhân viên, nhập Mã TCKT từ Excel |
| Ban Giám đốc (quyền `attendance.overview`) | Xem cả ba thẻ, xuất Excel, in PDF (không sửa) |

Trang có ba thẻ: **Bảng tháng (TH1, TH2)**, **Nhân viên**, **Nhóm**. Lần đầu dùng nên làm theo thứ tự: đặt nhóm, bổ sung hồ sơ nhân viên, rồi mới lập bảng.

**Thẻ Nhóm** (làm một lần, sửa khi tổ chức thay đổi):

1. Bấm **Thêm nhóm**, ghi tên nhóm, chọn trang **TH1** hoặc **TH2**, thứ tự in, và các **khoa/phòng mặc định** của nhóm. Mỗi khoa/phòng chỉ thuộc một nhóm.
2. Nhân viên thuộc nhóm của **khoa/phòng chính** của mình. Người cần xếp khác khoa (ví dụ nhân viên hợp đồng) thì chọn **Nhóm riêng** ở thẻ Nhân viên.
3. Khoa/phòng chưa xếp vào nhóm nào thì người của khoa đó nằm ở nhóm **Chưa xếp nhóm** cuối trang TH1: thấy nhóm này trên bảng là còn khoa/phòng chưa xếp.
4. Chỉ xóa được nhóm không còn ai chọn làm nhóm riêng; nhóm không dùng nữa thì tắt **Đang dùng**. Bảng đã lập giữ tên, trang, thứ tự nhóm lúc lập; bấm **Lập lại** thì theo nhóm mới.

![Thẻ Nhóm](huong-dan-su-dung/tn-01-nhom.png)

*Hình 15.23. Thẻ Nhóm: mỗi nhóm thuộc trang TH1 hoặc TH2, có thứ tự in và các khoa/phòng mặc định; nhóm "Nhân viên hợp đồng" không có khoa/phòng mặc định, chỉ gồm người chọn nó làm nhóm riêng (giả lập).*

**Thẻ Nhân viên** (phần thu nhập tăng thêm của hồ sơ):

- **Mã TCKT**: mã của nhân viên bên Phòng TCKT, mỗi người một mã. Sửa từng người bằng nút **Sửa**, hoặc bấm **Nhập Mã TCKT từ Excel**: file `.xlsx` (tối đa 1 MB), trang đầu tiên có dòng tiêu đề với hai cột **Mã nhân viên** và **Mã TCKT**. Phần mềm kiểm tra cả file và liệt kê lỗi theo dòng (mã nhân viên không có, mã trùng trong file, Mã TCKT đang là của người khác); file không lỗi thì xem trước rồi bấm **Nhập**. Có lỗi thì không nhập dòng nào. Muốn đổi chéo mã của hai người thì nhập hai lần. Ô **Chỉ người chưa có Mã TCKT** lọc những người còn thiếu.
- **Mức hưởng mặc định (%)**: thường là 100; người hưởng mức khác (ví dụ bác sĩ hợp đồng hưởng 70%) thì ghi mức đó.
- **Ngày nghỉ việc**: ngày đầu tiên không còn làm việc. Kỳ có ngày này, ghi chú của người đó có "Nghỉ việc từ …" và các ngày làm việc từ ngày đó đến cuối kỳ là ngày không tính; các kỳ sau người đó không còn trên bảng.
- **Ngày vào làm** sửa ở hồ sơ phép năm (mục 14). Người vào làm giữa kỳ có ghi chú "Mới vào làm từ …" và các ngày làm việc trước ngày vào làm là ngày không tính.

![Thẻ Nhân viên](huong-dan-su-dung/tn-02-nhan-vien.png)

*Hình 15.24. Thẻ Nhân viên: Mã TCKT, mức hưởng mặc định, ngày vào làm, ngày nghỉ việc, nhóm riêng của từng người (giả lập).*

![Nhập Mã TCKT từ Excel](huong-dan-su-dung/tn-03-nhap-ma-tckt.png)

*Hình 15.25. Nhập Mã TCKT từ Excel: phần mềm kiểm tra cả file và cho xem trước mã đang có, mã mới rồi mới nhập (giả lập).*

**Thẻ Bảng tháng**, chọn tháng ở góc trên bên phải:

1. **Lập bảng**: chỉ bấm được khi mọi khoa/phòng cần chấm công đã có bảng chấm công của tháng được Phòng TCCB duyệt (mục 15.3). Còn khoa/phòng chưa duyệt thì trang liệt kê tên từng khoa và trạng thái bảng của khoa đó.

   ![Chưa lập được bảng](huong-dan-su-dung/tn-04-cho-duyet.png)

   *Hình 15.26. Còn khoa/phòng chưa có bảng chấm công được duyệt: trang ghi tên khoa/phòng, nút Lập bảng chưa bấm được (giả lập).*

2. Phần mềm lập mỗi người **một dòng** (người có tên trên bảng của nhiều khoa chỉ tính một lần, đứng ở khoa/phòng chính), chia theo trang TH1, TH2 và theo nhóm; số thứ tự đếm lại từ 1 ở mỗi nhóm:
   - **Số ngày không tính** = số ngày có ký hiệu thuộc các cột *Đi học không làm việc*, *Nghỉ việc riêng không lương*, *Nghỉ hưởng BHXH* trên bảng chấm công đã duyệt (mỗi buổi nửa ngày), cộng các ngày làm việc trước ngày vào làm và từ ngày nghỉ việc.
   - **Nghỉ cả kỳ** bằng ký hiệu có đặt *mức hưởng khi nghỉ cả kỳ* (mặc định thai sản, dưỡng sức, đi học không làm việc: 50%; đặt ở **Danh mục chấm công**, mục 15.4): hưởng mức đó (không cao hơn mức của hồ sơ) và **không trừ ngày**.
   - **Ghi chú** tự ghi số ngày theo từng ký hiệu, "Mới vào làm từ …", "Nghỉ việc từ …".
3. **Sửa** một dòng khi cần: mức hưởng khác số phần mềm tính phải ghi **lý do đổi mức hưởng**; số ngày không tính khác số phần mềm tính phải ghi **lý do sửa số ngày** (theo nửa ngày, ví dụ 1,5); ghi chú sửa tự do. Ô đã sửa tay có thẻ **đã sửa**, rê chuột xem số phần mềm tính và lý do.

   ![Sửa một dòng](huong-dan-su-dung/tn-05-sua-dong.png)

   *Hình 15.27. Sửa một dòng: đổi số ngày không tính khác số phần mềm tính thì phải ghi lý do (giả lập).*

4. **Lập lại** khi có bảng chấm công được duyệt lại sau lần lập (trang có dòng nhắc), hoặc sau khi đổi nhóm, hồ sơ: phần mềm tính lại từ đầu nhưng **giữ các chỗ đã sửa tay**.
5. **Chốt bảng**: khóa, không sửa, không lập lại được. Không chốt được khi còn khoa/phòng chưa được duyệt bảng chấm công hoặc có bảng được duyệt sau lần lập gần nhất (bấm **Lập lại** trước).
6. **Mở chốt**: bắt buộc ghi lý do; lý do hiện trên trang đến khi chốt lại.
7. **Xuất Excel** (hai trang TH1, TH2, có các dòng tổng hợp và chỗ ký) và **In PDF** (chỗ ký Người lập, Phòng Tổ chức cán bộ, Giám đốc). Xuất khi chưa chốt thì file ghi rõ **bản chưa chốt** và tên file có `-chua-chot`. Khi bảng **đã chốt**, file Excel bảng chấm công toàn viện (mục 15.3) có thêm hai trang TH1, TH2.

   ![Bảng tháng, trang TH1 đã chốt](huong-dan-su-dung/tn-06-bang-th1.png)

   *Hình 15.28. Trang TH1 đã chốt: người nghỉ việc giữa kỳ, người có số ngày đã sửa tay (thẻ "đã sửa"), người nghỉ thai sản cả kỳ hưởng 50%, nhóm "Chưa xếp nhóm" ở cuối, phần Tổng hợp (giả lập).*

   ![Bảng tháng, trang TH2](huong-dan-su-dung/tn-07-bang-th2.png)

   *Hình 15.29. Trang TH2: bác sĩ hợp đồng hưởng 70%, mới vào làm giữa kỳ, đứng ở nhóm riêng "Nhân viên hợp đồng" (giả lập).*

   ![Bản PDF trang TH1](huong-dan-su-dung/tn-08-pdf.png)

   *Hình 15.30. Bản PDF trang TH1 (hai trang đặt cạnh nhau): tên đơn vị theo Cấu hình hệ thống; sau danh sách là bảng tổng hợp và chỗ ký Người lập, Phòng Tổ chức cán bộ, Giám đốc (giả lập).*

Cuối mỗi trang có phần **Tổng hợp**: tổng số người; số người theo từng mức hưởng; số người có ngày không tính và tổng số ngày không tính; số người mới vào làm, nghỉ việc trong kỳ.

Phần sau của chấm công (chưa có ở phiên bản này): máy chấm công vân tay, khuôn mặt (làm khi có thông tin máy).

---

<a id="phong-hop"></a>

## 16. Phòng họp

Menu **Phòng họp** (quyết định 85a) thay cách đặt phòng họp, gửi giấy mời và gọi điện hỏi người dự: ai cũng tạo cuộc họp và đặt phòng, Phòng HCQT duyệt phòng; người được mời trả lời ngay trên phần mềm; chủ trì, thư ký thấy ai tham dự, ai vắng, ai cử người thay. Sau họp (quyết định 85c), thư ký chốt điểm danh, ghi biên bản cho chủ trì duyệt; việc giao sau họp có người thực hiện, có hạn và được theo dõi đến khi xác nhận xong.

| Ai | Làm gì | Ở đâu (menu **Phòng họp**) |
|---|---|---|
| Mọi nhân viên có tên trong cuộc họp (quyết định 95, kể cả vai trò chưa có quyền `meetings.use`) | Xem cuộc họp, trả lời lời mời, điểm danh, làm chủ trì, thư ký | **Cuộc họp của tôi** |
| Mọi nhân viên (quyền `meetings.use`) | Tạo cuộc họp, đặt phòng, mời dự họp; trả lời lời mời (tham dự, vắng, cử người dự thay); đăng ký họp mở; xem lịch phòng họp | **Cuộc họp của tôi**, **Lịch phòng họp** |
| Người tổ chức và thư ký của cuộc họp | **Bắt đầu họp**, **Kết thúc họp**, **Đổi giờ họp** có lý do (quyết định 95) | Trang của cuộc họp |
| Người tổ chức và thư ký của cuộc họp | Sửa, hủy cuộc họp (một buổi hoặc các buổi họp định kỳ từ một buổi trở đi), mời thêm, bỏ tên người được mời | Trang của cuộc họp |
| Chủ trì và thư ký của cuộc họp | Đồng ý hoặc không đồng ý người dự thay | Trang của cuộc họp |
| Người dự họp | Điểm danh: quét mã QR tại phòng họp bằng điện thoại đã đăng ký, hoặc mở mã cá nhân để thư ký quét (quyết định 85b) | **Điểm danh họp** |
| Người tổ chức và thư ký của cuộc họp | Mở mã điểm danh trên máy chiếu, quét mã cá nhân, điểm danh từng người trên danh sách; chủ trì xem số người có mặt | Trang của cuộc họp, thẻ **Điểm danh** |
| Người tổ chức và thư ký của cuộc họp | Chốt điểm danh sau giờ họp; ghi biên bản, đính kèm file, gửi chủ trì duyệt (quyết định 85c) | Trang của cuộc họp, thẻ **Điểm danh**, **Biên bản cuộc họp** |
| Chủ trì của cuộc họp | Duyệt, trả lại, mở lại biên bản | Trang của cuộc họp, thẻ **Biên bản cuộc họp** |
| Người tổ chức, chủ trì, thư ký của cuộc họp | Mở lại điểm danh đã chốt (ghi lý do); in danh sách dự họp (PDF có cột ký tên), xuất Excel; giao việc sau họp, xác nhận hoàn thành, trả lại, sửa, hủy việc | Trang của cuộc họp; **Việc sau họp** |
| Người nhận việc (trong hoặc ngoài cuộc họp) | Ghi tiến độ, báo xong kèm kết quả và file | **Việc sau họp** |
| Phòng HCQT (quyền `meetings.manage`; vai trò **Phòng HCQT (phòng họp)**) | Duyệt, không duyệt đặt phòng, thu hồi phòng đã duyệt; danh mục phòng họp, gán màn hình cho phòng; nhóm mời dự họp đặt sẵn | **Duyệt đặt phòng**, **Phòng họp và nhóm mời** |
| Màn hình tại phòng họp (vai trò **Màn hình phòng họp**) | Hiện lịch trong ngày của phòng và mã QR điểm danh của cuộc họp đang diễn ra | Trang màn hình toàn màn hình (mục 16.9) |

Quy ước chung:

- **Họp mời**: chỉ người được mời dự. **Họp mở**: ai cũng thấy ở thẻ **Họp mở để đăng ký** và tự đăng ký (có thể giới hạn số chỗ).
- **Họp kín**: người không có tên trong cuộc họp chỉ thấy chữ **Họp kín** và đơn vị tổ chức trên lịch phòng (không thấy tên, nội dung, danh sách người). Họp mở không đặt là họp kín được.
- **Chủ trì, thư ký** tự có tên trong cuộc họp và coi như tham dự (không báo vắng, không cử người thay; muốn đổi thì người tổ chức hoặc thư ký sửa cuộc họp).
- **Đặt phòng**: chọn phòng họp thì đặt phòng **chờ Phòng HCQT duyệt**; một phòng chỉ giữ cho một cuộc họp trong cùng khoảng giờ (đặt trùng thì phần mềm báo cuộc họp đang giữ phòng). Không dùng phòng họp thì nhập **Địa điểm** (ví dụ hội trường khoa, họp trực tuyến). Bấm **Sửa** đổi giờ hoặc đổi phòng thì đặt phòng chờ duyệt lại; đổi giờ bằng nút **Đổi giờ họp** (mục 16.13) thì giữ phòng đã duyệt.
- **Chọn người** (chủ trì, thư ký, mời từng người): gõ ít nhất 2 ký tự của họ tên hoặc tên đăng nhập; tìm được **mọi nhân viên**, không gồm tài khoản màn hình (quyết định 95).
- **Chờ bắt đầu, Đang họp**: đến giờ họp mà thư ký chưa bấm **Bắt đầu họp** thì cuộc họp có thẻ **Chờ bắt đầu**; bấm rồi là **Đang họp**.
- **Có thay đổi**: cuộc họp đổi giờ, phòng, địa điểm, bị hủy hoặc bị thu hồi phòng thì người có tên thấy thẻ **Có thay đổi** cho đến khi mở cuộc họp xem.
- Thời gian theo giờ Việt Nam; một buổi họp dài tối đa 12 giờ.

### 16.1. Cuộc họp của tôi

1. Bấm **Phòng họp → Cuộc họp của tôi**. Thẻ **Sắp tới** có các cuộc họp trong 60 ngày tới mà bạn tổ chức, chủ trì, làm thư ký hoặc được mời; thẻ **Đã qua** có các cuộc họp trong 60 ngày qua.
2. Mỗi dòng ghi thời gian, tên cuộc họp (bấm để mở), các thẻ (**Họp mở**, **Họp kín**, **Định kỳ**, **Chờ duyệt phòng**, **Đã duyệt phòng**, **Không được duyệt phòng**, **Có thay đổi**, **Đã hủy**, trạng thái biên bản như **Biên bản: đã duyệt**), địa điểm, đơn vị tổ chức và chủ trì, cột **Của tôi** (vai trò của bạn, câu trả lời, việc chờ bạn: **Chưa chốt điểm danh**, **Biên bản chờ bạn duyệt**). Người dự chỉ thấy thẻ biên bản khi biên bản đã duyệt.
3. Có việc cần làm thì dải vàng ở đầu trang ghi **Cần chú ý**: lời mời chưa trả lời, đề nghị cử người thay chờ bạn duyệt, cuộc họp không được duyệt phòng, cuộc họp có thay đổi, cuộc họp đã kết thúc chưa chốt điểm danh (mục 16.10), biên bản chờ bạn duyệt (mục 16.11).
4. Thẻ **Họp mở để đăng ký**: các họp mở sắp tới, số người đã có và số chỗ còn (ví dụ *Đã có 12/50 người (còn 38 chỗ)*). Bấm **Đăng ký dự họp** (hết chỗ thì nút ghi **Đã đủ chỗ**); đã đăng ký thì bấm **Hủy đăng ký** nếu không dự được.

![Cuộc họp của tôi](huong-dan-su-dung/ph-01-cuoc-hop-cua-toi.png)

*Hình 16.1. Cuộc họp của tôi: dải **Cần chú ý**, số việc cần chú ý trên menu; giao ban hằng tuần (buổi đã trả lời **Tham dự**, buổi chờ duyệt người thay, buổi đổi giờ có thẻ **Có thay đổi** và đặt phòng chờ duyệt lại), họp mở bạn chủ trì (giả lập).*

![Dải nhắc phòng họp ở trang Tổng quan](huong-dan-su-dung/ph-08-tong-quan.png)

*Hình 16.2. Trang Tổng quan nhắc lời mời chưa trả lời, cuộc họp có thay đổi; bấm **Cuộc họp của tôi** để mở (giả lập).*

### 16.2. Tạo cuộc họp, đặt phòng

1. Bấm **Tạo cuộc họp** (ở trang **Cuộc họp của tôi** hoặc **Lịch phòng họp**), hoặc bấm dấu **+** ở ô của phòng và ngày cần đặt trên **Lịch phòng họp** (phòng và ngày điền sẵn).
2. Phần **Cuộc họp**: **Tên cuộc họp**, **Nội dung, chương trình họp**, **Loại cuộc họp** (**Họp mời** hoặc **Họp mở**), đánh dấu **Họp kín** nếu cần, **Số chỗ tối đa** (bỏ trống nếu không giới hạn; họp mở là số chỗ đăng ký), **Chủ trì**, **Thư ký** (mặc định là bạn). Ô chủ trì, thư ký: gõ ít nhất 2 ký tự của họ tên rồi chọn người. Tài khoản thuộc nhiều khoa/phòng chọn thêm **Khoa/phòng tổ chức**.
3. Phần **Thời gian, địa điểm**: **Ngày họp**, **Giờ họp** (giờ bắt đầu, giờ kết thúc), **Phòng họp**. Chọn phòng thì dải dưới ô ghi các cuộc họp phòng đã có trong ngày đó (hoặc phòng còn trống cả ngày) để chọn giờ trống. Họp ở nơi khác: bỏ trống ô phòng, nhập **Địa điểm**. **Tính đi trễ sau (phút)**: mặc định 10 phút, đến sau giờ họp quá số phút này là đi trễ (0 đến 60; mục 16.7).
4. **Lặp lại** (họp định kỳ): chọn **Hằng tuần** hoặc **Hằng tháng**, mỗi mấy tuần/tháng (1 đến 4) và **Đến ngày** (tối đa một năm). Dải xanh ghi cách lặp và số buổi, ví dụ *Hằng tuần, thứ Hai, đến 28/12/2026: 4 buổi*. Mỗi buổi là một cuộc họp riêng (sửa, hủy từng buổi được); họp hằng tháng vào ngày 31 thì tháng không có ngày 31 họp vào ngày cuối tháng.
5. Phần **Mời dự họp** (chọn một hoặc nhiều cách, người trùng chỉ được mời một lần):
   - **Mời từng người**: gõ họ tên để tìm, chọn nhiều người.
   - **Mời cả khoa/phòng**: mọi nhân viên có khoa/phòng chính là khoa/phòng đã chọn.
   - **Mời theo nhóm**: nhóm đặt sẵn do Phòng HCQT lập (mục 16.6), ví dụ Ban Giám đốc.
   - **Mời theo vai trò**: mọi người có vai trò đã chọn (ví dụ tất cả **Trưởng khoa**).
6. Bấm **Tạo cuộc họp**. Phòng đã có cuộc họp trùng giờ thì ô **Phòng họp** báo đỏ cuộc họp đang giữ phòng: đổi giờ hoặc phòng rồi bấm lại. Tạo xong phần mềm mở trang của cuộc họp; người được mời thấy lời mời ở **Cuộc họp của tôi**, số trên menu và trang Tổng quan.

![Tạo cuộc họp](huong-dan-su-dung/ph-02-tao-cuoc-hop.png)

*Hình 16.3. Tạo cuộc họp từ lịch phòng: phòng và ngày điền sẵn, dải vàng ghi phòng đã có giao ban 07:30–08:30 ngày đó; lặp hằng tháng 4 buổi; mời cả Khoa Nội và nhóm Hội đồng thuốc (giả lập).*

Chỉ mời được nhân viên có quyền dùng phòng họp và tài khoản đang sử dụng.

### 16.3. Trang của cuộc họp: trả lời, cử người thay, sửa, hủy

Bấm tên cuộc họp để mở. Trang có thông tin cuộc họp (thời gian, địa điểm, đặt phòng và người duyệt, loại cuộc họp, đơn vị tổ chức, người tổ chức, chủ trì, thư ký, số người, buổi thứ mấy của họp định kỳ, nội dung) và bảng **Người có tên** (họ tên, khoa/phòng, mời theo cách nào, câu trả lời và lý do vắng, người dự thay). Đầu bảng ghi số tham dự, vắng, chưa trả lời, cử người thay.

**Người được mời** (thẻ **Lời mời của tôi**):

- Bấm **Tham dự**.
- Không dự được: bấm **Vắng**, ghi **Lý do vắng** (bắt buộc), bấm **Báo vắng**. Đổi ý thì bấm **Tham dự** lại.
- Cử người khác đi thay: bấm **Cử người thay**, chọn **Người dự thay** (người chưa có tên trong cuộc họp), ghi lý do (không bắt buộc), bấm **Gửi đề nghị**. Thẻ **Chờ duyệt người thay** hiện cho đến khi chủ trì hoặc thư ký quyết định. Đồng ý thì người dự thay có tên thay bạn (câu trả lời của bạn thành **Cử người thay**); không đồng ý thì bạn vẫn có tên và xem lý do ở bảng.
- Họp mở: bấm **Đăng ký dự họp** hoặc **Hủy đăng ký**.

**Chủ trì, thư ký**: dòng có đề nghị cử người thay có nút **Đồng ý** và **Không đồng ý** (ghi **Lý do không đồng ý**, bắt buộc).

![Trang của cuộc họp, chủ trì xem](huong-dan-su-dung/ph-03-chi-tiet-cuoc-hop.png)

*Hình 16.4. Trang của cuộc họp (chủ trì xem): thông tin, buổi 2/4 của họp định kỳ, bảng người có tên; đề nghị cử người thay đang chờ có nút **Đồng ý**, **Không đồng ý** (giả lập).*

![Cử người dự thay](huong-dan-su-dung/ph-04-cu-nguoi-thay.png)

*Hình 16.5. Người được mời bấm **Cử người thay**: chọn người dự thay, ghi lý do, bấm **Gửi đề nghị** (giả lập).*

**Người tổ chức, thư ký** (cuộc họp chưa hủy, chưa kết thúc):

- **Sửa**: đổi tên, nội dung, loại cuộc họp, họp kín, số chỗ, thời gian, phòng, địa điểm, chủ trì, thư ký. Cuộc họp định kỳ: sửa từng buổi (các buổi khác giữ nguyên).
- **Mời thêm**: bốn cách mời như khi tạo (mục 16.2); người đã có tên được bỏ qua.
- **Bỏ tên**: ở dòng của người được mời (không bỏ tên chủ trì, thư ký).
- **Hủy cuộc họp**: ghi **Lý do hủy họp**. Cuộc họp định kỳ có thêm **Hủy từ buổi này trở đi** (hủy buổi đang xem và các buổi sau; các buổi đã qua giữ nguyên). Phòng được trả lại; người có tên thấy cuộc họp **Đã hủy** kèm lý do.
- Phòng không được duyệt: dải vàng ghi lý do của Phòng HCQT; bấm **Sửa** để chọn phòng, giờ khác hoặc nhập địa điểm khác.

### 16.4. Lịch phòng họp

1. Bấm **Phòng họp → Lịch phòng họp**. Lịch theo tuần: mỗi dòng một phòng (tên, số chỗ, vị trí), mỗi cột một ngày từ thứ Hai đến Chủ nhật; cột hôm nay tô xanh nhạt.
2. Mỗi ô ghi giờ, tên cuộc họp, đơn vị tổ chức. Đặt phòng đã duyệt nền xanh ngọc nhạt; chờ duyệt nền vàng nhạt, viền nét đứt; cuộc họp của bạn có vạch xanh đậm bên trái. Họp kín của người khác chỉ ghi **Họp kín**.
3. Bấm ô cuộc họp có tên bạn để mở cuộc họp. Bấm **<** / **>** để sang tuần trước, tuần sau; ô chọn tuần để nhảy đến tuần bất kỳ; **Tuần này** để về tuần hiện tại.
4. Bấm dấu **+** ở ô của một phòng, một ngày (hôm nay trở đi) để tạo cuộc họp với phòng và ngày đó (mục 16.2).

![Lịch phòng họp](huong-dan-su-dung/ph-05-lich-phong-hop.png)

*Hình 16.6. Lịch phòng họp tuần 07/12–13/12: đã duyệt nền xanh, chờ duyệt viền vàng nét đứt, cuộc họp của bạn có vạch xanh đậm; họp kín của đơn vị khác chỉ ghi **Họp kín** (giả lập).*

### 16.5. Duyệt đặt phòng (Phòng HCQT)

1. Bấm **Phòng họp → Duyệt đặt phòng**. Bảng có các đặt phòng đang chờ, sớm trước: thời gian, phòng, cuộc họp (họp kín chỉ ghi **Họp kín**), đơn vị và người tổ chức, số người.
2. Bấm **Duyệt** để giữ phòng cho cuộc họp. Không duyệt: bấm **Không duyệt**, ghi **Lý do không duyệt** (bắt buộc; người tổ chức thấy lý do để đổi phòng, giờ hoặc địa điểm).
3. Cuộc họp định kỳ có nhiều buổi đang chờ: các dòng ghi số buổi chờ; ở buổi sớm nhất bấm **Duyệt cả N buổi** (hoặc **Không duyệt cả chuỗi**) để quyết định một lần cho mọi buổi đang chờ.
4. Phòng đã duyệt cần lấy lại (ví dụ phòng hỏng máy chiếu, có họp đột xuất của Ban Giám đốc): mở cuộc họp, bấm **Thu hồi phòng** ở mục **Đặt phòng**, ghi lý do. Người có tên thấy dấu **Có thay đổi**.

![Duyệt đặt phòng](huong-dan-su-dung/ph-06-duyet-dat-phong.png)

*Hình 16.7. Duyệt đặt phòng: họp kín chỉ ghi **Họp kín**; giao ban định kỳ có 3 buổi chờ, buổi sớm nhất có **Duyệt cả 3 buổi**, **Không duyệt cả chuỗi**; buổi đổi giờ chờ duyệt lại (giả lập).*

### 16.6. Phòng họp và nhóm mời (Phòng HCQT)

1. Bấm **Phòng họp → Phòng họp và nhóm mời**.
2. Thẻ **Phòng họp**: bấm **Thêm phòng họp**, nhập **Tên phòng họp** (không trùng phòng khác), **Vị trí**, **Số chỗ ngồi**, **Thiết bị** (máy chiếu, micro…), **Ghi chú**, bấm **Lưu**. Bấm **Sửa** để sửa; tắt **Đang sử dụng** thì không đặt được phòng này nữa (cuộc họp đã đặt giữ nguyên). Phòng có máy tính bảng hoặc TV đặt tại cửa phòng: chọn **Tài khoản màn hình tại phòng** (tài khoản có vai trò **Màn hình phòng họp**, quản trị tạo; mỗi tài khoản chỉ gán cho một phòng), xem mục 16.9.
3. Thẻ **Nhóm mời dự họp**: bấm **Thêm nhóm**, nhập **Tên nhóm** (ví dụ Ban Giám đốc, Hội đồng thuốc và điều trị), chọn **Thành viên** (tối đa 500 người), bấm **Lưu**. Mời theo nhóm là mời những người đang trong nhóm lúc mời; sửa nhóm sau đó không đổi danh sách của cuộc họp đã mời.

![Phòng họp và nhóm mời](huong-dan-su-dung/ph-07-phong-hop-nhom-moi.png)

*Hình 16.8. Danh mục phòng họp của Phòng HCQT: số chỗ, thiết bị, phòng ngưng sử dụng (giả lập).*

<a id="diem-danh-hop"></a>

### 16.7. Điểm danh họp (người dự)

Điểm danh mở **15 phút trước giờ họp**. Mã QR điểm danh của cuộc họp hiện trên **màn hình tại phòng họp** (mục 16.9) hoặc **máy chiếu** của thư ký (mục 16.8), đổi mỗi 30 giây; mã chụp lại gửi cho người khác hết hạn sau 2 phút. **Mỗi mã chỉ dùng được một lần** (quyết định 94): có người quét là khoảng 1 giây sau màn hình hiện mã mới; quét mã đã dùng thì phần mềm báo *Mã QR này đã được dùng để điểm danh: quét mã mới đang hiện*. Đến sau lúc thư ký bấm **Bắt đầu họp** quá số phút của cuộc họp (mặc định 10 phút) là **đi trễ**; thư ký chưa bấm Bắt đầu thì chưa ai bị tính đi trễ (quyết định 95, mục 16.13). Màn hình mã QR ghi *Chờ thư ký bấm Bắt đầu họp* hoặc *Đến sau 07:42 là đi trễ*.

**Quét mã tại phòng họp** (cần điện thoại đã đăng ký điểm danh, mục 15.5, và đang dùng Wi-Fi của bệnh viện):

1. Mở camera của điện thoại, hướng vào mã trên màn hình và bấm đường dẫn hiện ra; hoặc mở **Phòng họp → Điểm danh họp**, bấm **Quét mã QR tại phòng họp**.
2. Phần mềm báo **Đã điểm danh lúc …** (đi trễ thì ghi số phút). Quét lại không ghi thêm: giờ đến là lần quét đầu tiên.
3. Họp mời mà bạn không có tên thì phần mềm báo **Bạn không có tên trong cuộc họp này: báo thư ký điểm danh**. Họp mở mà bạn chưa đăng ký thì quét mã là đăng ký và có mặt luôn (còn chỗ).

**Mã cá nhân** (điện thoại chưa đăng ký, không có Wi-Fi của bệnh viện): mở **Điểm danh họp**, bấm **Hiện mã cá nhân**, đưa thư ký quét. Mã cá nhân đổi mỗi 30 giây và mỗi mã thư ký quét được một lần; thư ký quét xong, điện thoại hiện mã mới.

Trang **Điểm danh họp** có thêm **Cuộc họp hôm nay** và điểm danh của bạn ở từng cuộc họp (**Có mặt 07:28**, **Đi trễ 12 phút**, **Vắng**, **Chưa điểm danh**). Đã điểm danh có mặt thì không báo vắng, không cử người thay được nữa; đã báo vắng mà vẫn đến họp thì điểm danh bình thường (câu trả lời thành **Tham dự**).

![Điểm danh họp trên điện thoại](huong-dan-su-dung/ph-09-diem-danh-hop.png)

*Hình 16.9. Điểm danh họp trên điện thoại: vừa quét mã tại phòng (đúng giờ), cuộc họp hôm nay, mã cá nhân để thư ký quét (giả lập).*

### 16.8. Thư ký điểm danh: máy chiếu, mã cá nhân, danh sách

Người tổ chức và thư ký của cuộc họp làm được các việc sau ở trang của cuộc họp, thẻ **Điểm danh** (chủ trì xem được số người và điểm danh của từng người):

1. Thẻ **Điểm danh** ghi giờ mở điểm danh, giờ tính đi trễ và số người: **Có mặt 12/20 người (đi trễ 2) · Vắng 1 · Chưa điểm danh 7**. Tổng (20) là mọi người có tên trong cuộc họp, kể cả người đã báo vắng, như trên danh sách dự họp in ra (mục 16.10); mã máy chiếu ghi **Đã điểm danh …/…** tính trên số người dự kiến đến (không tính người đã báo vắng).
2. **Mở mã điểm danh (máy chiếu)**: phòng không có màn hình hoặc họp ở nơi khác thì mở trang này trên máy tính nối máy chiếu (toàn màn hình, có giờ, mã đổi mỗi 30 giây, số người đã điểm danh). Chưa đến giờ thì trang ghi giờ mở điểm danh. Bấm **Quay lại cuộc họp** khi xong.
3. **Quét mã cá nhân**: bấm nút, cho phép trình duyệt dùng camera, đưa mã cá nhân trên điện thoại của người dự vào khung; quét liên tục nhiều người, kết quả hiện ngay dưới khung camera (ví dụ *Điều dưỡng A: có mặt 07:31*). Người chưa có tên trong họp mời được thêm vào danh sách (**Có mặt, chưa mời trước**).
4. **Điểm danh trên danh sách**: bảng **Người có tên** có cột **Điểm danh** (thẻ, cách điểm danh, người ghi, ghi chú). Bấm **Điểm danh** ở dòng của một người, chọn **Có mặt** (chọn **Giờ đến**), **Vắng** (ghi chú, ví dụ *Vắng có phép*) hoặc **Chưa điểm danh**, bấm **Lưu**. Ghi được cả sau khi họp xong (giờ đến từ lúc mở điểm danh đến giờ kết thúc).

![Thư ký xem điểm danh trên trang cuộc họp](huong-dan-su-dung/ph-10-thu-ky-diem-danh.png)

*Hình 16.10. Trang của cuộc họp (thư ký xem): thẻ **Điểm danh** với số người có mặt, đi trễ, vắng; nút mở mã máy chiếu, quét mã cá nhân; cột **Điểm danh** trong bảng người có tên (giả lập).*

### 16.9. Màn hình tại phòng họp

Máy tính bảng hoặc TV đặt tại cửa phòng họp đăng nhập tài khoản có vai trò **Màn hình phòng họp** (Phòng HCQT gán tài khoản cho phòng ở **Phòng họp và nhóm mời**, mục 16.6; quản trị cài đặt theo `docs/trien-khai.md` mục 5.33). Màn hình chỉ hiện:

- tên phòng, giờ hiện tại;
- cuộc họp đang mở điểm danh (từ 15 phút trước giờ họp đến giờ kết thúc) với mã QR đổi mỗi 30 giây và ngay khi có người quét (mã dùng một lần), số người đã điểm danh, giờ tính đi trễ; họp kín chỉ ghi **Họp kín** và đơn vị tổ chức;
- các cuộc họp đã duyệt phòng trong ngày (ô của cuộc họp đang diễn ra có viền xanh);
- không có cuộc họp nào đang mở điểm danh thì ghi **Phòng đang trống**.

Màn hình tự cập nhật; mất mạng quá 90 giây thì báo **Mất kết nối với máy chủ** thay cho mã cũ.

![Màn hình tại phòng họp](huong-dan-su-dung/ph-11-man-hinh-phong-hop.png)

*Hình 16.11. Màn hình tại phòng họp: giao ban đang mở điểm danh, mã QR đổi mỗi 30 giây, lịch trong ngày của phòng (giả lập).*

### 16.10. Chốt điểm danh, in và xuất danh sách dự họp

Sau giờ kết thúc cuộc họp, người tổ chức hoặc thư ký chốt điểm danh (quyết định 85c) ở thẻ **Điểm danh** của trang cuộc họp:

1. Xem lại bảng **Người có tên**: ai có mặt mà chưa điểm danh thì bấm **Điểm danh** ở dòng của người đó, chọn **Có mặt** (mục 16.8).
2. Bấm **Chốt điểm danh**. Lời nhắc ghi số người chưa điểm danh sẽ được ghi **Vắng**; bấm **Chốt điểm danh** lần nữa để chốt. Người chưa điểm danh thành **Vắng** với ghi chú *Không điểm danh*; người đã báo vắng thì ghi chú *Đã báo vắng* kèm lý do.
3. Thẻ **Điểm danh** có dấu **Đã chốt điểm danh** (người chốt, giờ chốt); nút **Điểm danh** ở từng dòng ẩn đi, không ai sửa điểm danh được nữa.
4. Cần sửa sau khi chốt (ví dụ người có mặt quên điểm danh): thư ký, người tổ chức hoặc chủ trì bấm **Mở lại điểm danh**, ghi **Lý do mở lại** (bắt buộc), bấm **Mở lại**. Người đã được ghi **Vắng** khi chốt vẫn là **Vắng**: thư ký sửa từng người rồi chốt lại. Thẻ **Điểm danh** ghi lý do, người mở lại và giờ mở lại.
5. Cuộc họp kết thúc trong 14 ngày qua mà chưa chốt điểm danh thì người tổ chức, thư ký thấy số trên menu **Cuộc họp của tôi**, dải **Cần chú ý** và chữ **Chưa chốt điểm danh** ở cột **Của tôi**.

![Thẻ Điểm danh đã chốt](huong-dan-su-dung/ph-12-chot-diem-danh.png)

*Hình 16.12. Thẻ **Điểm danh** đã chốt (thư ký xem): số người có mặt, đi trễ, vắng; dấu **Đã chốt điểm danh** kèm người chốt, giờ chốt; nút **Mở lại điểm danh**, **In danh sách dự họp**, **Xuất Excel**. Người chưa điểm danh thành **Vắng** (**Không điểm danh**), người đã báo vắng ghi kèm lý do (giả lập).*

**In và xuất danh sách dự họp** (người tổ chức, chủ trì, thư ký; cuộc họp chưa hủy), ở thẻ **Điểm danh**:

- **In danh sách dự họp**: mở bản PDF (A4 dọc) **Danh sách thành viên dự họp**: tên cuộc họp, thời gian, địa điểm, chủ trì, thư ký, bảng người có tên (họ tên, khoa/phòng, điểm danh, ghi chú, cột **Ký tên**), chỗ ký của chủ trì và thư ký. In trước giờ họp để lấy chữ ký trên giấy, hoặc in sau khi chốt để lưu hồ sơ (bản in ghi đã chốt điểm danh hay chưa). Bấm **Tải PDF** để lưu file, ví dụ `danh-sach-du-hop-20261202-0800.pdf`.
- **Xuất Excel**: tải file `danh-sach-du-hop-….xlsx` có từng người: khoa/phòng, mời theo cách nào (chủ trì, thư ký ghi rõ vai trò), câu trả lời, điểm danh, giờ đến, số phút đi trễ, cách điểm danh, người ghi, ghi chú; trang **Thông tin xuất** ghi cuộc họp, thời gian, địa điểm, chủ trì, thư ký, số người và người xuất.

![Danh sách thành viên dự họp in ra](huong-dan-su-dung/ph-13-danh-sach-du-hop.png)

*Hình 16.13. Bản in **Danh sách thành viên dự họp** sau khi chốt: tên cơ quan lấy ở **Cấu hình hệ thống**, bảng người có tên có cột **Ký tên**, dòng tổng số người, giờ chốt, chỗ ký của chủ trì và thư ký (giả lập).*

### 16.11. Biên bản cuộc họp và file đính kèm

Thư ký ghi biên bản, chủ trì duyệt (quyết định 85c). Biên bản ghi được từ giờ bắt đầu cuộc họp. Bản nháp và bản chờ duyệt chỉ người tổ chức, chủ trì, thư ký xem được; biên bản đã duyệt thì mọi người có tên trong cuộc họp xem được, kể cả file đính kèm.

**Thư ký (hoặc người tổ chức)**, ở thẻ **Biên bản cuộc họp** của trang cuộc họp:

1. Gõ **Nội dung cuộc họp** (diễn biến, ý kiến; tối đa 20.000 ký tự) và **Kết luận** (tối đa 4.000 ký tự). Bấm **Lưu nháp** để lưu dần.
2. **File đính kèm** (báo cáo, tờ trình, ảnh…): bấm **Đính kèm file**, chọn một hoặc nhiều file (PDF, Word, Excel, PowerPoint, ảnh JPG, PNG; tối đa 10 MB mỗi file, 20 file mỗi biên bản). Thanh tiến độ ghi file đang tải. Bấm tên file để tải về; bấm nút thùng rác ở dòng của file rồi **Bỏ file** để bỏ (chỉ khi biên bản đang là bản nháp). Chưa có biên bản thì đính kèm file cũng tạo bản nháp.
3. Viết xong thì bấm **Gửi chủ trì duyệt**, rồi bấm **Gửi duyệt** để xác nhận. Phải có nội dung và kết luận (ô còn trống báo đỏ). Biên bản thành **Chờ chủ trì duyệt**; thư ký không sửa được nữa.

**Chủ trì**:

1. Biên bản chờ duyệt có số trên menu **Cuộc họp của tôi**, dải **Cần chú ý** và chữ **Biên bản chờ bạn duyệt** ở cột **Của tôi**. Mở cuộc họp, đọc biên bản ở thẻ **Biên bản cuộc họp** (dải xanh ghi **Biên bản chờ bạn duyệt**).
2. Đồng ý: bấm **Duyệt biên bản**, rồi bấm **Duyệt** để xác nhận. Biên bản khóa lại; mọi người có tên trong cuộc họp xem được biên bản và file đính kèm.
3. Cần sửa: bấm **Trả lại**, ghi **Lý do trả lại** (bắt buộc), bấm **Trả lại**. Biên bản về bản nháp; thư ký thấy dải vàng **Chủ trì yêu cầu sửa biên bản: …**, sửa rồi gửi lại.
4. Biên bản đã duyệt cần sửa: bấm **Mở lại biên bản**, ghi **Lý do mở lại** (bắt buộc), bấm **Mở lại**. Biên bản về bản nháp; người dự không xem được nữa cho đến khi chủ trì duyệt lại.

![Biên bản chờ chủ trì duyệt](huong-dan-su-dung/ph-14-bien-ban-cho-duyet.png)

*Hình 16.14. Thẻ **Biên bản cuộc họp** (chủ trì xem): thẻ **Chờ chủ trì duyệt**, dải **Biên bản chờ bạn duyệt** với nút **Duyệt biên bản**, **Trả lại**; nội dung, kết luận, người ghi, giờ gửi duyệt; file đính kèm (giả lập).*

**In biên bản**: người xem được biên bản bấm **In biên bản** để mở bản PDF: thời gian, địa điểm, đơn vị tổ chức; thành phần (chủ trì, thư ký, số người có mặt, tên người có mặt, người vắng); nội dung; kết luận; việc giao sau họp (nội dung, người thực hiện, hạn); tài liệu kèm theo; chỗ ký của thư ký và chủ trì. Bản nháp và bản chờ duyệt in ra có ghi trạng thái ở đầu trang; bản đã duyệt ghi chủ trì duyệt và giờ duyệt ở cuối. Bấm **Tải PDF** để lưu file, ví dụ `bien-ban-hop-20261202-0800.pdf`.

![Biên bản cuộc họp in ra](huong-dan-su-dung/ph-15-bien-ban-pdf.png)

*Hình 16.15. Bản in **Biên bản cuộc họp** đã duyệt: thời gian, địa điểm; thành phần và điểm danh; nội dung; kết luận; bảng giao việc; tài liệu kèm theo; chỗ ký của thư ký, chủ trì; dòng ghi đã duyệt (giả lập).*

**Ký số biên bản** (quyết định 96; chỉ có khi quản trị hệ thống đã bật ký số, triển khai mục 5.44). Thẻ **Biên bản cuộc họp** có dải xanh **Biên bản được ký số**. Thư ký và chủ trì cần có **chứng thư số** của mình (số serial và mã PIN do nhà cung cấp chữ ký số cấp).

1. **Thư ký**: viết xong, bấm **Gửi chủ trì duyệt**. Hộp **Ký số và gửi chủ trì duyệt** hiện ra: nhập **Số serial chứng thư số** (chữ và số, không dấu cách; máy nhớ cho lần sau) và **Mã PIN chứng thư số** (phần mềm không lưu), bấm **Ký số và gửi duyệt**. Ký được thì biên bản thành **Chờ chủ trì duyệt**, dòng dưới biên bản ghi **Thư ký ký số: …**. Khi bật ký số, chỉ **thư ký cuộc họp** gửi duyệt được; người tổ chức không phải thư ký vẫn ghi, lưu nháp.
2. **Chủ trì**: bấm **Ký số và duyệt**, nhập serial và mã PIN của mình, bấm **Ký số và duyệt**. Biên bản thành **Đã duyệt** kèm thẻ **Đã ký số**; dòng dưới biên bản ghi **Chủ trì ký số: …**.
3. Sai mã PIN, serial không đúng hoặc chứng thư số hết hạn thì hộp báo đỏ ngay dưới ô; sửa rồi bấm ký lại. Dịch vụ ký số không trả lời thì thử lại sau ít phút hoặc báo quản trị hệ thống. Ký không được thì biên bản giữ nguyên trạng thái.
4. **In biên bản** của biên bản đã ký số mở **file PDF đã ký số** (chữ ký số của thư ký và chủ trì nằm ở chỗ ký cuối biên bản); mở file bằng phần mềm đọc PDF (ví dụ Adobe Acrobat Reader) để xem thông tin chữ ký. Trả lại hoặc mở lại biên bản thì bản đã ký bị bỏ; gửi duyệt lại thì ký lại.

### 16.12. Việc sau họp

Người tổ chức, chủ trì, thư ký giao việc sau họp; người nhận làm, báo xong; người giao xác nhận hoàn thành (quyết định 85c). Mọi người có tên trong cuộc họp xem được các việc ở thẻ **Việc sau họp** của trang cuộc họp; mỗi thao tác được ghi vào **Lịch sử** của việc.

Trang **Phòng họp → Việc sau họp** gom việc của mọi cuộc họp vào hai thẻ: **Việc của tôi** (việc bạn được giao) và **Việc tôi giao, theo dõi** (việc của các cuộc họp bạn tổ chức, chủ trì, làm thư ký).

![Trang Việc sau họp](huong-dan-su-dung/ph-16-viec-sau-hop.png)

*Hình 16.16. Trang **Việc sau họp**, thẻ **Việc tôi giao, theo dõi** (thư ký xem, lọc **Tất cả**): dải **Cần chú ý**, số trên menu; mỗi việc có cuộc họp, ghi chú gần nhất, người thực hiện, hạn và trạng thái (**Quá hạn**, **Sắp đến hạn**, **Người nhận chưa xem**, **Đã báo xong, chờ xác nhận**, **Đang làm**) (giả lập).*

**Giao việc** (người tổ chức, chủ trì, thư ký; từ giờ bắt đầu cuộc họp):

1. Ở thẻ **Việc sau họp** của trang cuộc họp, bấm **Giao việc**.
2. Nhập **Nội dung công việc**, **Yêu cầu chi tiết** (không bắt buộc), chọn **Người thực hiện** (một hoặc nhiều người, trong hoặc ngoài cuộc họp; gõ họ tên để tìm), **Hạn hoàn thành** (từ hôm nay đến 2 năm sau), bấm **Giao việc**.
3. Giao cho nhiều người thì mỗi người nhận một việc riêng. Một cuộc họp giao tối đa 300 việc.

**Người nhận việc**:

1. Việc mới giao chưa xem, việc sắp đến hạn (còn từ 0 đến 2 ngày) và việc quá hạn có số trên menu **Việc sau họp** và dải nhắc ở trang Tổng quan.
2. Bấm **Phòng họp → Việc sau họp**, thẻ **Việc của tôi**. Bấm tên việc để mở: nội dung, cuộc họp, hạn, người giao, yêu cầu chi tiết, file, lịch sử. Mở việc mới thì thẻ **Mới** mất đi (người giao thấy người nhận đã xem).
3. **Ghi tiến độ**: ghi phần việc đã làm vào ô **Tiến độ** (bắt buộc), bấm **Lưu**; việc thành **Đang làm**.
4. **Báo xong**: đính kèm file kết quả trước nếu có (bấm **Đính kèm file** trong việc; tối đa 10 file mỗi việc), bấm **Báo xong**, ghi **Kết quả thực hiện** (bắt buộc), bấm **Báo xong**; việc thành **Đã báo xong, chờ xác nhận**.
5. Người giao trả lại thì việc về **Đang làm**, dải vàng ghi **Người giao trả lại việc: …**; làm tiếp rồi báo xong lại.

![Người nhận mở việc của mình](huong-dan-su-dung/ph-17-viec-cua-toi.png)

*Hình 16.17. Người nhận mở việc ở thẻ **Việc của tôi**: cuộc họp, hạn, trạng thái **Đang làm**, người giao, yêu cầu chi tiết; nút **Ghi tiến độ**, **Báo xong**, **Đính kèm file**; **Lịch sử** của việc (giả lập).*

**Người giao** (người tổ chức, chủ trì, thư ký của cuộc họp), thẻ **Việc tôi giao, theo dõi** có mọi việc của các cuộc họp bạn tổ chức, chủ trì, làm thư ký:

- Việc đã báo xong có số trên menu **Việc sau họp** và dải **Cần chú ý**. Mở việc, bấm **Xác nhận hoàn thành** (ghi chú không bắt buộc), bấm **Xác nhận**; hoặc bấm **Trả lại**, ghi **Lý do trả lại**, bấm **Trả lại**. **Xác nhận hoàn thành** dùng được cả khi người nhận chưa báo xong trên phần mềm.
- **Sửa việc**: đổi nội dung, yêu cầu chi tiết, hạn của việc chưa xong. **Hủy việc**: ghi **Lý do hủy việc**.

![Người giao xác nhận việc đã báo xong](huong-dan-su-dung/ph-18-xac-nhan-viec.png)

*Hình 16.18. Người giao mở việc đã báo xong: dải **Người thực hiện đã báo xong, chờ bạn xác nhận** kèm kết quả; nút **Xác nhận hoàn thành**, **Trả lại**, **Sửa việc**, **Hủy việc**; file kết quả người nhận đính kèm; **Lịch sử** (giả lập).*

Thẻ trạng thái của việc: **Mới giao**, **Đang làm**, **Đã báo xong, chờ xác nhận**, **Đã hoàn thành**, **Đã hủy**; kèm **Quá hạn** (đỏ), **Sắp đến hạn** (cam), **Mới** (việc của bạn chưa xem) hoặc **Người nhận chưa xem**. Ô **Trạng thái** lọc **Chưa xong** (mặc định, gồm cả việc chờ xác nhận), **Đã báo xong, chờ xác nhận**, **Đã hoàn thành**, **Đã hủy**, **Tất cả**; bảng xếp theo hạn, việc gần hạn trước.

### 16.13. Bắt đầu họp, kết thúc họp, đổi giờ họp (thư ký)

Quyết định 95: cuộc họp bắt đầu khi **thư ký (hoặc người tổ chức) bấm Bắt đầu họp**; đi trễ tính từ lúc bấm.

1. **Bắt đầu họp**: nút có từ lúc mở điểm danh (15 phút trước giờ họp). Bấm, chọn **Bắt đầu**. Cuộc họp chuyển **Đang họp**; trang ghi dòng **Diễn biến** (bắt đầu lúc nào, ai bấm). Người điểm danh sau lúc bấm cộng số phút cho phép (mặc định 10 phút) là đi trễ. **Không bấm Bắt đầu thì không ai bị tính đi trễ** (điểm danh vẫn ghi giờ đến).
2. **Kết thúc họp** (đã bắt đầu): bấm, chọn **Kết thúc**. Giờ kết thúc là lúc bấm, điểm danh bằng mã đóng lại; chốt điểm danh, ghi biên bản được ngay (mục 16.10, 16.11). Không bấm thì cuộc họp kết thúc theo giờ hẹn.
3. **Đổi giờ họp** (mọi lúc trước khi kết thúc, kể cả đang họp): bấm **Đổi giờ họp**.
   - Chưa bắt đầu: chọn ngày họp, giờ bắt đầu và kết thúc mới.
   - Đang họp: chỉ chọn **Giờ kết thúc mới** (kéo dài hoặc rút ngắn); muốn dừng ngay thì bấm **Kết thúc họp**.
   - Ghi **Lý do đổi giờ** (bắt buộc), bấm **Đổi giờ**. Phòng đã duyệt được giữ; giờ mới trùng cuộc họp khác cùng phòng thì phần mềm báo ở ô giờ.
   - Người có tên trong cuộc họp thấy thẻ **Có thay đổi** và dải vàng *Giờ họp đã đổi (người đổi, lúc đổi): giờ mới. Lý do: …*.

Chủ trì và người dự không có các nút này.

---

<a id="trinh-ky"></a>

## 17. Trình ký văn bản

Menu **Trình ký văn bản** (quyết định 93) theo dõi một văn bản từ lúc lãnh đạo yêu cầu soạn tới lúc ban hành: ai giao, ai soạn, trình ai ký, hồ sơ đang nằm ở ai, đã nằm bao lâu, ai trả lại vì sao. Mỗi thao tác được ghi thành một mốc thời gian trong **Nhật ký trình ký** của hồ sơ, không sửa, không xóa được.

| Ai | Làm gì | Quyền |
|---|---|---|
| Lãnh đạo, Trưởng khoa/phòng | **Giao soạn văn bản** cho nhân viên (có hạn); ký hồ sơ trình tới mình | Giao soạn văn bản |
| Nhân viên (người soạn) | Nhận việc, đính kèm bản thảo, chọn người ký và **Trình ký**; sửa và trình lại khi bị trả lại | Trình ký văn bản |
| Người ký | **Đồng ý** hoặc **Trả lại** (ghi ý kiến), đính kèm bản đã ký | Trình ký văn bản |
| Văn thư | Đính kèm bản đã đóng dấu, **Ghi số, ban hành**; xem mọi hồ sơ, sổ văn bản đã ban hành | Văn thư: ghi số, ban hành |
| Lãnh đạo theo dõi | Xem mọi hồ sơ trình ký của bệnh viện | Theo dõi trình ký toàn viện |

Phần mềm chưa ký số (SmartCA tạm hoãn): người ký bấm **Đồng ý** trên phần mềm, bản đã ký tay hoặc ký số bên ngoài được đính kèm thành file ở đúng bước ký.

Một hồ sơ đi qua các trạng thái: **Chờ nhận việc** (mới giao) → **Đang soạn** → **Đang trình ký** → **Đã ký duyệt, chờ ban hành** → **Đã ban hành**. Người ký trả lại thì hồ sơ thành **Bị trả lại**, người soạn sửa rồi trình lại (lần trình 2, 3…). Hồ sơ còn chưa ký xong mà quá **Hạn hoàn thành** thì có thẻ đỏ **Quá hạn**.

### 17.1. Trang Trình ký văn bản

Bấm **Trình ký văn bản** trên menu. Số đỏ cạnh tên menu là số hồ sơ đang chờ bạn xử lý.

![Trang Trình ký văn bản](huong-dan-su-dung/tk-01-danh-sach.png)

*Hình 17.1. Trang **Trình ký văn bản**, ngăn **Tôi soạn** (giả lập): mỗi hồ sơ có trích yếu, loại văn bản, mã hồ sơ, trạng thái, hồ sơ đang ở ai và đã chờ bao lâu, hạn.*

Các ngăn:

- **Chờ tôi xử lý**: việc mới giao chờ bạn nhận, hồ sơ bạn đang soạn hoặc bị trả lại, hồ sơ đang chờ bạn ký, và (văn thư) hồ sơ đã ký đủ chờ ban hành.
- **Tôi soạn**: hồ sơ bạn là người soạn.
- **Tôi giao**: hồ sơ bạn giao người khác soạn (chỉ hiện với người có quyền giao soạn).
- **Trình tôi ký**: hồ sơ có tên bạn trong danh sách người ký, kể cả đã ký xong.
- **Tất cả hồ sơ của tôi**: mọi hồ sơ có tên bạn. Văn thư và người có quyền theo dõi toàn viện thấy **Tất cả hồ sơ**.
- **Sổ văn bản đã ban hành**: các văn bản đã ban hành, có số, ký hiệu và ngày văn bản.

Ô **Tìm hồ sơ** tìm theo mã hồ sơ (ví dụ TK-2026-0001), trích yếu hoặc số văn bản; ô **Trạng thái** lọc theo trạng thái. Cột **Đang ở** cho biết hồ sơ nằm ở ai: người soạn, người ký thứ mấy (kèm thời gian đã chờ), hay văn thư. Bấm trích yếu để mở hồ sơ.

Bạn chỉ xem được hồ sơ có tên mình (người giao, người soạn, người ký). Mở hồ sơ của người khác, phần mềm báo **Không tìm thấy hồ sơ**.

### 17.2. Giao soạn văn bản và nhận việc

**Lãnh đạo, Trưởng khoa/phòng giao soạn:**

1. Bấm **Giao soạn văn bản**.
2. Nhập **Trích yếu (tên văn bản)**, chọn **Loại văn bản** (Tờ trình, Kế hoạch, Quyết định, Công văn, Báo cáo, Thông báo, Khác).
3. Chọn **Người soạn**: gõ ít nhất 2 ký tự của họ tên để tìm.
4. Chọn **Hạn hoàn thành** (bắt buộc): ngày văn bản phải được ký duyệt xong.
5. Ghi **Nội dung yêu cầu** (không bắt buộc), bấm **Giao việc**.

![Hộp Giao soạn văn bản](huong-dan-su-dung/tk-02-giao-soan.png)

*Hình 17.2. Trưởng khoa giao bác sĩ soạn tờ trình, hạn 15/12/2026 (giả lập).*

Hồ sơ có mã dạng **TK-năm-số thứ tự** và ở trạng thái **Chờ nhận việc**. Người giao sửa được nội dung và hạn khi hồ sơ chưa trình, và hủy được hồ sơ (phải ghi lý do).

**Người soạn nhận việc:** menu **Trình ký văn bản** có số đỏ; mở hồ sơ ở ngăn **Chờ tôi xử lý**, bấm **Nhận việc**. Giờ nhận việc được ghi vào nhật ký, người giao thấy bạn đã nhận.

**Tự lập hồ sơ (không ai giao):** bấm **Lập hồ sơ trình ký**, nhập trích yếu, loại văn bản; hạn hoàn thành không bắt buộc. Hồ sơ ở ngay trạng thái **Đang soạn**.

### 17.3. Đính kèm bản thảo và trình ký

1. Mở hồ sơ. Ở thẻ **File của hồ sơ**, bấm **Đính kèm bản thảo**, chọn một hoặc nhiều file (PDF, Word, Excel, PowerPoint, ảnh JPG, PNG; tối đa 10 MB mỗi file). Bỏ file đính kèm nhầm bằng nút thùng rác cạnh file.
2. Bấm **Trình ký**.
3. Ở ô **Thêm người ký**, gõ họ tên rồi chọn lần lượt từng người. Người đứng trên ký trước; đổi thứ tự bằng nút mũi tên lên, xuống, bỏ một người bằng nút ✕. Mỗi lần trình tối đa 10 người ký.
4. Ghi **Lời trình** (không bắt buộc), bấm **Trình ký**.

![Hộp Trình ký](huong-dan-su-dung/tk-03-trinh-ky.png)

*Hình 17.3. Chọn người ký theo thứ tự: Trưởng khoa ký trước, Lãnh đạo ký sau (giả lập).*

Phải có ít nhất một bản thảo mới trình được. Hồ sơ đi lần lượt: người thứ nhất đồng ý thì người thứ hai mới nhận. Trong lúc hồ sơ đang trình, người soạn không sửa, không thêm bớt bản thảo; cần sửa thì bấm **Rút hồ sơ về sửa** (ghi lý do), sửa xong trình lại từ đầu.

**Khi bị trả lại:** hồ sơ về ngăn **Chờ tôi xử lý** với trạng thái **Bị trả lại**. Xem ý kiến ở thẻ **Tiến trình ký**, đính kèm bản thảo đã sửa (bản của lần trình trước vẫn được giữ để đối chiếu), bấm **Trình ký lại**. Phần mềm gợi ý sẵn những người ký của lần trước; bạn đổi được danh sách và thứ tự.

### 17.4. Ký duyệt: Đồng ý hoặc Trả lại

1. Hồ sơ tới lượt bạn thì menu có số đỏ. Mở hồ sơ ở ngăn **Chờ tôi xử lý**; dải xanh đầu trang ghi **Hồ sơ đang chờ bạn ký**.
2. Bấm tên file ở mục **Bản thảo** để tải về xem.
3. Nếu có bản đã ký (ký tay rồi quét, hoặc ký số bên ngoài), bấm **Đính kèm bản đã ký** ở bước của bạn trong thẻ **Tiến trình ký**. Đính kèm trước hoặc sau khi bấm Đồng ý đều được (tới khi văn bản ban hành). Người ký ký trên giấy thì người soạn hoặc văn thư đính kèm giúp bản đã ký vào bước đã đồng ý.
4. Bấm **Đồng ý** (ý kiến không bắt buộc): hồ sơ chuyển tới người ký kế tiếp; bạn là người ký cuối thì hồ sơ chuyển văn thư.
5. Hoặc bấm **Trả lại** và ghi **Ý kiến trả lại** (bắt buộc): hồ sơ về người soạn; những người ký sau bạn chưa nhận hồ sơ.

![Hồ sơ đang chờ ký](huong-dan-su-dung/tk-04-nguoi-ky.png)

*Hình 17.4. Hồ sơ ở lượt Trưởng khoa (lần trình 2): các mốc thời gian, nút **Đồng ý**, **Trả lại**; thẻ **Tiến trình ký** ghi từng bước của từng lần trình (nhận lúc nào, quyết định lúc nào, giữ bao lâu, ý kiến, bản đã ký); bản thảo xếp theo lần trình; nhật ký ở cuối (giả lập).*

### 17.5. Văn thư ghi số và ban hành

1. Hồ sơ đã ký đủ có trạng thái **Đã ký duyệt, chờ ban hành** và nằm ở ngăn **Chờ tôi xử lý** của văn thư.
2. Mở hồ sơ, bấm **Đính kèm bản ban hành**, chọn bản đã ký, đóng dấu (bắt buộc có trước khi ban hành).
3. Bấm **Ghi số, ban hành**, nhập **Số, ký hiệu văn bản** và **Ngày văn bản** (không sau hôm nay), bấm **Ban hành**.

![Hộp Ban hành](huong-dan-su-dung/tk-05-ban-hanh.png)

*Hình 17.5. Văn thư ghi số, ký hiệu và ngày văn bản (giả lập).*

Hồ sơ thành **Đã ban hành** và vào ngăn **Sổ văn bản đã ban hành**. Người soạn, người giao, người ký tải được bản ban hành trong hồ sơ.

![Sổ văn bản đã ban hành](huong-dan-su-dung/tk-07-so-van-ban.png)

*Hình 17.6. **Sổ văn bản đã ban hành**: số, ký hiệu, ngày văn bản, trích yếu, người soạn, giờ ban hành (giả lập).*

### 17.6. Theo dõi mốc thời gian và nhật ký

Trang hồ sơ có ba chỗ xem thời gian:

- **Các mốc thời gian**: giao việc (hoặc lập hồ sơ), nhận việc, trình lần đầu, lần trình gần nhất, ký duyệt xong, ban hành, và tổng thời gian từ trình lần đầu tới ký xong.
- **Tiến trình ký**: từng lần trình, từng người ký: nhận hồ sơ lúc nào, đồng ý hoặc trả lại lúc nào, giữ hồ sơ bao lâu, ý kiến, bản đã ký. Người đang giữ hồ sơ có dòng **đã chờ…**.
- **Nhật ký trình ký**: mọi thao tác, **mốc mới nhất ở trên cùng**, kèm người làm và khoảng cách tới mốc liền trước (mốc ngay bên dưới): giao soạn, nhận việc, sửa hồ sơ, đính kèm và bỏ file, trình ký, đồng ý, trả lại, rút hồ sơ, ký duyệt đủ, ban hành, hủy.

![Hồ sơ đã ban hành](huong-dan-su-dung/tk-06-ho-so-da-ban-hanh.png)

*Hình 17.7. Hồ sơ đã ban hành: hai lần trình (lần 1 bị trả lại, lần 2 ký đủ), file theo từng lần, nhật ký đủ các mốc từ giao soạn tới ban hành (giả lập).*

**Hủy hồ sơ:** người giao (hoặc người tự lập hồ sơ) bấm **Hủy hồ sơ** và ghi lý do khi văn bản chưa ban hành. Hồ sơ đã hủy vẫn còn trong danh sách và nhật ký.

**Phân quyền** (quản trị, trang **Quản trị → Vai trò và quyền**, nhóm quyền **Trình ký văn bản**): mọi vai trò nhân viên có sẵn quyền *Trình ký văn bản*; vai trò **Trưởng khoa** có thêm *Giao soạn văn bản*. Gán vai trò **Văn thư** cho người ghi số, ban hành và vai trò **Lãnh đạo (trình ký văn bản)** cho lãnh đạo cần giao việc và theo dõi mọi hồ sơ.

---

<a id="gui-mau-cls"></a>

## 18. Gửi mẫu cận lâm sàng

Menu **Gửi mẫu CLS** (quyết định 118, 119) dành cho các đơn vị gửi mẫu cận lâm sàng tới bệnh viện (phòng khám, cơ sở y tế khác) khi người bệnh **không tới bệnh viện khám**. Trước khi gửi mẫu, đơn vị lập **Phiếu đăng ký thông tin người bệnh** (mẫu QT-KNGT/BM03) cho từng người bệnh ngay trên máy tính, máy tính bảng hoặc điện thoại. Khi mẫu tới, bệnh viện tra phiếu theo số ghi kèm mẫu rồi **nhận mẫu**: mẫu không có phiếu còn hạn thì không nhận. Bệnh viện xem phiếu của các đơn vị, in phiếu theo mẫu và xuất danh sách theo đơn vị gửi mẫu ra Excel, PDF.

| Ai | Làm gì |
|---|---|
| Nhân viên đơn vị gửi mẫu (tài khoản do bệnh viện cấp, gắn với một đơn vị) | Lập, sửa, thu hồi, in phiếu; xuất danh sách phiếu của đơn vị mình. Không thấy phiếu của đơn vị khác và các phần khác của phần mềm |
| Nhân viên bệnh viện có quyền *Xem, in phiếu đăng ký người bệnh gửi mẫu…* | Xem, in phiếu của mọi đơn vị; lọc và xuất danh sách theo đơn vị |
| Nhân viên bệnh viện có quyền *Nhận mẫu…* | Như trên; nhận mẫu theo phiếu |
| Bộ phận nhận mẫu (vai trò **Nhận mẫu CLS**) | Như trên; thêm, sửa, ngưng dùng đơn vị gửi mẫu; đặt hạn nhận mẫu; thu hồi phiếu lập nhầm; hủy nhận mẫu ghi nhầm |
| Quản trị hệ thống | Tạo tài khoản cho đơn vị gửi mẫu |

Mục 18.1 đến 18.5 dành cho **đơn vị gửi mẫu**. Mục 18.6 đến 18.8 dành cho **bệnh viện**.

Mỗi phiếu có số riêng dạng `CLS-2026-000001`. Đơn vị ghi số phiếu kèm theo mẫu gửi tới bệnh viện để bệnh viện đối chiếu.

**Hạn nhận mẫu.** Phiếu có giá trị nhận mẫu trong một số giờ kể từ lúc lập, mặc định **24 giờ** (bệnh viện đặt ở mục 18.8; trang **Phiếu đăng ký** của đơn vị ghi hạn đang dùng). Vì vậy chỉ lập phiếu **không quá 24 giờ trước khi gửi mẫu**. Mỗi phiếu có một trong bốn trạng thái:

| Trạng thái | Nghĩa |
|---|---|
| **Chờ nhận mẫu** | Còn hạn, bệnh viện chưa nhận mẫu. Đơn vị còn sửa, thu hồi được |
| **Quá hạn** | Đã qua hạn mà bệnh viện chưa nhận mẫu: bệnh viện không nhận mẫu theo phiếu này. Đơn vị không sửa được, chỉ thu hồi được; vẫn gửi mẫu thì lập phiếu mới |
| **Đã nhận mẫu** | Bệnh viện đã nhận mẫu theo phiếu. Đơn vị không sửa, không thu hồi được nữa |
| **Đã thu hồi** | Đơn vị (hoặc bộ phận nhận mẫu của bệnh viện) đã thu hồi phiếu, có ghi lý do. Phiếu không dùng được nữa nhưng vẫn giữ trong danh sách |

### 18.1. Đăng nhập, đổi mật khẩu (đơn vị gửi mẫu)

1. Mở địa chỉ phần mềm do bệnh viện cung cấp. Trên máy tính dùng Chrome hoặc Edge bản mới. Trên điện thoại, máy tính bảng dùng Safari (iPhone, iPad) hoặc Chrome (Android).
2. Nhập **Tên đăng nhập** và **Mật khẩu** bệnh viện đã cấp, bấm **Đăng nhập**.
3. Lần đăng nhập đầu tiên, trang **Đổi mật khẩu** tự hiện ra: nhập **Mật khẩu hiện tại** (mật khẩu được cấp), **Mật khẩu mới**, nhập lại ở ô **Nhập lại mật khẩu mới** rồi bấm **Đổi mật khẩu**. Mật khẩu mới dài từ 10 ký tự, có chữ hoa, chữ thường, chữ số và ký tự đặc biệt, không chứa tên đăng nhập.
4. Phần mềm mở trang **Phiếu đăng ký gửi mẫu** của đơn vị bạn. Dưới tên phần mềm ở góc trên bên trái là tên đơn vị gửi mẫu của tài khoản.

Trên điện thoại, máy tính bảng, bấm nút **☰** ở góc trên bên trái để mở menu. Menu của tài khoản đơn vị gửi mẫu chỉ có **Gửi mẫu CLS → Phiếu đăng ký** và **Hỗ trợ** (hướng dẫn này).

<img src="huong-dan-su-dung/cls-01-menu-dien-thoai.png" alt="Menu của tài khoản đơn vị gửi mẫu trên điện thoại" width="300">

*Hình 18.1. Menu trên điện thoại của tài khoản đơn vị gửi mẫu: dưới tên phần mềm là tên đơn vị, cuối menu là tên người dùng và nút **Đăng xuất**.*

Lưu ý:

- Nhập sai mật khẩu 5 lần thì tài khoản bị tạm khóa (mặc định 15 phút). Quên mật khẩu, hoặc cần mở khóa ngay: liên hệ bệnh viện để được đặt lại mật khẩu.
- Đổi mật khẩu bất cứ lúc nào: bấm tên tài khoản ở cuối menu, chọn **Tài khoản của tôi**, nhập ở thẻ **Đổi mật khẩu**. Trang này cũng ghi đơn vị gửi mẫu của tài khoản.
- Mỗi người dùng một tài khoản riêng, không dùng chung: phiếu ghi tên người lập, và mọi lần xem, in, xuất danh sách đều được ghi nhật ký.
- Dùng xong bấm **Đăng xuất** (nút hình cửa ra cạnh tên tài khoản ở cuối menu), nhất là trên máy dùng chung.

### 18.2. Lập phiếu đăng ký

Lập **một phiếu cho mỗi người bệnh, trước khi gửi mẫu** tới bệnh viện, và **không quá hạn nhận mẫu** (mặc định 24 giờ) trước lúc mẫu tới bệnh viện: phiếu lập sớm hơn sẽ quá hạn, bệnh viện không nhận mẫu theo phiếu đó. Trang lập phiếu ghi hạn đang dùng.

1. Ở trang **Phiếu đăng ký gửi mẫu**, bấm **Lập phiếu**.
2. Nhập 12 mục theo đúng thứ tự trên mẫu giấy. Mục có dấu **(\*)** bắt buộc nhập:

   | Mục | Cách nhập |
   |---|---|
   | **1. Họ và tên (\*)** | Ghi đủ họ tên, có dấu |
   | **2. Giới tính (\*)** | Chọn **Nam** hoặc **Nữ** |
   | **3. Ngày sinh (\*)** | Gõ ngày/tháng/năm. Gõ số liền nhau cũng được: `12031985` thành `12/03/1985` |
   | **4. Dân tộc (\*)** | Chọn **Kinh**, hoặc **Khác** rồi ghi rõ (gõ vài chữ để chọn trong danh sách gợi ý) |
   | **5. Tôn giáo (\*)** | Chọn **Phật giáo**, **Không**, **Thiên chúa giáo**, hoặc **Khác** rồi ghi rõ |
   | **6. Trình độ văn hóa** | Ví dụ `12/12` |
   | **7. Số căn cước/mã số định danh cá nhân/số hộ chiếu** | Số căn cước gồm 12 chữ số; phần mềm đối chiếu với năm sinh và giới tính đã nhập và báo ngay nếu không khớp. Số hộ chiếu nhập cả chữ và số |
   | **8. Mã thẻ Bảo hiểm y tế** | 17 ký tự (2 chữ và 15 số); mã thẻ cũ 15 ký tự (2 chữ và 13 số) vẫn nhận |
   | **9. Nghề nghiệp** | |
   | **10. Địa chỉ thường trú (\*)** | |
   | **11. Chỗ ở hiện nay** | Để trống nếu giống địa chỉ thường trú |
   | **12. Số điện thoại liên lạc (\*)** | 8 đến 15 chữ số |

3. Bấm **Lưu phiếu**. Còn mục bắt buộc chưa nhập hoặc nhập sai thì phần mềm báo đỏ ngay dưới mục đó và chuyển tới mục đầu tiên cần sửa.
4. Phần mềm mở phiếu vừa lập, có **số phiếu**, trạng thái **Chờ nhận mẫu** và **Hạn nhận mẫu**. Ghi số phiếu kèm theo mẫu. Bấm **In phiếu** nếu cần bản giấy (mục 18.4), bấm **Lập phiếu khác** để lập tiếp cho người bệnh sau.

<img src="huong-dan-su-dung/cls-02-lap-phieu-dien-thoai.png" alt="Trang Lập phiếu đăng ký trên điện thoại, đã nhập đủ 12 mục" width="300">

*Hình 18.2. Trang **Lập phiếu đăng ký** trên điện thoại: 12 mục theo thứ tự của mẫu giấy, mục có dấu (\*) bắt buộc nhập. Trên máy tính, các mục ngắn xếp thành hai cột.*

**Quét căn cước để nhập nhanh:** bấm **Quét căn cước** ở đầu form, rồi quét mã QR trên thẻ căn cước của người bệnh bằng camera của máy (bấm **Quét bằng camera**), chụp ảnh mã QR (bấm **Chụp ảnh mã QR**), hoặc dùng máy quét mã 2D. Phần mềm điền sẵn họ tên, giới tính, ngày sinh, số căn cước và địa chỉ thường trú; kiểm tra lại rồi nhập các mục còn lại. Ảnh chỉ đọc ngay trên máy, không lưu và không gửi đi.

Trường hợp không lập được phiếu:

- Trang báo **Đơn vị … đã ngưng gửi mẫu**: bệnh viện đã ngưng dùng đơn vị. Phiếu cũ vẫn xem, in được; liên hệ bệnh viện nếu cần dùng lại.
- Trang báo **Tài khoản chưa được gắn với đơn vị gửi mẫu**: liên hệ bệnh viện để gắn tài khoản với đơn vị.

### 18.3. Danh sách phiếu, tìm phiếu

Bấm **Gửi mẫu CLS → Phiếu đăng ký**. Tài khoản đơn vị gửi mẫu chỉ thấy phiếu của đơn vị mình, phiếu mới lập đứng đầu. Trên danh sách, số căn cước và số điện thoại được **che bớt** (ví dụ `0790******23`); mở phiếu mới thấy đủ.

- **Tìm phiếu**: gõ họ tên (không cần gõ dấu, không cần đúng thứ tự: `an nguyen` tìm ra *Nguyễn Văn An*), số phiếu, hoặc đủ số căn cước/số hộ chiếu, rồi nhấn Enter.
- **Lập từ ngày … Đến ngày**: lọc theo ngày lập phiếu.
- **Trạng thái**: mặc định **Chưa thu hồi** (gồm phiếu chờ nhận mẫu, quá hạn, đã nhận mẫu). Chọn **Chờ nhận mẫu**, **Quá hạn**, **Đã nhận mẫu** hoặc **Đã thu hồi** để xem riêng từng loại; bấm dấu ✕ ở ô này để xem tất cả.

Cột **Trạng thái** ghi trạng thái của phiếu, kèm hạn nhận mẫu (phiếu chờ nhận mẫu), giờ bắt đầu quá hạn, hoặc giờ và người nhận mẫu.

Bấm số phiếu (trên điện thoại, máy tính bảng dựng dọc: bấm vào dòng của phiếu) để mở phiếu.

![Danh sách phiếu đăng ký của đơn vị gửi mẫu trên máy tính](huong-dan-su-dung/cls-05-danh-sach-may-tinh.png)

*Hình 18.3. Danh sách phiếu của đơn vị trên máy tính: ô tìm, khoảng ngày lập, trạng thái, nút **Xuất Excel**, **Danh sách PDF**, **In các phiếu**; cột **Trạng thái** ghi hạn nhận mẫu hoặc giờ nhận mẫu. Bảng rộng hơn màn hình thì kéo ngang để xem các cột bên phải.*

<img src="huong-dan-su-dung/cls-04-danh-sach-dien-thoai.png" alt="Danh sách phiếu đăng ký trên điện thoại" width="300">

*Hình 18.4. Trên điện thoại và máy tính bảng dựng dọc, mỗi phiếu là một dòng: họ tên, trạng thái, giới tính, ngày sinh, số phiếu, giờ lập. Bấm vào dòng để mở phiếu.*

### 18.4. Xem, in, sửa, thu hồi phiếu

Trang phiếu hiện trạng thái, đủ 12 mục, đơn vị gửi mẫu, người lập và giờ lập, **Hạn nhận mẫu** (phiếu chờ nhận mẫu, quá hạn) hoặc giờ và người **Nhận mẫu** (phiếu đã nhận mẫu). Các nút ở đầu trang:

- **In phiếu**: mở phiếu dạng PDF đúng mẫu QT-KNGT/BM03, khổ A4. Dùng nút in trên thanh công cụ của PDF, hoặc bấm **Tải PDF** ở cuối cửa sổ rồi in file đã tải. Trên điện thoại, máy tính bảng, nhiều trình duyệt không hiện được PDF ngay trong trang: cửa sổ báo *Trình duyệt trên thiết bị này không hiện được PDF ngay trong trang*, hãy bấm **Tải PDF** rồi mở file bằng ứng dụng xem PDF của máy để xem hoặc in. Bản in ghi hạn nhận mẫu, hoặc giờ bệnh viện đã nhận mẫu; phiếu đã thu hồi, quá hạn có dòng chữ đỏ **ĐÃ THU HỒI** hoặc **ĐÃ QUÁ HẠN NHẬN MẪU**.
- **Sửa**: sửa các mục nhập sai rồi bấm **Lưu thay đổi**. Chỉ tài khoản của đơn vị lập phiếu sửa được, khi phiếu còn **Chờ nhận mẫu**. Sửa phiếu không kéo dài hạn nhận mẫu.
- **Thu hồi phiếu**: dùng khi lập nhầm, lập trùng, hoặc người bệnh không gửi mẫu nữa. Phải ghi **lý do thu hồi**. Thu hồi được khi bệnh viện chưa nhận mẫu (kể cả phiếu đã quá hạn). Phiếu đã thu hồi không sửa, không nhận mẫu được nữa, vẫn nằm trong danh sách (ghi rõ người thu hồi, giờ thu hồi, lý do). Phần mềm không xóa phiếu.
- **Lập phiếu mới từ phiếu này** (phiếu quá hạn, đã thu hồi): mở trang lập phiếu, điền sẵn 12 mục của phiếu này. Kiểm tra lại rồi bấm **Lưu phiếu**: phiếu mới có số mới, hạn nhận mẫu tính từ lúc lưu. Ghi số phiếu mới kèm mẫu.
- **Lập phiếu khác**: lập phiếu cho người bệnh tiếp theo.

Phiếu **Đã nhận mẫu** không sửa, không thu hồi được. Nếu bệnh viện ghi nhận mẫu nhầm phiếu, liên hệ bệnh viện để hủy nhận mẫu.

<img src="huong-dan-su-dung/cls-03-phieu-dien-thoai.png" alt="Trang phiếu đăng ký trên điện thoại" width="300">

*Hình 18.5. Trang phiếu trên điện thoại: các nút ở đầu trang, trạng thái, số phiếu (bấm biểu tượng bên cạnh để chép), đủ 12 mục, người lập, giờ lập và hạn nhận mẫu.*

<img src="huong-dan-su-dung/cls-06-phieu-in.png" alt="Bản in phiếu đăng ký thông tin người bệnh theo mẫu" width="560">

*Hình 18.6. Bản in theo mẫu QT-KNGT/BM03 (phần trên của trang A4): tên đơn vị chủ quản và tên bệnh viện lấy ở Cấu hình hệ thống (trong ảnh là giá trị mẫu), đơn vị gửi mẫu, số phiếu, hạn nhận mẫu, 12 mục, người lập. Chân trang ghi người in và giờ in.*

### 18.5. Xuất danh sách ra Excel, PDF; in nhiều phiếu

Ở trang **Phiếu đăng ký gửi mẫu**, chọn bộ lọc (từ khóa, ngày lập, trạng thái) rồi:

- Bấm **Xuất Excel**: tải file danh sách mọi phiếu khớp bộ lọc (không chỉ trang đang xem), mỗi phiếu một dòng, đủ 12 mục, đơn vị gửi mẫu, số phiếu, ngày lập, người lập, trạng thái (phiếu đã thu hồi ghi kèm lý do), hạn nhận mẫu, giờ và người nhận mẫu. Đầu file ghi bộ lọc đã chọn, hạn nhận mẫu, số phiếu, người xuất và giờ xuất. Mỗi lần xuất tối đa 20.000 phiếu.
- Bấm **Danh sách PDF**: mở danh sách dạng PDF khổ A4 ngang, mỗi đơn vị gửi mẫu một bảng (số thứ tự, số phiếu, họ tên, giới tính, ngày sinh, số căn cước/hộ chiếu, mã thẻ BHYT, điện thoại, địa chỉ thường trú, giờ lập, tình trạng), có số phiếu của từng đơn vị và dòng tổng cộng theo trạng thái. Đầu danh sách ghi bộ lọc; chân trang ghi người xuất, giờ xuất, số trang. In bằng nút in trên thanh công cụ của PDF, hoặc bấm **Tải PDF**. Mỗi lần tối đa 2.000 phiếu; nhiều hơn thì nút mờ đi, hãy lọc hẹp hơn hoặc xuất Excel.
- Bấm **In các phiếu**: mở một file PDF gồm mọi phiếu khớp bộ lọc, mỗi phiếu một trang theo mẫu. Mỗi lần in tối đa 200 phiếu; nhiều hơn thì nút mờ đi, hãy chọn khoảng ngày hẹp hơn.

![Danh sách phiếu đăng ký dạng PDF, mỗi đơn vị gửi mẫu một bảng](huong-dan-su-dung/cls-11-danh-sach-pdf.png)

*Hình 18.7. **Danh sách PDF** (phần trên của trang A4 ngang, dữ liệu giả lập): bộ lọc, mỗi đơn vị gửi mẫu một bảng kèm số phiếu theo trạng thái, cột **Tình trạng** ghi hạn nhận mẫu, giờ nhận mẫu hoặc lý do thu hồi.*

File Excel, danh sách PDF và bản in có đủ số căn cước, số điện thoại của người bệnh: lưu giữ cẩn thận, không gửi qua kênh không an toàn. Mỗi lần xuất, in đều được ghi nhật ký (ai, lúc nào, bộ lọc nào, dạng file, bao nhiêu phiếu).

### 18.6. Bệnh viện: xem phiếu của các đơn vị

Nhân viên bệnh viện có quyền *Xem, in phiếu đăng ký người bệnh gửi mẫu của mọi đơn vị…* hoặc *Nhận mẫu…* (vai trò **Nhận mẫu CLS**, hoặc vai trò khác được quản trị thêm quyền) bấm **Gửi mẫu CLS → Phiếu đăng ký**:

- Danh sách gồm phiếu của **mọi đơn vị**, có cột **Đơn vị gửi mẫu**. Chọn đơn vị ở ô **Đơn vị gửi mẫu** để chỉ xem phiếu của một đơn vị (đơn vị đã ngưng dùng vẫn chọn được để xem phiếu cũ).
- Tìm phiếu theo số phiếu ghi kèm mẫu, họ tên hoặc số căn cước; lọc theo ngày lập, trạng thái như mục 18.3. Ví dụ: chọn **Quá hạn** để xem phiếu đơn vị đã lập mà mẫu chưa tới, **Đã nhận mẫu** và chọn ngày để có danh sách mẫu đã nhận.
- **Xuất Excel**, **Danh sách PDF**, **In các phiếu** theo bộ lọc như mục 18.5. Danh sách xuất ra xếp theo đơn vị gửi mẫu rồi theo giờ lập. Muốn có danh sách của một đơn vị trong một khoảng thời gian: chọn đơn vị, chọn ngày rồi xuất.
- Mở phiếu để xem đủ thông tin và **In phiếu**. Người có quyền nhận mẫu bấm **Nhận mẫu** ngay trên trang phiếu (mục 18.7). Bệnh viện không lập, không sửa phiếu thay đơn vị. Người có quyền *Danh mục đơn vị gửi mẫu; thu hồi phiếu…* bấm **Thu hồi phiếu** (ghi lý do) khi đơn vị lập nhầm.

Mỗi lần mở phiếu, in, xuất danh sách đều ghi vào **Nhật ký hệ thống**.

![Danh sách phiếu đăng ký của mọi đơn vị, tài khoản nhận mẫu của bệnh viện](huong-dan-su-dung/cls-07-benh-vien-danh-sach.png)

*Hình 18.8. Bệnh viện xem phiếu của mọi đơn vị: có cột và ô lọc **Đơn vị gửi mẫu**, nút **Nhận mẫu**, không có nút **Lập phiếu**. Số căn cước, số điện thoại trên danh sách được che bớt.*

### 18.7. Bệnh viện: nhận mẫu

Khi mẫu tới, người nhận mẫu (quyền *Nhận mẫu…*, vai trò **Nhận mẫu CLS**) ghi nhận mẫu theo phiếu đăng ký. Chỉ phiếu **Chờ nhận mẫu** mới nhận được: mẫu không có phiếu, phiếu đã thu hồi, đã quá hạn thì phần mềm báo **Không nhận mẫu** kèm lý do.

1. Bấm **Gửi mẫu CLS → Nhận mẫu** (hoặc nút **Nhận mẫu** ở trang **Phiếu đăng ký**).
2. Gõ số phiếu ghi kèm mẫu vào ô **Số phiếu**, nhấn Enter hoặc bấm **Tìm phiếu**. Gõ đủ số (`CLS-2026-000015`, chữ hoa hay thường đều được) hoặc chỉ số ở cuối (`15`).
3. Đối chiếu thông tin trên màn hình (họ tên, giới tính, ngày sinh, số căn cước, mã thẻ BHYT, đơn vị gửi mẫu) với mẫu, rồi làm theo kết luận phần mềm báo:
   - **Phiếu còn hạn nhận mẫu đến …**: bấm **Nhận mẫu**. Phần mềm ghi giờ nhận, người nhận; ô số phiếu trống lại để nhận mẫu tiếp theo. Các phiếu vừa nhận hiện ở cuối trang.
   - **Không có phiếu đăng ký số …: không nhận mẫu**: kiểm tra lại số ghi kèm mẫu. Mẫu chưa có phiếu thì đề nghị đơn vị gửi mẫu lập phiếu, rồi tra lại theo số phiếu mới.
   - **Không nhận mẫu: phiếu đã quá hạn nhận mẫu …**: đề nghị đơn vị lập phiếu mới (đơn vị bấm **Lập phiếu mới từ phiếu này**), rồi nhận theo số phiếu mới.
   - **Không nhận mẫu: phiếu đã thu hồi …**: phiếu không dùng được nữa (màn hình ghi lý do thu hồi).
   - **Phiếu này đã được nhận mẫu lúc …**: mẫu đã nhận rồi, không nhận lần nữa.

Mẫu không ghi số phiếu: tìm theo họ tên hoặc số căn cước ở trang **Phiếu đăng ký** (lọc **Chờ nhận mẫu**), mở phiếu, bấm **Nhận mẫu** rồi bấm **Nhận mẫu** lần nữa để xác nhận. Có nhiều phiếu cùng số cuối (ví dụ số 15 của hai năm): phần mềm đề nghị gõ đủ số phiếu. Phiếu của đơn vị đã ngưng dùng vẫn nhận mẫu được khi còn hạn (màn hình nhắc đơn vị đã ngưng dùng).

**Hủy nhận mẫu ghi nhầm** (người có quyền *Danh mục đơn vị gửi mẫu; … hủy nhận mẫu ghi nhầm…*): mở phiếu, bấm **Hủy nhận mẫu**, ghi lý do rồi bấm **Hủy nhận mẫu**. Phiếu trở lại **Chờ nhận mẫu** (hoặc **Quá hạn** nếu đã qua hạn). Nhật ký ghi lý do, người và giờ đã nhận mẫu.

Mỗi lần tra phiếu, nhận mẫu, hủy nhận mẫu đều ghi vào **Nhật ký hệ thống**.

![Trang Nhận mẫu, phiếu còn hạn nhận mẫu](huong-dan-su-dung/cls-10-nhan-mau.png)

*Hình 18.9. Trang **Nhận mẫu**: tra theo số phiếu; phiếu còn hạn có nút **Nhận mẫu** và thông tin người bệnh để đối chiếu với mẫu; cuối trang là các phiếu vừa nhận.*

### 18.8. Bệnh viện: đơn vị gửi mẫu, hạn nhận mẫu và tài khoản của đơn vị

**Thêm đơn vị gửi mẫu** (người có quyền *Danh mục đơn vị gửi mẫu; thu hồi phiếu…*):

1. Bấm **Gửi mẫu CLS → Đơn vị gửi mẫu**, bấm **Thêm đơn vị**.
2. Nhập **Mã đơn vị** (ví dụ `DV01`: chữ không dấu, chữ số, tối đa 20 ký tự), **Tên đơn vị**, **Ghi chú** nếu cần (địa chỉ, người liên hệ), bấm **Lưu**.

Bấm **Sửa** để đổi tên, ghi chú, hoặc tắt **Đang dùng** khi đơn vị ngưng gửi mẫu: tài khoản của đơn vị không lập, sửa, thu hồi phiếu được nữa; phiếu đã lập vẫn giữ, vẫn xem, in, xuất được, và bệnh viện vẫn nhận mẫu theo phiếu còn hạn. Bật lại **Đang dùng** thì đơn vị lập phiếu được ngay. Cột **Số tài khoản** cho biết đơn vị đang có bao nhiêu tài khoản. Đơn vị không xóa được, chỉ ngưng dùng.

**Hạn nhận mẫu** (người có quyền *… đặt hạn nhận mẫu*): khung **Hạn nhận mẫu** ở đầu trang **Đơn vị gửi mẫu** ghi số giờ phiếu có giá trị kể từ lúc lập (mặc định 24 giờ). Nhập số giờ mới (từ 1 đến 720) rồi bấm **Lưu hạn nhận mẫu**. Hạn mới có hiệu lực ngay với mọi phiếu chưa nhận mẫu, kể cả phiếu đã lập: tăng hạn thì phiếu vừa quá hạn có thể trở lại chờ nhận mẫu, giảm hạn thì phiếu đang chờ có thể thành quá hạn. Người khác của bệnh viện chỉ xem. Mỗi lần đổi đều ghi nhật ký (giá trị cũ, mới).

![Trang Đơn vị gửi mẫu](huong-dan-su-dung/cls-08-don-vi-gui-mau.png)

*Hình 18.10. Trang **Đơn vị gửi mẫu**: khung **Hạn nhận mẫu**; mã, tên, ghi chú, số tài khoản, trạng thái của từng đơn vị.*

**Tạo tài khoản cho đơn vị** (quản trị hệ thống):

1. Bấm **Quản trị → Người dùng**, bấm **Thêm người dùng**.
2. Nhập **Tên đăng nhập**, **Họ tên** (tên người dùng tài khoản; phiếu ghi tên này ở mục người lập), **Mật khẩu ban đầu**.
3. Ở ô **Vai trò**, chọn **Đơn vị gửi mẫu CLS**. Ô khoa/phòng ẩn đi, thay bằng ô **Đơn vị gửi mẫu**: chọn đơn vị của tài khoản.
4. Bấm **Lưu**, rồi báo tên đăng nhập và mật khẩu ban đầu cho người dùng theo cách an toàn. Người dùng phải đổi mật khẩu ở lần đăng nhập đầu tiên.

<img src="huong-dan-su-dung/cls-09-tai-khoan-don-vi.png" alt="Hộp Thêm người dùng với vai trò Đơn vị gửi mẫu CLS" width="620">

*Hình 18.11. Hộp **Thêm người dùng**: chọn vai trò **Đơn vị gửi mẫu CLS** thì ô khoa/phòng được thay bằng ô **Đơn vị gửi mẫu**.*

Tài khoản đơn vị gửi mẫu:

- chỉ có vai trò **Đơn vị gửi mẫu CLS**, không gán thêm vai trò khác, không thuộc khoa/phòng nào; vai trò này có quyền cố định, không sửa được;
- dùng được từ ngoài mạng bệnh viện, kể cả khi bệnh viện bật giới hạn truy cập theo mạng (mục 8.8) và kể cả lần đăng nhập đầu tiên để đổi mật khẩu được cấp (nhân viên bệnh viện thì phải đăng nhập lần đầu trong bệnh viện);
- chỉ dùng được phần **Gửi mẫu CLS**, **Tài khoản của tôi** và **Hỗ trợ**: không xem được người bệnh, phiếu đồng thuận, nhân viên, khoa/phòng hay bất kỳ dữ liệu nào khác của bệnh viện, và không có tên trong bảng chấm công, danh sách mời họp;
- đổi đơn vị, ngưng sử dụng, đặt lại mật khẩu như tài khoản khác (mục 8.1). Một đơn vị nhiều người dùng thì tạo cho mỗi người một tài khoản.

---

<a id="nhan-dinh-ngoai-tru"></a>

## 19. Phiếu nhận định ban đầu ngoại trú

Phiếu **Sàng lọc và nhận định ban đầu người bệnh ngoại trú** (QT-KNGT/BM10) do **điều dưỡng** lập trên phần mềm **sau khi người bệnh đã được tiếp nhận** (quyết định 137). Mỗi lượt tiếp nhận có một phiếu. Phiếu gồm 3 phần như mẫu giấy: I. Sàng lọc (nguy cơ té ngã, bệnh truyền nhiễm), II. Nhận định ban đầu (lý do đến khám, dị ứng, tâm thần, trở ngại chăm sóc, tình trạng sinh sống, đau, dinh dưỡng), III. Nhu cầu giáo dục sức khỏe.

Ai dùng được:

- **Điều dưỡng** (quyền *Điều dưỡng: lập, sửa, ký hoàn tất, mở lại phiếu nhận định ban đầu ngoại trú*): lập, nhập, ký hoàn tất, mở lại phiếu của khoa/phòng mình.
- **Bác sĩ** (quyền *Bác sĩ: lập, sửa, ký hoàn tất, mở lại phiếu nhận định ban đầu ngoại trú dành cho bác sĩ*): lập và ký **phiếu dành cho bác sĩ** (mục 19.7), xem và in phiếu của điều dưỡng.
- **Trưởng khoa** (quyền *Xem, in phiếu nhận định ban đầu ngoại trú*): xem và in phiếu của khoa/phòng mình.
- Vai trò do bệnh viện tự tạo: quản trị cấp các quyền trên ở **Quản trị → Vai trò** (mục 8.3).

Menu: **Ngoại trú → Nhận định ban đầu**.

### 19.1. Danh sách phiếu

Mở menu **Ngoại trú → Nhận định ban đầu**. Danh sách hiện phiếu của khoa/phòng bạn, phiếu mới nhất ở trên: số phiếu (dạng `NDNT-2026-000001`, phiếu bác sĩ `NDBS-2026-000001`), người bệnh, lượt tiếp nhận, loại phiếu (**Điều dưỡng**, **Bác sĩ**), trạng thái (**Nháp**, **Đã hoàn tất**), người lập, người ký.

- Ô tìm: gõ số phiếu, họ tên, mã người bệnh hoặc số lượt tiếp nhận rồi bấm Enter.
- Lọc theo loại phiếu, trạng thái và theo ngày lập.
- Bấm số phiếu để mở phiếu.

### 19.2. Lập phiếu cho một lượt tiếp nhận

1. Bấm **Lập phiếu nhận định**.
2. **Chọn người bệnh**: gõ **đúng mã người bệnh** hoặc **đủ 12 số CCCD** vào ô tìm rồi bấm Enter, đối chiếu họ tên, ngày sinh và bấm **Chọn**. (Gõ họ tên chỉ tìm được người bệnh đã có phiếu ở khoa/phòng bạn.) Người bệnh mới tiếp nhận, phần mềm chưa có hồ sơ: phần mềm **tự lấy từ HIS** và mở hộp **Lưu hồ sơ người bệnh**; kiểm tra, nhập phần còn thiếu rồi bấm **Lưu và chọn người bệnh**. (Ô **Lấy từ hệ thống bệnh viện** ở trên vẫn dùng được như trước.)
3. **Chọn khoa/phòng** nếu tài khoản của bạn thuộc nhiều khoa/phòng.
4. **Chọn lượt tiếp nhận**: phần mềm đọc từ HIS các lượt tiếp nhận **hôm nay** của người bệnh. Chọn đúng lượt (xem giờ tiếp nhận, nơi tiếp nhận) rồi bấm **Lập phiếu**.

**Khung nhắc "Còn bước trước chưa làm xong"** (quyết định 179) hiện khi chọn lượt và khi mở phiếu còn nháp, nếu lượt khám này:

- chưa có phiếu đăng ký khám bệnh ngoại trú: tiếp đón lập phiếu và cho người bệnh ký;
- có phiếu nhưng người bệnh chưa ký: mời người bệnh ký;
- người bệnh đã ký nhưng phiếu chưa gắn lượt tiếp nhận: tiếp đón chọn lượt tiếp nhận và ký hoàn tất.

Đây là lời nhắc, bạn vẫn lập và ký được phiếu nhận định. Làm xong bước còn thiếu thì tải lại trang, khung nhắc tự mất.

Các trường hợp khác:

- **Lượt đã có phiếu**: dòng đó không chọn được và có liên kết **Mở phiếu …** để mở phiếu đã lập (mỗi lượt tiếp nhận chỉ một phiếu).
- **Lập trễ** (quyết định 183, khi bệnh viện đã đặt số phút): đã quá giờ quy định kể từ lúc tiếp nhận thì hiện ô **Lý do lập trễ**, ghi 5 đến 500 ký tự mới lập được. Phiếu hiện nhãn **Lập trễ** kèm lý do; bản in không có.
- **Quá số ngày được lập bù**: lượt quá cũ, dòng đó không chọn được.
- **Người bệnh không có cân nặng 3 tháng trước**: ở câu *Tỷ lệ % sụt cân trong 3 tháng* của người lớn, tự chọn mức theo lời kể của người bệnh (xem mục 19.4).
- **Hôm nay chưa có lượt tiếp nhận**: người bệnh chưa được tiếp nhận trên HIS. Đề nghị quầy tiếp đón tiếp nhận trước, rồi bấm **Tải lại**. Cần lập cho lượt của ngày khác thì đổi ngày ở ô **Ngày tiếp nhận**.
- **Không lấy được lượt tiếp nhận từ HIS** (HIS hoặc đường kết nối đang lỗi): phần mềm cho lập phiếu **chưa gắn lượt tiếp nhận** nhưng bắt buộc ghi **lý do** (5 đến 500 ký tự). Lý do được in trên phiếu và ghi nhật ký. Khi HIS chạy bình thường thì không dùng được cách này.
- **Bệnh viện đang tắt việc gắn lượt tiếp nhận** (cấu hình hệ thống): lập phiếu thẳng, không cần chọn lượt.

Bạn chỉ lập được phiếu cho khoa/phòng của mình.

![Trang Lập phiếu nhận định, chọn lượt tiếp nhận](huong-dan-su-dung/ndnt-02-chon-luot.png)

*Hình 19.1. Chọn lượt tiếp nhận trong ngày của người bệnh. Lượt đã có phiếu không chọn được, có liên kết mở phiếu đã lập. Dữ liệu trong hình là giả lập.*

### 19.3. Kế thừa thông tin của lần trước

Khi lập phiếu mới, nếu người bệnh đã có **phiếu nhận định đã hoàn tất** ở lần khám trước (ở bất kỳ khoa/phòng nào), phần mềm **điền sẵn các mục ít thay đổi** theo phiếu gần nhất, nếu phiếu đó hoàn tất cách nay không quá **365 ngày** (quản trị đổi được số ngày, mục 8.5):

- Dị ứng (**dị ứng "Có" luôn được điền sẵn**, kể cả khi phiếu cũ đã quá số ngày);
- Trở ngại chăm sóc: ngôn ngữ, nhận thức, giác quan, tôn giáo, văn hóa, vận động;
- Tình trạng sinh sống;
- Chiều cao (chỉ người lớn; **bệnh nhi phải đo lại mỗi lần**);
- **Cân nặng 3 tháng trước**: lấy cân nặng của phiếu lần trước, chỉ khi phiếu đó hoàn tất cách nay khoảng 2 đến 4 tháng.

Đầu phiếu có dòng thông báo *"Đã điền sẵn … mục theo phiếu …"* kèm tên các mục. **Hỏi lại người bệnh và sửa nếu đã thay đổi**; bạn là người chịu trách nhiệm về nội dung phiếu mình ký.

Các mục sau **không** kế thừa, phải nhận định lại mỗi lần: nguy cơ té ngã, sàng lọc bệnh truyền nhiễm, lý do đến khám, tình trạng tâm thần, đau, cân nặng hiện tại, sàng lọc dinh dưỡng, giáo dục sức khỏe.

**Câu Có/Không chọn sẵn "Không".** Phiếu lập mới chọn sẵn **Không** ở mọi câu Có/Không (té ngã, bệnh truyền nhiễm, dị ứng, trở ngại chăm sóc, đau, dinh dưỡng); câu có dữ liệu kế thừa thì theo phiếu lần trước. **Vẫn phải hỏi người bệnh từng câu**, câu nào có thì đổi thành **Có**. Hai câu **Nhu cầu giáo dục sức khỏe** (phòng ngừa té ngã, chăm sóc vết thương) chọn sẵn **Không cần thiết** (quyết định 169): đã hướng dẫn người bệnh, hoặc người bệnh có nguy cơ té ngã, thì đổi thành **Cần thiết**. Riêng câu **Trạng thái tinh thần: đáp ứng phù hợp** để trống vì chọn *Không* ở đó nghĩa là đáp ứng không phù hợp. Phiếu nháp lập trước khi cập nhật giữ nguyên như cũ.

![Phiếu nháp có thông báo các mục đã điền sẵn theo phiếu lần trước](huong-dan-su-dung/ndnt-03-ke-thua.png)

*Hình 19.2. Phiếu mới được điền sẵn các mục ít thay đổi theo phiếu lần trước; kiểm tra lại với người bệnh.*

### 19.4. Nhập nội dung phiếu

- Mục có dấu sao đỏ là bắt buộc. Chọn **Có** ở một câu thì ô **Ghi rõ** hiện ra và cũng bắt buộc; riêng câu **Trạng thái tinh thần: đáp ứng phù hợp** không bắt buộc ghi rõ.
- **Sàng lọc bệnh truyền nhiễm**: trả lời **Có** ở câu 1 thì phải chọn hướng xử trí (chuyển phòng khám sàng lọc, hoặc mang khẩu trang và tiếp tục khám).
- **Đau**: chọn **Có** thì nhập thời điểm bắt đầu, vị trí, điểm đau và thang điểm đã dùng.
- **Dinh dưỡng**: nhập chiều cao (cm), cân nặng (kg); phần mềm **tự tính BMI**. Nhập cân nặng 3 tháng trước (nếu có) thì phần mềm tự tính **% sụt cân** = (cân nặng 3 tháng trước − cân nặng hiện tại) × 100 / cân nặng hiện tại, và tự chọn mức điểm BMI, điểm sụt cân (ô tự chọn bị khóa, có dòng *Tự chọn theo …*). Cân nặng 3 tháng trước **không bắt buộc**; không có thì bạn tự chọn mức sụt cân theo lời kể của người bệnh.
- **Đối tượng sàng lọc dinh dưỡng**: phần mềm **tự xếp** theo số tháng từ tháng sinh đến tháng lập phiếu (không xét ngày): dưới **192 tháng** (16 tuổi) là **Bệnh nhi**, còn lại là **Người lớn**. Bạn không phải chọn; dưới câu này có ghi số tháng tuổi. Xếp sai thì kiểm tra lại **ngày sinh** trong hồ sơ người bệnh. Quản trị đổi được số tháng ở *Cấu hình hệ thống* (mục 8.5). Người lớn trả lời 3 câu và có **tổng điểm**; bệnh nhi trả lời 4 câu PNST và có **số yếu tố nguy cơ**. Phiếu chỉ hiện và in phần của nhóm đó; các phần khác in như nhau.
- Bấm **Lưu nháp** bất cứ lúc nào; phiếu nháp mở lại nhập tiếp được. Bấm **Xem trước PDF** để xem phiếu sẽ in ra thế nào (bản nháp có dòng ghi chú "bản xem trước").

Lập nhầm người bệnh hoặc nhầm lượt tiếp nhận: bấm **Xóa phiếu nháp** (chỉ xóa được phiếu chưa từng ký hoàn tất) rồi lập lại.

![Phần sàng lọc nguy cơ dinh dưỡng với BMI và phần trăm sụt cân tự tính](huong-dan-su-dung/ndnt-04-dinh-duong.png)

*Hình 19.3. Phần sàng lọc dinh dưỡng: BMI, % sụt cân và mức điểm tương ứng do phần mềm tự tính.*

### 19.5. Ký hoàn tất

1. Nhập xong, bấm **Ký hoàn tất**. Còn mục bắt buộc chưa trả lời thì phần mềm đánh dấu đỏ các ô đó và chưa cho ký.
2. Hộp ký hiện ra:
   - Bạn **đã lưu chữ ký mẫu** (mục 1.5): phần mềm dùng chữ ký mẫu, bấm **Ký hoàn tất** là xong. Muốn ký tay lần này thì bấm **Ký tay lần này**.
   - Bạn **chưa có chữ ký mẫu**: ký tay vào khung ký trên màn hình rồi bấm **Ký hoàn tất**.
3. Phiếu chuyển sang **Đã hoàn tất** và **được khóa**. Trên phiếu in có chữ ký, họ tên, chức danh của tài khoản đang đăng nhập và thời điểm ký.

Phiếu này chỉ có chữ ký của điều dưỡng thực hiện; người bệnh không ký.

![Phiếu nhận định đã hoàn tất](huong-dan-su-dung/ndnt-05-hoan-tat.png)

*Hình 19.4. Phiếu đã ký hoàn tất: nội dung bị khóa, có nút **Xem PDF** và **Mở lại để sửa**.*

### 19.6. Xem, in PDF và mở lại phiếu

- **Xem PDF**: mở phiếu rồi bấm **Xem PDF** để xem, tải về hoặc in. Phiếu in song ngữ Việt – Anh, trình bày như mẫu giấy hai trang (câu trả lời dài thì chữ tự thu nhỏ), cuối trang có số phiếu và số lượt tiếp nhận.
- **Xuất PDF ra thư mục** (quyết định 142): ghi PDF của nhiều phiếu đã hoàn tất vào một thư mục trên máy tính. Bấm **Xuất PDF** ở đầu trang danh sách (chỉ hiện khi tài khoản có quyền *Xuất dữ liệu*, ví dụ Trưởng khoa), chọn phiếu rồi bấm **Chọn thư mục và xuất … phiếu**. Cách làm giống xuất phiếu đồng thuận, xem mục 6.4.
- **Mở lại để sửa**: phiếu đã hoàn tất mà cần sửa thì điều dưỡng của khoa/phòng bấm **Mở lại để sửa** và ghi **lý do** (5 đến 500 ký tự). Phiếu về trạng thái Nháp, chữ ký cũ bị bỏ; sửa xong phải **Ký hoàn tất** lại. Người mở lại, thời điểm và lý do được lưu cùng phiếu và ghi nhật ký hệ thống.

Mọi lần xem, lập, sửa, ký, mở lại, xóa, in phiếu đều được ghi **Nhật ký hệ thống**.

### 19.7. Phiếu dành cho bác sĩ

Bác sĩ lập phiếu này **trước khi khám** (quyết định 165). Mỗi lượt tiếp nhận có một phiếu của bác sĩ, riêng với phiếu của điều dưỡng.

1. Bấm **Lập phiếu bác sĩ** ở trang danh sách, hoặc mở phiếu của điều dưỡng rồi bấm **Lập phiếu bác sĩ** (người bệnh được chọn sẵn).
2. Chọn người bệnh, lượt tiếp nhận rồi bấm **Lập phiếu** như mục 19.2.
3. **Mức độ nguy cơ suy dinh dưỡng**: điều dưỡng đã ký phiếu của lượt này thì phần mềm chọn sẵn mức theo tổng điểm và BMI (bệnh nhi: theo số yếu tố nguy cơ PNST). Bác sĩ xem lại, đổi được. Giải pháp dinh dưỡng của mức đang chọn hiện ngay bên dưới.
4. **Tư vấn chế độ ăn** và **Nhu cầu giáo dục sức khỏe khác** chọn sẵn *Không cần thiết*. Mục nào cần thì đổi thành *Cần thiết*, chọn chế độ ăn hoặc ghi rõ nội dung khác.
5. Bấm **Ký hoàn tất** như mục 19.5. Phiếu khóa sau khi ký; cần sửa thì **Mở lại để sửa** kèm lý do.

- Khung nhắc **Còn bước trước chưa làm xong** (mục 19.2) kiểm tra cả phiếu đăng ký khám bệnh và phiếu của điều dưỡng.
- Điều dưỡng **chưa lập hoặc chưa ký**: có khung nhắc màu vàng, bác sĩ tự chọn mức nguy cơ rồi ký bình thường.
- Điều dưỡng ký **sau khi** bác sĩ đã lập phiếu nháp: mở lại phiếu nháp thì thấy mức theo phiếu điều dưỡng, bấm **Dùng mức này** để lấy. Phần mềm không tự đổi mức bác sĩ đã chọn.
- Trẻ sơ sinh dưới 28 ngày tuổi dùng biểu mẫu riêng DD-05 (chưa có trên phần mềm).
- Bác sĩ không sửa được phiếu của điều dưỡng và ngược lại.

---

<a id="hoi-dap"></a>

## 20. Câu hỏi thường gặp

**Không biết dùng một trang, xem hướng dẫn ở đâu?**
Bấm **Hỗ trợ** cuối menu, chọn phần ở mục lục hoặc tìm theo từ khóa (gõ không dấu cũng được). Xem mục 1.7.

**Quét mã điểm danh họp báo "Điện thoại này chưa đăng ký điểm danh"?**
Điểm danh họp dùng chung điện thoại đã đăng ký điểm danh vào/ra: đăng ký ở **Chấm công, nghỉ phép → Điểm danh** (mục 15.5), chờ Phòng TCCB duyệt. Trong lúc chờ, mở **Phòng họp → Điểm danh họp → Hiện mã cá nhân** để thư ký quét.

**Không thấy menu Phòng họp?**
Phần mềm cài trước khi có phòng họp thì vai trò cũ chưa có quyền dùng phòng họp: nhờ quản trị thêm quyền **Tạo cuộc họp, đặt phòng họp…** (`meetings.use`) cho vai trò của bạn ở *Vai trò và quyền* (mục 8.3). Phòng HCQT cần thêm vai trò **Phòng HCQT (phòng họp)**.

**Duyệt đề nghị sửa công báo người đó không có trên bảng chấm công?**
Câu báo ghi rõ bảng nào: tháng, khoa/phòng và kỳ chấm công (kỳ 21 tháng trước đến 20 tháng này, nên ngày 21 trở đi thuộc bảng tháng sau). Bấm **Chấm công, nghỉ phép → Bảng chấm công**, chọn đúng tháng và khoa/phòng trong câu báo, bấm **Thêm nhân viên** (ngay dưới bảng), gõ họ tên, chọn người đó, bấm **Thêm**, rồi bấm **Duyệt** lại ở **Đề nghị sửa công chờ duyệt**. Báo chưa có bảng thì bấm **Tạo bảng chấm công** trước; báo bảng đã gửi Phòng TCCB thì nhờ Phòng TCCB bấm **Trả lại khoa**. Xem mục 15.2, bước 5.

**Tài khoản đã có khoa/phòng chính mà không có tên trên bảng chấm công?**
Làm lần lượt:
1. Bấm **Chấm công, nghỉ phép → Bảng chấm công**, chọn đúng tháng và khoa/phòng, bấm **Cập nhật nhân viên của khoa**: bảng tạo trước khi tài khoản về khoa/phòng thì chưa có tên người đó. Bảng đã gửi Phòng TCCB thì nhờ Phòng TCCB bấm **Trả lại khoa** trước.
2. Vẫn chưa có (người đã bị bỏ khỏi bảng trước đó thì không tự thêm lại): bấm **Thêm nhân viên**, gõ ít nhất 2 ký tự của họ tên, chọn người đó. Khoa/phòng ghi sau họ tên là khoa/phòng chính của tài khoản; sai thì nhờ quản trị sửa ở **Quản trị → Người dùng**.
3. Tìm không ra: nhờ quản trị mở tài khoản ở **Quản trị → Người dùng** và xem tài khoản có ở tab **Ngưng sử dụng** không, có phải tài khoản chỉ có vai trò màn hình không (**Kiosk người bệnh**, **Màn hình theo dõi KQNC**, **Màn hình điểm danh**, **Màn hình phòng họp**). Tài khoản màn hình không phải nhân viên nên không có trên bảng chấm công, lịch trực.

Tài khoản có vai trò **Quản trị hệ thống** có tên trên bảng như mọi nhân viên. Bản cũ bỏ sót tài khoản này: vai trò Quản trị hệ thống có mọi quyền, kể cả quyền màn hình, nên bị coi nhầm là tài khoản màn hình. Đã sửa; sau khi cài bản sửa, bấm **Cập nhật nhân viên của khoa** để thêm vào bảng đang làm.

**Có tên trên bảng chấm công mà không có tên ở trang Theo dõi điểm danh?**
Làm lần lượt:
1. Xem ô **Khoa/Phòng** góc phải trên trang **Theo dõi điểm danh**: chọn khoa/phòng chính của người đó. Trang chỉ ghi nhân viên có khoa/phòng chính là khoa đang chọn; bảng chấm công có thể có thêm người khoa khác được thêm bằng nút **Thêm nhân viên**.
2. Vẫn không có: nhờ quản trị mở tài khoản ở **Quản trị → Người dùng**, xem ô **Khoa/phòng chính** có đúng khoa/phòng không. Sửa xong là có tên ngay, không cần bấm gì thêm.
3. Tài khoản có vai trò **Quản trị hệ thống**, hoặc có thêm vai trò màn hình (ví dụ **Màn hình điểm danh**): bản cũ bỏ sót các tài khoản này ở trang Theo dõi điểm danh. Bảng chấm công vẫn giữ người đã có tên trên bảng từ trước, nên vẫn thấy tên. Đã sửa; sau khi cài bản sửa, tài khoản có tên ngay ở trang Theo dõi điểm danh.

Bản cũ mở sẵn khoa/phòng đầu danh sách theo tên, nên Phòng TCCB và người xem nhiều khoa/phòng dễ xem nhầm khoa khác. Bản sửa mở sẵn khoa/phòng chính của tài khoản, như trang **Bảng chấm công**.

**Ban Giám đốc muốn xem tình hình điểm danh toàn viện?**
Nhờ quản trị mở tài khoản ở **Quản trị → Người dùng**, gán thêm vai trò **Ban Giám đốc (chấm công)** (giữ các vai trò đang có), lưu. Đăng nhập lại, bấm **Chấm công, nghỉ phép → Theo dõi điểm danh**: Dashboard mở sẵn **Toàn viện**, bấm tên khoa/phòng để xem chi tiết (mục 15.7). Vai trò này chỉ xem số liệu: không xem bảng chấm công, không duyệt giải trình.

**Dashboard ghi người nghỉ phép, đi trực là chưa điểm danh?**
Người vắng có lý do không tính là chưa điểm danh khi **mọi buổi phải làm** đều có lý do: đơn nghỉ phép **đã duyệt**, lịch trực **đã duyệt**, hoặc ký hiệu người chấm công đã ghi trên **Bảng chấm công** của khoa/phòng chính (ốm, công tác, học…). Đơn còn chờ duyệt, lịch trực chưa duyệt, nghỉ nửa ngày mà buổi kia không điểm danh, hoặc ghi ký hiệu ở bảng của khoa khác thì người đó vẫn là chưa điểm danh. Duyệt đơn, duyệt lịch hoặc ghi ký hiệu xong, Dashboard đổi ở lần tự cập nhật sau (15 giây).

**Giải trình, đề nghị sửa công của mình không có nút Chấp nhận, Duyệt?**
Không ai tự duyệt được giải trình đi trễ, về sớm hay đề nghị sửa công của chính mình. Dòng của bạn ghi *Của bạn: người chấm công khác, Trưởng khoa hoặc Phòng TCCB duyệt.* Báo người chấm công khác hoặc Trưởng khoa của khoa/phòng duyệt. Khoa chỉ có một người chấm công thì báo Phòng TCCB: Phòng TCCB duyệt được giải trình, đề nghị của người chấm công và Trưởng khoa (không duyệt của nhân viên khác, việc đó của khoa).

**Không lập được lịch trực của khoa?**
Trang **Lịch trực** chỉ có nút **Lập lịch trực** với người có quyền lập lịch của khoa/phòng đó. Phần mềm cài trước khi có lịch trực thì vai trò **Trưởng khoa** chưa có quyền này: nhờ quản trị thêm quyền **Lập lịch trực của khoa/phòng, gửi Phòng KHTH duyệt** (`duty.plan`) cho vai trò Trưởng khoa, hoặc gán vai trò **Người lập lịch trực khoa/phòng** cho người được giao lập lịch (mục 8.3). Người lập lịch lập được lịch cho khoa/phòng chính và các khoa/phòng thêm của tài khoản (mục 15.9).

**Tôi quên mật khẩu thì làm sao?**
Liên hệ bộ phận CNTT. Quản trị đặt lại mật khẩu tạm (mục 8.1). Bạn đăng nhập bằng mật khẩu tạm rồi đổi mật khẩu mới.

**Tài khoản báo bị tạm khóa?**
Do nhập sai mật khẩu 5 lần. Chờ hết thời gian khóa (mặc định 15 phút), hoặc nhờ quản trị **Mở khóa**.

**Màn hình báo "Hệ thống đang bảo trì"?**
Quản trị đang bảo trì hoặc phòng CNTT đang cài bản mới. Không cần tải lại trang hay đăng nhập lại: chờ đến giờ dự kiến xong, màn hình tự đóng (hoặc tự tải lại trang) khi xong. Dữ liệu đang nhập vẫn giữ trên màn hình. Xem mục 8.7.

**Đăng nhập báo "Đang ở ngoài mạng của bệnh viện"?**
Bệnh viện đã giới hạn: tài khoản của bạn chỉ dùng được trên máy tính, điện thoại kết nối mạng của bệnh viện. Điện thoại đang dùng 4G thì chuyển sang Wi-Fi của bệnh viện. Ở trong bệnh viện mà vẫn bị báo thì báo phòng CNTT (mạng của khoa có thể chưa có trong các dải đã khai báo). Cần dùng từ ngoài bệnh viện: gửi yêu cầu dùng từ ngoài ngay trên trang đăng nhập, hoặc đề nghị quản trị gán vai trò **Truy cập từ ngoài bệnh viện** (mục 1.10).

**Vừa cài bản mới, bấm sang trang khác thì màn hình "Máy chủ đang tạm dừng" hiện vài giây rồi trang tự tải lại?**
Bình thường. Máy đang mở phần mềm từ trước khi cài vẫn chạy giao diện cũ, nên khi mở một trang chưa mở lần nào thì phần mềm tự tải lại để lấy giao diện mới. Nếu còn thấy trang **"Đã xảy ra lỗi – Trang không thể hiển thị"**, bấm **Tải lại trang** (hoặc **Ctrl+F5**); vẫn lỗi thì báo bộ phận CNTT.

**Vì sao tôi không thấy nút "Lấy thông tin"?**
Nút này chỉ có khi bệnh viện đã kết nối hệ thống thông tin người bệnh. Nếu chưa có, hãy quét CCCD hoặc nhập trực tiếp.

**Người bệnh không có CCCD thì sao?**
Nhập trực tiếp vào phần **2. Thông tin người bệnh** ở trang **Tiếp nhận người bệnh**. Số CCCD không bắt buộc.

**Camera không bật khi bấm "Quét bằng camera"?**
Hộp thoại ghi lý do:

- *"Đang mở camera…"* mãi không đổi: trình duyệt đang chờ trả lời câu hỏi quyền dùng camera ở góc trên màn hình. Chọn **Cho phép**.
- *"…chỉ hoạt động khi truy cập qua HTTPS"*: phần mềm đang mở bằng địa chỉ `http://`. Mở bằng địa chỉ `https://` của phần mềm.
- *"Bạn chưa cho phép trang này dùng camera"*: bấm biểu tượng bên trái thanh địa chỉ → **Camera** → **Cho phép**, rồi tải lại trang.
- *"Không tìm thấy camera"*: máy không có webcam hoặc webcam chưa nhận.
- *"Camera đang được ứng dụng khác sử dụng"*: đóng Zalo, Teams, Zoom… rồi thử lại.

Trong lúc chưa dùng được camera: dùng máy quét 2D hoặc nhập tay. Báo bộ phận CNTT nếu vẫn lỗi.

**Camera bật nhưng lâu không nhận mã QR?**
Mã QR trên thẻ CCCD nhỏ (khoảng 1,4 cm), camera phải thấy rõ từng ô của mã:

- Đưa mã QR vào giữa **khung vuông**, cách camera khoảng một gang tay, giữ yên 1–2 giây.
- Hình bị mờ: đưa thẻ ra xa hơn một chút (nhiều webcam không lấy nét được khi để quá gần). Mã quá nhỏ trong khung vuông: đưa lại gần hơn.
- Mặt thẻ bị lóa đèn: nghiêng thẻ một chút. Chỗ tối: bật thêm đèn.
- Mã QR trên VNeID: tăng độ sáng màn hình điện thoại, tránh để màn hình lóa đèn.
- Webcam đời cũ (độ phân giải thấp, không tự lấy nét) có thể vẫn khó đọc mã trên thẻ: dùng máy quét 2D (nhanh và chắc chắn nhất) hoặc nhập tay, và báo bộ phận CNTT.

**Máy tính bảng mở camera trước, muốn dùng camera sau?**
Màn hình nhân viên: bấm **Đổi sang camera sau** dưới khung hình. Kiosk: nhân viên giữ biểu tượng bệnh viện 3 giây, chọn **Camera sau** (mục 3.2). Máy nhớ lựa chọn cho các lần quét sau trên máy đó, nên chỉ cần chọn một lần. Không thấy nút: trình duyệt chỉ cho biết một camera, thử cập nhật trình duyệt rồi mở lại; ở màn hình nhân viên cũng có thể dùng **Chụp ảnh mã QR** (mở ứng dụng camera của máy, thường là camera sau). Sau khi xóa dữ liệu duyệt web, máy dùng lại camera mặc định: bấm đổi lại một lần. Camera sau mờ, không lấy nét được mã QR trên điện thoại, máy tính bảng nhiều ống kính: trình duyệt có thể đã mở ống kính góc siêu rộng; bấm **Đổi sang camera trước** rồi **Đổi sang camera sau**, máy chuyển sang camera sau chính và nhớ cho lần sau.

**Người bệnh có ký trên điện thoại riêng của họ được không?**
Được. Bấm **Mã QR cho người bệnh** (hoặc **Mã QR ký cả bộ**), người bệnh quét mã, nhập ngày sinh của người bệnh rồi ký (mục 2.8, cách 2 và mục 3.1). Điện thoại phải vào được địa chỉ của phần mềm, ví dụ qua Wi-Fi của bệnh viện.

**Người bệnh quét mã QR nhưng điện thoại không mở được trang?**
Thường do điện thoại không vào được mạng của bệnh viện (đang dùng 4G). Nhờ người bệnh bắt Wi-Fi của bệnh viện rồi quét lại, hoặc dùng cách 1 (ký trên máy của bệnh viện).

**Lỡ tải lại trang khi người bệnh đang ký?**
Phiên ký kết thúc, màn hình báo *"Không có phiên ký đang mở"*. Bấm **Đăng nhập**, mở lại phiếu, bấm **Ký trên điện thoại** (hoặc **Ký cả bộ trên điện thoại**) để mở phiên mới. Phiếu chưa bị mất gì.

**Muốn sửa phiếu đã trình ký?**
Nếu phiếu chưa hoàn tất: bấm **Trả về nháp**, sửa, rồi trình ký lại. Chữ ký của người bệnh (nếu đã ký) bị bỏ, phải ký lại. Nếu phiếu đã hoàn tất: nhờ trưởng khoa thu hồi rồi lập phiếu thay thế (mục 4.1, 4.2).

**Vì sao tôi không thấy nút xác nhận trên phiếu?**
Kiểm tra: bạn có đúng vai trò của bước đang chờ không; các bước trước đã xác nhận xong chưa; bạn đã xác nhận một bước khác trên phiếu này chưa (mỗi bước một người khác nhau); phiếu có thuộc khoa của bạn không. Khung xanh trên trang phiếu ghi rõ đang chờ vai trò nào. Nút **Xác nhận** ở danh sách phiếu bấm vào cũng nói rõ: tài khoản chưa có vai trò đó thì nhờ người có vai trò xác nhận, hoặc nhờ quản trị gán thêm vai trò ở **Quản trị → Người dùng** rồi đăng nhập lại.

**Phiếu có trong "Chờ tôi xác nhận" nhưng mở ra không có nút xác nhận?**
Danh sách tính theo bước đang chờ của từng phiếu. Nếu vừa có người khác xác nhận bước đó (hoặc phiếu vừa được trả về nháp), hãy tải lại trang Tổng quan. Nếu vẫn thấy, kiểm tra quyền của bạn với phiếu đó (mục 2.10).

**Hộp ký hoàn tất báo không lấy được danh sách tiếp nhận?**
Bấm **Thử lại**. Nếu vẫn lỗi, báo quản trị. Quản trị có thể tạm tắt **Gắn phiếu với lượt tiếp nhận (HIS)** ở **Cấu hình hệ thống**. Sau khi tắt, bấm **Thử lại** là ký hoàn tất được, không cần tải lại trang.

**Không thấy phiếu mà đồng nghiệp khoa khác lập?**
Bạn chỉ thấy phiếu của khoa mình và phiếu do mình lập. Khi lập phiếu, người lập cần chọn đúng **Khoa của phiếu** (khoa điều trị người bệnh) để khoa đó thấy và xác nhận.

**Tìm người bệnh theo họ tên không ra, dù người bệnh đã có hồ sơ?**
Danh sách người bệnh chỉ có người bệnh có phiếu ở khoa của bạn, phiếu bạn lập hoặc hồ sơ bạn tiếp nhận. Người bệnh khoa khác chuyển đến: tìm bằng đúng mã người bệnh hoặc đủ 12 số CCCD (hoặc quét CCCD), rồi lập phiếu (mục 2.1).

**Tôi làm ở hai khoa, làm sao thấy phiếu của cả hai khoa?**
Nhờ quản trị thêm khoa thứ hai vào ô **Khoa/phòng khác** của tài khoản (mục 8.1), rồi đăng xuất và đăng nhập lại. Sau đó bạn thấy phiếu, báo cáo của cả hai khoa; báo cáo điều dưỡng có ô chọn khoa.

**Không thấy nút thêm khoa/phòng?**
Danh mục khoa/phòng lấy từ HIS (mục 8.4). Khoa mới phải có trên HIS trước; sau đó quản trị bấm **Lấy danh mục từ HIS**. HIS có khoa mà vẫn không lấy về được thì nhờ phòng CNTT kiểm tra câu truy vấn danh mục khoa/phòng.

**Xuất dữ liệu báo "Bạn thao tác quá nhiều lần"?**
Mỗi người được xuất tối đa 10 lần mỗi phút. Chờ một phút rồi thử lại.

**Quét CCCD (hoặc mã QR trên VNeID), địa chỉ hoặc họ tên bị mất dấu, hiện ký tự lạ?**
Máy quét 2D chưa cài chế độ đọc tiếng Việt. Phần mềm tự sửa các chữ máy quét gõ thành ký tự lạ (kiểu *Ä‘Æ°á»ng*). Máy quét bỏ hẳn chữ có dấu (kiểu *ng* thay cho *Đường*, *H Ch Minh* thay cho *Hồ Chí Minh*) thì không sửa được. Địa chỉ không sửa được thì để trống (màn hình nhân viên có cảnh báo, kiosk ghi **Chưa có** hoặc **Đã có trong hồ sơ**) để nhập lại. Họ tên bị mất chữ có dấu mà bệnh viện chưa có hồ sơ thì kiosk mời chọn **Nhập thông tin**. Thử nhanh: bật **Num Lock**, mở Notepad trên máy có máy quét và quét mã QR vào Notepad. Notepad hiện đúng dấu thì máy quét đã ổn. Khắc phục hẳn: bộ phận CNTT cài máy quét xuất ký tự Unicode (tài liệu triển khai, mục 9b), hoặc dùng camera: camera đọc đúng chữ có dấu.

**Kiosk báo đã tạm khóa tra cứu?**
Do nhập mã/CCCD kèm ngày sinh sai 5 lần. Máy mở lại sau 5 phút, hoặc quản trị **Mở khóa** tài khoản kiosk ở **Quản trị → Người dùng** (trạng thái **Tạm khóa tra cứu**). Trong lúc chờ, người bệnh chọn **Nhập thông tin** (không kèm số CCCD) hoặc đến quầy tiếp đón.

**Cột "Bảng của KB" trong hộp Khoa báo cáo và số giường để làm gì?**
Để chọn khoa nào có dòng trong hai bảng **Số lượng BN chờ nhập viện**, **Số lượng người bệnh chưa có giường** trên báo cáo của Khoa Khám bệnh. Tick các khoa nhận người bệnh từ Khoa Khám bệnh rồi bấm **Lưu** (mục 9.4, bước 7). Cột **\*Chưa có giường** của bảng tổng hợp lấy từ bảng này (quyết định 191): khoa không được tick thì ô đó để trống. Báo cáo của khoa được tick không đổi.

**Báo cáo của Khoa Khám bệnh, Khoa Điều trị ban ngày, bộ phận Thủ thuật vẫn hiện mẫu chung?**
Phòng Điều dưỡng chưa chọn mẫu cho khoa: chọn ở cột **Mẫu báo cáo** (mục 9.4, bước 6). Báo cáo của ngày đã lưu từ trước (kể cả bản nháp) giữ mẫu cũ; báo cáo lập sau khi đổi mới theo mẫu mới.

**Hai bảng theo khoa trên báo cáo của Khoa Khám bệnh không có dòng nào, hoặc thiếu khoa?**
Danh sách khoa của hai bảng do Phòng Điều dưỡng tick ở cột **Bảng của KB** (mục 9.4, bước 7). Báo Phòng Điều dưỡng tick thêm khoa; sau đó tải lại trang báo cáo.

**Ô "NB còn sau 16h00" của Khoa Điều trị ban ngày không tự cộng nữa?**
Ô đã được gõ số tay nên phần mềm giữ số đó. Xóa trắng ô rồi bấm ra ngoài ô, ô sẽ tự cộng lại bốn dòng con (cuối mục 9.1).

**Màn hình ký trên máy tính không có nút "Điểm chỉ thay chữ ký"?**
Nút chỉ có khi đủ cả ba điều: bộ phận CNTT đã bật điểm chỉ ở chế độ ký và đã cài máy đọc vân tay cho đúng máy tính đó; phiếu do **chính người bệnh ký** (người đại diện thì ký tay); máy đọc sẵn sàng. Trong hộp **Chuyển sang chế độ ký**, bấm **Kiểm tra** ở dòng **Máy đọc vân tay**: báo khác **Sẵn sàng (…)** thì báo bộ phận CNTT, người bệnh ký tay như thường (mục 2.8, 3.1).

**Không lập được báo cáo điều dưỡng của khoa?**
Kiểm tra: tài khoản có vai trò Điều dưỡng và đúng khoa (quản trị sửa ở mục 8.1); khoa đã có trong danh sách khoa báo cáo (Phòng Điều dưỡng cài ở mục 9.4); ngày báo cáo không sau hôm nay và không quá một năm trước. Báo cáo đã gửi thì phải nhờ Phòng Điều dưỡng trả lại khoa mới sửa được.

**HIS lỗi, mục B hoặc mục D trên bảng tổng hợp để trống?**
Khoa được giao chưa nhập. Xem dòng **Khoa nhập tay khi HIS lỗi** ở ô trên cùng bảng tổng hợp, nhắc khoa còn ghi **chưa nhập** (mục 9.5). Nếu dòng ghi *chưa giao khoa nhập mục B, D*: Phòng Điều dưỡng giao khoa ở mục 9.4.

**Khoa tôi không thấy thẻ "Số liệu HIS khoa nhập khi HIS lỗi"?**
Thẻ chỉ có khi khoa phải gửi báo cáo, hoặc được Phòng Điều dưỡng giao nhập chỉ số mục B, D (mục 9.4). Tài khoản cần vai trò Điều dưỡng và đúng khoa (quản trị sửa ở mục 8.1).

**Phiếu mới được điền sẵn câu trả lời cũ, có cần kiểm tra không?**
Có. Đây là chức năng kế thừa phiếu lần trước (mục 2.7). Kiểm tra lại từng câu trước khi trình ký. Ý kiến Đồng ý/Không đồng ý, lời xác nhận và chữ ký không được điền sẵn.

**Không thấy menu Nội kiểm đường huyết, hoặc không mở được sổ của khoa?**
Tài khoản cần quyền *Ghi kết quả nội kiểm đường huyết của khoa, gửi sổ tháng* (quản trị thêm cho vai trò ở mục 8.3, ví dụ vai trò Điều dưỡng) và đúng khoa (mục 8.1); đăng xuất rồi đăng nhập lại. Khoa chưa có máy trong danh sách sổ: người phụ trách danh mục của khoa hoặc Khoa HSH khai báo máy đo (mục 11.1). Lãnh đạo, Phòng Điều dưỡng, QLCL chỉ cần xem số liệu: quản trị gán quyền *Xem dashboard nội kiểm đường huyết mọi khoa (chỉ xem)*; menu **Nội kiểm đường huyết** khi đó chỉ có **Dashboard** (mục 11.8).

**Ghi nhầm kết quả nội kiểm mà không còn nút Ghi điều chỉnh?**
Ngày đó Khoa HSH đã xem xét, hoặc khoa đã gửi sổ tháng. Báo Khoa HSH **trả lại ngày** (hoặc trả lại sổ), rồi ghi điều chỉnh có lý do (mục 11.4). Sổ đã được Khoa HSH xác nhận thì không thay đổi được nữa.

**Có kết quả nguy cấp gửi đến khoa mà máy không kêu chuông?**
Kiểm tra lần lượt:

- Đã bấm vào trang ít nhất một lần sau khi mở chưa (trình duyệt chặn âm thanh trước lần bấm đầu), hoặc bấm **Bật chuông** trên dải đỏ.
- Nút trên dải đỏ có đang ghi **Bật tiếng** không (máy này đã tắt tiếng): bấm để nghe lại.
- Loa máy tính đã bật chưa, âm lượng của trình duyệt có bị tắt không.
- QLCL có tắt **Chuông báo** ở thông số vận hành không (mục 12.10).

Dải đỏ chớp tắt vẫn hiện dù không có chuông.

**Màn hình theo dõi tại khoa không đổi, hoặc báo mất kết nối?**
Màn hình tự cập nhật mỗi 15 giây và ghi giờ cập nhật gần nhất. Giờ đó đứng yên thì kiểm tra mạng của máy, rồi bấm F5. Trang đăng nhập hiện ra thì đăng nhập lại bằng tài khoản màn hình của khoa.

**Không thấy menu Kết quả nguy cấp, hoặc không thấy hồ sơ gửi đến khoa?**
Tài khoản cần quyền trong nhóm **Kết quả nguy cấp** (quản trị thêm cho vai trò ở mục 8.3) và phải được đặt đúng khoa (mục 8.1). Khoa báo chọn nhầm khoa nhận thì hồ sơ nằm ở khoa khác: khoa đó bấm **Không phải khoa tôi** để trả lại.

**Thêm lịch kiểm định, bảo hiểm mà ô Thiết bị không có máy cần chọn?**
Ô **Thiết bị** chỉ có thiết bị thuộc loại đã ghi cần loại lịch đang chọn mà chưa có lịch đó (mục 13.8). Kiểm tra: loại của thiết bị đã đánh dấu loại lịch này ở **Cần theo dõi** chưa (phòng quản lý thiết bị: **Danh mục và tham số** → **Loại thiết bị** → **Sửa**, mục 13.7); thiết bị đã có lịch loại này chưa, kể cả lịch tạm ngưng (xem thẻ **Kiểm định, bảo hiểm** trên hồ sơ thiết bị; lịch tạm ngưng thì bấm **Sửa** bật theo dõi lại); thiết bị đã thanh lý thì không lập lịch.

**Một thiết bị không cần kiểm định mà vẫn hiện ở "Chưa lập lịch"?**
Loại của thiết bị đã được đánh dấu cần loại lịch đó. Cả loại không cần thì phòng quản lý thiết bị bỏ đánh dấu ở **Danh mục và tham số** (lịch đã lập vẫn theo dõi tiếp). Chỉ một vài máy không cần (ví dụ máy dự phòng cất kho lâu ngày): lập lịch rồi **tạm ngưng theo dõi** (mục 13.8); lịch tạm ngưng không bị nhắc và thiết bị không còn ở **Chưa lập lịch**.
