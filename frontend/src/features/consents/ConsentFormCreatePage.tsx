import { FileAddOutlined, UserAddOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Empty, Flex, Form, Input, Select, Spin, Steps, Table, Typography } from 'antd'
import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { consentFormKeys, consentFormsApi } from '../../api/consentForms'
import { useAvailableTemplates, type ConsentTemplateVersion } from '../../api/consentTemplates'
import { featuresKey, useFeatures } from '../../api/features'
import {
  patientKeys,
  patientsApi,
  usePatient,
  usePatients,
  type PatientListItem,
  type PatientSourceLookupResult,
  type SourcePatient,
} from '../../api/patients'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDate } from '../../utils/format'
import { departmentPatientsHint, genderLabels } from '../patients/labels'
import { QuickPatientModal } from '../patients/QuickPatientModal'
import { SourceLookup } from '../patients/SourceLookup'
import { inactivePatientNotice, sourceNotices, sourceQueryOf } from '../patients/sourceQuery'
import { INPATIENT_INTAKE_NEXT, INPATIENT_TEMPLATE_CODE, OUTPATIENT_INTAKE_NEXT, formPath } from './formPaths'

const BUNDLE_SELECTION_KEY = 'consent.bundleTemplates.'

/**
 * Lựa chọn mẫu cho bộ phiếu đã nhớ trên máy này theo khoa; chưa có thì chọn hết các mẫu đang phát hành. Giấy cam kết nhập viện nội trú
 * (quyết định 202) không bao giờ tích sẵn, kể cả khi lần trước đã tích: chỉ người bệnh nhập viện mới cần, nhân viên tự tích từng lần.
 */
function rememberedSelection(departmentId: string | null, available: ConsentTemplateVersion[]): string[] {
  const usual = available.filter((template) => template.templateCode !== INPATIENT_TEMPLATE_CODE).map((template) => template.templateId)
  try {
    const stored = JSON.parse(localStorage.getItem(BUNDLE_SELECTION_KEY + (departmentId ?? '')) ?? 'null') as unknown
    if (Array.isArray(stored)) {
      return usual.filter((id) => stored.includes(id))
    }
  } catch {
    // Trình duyệt chặn lưu trữ: dùng mặc định.
  }
  return usual
}

function rememberSelection(departmentId: string | null, ids: string[]) {
  try {
    localStorage.setItem(BUNDLE_SELECTION_KEY + (departmentId ?? ''), JSON.stringify(ids))
  } catch {
    // Không nhớ được cũng không sao.
  }
}

/**
 * Màn hình 4–5 (lập phiếu): chọn người bệnh → chọn mẫu đang phát hành → tạo phiếu nháp rồi chuyển sang soạn nội dung. Quyết định 202:
 * mở từ danh sách nội trú (`inpatient`) thì chỉ có mẫu giấy cam kết nhập viện.
 */
