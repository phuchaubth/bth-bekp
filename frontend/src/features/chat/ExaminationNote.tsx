import { Button, Typography } from 'antd'
import { useNavigate } from 'react-router'
import type { ChatExamination } from '../../api/chat'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { assessmentCreatePath, assessmentDetailPath } from '../assessments/assessmentAccess'

const DONE = {
  DoctorMissing: 'Đã có phiếu nhận định của bác sĩ',
  NurseMissing: 'Đã có phiếu nhận định của điều dưỡng',
  NurseUnsigned: 'Phiếu không còn chờ ký',
}

/** Dưới tin nhắc bác sĩ (quyết định 181), điều dưỡng (quyết định 184): mở trang lập phiếu của người bệnh đó hoặc phiếu chưa ký, hay ghi đã xong. */
export function ExaminationNote({ examination, onLeave }: { examination: ChatExamination; onLeave: () => void }) {
  const { hasPermission } = useAuth()
  const navigate = useNavigate()
  const task = examination.task ?? 'DoctorMissing'
  if (examination.done) {
    return (
      <Typography.Text strong type="success" style={{ display: 'block', fontSize: 12, marginTop: 6 }}>
        {DONE[task]}
      </Typography.Text>
    )
  }
  if (!hasPermission(task === 'DoctorMissing' ? Permissions.AssessmentsRecordDoctor : Permissions.AssessmentsRecord)) {
    return null
  }
  const unsigned = task === 'NurseUnsigned' && examination.assessmentId
  const path = unsigned ? assessmentDetailPath(unsigned) : assessmentCreatePath(task === 'DoctorMissing' ? 'Doctor' : 'Nurse', examination.patientId)
  return (
    <Button
      size="small"
      style={{ marginTop: 6 }}
      onClick={() => {
        onLeave()
        void navigate(path)
      }}
    >
      {unsigned ? 'Mở phiếu' : 'Lập phiếu nhận định'}
    </Button>
  )
}
