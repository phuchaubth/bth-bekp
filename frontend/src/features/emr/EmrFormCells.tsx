import { Flex, Typography } from 'antd'
import { Link } from 'react-router'
import type { EmrFormItem } from '../../api/emr'
import { assessmentDetailPath } from '../assessments/assessmentAccess'
import { formPath } from '../consents/formPaths'
import { branchName } from './folderTree'

// Các ô giống nhau của danh sách phiếu và danh sách cần gỡ trên HIS.

const small = { fontSize: 12 }

/** Số phiếu, bấm để mở phiếu. */
export function EmrFormLink({ form }: { form: Pick<EmrFormItem, 'kind' | 'formId' | 'formNo' | 'templateCode'> }) {
  return (
    <Link
      to={form.kind === 'ConsentForm' ? formPath(form.templateCode, form.formId) : assessmentDetailPath(form.formId)}
      style={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}
    >
      {form.formNo}
    </Link>
  )
}

export function EmrPatientCell({ form }: { form: Pick<EmrFormItem, 'patientName' | 'patientCode'> }) {
  return (
    <Flex vertical>
      <Typography.Text strong>{form.patientName}</Typography.Text>
      <Typography.Text type="secondary" style={small}>
        {form.patientCode ?? 'Chưa có mã y tế'}
      </Typography.Text>
    </Flex>
  )
}

/** Chỗ file nằm (hoặc sẽ nằm) trên HIS: nhánh, thư mục, loại tài liệu. */
export function EmrPlaceCell({ form }: { form: Pick<EmrFormItem, 'documentTypeName' | 'folderName' | 'folderInpatient'> }) {
  return form.documentTypeName ? (
    <Flex vertical>
      <Typography.Text>{`${branchName(form.folderInpatient === true)} › ${form.folderName}`}</Typography.Text>
      <Typography.Text type="secondary" style={small}>
        {form.documentTypeName}
      </Typography.Text>
    </Flex>
  ) : (
    '—'
  )
}