export function ConsentFormCreatePage({ inpatient = false }: { inpatient?: boolean }) {
  const [params] = useSearchParams()
  const [patientId, setPatientId] = useState<string>(params.get('patientId') ?? '')
  const patient = usePatient(patientId)
  const { user } = useAuth()
  // Quyết định 19: khoa của phiếu là khoa điều trị người bệnh (nơi nhân viên sẽ xác nhận); mặc định khoa của người lập.
  const [departmentId, setDepartmentId] = useState<string | null>(user?.departmentId ?? null)
  const departments = useDepartments(false)
  const templates = useAvailableTemplates(departmentId)
  const available = (templates.data ?? []).filter((template) => !inpatient || template.templateCode === INPATIENT_TEMPLATE_CODE)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const { inpatientForms } = useFeatures()
  const refresh = async (templateCodes: string[]) => {
    // Người khoa khác vừa lập giấy cam kết nhập viện đầu tiên: menu Nội trú hiện ngay để tìm lại được giấy (quyết định 202).
    if (!inpatientForms && templateCodes.includes(INPATIENT_TEMPLATE_CODE)) {
      void queryClient.invalidateQueries({ queryKey: featuresKey, exact: true })
    }
    await queryClient.invalidateQueries({ queryKey: consentFormKeys.all })
  }

  const create = useMutation({
    mutationFn: (templateId: string) => consentFormsApi.create({ patientId, templateId, departmentId }),
    onSuccess: async (form) => {
      await refresh([form.templateCode])
      // Lưu ý của phiếu (ví dụ đã điền sẵn theo phiếu lần trước) hiện cố định trên trang phiếu nháp, không cần thông báo nổi.
      message.success(`Đã lập phiếu nháp ${form.formNo}.`)
      navigate(formPath(form.templateCode, form.id))
    },
    onError: (error) => message.error(errorMessage(error)),
  })

  // Bộ phiếu (quyết định 23): chọn nhiều mẫu để lập cả bộ một lần, người bệnh ký một lần cho cả bộ.
  const [picked, setPicked] = useState<{ departmentId: string | null; ids: string[] } | null>(null)
  const selectedIds =
    picked && picked.departmentId === departmentId
      ? picked.ids.filter((templateId) => available.some((template) => template.templateId === templateId))
      : rememberedSelection(departmentId, available)
  const pick = (ids: string[]) => {
    setPicked({ departmentId, ids })
    rememberSelection(departmentId, ids)
  }

  const createBundle = useMutation({
    mutationFn: (templateIds: string[]) => consentFormsApi.createBundle({ patientId, templateIds, departmentId }),
    onSuccess: async (bundle) => {
      await refresh(bundle.forms.map((form) => form.templateCode))
      // Quyết định 27: phiếu nào được điền sẵn theo phiếu lần trước được nhắc cố định ở thanh bộ phiếu và trên trang phiếu.
      message.success(`Đã lập bộ ${bundle.forms.length} phiếu nháp cho ${bundle.patientName}.`)
      navigate(formPath(bundle.forms[0].templateCode, bundle.forms[0].id))
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const busy = create.isPending || createBundle.isPending

  return (
    <>
      <PageHeader title={inpatient ? 'Lập giấy cam kết nhập viện' : 'Lập phiếu'} />
      <Steps
        current={patientId ? 1 : 0}
        items={[{ title: 'Người bệnh' }, { title: 'Mẫu phiếu' }, { title: 'Nội dung và trình ký' }]}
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
                <Button
                  onClick={() => {
                    setPatientId('')
                    // Người bệnh khác thì chọn lại mẫu từ đầu: giấy cam kết nhập viện vừa tích là của người trước.
                    setPicked(null)
                  }}
                >
                  Đổi người bệnh
                </Button>
              </Flex>
            )
          ) : (
            <PatientPicker onPick={setPatientId} intakeNext={inpatient ? INPATIENT_INTAKE_NEXT : OUTPATIENT_INTAKE_NEXT} />
          )}
        </Card>

        <Card title="2. Mẫu phiếu">
          <Form layout="vertical">
            <Form.Item
              label="Khoa của phiếu"
              htmlFor="consent-form-department"
              extra="Khoa điều trị người bệnh. Nhân viên của khoa này (ví dụ điều dưỡng khoa) sẽ thấy phiếu để xác nhận; bạn vẫn thấy phiếu mình lập."
              style={{ maxWidth: 480 }}
            >
              <Select
                id="consent-form-department"
                showSearch
                optionFilterProp="label"
                placeholder="Chọn khoa/phòng"
                loading={departments.isPending}
                value={departmentId ?? undefined}
                onChange={(value: string) => setDepartmentId(value)}
                options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.name }))}
              />
            </Form.Item>
          </Form>
          {!patientId ? (
            <Typography.Text type="secondary">Chọn người bệnh trước.</Typography.Text>
          ) : templates.isPending ? (
            <Spin />
          ) : templates.isError ? (
            <Alert type="error" showIcon title={errorMessage(templates.error)} />
          ) : available.length === 0 ? (
            inpatient ? (
              // Mẫu có thể chỉ phát hành cho một khoa.
              <Alert
                type="warning"
                showIcon
                title="Không có mẫu giấy cam kết nhập viện nội trú cho khoa đang chọn."
                description="Chọn đúng “Khoa của phiếu” ở ô trên: khoa làm thủ tục nhập viện cho người bệnh, ví dụ Khoa Cấp cứu. Đúng khoa mà vẫn không có thì báo người quản lý mẫu phiếu."
              />
            ) : (
              <Empty description="Chưa có mẫu phiếu nào đang phát hành cho khoa này." />
            )
          ) : (
            <Flex vertical gap={8}>
              {available.length >= 2 && (
                <Flex justify="space-between" align="center" gap={12} wrap>
                  <Typography.Text type="secondary">
                    Tích chọn các mẫu cần làm cho người bệnh này rồi bấm Lập bộ phiếu: lập cả bộ một lần, người bệnh ký một lần
                    cho cả bộ.
                  </Typography.Text>
                  <Button
                    type="primary"
                    icon={<FileAddOutlined />}
                    disabled={selectedIds.length < 2 || busy}
                    loading={createBundle.isPending}
                    onClick={() => createBundle.mutate(selectedIds)}
                  >
                    Lập bộ phiếu ({selectedIds.length} mẫu)
                  </Button>
                </Flex>
              )}
              <Table
                rowKey="templateId"
                size="small"
                dataSource={available}
                pagination={false}
                showHeader={false}
                scroll={{ x: 520 }}
                rowSelection={
                  available.length >= 2
                    ? {
                        selectedRowKeys: selectedIds,
                        onChange: (keys) => pick(keys.map(String)),
                        getCheckboxProps: (template) => ({ 'aria-label': `Chọn mẫu ${template.templateCode}` }),
                      }
                    : undefined
                }
                columns={[
                  {
                    key: 'template',
                    render: (_, template) => (
                      <Flex vertical>
                        <Typography.Text strong>{template.templateName}</Typography.Text>
                        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                          {template.templateCode} · phiên bản {template.versionNo}
                        </Typography.Text>
                      </Flex>
                    ),
                  },
                  {
                    key: 'create',
                    width: 140,
                    align: 'right',
                    render: (_, template) => (
                      <Button
                        type="primary"
                        icon={<FileAddOutlined />}
                        loading={create.isPending && create.variables === template.templateId}
                        disabled={busy}
                        onClick={() => create.mutate(template.templateId)}
                        aria-label={`Lập phiếu ${template.templateCode}`}
                      >
                        Lập phiếu
                      </Button>
                    ),
                  },
                ]}
              />
            </Flex>
          )}
        </Card>
      </Flex>
    </>
  )
}

