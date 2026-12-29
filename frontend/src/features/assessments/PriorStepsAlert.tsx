import { Alert } from 'antd'
import type { ReactNode } from 'react'
import { Link } from 'react-router'
import type { AssessmentPriorStep } from '../../api/outpatientAssessments'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { assessmentDetailPath } from './assessmentAccess'

const REGISTRATION = 'phiếu đăng ký khám bệnh ngoại trú'

function describe(step: AssessmentPriorStep, createLink: ReactNode): ReactNode {
  const nurse = step.issue === 'NurseUnsigned'
  const number = step.id ? (
    <Link to={nurse ? assessmentDetailPath(step.id) : `/phieu-dong-thuan/${step.id}`}>{step.number}</Link>
  ) : (
    step.number
  )
  switch (step.issue) {
    case 'RegistrationMissing':
      return <>Lượt khám này chưa có {REGISTRATION}: tiếp đón lập phiếu và cho người bệnh ký. {createLink}</>
    case 'RegistrationUnsigned':
      return <>Người bệnh chưa ký {REGISTRATION} {number}: mời người bệnh ký.</>
    case 'RegistrationUnconfirmed':
      return <>Người bệnh đã ký {REGISTRATION} {number} nhưng phiếu chưa gắn lượt tiếp nhận: tiếp đón chọn lượt tiếp nhận và ký hoàn tất.</>
    case 'RegistrationNotAttached':
      return <>Phiếu đăng ký khám bệnh ngoại trú {number} đã hoàn tất nhưng không gắn lượt tiếp nhận: báo tiếp đón kiểm tra.</>
    case 'NurseMissing':
      return <>Chưa có phiếu nhận định ban đầu của điều dưỡng: điều dưỡng lập và ký phiếu.</>
    case 'NurseUnsigned':
      return <>Điều dưỡng chưa ký hoàn tất phiếu nhận định ban đầu {number}.</>
  }
}

/** Nhắc các bước trước còn thiếu khi làm phiếu nhận định ban đầu (quyết định 179). Không chặn: vẫn lập và ký được. */
export function PriorStepsAlert({ steps, patientId }: { steps: AssessmentPriorStep[] | undefined; patientId: string }) {
  const { hasPermission } = useAuth()
  if (!steps?.length) {
    return null
  }
  const createLink = hasPermission(Permissions.ConsentsCreate) && (
    <Link to={`/phieu-dong-thuan/tao-moi?patientId=${patientId}`}>Lập phiếu</Link>
  )
  return (
    <Alert
      type="warning"
      showIcon
      title="Còn bước trước chưa làm xong"
      description={
        <>
          <ul style={{ margin: 0, paddingLeft: 20 }}>
            {steps.map((step) => (
              <li key={step.issue}>{describe(step, createLink)}</li>
            ))}
          </ul>
          Đây là lời nhắc, bạn vẫn lập và ký được phiếu nhận định.
        </>
      }
    />
  )
}
