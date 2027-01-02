import { ArrowLeftOutlined, PrinterOutlined } from '@ant-design/icons'
import { Alert, Button, Flex, Spin, Typography } from 'antd'
import { useNavigate, useParams } from 'react-router'
import { formatMoney } from '../../api/equipment'
import { TRANSFER_STATUS_LABELS, TRANSFER_STEP_LABELS, useTransfer } from '../../api/equipmentTransfers'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import './equipment.css'

/** Hạ chữ đầu của nhãn để ghép vào câu, giữ nguyên chữ viết tắt ("Chờ Phòng CNTT duyệt" thành "chờ Phòng CNTT duyệt"). */
const lowerFirst = (text: string) => text.charAt(0).toLowerCase() + text.slice(1)

/**
 * Phiếu điều chuyển, biên bản bàn giao thiết bị CNTT (quyết định 70, phần 70d): trang riêng không có menu, khổ A4 dọc. Đã bàn giao thì
 * là biên bản bàn giao (tình trạng từng tài sản lúc giao); chưa bàn giao thì là phiếu điều chuyển. Các cấp đã duyệt ghi trên phiếu; bên
 * giao, bên nhận, Phòng CNTT ký sau khi in.
 */
export function TransferReportPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const transfer = useTransfer(id)
  const data = transfer.data
  const handed = data?.status === 'Completed'

  return (
    <div className="inventory-report-page">
      <Flex className="asset-labels-toolbar" gap={12} wrap align="center" style={{ marginBottom: 16 }}>
        <Button icon={<ArrowLeftOutlined />} onClick={() => void navigate(-1)}>
          Quay lại
        </Button>
        <Button type="primary" icon={<PrinterOutlined />} disabled={!data} onClick={() => window.print()}>
          {handed ? 'In biên bản' : 'In phiếu'}
        </Button>
        <Typography.Text type="secondary">Khổ A4 dọc. Bên giao, bên nhận, phòng quản lý thiết bị ký sau khi in.</Typography.Text>
      </Flex>
      {transfer.isError ? (
        <Alert className="asset-labels-toolbar" type="error" showIcon title={errorMessage(transfer.error)} />
      ) : !data ? (
        <Spin style={{ display: 'block', padding: 48 }} />
      ) : (
        <article className="inventory-report">
          <h1>{handed ? 'BIÊN BẢN BÀN GIAO THIẾT BỊ CÔNG NGHỆ THÔNG TIN' : 'PHIẾU ĐIỀU CHUYỂN THIẾT BỊ CÔNG NGHỆ THÔNG TIN'}</h1>
          <p className="inventory-report-center">Số {data.number}</p>
          {!handed ? <p className="inventory-report-warning">Trạng thái: {lowerFirst(TRANSFER_STATUS_LABELS[data.status])}; chưa bàn giao.</p> : null}
          <p>
            <strong>Bên giao:</strong> {data.fromName} · <strong>Bên nhận:</strong> {data.toName}
            {data.toLocation ? `, vị trí ${data.toLocation}` : ''}
            {data.receiverName ? `, người nhận ${data.receiverName}` : ''}
          </p>
          <p>
            <strong>Lý do:</strong> {data.reason}
          </p>
          <p>
            <strong>Lập phiếu:</strong> {`${data.createdByName}, ${formatDateTime(data.createdAtUtc)}`}
            {data.expectedDate ? (
              <>
                {' · '}
                <strong>Ngày dự kiến:</strong> {formatDate(data.expectedDate)}
              </>
            ) : null}
            {data.completedAtUtc ? (
              <>
                {' · '}
                <strong>Bàn giao:</strong> {`${data.completedByName ?? ''}, ${formatDateTime(data.completedAtUtc)}`}
              </>
            ) : null}
          </p>
          <table className="inventory-report-table">
            <thead>
              <tr>
                <th>STT</th>
                <th>Mã</th>
                <th>Tên tài sản</th>
                <th>Số serial</th>
                <th>Nguyên giá</th>
                <th>{handed ? 'Tình trạng khi giao' : 'Vị trí cũ'}</th>
              </tr>
            </thead>
            <tbody>
              {data.items.map((item, index) => (
                <tr key={item.assetId}>
                  <td>{index + 1}</td>
                  <td>{item.assetCode}</td>
                  <td>{item.assetName}</td>
                  <td>{item.serialNumber ?? '—'}</td>
                  <td>{formatMoney(item.cost)}</td>
                  <td>{(handed ? item.condition : item.fromLocation) ?? '—'}</td>
                </tr>
              ))}
              <tr>
                <td colSpan={4}>
                  <strong>Tổng cộng</strong>
                </td>
                <td>
                  <strong>{formatMoney(data.totalCost)}</strong>
                </td>
                <td />
              </tr>
            </tbody>
          </table>
          {data.handoverNote ? (
            <p style={{ marginTop: 8 }}>
              <strong>Ghi chú bàn giao:</strong> {data.handoverNote}
            </p>
          ) : null}
          <h2>Các cấp duyệt</h2>
          <table className="inventory-report-table" aria-label="Các cấp duyệt">
            <tbody>
              {data.steps.map((step) => (
                <tr key={step.step}>
                  <td>{TRANSFER_STEP_LABELS[step.step]}</td>
                  <td>
                    {step.state === 'Approved' || step.state === 'Rejected'
                      ? `${step.state === 'Approved' ? 'Đã duyệt' : 'Từ chối'}: ${step.actorName ?? ''}, ${step.atUtc ? formatDateTime(step.atUtc) : ''}`
                      : 'Chưa duyệt'}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="inventory-report-signatures">
            {['Bên giao', 'Bên nhận', 'Phòng Công nghệ thông tin'].map((role) => (
              <div key={role}>
                <strong>{role}</strong>
                <div>(Ký, ghi rõ họ tên)</div>
              </div>
            ))}
          </div>
        </article>
      )}
    </div>
  )
}
