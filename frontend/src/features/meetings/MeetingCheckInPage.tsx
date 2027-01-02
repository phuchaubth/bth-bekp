import { QrcodeOutlined, ScanOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Col, Empty, Flex, Row, Space, Tag, Typography } from 'antd'
import dayjs from 'dayjs'
import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { logoImageUrl, useLogo } from '../../api/branding'
import { meetingKeys, meetingsApi, useMyMeetings, type MeetingCheckInResult, type MeetingQrInput } from '../../api/meetings'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { PUNCH_PATH, punchDeviceStore } from '../attendance/punchDevice'
import { StationQrCard } from '../attendance/StationQrCard'
import { useNow } from '../critical/criticalUtils'
import { checkInColor, checkInText, codeSecondsLeft, meetingQrFromParams, nextMeetingCodeRefreshMs, parseMeetingQr, personalQrText } from './meetingCheckIn'
import { API_DATE, meetingPath } from './meetingHelpers'
import { useMeetingSaved } from './meetingMutations'

const CameraScannerModal = lazy(() => import('../patients/CameraScannerModal'))

const SCAN_HINT = 'Đưa mã QR trên màn hình phòng họp (hoặc máy chiếu) vào khung vuông, giữ yên 1–2 giây.'

/**
 * Điểm danh họp của người dự (quyết định 85b): quét mã QR của cuộc họp (màn hình tại phòng họp hoặc máy chiếu của thư ký) bằng điện
 * thoại đã đăng ký điểm danh, đang dùng Wi-Fi của bệnh viện; mã QR quét bằng camera của điện thoại mở thẳng trang này. Không quét được
 * thì mở mã cá nhân (đổi mỗi 30 giây) để thư ký quét. Kèm cuộc họp hôm nay và điểm danh của mình.
 */
