import { CheckOutlined, CloseOutlined, FilePdfOutlined, RollbackOutlined, SafetyCertificateOutlined, SaveOutlined, SendOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Form, Input, Popconfirm, Space, Tag, Typography } from 'antd'
import { useRef, useState } from 'react'
import {
  MEETING_LIMITS,
  MEETING_MINUTES_STATUS_COLORS,
  MEETING_MINUTES_STATUS_LABELS,
  meetingKeys,
  meetingsApi,
  type Meeting,
  type MeetingMinutes,
} from '../../api/meetings'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { PdfModal } from '../nursing/NursingReportFields'
import { meetingDocumentName } from './meetingAfter'
import { MeetingFileList, MeetingFileUpload } from './MeetingFiles'
import { meetingFormErrors, useMeetingSaved } from './meetingMutations'
import { ReasonModal } from './MeetingModals'
import { MeetingSignModal } from './MeetingSignModal'

type MinutesDialog = 'return' | 'reopen' | 'pdf' | 'approve'

/**
 * Biên bản cuộc họp (quyết định 85c): thư ký (người tổ chức) ghi nội dung, kết luận, đính kèm file từ giờ họp, lưu nháp rồi gửi chủ trì
 * duyệt; chủ trì duyệt hoặc trả lại (ghi lý do), mở lại biên bản đã duyệt (ghi lý do). Người có tên khác chỉ thấy biên bản đã duyệt
 * (máy chủ không gửi bản nháp, bản chờ duyệt); in biên bản PDF có chỗ ký của thư ký và chủ trì. Quyết định 96: khi bật ký số, thư ký
 * ký bằng chứng thư số khi gửi duyệt, chủ trì ký khi duyệt (nhập serial và mã PIN); bản in là file PDF đã ký số.
 */
