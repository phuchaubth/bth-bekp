import { CheckCircleFilled, DeleteOutlined, MobileOutlined, QrcodeOutlined, WifiOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Flex, Input, Popconfirm, Space, Spin, Tag, Typography } from 'antd'
import dayjs from 'dayjs'
import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router'
import {
  attendanceApi,
  attendanceKeys,
  formatPunchTime,
  type AttendanceExplanationKind,
  type AttendancePunchMe,
  type AttendancePunchResult,
  type AttendanceQrInput,
} from '../../api/attendance'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useAttendanceSaved, weekdayLabel } from './attendanceHelpers'
import { ExplanationModal } from './PunchModals'
import { DeviceStatusTag, ExplanationStatusTag, LateEarly, PunchDayTag, PunchItemText } from './PunchParts'
import { parsePunchQr, punchDeviceStore, qrFromParams, suggestedDeviceName } from './punchDevice'

const CameraScannerModal = lazy(() => import('../patients/CameraScannerModal'))

const SCAN_HINT = 'Đưa mã QR trên màn hình điểm danh của khoa vào khung vuông, giữ yên 1–2 giây.'

/** Vì sao chưa bấm điểm danh được (theo thứ tự cần làm). */
function blockedReason(me: AttendancePunchMe): string | null {
  if (!me.networksConfigured) {
    return 'Phần mềm chưa khai báo dải mạng của bệnh viện nên chưa điểm danh được: báo Phòng CNTT.'
  }
  if (!me.insideNetwork) {
    return 'Điện thoại chưa dùng Wi-Fi của bệnh viện: bật Wi-Fi của bệnh viện (tắt 4G nếu cần) rồi tải lại trang.'
  }
  if (!me.device) {
    return 'Điện thoại chưa đăng ký điểm danh: đăng ký ở phần “Điện thoại điểm danh” bên dưới.'
  }
  if (!me.thisDevice) {
    return 'Điện thoại (trình duyệt) đang mở trang không phải điện thoại đã đăng ký điểm danh.'
  }
  if (me.device.status === 'Pending') {
    return 'Điện thoại đang chờ Phòng TCCB duyệt.'
  }
  return me.canPunch ? null : 'Chưa điểm danh được.'
}

/**
 * Điểm danh vào/ra (quyết định 81b) trên điện thoại của nhân viên: quét mã QR trên màn hình điểm danh tại khoa (bằng nút quét trong trang,
 * hoặc bằng camera của điện thoại: mã mở thẳng trang này và điểm danh luôn) hoặc bấm nút điểm danh. Phải dùng Wi-Fi của bệnh viện và
 * đúng điện thoại đã đăng ký, đã được Phòng TCCB duyệt. Đi trễ, về sớm quá số phút cho phép thì giải trình ngay trên trang.
 */
