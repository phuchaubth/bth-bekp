import { ArrowLeftOutlined, PrinterOutlined } from '@ant-design/icons'
import { Alert, Button, Flex, Spin, Typography } from 'antd'
import { useNavigate, useParams } from 'react-router'
import { formatMoney } from '../../api/equipment'
import { DISK_HANDLING_LABELS, DISPOSAL_METHOD_LABELS, DISPOSAL_STATUS_LABELS, useDisposal } from '../../api/equipmentDisposals'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import './equipment.css'

/**
 * Hồ sơ thanh lý thiết bị CNTT (quyết định 70, phần 70d): trang riêng không có menu, khổ A4 dọc. Danh sách tài sản, ghi nhận tháo ổ lưu
 * trữ (QĐ-03), quyết định, kết quả thực hiện; chỗ ký Phòng CNTT, người tháo ổ, lãnh đạo.
 */
export function DisposalReportPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const disposal = useDisposal(id)
  const data = disposal.data
  const storage = data?.items.filter((i) => i.hasStorage) ?? []

  return (
    <div className="inventory-report-page">
      <Flex className="asset-labels-toolbar" gap={12} wrap align="center" style={{ marginBottom: 16 }}>
        <Button icon={<ArrowLeftOutlined />} onClick={() => void navigate(-1)}>
          Quay lại
        </Button>
        <Button type="primary" icon={<PrinterOutlined />} disabled={!data} onClick={() => window.print()}>
          In hồ sơ
        </Button>
        <Typography.Text type="secondary">Khổ A4 dọc. Ký tên sau khi in.</Typography.Text>
      </Flex>
      {disposal.isError ? (
        <Alert className="asset-labels-toolbar" type="error" showIcon title={errorMessage(disposal.error)} />
      ) : !data ? (
        <Spin style={{ display: 'block', padding: 48 }} />
      ) : (
        <article className="inventory-report">
          <h1>HỒ SƠ THANH LÝ THIẾT BỊ CÔNG NGHỆ THÔNG TIN</h1>
          <p className="inventory-report-center">Số {data.number}</p>
          <p>
            <strong>Trạng thái:</strong> {DISPOSAL_STATUS_LABELS[data.status]} · <strong>Lập hồ sơ:</strong>{' '}
            {`${data.createdByName}, ${formatDateTime(data.createdAtUtc)}`}
          </p>
          <p>
            <strong>Lý do:</strong> {data.reason}
          </p>
          {data.decisionNumber ? (
            <p>
              <strong>Quyết định:</strong> {`số ${data.decisionNumber} ngày ${data.decisionDate ? formatDate(data.decisionDate) : ''}`}
              {data.approvedByName ? `, ${data.approvedByName}` : ''}
            </p>
          ) : null}
          {data.method ? (
            <p>
              <strong>Kết quả:</strong> {`${DISPOSAL_METHOD_LABELS[data.method]} ngày ${data.disposedOn ? formatDate(data.disposedOn) : ''}`}
              {data.recipient ? `, ${data.recipient}` : ''}
              {`, thu về ${formatMoney(data.proceeds)}`}
            </p>
          ) : null}
          {data.closeReason ? (
            <p className="inventory-report-warning">
              {data.status === 'Rejected' ? 'Không được duyệt' : 'Đã hủy'}: {data.closeReason}
            </p>
          ) : null}
          <table className="inventory-report-table">
            <thead>
              <tr>
                <th>STT</th>
                <th>Mã</th>
                <th>Tên tài sản</th>
                <th>Số serial</th>
                <th>Khoa</th>
                <th>Nguyên giá</th>
              </tr>
            </thead>
            <tbody>
              {data.items.map((item, index) => (
                <tr key={item.assetId}>
                  <td>{index + 1}</td>
                  <td>{item.assetCode}</td>
                  <td>{item.assetName}</td>
                  <td>{item.serialNumber ?? '—'}</td>
                  <td>{item.departmentName ?? '—'}</td>
                  <td>{formatMoney(item.cost)}</td>
                </tr>
              ))}
              <tr>
                <td colSpan={5}>
                  <strong>Tổng cộng</strong>
                </td>
                <td>
                  <strong>{formatMoney(data.totalCost)}</strong>
                </td>
              </tr>
            </tbody>
          </table>
          {storage.length > 0 ? (
            <>
              <h2>Tháo ổ lưu trữ (QĐ-03)</h2>
              <table className="inventory-report-table" aria-label="Tháo ổ lưu trữ">
                <thead>
                  <tr>
                    <th>Mã</th>
                    <th>Serial ổ</th>
                    <th>Người tháo, ngày</th>
                    <th>Nơi lưu</th>
                    <th>Xử lý</th>
                  </tr>
                </thead>
                <tbody>
                  {storage.map((item) => (
                    <tr key={item.assetId}>
                      <td>{item.assetCode}</td>
                      <td>{item.diskSerial ?? 'Chưa ghi nhận'}</td>
                      <td>{item.diskRemovedBy ? `${item.diskRemovedBy}, ${item.diskRemovedOn ? formatDate(item.diskRemovedOn) : ''}` : '—'}</td>
                      <td>{item.diskStoragePlace ?? '—'}</td>
                      <td>
                        {item.diskHandling === 'Destroyed'
                          ? `${DISK_HANDLING_LABELS.Destroyed} ${item.destroyedOn ? formatDate(item.destroyedOn) : ''}, biên bản ${item.destructionMinutes ?? ''}`
                          : item.diskHandling
                            ? DISK_HANDLING_LABELS[item.diskHandling]
                            : '—'}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          ) : null}
          <div className="inventory-report-signatures">
            {['Phòng Công nghệ thông tin', 'Người tháo ổ lưu trữ', 'Lãnh đạo bệnh viện'].map((role) => (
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
