import { DeleteOutlined, PaperClipOutlined, UploadOutlined } from '@ant-design/icons'
import { App, Button, Flex, Popconfirm, Progress, Space, Typography, Upload } from 'antd'
import { useRef, useState } from 'react'
import { DOC_LIMITS, documentsApi, type DocFile, type DocFileKind } from '../../api/documents'
import { MEETING_FILE_ACCEPTED_TEXT, MEETING_LIMITS } from '../../api/meetings'
import { saveBlob } from '../../utils/download'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { formatFileSize, MEETING_FILE_ACCEPT, meetingFileProblem } from '../meetings/meetingUpload'
import { uploadDocFile, useDocSaved } from './documentHelpers'

/** File của hồ sơ: bấm tên để tải về (máy chủ giải mã file đã lưu); người được bỏ file thấy nút bỏ. Mỗi file ghi người và giờ đính kèm. */
export function DocFileList({ files, empty }: { files: DocFile[]; empty?: string }) {
  const { message } = App.useApp()
  const saved = useDocSaved()
  const [downloading, setDownloading] = useState<string | null>(null)
  if (files.length === 0) {
    return empty ? <Typography.Text type="secondary">{empty}</Typography.Text> : null
  }
  const download = async (file: DocFile) => {
    setDownloading(file.id)
    try {
      const result = await documentsApi.downloadFile(file.id)
      saveBlob(result.blob, file.fileName)
    } catch (error) {
      void message.error(errorMessage(error))
    } finally {
      setDownloading(null)
    }
  }
  const remove = async (file: DocFile) => {
    try {
      saved(await documentsApi.deleteFile(file.id))
      void message.success(`Đã bỏ file ${file.fileName}.`)
    } catch (error) {
      void message.error(errorMessage(error))
    }
  }
  return (
    <Flex vertical gap={6} role="list" aria-label="File đính kèm">
      {files.map((file) => (
        <Flex key={file.id} align="center" gap={8} wrap role="listitem">
          <PaperClipOutlined />
          <Button
            type="link"
            size="small"
            loading={downloading === file.id}
            onClick={() => void download(file)}
            style={{ padding: 0, height: 'auto', whiteSpace: 'normal', textAlign: 'left' }}
          >
            {file.fileName}
          </Button>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {formatFileSize(file.sizeBytes)} · {file.uploadedByName}, {formatDateTime(file.uploadedAtUtc)}
          </Typography.Text>
          {file.canRemove ? (
            <Popconfirm title={`Bỏ file ${file.fileName}?`} okText="Bỏ file" cancelText="Không" onConfirm={() => remove(file)}>
              <Button size="small" type="text" danger icon={<DeleteOutlined />} aria-label={`Bỏ file ${file.fileName}`} />
            </Popconfirm>
          ) : null}
        </Flex>
      ))}
    </Flex>
  )
}

interface UploadProps {
  docId: string
  kind: DocFileKind
  /** Bước ký nhận bản đã ký (chỉ với `Signed`). */
  stepId?: string | null
  label: string
  /** Tổng số file hồ sơ đã có (tối đa 60). */
  count: number
  size?: 'small' | 'middle'
}

/**
 * Nút đính kèm file: chọn một hoặc nhiều file (PDF, Word, Excel, PowerPoint, ảnh; tối đa 10 MB mỗi file), kiểm tra trước khi tải, tải lần
 * lượt theo từng phần (thanh tiến độ); xong thì hồ sơ và nhật ký cập nhật.
 */
export function DocFileUpload({ docId, kind, stepId = null, label, count, size = 'middle' }: UploadProps) {
  const { message } = App.useApp()
  const saved = useDocSaved()
  const queue = useRef<Promise<void>>(Promise.resolve())
  const [current, setCurrent] = useState<{ name: string; percent: number } | null>(null)
  const full = count >= DOC_LIMITS.files

  const enqueue = (file: File) => {
    queue.current = queue.current.then(async () => {
      setCurrent({ name: file.name, percent: 0 })
      try {
        saved(await uploadDocFile(docId, file, kind, stepId, (percent) => setCurrent({ name: file.name, percent })))
        void message.success(`Đã đính kèm ${file.name}.`)
      } catch (error) {
        void message.error(`${file.name}: ${errorMessage(error)}`)
        saved()
      } finally {
        setCurrent(null)
      }
    })
  }

  return (
    <Space orientation="vertical" size={4}>
      <Upload
        accept={MEETING_FILE_ACCEPT}
        multiple
        showUploadList={false}
        disabled={full}
        beforeUpload={(file) => {
          const problem = meetingFileProblem(file)
          if (problem) {
            void message.error(`${file.name}: ${problem}`)
          } else {
            enqueue(file)
          }
          return Upload.LIST_IGNORE
        }}
      >
        <Button size={size} icon={<UploadOutlined />} disabled={full} loading={current !== null}>
          {label}
        </Button>
      </Upload>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
        {full
          ? `Hồ sơ đã đủ ${DOC_LIMITS.files} file: bỏ bớt file rồi đính kèm thêm.`
          : `${MEETING_FILE_ACCEPTED_TEXT}; tối đa ${MEETING_LIMITS.fileBytes / (1024 * 1024)} MB mỗi file.`}
      </Typography.Text>
      {current ? (
        <div aria-live="polite">
          <Typography.Text style={{ fontSize: 12 }}>Đang tải {current.name}</Typography.Text>
          <Progress percent={current.percent} size="small" />
        </div>
      ) : null}
    </Space>
  )
}
