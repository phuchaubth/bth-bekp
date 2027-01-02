import { FileAddOutlined, ReloadOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, DatePicker, Descriptions, Flex, Form, Grid, Input, Segmented, Select, Spin, Steps, Table, Typography } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { accountDepartments } from '../../api/auth'
import {
  assessmentKeys,
  assessmentsApi,
  useAssessmentEncounters,
  type AssessmentEncounter,
  type AssessmentKind,
  type CreateAssessmentInput,
} from '../../api/outpatientAssessments'
import { usePatient } from '../../api/patients'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { PatientPicker } from '../consents/ConsentFormCreatePage'
import { genderLabels } from '../patients/labels'
import { assessmentCreatePath, assessmentDetailPath, createKindOf } from './assessmentAccess'
import { REASON_MAX, REASON_MIN, assessmentKindLabels } from './assessmentLogic'
import { AssessmentStatusTag } from './AssessmentStatusTag'
import { PriorStepsAlert } from './PriorStepsAlert'

/**
 * Lập phiếu nhận định ban đầu ngoại trú (quyết định 137): chọn người bệnh → chọn lượt tiếp nhận trong ngày của người bệnh trên
 * HIS (mỗi lượt một phiếu; lượt đã có phiếu thì mở phiếu đó) → phần mềm lập phiếu nháp, điền sẵn các mục ít thay đổi theo phiếu
 * lần trước. Phiếu dành cho bác sĩ (quyết định 165) lập cùng cách, mỗi lượt một phiếu bác sĩ. Không lấy được lượt tiếp nhận từ HIS thì lập kèm lý do; bệnh viện tắt gắn lượt tiếp nhận thì lập thẳng.
 */
