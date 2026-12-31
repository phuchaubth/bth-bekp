/**
 * Giấy cam kết nhập viện nội trú (quyết định 202) lập và ký bằng cùng các trang với phiếu đăng ký khám bệnh, nhưng có mục menu và danh
 * sách riêng: trang của một phiếu nằm ở đường dẫn nào là theo mã mẫu của phiếu.
 */
export const INPATIENT_TEMPLATE_CODE = '40-BV2'

export const OUTPATIENT_FORMS_PATH = '/phieu-dong-thuan'
export const INPATIENT_FORMS_PATH = '/phieu-nhap-vien'

/** Danh sách có phiếu của mẫu này. */
export const formsPathOf = (templateCode: string) =>
  templateCode === INPATIENT_TEMPLATE_CODE ? INPATIENT_FORMS_PATH : OUTPATIENT_FORMS_PATH

/** Trang của một phiếu. */
export const formPath = (templateCode: string, id: string) => `${formsPathOf(templateCode)}/${id}`

/** Trang tiếp nhận người bệnh mở từ trang lập phiếu (`?tiepTheo=…`): lưu hồ sơ xong thì quay lại đúng trang lập phiếu đó. */
export const OUTPATIENT_INTAKE_NEXT = 'lap-phieu'
export const INPATIENT_INTAKE_NEXT = 'lap-phieu-nhap-vien'

export const createPathAfterIntake = (next: string | null): string | null =>
  next === OUTPATIENT_INTAKE_NEXT
    ? `${OUTPATIENT_FORMS_PATH}/tao-moi`
    : next === INPATIENT_INTAKE_NEXT
      ? `${INPATIENT_FORMS_PATH}/tao-moi`
      : null
