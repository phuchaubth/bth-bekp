import { InboxOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Flex, Grid, Input, Typography, type InputRef } from 'antd'
import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../../api/http'
import { sampleApi, sampleKeys, useSampleContext, type SampleRegistration } from '../../api/sampleRegistrations'
import { BORDER } from '../../app/theme'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage, fieldErrorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { genderLabels } from '../patients/labels'
import { SampleStatusTag } from './SampleStatusTag'
import { SAMPLE_LIST_PATH, sampleDetailPath } from './sampleAccess'
import { validHoursText } from './sampleStatus'

/** Số phiếu đã nhận mẫu giữ lại ở cuối trang (trong lúc trang còn mở), mới nhất trên cùng. */
const RECENT_LIMIT = 20

const numberStyle = { fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' } as const

/**
 * Bệnh viện nhận mẫu theo phiếu đăng ký (quyết định 119): nhập số phiếu ghi kèm mẫu (đủ số, hoặc chỉ số ở cuối), đối chiếu thông tin
 * người bệnh rồi bấm Nhận mẫu. Chỉ phiếu còn chờ nhận mẫu mới nhận được: mẫu chưa có phiếu, phiếu đã thu hồi, quá hạn, đã nhận mẫu
 * đều bị từ chối kèm lý do. Mỗi lần tra phiếu có ghi nhật ký người xem (máy chủ ghi), nên tra theo yêu cầu, không tự tải lại.
 */
export function SampleReceivePage() {
  const context = useSampleContext()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const inputRef = useRef<InputRef>(null)
  const [number, setNumber] = useState('')
  const [found, setFound] = useState<SampleRegistration | null>(null)
  const [lookupFailure, setLookupFailure] = useState<{ searched: string; error: unknown } | null>(null)
  const [recent, setRecent] = useState<SampleRegistration[]>([])
  const validHours = context.data?.validHours

  // Phiếu vừa tra, vừa nhận: mở trang chi tiết thì dùng luôn, không tải lại (mỗi lần tải có ghi nhật ký).
  const remember = (registration: SampleRegistration) => queryClient.setQueryData(sampleKeys.detail(registration.id), registration)

  const lookup = useMutation({
    mutationFn: (text: string) => sampleApi.byNumber(text),
    onMutate: () => {
      setFound(null)
      setLookupFailure(null)
    },
    onSuccess: (registration) => {
      remember(registration)
      setFound(registration)
    },
    onError: (error, searched) => setLookupFailure({ searched, error }),
  })

  const receive = useMutation({
    mutationFn: (id: string) => sampleApi.receive(id),
    onSuccess: async (registration) => {
      remember(registration)
      setFound(registration)
      setRecent((current) => [registration, ...current.filter((r) => r.id !== registration.id)].slice(0, RECENT_LIMIT))
      message.success(`Đã nhận mẫu theo phiếu ${registration.number}.`)
      // Sẵn sàng cho mẫu tiếp theo.
      setNumber('')
      inputRef.current?.focus()
      await queryClient.invalidateQueries({ queryKey: sampleKeys.lists })
    },
  })

  const search = (text: string) => {
    const value = text.trim()
    receive.reset()
    if (!value) {
      setFound(null)
      setLookupFailure(null)
      return
    }
    lookup.mutate(value)
  }

  return (
    <>
      <PageHeader title="Nhận mẫu" />
      <Typography.Paragraph type="secondary" style={{ maxWidth: 820 }}>
        Nhập số phiếu đăng ký ghi kèm mẫu, đối chiếu thông tin người bệnh rồi bấm <Typography.Text strong>Nhận mẫu</Typography.Text>. Chỉ
        nhận mẫu theo phiếu còn chờ nhận mẫu: mẫu chưa có phiếu, phiếu đã thu hồi, đã quá hạn
        {validHours ? ` (${validHoursText(validHours)})` : ''} không nhận được.
      </Typography.Paragraph>
      <Card style={{ maxWidth: 820 }}>
        <Input.Search
          ref={inputRef}
          autoFocus
          allowClear
          size="large"
          enterButton="Tìm phiếu"
          aria-label="Số phiếu ghi kèm mẫu"
          placeholder="Số phiếu, ví dụ CLS-2026-000015"
          autoComplete="off"
          value={number}
          loading={lookup.isPending}
          onChange={(e) => setNumber(e.target.value)}
          onSearch={search}
        />
        <Typography.Paragraph type="secondary" style={{ marginTop: 8, marginBottom: 0 }}>
          Gõ đủ số phiếu, hoặc chỉ số ở cuối (15 thay cho CLS-2026-000015). Mẫu không ghi số phiếu: tìm theo họ tên, số căn cước ở trang{' '}
          <Link to={SAMPLE_LIST_PATH}>Phiếu đăng ký</Link> (lọc Chờ nhận mẫu), mở phiếu rồi bấm Nhận mẫu.
        </Typography.Paragraph>
        {lookupFailure && <LookupFailure {...lookupFailure} />}
        {found && (
          <FoundRegistration
            registration={found}
            validHours={validHours}
            receiving={receive.isPending}
            receiveError={receive.error}
            onReceive={() => receive.mutate(found.id)}
          />
        )}
      </Card>
      {recent.length > 0 && (
        <Card title="Đã nhận mẫu trong lúc mở trang này" size="small" style={{ maxWidth: 820, marginTop: 16 }}>
          <ul aria-label="Phiếu đã nhận mẫu" style={{ listStyle: 'none', margin: 0, padding: 0 }}>
            {recent.map((r) => (
              <li key={r.id} style={{ borderBottom: `1px solid ${BORDER}`, padding: '8px 0' }}>
                <Flex justify="space-between" gap={8} wrap>
                  <span>
                    <Link to={sampleDetailPath(r.id)} style={numberStyle}>
                      {r.number}
                    </Link>{' '}
                    · {r.fullName}
                  </span>
                  <Typography.Text type="secondary">
                    {r.sampleUnitCode} · {formatDateTime(r.receivedAtUtc)}
                  </Typography.Text>
                </Flex>
              </li>
            ))}
          </ul>
        </Card>
      )}
    </>
  )
}

/** Không tra được phiếu: không có phiếu (mẫu chưa có phiếu, không nhận), số gõ chưa đủ, nhiều phiếu cùng số cuối. */
function LookupFailure({ searched, error }: { searched: string; error: unknown }) {
  const notFound = error instanceof ApiError && error.code === 'samples.not_found'
  return (
    <Alert
      type="error"
      showIcon
      style={{ marginTop: 16 }}
      title={notFound ? `Không có phiếu đăng ký số "${searched}": không nhận mẫu.` : fieldErrorMessage(error, 'number')}
      description={
        notFound
          ? 'Kiểm tra lại số ghi kèm mẫu. Mẫu chưa có phiếu đăng ký thì đề nghị đơn vị gửi mẫu lập phiếu, rồi tra lại theo số phiếu mới.'
          : undefined
      }
    />
  )
}

/** Phiếu vừa tra: kết luận (nhận được hay không, vì sao), nút Nhận mẫu, thông tin người bệnh để đối chiếu với mẫu. */
function FoundRegistration({
  registration: r,
  validHours,
  receiving,
  receiveError,
  onReceive,
}: {
  registration: SampleRegistration
  validHours?: number
  receiving: boolean
  receiveError: unknown
  onReceive: () => void
}) {
  const narrow = Grid.useBreakpoint().sm === false
  return (
    <div style={{ marginTop: 16 }}>
      <Verdict registration={r} validHours={validHours} />
      {r.canReceive && (
        <>
          {!r.sampleUnitIsActive && (
            <Alert
              type="warning"
              showIcon
              style={{ marginTop: 8 }}
              title="Đơn vị gửi mẫu đã ngưng dùng. Phiếu lập trước khi ngưng vẫn nhận mẫu được khi còn hạn."
            />
          )}
          <Button
            type="primary"
            size="large"
            icon={<InboxOutlined />}
            block={narrow}
            loading={receiving}
            onClick={onReceive}
            style={{ marginTop: 12 }}
          >
            Nhận mẫu
          </Button>
        </>
      )}
      {receiveError ? <Alert type="error" showIcon style={{ marginTop: 12 }} title={errorMessage(receiveError)} /> : null}
      <Descriptions
        column={1}
        size="small"
        layout={narrow ? 'vertical' : 'horizontal'}
        style={{ marginTop: 16 }}
        styles={narrow ? undefined : { label: { width: 200 } }}
        title={
          <Flex gap={8} align="center" wrap>
            <span style={numberStyle}>Phiếu {r.number}</span>
            <SampleStatusTag status={r.status} />
          </Flex>
        }
        extra={<Link to={sampleDetailPath(r.id)}>Mở phiếu</Link>}
      >
        <Descriptions.Item label="Đơn vị gửi mẫu">
          {`${r.sampleUnitCode} – ${r.sampleUnitName}${r.sampleUnitIsActive ? '' : ' (ngưng dùng)'}`}
        </Descriptions.Item>
        <Descriptions.Item label="Họ và tên">
          <Typography.Text strong>{r.fullName}</Typography.Text>
        </Descriptions.Item>
        <Descriptions.Item label="Giới tính, ngày sinh">{`${genderLabels[r.gender]}, ${formatDate(r.dateOfBirth)}`}</Descriptions.Item>
        <Descriptions.Item label="Số căn cước/số hộ chiếu">{r.citizenId || '—'}</Descriptions.Item>
        <Descriptions.Item label="Mã thẻ Bảo hiểm y tế">{r.healthInsuranceNumber || '—'}</Descriptions.Item>
        <Descriptions.Item label="Số điện thoại">{r.phoneNumber}</Descriptions.Item>
        <Descriptions.Item label="Người lập">{`${r.createdByName}, ${formatDateTime(r.createdAtUtc)}`}</Descriptions.Item>
      </Descriptions>
    </div>
  )
}

/** Kết luận theo trạng thái: còn hạn (nhận được), quá hạn, đã thu hồi, đã nhận mẫu. */
function Verdict({ registration: r, validHours }: { registration: SampleRegistration; validHours?: number }) {
  const hours = validHours ? ` (${validHoursText(validHours)})` : ''
  switch (r.status) {
    case 'Pending':
      return <Alert type="success" showIcon title={`Phiếu còn hạn nhận mẫu đến ${formatDateTime(r.receiveDeadlineUtc)}.`} />
    case 'Expired':
      return (
        <Alert
          type="error"
          showIcon
          title={`Không nhận mẫu: phiếu đã quá hạn nhận mẫu từ ${formatDateTime(r.receiveDeadlineUtc)}${hours}.`}
          description="Đề nghị đơn vị gửi mẫu lập phiếu mới, ghi số phiếu mới kèm mẫu."
        />
      )
    case 'Cancelled':
      return (
        <Alert
          type="error"
          showIcon
          title={`Không nhận mẫu: phiếu đã thu hồi lúc ${formatDateTime(r.cancelledAtUtc)}${r.cancelledByName ? ` (${r.cancelledByName})` : ''}.`}
          description={`Lý do: ${r.cancelReason ?? ''}`}
        />
      )
    default:
      return (
        <Alert
          type="info"
          showIcon
          title={`Phiếu này đã được nhận mẫu lúc ${formatDateTime(r.receivedAtUtc)}${r.receivedByName ? ` (${r.receivedByName})` : ''}.`}
          description={r.canUndoReceive ? 'Ghi nhận nhầm thì mở phiếu, bấm Hủy nhận mẫu (ghi lý do).' : undefined}
        />
      )
  }
}
