import { DownloadOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, Button, Flex, Modal, Table, Typography, type TableColumnsType } from 'antd'
import { useRef, useState, type ReactNode } from 'react'
import type { AssetImportError } from '../../api/equipment'
import type { ImportFileRequest } from '../../api/equipmentDepreciation'
import type { DownloadedFile } from '../../api/http'
import { errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { DEPRECIATION_IMPORT_MAX_BYTES, readAsDataUrl, useFileDownload } from './depreciationHelpers'

interface SelectedFile {
  name: string
  content: string
}

interface ImportResult<TRow> {
  committed: boolean
  rowCount: number
  errors: AssetImportError[]
  rows: TRow[]
}

const errorColumns: TableColumnsType<AssetImportError & { key: number }> = [
  { title: 'Dòng', dataIndex: 'row', width: 70 },
  { title: 'Cột', dataIndex: 'column', width: 190, render: (column: string | null) => column ?? '—' },
  { title: 'Lỗi', dataIndex: 'message' },
]

interface Props<TRow, TResult extends ImportResult<TRow>> {
  title: string
  intro: ReactNode
  /** Tên các dòng trong câu báo, ví dụ "tài sản", "loại tài sản". */
  unit: string
  templateLabel: string
  template: () => Promise<DownloadedFile>
  send: (file: ImportFileRequest) => Promise<TResult>
  columns: TableColumnsType<TRow>
  rowKey: (row: TRow) => string | number
  /** Ô nhập thêm (ví dụ năm của số dư); đổi giá trị thì chọn lại file. */
  extra?: ReactNode
  /** Giá trị của ô nhập thêm: đổi thì bỏ kết quả kiểm tra cũ. */
  extraKey?: string | number
  onImported: (result: TResult) => void
  onClose: () => void
}

/**
 * Nhập từ Excel của phần hao mòn (quyết định 91: số dư đầu kỳ, danh mục loại tài sản): tải file hiện có làm mẫu, chọn file, phần mềm
 * kiểm tra cả file và liệt kê lỗi theo dòng; file không lỗi thì xem trước rồi bấm Nhập. Có lỗi thì không nhập dòng nào.
 */
export function DepreciationImportModal<TRow extends object, TResult extends ImportResult<TRow>>({
  title,
  intro,
  unit,
  templateLabel,
  template,
  send,
  columns,
  rowKey,
  extra,
  extraKey,
  onImported,
  onClose,
}: Props<TRow, TResult>) {
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<SelectedFile | null>(null)
  const [checked, setChecked] = useState<{ result: TResult; key: string | number | undefined } | null>(null)
  const [problem, setProblem] = useState<string | null>(null)
  const download = useFileDownload()

  const upload = useMutation({
    mutationFn: ({ selected, commit }: { selected: SelectedFile; commit: boolean; key: string | number | undefined }) =>
      send({ fileName: selected.name, contentBase64: selected.content, commit }),
    onMutate: () => setProblem(null),
    onSuccess: (result, variables) => {
      setChecked({ result, key: variables.key })
      if (result.committed) {
        onImported(result)
        onClose()
      }
    },
    onError: (error) => {
      setChecked(null)
      setProblem(errorMessageWithDetails(error))
    },
  })

  const onFile = async (chosen: File | undefined) => {
    if (input.current) input.current.value = ''
    if (!chosen) return
    setChecked(null)
    setFile(null)
    if (!/\.xlsx$/i.test(chosen.name)) {
      setProblem('Chọn file Excel dạng .xlsx (Excel cũ .xls: mở bằng Excel rồi lưu lại dạng .xlsx).')
      return
    }
    if (chosen.size > DEPRECIATION_IMPORT_MAX_BYTES) {
      setProblem('File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.')
      return
    }
    try {
      const selected = { name: chosen.name, content: await readAsDataUrl(chosen) }
      setFile(selected)
      upload.mutate({ selected, commit: false, key: extraKey })
    } catch (e) {
      setProblem(errorMessage(e))
    }
  }

  // Kết quả kiểm tra chỉ dùng khi ô nhập thêm (năm của số dư) chưa đổi từ lúc kiểm tra.
  const result = checked && checked.key === extraKey ? checked.result : null
  const stale = checked !== null && result === null
  const valid = result !== null && !result.committed && result.errors.length === 0 && result.rows.length > 0
  const errorRows = result ? new Set(result.errors.map((e) => e.row)).size : 0

  return (
    <Modal
      open
      width={920}
      title={title}
      okText={valid ? `Nhập ${result.rows.length} ${unit}` : 'Nhập'}
      cancelText="Đóng"
      okButtonProps={{ disabled: !valid }}
      confirmLoading={upload.isPending && valid}
      onOk={() => file && upload.mutate({ selected: file, commit: true, key: extraKey })}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>{intro}</Typography.Paragraph>
      {extra}
      <Flex gap={8} wrap style={{ marginBottom: 16 }}>
        <Button icon={<DownloadOutlined />} loading={download.isPending} onClick={() => download.mutate(template)}>
          {templateLabel}
        </Button>
        <input
          ref={input}
          type="file"
          accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
          hidden
          aria-label="Chọn file Excel"
          onChange={(e) => void onFile(e.target.files?.[0])}
        />
        <Button type="primary" icon={<UploadOutlined />} loading={upload.isPending && !valid} onClick={() => input.current?.click()}>
          {file ? 'Chọn file khác' : 'Chọn file Excel'}
        </Button>
        {file ? <Typography.Text style={{ alignSelf: 'center' }}>{file.name}</Typography.Text> : null}
      </Flex>
      {problem ? <Alert type="error" showIcon title={problem} style={{ marginBottom: 16 }} /> : null}
      {stale ? <Alert type="info" showIcon title="Đã đổi thông tin nhập: chọn lại file để kiểm tra lại." style={{ marginBottom: 16 }} /> : null}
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
            title={`File hợp lệ: ${result.rows.length} ${unit}. Xem lại rồi bấm Nhập ${result.rows.length} ${unit}.`}
          />
          <Table
            rowKey={rowKey}
            size="small"
            columns={columns}
            dataSource={result.rows}
            scroll={{ x: 'max-content' }}
            pagination={{ pageSize: 10, showSizeChanger: false, hideOnSinglePage: true }}
          />
        </>
      ) : null}
    </Modal>
  )
}