export function AssessmentCreatePage() {
  const [params] = useSearchParams()
  const [patientId, setPatientId] = useState(params.get('patientId') ?? '')
  const patient = usePatient(patientId)
  const { user, hasPermission } = useAuth()
  const canNurse = hasPermission(Permissions.AssessmentsRecord)
  const canDoctor = hasPermission(Permissions.AssessmentsRecordDoctor)
  const kind = createKindOf(params, canNurse, canDoctor)
  const scopeAll = hasPermission(Permissions.ScopeAllDepartments)
  const allDepartments = useDepartments(false)
  const own = accountDepartments(user)
  const departmentOptions = scopeAll ? (allDepartments.data ?? []).map((d) => ({ id: d.id, name: d.name })) : own
  const [departmentId, setDepartmentId] = useState<string | null>(user?.departmentId ?? own[0]?.id ?? null)
  // Ngày tiếp nhận để tra lượt: trống là hôm nay (giờ bệnh viện, do máy chủ tính).
  const [date, setDate] = useState<string | null>(null)
  const [encounterNo, setEncounterNo] = useState<string | null>(null)
  const [reason, setReason] = useState('')
  const [lateReason, setLateReason] = useState('')
  const encounters = useAssessmentEncounters(patientId, date, kind)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { message } = App.useApp()

  const create = useMutation({
    mutationFn: (input: CreateAssessmentInput) => assessmentsApi.create(input),
    onSuccess: async (created) => {
      await queryClient.invalidateQueries({ queryKey: assessmentKeys.all })
      queryClient.setQueryData(assessmentKeys.detail(created.id), created)
      message.success(`Đã lập phiếu nháp ${created.number}.`)
      navigate(assessmentDetailPath(created.id))
    },
    onError: (error) => {
      message.error(errorMessage(error))
      // Lượt vừa có người khác lập phiếu, hoặc HIS vừa đổi trạng thái: tải lại để thấy đúng tình hình.
      void encounters.refetch()
    },
  })

  const pickPatient = (id: string) => {
    setPatientId(id)
    setEncounterNo(null)
    setReason('')
    setLateReason('')
    setDate(null)
  }

  const status = encounters.data?.status
  const trimmedReason = reason.trim()
  const reasonOk = trimmedReason.length >= REASON_MIN && trimmedReason.length <= REASON_MAX
  const chosen = status === 'found' ? encounters.data?.items.find((item) => item.encounterNo === encounterNo) : undefined
  const late = !!chosen?.late
  const trimmedLate = lateReason.trim()
  const ready =
    !!patientId &&
    !!departmentId &&
    (status === 'disabled' || (status === 'found' && !!encounterNo && (!late || trimmedLate.length >= REASON_MIN)) || (status === 'unavailable' && reasonOk))
  // Có lượt tiếp nhận thì nhắc theo lượt đang chọn.
  const priorSteps =
    status === 'found' ? chosen?.priorSteps : encounters.data?.priorSteps
  const submit = () =>
    create.mutate({
      patientId,
      departmentId,
      encounterNo: status === 'found' ? encounterNo : null,
      encounterDate: status === 'found' ? (encounters.data?.date ?? date) : null,
      noEncounterReason: status === 'unavailable' ? trimmedReason : null,
      ...(late && { lateReason: trimmedLate }),
      kind,
    })

  return (
    <>
      <PageHeader
        title={kind === 'Doctor' ? 'Lập phiếu nhận định ban đầu ngoại trú (dành cho bác sĩ)' : 'Lập phiếu nhận định ban đầu ngoại trú'}
        extra={
          canNurse &&
          canDoctor && (
            <Segmented<AssessmentKind>
              aria-label="Loại phiếu"
              value={kind}
              onChange={(next) => {
                setEncounterNo(null)
                navigate(assessmentCreatePath(next, patientId || undefined), { replace: true })
              }}
              options={(['Nurse', 'Doctor'] as const).map((value) => ({ value, label: assessmentKindLabels[value] }))}
            />
          )
        }
      />
      <Steps
        current={!patientId ? 0 : ready ? 2 : 1}
        items={[{ title: 'Người bệnh' }, { title: 'Lượt tiếp nhận' }, { title: 'Nhận định và ký' }]}
        style={{ marginBottom: 16 }}
      />
      <Flex vertical gap={16}>
        <Card title="1. Người bệnh">
          {patientId ? (
            patient.isPending ? (
              <Spin />
            ) : patient.isError ? (
              <Alert type="error" showIcon title={errorMessage(patient.error)} />
            ) : (
              <Flex justify="space-between" align="start" gap={16} wrap>
                <Descriptions size="small" column={{ xs: 1, md: 3 }} style={{ flex: '1 1 480px' }}>
                  <Descriptions.Item label="Họ và tên">
                    <Typography.Text strong>{patient.data.fullName}</Typography.Text>
                  </Descriptions.Item>
                  <Descriptions.Item label="Ngày sinh">{formatDate(patient.data.dateOfBirth)}</Descriptions.Item>
                  <Descriptions.Item label="Giới tính">{genderLabels[patient.data.gender]}</Descriptions.Item>
                  <Descriptions.Item label="Mã người bệnh">{patient.data.patientCode ?? '—'}</Descriptions.Item>
                </Descriptions>
                <Button onClick={() => pickPatient('')}>Đổi người bệnh</Button>
              </Flex>
            )
          ) : (
            <>
              <Typography.Paragraph type="secondary">
                Phiếu được lập sau khi người bệnh đã tiếp nhận xong. Tìm bằng mã người bệnh hoặc đủ số CCCD để thấy người bệnh của mọi
                khoa.
              </Typography.Paragraph>
              <PatientPicker onPick={pickPatient} intakeNext={null} />
            </>
          )}
        </Card>

        <Card title="2. Lượt tiếp nhận">
          <Form layout="vertical">
            <Form.Item label="Khoa/phòng lập phiếu" htmlFor="assessment-department" style={{ maxWidth: 480 }}>
              <Select
                id="assessment-department"
                showSearch
                optionFilterProp="label"
                placeholder="Chọn khoa/phòng"
                value={departmentId ?? undefined}
                onChange={(value: string) => setDepartmentId(value)}
                options={departmentOptions.map((d) => ({ value: d.id, label: d.name }))}
              />
            </Form.Item>
          </Form>
          {!patientId ? (
            <Typography.Text type="secondary">Chọn người bệnh trước.</Typography.Text>
          ) : encounters.isPending ? (
            <Typography.Text type="secondary">
              <Spin size="small" /> Đang lấy lượt tiếp nhận của người bệnh từ HIS…
            </Typography.Text>
          ) : encounters.isError ? (
            <Alert
              type="error"
              showIcon
              title={errorMessage(encounters.error)}
              action={
                <Button size="small" onClick={() => void encounters.refetch()}>
                  Thử lại
                </Button>
              }
            />
          ) : status === 'disabled' ? (
            <Alert
              type="info"
              showIcon
              title="Bệnh viện đang không yêu cầu gắn phiếu với lượt tiếp nhận"
              description="Bấm Lập phiếu để bắt đầu nhận định."
            />
          ) : status === 'noPatientKey' ? (
            <Alert
              type="warning"
              showIcon
              title="Hồ sơ người bệnh chưa có mã người bệnh hay số CCCD nên chưa tra được lượt tiếp nhận"
              description={
                <>
                  {encounters.data.message} Bổ sung ở <Link to={`/nguoi-benh/${patientId}`}>hồ sơ người bệnh</Link> rồi quay lại.
                </>
              }
            />
          ) : status === 'unavailable' ? (
            <Flex vertical gap={12}>
              <Alert
                type="warning"
                showIcon
                title="Không lấy được lượt tiếp nhận từ HIS"
                description={`${encounters.data.message ?? ''} Thử lại sau ít phút. Nếu cần nhận định ngay, ghi lý do để lập phiếu khi chưa gắn lượt tiếp nhận.`}
                action={
                  <Button size="small" icon={<ReloadOutlined />} loading={encounters.isFetching} onClick={() => void encounters.refetch()}>
                    Thử lại
                  </Button>
                }
              />
              <Form layout="vertical">
                <Form.Item
                  label="Lý do lập phiếu khi chưa gắn lượt tiếp nhận"
                  htmlFor="assessment-no-encounter-reason"
                  required
                  extra={`Từ ${REASON_MIN} đến ${REASON_MAX} ký tự. Lý do được lưu cùng phiếu và ghi nhật ký.`}
                  style={{ maxWidth: 640, marginBottom: 0 }}
                >
                  <Input.TextArea
                    id="assessment-no-encounter-reason"
                    rows={2}
                    maxLength={REASON_MAX}
                    value={reason}
                    onChange={(e) => setReason(e.target.value)}
                    placeholder="Ví dụ: HIS đang bảo trì, người bệnh đã được tiếp nhận tại quầy"
                  />
                </Form.Item>
              </Form>
            </Flex>
          ) : (
            <EncounterTable
              kind={kind}
              items={encounters.data.items}
              date={encounters.data.date}
              isToday={date === null}
              suggestedByName={encounters.data.suggestedByName}
              loading={encounters.isFetching}
              value={encounterNo}
              onChange={setEncounterNo}
              onDateChange={(next) => {
                setDate(next)
                setEncounterNo(null)
              }}
              onReload={() => void encounters.refetch()}
            />
          )}
          {late && (
            <Form layout="vertical" style={{ marginTop: 16 }}>
              <Form.Item
                label="Lý do lập trễ"
                htmlFor="assessment-late-reason"
                required
                extra={`Đã quá thời gian quy định kể từ lúc tiếp nhận. Từ ${REASON_MIN} đến ${REASON_MAX} ký tự; lưu cùng phiếu, không in ra giấy.`}
                style={{ maxWidth: 640, marginBottom: 0 }}
              >
                <Input.TextArea
                  id="assessment-late-reason"
                  rows={2}
                  maxLength={REASON_MAX}
                  value={lateReason}
                  onChange={(e) => setLateReason(e.target.value)}
                  placeholder="Ví dụ: người bệnh đi làm xét nghiệm trước khi nhận định"
                />
              </Form.Item>
            </Form>
          )}
          {priorSteps && (
            <div style={{ marginTop: 16 }}>
              <PriorStepsAlert steps={priorSteps} patientId={patientId} />
            </div>
          )}
          <Flex justify="end" style={{ marginTop: 16 }}>
            <Button type="primary" icon={<FileAddOutlined />} disabled={!ready} loading={create.isPending} onClick={submit}>
              Lập phiếu
            </Button>
          </Flex>
        </Card>
      </Flex>
    </>
  )
}