export function MinutesCard({ meeting }: { meeting: Meeting }) {
  const { summary: s, actions, minutes } = meeting
  const files = meeting.files ?? []
  const [dialog, setDialog] = useState<MinutesDialog | null>(null)
  const { message } = App.useApp()
  const saved = useMeetingSaved()
  const signing = actions.minutesSigning
  const approved = (result: Meeting) => {
    saved(result)
    void message.success(
      signing ? 'Đã ký số và duyệt biên bản: người có tên trong cuộc họp xem được biên bản.' : 'Đã duyệt biên bản: người có tên trong cuộc họp xem được biên bản.',
    )
  }
  const approve = useMutation({
    mutationFn: () => meetingsApi.approveMinutes(s.id),
    onSuccess: approved,
    onError: (error) => void message.error(errorMessage(error)),
  })
  if (!actions.writeMinutes && !minutes) {
    return null
  }
  const close = () => setDialog(null)
  return (
    <Card
      size="small"
      title={
        <Space size={8} wrap>
          <span>Biên bản cuộc họp</span>
          {minutes ? <Tag color={MEETING_MINUTES_STATUS_COLORS[minutes.status]}>{MEETING_MINUTES_STATUS_LABELS[minutes.status]}</Tag> : null}
          {minutes?.status === 'Approved' && minutes.chairSignedAtUtc ? (
            <Tag color="green" icon={<SafetyCertificateOutlined />}>
              Đã ký số
            </Tag>
          ) : null}
        </Space>
      }
      extra={
        <Space wrap>
          {actions.printMinutes ? (
            <Button icon={<FilePdfOutlined />} onClick={() => setDialog('pdf')}>
              In biên bản
            </Button>
          ) : null}
          {actions.reopenMinutes ? (
            <Button icon={<RollbackOutlined />} onClick={() => setDialog('reopen')}>
              Mở lại biên bản
            </Button>
          ) : null}
        </Space>
      }
    >
      <Flex vertical gap={12}>
        {minutes?.status === 'Draft' && minutes.returnNote ? (
          <Alert
            type="warning"
            showIcon
            title={`Chủ trì yêu cầu sửa biên bản: ${minutes.returnNote}`}
            description={minutes.returnedByName ? `${minutes.returnedByName}, ${formatDateTime(minutes.returnedAtUtc)}` : undefined}
          />
        ) : null}
        {actions.decideMinutes ? (
          <Alert
            type="info"
            showIcon
            title="Biên bản chờ bạn duyệt."
            description={
              signing
                ? 'Duyệt thì bạn ký số biên bản (nhập serial và mã PIN chứng thư số); người có tên trong cuộc họp xem được biên bản và file đính kèm. Trả lại thì thư ký sửa rồi gửi lại.'
                : 'Duyệt thì người có tên trong cuộc họp xem được biên bản và file đính kèm; trả lại thì thư ký sửa rồi gửi lại.'
            }
            action={
              <Space orientation="vertical" size={4}>
                {signing ? (
                  <Button size="small" type="primary" icon={<SafetyCertificateOutlined />} onClick={() => setDialog('approve')}>
                    Ký số và duyệt
                  </Button>
                ) : (
                <Popconfirm
                  title="Duyệt biên bản?"
                  description="Sau khi duyệt, thư ký không sửa được nữa (bạn mở lại được, phải ghi lý do)."
                  okText="Duyệt"
                  cancelText="Không"
                  onConfirm={() => approve.mutate()}
                >
                  <Button size="small" type="primary" icon={<CheckOutlined />} loading={approve.isPending}>
                    Duyệt biên bản
                  </Button>
                </Popconfirm>
                )}
                <Button size="small" danger icon={<CloseOutlined />} onClick={() => setDialog('return')}>
                  Trả lại
                </Button>
              </Space>
            }
          />
        ) : null}
        {actions.writeMinutes ? <MinutesForm meeting={meeting} /> : minutes ? <MinutesView minutes={minutes} /> : null}
        {actions.writeMinutes || files.length > 0 ? (
          <Flex vertical gap={8}>
            <Typography.Text strong>File đính kèm ({files.length})</Typography.Text>
            <MeetingFileList files={files} empty={actions.writeMinutes ? 'Chưa có file đính kèm.' : undefined} />
            {actions.writeMinutes ? <MeetingFileUpload meetingId={s.id} taskId={null} count={files.length} /> : null}
          </Flex>
        ) : null}
      </Flex>
      {dialog === 'approve' ? (
        <MeetingSignModal
          title="Ký số và duyệt biên bản"
          description="Chủ trì ký số biên bản bằng chứng thư số của mình. Sau khi duyệt, thư ký không sửa được nữa (bạn mở lại được, phải ghi lý do; mở lại thì phải ký lại)."
          okText="Ký số và duyệt"
          submit={(sign) => meetingsApi.approveMinutes(s.id, sign)}
          onSigned={approved}
          onClose={close}
        />
      ) : null}
      {dialog === 'return' ? (
        <ReasonModal
          title="Trả lại biên bản"
          label="Lý do trả lại"
          okText="Trả lại"
          danger
          maxLength={MEETING_LIMITS.minutesNote}
          description="Biên bản về bản nháp; thư ký thấy lý do, sửa rồi gửi lại."
          success="Đã trả lại biên bản cho thư ký."
          submit={(text) => meetingsApi.returnMinutes(s.id, text)}
          onClose={close}
        />
      ) : null}
      {dialog === 'reopen' ? (
        <ReasonModal
          title="Mở lại biên bản"
          label="Lý do mở lại"
          okText="Mở lại"
          maxLength={MEETING_LIMITS.minutesNote}
          description="Biên bản về bản nháp để thư ký sửa; người có tên trong cuộc họp không xem được cho tới khi bạn duyệt lại."
          success="Đã mở lại biên bản."
          submit={(text) => meetingsApi.reopenMinutes(s.id, text)}
          onClose={close}
        />
      ) : null}
      <PdfModal
        open={dialog === 'pdf'}
        title={`Biên bản: ${s.title}`}
        fileName={meetingDocumentName('bien-ban-hop', s.startsAtUtc, 'pdf')}
        queryKey={[...meetingKeys.detail(s.id), 'minutes', minutes?.status ?? '', minutes?.updatedAtUtc ?? '']}
        load={() => meetingsApi.minutesPdf(s.id).then((file) => file.blob)}
        onClose={close}
      />
    </Card>
  )
}

