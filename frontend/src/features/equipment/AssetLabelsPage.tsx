import { ArrowLeftOutlined, PrinterOutlined } from '@ant-design/icons'
import { useQuery } from '@tanstack/react-query'
import { Alert, Button, Flex, QRCode, Spin, Typography } from 'antd'
import { useLocation, useNavigate } from 'react-router'
import { assetCodeUrl, equipmentApi, equipmentKeys } from '../../api/equipment'
import { errorMessage } from '../../utils/formErrors'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import './equipment.css'

/** Tài sản cần in tem, chuyển từ danh sách hoặc hồ sơ qua trạng thái trang (không đưa vào địa chỉ: 200 mã quá dài cho IIS). */
function idsFrom(state: unknown): string[] {
  const ids = (state as { ids?: unknown } | null)?.ids
  return Array.isArray(ids) ? ids.filter((id): id is string => typeof id === 'string') : []
}

/**
 * In tem QR (Phòng CNTT, quyết định 70): trang riêng không có menu, khổ A4, 3 x 7 tem. Mã QR là đường dẫn trang tra mã của phần
 * mềm này: quét bằng điện thoại, máy tính bảng (camera) hoặc máy quét 2D là mở hồ sơ thiết bị (cần đăng nhập).
 */
export function AssetLabelsPage() {
  const location = useLocation()
  const navigate = useNavigate()
  const ids = idsFrom(location.state)
  const labels = useQuery({
    queryKey: equipmentKeys.labels(ids),
    queryFn: () => equipmentApi.labels(ids),
    enabled: ids.length > 0,
  })

  return (
    <div className="asset-labels-page">
      <Flex className="asset-labels-toolbar" gap={12} wrap align="center" style={{ marginBottom: 16 }}>
        <Button icon={<ArrowLeftOutlined />} onClick={() => void navigate(-1)}>
          Quay lại
        </Button>
        <Button type="primary" icon={<PrinterOutlined />} disabled={!labels.data?.length} onClick={() => window.print()}>
          In tem
        </Button>
        <Typography.Text type="secondary">
          {labels.data ? `${labels.data.length} tem · ` : ''}Khổ A4 dọc, 3 cột x 7 hàng; khi in chọn tỷ lệ 100% (Actual size), cắt theo
          đường nét đứt.
        </Typography.Text>
      </Flex>
      {ids.length === 0 ? (
        <Alert
          className="asset-labels-toolbar"
          type="info"
          showIcon
          title="Chưa chọn tài sản. Vào Trang thiết bị → Tài sản, đánh dấu các tài sản cần in rồi bấm In tem QR."
        />
      ) : labels.isError ? (
        <Alert className="asset-labels-toolbar" type="error" showIcon title={errorMessage(labels.error)} />
      ) : !labels.data ? (
        <Spin style={{ display: 'block', padding: 48 }} />
      ) : (
        <div className="asset-labels">
          {labels.data.map((label) => (
            <div className="asset-label" key={label.id} data-testid="asset-label">
              <div className="asset-label-qr">
                <QRCode type="svg" value={assetCodeUrl(label.code)} size={113} bordered={false} errorLevel="M" />
              </div>
              <div className="asset-label-text">
                <div className="asset-label-code">{label.code}</div>
                <div className="asset-label-name">{label.name}</div>
                <div className="asset-label-place">
                  {label.departmentName ?? WAREHOUSE_LABEL}
                  {label.location ? ` · ${label.location}` : ''}
                </div>
                <div className="asset-label-hint">Quét mã: xem lý lịch, báo hỏng</div>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