/** Các lượt tiếp nhận trong ngày của người bệnh; lượt đã có phiếu nhận định thì không chọn được, mở phiếu đã có. */
function EncounterTable({
  kind,
  items,
  date,
  isToday,
  suggestedByName,
  loading,
  value,
  onChange,
  onDateChange,
  onReload,
}: {
  kind: AssessmentKind
  items: AssessmentEncounter[]
  date: string
  isToday: boolean
  suggestedByName: boolean
  loading: boolean
  value: string | null
  onChange: (encounterNo: string | null) => void
  onDateChange: (date: string | null) => void
  onReload: () => void
}) {
  // Điện thoại: gộp giờ, nơi tiếp nhận và phiếu đã có vào một cột, không phải kéo ngang mới thấy.
  const compact = !Grid.useBreakpoint().md
  const existing = (item: AssessmentEncounter) =>
    item.assessmentNumber ? (
      <Flex gap={8} align="center" wrap>
        {item.assessmentId ? (
          <Link to={assessmentDetailPath(item.assessmentId)}>Mở phiếu {item.assessmentNumber}</Link>
        ) : (
          <span>{item.assessmentNumber} (khoa khác lập)</span>
        )}
        {item.assessmentStatus && <AssessmentStatusTag status={item.assessmentStatus} />}
      </Flex>
    ) : item.tooOld ? (
      <Typography.Text type="danger">Quá số ngày được lập bù</Typography.Text>
    ) : null
  const blocked = (item: AssessmentEncounter) => !!item.assessmentNumber || !!item.tooOld

  return (
    <section aria-label="Lượt tiếp nhận">
      <Flex justify="space-between" align="center" wrap gap={8} style={{ marginBottom: 8 }}>
        <Typography.Text strong>
          Lượt tiếp nhận {isToday ? 'hôm nay' : `ngày ${formatDate(date)}`} <Typography.Text type="danger">(bắt buộc)</Typography.Text>
        </Typography.Text>
        <Flex gap={8} wrap align="center">
          <DatePicker
            format="DD/MM/YYYY"
            aria-label="Ngày tiếp nhận"
            allowClear={false}
            value={dayjs(date)}
            disabledDate={(day) => day.isAfter(dayjs(), 'day')}
            onChange={(day) => day && onDateChange(day.format('YYYY-MM-DD'))}
          />
          {!isToday && <Button onClick={() => onDateChange(null)}>Hôm nay</Button>}
          <Button icon={<ReloadOutlined />} aria-label="Tải lại danh sách lượt tiếp nhận" loading={loading} onClick={onReload} />
        </Flex>
      </Flex>
      <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
        Chọn lượt tiếp nhận mà phiếu thuộc về. Mỗi lượt tiếp nhận chỉ một phiếu của {kind === 'Doctor' ? 'bác sĩ' : 'điều dưỡng'}.
      </Typography.Paragraph>
      {suggestedByName && (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 8 }}
          title="Gợi ý theo họ tên và năm sinh"
          description="Theo mã người bệnh và số CCCD trong hồ sơ, HIS không có lượt tiếp nhận nào. Các lượt dưới đây chỉ trùng họ tên và năm sinh: đối chiếu kỹ nơi tiếp nhận, giờ tiếp nhận trước khi chọn."
        />
      )}
      <Table<AssessmentEncounter>
        size="small"
        rowKey="encounterNo"
        dataSource={items}
        loading={loading}
        pagination={false}
        scroll={compact ? undefined : { x: 640 }}
        rowSelection={{
          type: 'radio',
          selectedRowKeys: value ? [value] : [],
          onChange: (keys) => onChange(keys[0] ? String(keys[0]) : null),
          getCheckboxProps: (item) => ({
            disabled: blocked(item),
            'aria-label': `Chọn lượt tiếp nhận ${item.encounterNo}`,
          }),
        }}
        onRow={(item) => ({
          onClick: () => !blocked(item) && onChange(item.encounterNo),
          style: { cursor: blocked(item) ? 'default' : 'pointer' },
        })}
        locale={{
          emptyText: isToday
            ? 'Hôm nay người bệnh chưa có lượt tiếp nhận nào trên HIS. Tiếp nhận người bệnh trước, rồi bấm nút tải lại.'
            : 'Ngày này người bệnh không có lượt tiếp nhận nào trên HIS.',
        }}
        columns={
          compact
            ? [
                {
                  title: 'Lượt tiếp nhận',
                  key: 'encounter',
                  render: (_, item) => (
                    <Flex vertical gap={2}>
                      <Typography.Text strong>{item.encounterNo}</Typography.Text>
                      <span>{formatDateTime(item.receivedAt)}</span>
                      {item.place && <Typography.Text type="secondary">{item.place}</Typography.Text>}
                      {existing(item)}
                    </Flex>
                  ),
                },
              ]
            : [
                { title: 'Số tiếp nhận', dataIndex: 'encounterNo', width: 170 },
                { title: 'Giờ tiếp nhận', dataIndex: 'receivedAt', width: 150, render: (at: string) => formatDateTime(at) },
                { title: 'Nơi tiếp nhận', dataIndex: 'place', render: (place: string | null) => place ?? '—' },
                {
                  title: kind === 'Doctor' ? 'Phiếu bác sĩ' : 'Phiếu điều dưỡng',
                  key: 'assessment',
                  width: 250,
                  render: (_, item) => existing(item) ?? <Typography.Text type="secondary">Chưa có</Typography.Text>,
                },
              ]
        }
      />
    </section>
  )
}
