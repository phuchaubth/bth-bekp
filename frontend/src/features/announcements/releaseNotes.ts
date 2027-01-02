import type { AnnouncementBlock, AnnouncementContent } from './announcementTypes'

/**
 * Nội dung cập nhật viết cho người dùng phần mềm, mới nhất trước (quyết định 144). `id` là số quyết định trong docs/KE_HOACH_TRIEN_KHAI.md.
 * Làm tính năng mới thì thêm một mục ở đây: nút "Tạo thông báo cập nhật" tự lấy các mục chưa thông báo để soạn sẵn (test
 * releaseNotes.node.test.ts báo lỗi khi quên).
 */
export interface ReleaseNote {
  id: number
  icon: string
  title: string
  items: string[]
}

export const RELEASE_NOTES: readonly ReleaseNote[] = [
  {
    id: 208,
    icon: '🗂️',
    title: 'Nơi lưu trên HIS: nhóm hồ sơ lọc theo loại tài liệu',
    items: [
      'Mẫu phiếu → Nơi lưu trên HIS: chọn loại tài liệu nào thì ô Nhóm hồ sơ chỉ hiện các nhóm của loại đó, đúng như cây bệnh án trên HIS.',
      'Loại không có vị trí cho mẫu phiếu đang chọn thì hiện mờ, không chọn nhầm được.',
    ],
  },
  {
    id: 207,
    icon: '🗂️',
    title: 'Nơi lưu trên HIS: chọn nhóm hồ sơ trước, vị trí lọc theo nhóm',
    items: [
      'Mẫu phiếu → Nơi lưu trên HIS: chọn loại tài liệu, nhóm hồ sơ rồi vị trí. Ô vị trí chỉ hiện các mục bên dưới nhóm đã chọn.',
      'Nhiều mẫu phiếu dùng chung một loại tài liệu được: phần mềm chỉ hỏi lại khi đúng vị trí đó trên HIS đã có file.',
    ],
  },
  {
    id: 206,
    icon: '🚀',
    title: 'Phiếu ký xong tự lên HIS',
    items: [
      'Phiếu đăng ký khám và phiếu nhận định ký xong một lúc thì tự lên HIS, đứng tên người ký (khi quản trị bật). Mỗi người ký liên kết tài khoản HIS một lần ở Tài khoản của tôi.',
      'Trang phiếu có dòng cho biết phiếu đã lên HIS chưa, vì sao chưa.',
      'Trang Đẩy lên HIS: thêm mục Không gửi, thẻ Cần gỡ trên HIS và thẻ Đối chiếu theo ngày. Nút gửi tay vẫn dùng như cũ.',
      'Xuất PDF ghi rõ phiếu nào đã lên HIS.',
    ],
  },
  {
    id: 205,
    icon: '🏥',
    title: 'Giấy cam kết nhập viện lên HIS nằm trong bệnh án nội trú',
    items: [
      'Đẩy lên HIS: giấy cam kết nhập viện vào bệnh án nội trú. HIS chưa có bệnh án thì giấy vẫn ở mục Chưa gửi, khoa làm bệnh án xong thì gửi lại.',
      'Nơi lưu trên HIS: cây bệnh án chia hai nhánh Ngoại trú, Nội trú. Giấy cam kết nhập viện chỉ chọn được nhánh Nội trú, phiếu đăng ký khám và phiếu nhận định chỉ chọn được nhánh Ngoại trú.',
      'Danh sách phiếu: bấm Xác nhận mà chưa đến lượt bạn thì hộp nói rõ phiếu đang chờ vai trò nào.',
    ],
  },
  {
    id: 204,
    icon: '🏥',
    title: 'Giấy cam kết nhập viện nội trú theo bản giấy cập nhật',
    items: [
      'Người bệnh chỉ đọc rồi ký, không còn chọn hình thức khám bệnh; các bước còn lại như cũ.',
      'Bản in gọn 4 trang, thứ tự các phần theo giấy mới.',
    ],
  },
  {
    id: 203,
    icon: '📝',
    title: 'Phiếu đăng ký khám ngoại trú theo bản giấy mới',
    items: [
      'Khi chọn hình thức khám, dưới lựa chọn có thẻ BHYT có dòng ghi người bệnh phải trả những khoản nào.',
      'Bản in trình bày theo tờ giấy mới, mỗi bản tiếng Việt, tiếng Anh 2 trang.',
    ],
  },
  {
    id: 202,
    icon: '🏥',
    title: 'Khoa Cấp cứu: giấy cam kết nhập viện nội trú',
    items: [
      'Menu Nội trú → Giấy cam kết nhập viện nội trú: người bệnh ký trước, nhân viên y tế ký rồi gắn vào lượt tiếp nhận, như phiếu đăng ký khám.',
      'Dân tộc, nghề nghiệp, địa chỉ, điện thoại, thẻ BHYT tự điền từ hồ sơ; bản in song ngữ theo mẫu 40/BV2.',
      'Mẫu phiếu: thêm ô Khoa dùng mẫu này khi sửa thông tin mẫu.',
    ],
  },
  {
    id: 201,
    icon: '🗂️',
    title: 'Mẫu phiếu: chọn nơi lưu trên HIS theo ba bước',
    items: [
      'Trang Nơi lưu trên HIS: xác thực với HIS, lấy danh mục, rồi chọn loại tài liệu và vị trí trên cây bệnh án cho từng mẫu.',
      'Vị trí hiện cả đường dẫn thư mục; HIS bỏ thư mục nào thì trang nhắc chọn lại.',
    ],
  },
  {
    id: 200,
    icon: '🔌',
    title: 'Đẩy PDF lên HIS: câu báo lỗi ghi rõ lý do',
    items: [
      'Không đọc được danh mục, không liên kết được tài khoản HIS hay gửi lỗi thì trong ngoặc có lý do; gửi câu đó cho phòng CNTT.',
      'Chỉ báo sai mật khẩu HIS khi HIS nói là sai.',
    ],
  },
  {
    id: 199,
    icon: '🎨',
    title: 'Danh sách phiếu: nút Xác nhận và Chép thông tin khác màu',
    items: ['Nút Xác nhận nền cam, nút Chép thông tin viền xanh dương, nhìn là phân biệt được ngay.'],
  },
  {
    id: 198,
    icon: '📖',
    title: 'Hỗ trợ: có mục hướng dẫn Chép thông tin',
    items: ['Mục 2.16 của trang Hỗ trợ chỉ từng bước, có hình: chép rồi dán sang HIS, dùng cửa sổ nhỏ, đặt phím tắt.'],
  },
  {
    id: 197,
    icon: '📋',
    title: 'Danh sách phiếu: chép thông tin sang phần mềm khác',
    items: [
      'Nút Chép thông tin ở mỗi dòng mở khung bên phải: nhấn Enter chép lần lượt từng ô, hoặc bấm vào ô nào chép ngay ô đó.',
      'Chép được cả khối, cả phiếu; tự đặt phím tắt cho từng ô; cửa sổ nhỏ luôn nổi trên phần mềm khác.',
    ],
  },
  {
    id: 196,
    icon: '📤',
    title: 'Đẩy PDF phiếu đã ký lên HIS, bản thử nghiệm',
    items: [
      'Trang Đẩy lên HIS trong menu Ngoại trú gửi PDF phiếu đăng ký khám bệnh, phiếu nhận định vào bệnh án của đúng lượt tiếp nhận.',
      'Mỗi nhân viên liên kết tài khoản HIS một lần; mật khẩu không được lưu.',
    ],
  },
  {
    id: 195,
    icon: '🪪',
    title: 'Kiosk báo rõ khi ngày sinh khác hồ sơ',
    items: ['Số CCCD đã có hồ sơ với ngày sinh khác thì kiosk nói rõ và chỉ cách làm tiếp; trên điện thoại ô Số CCCD hiện đủ 12 số.'],
  },
  {
    id: 194,
    icon: '📊',
    title: 'Bảng tổng hợp điều dưỡng: cột Nhập mới',
    items: ['Hai cột Nhập khoa từ PK và Nhập khoa do CK gộp thành một cột Nhập mới; báo cáo của khoa vẫn nhập riêng hai ô.'],
  },
  {
    id: 193,
    icon: '📝',
    title: 'Phiếu đăng ký khám bệnh: sửa chữ chế độ khám',
    items: ['Lựa chọn thứ ba ghi là Khám theo yêu cầu (không có thẻ BHYT).'],
  },
  {
    id: 192,
    icon: '🪪',
    title: 'Kiosk: nhập số CCCD là tự tìm hồ sơ',
    items: ['Mục Nhập thông tin hỏi số CCCD và ngày sinh trước; bệnh viện đã có hồ sơ thì máy tự lấy, chưa có thì nhập tiếp.'],
  },
  {
    id: 191,
    icon: '🛏️',
    title: 'Báo cáo điều dưỡng: số chưa có giường do Khoa Khám bệnh nhập',
    items: ['Khoa Khám bệnh nhập số người bệnh chưa có giường của từng khoa; các khoa khác không nhập dòng này nữa.'],
  },
  {
    id: 190,
    icon: '💼',
    title: 'Phiếu đăng ký khám bệnh: chọn nghề nghiệp trong danh mục',
    items: ['Nghề nghiệp chọn trong danh mục của bệnh viện, gõ vài chữ để tìm, áp dụng cả trên kiosk.'],
  },
  {
    id: 189,
    icon: '💡',
    title: 'Báo cáo điều dưỡng: nhắc dưới hai ô nhập khoa',
    items: ['Nhắc không ghi lại ca đã ghi ở Nhận mới của báo cáo trước, để Số NB hiện tại không bị cộng hai lần.'],
  },
  {
    id: 188,
    icon: '🧮',
    title: 'Báo cáo điều dưỡng: Số NB hiện tại cộng thêm Nhận mới',
    items: [
      'Số NB hiện tại = Số NB ngày hôm trước + nhập khoa + Nhận mới − xuất viện − chuyển khoa.',
      'Người bệnh đã ghi ở Nhận mới thì hôm sau không ghi lại ở hai dòng nhập khoa.',
    ],
  },
  {
    id: 187,
    icon: '📁',
    title: 'Xuất PDF: mọi loại phiếu ngoại trú trong một danh sách',
    items: [
      'Trang Xuất PDF hiện chung phiếu đăng ký khám bệnh và phiếu nhận định của điều dưỡng, bác sĩ; xuất một lần, mỗi mẫu một thư mục con.',
      'Cần xem riêng một loại thì chọn ở đầu trang.',
    ],
  },
  {
    id: 186,
    icon: '⚠️',
    title: 'Ký sai thứ tự thời gian: cảnh báo hoặc chặn',
    items: [
      'Mức Cảnh báo: người ký xác nhận chịu trách nhiệm thì ký được, có ghi nhật ký.',
      'Mức Chặn: phải đề xuất thời gian ký và được duyệt như trước. Quản trị chọn mức cho từng quy định.',
    ],
  },
  {
    id: 185,
    icon: '🕒',
    title: 'Phiếu ngoại trú: đúng thứ tự thời gian',
    items: [
      'Khi quản trị đã bật: phiếu đăng ký khám bệnh ký trước giờ tiếp nhận; phiếu nhận định của điều dưỡng trước giờ khám và trước phiếu bác sĩ; phiếu của bác sĩ trước giờ khám.',
      'Sai thứ tự thì cảnh báo hoặc chặn, tùy bệnh viện chọn.',
    ],
  },
  {
    id: 184,
    icon: '🔔',
    title: 'Nhắc điều dưỡng về phiếu nhận định',
    items: ['Khi quản trị đã bật: nhắc phiếu đã lập mà chưa ký, lượt đã đăng ký khám mà chưa có phiếu.', 'Bấm nút dưới tin để mở phiếu hoặc lập phiếu.'],
  },
  {
    id: 183,
    icon: '📝',
    title: 'Phiếu nhận định: ghi lý do khi lập trễ',
    items: ['Lập quá số phút quy định từ lúc tiếp nhận thì ghi lý do lập trễ; lý do không in ra giấy.', 'Lượt quá số ngày quy định thì không lập bù được.'],
  },
  {
    id: 182,
    icon: '✍️',
    title: 'Duyệt thời gian ký: báo qua Trao đổi nội bộ',
    items: ['Có đề xuất thời gian ký thì người duyệt nhận tin nhắn, điện thoại báo như tin thường.', 'Bấm Mở để duyệt dưới tin để tới trang duyệt.', 'Tin nhắc bác sĩ chưa lập phiếu nhận định cũng báo như tin thường.'],
  },
  {
    id: 181,
    icon: '🩺',
    title: 'Nhắc bác sĩ lập phiếu nhận định',
    items: [
      'Khi quản trị đã bật: bắt đầu khám quá số phút quy định mà chưa có phiếu nhận định của bác sĩ thì bác sĩ nhận tin trong Trao đổi nội bộ.',
      'Bấm Lập phiếu nhận định dưới tin để mở đúng người bệnh.',
    ],
  },
  {
    id: 180,
    icon: '📊',
    title: 'Tổng quan: phiếu ngoại trú theo từng mốc thời gian',
    items: ['Xem số phiếu đã qua, đang chờ ở từng mốc và thời gian thường mất, hôm nay, 7 ngày hoặc 30 ngày.', 'Có biểu đồ theo giờ và mốc của từng phiếu.'],
  },
  {
    id: 179,
    icon: '🔔',
    title: 'Ngoại trú: nhắc bước trước chưa làm xong',
    items: [
      'Lập phiếu nhận định ban đầu: nhắc khi phiếu đăng ký khám bệnh chưa có, người bệnh chưa ký hoặc chưa gắn lượt tiếp nhận.',
      'Phiếu của bác sĩ nhắc thêm khi điều dưỡng chưa ký phiếu nhận định.',
      'Đây là lời nhắc, vẫn lập và ký được phiếu.',
    ],
  },
  {
    id: 178,
    icon: '⏱️',
    title: 'Hạn ký phiếu của nhân viên',
    items: [
      'Khi bệnh viện đặt hạn ký: quá số phút quy định từ lúc tiếp nhận thì phải đề xuất thời gian ký và được duyệt mới ký được.',
      'Người duyệt ghi thêm được ý kiến.',
    ],
  },
  {
    id: 177,
    icon: '💳',
    title: 'Phiếu đăng ký khám bệnh: sửa câu nhắc mã thẻ BHYT',
    items: ['Số 12, 15 hoặc 17 ký tự không còn bị nhắc nhầm.', 'Áp dụng sau khi quản trị phát hành phiên bản mẫu mới.'],
  },
  {
    id: 176,
    icon: '📋',
    title: 'Menu Ngoại trú',
    items: ['Menu Phiếu đồng thuận đổi tên thành Ngoại trú, gồm phiếu đăng ký khám bệnh và phiếu nhận định ban đầu.'],
  },
  {
    id: 175,
    icon: '🛡️',
    title: 'Đăng nhập: chống gửi đăng nhập hàng loạt',
    items: ['Sai mật khẩu nhiều lần thì máy tự kiểm tra thêm một hai giây trước khi đăng nhập, không phải gõ mã.'],
  },
  {
    id: 174,
    icon: '🎓',
    title: 'Phiếu đăng ký khám bệnh: trình độ văn hóa điền sẵn 12/12',
    items: ['Người khác trình độ thì sửa lại, cả trên kiosk.', 'Áp dụng sau khi quản trị phát hành phiên bản mẫu mới.'],
  },
  {
    id: 173,
    icon: '👆',
    title: 'Kiosk: nút trả lời nằm ngay dưới câu hỏi',
    items: ['Các câu chọn, câu xác nhận trên kiosk đưa nút lên trên, không còn nằm sát đáy màn hình.'],
  },
  {
    id: 172,
    icon: '👥',
    title: 'Phiếu đăng ký khám bệnh: chọn dân tộc trong danh sách',
    items: [
      'Kinh được chọn sẵn; bấm Khác thì chọn trong danh sách 54 dân tộc, áp dụng cả trên kiosk.',
      'Áp dụng sau khi quản trị phát hành phiên bản mẫu mới.',
    ],
  },
  {
    id: 171,
    icon: '🌐',
    title: 'Phiếu đăng ký khám bệnh: tự chọn ngôn ngữ, bớt mục địa chỉ',
    items: [
      'Phiếu luôn mở ra bằng tiếng Việt; muốn dùng tiếng Anh thì bấm English. Bản in có cả hai ngôn ngữ.',
      'Chỉ bắt buộc địa chỉ thường trú. Chỗ ở hiện nay để trống thì bản in lấy địa chỉ thường trú.',
      'Mã thẻ BHYT chưa có thì lấy số CCCD; nhập thiếu ký tự thì cảnh báo, vẫn lưu được.',
      'Áp dụng sau khi quản trị phát hành phiên bản mẫu mới.',
    ],
  },
  {
    id: 170,
    icon: '📋',
    title: 'Phiếu đăng ký khám bệnh ngoại trú theo bản giấy mới',
    items: [
      'Người bệnh chọn một trong ba hình thức: khám BHYT, khám theo yêu cầu có dùng thẻ BHYT, khám theo yêu cầu không dùng thẻ BHYT.',
      'Trình độ văn hóa và nghề nghiệp là mục bắt buộc.',
      'Áp dụng sau khi quản trị phát hành phiên bản mẫu mới.',
    ],
  },
  {
    id: 169,
    icon: '📝',
    title: 'Phiếu nhận định ban đầu: bớt mục phải nhập',
    items: [
      'Nhu cầu giáo dục sức khỏe (phòng ngừa té ngã, chăm sóc vết thương) chọn sẵn “Không cần thiết”; có hướng dẫn thì đổi thành “Cần thiết”.',
      'Trạng thái tinh thần đáp ứng phù hợp: không bắt buộc ghi rõ.',
    ],
  },
  {
    id: 168,
    icon: '💉',
    title: 'Báo cáo điều dưỡng: mẫu riêng cho Thủ thuật',
    items: [
      'Mẫu mới chỉ có các dòng bộ phận Thủ thuật cần nhập, không phải nhập số người bệnh nội trú.',
      'Phòng Điều dưỡng chọn mẫu ở "Khoa báo cáo và số giường"; các khoa khác không đổi.',
    ],
  },
  {
    id: 167,
    icon: '🧾',
    title: 'Báo cáo điều dưỡng: thêm dòng chiết tách, sinh thiết',
    items: [
      'NB chiết tách tách thành ba dòng: BC, TBG, TB Lympho.',
      'Thêm Sinh thiết hạch, Sinh thiết da sau Sinh thiết tủy; bảng tổng hợp mục C cũng có hai dòng này.',
      'Báo cáo cũ giữ nguyên số đã nhập.',
    ],
  },
  {
    id: 166,
    icon: '🖊️',
    title: 'Viền ô nhập liệu dễ nhìn hơn',
    items: [
      'Ô gõ chữ, ô số, ô ngày, danh sách chọn, ô đánh dấu có viền xanh dương thay cho xám nhạt.',
      'Ô đang gõ vẫn viền xanh ngọc, ô báo lỗi viền đỏ, ô bị khóa viền xám.',
    ],
  },
  {
    id: 165,
    icon: '🥗',
    title: 'Phiếu nhận định ngoại trú dành cho bác sĩ',
    items: [
      'Bác sĩ vào Nhận định ngoại trú, bấm Lập phiếu bác sĩ, chọn người bệnh và lượt tiếp nhận.',
      'Mức nguy cơ dinh dưỡng điền sẵn theo phiếu điều dưỡng đã ký; bác sĩ xem lại và đổi được.',
      'Tư vấn chế độ ăn, giáo dục sức khỏe chọn sẵn “Không cần thiết”; ký hoàn tất như phiếu điều dưỡng.',
    ],
  },
  {
    id: 164,
    icon: '🗂️',
    title: 'Ngưng sử dụng, xóa hồ sơ người bệnh',
    items: [
      'Quản trị hoặc người được cấp quyền: mở hồ sơ người bệnh, bấm Ngưng sử dụng hoặc Xóa hồ sơ, nhập lý do.',
      'Hồ sơ ngưng không hiện khi tìm và không lập phiếu mới; phiếu đã lập vẫn xem được; mở lại được.',
      'Chỉ xóa được hồ sơ chưa có phiếu nào.',
    ],
  },
  {
    id: 163,
    icon: '🪪',
    title: 'Kiosk báo rõ khi thẻ khác hồ sơ',
    items: [
      'Quét thẻ mà ngày sinh khác hồ sơ cùng số CCCD: kiosk mời người bệnh đến quầy tiếp đón.',
      'Nhân viên so với thẻ thật, sửa ngày sinh trong hồ sơ người bệnh rồi cho quét lại.',
    ],
  },
  {
    id: 162,
    icon: '🔎',
    title: 'Tìm người bệnh mới tiếp nhận nhanh hơn',
    items: [
      'Lập phiếu nhận định, phiếu đồng thuận: gõ mã người bệnh hoặc đủ 12 số CCCD ở ô tìm. Chưa có hồ sơ thì phần mềm tự lấy từ HIS.',
      'Kiểm tra thông tin, bấm Lưu và chọn người bệnh là hiện lượt tiếp nhận.',
    ],
  },
  {
    id: 161,
    icon: '⌨️',
    title: 'Bàn phím kiosk giống bàn phím điện thoại',
    items: [
      'Kiosk màn hình lớn: hàng chữ so le, phím viết hoa, phím 123, phím xóa như điện thoại; gõ được Telex.',
      'Người bệnh không quen Telex vẫn gõ chữ rồi chạm phím dấu ở hàng trên cùng.',
    ],
  },
  {
    id: 160,
    icon: '🪪',
    title: 'Quét căn cước chỉ lấy thông tin trên thẻ',
    items: [
      'Kiosk và màn hình Tiếp nhận người bệnh chỉ điền thông tin đọc từ mã QR, không tra HIS khi quét.',
      'Cần thông tin từ HIS thì nhập mã người bệnh hoặc số CCCD rồi bấm Lấy thông tin như trước.',
    ],
  },
  {
    id: 159,
    icon: '🎉',
    title: 'Giao diện theo dịp lễ, kỷ niệm',
    items: [
      'Đến Tết, Giáng sinh, Ngày Thầy thuốc, kỷ niệm thành lập bệnh viện… menu, trang Tổng quan và trang đăng nhập tự đổi màu, thêm hình.',
      'Quản trị bật, chọn dịp và xem thử ở Cấu hình hệ thống. Màn hình ký, kiosk và màu cảnh báo không đổi.',
    ],
  },
  {
    id: 158,
    icon: '💜',
    title: 'Nút Trao đổi nội bộ dễ thấy hơn',
    items: ['Nút ở góc trên bên phải có nền tím. Có tin ưu tiên chưa đọc thì nút chuyển nền đỏ.'],
  },
  {
    id: 157,
    icon: '🙂',
    title: 'Hình đại diện vui nhộn',
    items: [
      'Bấm tên mình ở cuối menu, chọn Tài khoản của tôi, bấm Chọn hình. Có 70 hình vẽ: nhân viên y tế, nam, nữ, 12 con giáp, thú vui. Không bắt buộc.',
      'Hình hiện trong Trao đổi nội bộ và ở cuối menu. Chưa chọn thì hiện chữ viết tắt của tên, mỗi người một màu.',
      'Chỉ có hình vẽ sẵn: phần mềm không nhận và không lưu ảnh người thật.',
    ],
  },
  {
    id: 156,
    icon: '🩸',
    title: 'Kết quả nguy cấp tự báo qua Trao đổi nội bộ',
    items: [
      'Khi quản trị bật: có kết quả nguy cấp thì nhóm của khoa nhận có tin ưu tiên ngay, bấm Mở hồ sơ để xem.',
      'Đọc tin chưa phải là đã nhận: phải bấm xác nhận đã nhận trong hồ sơ.',
      'Khoa chưa nhận thì phần mềm tự báo người đang trực, Trưởng khoa, rồi Phòng KHTH hoặc trực lãnh đạo.',
      'Vẫn gọi điện báo theo quy trình như trước.',
    ],
  },
  {
    id: 155,
    icon: '🗂️',
    title: 'Tài khoản HIS xếp dạng cây thư mục',
    items: [
      'Danh sách tài khoản xếp theo khoa/phòng, bảng quyền xếp theo phân hệ. Bấm thư mục để mở.',
      'Khi tìm, các thư mục có kết quả tự mở.',
    ],
  },
  {
    id: 154,
    icon: '💬',
    title: 'Trả lời một tin, tìm tin cũ, báo có bản mới',
    items: [
      'Trao đổi nội bộ: bấm Trả lời dưới một tin, người nhận thấy đoạn trích của tin đó.',
      'Bấm nút kính lúp trong cuộc trò chuyện để tìm tin cũ, gõ không dấu cũng được.',
      'Khi có bản mới, phần mềm hiện nút Tải lại. Lưu việc đang làm rồi mới bấm.',
    ],
  },
  {
    id: 153,
    icon: '🖼️',
    title: 'Gửi hình: máy che sẵn thông tin người bệnh',
    items: [
      'Chọn hình ở Trao đổi nội bộ, máy tự che sẵn tên, ngày sinh, mã, số giấy tờ nhận ra được.',
      'Máy có thể bỏ sót, và không nhận ra chữ viết tay, khuôn mặt, mã vạch: xem kỹ cả hình, che thêm rồi mới gửi.',
      'Sửa lỗi hình không hiện ngay, phải kéo mới thấy.',
    ],
  },
  {
    id: 152,
    icon: '🚨',
    title: 'Trao đổi nội bộ: người đang trực, nhóm cấp cứu',
    items: [
      'Nhắn người đang trực: chọn khoa là thấy ai đang trực, không cần nhớ tên.',
      'Tin ưu tiên nhắn riêng chưa ai đọc thì tự chuyển cho người trực còn lại, rồi Trưởng khoa; người gửi thấy tin đã chuyển cho ai.',
      'Gọi nhóm cấp cứu bằng một nút, khi quản trị đã lập nhóm. Vẫn gọi điện thoại theo quy trình.',
    ],
  },
  {
    id: 151,
    icon: '📱',
    title: 'Số trên biểu tượng iPhone',
    items: ['Đọc hết tin Trao đổi nội bộ thì số trên biểu tượng phần mềm mất.', 'Mở phần mềm là máy tự lấy phần nhận thông báo bản mới, không cần tắt, bật lại.'],
  },
  {
    id: 150,
    icon: '🔔',
    title: 'Trao đổi nội bộ: không sót tin',
    items: [
      'Mỗi tin mới đều báo lên điện thoại đã bật thông báo, kể cả khi còn tin chưa đọc.',
      'Biểu tượng phần mềm ở màn hình chính hiện số tin chưa đọc.',
    ],
  },
  {
    id: 149,
    icon: '🔐',
    title: 'Kiểm soát tài khoản HIS',
    items: ['Người được cấp quyền xem danh sách tài khoản HIS và quyền của từng tài khoản (chỉ xem), sau khi phòng CNTT cấu hình.'],
  },
  {
    id: 148,
    icon: '💬',
    title: 'Chat đổi tên thành “Trao đổi nội bộ”',
    items: ['Nút và cách dùng giữ nguyên, chỉ đổi tên. Trên điện thoại nút ghi là “Trao đổi”.'],
  },
  {
    id: 147,
    icon: '📋',
    title: 'Phiếu nhận định ngoại trú: giới hạn kế thừa phiếu cũ',
    items: [
      'Phiếu mới chỉ điền sẵn theo phiếu lần trước còn trong số ngày bệnh viện đặt (mặc định 365). Dị ứng “Có” luôn được điền sẵn.',
      'Bệnh nhi không điền sẵn chiều cao: đo lại mỗi lần khám.',
    ],
  },
  {
    id: 146,
    icon: '📝',
    title: 'Phiếu nhận định ngoại trú: chọn sẵn “Không”',
    items: [
      'Phiếu lập mới chọn sẵn “Không” ở các câu Có/Không. Vẫn phải hỏi người bệnh từng câu, câu nào có thì đổi thành “Có”.',
      'Riêng câu Trạng thái tinh thần để trống, điều dưỡng tự chọn.',
    ],
  },
  {
    id: 145,
    icon: '💬',
    title: 'Trao đổi nội bộ',
    items: [
      'Nhắn tin riêng, theo nhóm hoặc theo khoa/phòng bằng nút Trao đổi nội bộ ở góc trên bên phải (khi bệnh viện đã bật).',
      'Tin ưu tiên, câu trả lời nhanh, Không làm phiền; che thông tin trên hình trước khi gửi.',
      'Không gửi tên, mã hay hình hồ sơ của người bệnh.',
    ],
  },
  {
    id: 144,
    icon: '📢',
    title: 'Thông báo toàn hệ thống',
    items: [
      'Phần mềm hiện hộp thông báo khi có cập nhật hoặc tin mới của bệnh viện.',
      'Bấm "Đã hiểu" thì không hiện lại; bấm "Để sau" thì lần mở sau hiện lại.',
    ],
  },
  {
    id: 143,
    icon: '📊',
    title: 'Trang Tổng quan mới',
    items: ['Trang Tổng quan gom số liệu của các chức năng vào một chỗ.', 'Mỗi người chỉ thấy phần của chức năng mình được cấp quyền.'],
  },
  {
    id: 142,
    icon: '📄',
    title: 'Xuất PDF phiếu nhận định ngoại trú',
    items: ['Xuất nhiều phiếu nhận định ngoại trú ra thư mục trên máy, như phiếu đồng thuận.'],
  },
  {
    id: 141,
    icon: '🖨️',
    title: 'Bản in phiếu nhận định ngoại trú giống mẫu giấy',
    items: ['Phần mềm tự xếp nhóm bệnh nhi hoặc người lớn theo số tháng tuổi và chỉ in phần của nhóm đó.'],
  },
]

