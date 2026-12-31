import { ArrowLeftOutlined, DeleteOutlined, EditOutlined, FileAddOutlined, FilePdfOutlined, SaveOutlined, SignatureOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Flex, Form, Input, Modal, Popconfirm, Result, Space, Spin, Tag, Typography, type FormInstance } from 'antd'
import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import type { FormData } from '../../api/consentForms'
import { emrKeys } from '../../api/emr'
import { ApiError } from '../../api/http'
import {
  assessmentKeys,
  assessmentsApi,
  useAssessment,
  type AssessmentDetail,
  type AssessmentSignature,
} from '../../api/outpatientAssessments'
import { cannotSignYet, useSubjectSigningTimes } from '../../api/signingTimes'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { DynamicForm } from '../consents/DynamicForm'
import { StaffSignModal } from '../consents/SigningActions'
import { HisStatusLine } from '../emr/HisStatusLine'
import { PdfModal } from '../nursing/NursingReportFields'
import { genderLabels } from '../patients/labels'
import { ProposeSigningTimeButton, SigningTimePanel } from '../signingTimes/ProposeSigningTime'
import { useOrderConfirm } from '../signingTimes/useOrderConfirm'
import { ASSESSMENT_LIST_PATH, assessmentCreatePath, assessmentDetailPath } from './assessmentAccess'
import {
  MISSING_ANSWER,
  NUTRITION_GROUP_KEY,
  NUTRITION_LEVEL_KEYS,
  REASON_MAX,
  REASON_MIN,
  assessmentKindLabels,
  inheritedLabels,
  missingRequired,
  optionLabel,
} from './assessmentLogic'
import { AssessmentStatusTag } from './AssessmentStatusTag'
import { PriorStepsAlert } from './PriorStepsAlert'

/**
 * Phiếu nhận định ban đầu ngoại trú (quyết định 137). Phiếu nháp: điều dưỡng nhập, lưu nháp, ký hoàn tất bằng tài khoản đang đăng
 * nhập (chữ ký mẫu đã lưu hoặc ký tay). Phiếu dành cho bác sĩ (quyết định 165) dùng cùng trang, bác sĩ nhập và ký. Phiếu đã hoàn
 * tất: khóa, xem và in; cần sửa thì mở lại kèm lý do rồi ký lại.
 */
export function AssessmentDetailPage() {
  const { id = '' } = useParams()
  const assessment = useAssessment(id)

  if (assessment.isPending) {
    return <Spin />
  }
  if (assessment.isError) {
    return (
      <Result
        status={assessment.error instanceof ApiError && assessment.error.status === 404 ? '404' : 'error'}
        title={errorMessage(assessment.error)}
        extra={
          <Link to={ASSESSMENT_LIST_PATH}>
            <Button>Về danh sách phiếu nhận định</Button>
          </Link>
        }
      />
    )
  }
  // key: mở phiếu khác, hoặc phiếu đổi trạng thái (ký, mở lại) thì dựng lại biểu mẫu theo dữ liệu máy chủ trả về.
  return <Loaded key={`${assessment.data.id}:${assessment.data.status}`} assessment={assessment.data} />
}

