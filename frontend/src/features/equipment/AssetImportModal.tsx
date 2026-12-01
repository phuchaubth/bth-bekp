import { DownloadOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Modal, Table, Typography, type TableColumnsType } from 'antd'
import { useRef, useState } from 'react'
import {
  ASSET_STATUS_LABELS,
  equipmentApi,
  equipmentKeys,
  type AssetImportError,
  type AssetImportResult,
  type AssetImportRow,
} from '../../api/equipment'
import { saveBlob } from '../../utils/download'
import { errorMessage } from '../../utils/formErrors'
import { WAREHOUSE_LABEL } from './EquipmentParts'

/** File nhập tối đa 1 MB (như máy chủ). */
const MAX_BYTES = 1024 * 1024

interface SelectedFile {
  name: string
  content: string
}

function readAsDataUrl(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(reader.result as string)
    reader.onerror = () => reject(new Error('Không đọc được file.'))
    reader.readAsDataURL(file)
  })
}

const errorColumns: TableColumnsType<AssetImportError & { key: number }> = [
  { title: 'Dòng', dataIndex: 'row', width: 70 },
  { title: 'Cột', dataIndex: 'column', width: 170, render: (column: string | null) => column ?? '—' },
  { title: 'Lỗi', dataIndex: 'message' },
]

const rowColumns: TableColumnsType<AssetImportRow> = [
  { title: 'Dòng', dataIndex: 'row', width: 70 },
  {
    title: 'Mã tài sản',
    dataIndex: 'code',
    render: (code: string | null) => code ?? <Typography.Text type="secondary">Tự sinh</Typography.Text>,
  },
  { title: 'Tên tài sản', dataIndex: 'name' },
  { title: 'Loại', dataIndex: 'typeName' },
  { title: 'Khoa', dataIndex: 'departmentName', render: (name: string | null) => name ?? WAREHOUSE_LABEL },
  { title: 'Trạng thái', dataIndex: 'status', render: (status: AssetImportRow['status']) => ASSET_STATUS_LABELS[status] },
]

/**
 * Nhập danh sách tài sản từ Excel (quyết định 72, Phòng CNTT): tải file mẫu, chọn file, phần mềm kiểm tra cả file và liệt kê lỗi
 * theo dòng; file không lỗi thì xem trước các tài sản rồi bấm Nhập. Có lỗi thì không nhập dòng nào.
 */
export function AssetImportModal({ onClose }: { onClose: () => void }) {
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<SelectedFile | null>(null)
  const [result, setResult] = useState<AssetImportResult | null>(null)
  const [problem, setProblem] = useState<string | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()

  const template = useMutation({
    mutationFn: () => equipmentApi.importTemplate(),
    onSuccess: (downloaded) => saveBlob(downloaded.blob, downloaded.fileName),
    onError: (error) => void message.error(errorMessage(error)),
  })

  const send = useMutation({
    mutationFn: ({ selected, commit }: { selected: SelectedFile; commit: boolean }) =>
      equipmentApi.importAssets({ fileName: selected.name, contentBase64: selected.content, commit }),
    onMutate: () => setProblem(null),
    onSuccess: (checked) => {
      setResult(checked)
      if (checked.committed) {
        void queryClient.invalidateQueries({ queryKey: equipmentKeys.lists })
        void queryClient.invalidateQueries({ queryKey: equipmentKeys.types })
        void message.success(`Đã nhập ${checked.rows.length} thiết bị.`)
        onClose()
      }
    },
    onError: (error) => {
      setResult(null)
      setProblem(errorMessage(error))
    },
  })

  const onFile = async (chosen: File | undefined) => {
    if (input.current) input.current.value = ''
    if (!chosen) return
    setResult(null)
    setFile(null)
    if (!/\.xlsx$/i.test(chosen.name)) {
      setProblem('Chọn file Excel dạng .xlsx (Excel cũ .xls: mở bằng Excel rồi lưu lại dạng .xlsx).')
      return
    }
    if (chosen.size > MAX_BYTES) {
      setProblem('File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.')
      return
    }
    try {
      const selected = { name: chosen.name, content: await readAsDataUrl(chosen) }
      setFile(selected)
      send.mutate({ selected, commit: false })
    } catch (e) {
      setProblem(errorMessage(e))
    }
  }

  const valid = result !== null && !result.committed && result.errors.length === 0 && result.rows.length > 0
  const errorRows = result ? new Set(result.errors.map((e) => e.row)).size : 0

  return (
    <Modal
      open
      width={900}
      title="Nhập danh sách thiết bị từ Excel"
      okText={valid ? `Nhập ${result.rows.length} thiết bị` : 'Nhập'}
      okButtonProps={{ disabled: !valid }}
      confirmLoading={send.isPending && valid}
      onOk={() => file && send.mutate({ selected: file, commit: true })}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        Mỗi dòng ở trang <Typography.Text strong>Thiết bị</Typography.Text> là một tài sản mới; trang{' '}
        <Typography.Text strong>Hướng dẫn</Typography.Text> của file mẫu ghi cách ghi từng cột, mã các loại thiết bị và các khoa. Phần
        mềm kiểm tra cả file trước: có lỗi thì không nhập dòng nào. File xuất danh sách cũng dùng làm mẫu được.
      </Typography.Paragraph>
      <Flex gap={8} wrap style={{ marginBottom: 16 }}>
        <Button icon={<DownloadOutlined />} loading={template.isPending} onClick={() => template.mutate()}>
          Tải file mẫu
        </Button>
        <input
          ref={input}
          type="file"
          accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
          hidden
          aria-label="Chọn file Excel"
          onChange={(e) => void onFile(e.target.files?.[0])}
        />
        <Button type="primary" icon={<UploadOutlined />} loading={send.isPending && !valid} onClick={() => input.current?.click()}>
          {file ? 'Chọn file khác' : 'Chọn file Excel'}
        </Button>
        {file ? <Typography.Text style={{ alignSelf: 'center' }}>{file.name}</Typography.Text> : null}
      </Flex>
      {problem ? <Alert type="error" showIcon title={problem} style={{ marginBottom: 16 }} /> : null}
      {result && result.errors.length > 0 ? (
        <>
          <Alert
            type="error"
            showIcon
            style={{ marginBottom: 12 }}
            title={`File có lỗi ở ${errorRows} dòng (trên ${result.rowCount} dòng); chưa nhập dòng nào. Sửa file rồi chọn lại.`}
          />
          <Table
            size="small"
            columns={errorColumns}
            dataSource={result.errors.map((e, key) => ({ ...e, key }))}
            pagination={{ pageSize: 10, showSizeChanger: false, hideOnSinglePage: true }}
          />
        </>
      ) : null}
      {valid ? (
        <>
          <Alert
            type="success"
            showIcon
            style={{ marginBottom: 12 }}
            title={`File hợp lệ: ${result.rows.length} thiết bị. Xem lại rồi bấm Nhập ${result.rows.length} thiết bị.`}
          />
          <Table
            rowKey="row"
            size="small"
            columns={rowColumns}
            dataSource={result.rows}
            scroll={{ x: 'max-content' }}
            pagination={{ pageSize: 10, showSizeChanger: false, hideOnSinglePage: true }}
          />
        </>
      ) : null}
    </Modal>
  )
}
