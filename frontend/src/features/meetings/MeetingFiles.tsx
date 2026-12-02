import {
  DeleteOutlined,
  FileExcelOutlined,
  FileImageOutlined,
  FileOutlined,
  FilePdfOutlined,
  FilePptOutlined,
  FileWordOutlined,
  UploadOutlined,
} from '@ant-design/icons'
import { App, Button, Flex, Popconfirm, Progress, Space, Typography, Upload } from 'antd'
import { useRef, useState } from 'react'
import { MEETING_FILE_ACCEPTED_TEXT, MEETING_LIMITS, meetingsApi, type MeetingFile } from '../../api/meetings'
import { saveBlob } from '../../utils/download'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useMeetingSaved } from './meetingMutations'
import { formatFileSize, MEETING_FILE_ACCEPT, meetingFileProblem, uploadMeetingFile } from './meetingUpload'

function FileIcon({ name }: { name: string }) {
  const extension = name.slice(name.lastIndexOf('.')).toLowerCase()
  if (extension === '.pdf') return <FilePdfOutlined style={{ color: '#cf1322' }} />
  if (extension === '.doc' || extension === '.docx') return <FileWordOutlined style={{ color: '#1d39c4' }} />
  if (extension === '.xls' || extension === '.xlsx') return <FileExcelOutlined style={{ color: '#237804' }} />
  if (extension === '.ppt' || extension === '.pptx') return <FilePptOutlined style={{ color: '#d4380d' }} />
  if (extension === '.jpg' || extension === '.jpeg' || extension === '.png') return <FileImageOutlined style={{ color: '#08979c' }} />
  return <FileOutlined />
}

/**
 * File đính kèm (biên bản hoặc một việc): bấm tên file để tải về (máy chủ giải mã file đã lưu); người được bỏ file (`canDelete`) thấy nút
 * bỏ khi biên bản còn là bản nháp, việc còn chưa xong.
 */
export function MeetingFileList({ files, empty }: { files: MeetingFile[]; empty?: string }) {
  const { message } = App.useApp()
  const saved = useMeetingSaved()
  const [downloading, setDownloading] = useState<string | null>(null)
  if (files.length === 0) {
    return empty ? <Typography.Text type="secondary">{empty}</Typography.Text> : null
  }
  const download = async (file: MeetingFile) => {
    setDownloading(file.id)
    try {
      const result = await meetingsApi.downloadFile(file.id)
      saveBlob(result.blob, file.fileName)
    } catch (error) {
      void message.error(errorMessage(error))
    } finally {
      setDownloading(null)
    }
  }
  const remove = async (file: MeetingFile) => {
    try {
      await meetingsApi.deleteFile(file.id)
      saved()
      void message.success(`Đã bỏ file ${file.fileName}.`)
    } catch (error) {
      void message.error(errorMessage(error))
    }
  }
  return (
    <Flex vertical gap={6} role="list" aria-label="File đính kèm">
      {files.map((file) => (
        <Flex key={file.id} align="center" gap={8} wrap role="listitem">
          <FileIcon name={file.fileName} />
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
          {file.canDelete ? (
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
  meetingId: string
  /** Trống: file kèm biên bản; có: file của một việc. */
  taskId: string | null
  /** Số file đã có (biên bản tối đa 20 file, mỗi việc tối đa 10 file). */
  count: number
}

/**
 * Nút đính kèm file: chọn một hoặc nhiều file (PDF, Word, Excel, PowerPoint, ảnh; tối đa 10 MB mỗi file), kiểm tra trước khi tải, tải lần
 * lượt từng file theo từng phần (thanh tiến độ), xong thì danh sách file cập nhật.
 */
export function MeetingFileUpload({ meetingId, taskId, count }: UploadProps) {
  const { message } = App.useApp()
  const saved = useMeetingSaved()
  const queue = useRef<Promise<void>>(Promise.resolve())
  const [current, setCurrent] = useState<{ name: string; percent: number } | null>(null)
  const limit = taskId ? MEETING_LIMITS.taskFiles : MEETING_LIMITS.minutesFiles
  const full = count >= limit

  const enqueue = (file: File) => {
    queue.current = queue.current.then(async () => {
      setCurrent({ name: file.name, percent: 0 })
      try {
        await uploadMeetingFile(meetingId, file, taskId, (percent) => setCurrent({ name: file.name, percent }))
        void message.success(`Đã đính kèm ${file.name}.`)
      } catch (error) {
        void message.error(`${file.name}: ${errorMessage(error)}`)
      } finally {
        setCurrent(null)
        saved()
      }
    })
  }

  return (
    <Space orientation="vertical" size={4} style={{ width: '100%' }}>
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
        <Button icon={<UploadOutlined />} disabled={full} loading={current !== null}>
          Đính kèm file
        </Button>
      </Upload>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
        {full
          ? `Đã đủ ${limit} file: bỏ bớt file rồi đính kèm thêm.`
          : `${MEETING_FILE_ACCEPTED_TEXT}; tối đa ${MEETING_LIMITS.fileBytes / (1024 * 1024)} MB mỗi file, ${limit} file.`}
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