/**
 * Chọn người bệnh: lấy từ hệ thống bệnh viện (khi đã cấu hình) hoặc tìm hồ sơ đã có. Dùng chung cho lập phiếu đồng thuận và lập
 * phiếu nhận định ban đầu ngoại trú (quyết định 137, <paramref name="intakeNext"/> để trống: không có nút tiếp nhận mới).
 */
export function PatientPicker({ onPick, intakeNext }: { onPick: (id: string) => void; intakeNext: string | null }) {
  const { hasPermission } = useAuth()
  const { patientSource } = useFeatures()
  const [keyword, setKeyword] = useState('')
  const [toSave, setToSave] = useState<SourcePatient | null>(null)
  const results = usePatients({ keyword, page: 1, pageSize: 8 })
  const canManage = hasPermission(Permissions.PatientsManage)
  const queryClient = useQueryClient()
  const [sourceState, setSourceState] = useState<{ pending: boolean; notice: string | null }>({ pending: false, notice: null })
  const searchNo = useRef(0)
  // Đã chọn người bệnh khác (ô tìm đóng lại) thì bỏ kết quả về trễ.
  useEffect(
    () => () => {
      searchNo.current = -1
    },
    [],
  )

  // Lấy từ hệ thống bệnh viện: đã có hồ sơ thì chọn luôn; chưa có thì lưu nhanh (chỉ nhập phần còn thiếu) rồi chọn.
  const onSourceFound = (result: PatientSourceLookupResult) => {
    if (result.existingPatient?.deactivatedAtUtc) {
      setSourceState({ pending: false, notice: inactivePatientNotice })
    } else if (result.existingPatient) {
      onPick(result.existingPatient.id)
    } else {
      setToSave(result.patient)
    }
  }

  // Quyết định 162: gõ đúng mã người bệnh hoặc đủ số CCCD mà phần mềm chưa có hồ sơ (người vừa tiếp nhận trên HIS) thì tự lấy từ
  // hệ thống bệnh viện, không phải gõ lại ở ô trên.
  const search = async (value: string) => {
    const next = value.trim()
    const current = ++searchNo.current
    const latest = () => current === searchNo.current
    setKeyword(next)
    setSourceState({ pending: false, notice: null })
    const source = patientSource && canManage ? sourceQueryOf(next) : null
    if (!source) {
      return
    }
    try {
      const query = { keyword: next, page: 1, pageSize: 8 }
      const local = await queryClient.fetchQuery({
        queryKey: patientKeys.list(query),
        queryFn: ({ signal }) => patientsApi.search(query, signal),
      })
      if (!latest() || local.items.length > 0) {
        return
      }
      setSourceState({ pending: true, notice: null })
      const result = await patientsApi.lookupSource(source)
      if (!latest()) {
        return
      }
      const found = result.status === 'Found' && result.patient
      setSourceState({ pending: false, notice: found ? null : (sourceNotices[result.status] ?? null) })
      if (found) {
        onSourceFound(result)
      }
    } catch (error) {
      if (latest()) {
        setSourceState({ pending: false, notice: errorMessage(error) })
      }
    }
  }

  return (
    <Flex vertical gap={12}>
      {patientSource && canManage && (
        <>
          <Typography.Text strong>Lấy từ hệ thống bệnh viện</Typography.Text>
          <SourceLookup onFound={onSourceFound} />
          <QuickPatientModal
            source={toSave}
            onClose={() => setToSave(null)}
            onSaved={(id) => {
              setToSave(null)
              onPick(id)
            }}
          />
          <Typography.Text strong style={{ marginTop: 8 }}>Hoặc tìm hồ sơ đã có</Typography.Text>
        </>
      )}
      <Flex gap={12} wrap>
        <Input.Search
          allowClear
          placeholder="Tìm theo họ tên, mã người bệnh hoặc số CCCD"
          onSearch={(value) => void search(value)}
          loading={sourceState.pending}
          style={{ width: 380, maxWidth: '100%' }}
        />
        {canManage && intakeNext && (
          <Link to={`/nguoi-benh/tiep-nhan?tiepTheo=${intakeNext}`}>
            <Button icon={<UserAddOutlined />}>Tiếp nhận người bệnh mới</Button>
          </Link>
        )}
      </Flex>
      {sourceState.pending && (
        <Typography.Text type="secondary" role="status">
          Phần mềm chưa có hồ sơ, đang lấy từ hệ thống bệnh viện…
        </Typography.Text>
      )}
      {sourceState.notice && <Alert type="warning" showIcon title={sourceState.notice} />}
      <Table<PatientListItem>
        rowKey="id"
        size="small"
        loading={results.isFetching || sourceState.pending}
        dataSource={results.data?.items}
        pagination={false}
        scroll={{ x: 640 }}
        locale={{
          emptyText: hasPermission(Permissions.ScopeAllDepartments)
            ? 'Không có người bệnh phù hợp.'
            : `Không có người bệnh phù hợp. ${departmentPatientsHint}`,
        }}
        columns={[
          { title: 'Họ và tên', dataIndex: 'fullName' },
          { title: 'Ngày sinh', dataIndex: 'dateOfBirth', width: 110, render: (value: string) => formatDate(value) },
          { title: 'Số CCCD', dataIndex: 'citizenIdMasked', width: 140, render: (value: string | null) => value ?? '—' },
          {
            title: '',
            key: 'pick',
            width: 90,
            render: (_, patient) => (
              <Button size="small" onClick={() => onPick(patient.id)} aria-label={`Chọn ${patient.fullName}`}>
                Chọn
              </Button>
            ),
          },
        ]}
      />
    </Flex>
  )
}