/** Mục chưa thông báo. Chưa thông báo cập nhật lần nào thì lấy 3 mục mới nhất. */
export function newNotes(announcedThrough: number | null): readonly ReleaseNote[] {
  return announcedThrough === null ? RELEASE_NOTES.slice(0, 3) : RELEASE_NOTES.filter((note) => note.id > announcedThrough)
}

/** Soạn sẵn thông báo cập nhật từ các mục đã chọn; người quản lý xem, sửa rồi mới đăng. */
export function composeUpdate(notes: readonly ReleaseNote[], packageNumber: number | null): AnnouncementContent {
  const blocks: AnnouncementBlock[] = [
    { type: 'Paragraph', runs: [{ text: 'Phần mềm vừa được cập nhật. Những điểm mới:' }] },
    ...notes.flatMap((note): AnnouncementBlock[] => [
      { type: 'Heading', runs: [{ text: `${note.icon} ${note.title}`, color: 'Blue' }] },
      ...note.items.map((text): AnnouncementBlock => ({ type: 'Bullet', runs: [{ text }] })),
    ]),
    {
      type: 'Paragraph',
      runs: [{ text: 'Chưa thấy tính năng mới? ' }, { text: 'Nhấn Ctrl+F5', bold: true }, { text: ' (điện thoại: đóng phần mềm rồi mở lại).' }],
    },
  ]
  return { title: `Cập nhật phần mềm${packageNumber === null ? '' : ` – gói ${packageNumber}`}`, icon: '🚀', theme: 'blue', blocks }
}
