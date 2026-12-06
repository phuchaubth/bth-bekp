import { UploadOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Modal, Table, Typography, type TableColumnsType } from 'antd'
import { useRef, useState } from 'react'
import { bonusApi, type BonusFinanceImportError, type BonusFinanceImportResult, type BonusFinanceImportRow } from '../../api/bonus'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { BONUS_IMPORT_MAX_BYTES, useBonusSaved } from './bonusHelpers'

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

const errorColumns: TableColumnsType<BonusFinanceImportError & { key: number }> = [
  { title: 'Dòng', dataIndex: 'row', width: 70 },
  { title: 'Lỗi', dataIndex: 'message' },
]

const rowColumns: TableColumnsType<BonusFinanceImportRow> = [
  { title: 'Dòng', dataIndex: 'row', width: 70 },
  { title: 'Mã nhân viên', dataIndex: 'employeeCode', width: 130 },
  { title: 'Họ và tên', dataIndex: 'fullName' },
  { title: 'Mã TCKT đang có', dataIndex: 'oldFinanceCode', width: 150, render: (code: string | null) => code ?? '—' },
  { title: 'Mã TCKT mới', dataIndex: 'financeCode', width: 130, render: (code: string) => <strong>{code}</strong> },
]

/**
 * Nhập Mã TCKT từ Excel (Phòng TCCB): file .xlsx có dòng tiêu đề với cột "Mã nhân viên" và "Mã TCKT". Phần mềm kiểm tra cả file và
 * liệt kê lỗi theo dòng; file không lỗi thì xem trước rồi bấm Nhập. Có lỗi thì không nhập dòng nào.
 */
export function BonusFinanceImportModal({ onClose }: { onClose: () => void }) {
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<SelectedFile | null>(null)
  const [result, setResult] = useState<BonusFinanceImportResult | null>(null)
  const [problem, setProblem] = useState<string | null>(null)
  const saved = useBonusSaved()
  const { message } = App.useApp()

  const send = useMutation({
    mutationFn: ({ selected, commit }: { selected: SelectedFile; commit: boolean }) =>
      bonusApi.importFinanceCodes({ fileName: selected.name, contentBase64: selected.content, commit }),
    onMutate: () => setProblem(null),
    onSuccess: (checked) => {
      setResult(checked)
      if (checked.imported) {
        saved()
        void message.success(`Đã nhập Mã TCKT cho ${checked.rows.length} người.`)
        onClose()
      }
    },
    onError: (error) => {
      setResult(null)
      setProblem(errorMessageWithDetails(error))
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
    if (chosen.size > BONUS_IMPORT_MAX_BYTES) {
      setProblem('File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.')
      return
    }
    try {
      const selected = { name: chosen.name, content: await readAsDataUrl(chosen) }
      setFile(selected)
      send.mutate({ selected, commit: false })
    } catch (e) {
      setProblem(errorMessageWithDetails(e))
    }
  }

  const valid = result !== null && !result.imported && result.errors.length === 0 && result.rows.length > 0
  const errorRows = result ? new Set(result.errors.map((e) => e.row)).size : 0

  return (
    <Modal
      open
      width={820}
      title="Nhập Mã TCKT từ Excel"
      okText={valid ? `Nhập ${result.rows.length} mã` : 'Nhập'}
      cancelText="Đóng"
      okButtonProps={{ disabled: !valid }}
      confirmLoading={send.isPending && valid}
      onOk={() => file && send.mutate({ selected: file, commit: true })}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        File Excel (.xlsx, tối đa 1 MB), trang đầu tiên có dòng tiêu đề với hai cột <Typography.Text strong>Mã nhân viên</Typography.Text> và{' '}
        <Typography.Text strong>Mã TCKT</Typography.Text> (trong 10 dòng đầu; các cột khác được bỏ qua). Mỗi dòng dưới tiêu đề là một
        người. Phần mềm kiểm tra cả file trước: có lỗi thì không nhập dòng nào.
      </Typography.Paragraph>
      <Flex gap={8} wrap style={{ marginBottom: 16 }}>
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
            title={`File hợp lệ: ${result.rows.length} người. Xem lại rồi bấm Nhập ${result.rows.length} mã.`}
          />
          <Table
            rowKey="row"
            size="small"
            columns={rowColumns}
            dataSource={result.rows}
            pagination={{ pageSize: 10, showSizeChanger: false, hideOnSinglePage: true }}
          />
        </>
      ) : null}
    </Modal>
  )
}
