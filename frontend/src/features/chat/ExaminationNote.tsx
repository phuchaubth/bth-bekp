import { Button, Typography } from 'antd'
import { useNavigate } from 'react-router'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { assessmentCreatePath } from '../assessments/assessmentAccess'

/** Dưới tin nhắc bác sĩ lập phiếu nhận định (quyết định 181): mở trang lập phiếu của người bệnh đó, hoặc ghi đã có phiếu. */
export function ExaminationNote({ examination, onLeave }: { examination: { patientId: string; done: boolean }; onLeave: () => void }) {
  const { hasPermission } = useAuth()
  const navigate = useNavigate()
  if (examination.done) {
    return (
      <Typography.Text strong type="success" style={{ display: 'block', fontSize: 12, marginTop: 6 }}>
        Đã có phiếu nhận định của bác sĩ
      </Typography.Text>
    )
  }
  return hasPermission(Permissions.AssessmentsRecordDoctor) ? (
    <Button
      size="small"
      style={{ marginTop: 6 }}
      onClick={() => {
        onLeave()
        void navigate(assessmentCreatePath('Doctor', examination.patientId))
      }}
    >
      Lập phiếu nhận định
    </Button>
  ) : null
}