/** Người ghi, gửi duyệt, duyệt biên bản (một dòng nhỏ dưới biên bản). */
function minutesTrail(minutes: MeetingMinutes): string {
  return [
    `Thư ký ghi: ${minutes.writtenByName}, cập nhật ${formatDateTime(minutes.updatedAtUtc)}`,
    minutes.submittedByName && minutes.status !== 'Draft' ? `Gửi duyệt: ${minutes.submittedByName}, ${formatDateTime(minutes.submittedAtUtc)}` : null,
    minutes.approvedByName ? `Duyệt: ${minutes.approvedByName}, ${formatDateTime(minutes.approvedAtUtc)}` : null,
    minutes.secretarySignedByName ? `Thư ký ký số: ${minutes.secretarySignedByName}, ${formatDateTime(minutes.secretarySignedAtUtc)}` : null,
    minutes.chairSignedByName ? `Chủ trì ký số: ${minutes.chairSignedByName}, ${formatDateTime(minutes.chairSignedAtUtc)}` : null,
  ]
    .filter(Boolean)
    .join(' · ')
}

function MinutesText({ title, text, empty }: { title: string; text: string | null; empty: string }) {
  return (
    <div>
      <Typography.Text strong>{title}</Typography.Text>
      {text ? (
        <Typography.Paragraph style={{ whiteSpace: 'pre-line', margin: '4px 0 0' }}>{text}</Typography.Paragraph>
      ) : (
        <Typography.Paragraph type="secondary" style={{ margin: '4px 0 0' }}>
          {empty}
        </Typography.Paragraph>
      )}
    </div>
  )
}

/** Xem biên bản (người không sửa được: chủ trì, người có tên khi đã duyệt, thư ký khi đang chờ duyệt hoặc đã duyệt). */
function MinutesView({ minutes }: { minutes: MeetingMinutes }) {
  return (
    <Flex vertical gap={8}>
      {minutes.status === 'Draft' ? (
        <Typography.Text type="secondary">Bản nháp: thư ký đang ghi, chưa gửi chủ trì duyệt.</Typography.Text>
      ) : null}
      <MinutesText title="Nội dung cuộc họp" text={minutes.body} empty="Thư ký chưa ghi nội dung." />
      <MinutesText title="Kết luận" text={minutes.conclusion} empty="Chưa có kết luận." />
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
        {minutesTrail(minutes)}
      </Typography.Text>
    </Flex>
  )
}

interface MinutesValues {
  body?: string
  conclusion?: string
}

const clean = (text: string | undefined) => (text?.trim() ? text.trim() : null)

/**
 * Thư ký ghi biên bản: lưu nháp bất cứ lúc nào; gửi chủ trì duyệt thì phải có nội dung và kết luận (lưu rồi gửi). Đang chờ duyệt thì không
 * sửa được (máy chủ cũng chặn). Quyết định 96: khi bật ký số, chỉ thư ký cuộc họp gửi duyệt được; bấm gửi thì kiểm tra biểu mẫu rồi mở
 * hộp ký số, lưu nháp và ký, gửi trong cùng một lần bấm Ký số và gửi duyệt.
 */
