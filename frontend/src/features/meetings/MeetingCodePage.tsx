import { useQuery } from '@tanstack/react-query'
import { Button } from 'antd'
import dayjs from 'dayjs'
import { useNavigate, useParams } from 'react-router'
import { meetingKeys, meetingsApi } from '../../api/meetings'
import { logoImageUrl, useLogo } from '../../api/branding'
import { errorMessage } from '../../utils/formErrors'
import { useNow } from '../critical/criticalUtils'
import { meetingQrWidth, nextMeetingCodeRefreshMs } from './meetingCheckIn'
import { MeetingCodeView } from './MeetingCodeView'
import { meetingPath } from './meetingHelpers'

/**
 * Mã điểm danh của cuộc họp trên máy chiếu (quyết định 85b): người tổ chức, thư ký mở toàn màn hình (không có menu) khi phòng không có
 * màn hình hoặc họp ở nơi khác. Mã đổi mỗi 30 giây từ 15 phút trước giờ họp đến giờ kết thúc; người dự quét bằng điện thoại đã đăng ký.
 */
export function MeetingCodePage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const now = useNow()
  const logo = useLogo().data
  const code = useQuery({
    queryKey: meetingKeys.checkInCode(id),
    queryFn: ({ signal }) => meetingsApi.checkInCode(id, signal),
    refetchInterval: (query) => nextMeetingCodeRefreshMs(query.state.data),
    refetchIntervalInBackground: true,
    retry: 1,
  })
  const data = code.data

  return (
    <div
      style={{
        minHeight: '100vh',
        boxSizing: 'border-box',
        background: '#f4f8f8',
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'center',
        justifyContent: 'center',
        gap: 16,
        padding: 24,
      }}
    >
      <div style={{ fontSize: 'clamp(18px, 2.2vw, 26px)', color: '#12343b' }} aria-label="Giờ hiện tại">
        {dayjs(now).format('HH:mm:ss · DD/MM/YYYY')}
      </div>
      {code.isError && !data ? (
        <div role="alert" style={{ fontSize: 22, color: '#b42318', maxWidth: 640, textAlign: 'center' }}>
          Không lấy được mã điểm danh: {errorMessage(code.error)}
        </div>
      ) : null}
      {data ? (
        <MeetingCodeView
          code={data}
          receivedAtMs={code.dataUpdatedAt}
          nowMs={now}
          logoUrl={logo ? logoImageUrl(logo) : null}
          qrWidth={meetingQrWidth(window.innerWidth, window.innerHeight)}
        />
      ) : null}
      <Button type="link" onClick={() => void navigate(meetingPath(id))} style={{ color: '#4d6b70' }}>
        Quay lại cuộc họp
      </Button>
    </div>
  )
}
