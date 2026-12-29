import { ArrowLeftOutlined, SaveOutlined, ScanOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, AutoComplete, Button, Card, Col, Flex, Form, Input, Modal, Radio, Row, Spin, Typography } from 'antd'
import { useState } from 'react'
import { useLocation, useNavigate, useParams } from 'react-router'
import {
  KINH_ETHNICITY,
  LISTED_RELIGIONS,
  sampleApi,
  sampleKeys,
  useSampleContext,
  useSampleRegistration,
  type SampleRegistration,
} from '../../api/sampleRegistrations'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { parseCccdQr } from '../patients/cccdQrParser'
import { HEALTH_INSURANCE_MESSAGE, HEALTH_INSURANCE_PATTERN } from '../patients/healthInsurance'
import { commonEthnicities } from '../patients/ethnicities'
import { QrScanInput } from '../patients/QrScanInput'
import { SAMPLE_LIST_PATH, sampleDetailPath } from './sampleAccess'
import {
  OTHER_CHOICE,
  SAMPLE_LIMITS,
  birthDateError,
  copyOfState,
  editBlockedReason,
  formatDateText,
  idNumberError,
  phoneError,
  registerBlockedReason,
  toFormValues,
  toSampleInput,
  valuesFromCard,
  type SampleFormValues,
} from './sampleForm'

const otherEthnicities = commonEthnicities.filter((value) => value !== KINH_ETHNICITY).map((value) => ({ value }))

const rejectWith = (message: string | null) => (message ? Promise.reject(new Error(message)) : Promise.resolve())

/**
 * Lập hoặc sửa phiếu đăng ký thông tin người bệnh (quyết định 118): 12 mục đúng thứ tự trên mẫu QT-KNGT/BM03, dùng được trên điện
 * thoại, máy tính bảng. Quét mã QR trên căn cước để điền sẵn họ tên, giới tính, ngày sinh, số căn cước, địa chỉ thường trú. Lập phiếu
 * mới từ phiếu đã quá hạn, đã thu hồi (quyết định 119): điền sẵn dữ liệu của phiếu đó (lấy từ phiếu vừa xem, không tải lại).
 */
export function SampleRegistrationFormPage() {
  const { id } = useParams()
  const context = useSampleContext()
  const existing = useSampleRegistration(id)
  const location = useLocation()
  const queryClient = useQueryClient()
  const copyOf = id ? null : copyOfState(location.state)
  const copyFrom = copyOf ? queryClient.getQueryData<SampleRegistration>(sampleKeys.detail(copyOf)) : undefined
  const navigate = useNavigate()
  const backTo = id ? sampleDetailPath(id) : SAMPLE_LIST_PATH
  const blocked = registerBlockedReason(context.data)
  const loadError = context.error ?? existing.error

  return (
    <>
      <PageHeader
        title={id ? `Sửa phiếu${existing.data ? ` ${existing.data.number}` : ''}` : 'Lập phiếu đăng ký'}
        extra={
          <Button icon={<ArrowLeftOutlined />} onClick={() => navigate(backTo)}>
            Quay lại
          </Button>
        }
      />
      {loadError ? (
        <Alert type="error" showIcon title={errorMessage(loadError)} />
      ) : context.isPending || (id && existing.isPending) ? (
        <Spin style={{ display: 'block', padding: 48 }} />
      ) : blocked ? (
        <Alert type="warning" showIcon title={blocked} />
      ) : existing.data && !existing.data.canEdit ? (
        <Alert type="warning" showIcon title={editBlockedReason(existing.data)} />
      ) : (
        // key: mở phiếu khác thì dựng lại form với dữ liệu của phiếu đó.
        <RegistrationForm
          key={existing.data?.id ?? (copyFrom ? `copy-${copyFrom.id}` : 'new')}
          existing={existing.data}
          copyFrom={copyFrom}
          unitName={context.data?.unit?.name}
          validHours={context.data?.validHours}
        />
      )}
    </>
  )
}

