import { DownloadOutlined, SnippetsOutlined } from '@ant-design/icons'
import { Alert, App, Button, Descriptions, Flex, Input, Modal, Typography } from 'antd'
import { useMemo, useState } from 'react'
import { CONFIGURATION_FIELDS } from '../../api/equipment'
import { saveBlob } from '../../utils/download'
import { MACHINE_ASSET_LABELS, MACHINE_TOOL_FILE, machineToolBlob, parseMachineReport, type MachineReport } from './machineReport'

/** Trình duyệt chỉ cho đọc Clipboard ở trang HTTPS (hoặc localhost); trang HTTP thì người dùng bấm Ctrl+V vào ô. */
function canReadClipboard() {
  return window.isSecureContext && typeof navigator.clipboard?.readText === 'function'
}

/**
 * Lấy cấu hình từ máy (quyết định 72): tải công cụ lay-cau-hinh-may.ps1, chạy trên máy cần lấy cấu hình, dán kết quả vào đây; xem
 * trước các ô sẽ điền rồi bấm Điền vào hồ sơ. Ô cấu hình và Chi tiết cấu hình được thay; hãng, model, số serial (khi lập hồ sơ)
 * chỉ điền vào ô đang trống.
 */
export function MachineReportModal({
  withAssetFields,
  onApply,
  onClose,
}: {
  withAssetFields: boolean
  onApply: (report: MachineReport) => void
  onClose: () => void
}) {
  const [text, setText] = useState('')
  const { message } = App.useApp()
  const report = useMemo(() => parseMachineReport(text), [text])

  const paste = async () => {
    try {
      setText(await navigator.clipboard.readText())
    } catch {
      void message.error('Trình duyệt không cho đọc Clipboard: bấm vào ô bên dưới rồi nhấn Ctrl+V.')
    }
  }

  const preview = report
    ? [
        ...CONFIGURATION_FIELDS.filter((f) => f.key !== 'detail' && report.configuration[f.key]).map((f) => ({
          label: f.label,
          value: report.configuration[f.key] ?? '',
        })),
        ...(withAssetFields
          ? MACHINE_ASSET_LABELS.filter((f) => report.asset[f.key]).map((f) => ({
              label: f.label,
              value: `${report.asset[f.key] ?? ''} (điền khi ô đang trống)`,
            }))
          : []),
        {
          label: 'Chi tiết cấu hình',
          value: `${(report.configuration.detail ?? '').split('\n').length} dòng${report.truncated ? ', đã cắt còn 4.000 ký tự' : ''}`,
        },
      ]
    : []

  return (
    <Modal
      open
      width={720}
      title="Lấy cấu hình từ máy"
      okText="Điền vào hồ sơ"
      okButtonProps={{ disabled: !report }}
      onOk={() => report && onApply(report)}
      onCancel={onClose}
      destroyOnHidden
    >
      <ol style={{ paddingLeft: 20, marginTop: 0 }}>
        <li>
          <Flex gap={8} align="center" wrap>
            <span>Tải công cụ rồi chép vào máy cần lấy cấu hình (USB hoặc thư mục dùng chung).</span>
            <Button size="small" icon={<DownloadOutlined />} onClick={() => saveBlob(machineToolBlob(), MACHINE_TOOL_FILE)}>
              Tải công cụ
            </Button>
          </Flex>
        </li>
        <li>
          Trên máy đó, bấm chuột phải vào file <Typography.Text code>{MACHINE_TOOL_FILE}</Typography.Text>, chọn{' '}
          <Typography.Text strong>Run with PowerShell</Typography.Text>. Công cụ chỉ đọc thông tin phần cứng, hệ điều hành, mạng; không
          sửa gì trên máy, không gửi gì qua mạng.
        </li>
        <li>
          Kết quả được chép vào Clipboard và lưu file <Typography.Text code>cau-hinh-(tên máy).txt</Typography.Text> trên Desktop. Dán
          vào ô dưới đây.
        </li>
      </ol>
      {canReadClipboard() ? (
        <Button icon={<SnippetsOutlined />} onClick={() => void paste()} style={{ marginBottom: 8 }}>
          Dán từ Clipboard
        </Button>
      ) : null}
      <Input.TextArea
        aria-label="Kết quả của công cụ"
        placeholder="Dán kết quả vào đây (Ctrl+V)"
        autoSize={{ minRows: 5, maxRows: 10 }}
        value={text}
        onChange={(e) => setText(e.target.value)}
      />
      {text.trim() && !report ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginTop: 12 }}
          title="Không nhận ra kết quả của công cụ lấy cấu hình. Hãy dán toàn bộ nội dung (file cau-hinh-(tên máy).txt)."
        />
      ) : null}
      {report ? (
        <>
          <Typography.Paragraph strong style={{ margin: '12px 0 8px' }}>
            Sẽ điền vào hồ sơ:
          </Typography.Paragraph>
          <Descriptions size="small" bordered column={1}>
            {preview.map((item) => (
              <Descriptions.Item key={item.label} label={item.label}>
                {item.value}
              </Descriptions.Item>
            ))}
          </Descriptions>
        </>
      ) : null}
    </Modal>
  )
}
