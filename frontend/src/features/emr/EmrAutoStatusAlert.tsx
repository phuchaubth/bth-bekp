import { Alert, Typography } from 'antd'
import dayjs from 'dayjs'
import type { EmrAutoStatus } from '../../api/emr'
import { formatDateTime } from '../../utils/format'
import { autoStartText } from './emrStates'

/** Máy chủ chạy mỗi phút một lượt; quá bấy nhiêu phút không có lượt nào là việc tự gửi đã ngừng chạy. */
const IDLE_MINUTES = 15

const style = { marginBottom: 16 }

function stoppedText({ sinceUtc, nextTryAtUtc, reason, needsFix }: NonNullable<EmrAutoStatus['stopped']>): string {
  const since = formatDateTime(sinceUtc)
  // Câu lý do của máy chủ thường đã có dấu chấm cuối.
  const why = reason.replace(/[.\s]+$/, '')
  // Quá giờ thử lại mà chưa có phiếu nào tới lượt thì máy chủ không trả giờ.
  const retry = nextTryAtUtc ? `thử lại lúc ${formatDateTime(nextTryAtUtc)}` : 'thử lại khi có phiếu tới lượt'
  return needsFix
    ? `Việc tự gửi đang dừng từ ${since}: ${why}. Báo Phòng CNTT. Phần mềm ${retry}.`
    : `HIS chưa nhận phiếu từ ${since}: ${why}. Phiếu vẫn chờ, phần mềm ${retry}.`
}

/**
 * Việc tự gửi (quyết định 206) đang chạy từ lúc nào, đang nghỉ vì HIS lỗi, hay không chạy nữa. `asOf`: lúc nhận các số này từ máy chủ; không so
 * với giờ hiện tại vì trang mở lâu chưa tải lại thì số nào cũng cũ.
 */
export function EmrAutoStatusAlert({ auto, asOf }: { auto: EmrAutoStatus; asOf: number }) {
  const { stopped, lastRunAtUtc } = auto
  // Vừa bật lại thì lượt gần nhất là của lần bật trước: tính cả từ lúc bật để không báo nhầm.
  const idle = [lastRunAtUtc, auto.startsAtUtc].every((at) => dayjs(asOf).diff(at, 'minute', true) > IDLE_MINUTES)
  return (
    <>
      <Typography.Paragraph>
        {autoStartText(auto.startsAtUtc)}: ký xong {auto.waitMinutes} phút thì gửi.
      </Typography.Paragraph>
      {stopped && <Alert type={stopped.needsFix ? 'error' : 'warning'} showIcon title={stoppedText(stopped)} style={style} />}
      {lastRunAtUtc === null ? (
        // Máy chủ vừa khởi động thì khoảng một phút đầu chưa có lượt nào: chưa phải lỗi.
        <Alert
          type="info"
          showIcon
          title="Từ khi máy chủ khởi động, việc tự gửi chưa chạy lượt nào. Chờ khoảng một phút rồi tải lại trang; vẫn thấy câu này thì báo Phòng CNTT."
          style={style}
        />
      ) : (
        idle && (
          <Alert
            type="warning"
            showIcon
            title={`Việc tự gửi không chạy từ ${formatDateTime(lastRunAtUtc)}. Báo Phòng CNTT; trong lúc chờ vẫn chọn phiếu rồi gửi tay được.`}
            style={style}
          />
        )
      )}
    </>
  )
}