function RegistrationForm({
  existing,
  copyFrom,
  unitName,
  validHours,
}: {
  existing?: SampleRegistration
  copyFrom?: SampleRegistration
  unitName?: string
  validHours?: number
}) {
  const [form] = Form.useForm<SampleFormValues>()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [scanOpen, setScanOpen] = useState(false)
  const [scanError, setScanError] = useState<string | null>(null)
  const [scanWarnings, setScanWarnings] = useState<string[]>([])
  const [saveError, setSaveError] = useState<string | null>(null)
  const ethnicityChoice = Form.useWatch('ethnicityChoice', form)
  const religionChoice = Form.useWatch('religionChoice', form)

  const save = useMutation({
    mutationFn: (values: SampleFormValues) => {
      const input = toSampleInput(values)
      return existing ? sampleApi.update(existing.id, input) : sampleApi.create(input)
    },
    onSuccess: async (saved) => {
      queryClient.setQueryData(sampleKeys.detail(saved.id), saved)
      await queryClient.invalidateQueries({ queryKey: sampleKeys.lists })
      message.success(existing ? `Đã sửa phiếu ${saved.number}.` : `Đã lập phiếu ${saved.number}.`)
      navigate(sampleDetailPath(saved.id), { replace: true })
    },
    onError: (error) => setSaveError(errorMessage(error)),
  })

  const onScan = (raw: string) => {
    const parsed = parseCccdQr(raw)
    if (!parsed.ok) {
      setScanError(parsed.errors.join(' '))
      return
    }
    setScanError(null)
    setScanOpen(false)
    setScanWarnings(parsed.warnings)
    form.setFieldsValue(valuesFromCard(parsed.card))
    void form.validateFields(['citizenId', 'dateOfBirth']).catch(() => undefined)
    message.success('Đã điền thông tin từ căn cước. Kiểm tra lại rồi nhập các mục còn lại.')
  }

  return (
    <Card style={{ maxWidth: 820 }}>
      {copyFrom && (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={`Lập phiếu mới từ phiếu ${copyFrom.number}: kiểm tra lại thông tin rồi bấm Lưu phiếu.`}
          description="Phiếu mới có số mới, hạn nhận mẫu tính từ lúc lưu. Ghi số phiếu mới kèm mẫu."
        />
      )}
      <Flex justify="space-between" align="center" wrap gap={12} style={{ marginBottom: 16 }}>
        <Typography.Text type="secondary">
          {unitName ? `Đơn vị gửi mẫu: ${unitName}. ` : ''}
          {!existing && validHours ? `Lập phiếu không quá ${validHours} giờ trước khi gửi mẫu (bệnh viện nhận mẫu theo phiếu trong ${validHours} giờ kể từ lúc lập). ` : ''}
          Mục có dấu (*) bắt buộc nhập.
        </Typography.Text>
        <Button icon={<ScanOutlined />} onClick={() => setScanOpen(true)}>
          Quét căn cước
        </Button>
      </Flex>
      {scanWarnings.length > 0 && (
        <Alert type="warning" showIcon closable title={scanWarnings.join(' ')} style={{ marginBottom: 16 }} onClose={() => setScanWarnings([])} />
      )}
      <Form<SampleFormValues>
        form={form}
        layout="vertical"
        size="large"
        requiredMark={(label, { required }) => (
          <>
            {label}
            {required && (
              <span aria-hidden style={{ marginInlineStart: 4 }}>
                (*)
              </span>
            )}
          </>
        )}
        initialValues={existing ? toFormValues(existing) : copyFrom ? toFormValues(copyFrom) : undefined}
        scrollToFirstError
        onFinish={(values) => {
          setSaveError(null)
          save.mutate(values)
        }}
      >
        <Form.Item
          label="1. Họ và tên"
          name="fullName"
          rules={[
            { required: true, whitespace: true, message: 'Nhập họ và tên.' },
            { max: SAMPLE_LIMITS.fullName, message: `Họ và tên tối đa ${SAMPLE_LIMITS.fullName} ký tự.` },
          ]}
        >
          <Input autoComplete="off" />
        </Form.Item>
        <Row gutter={16}>
          <Col xs={24} sm={12}>
            <Form.Item label="2. Giới tính" name="gender" rules={[{ required: true, message: 'Chọn giới tính.' }]}>
              <Radio.Group
                options={[
                  { value: 'Male', label: 'Nam' },
                  { value: 'Female', label: 'Nữ' },
                ]}
              />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              label="3. Ngày sinh"
              name="dateOfBirth"
              required
              normalize={(value: string) => formatDateText(value ?? '')}
              rules={[{ validator: (_, value?: string) => rejectWith(birthDateError(value)) }]}
            >
              <Input inputMode="numeric" maxLength={10} placeholder="ngày/tháng/năm" autoComplete="off" />
            </Form.Item>
          </Col>
        </Row>
        <Form.Item label="4. Dân tộc" required style={{ marginBottom: 0 }}>
          <Flex gap={16} wrap align="flex-start">
            <Form.Item name="ethnicityChoice" rules={[{ required: true, message: 'Chọn dân tộc.' }]}>
              <Radio.Group
                aria-label="Dân tộc"
                options={[
                  { value: KINH_ETHNICITY, label: KINH_ETHNICITY },
                  { value: OTHER_CHOICE, label: 'Khác' },
                ]}
              />
            </Form.Item>
            {ethnicityChoice === OTHER_CHOICE && (
              <Form.Item
                name="ethnicityOther"
                style={{ flex: '1 1 220px' }}
                rules={[
                  { required: true, whitespace: true, message: 'Ghi rõ dân tộc.' },
                  { max: SAMPLE_LIMITS.ethnicity, message: `Dân tộc tối đa ${SAMPLE_LIMITS.ethnicity} ký tự.` },
                ]}
              >
                <AutoComplete
                  aria-label="Dân tộc khác, ghi rõ"
                  placeholder="Ghi rõ dân tộc"
                  options={otherEthnicities}
                  filterOption={(input, option) => (option?.value ?? '').toLowerCase().includes(input.toLowerCase())}
                />
              </Form.Item>
            )}
          </Flex>
        </Form.Item>
        <Form.Item label="5. Tôn giáo" required style={{ marginBottom: 0 }}>
          <Flex gap={16} wrap align="flex-start">
            <Form.Item name="religionChoice" rules={[{ required: true, message: 'Chọn tôn giáo.' }]}>
              <Radio.Group
                aria-label="Tôn giáo"
                options={[...LISTED_RELIGIONS.map((value) => ({ value, label: value })), { value: OTHER_CHOICE, label: 'Khác' }]}
              />
            </Form.Item>
            {religionChoice === OTHER_CHOICE && (
              <Form.Item
                name="religionOther"
                style={{ flex: '1 1 220px' }}
                rules={[
                  { required: true, whitespace: true, message: 'Ghi rõ tôn giáo.' },
                  { max: SAMPLE_LIMITS.religion, message: `Tôn giáo tối đa ${SAMPLE_LIMITS.religion} ký tự.` },
                ]}
              >
                <Input aria-label="Tôn giáo khác, ghi rõ" placeholder="Ghi rõ tôn giáo" autoComplete="off" />
              </Form.Item>
            )}
          </Flex>
        </Form.Item>
        <Row gutter={16}>
          <Col xs={24} sm={12}>
            <Form.Item
              label="6. Trình độ văn hóa"
              name="educationLevel"
              rules={[{ max: SAMPLE_LIMITS.educationLevel, message: `Tối đa ${SAMPLE_LIMITS.educationLevel} ký tự.` }]}
            >
              <Input placeholder="Ví dụ: 12/12" autoComplete="off" />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              label="7. Số căn cước/mã số định danh cá nhân/số hộ chiếu"
              name="citizenId"
              dependencies={['dateOfBirth', 'gender']}
              rules={[
                ({ getFieldValue }) => ({
                  validator: (_, value?: string) => rejectWith(idNumberError(value, getFieldValue('dateOfBirth'), getFieldValue('gender'))),
                }),
              ]}
            >
              <Input maxLength={24} autoComplete="off" />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              label="8. Mã thẻ Bảo hiểm y tế"
              name="healthInsuranceNumber"
              normalize={(value?: string) => value?.replace(/\s/g, '').toUpperCase()}
              rules={[{ pattern: HEALTH_INSURANCE_PATTERN, message: HEALTH_INSURANCE_MESSAGE }]}
            >
              <Input maxLength={17} autoComplete="off" />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              label="9. Nghề nghiệp"
              name="occupation"
              rules={[{ max: SAMPLE_LIMITS.occupation, message: `Tối đa ${SAMPLE_LIMITS.occupation} ký tự.` }]}
            >
              <Input autoComplete="off" />
            </Form.Item>
          </Col>
        </Row>
        <Form.Item
          label="10. Địa chỉ thường trú"
          name="permanentAddress"
          rules={[
            { required: true, whitespace: true, message: 'Nhập địa chỉ thường trú.' },
            { max: SAMPLE_LIMITS.address, message: `Địa chỉ tối đa ${SAMPLE_LIMITS.address} ký tự.` },
          ]}
        >
          <Input.TextArea autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
        <Form.Item label="11. Chỗ ở hiện nay" style={{ marginBottom: 0 }}>
          <Form.Item name="currentAddress" rules={[{ max: SAMPLE_LIMITS.address, message: `Địa chỉ tối đa ${SAMPLE_LIMITS.address} ký tự.` }]}>
            <Input.TextArea aria-label="Chỗ ở hiện nay" autoSize={{ minRows: 2, maxRows: 4 }} placeholder="Để trống nếu giống địa chỉ thường trú" />
          </Form.Item>
        </Form.Item>
        <Form.Item
          label="12. Số điện thoại liên lạc"
          name="phoneNumber"
          required
          rules={[{ validator: (_, value?: string) => rejectWith(phoneError(value)) }]}
        >
          <Input inputMode="tel" maxLength={20} autoComplete="off" style={{ maxWidth: 320 }} />
        </Form.Item>
        {saveError && <Alert type="error" showIcon title={saveError} style={{ marginBottom: 16 }} />}
        <Flex gap={12} wrap>
          <Button type="primary" htmlType="submit" icon={<SaveOutlined />} loading={save.isPending}>
            {existing ? 'Lưu thay đổi' : 'Lưu phiếu'}
          </Button>
          <Button disabled={save.isPending} onClick={() => navigate(existing ? sampleDetailPath(existing.id) : SAMPLE_LIST_PATH)}>
            Hủy bỏ
          </Button>
        </Flex>
      </Form>
      <Modal
        open={scanOpen}
        title="Quét căn cước của người bệnh"
        footer={null}
        destroyOnHidden
        onCancel={() => {
          setScanOpen(false)
          setScanError(null)
        }}
      >
        <Typography.Paragraph type="secondary">
          Quét mã QR trên căn cước (máy quét 2D, camera hoặc chụp ảnh) để điền sẵn họ tên, giới tính, ngày sinh, số căn cước và địa chỉ
          thường trú. Ảnh chỉ đọc ngay trên máy, không lưu.
        </Typography.Paragraph>
        <QrScanInput onScan={onScan} autoFocus />
        {scanError && <Alert type="warning" showIcon title={scanError} style={{ marginTop: 12 }} />}
      </Modal>
    </Card>
  )
}
