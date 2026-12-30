namespace Consent.Domain.Emr;

/// <summary>
/// HIS mà máy chủ đang nối tới để đẩy PDF phiếu đã ký (quyết định 196). Nơi lưu, liên kết tài khoản và lần gửi đều ghi theo HIS này: đổi
/// từ HIS giả lập sang HIS thử nghiệm hay HIS thật thì phải chọn lại nơi lưu, liên kết lại, và phiếu đã gửi thử vẫn là chưa gửi.
/// </summary>
public enum EmrTarget
{
    /// <summary>HIS giả lập ngay trong phần mềm: xem thử màn hình, không gửi gì ra ngoài. Chỉ ở môi trường kiểm thử.</summary>
    Simulated,

    /// <summary>HIS thử nghiệm của bệnh viện. Chỉ ở môi trường kiểm thử.</summary>
    Test,

    /// <summary>HIS đang chạy thật. Chỉ ở môi trường chạy thật.</summary>
    Production,
}

/// <summary>Loại phiếu đẩy được lên HIS.</summary>
public enum EmrFormKind
{
    /// <summary>Phiếu đăng ký khám bệnh và các phiếu người bệnh ký khác.</summary>
    ConsentForm,

    /// <summary>Phiếu nhận định ban đầu ngoại trú (điều dưỡng, bác sĩ).</summary>
    Assessment,
}