function Loaded({ assessment }: { assessment: AssessmentDetail }) {
  const [antForm] = Form.useForm<FormData>()
  const [errors, setErrors] = useState<Record<string, string[]>>()
  const [signing, setSigning] = useState(false)
  const [reopening, setReopening] = useState(false)
  const [pdfOpen, setPdfOpen] = useState(false)
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { message } = App.useApp()
  const { actions } = assessment
  const draft = assessment.status === 'Draft'
  const doctor = assessment.kind === 'Doctor'
  const { hasPermission } = useAuth()
  const signingTimes = useSubjectSigningTimes('Assessment', assessment.id, assessment.updatedAtUtc)
  // Đề xuất đang chờ duyệt, hoặc quá hạn ký mà chưa được duyệt.
  const signingBlocked = cannotSignYet(signingTimes.data)
  const confirmOrder = useOrderConfirm()

  const store = (updated: AssessmentDetail) => {
    queryClient.setQueryData(assessmentKeys.detail(assessment.id), updated)
    void queryClient.invalidateQueries({ queryKey: assessmentKeys.all })
  }
  /** Ký hoàn tất, mở lại: bản trên HIS thành bản cũ, hoặc có bản mới chờ gửi. */
  const storeSigning = (updated: AssessmentDetail) => {
    store(updated)
    void queryClient.invalidateQueries({ queryKey: emrKeys.forms })
  }
  // true: lấy cả giá trị của trường đang ẩn (máy chủ giữ lại trong bản nháp).
  const values = () => antForm.getFieldsValue(true) as FormData

  const save = useMutation({
    mutationFn: () => assessmentsApi.save(assessment.id, values()),
    onSuccess: (updated) => {
      store(updated)
      message.success('Đã lưu nháp.')
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  const complete = useMutation({
    mutationFn: ({ signature, accepted }: { signature: AssessmentSignature; accepted?: boolean }) =>
      assessmentsApi.complete(assessment.id, values(), signature, accepted),
    onSuccess: (updated) => {
      setSigning(false)
      setErrors(undefined)
      storeSigning(updated)
      message.success('Đã ký hoàn tất. Phiếu đã được khóa.')
    },
    onError: (e, { signature }) => {
      if (confirmOrder(e, () => complete.mutate({ signature, accepted: true }))) {
        return
      }
      if (e instanceof ApiError && e.code === 'assessments.incomplete' && e.fieldErrors) {
        setErrors(e.fieldErrors)
        setSigning(false)
      }
      message.error(errorMessage(e))
    },
  })

  const remove = useMutation({
    mutationFn: () => assessmentsApi.remove(assessment.id),
    onSuccess: async () => {
      queryClient.removeQueries({ queryKey: assessmentKeys.detail(assessment.id) })
      await queryClient.invalidateQueries({ queryKey: assessmentKeys.all })
      message.success(`Đã xóa phiếu nháp ${assessment.number}.`)
      navigate(ASSESSMENT_LIST_PATH)
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  const busy = save.isPending || complete.isPending || remove.isPending
  const missing = Object.keys(errors ?? {}).length

  /** Còn mục bắt buộc chưa trả lời thì đánh dấu đỏ và chưa mở hộp ký; đủ rồi mới ký (máy chủ kiểm tra lại khi hoàn tất). */
  const startSigning = () => {
    const found = missingRequired(assessment.definition, values())
    if (Object.keys(found).length > 0) {
      setErrors(found)
      message.warning(`Còn ${Object.keys(found).length} mục bắt buộc chưa trả lời; xem các ô được đánh dấu đỏ.`)
      return
    }
    setErrors(undefined)
    setSigning(true)
  }

  /**
   * Sửa một ô thì bỏ dấu đỏ của ô đó. Dấu "chưa trả lời" còn được bỏ khi mục không còn thiếu nữa dù ô không được sửa trực tiếp: mục tự
   * chọn theo số vừa tính (mức BMI), hoặc ô "ghi rõ" vừa ẩn đi vì đổi câu trả lời.
   */
  const clearErrors = (keys: string[]) =>
    setErrors((current) => {
      if (!current) {
        return current
      }
      const stillMissing = missingRequired(assessment.definition, values())
      const rest = Object.fromEntries(
        Object.entries(current).filter(
          ([key, messages]) => !keys.includes(key) && (messages[0] !== MISSING_ANSWER || key in stillMissing),
        ),
      )
      return Object.keys(rest).length > 0 ? rest : undefined
    })

  const inherited = assessment.inherited
  const inheritedNames = inherited ? inheritedLabels(assessment.definition, inherited.keys) : []

  return (
    <>
      <PageHeader
        title={`Phiếu nhận định ${doctor ? 'của bác sĩ ' : ''}${assessment.number}`}
        extra={
          <Space wrap>
            <Link to={ASSESSMENT_LIST_PATH}>
              <Button icon={<ArrowLeftOutlined />}>Danh sách</Button>
            </Link>
            <Button icon={<FilePdfOutlined />} onClick={() => setPdfOpen(true)}>
              {draft ? 'Xem trước PDF' : 'Xem PDF'}
            </Button>
            {!doctor && hasPermission(Permissions.AssessmentsRecordDoctor) && (
              <Link to={assessmentCreatePath('Doctor', assessment.patient.id)}>
                <Button icon={<FileAddOutlined />}>Lập phiếu bác sĩ</Button>
              </Link>
            )}
            {actions.canDelete && (
              <Popconfirm
                title={`Xóa phiếu nháp ${assessment.number}?`}
                description="Dùng khi lập nhầm người bệnh hoặc nhầm lượt tiếp nhận. Phiếu đã xóa không khôi phục được."
                okText="Xóa phiếu"
                cancelText="Không"
                okButtonProps={{ danger: true }}
                onConfirm={() => remove.mutate()}
              >
                <Button danger icon={<DeleteOutlined />} loading={remove.isPending} disabled={busy}>
                  Xóa phiếu nháp
                </Button>
              </Popconfirm>
            )}
            {actions.canReopen && (
              <Button icon={<EditOutlined />} onClick={() => setReopening(true)}>
                Mở lại để sửa
              </Button>
            )}
          </Space>
        }
      />
      <Flex vertical gap={16}>
        <Card>
          <Descriptions size="small" column={{ xs: 1, md: 2, xl: 3 }}>
            <Descriptions.Item label="Trạng thái">
              <Flex gap={4} wrap>
                <AssessmentStatusTag status={assessment.status} />
                {assessment.lateReason && <Tag color="orange">Lập trễ</Tag>}
              </Flex>
            </Descriptions.Item>
            <Descriptions.Item label="Loại phiếu">Dành cho {assessmentKindLabels[assessment.kind].toLowerCase()}</Descriptions.Item>
            <Descriptions.Item label="Người bệnh">
              <Typography.Text strong>{assessment.patient.fullName}</Typography.Text>
            </Descriptions.Item>
            <Descriptions.Item label="Ngày sinh, giới tính">
              {formatDate(assessment.patient.dateOfBirth)} · {genderLabels[assessment.patient.gender]}
            </Descriptions.Item>
            <Descriptions.Item label="Mã người bệnh">{assessment.patient.patientCode ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Khoa/phòng">{assessment.departmentName}</Descriptions.Item>
            <Descriptions.Item label="Lượt tiếp nhận">
              {assessment.encounterNo
                ? `${assessment.encounterNo} · ${formatDateTime(assessment.encounterReceivedAt)}${assessment.encounterPlace ? ` · ${assessment.encounterPlace}` : ''}`
                : assessment.noEncounterReason
                  ? `Chưa gắn (${assessment.noEncounterReason})`
                  : 'Không gắn'}
            </Descriptions.Item>
            <Descriptions.Item label="Người lập">
              {assessment.createdByName}, {formatDateTime(assessment.createdAtUtc)}
            </Descriptions.Item>
            {assessment.lateReason && <Descriptions.Item label="Lý do lập trễ">{assessment.lateReason}</Descriptions.Item>}
            {assessment.completedAtUtc && (
              <Descriptions.Item label={`${assessmentKindLabels[assessment.kind]} ký hoàn tất`}>
                {assessment.completedByName}
                {assessment.completedByTitle ? ` (${assessment.completedByTitle})` : ''}, {formatDateTime(assessment.completedAtUtc)}
                {assessment.approvedSigningAtUtc && ` (giờ được duyệt ${formatDateTime(assessment.approvedSigningAtUtc)})`}
              </Descriptions.Item>
            )}
            {assessment.reopenedAtUtc && (
              <Descriptions.Item label="Đã mở lại">
                {assessment.reopenedByName}, {formatDateTime(assessment.reopenedAtUtc)} · Lý do: {assessment.reopenReason}
              </Descriptions.Item>
            )}
          </Descriptions>
        </Card>

        <SigningTimePanel data={signingTimes.data} />
        <HisStatusLine
          kind="Assessment"
          formId={assessment.id}
          enabled={!draft || assessment.reopenedAtUtc !== null}
          completedAtUtc={assessment.completedAtUtc}
        />
        {actions.canEdit && <PriorStepsAlert steps={assessment.priorSteps} patientId={assessment.patient.id} />}

        {draft && inherited && inheritedNames.length > 0 && (
          <Alert
            type="info"
            showIcon
            title={`Đã điền sẵn ${inheritedNames.length} mục theo phiếu ${inherited.number} (hoàn tất ${formatDate(inherited.completedAtUtc)})`}
            description={`Kiểm tra lại với người bệnh và sửa nếu đã thay đổi: ${inheritedNames.join('; ')}. Các mục còn lại phải nhận định lại lần này.`}
          />
        )}
        {draft && doctor && (
          <NurseFormAlert assessment={assessment} form={antForm} disabled={!actions.canEdit || busy} onUse={(key) => clearErrors([key])} />
        )}
        {actions.canEdit && doctor && !assessment.reopenedAtUtc && (
          <Alert
            type="info"
            showIcon
            title="Tư vấn chế độ ăn và giáo dục sức khỏe được chọn sẵn “Không cần thiết”"
            description="Mục nào cần tư vấn thì đổi thành “Cần thiết”."
          />
        )}
        {actions.canEdit && !doctor && !assessment.reopenedAtUtc && (
          <Alert
            type="info"
            showIcon
            title="Các câu Có/Không được chọn sẵn “Không”, giáo dục sức khỏe chọn sẵn “Không cần thiết”"
            description="Hỏi người bệnh từng câu, câu nào có thì đổi thành “Có”, cần hướng dẫn thì đổi thành “Cần thiết”. Riêng câu Trạng thái tinh thần phải tự chọn."
          />
        )}
        {draft && assessment.reopenedAtUtc && (
          <Alert type="warning" showIcon title="Phiếu đã được mở lại để sửa: sửa xong phải ký hoàn tất lại." />
        )}

        <Card>
          {/* Tiêu đề và nút tự xuống dòng trên màn hình hẹp (tiêu đề của Card bị nút chèn mất trên điện thoại). */}
          <Flex justify="space-between" align="center" wrap gap={8} style={{ marginBottom: 16 }}>
            <Typography.Title level={5} style={{ margin: 0 }}>
              Nội dung nhận định
            </Typography.Title>
            {actions.canEdit && (
              <Space wrap>
                <Button icon={<SaveOutlined />} loading={save.isPending} disabled={busy} onClick={() => save.mutate()}>
                  Lưu nháp
                </Button>
                <ProposeSigningTimeButton subject="Assessment" subjectId={assessment.id} data={signingTimes.data} disabled={busy} />
                <Button type="primary" icon={<SignatureOutlined />} disabled={busy || signingBlocked} onClick={startSigning}>
                  Ký hoàn tất
                </Button>
              </Space>
            )}
          </Flex>
          {missing > 0 && (
            <Alert type="error" showIcon style={{ marginBottom: 16 }} title={`Còn ${missing} mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ.`} />
          )}
          <DynamicForm
            conditionalText
            definition={assessment.definition}
            form={antForm}
            initialValues={assessment.data}
            errors={errors}
            autoChosen={
              assessment.ageGroup
                ? {
                    [NUTRITION_GROUP_KEY]: `tuổi của người bệnh: ${assessment.ageGroup.ageMonths} tháng (dưới ${assessment.ageGroup.pediatricMonths} tháng là bệnh nhi)`,
                  }
                : undefined
            }
            disabled={!actions.canEdit || busy}
            onValuesChange={(changed) => clearErrors(Object.keys(changed))}
          />
          {actions.canEdit && (
            <Flex justify="end" gap={8} wrap style={{ marginTop: 16 }}>
              <Button icon={<SaveOutlined />} loading={save.isPending} disabled={busy} onClick={() => save.mutate()}>
                Lưu nháp
              </Button>
              <Button type="primary" icon={<SignatureOutlined />} disabled={busy || signingBlocked} onClick={startSigning}>
                Ký hoàn tất
              </Button>
            </Flex>
          )}
        </Card>
      </Flex>

      {signing && (
        <StaffSignModal
          title={`Ký hoàn tất phiếu ${assessment.number}`}
          description={`Bạn ký với tư cách ${doctor ? 'bác sĩ' : 'điều dưỡng'} thực hiện: họ tên, chức danh của tài khoản đang đăng nhập và thời điểm ký được ghi trên phiếu. Sau khi ký, phiếu được khóa; cần sửa thì mở lại kèm lý do.`}
          okText="Ký hoàn tất"
          loading={complete.isPending}
          onSign={(signature) => complete.mutate({ signature })}
          onClose={() => setSigning(false)}
        />
      )}
      {reopening && <ReopenModal assessment={assessment} onDone={storeSigning} onClose={() => setReopening(false)} />}
      <PdfModal
        open={pdfOpen}
        title={`Phiếu nhận định ${assessment.number}`}
        fileName={`${assessment.number}.pdf`}
        queryKey={['outpatient-assessment-pdf', assessment.id, assessment.updatedAtUtc]}
        load={() => assessmentsApi.pdf(assessment.id)}
        onClose={() => setPdfOpen(false)}
      />
    </>
  )
}

/**
 * Phiếu điều dưỡng cùng lượt tiếp nhận (quyết định 165): bác sĩ thấy điểm dinh dưỡng, BMI và mức nguy cơ suy ra; đang chọn mức khác, hoặc
 * điều dưỡng ký sau khi phiếu bác sĩ đã lập, thì bấm nút để dùng mức đó. Phần mềm không tự đổi câu trả lời của bác sĩ.
 */
function NurseFormAlert({
  assessment,
  form,
  disabled,
  onUse,
}: {
  assessment: AssessmentDetail
  form: FormInstance<FormData>
  disabled: boolean
  onUse: (key: string) => void
}) {
  const nurse = assessment.nurseForm
  const levelKey = NUTRITION_LEVEL_KEYS[assessment.data[NUTRITION_GROUP_KEY] === 'pediatric' ? 'pediatric' : 'adult']
  const chosen: unknown = Form.useWatch((values: FormData) => values[levelKey], { form, preserve: true })
  const link = nurse?.id ? <Link to={assessmentDetailPath(nurse.id)}>{nurse.number}</Link> : nurse?.number

  if (!nurse?.suggestedLevel) {
    return (
      <Alert
        type="warning"
        showIcon
        title="Chưa có mức nguy cơ dinh dưỡng từ phiếu điều dưỡng"
        description={
          !nurse ? (
            'Lượt tiếp nhận này chưa có phiếu nhận định của điều dưỡng. Bác sĩ tự chọn mức nguy cơ.'
          ) : nurse.status === 'Draft' ? (
            <>Phiếu điều dưỡng {link} chưa ký hoàn tất. Bác sĩ tự chọn mức nguy cơ, hoặc mở lại trang này sau khi điều dưỡng ký.</>
          ) : (
            <>Phiếu điều dưỡng {link} xếp nhóm tuổi khác. Bác sĩ tự chọn mức nguy cơ.</>
          )
        }
      />
    )
  }

  const suggested = nurse.suggestedLevel
  const figures = [
    nurse.score !== null && (levelKey === NUTRITION_LEVEL_KEYS.pediatric ? `${nurse.score} yếu tố nguy cơ PNST` : `${nurse.score} điểm dinh dưỡng`),
    nurse.bmi && `BMI ${nurse.bmi}`,
  ].filter(Boolean)
  const same = chosen === suggested
  return (
    <Alert
      type={same ? 'info' : 'warning'}
      showIcon
      title={`Theo phiếu điều dưỡng: ${optionLabel(assessment.definition, levelKey, suggested)}`}
      description={
        <>
          Phiếu {link}, {nurse.completedByName} ký {formatDateTime(nurse.completedAtUtc)}: {figures.join(', ')}.{' '}
          {same ? 'Bác sĩ xem lại và đổi mức nếu cần.' : 'Mức đang chọn trên phiếu này khác mức theo phiếu điều dưỡng.'}
        </>
      }
      action={
        !same &&
        !disabled && (
          <Button
            size="small"
            onClick={() => {
              form.setFieldValue(levelKey, suggested)
              onUse(levelKey)
            }}
          >
            Dùng mức này
          </Button>
        )
      }
    />
  )
}

function ReopenModal({
  assessment,
  onDone,
  onClose,
}: {
  assessment: AssessmentDetail
  onDone: (updated: AssessmentDetail) => void
  onClose: () => void
}) {
  const [reason, setReason] = useState('')
  const { message } = App.useApp()
  const reopen = useMutation({
    mutationFn: () => assessmentsApi.reopen(assessment.id, reason.trim()),
    onSuccess: (updated) => {
      onDone(updated)
      message.success('Đã mở lại phiếu. Sửa xong nhớ ký hoàn tất lại.')
      onClose()
    },
    onError: (e) => message.error(errorMessage(e)),
  })
  const valid = reason.trim().length >= REASON_MIN

  return (
    <Modal
      open
      title={`Mở lại phiếu ${assessment.number}`}
      okText="Mở lại"
      cancelText="Đóng"
      okButtonProps={{ disabled: !valid, loading: reopen.isPending }}
      onOk={() => reopen.mutate()}
      onCancel={onClose}
    >
      <Typography.Paragraph>
        Chữ ký hoàn tất hiện tại sẽ bị bỏ; sau khi sửa phải ký hoàn tất lại. Lý do mở lại được lưu cùng phiếu và ghi nhật ký.
      </Typography.Paragraph>
      <Input.TextArea
        aria-label="Lý do mở lại"
        placeholder={`Lý do mở lại (ít nhất ${REASON_MIN} ký tự)`}
        value={reason}
        maxLength={REASON_MAX}
        showCount
        onChange={(e) => setReason(e.target.value)}
        autoSize={{ minRows: 3 }}
      />
    </Modal>
  )
}
