-- Tài khoản SQL RIÊNG để API thông tin người bệnh (PatientInfo.Api) đọc tài khoản HIS và quyền của từng tài khoản (quyết định 149).
-- Không dùng chung với patientinfo_reader: tài khoản đó vẫn bị cấm EXECUTE.
-- Chạy bằng tài khoản quản trị SQL Server của CSDL HIS. Trước khi chạy:
--   1. ĐỌC nội dung thủ tục xem quyền, bảo đảm nó chỉ SELECT (không INSERT, UPDATE, DELETE, không gọi thủ tục có ghi).
--   2. Thay [CSDL_BENH_VIEN], [BANG_TAI_KHOAN], [BANG_NHAN_VIEN], tên các cột và [THU_TUC_XEM_QUYEN] bằng tên thật.
--      Chỉ liệt kê các cột câu truy vấn dùng; KHÔNG cấp cột mật khẩu.
--   3. Thay mật khẩu (≥ 16 ký tự ngẫu nhiên; KHÔNG commit, KHÔNG gửi qua chat).

IF NOT EXISTS (SELECT 1 FROM sys.sql_logins WHERE name = N'his_account_reader')
BEGIN
    CREATE LOGIN [his_account_reader] WITH PASSWORD = N'DOI-MAT-KHAU-NAY-TRUOC-KHI-CHAY', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
END
GO

USE [CSDL_BENH_VIEN];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'his_account_reader')
BEGIN
    CREATE USER [his_account_reader] FOR LOGIN [his_account_reader] WITH DEFAULT_SCHEMA = dbo;
END
GO

GRANT SELECT ON [dbo].[BANG_TAI_KHOAN] ([COT_TEN_DANG_NHAP], [COT_NHAN_VIEN_ID], [COT_HOAT_DONG]) TO [his_account_reader];
GRANT SELECT ON [dbo].[BANG_NHAN_VIEN] ([COT_NHAN_VIEN_ID], [COT_MA_NHAN_VIEN], [COT_HO_TEN], [COT_TEN_KHOA]) TO [his_account_reader];
GRANT EXECUTE ON [dbo].[THU_TUC_XEM_QUYEN] TO [his_account_reader];
GO

-- Chặn ghi trực tiếp (không chặn được lệnh ghi nằm trong thủ tục: vì vậy phải đọc thủ tục ở bước 1).
DENY INSERT, UPDATE, DELETE, ALTER TO [his_account_reader];
GO