function MinutesForm({ meeting }: { meeting: Meeting }) {
  const id = meeting.summary.id
  const signing = meeting.actions.minutesSigning
  const canSubmit = !signing || meeting.summary.me.secretary
  const [form] = Form.useForm<MinutesValues>()
  const [errors, setErrors] = useState<string[]>([])
  // Biểu mẫu đã kiểm tra, chờ thư ký nhập serial và mã PIN để ký rồi gửi duyệt.
  const [toSign, setToSign] = useState<MinutesValues | null>(null)
  // Gửi duyệt hay chỉ lưu nháp: ô nội dung, kết luận chỉ bắt buộc khi gửi duyệt.
  const submitting = useRef(false)
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: async ({ values, submit }: { values: MinutesValues; submit: boolean }) => {
      const draft = await meetingsApi.saveMinutes(id, clean(values.body), clean(values.conclusion))
      return submit ? meetingsApi.submitMinutes(id) : draft
    },
    onMutate: () => setErrors([]),
    onSuccess: (result, { submit }) => {
      saved(result)
      void message.success(submit ? 'Đã gửi biên bản cho chủ trì duyệt.' : 'Đã lưu bản nháp biên bản.')
    },
    onError: (error) => {
      // Bản nháp có thể đã lưu trước khi gửi duyệt lỗi: tải lại biên bản, giữ chữ đang gõ trên biểu mẫu.
      saved()
      setErrors(meetingFormErrors(form, error))
    },
  })
  const requiredToSubmit = (text: string) => ({
    validator: (_: unknown, value: string | undefined) => (submitting.current && !value?.trim() ? Promise.reject(new Error(text)) : Promise.resolve()),
  })
  const send = (submit: boolean) => {
    submitting.current = submit
    form.submit()
  }
  const pendingSubmit = mutation.isPending && mutation.variables?.submit === true
  const pendingSave = mutation.isPending && mutation.variables?.submit === false
  return (
    <Form<MinutesValues>
      form={form}
      layout="vertical"
      requiredMark={false}
      initialValues={{ body: meeting.minutes?.body ?? '', conclusion: meeting.minutes?.conclusion ?? '' }}
      onFinish={(values) => (submitting.current && signing ? setToSign(values) : mutation.mutate({ values, submit: submitting.current }))}
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      {signing ? (
        <Alert
          type="info"
          showIcon
          icon={<SafetyCertificateOutlined />}
          style={{ marginBottom: 16 }}
          title={
            canSubmit
              ? 'Biên bản được ký số: khi gửi chủ trì duyệt, bạn ký bằng chứng thư số của mình (nhập serial và mã PIN).'
              : `Biên bản được ký số: chỉ thư ký cuộc họp (${meeting.summary.secretaryName}) gửi chủ trì duyệt được, vì phải ký bằng chứng thư số của thư ký. Bạn vẫn lưu nháp được.`
          }
        />
      ) : null}
      <Form.Item name="body" label="Nội dung cuộc họp" rules={[requiredToSubmit('Nhập nội dung cuộc họp trước khi gửi chủ trì duyệt.')]}>
        <Input.TextArea
          autoSize={{ minRows: 6, maxRows: 24 }}
          maxLength={MEETING_LIMITS.minutesBody}
          showCount
          placeholder="Diễn biến cuộc họp, ý kiến phát biểu, các nội dung đã thống nhất"
        />
      </Form.Item>
      <Form.Item name="conclusion" label="Kết luận" rules={[requiredToSubmit('Nhập kết luận trước khi gửi chủ trì duyệt.')]}>
        <Input.TextArea autoSize={{ minRows: 3, maxRows: 12 }} maxLength={MEETING_LIMITS.minutesConclusion} showCount placeholder="Kết luận của chủ trì" />
      </Form.Item>
      <Space wrap>
        <Button icon={<SaveOutlined />} loading={pendingSave} disabled={pendingSubmit} onClick={() => send(false)}>
          Lưu nháp
        </Button>
        <Popconfirm
          title="Gửi biên bản cho chủ trì duyệt?"
          description="Trong lúc chờ duyệt, thư ký không sửa biên bản, không thêm hay bỏ file được."
          okText="Gửi duyệt"
          cancelText="Không"
          // Ký số: hộp ký số đã hỏi lại, không cần hỏi "Gửi biên bản cho chủ trì duyệt?" nữa.
          disabled={!canSubmit || signing}
          onConfirm={() => send(true)}
        >
          <Button
            type="primary"
            icon={signing ? <SafetyCertificateOutlined /> : <SendOutlined />}
            loading={pendingSubmit}
            disabled={pendingSave || !canSubmit}
            onClick={signing ? () => send(true) : undefined}
          >
            Gửi chủ trì duyệt
          </Button>
        </Popconfirm>
      </Space>
      {toSign ? (
        <MeetingSignModal
          title="Ký số và gửi chủ trì duyệt"
          description="Thư ký ký số biên bản bằng chứng thư số của mình rồi gửi chủ trì duyệt. Trong lúc chờ duyệt, thư ký không sửa biên bản, không thêm hay bỏ file được."
          okText="Ký số và gửi duyệt"
          submit={async (sign) => {
            await meetingsApi.saveMinutes(id, clean(toSign.body), clean(toSign.conclusion))
            return meetingsApi.submitMinutes(id, sign)
          }}
          onSigned={(result) => {
            saved(result)
            void message.success('Đã ký số và gửi biên bản cho chủ trì duyệt.')
          }}
          // Bản nháp có thể đã lưu trước khi ký lỗi: tải lại biên bản, giữ chữ đang gõ trên biểu mẫu.
          onFailed={() => saved()}
          onClose={() => setToSign(null)}
        />
      ) : null}
    </Form>
  )
}