export function PunchPage() {
  const { user } = useAuth()
  // Khóa của điện thoại này (trình duyệt này) cho tài khoản đang đăng nhập; đổi khi đăng ký hoặc gỡ.
  const [token, setToken] = useState(() => punchDeviceStore.get(user?.id))
  const queryClient = useQueryClient()
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const [params, setParams] = useSearchParams()
  const [scanning, setScanning] = useState(false)
  const [explaining, setExplaining] = useState<{ kind: AttendanceExplanationKind; minutes: number } | null>(null)
  const [last, setLast] = useState<AttendancePunchResult | null>(null)
  const [deviceName, setDeviceName] = useState(() => suggestedDeviceName())
  const me = useQuery({
    queryKey: [...attendanceKeys.myPunch, token],
    queryFn: ({ signal }) => attendanceApi.myPunch(token, signal),
    refetchInterval: 60_000,
  })
  const data = me.data

  const punch = useMutation({
    mutationFn: (qr: AttendanceQrInput | null) => attendanceApi.punch(token, qr),
    onSuccess: (result) => {
      setLast(result)
      saved()
      const time = formatPunchTime(result.punch.time)
      void message.success(
        result.duplicate ? `Đã điểm danh lúc ${time} (bấm lại trong 1 phút không ghi thêm).` : `Đã điểm danh lúc ${time}.`,
      )
    },
    onError: (error) => void message.error(errorMessage(error), 6),
  })
  const register = useMutation({
    mutationFn: (name: string) => attendanceApi.registerDevice(name),
    onSuccess: (result) => {
      if (user) {
        punchDeviceStore.set(user.id, result.token)
      }
      setToken(result.token)
      void message.success('Đã đăng ký điện thoại: chờ Phòng TCCB duyệt rồi điểm danh.')
    },
    onError: (error) => void message.error(errorMessage(error), 6),
  })
  const revoke = useMutation({
    mutationFn: (id: string) => attendanceApi.revokeMyDevice(id),
    onSuccess: () => {
      if (data?.thisDevice) {
        punchDeviceStore.clear()
        setToken(null)
      }
      void queryClient.invalidateQueries({ queryKey: attendanceKeys.myPunch })
      void message.success('Đã gỡ điện thoại điểm danh.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })

  // Mã QR trong địa chỉ trang (quét bằng camera của điện thoại): điểm danh một lần, bỏ mã khỏi địa chỉ để tải lại không gửi lại.
  const fromUrl = useRef(qrFromParams(params))
  useEffect(() => {
    const qr = fromUrl.current
    if (!qr) {
      return
    }
    fromUrl.current = null
    setParams({}, { replace: true })
    punch.mutate(qr)
  }, [punch, setParams])

  const onScanned = (raw: string) => {
    setScanning(false)
    const qr = parsePunchQr(raw)
    if (qr) {
      punch.mutate(qr)
    } else {
      void message.error('Mã vừa quét không phải mã điểm danh: quét mã trên màn hình điểm danh của khoa.')
    }
  }

  const reason = data ? blockedReason(data) : null
  const day = data?.day
  const heldByOther = !token && punchDeviceStore.heldByOther(user?.id)

  return (
    <>
      <PageHeader title="Điểm danh" />
      {me.isError ? <Alert type="error" showIcon title={errorMessage(me.error)} style={{ marginBottom: 16 }} /> : null}
      {me.isLoading ? (
        <Flex justify="center" style={{ padding: 48 }}>
          <Spin />
        </Flex>
      ) : null}
      {data && day ? (
        <Flex vertical gap={16} style={{ maxWidth: 640 }}>
          {data.punchFromDate === null ? (
            <Alert
              type="info"
              showIcon
              title="Phòng TCCB chưa chọn ngày bắt đầu tính công theo điểm danh: điểm danh vẫn được ghi lại để làm quen, công vẫn tính như trước."
            />
          ) : null}
          {data.exempt ? <Alert type="info" showIcon title="Bạn được miễn điểm danh: ngày làm việc tự tính công." /> : null}
          <Card size="small" title={`Hôm nay, ${weekdayLabel(data.today)} ${formatDate(data.today)}`}>
            <Flex vertical gap={12}>
              <Space wrap size={[8, 4]}>
                <PunchDayTag day={day} />
                <span>
                  Vào <strong>{formatPunchTime(day.in)}</strong> · Ra <strong>{formatPunchTime(day.out)}</strong>
                </span>
              </Space>
              <Typography.Text type="secondary">
                {data.campusName ? `${data.campusName}: ` : ''}sáng {data.morningStart}–{data.morningEnd}, chiều {data.afternoonStart}–
                {data.afternoonEnd}; cho phép trễ, sớm {data.graceMinutes} phút.{' '}
                {data.requiredHalves.length === 0
                  ? 'Hôm nay không phải ngày làm việc của khoa/phòng.'
                  : data.requiredHalves.length === 1
                    ? 'Hôm nay khoa/phòng làm buổi sáng.'
                    : null}
              </Typography.Text>
              <LateEarly day={day} />
              <Space wrap>
                {day.lateBeyondGrace && !day.lateExplanation ? (
                  <Button onClick={() => setExplaining({ kind: 'Late', minutes: day.lateMinutes })}>Giải trình đi trễ</Button>
                ) : null}
                {day.earlyBeyondGrace && !day.earlyExplanation ? (
                  <Button onClick={() => setExplaining({ kind: 'Early', minutes: day.earlyMinutes })}>Giải trình về sớm</Button>
                ) : null}
              </Space>
              {reason ? <Alert type={data.device?.status === 'Pending' ? 'info' : 'warning'} showIcon title={reason} /> : null}
              <Flex gap={8} wrap>
                <Button
                  type="primary"
                  size="large"
                  icon={<QrcodeOutlined />}
                  disabled={!data.canPunch}
                  loading={punch.isPending && punch.variables !== null}
                  onClick={() => setScanning(true)}
                  style={{ flex: '1 1 220px' }}
                >
                  Quét mã QR tại khoa
                </Button>
                <Button
                  size="large"
                  icon={<CheckCircleFilled />}
                  disabled={!data.canPunch}
                  loading={punch.isPending && punch.variables === null}
                  onClick={() => punch.mutate(null)}
                  style={{ flex: '1 1 220px' }}
                >
                  Điểm danh
                </Button>
              </Flex>
              {last ? (
                <Alert
                  type="success"
                  showIcon
                  title={`${last.duplicate ? 'Đã có lượt điểm danh' : 'Đã điểm danh'} lúc ${formatPunchTime(last.punch.time)}${
                    last.punch.departmentName ? ` tại ${last.punch.departmentName}` : ''
                  }.`}
                />
              ) : null}
            </Flex>
          </Card>
          <Card size="small" title="Các lần điểm danh hôm nay">
            {data.punches.length === 0 ? (
              <Typography.Text type="secondary">Chưa điểm danh lần nào hôm nay.</Typography.Text>
            ) : (
              <Flex vertical gap={6} role="list" aria-label="Các lần điểm danh hôm nay">
                {data.punches.map((item) => (
                  <div key={item.occurredAtUtc} role="listitem">
                    <PunchItemText punch={item} />
                  </div>
                ))}
              </Flex>
            )}
            {day.lateExplanation || day.earlyExplanation ? (
              <Space orientation="vertical" size={4} style={{ marginTop: 8 }}>
                {[day.lateExplanation, day.earlyExplanation].filter((e) => e !== null).map((e) => (
                  <Space key={e.id} size={4} wrap>
                    <span>
                      Giải trình {e.kind === 'Late' ? 'đi trễ' : 'về sớm'}: {e.reason}
                    </span>
                    <ExplanationStatusTag explanation={e} />
                  </Space>
                ))}
              </Space>
            ) : null}
          </Card>
          <Card size="small" title="Điện thoại điểm danh">
            <Flex vertical gap={12}>
              <Space wrap size={[8, 4]}>
                <WifiOutlined />
                {data.insideNetwork ? (
                  <Tag color="success">Đang dùng mạng của bệnh viện</Tag>
                ) : (
                  <Tag color="warning">Chưa dùng mạng của bệnh viện</Tag>
                )}
              </Space>
              {data.device ? (
                <Descriptions size="small" column={1} bordered>
                  <Descriptions.Item label="Điện thoại">
                    <Space wrap>
                      <MobileOutlined />
                      {data.device.name}
                      <DeviceStatusTag status={data.device.status} />
                      {data.thisDevice ? <Tag color="blue">Điện thoại đang dùng</Tag> : null}
                    </Space>
                  </Descriptions.Item>
                  <Descriptions.Item label="Đăng ký lúc">{formatDateTime(data.device.registeredAtUtc)}</Descriptions.Item>
                  {data.device.decidedByName ? (
                    <Descriptions.Item label="Phòng TCCB">
                      {data.device.decidedByName}
                      {data.device.decidedAtUtc ? `, ${formatDateTime(data.device.decidedAtUtc)}` : ''}
                    </Descriptions.Item>
                  ) : null}
                </Descriptions>
              ) : null}
              {data.device && !data.thisDevice ? (
                <Alert
                  type="warning"
                  showIcon
                  title="Đổi điện thoại hoặc trình duyệt: đăng ký lại bên dưới và chờ Phòng TCCB duyệt. Điện thoại cũ hết hiệu lực khi điện thoại mới được duyệt."
                />
              ) : null}
              {heldByOther ? (
                <Alert
                  type="info"
                  showIcon
                  title="Trình duyệt này đang đăng ký điểm danh cho tài khoản khác. Mỗi điện thoại chỉ điểm danh cho một người: đăng ký cho tài khoản này thì tài khoản kia không điểm danh được trên điện thoại này nữa."
                />
              ) : null}
              {!data.device || !data.thisDevice ? (
                <Flex gap={8} wrap>
                  <Input
                    aria-label="Tên điện thoại"
                    value={deviceName}
                    maxLength={100}
                    onChange={(event) => setDeviceName(event.target.value)}
                    style={{ flex: '1 1 220px' }}
                  />
                  <Button
                    type="primary"
                    icon={<MobileOutlined />}
                    disabled={!data.insideNetwork || deviceName.trim() === ''}
                    loading={register.isPending}
                    onClick={() => register.mutate(deviceName.trim())}
                  >
                    Đăng ký điện thoại này
                  </Button>
                </Flex>
              ) : null}
              {data.device ? (
                <Popconfirm
                  title="Gỡ điện thoại điểm danh?"
                  description="Gỡ rồi muốn điểm danh lại phải đăng ký và chờ Phòng TCCB duyệt."
                  okText="Gỡ"
                  cancelText="Không"
                  onConfirm={() => revoke.mutate(data.device!.id)}
                >
                  <Button danger icon={<DeleteOutlined />} loading={revoke.isPending} style={{ alignSelf: 'flex-start' }}>
                    Gỡ điện thoại này khỏi điểm danh
                  </Button>
                </Popconfirm>
              ) : null}
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                Đăng ký khi đang dùng Wi-Fi của bệnh viện. Mỗi người một điện thoại; Phòng TCCB duyệt xong mới điểm danh được. Cập nhật lúc{' '}
                {dayjs(me.dataUpdatedAt).format('HH:mm:ss')}.
              </Typography.Text>
            </Flex>
          </Card>
        </Flex>
      ) : null}
      {scanning ? (
        <Suspense fallback={null}>
          <CameraScannerModal title="Quét mã QR điểm danh" hint={SCAN_HINT} onDetected={onScanned} onClose={() => setScanning(false)} />
        </Suspense>
      ) : null}
      {explaining && data ? (
        <ExplanationModal date={data.today} kind={explaining.kind} minutes={explaining.minutes} onClose={() => setExplaining(null)} />
      ) : null}
    </>
  )
}