export function MeetingCheckInPage() {
  const { user, hasPermission } = useAuth()
  const token = punchDeviceStore.get(user?.id)
  const saved = useMeetingSaved()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [params, setParams] = useSearchParams()
  const [scanning, setScanning] = useState(false)
  const [showCode, setShowCode] = useState(false)
  const [last, setLast] = useState<MeetingCheckInResult | null>(null)
  const today = dayjs().format(API_DATE)
  const mine = useMyMeetings(today, today)

  const checkIn = useMutation({
    mutationFn: (qr: MeetingQrInput) => meetingsApi.checkIn(token, qr),
    onSuccess: async (result) => {
      setLast(result)
      // Mở trang bằng mã trong địa chỉ thì danh sách hôm nay có thể đang tải dở (gửi trước khi điểm danh xong): React Query không tải
      // lại lần tải đầu đang dở, nên hủy lần tải đó rồi mới báo tải lại để danh sách có điểm danh vừa ghi.
      await queryClient.cancelQueries({ queryKey: meetingKeys.all })
      saved()
      const time = dayjs(result.checkedInAtUtc).format('HH:mm')
      void message.success(
        result.duplicate ? `Bạn đã điểm danh lúc ${time}.` : `Đã điểm danh lúc ${time}${result.lateMinutes > 0 ? ` (đi trễ ${result.lateMinutes} phút)` : ''}.`,
      )
    },
    onError: (error) => void message.error(errorMessage(error), 8),
  })

  // Mã QR trong địa chỉ trang (quét bằng camera của điện thoại): điểm danh một lần, bỏ mã khỏi địa chỉ để tải lại không gửi lại.
  const fromUrl = useRef(meetingQrFromParams(params))
  useEffect(() => {
    const qr = fromUrl.current
    if (!qr) {
      return
    }
    fromUrl.current = null
    setParams({}, { replace: true })
    checkIn.mutate(qr)
  }, [checkIn, setParams])

  const onScanned = (raw: string) => {
    setScanning(false)
    const qr = parseMeetingQr(raw)
    if (qr) {
      checkIn.mutate(qr)
    } else {
      void message.error('Mã vừa quét không phải mã điểm danh họp: quét mã trên màn hình phòng họp hoặc máy chiếu của thư ký.')
    }
  }

  const meetings = (mine.data ?? []).filter((m) => m.status !== 'Cancelled')

  return (
    <>
      <PageHeader title="Điểm danh họp" />
      <Row gutter={16}>
        <Col xs={24} lg={12}>
          <Card title="Quét mã tại phòng họp" size="small" style={{ marginBottom: 16 }}>
            <Typography.Paragraph type="secondary">
              Mã QR điểm danh hiện trên màn hình tại phòng họp hoặc máy chiếu của thư ký từ 15 phút trước giờ họp, đổi mỗi 30 giây; mỗi mã chỉ dùng được một lần (có người quét là đổi mã mới). Quét
              bằng điện thoại đã đăng ký điểm danh, đang dùng Wi-Fi của bệnh viện (mở camera của điện thoại hoặc bấm nút dưới đây).
            </Typography.Paragraph>
            {!token ? (
              <Alert
                type="warning"
                showIcon
                style={{ marginBottom: 12 }}
                title="Điện thoại này chưa đăng ký điểm danh cho tài khoản của bạn."
                description={
                  hasPermission(Permissions.AttendanceSelf) ? (
                    <>
                      Đăng ký ở trang <Link to={PUNCH_PATH}>Điểm danh</Link> (bấm Đăng ký điện thoại này, chờ Phòng TCCB duyệt), hoặc dùng mã cá nhân để
                      thư ký quét.
                    </>
                  ) : (
                    'Dùng mã cá nhân để thư ký quét.'
                  )
                }
              />
            ) : null}
            <Button type="primary" size="large" icon={<ScanOutlined />} loading={checkIn.isPending} onClick={() => setScanning(true)}>
              Quét mã QR tại phòng họp
            </Button>
            {last ? (
              <Alert
                type={last.lateMinutes > 0 ? 'warning' : 'success'}
                showIcon
                style={{ marginTop: 16 }}
                title={`${last.duplicate ? 'Bạn đã điểm danh' : 'Đã điểm danh'}: ${last.meeting.title}`}
                description={`${checkInText('Present', last.checkedInAtUtc, last.lateMinutes)}${last.registered ? ' · Đã đăng ký dự họp mở' : ''}`}
                action={
                  <Link to={meetingPath(last.meeting.id)}>Xem cuộc họp</Link>
                }
              />
            ) : null}
          </Card>
          <Card title="Cuộc họp hôm nay" size="small" style={{ marginBottom: 16 }}>
            {meetings.length === 0 ? (
              <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={mine.isPending ? 'Đang tải…' : 'Hôm nay bạn không có cuộc họp nào.'} />
            ) : (
              <Flex vertical gap={12} aria-label="Cuộc họp hôm nay">
                {meetings.map((m) => (
                  <Flex key={m.id} align="center" justify="space-between" gap={8} wrap>
                    <Space orientation="vertical" size={0}>
                      <Link to={meetingPath(m.id)}>{m.title}</Link>
                      <Typography.Text type="secondary" style={{ fontSize: 13 }}>
                        {dayjs(m.startsAtUtc).format('HH:mm')}–{dayjs(m.endsAtUtc).format('HH:mm')}
                        {m.roomName ? ` · ${m.roomName}` : m.location ? ` · ${m.location}` : ''}
                      </Typography.Text>
                    </Space>
                    <Tag color={checkInColor(m.me.attendance, m.me.lateMinutes)}>{checkInText(m.me.attendance, m.me.checkedInAtUtc, m.me.lateMinutes)}</Tag>
                  </Flex>
                ))}
              </Flex>
            )}
          </Card>
        </Col>
        <Col xs={24} lg={12}>
          <Card title="Mã cá nhân" size="small" style={{ marginBottom: 16 }}>
            <Typography.Paragraph type="secondary">
              Không quét được mã tại phòng (điện thoại chưa đăng ký, không có Wi-Fi của bệnh viện): mở mã cá nhân, đưa thư ký quét. Mã đổi mỗi
              30 giây, mỗi mã thư ký quét được một lần, chỉ dùng tại cuộc họp.
            </Typography.Paragraph>
            {showCode ? (
              <PersonalCode />
            ) : (
              <Button icon={<QrcodeOutlined />} onClick={() => setShowCode(true)}>
                Hiện mã cá nhân
              </Button>
            )}
          </Card>
        </Col>
      </Row>
      {scanning ? (
        <Suspense fallback={null}>
          <CameraScannerModal title="Quét mã QR điểm danh họp" hint={SCAN_HINT} onDetected={onScanned} onClose={() => setScanning(false)} />
        </Suspense>
      ) : null}
    </>
  )
}

/** Mã cá nhân (đổi mỗi 30 giây) theo khung thẻ mẫu 9, tên người dự và thời gian đổi mã. */
function PersonalCode() {
  const now = useNow()
  const logo = useLogo().data
  const code = useQuery({
    queryKey: meetingKeys.myCode,
    queryFn: ({ signal }) => meetingsApi.myCode(signal),
    refetchInterval: (query) => nextMeetingCodeRefreshMs(query.state.data ? { ...query.state.data, open: true } : null),
    refetchIntervalInBackground: true,
  })
  const data = code.data
  if (code.isError && !data) {
    return <Alert type="error" showIcon title={errorMessage(code.error)} />
  }
  if (!data) {
    return <Typography.Text type="secondary">Đang tải mã cá nhân…</Typography.Text>
  }
  return (
    <Space orientation="vertical" align="center" style={{ width: '100%' }}>
      <StationQrCard
        value={personalQrText(data)}
        width={Math.min(320, window.innerWidth - 64)}
        logoUrl={logo ? logoImageUrl(logo) : null}
        label={`Mã cá nhân điểm danh họp của ${data.fullName}`}
        heading="MÃ CÁ NHÂN"
        footer="Đưa thư ký quét để điểm danh"
      />
      <Typography.Text strong>{data.fullName}</Typography.Text>
      <Typography.Text type="secondary" aria-live="polite">
        Mã đổi sau {codeSecondsLeft(data, code.dataUpdatedAt, now)} giây
      </Typography.Text>
    </Space>
  )
}
