import { Tag } from 'antd'
import type { AssessmentStatus } from '../../api/outpatientAssessments'
import { assessmentStatusLabels } from './assessmentLogic'

export function AssessmentStatusTag({ status }: { status: AssessmentStatus }) {
  return <Tag color={status === 'Completed' ? 'green' : 'gold'}>{assessmentStatusLabels[status]}</Tag>
}
