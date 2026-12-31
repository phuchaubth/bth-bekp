// Khung chép là mã của trang web (cần kiểu DOM), mẫu phiếu đọc từ thư mục của máy chủ (cần kiểu Node).
/// <reference lib="dom" />
import { readFileSync } from 'node:fs'
import { describe, expect, it } from 'vitest'
import type { TemplateDefinition } from '../../api/consentTemplates'
import { buildCopyGroups, copySteps } from './copyFields'

describe('Chép thông tin giấy cam kết nhập viện nội trú (quyết định 202)', () => {
  it('mẫu 40-BV2: đủ các khối, đúng thứ tự như phiếu đăng ký khám; câu Có/Không về giấy tờ đã nộp không thành ô chép', () => {
    const file = '../backend/src/Consent.Application/ConsentTemplates/Defaults/40-BV2.json'
    const definition = JSON.parse(readFileSync(file, 'utf8')) as TemplateDefinition

    // Dữ liệu giả lập, không phải người thật.
    const groups = buildCopyGroups({
      id: 'f-1',
      formNo: 'PDT-2026-000001',
      status: 'Completed',
      templateName: 'Giấy cam kết nhập viện (giả lập)',
      definition,
      data: {
        ethnicity: 'Kinh',
        nationality: 'vietnam',
        religion: 'buddhism',
        educationLevel: '12/12',
        healthInsuranceNumber: 'GD4790000000125',
        occupation: 'Nông dân',
        permanentAddress: 'Số 5, Đường Thử Nghiệm, Phường Giả Lập, Tỉnh Mẫu',
        contactPhone: '0900 000 555',
        familyName: 'Trần Thị Mẫu (giả lập)',
        familyRelationship: 'Vợ',
        familyPhone: '0900.000.556',
        familyIsEmergencyContact: 'no',
        emergencyName: 'Lê Văn Con (giả lập)',
        emergencyRelationship: 'Con',
        emergencyPhone: '0900000557',
        submittedId: 'yes',
        submittedInsuranceCard: 'no',
        submittedReferral: 'yes',
        submittedOther: 'Phim chụp',
        examType: 'insurance',
      },
      scores: {},
      patient: {
        id: 'p-1',
        patientCode: 'BN000125',
        fullName: 'Nguyễn Văn Thử (giả lập)',
        dateOfBirth: '1985-03-12',
        gender: 'Male',
        citizenId: '001085000123',
        phoneNumber: '0911000000',
        address: null,
      },
      representative: null,
      citizenIdIssueDate: '2022-06-15',
    })

    expect(groups.map((group) => [group.title, copySteps([group]).map((step) => `${step.label}: ${step.value}`)])).toEqual([
      [
        'Hành chính',
        [
          'Mã người bệnh: BN000125',
          'Họ và tên: NGUYỄN VĂN THỬ (GIẢ LẬP)',
          'Giới tính: Nam',
          'Ngày sinh: 12/03/1985',
          'Dân tộc: Kinh',
          'Quốc tịch: Việt Nam',
          'Số nhà, đường: Số 5, Đường Thử Nghiệm',
          'Phường/xã, tỉnh: Phường Giả Lập, Mẫu',
          'Điện thoại: 0900000555',
          'Nghề nghiệp: Nông dân',
          'Số CCCD: 001085000123',
          'Ngày cấp CCCD: 15/06/2022',
        ],
      ],
      ['Người liên hệ', ['Họ tên người nhà: Trần Thị Mẫu (giả lập)', 'Quan hệ người nhà: Vợ', 'Điện thoại người nhà: 0900000556']],
      [
        'Người liên hệ khẩn cấp',
        [
          'Họ tên người liên hệ khẩn cấp: Lê Văn Con (giả lập)',
          'Quan hệ của người liên hệ khẩn cấp: Con',
          'Điện thoại liên hệ khẩn cấp: 0900000557',
        ],
      ],
      ['Thẻ BHYT', ['Mã thẻ BHYT: GD4790000000125']],
      [
        'Thông tin khác trên phiếu',
        [
          'Tôn giáo: Phật giáo',
          'Trình độ văn hóa: 12/12',
          'Chỗ ở hiện nay: Số 5, Đường Thử Nghiệm, Phường Giả Lập, Tỉnh Mẫu',
          'Giấy tờ khác nộp khi nhập viện: Phim chụp',
          'Hình thức khám: Khám Bảo hiểm y tế',
        ],
      ],
    ])
    expect(groups.flatMap((group) => group.empty)).toEqual([])
  })
})
