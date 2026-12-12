import { FullscreenOutlined, LockOutlined } from '@ant-design/icons'
import { Alert, Button, Card, ConfigProvider, Flex, Form, Grid, Radio, Result, Typography } from 'antd'
import { useRef, useState } from 'react'
import { useNavigate } from 'react-router'
import { consentFormsApi, decisionLabels, type ConsentDecision, type FormData } from '../../api/consentForms'
import { ApiError } from '../../api/http'
import { LOGIN_PATH } from '../../auth/paths'
import { errorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { DynamicForm } from '../consents/DynamicForm'
import { relationshipLabels } from '../patients/labels'
import { SignaturePad, type SignaturePadHandle } from './SignaturePad'
import { signingSession, type SigningSession } from './signingSession'
import { Bilingual } from '../consents/Bilingual'
import { StatementBox } from './StatementBox'
import { SignerChoices } from './SignerChoices'
import { missingSignerChoices } from './signerChoiceBlocks'
import { languageFromAnswer, type FormLanguage } from '../../api/consentTemplates'
import { BundleKiosk } from './BundleKiosk'
import { endedHint, readyHint, signedHint } from './kioskText'
import { StaffUnlock } from './StaffUnlock'

type Stage = 'signing' | 'signed' | 'ended'

/**
 * Màn hình 6 – chế độ ký trên điện thoại (hoặc máy tính bảng). Phiên đăng nhập của nhân viên đã đóng; trang chỉ có token phiên ký để gửi
 * chữ ký cho đúng phiếu này. Muốn thoát phải đăng nhập lại bằng tài khoản nhân viên.
 */
export function SigningKioskPage({ session: provided }: { session?: SigningSession } = {}) {
  // Trang ký trên điện thoại riêng của người bệnh truyền phiên ký vào; chế độ ký trên máy bệnh viện lấy phiên đang mở.
  const [session] = useState(() => provided ?? signingSession.get())

  if (!session) {
    return <NoSession />
  }

  return (
    <ConfigProvider theme={{ token: { fontSize: 16 } }}>
      {session.bundle ? <BundleKiosk session={session} bundle={session.bundle} /> : <Kiosk session={session} />}
    </ConfigProvider>
  )
}

function NoSession() {
  const navigate = useNavigate()
  return (
    <Result
      status="info"
      title="Không có phiên ký đang mở"
      subTitle="Phiên ký kết thúc khi tải lại trang hoặc hết hạn. Nhân viên đăng nhập để mở lại phiếu."
      extra={
        <Button type="primary" onClick={() => navigate(LOGIN_PATH, { replace: true })}>
          Đăng nhập
        </Button>
      }
    />
  )
}

function Kiosk({ session }: { session: SigningSession }) {
  const { form } = session
  const [previewForm] = Form.useForm<FormData>()
  const pad = useRef<SignaturePadHandle>(null)
  const [decision, setDecision] = useState<ConsentDecision>()
  const [statement, setStatement] = useState('')
  const [choices, setChoices] = useState<Record<string, string>>({})
  // Quyết định 107: mẫu chọn ngôn ngữ theo câu trả lời (quốc tịch) thì mở theo câu trả lời đã có.
  const [language, setLanguage] = useState<FormLanguage>(() => languageFromAnswer(form.definition, form.data) ?? 'vi')
  const [hasInk, setHasInk] = useState(false)
  const [stage, setStage] = useState<Stage>(() => (Date.parse(session.expiresAtUtc) <= Date.now() ? 'ended' : 'signing'))
  const [error, setError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const [signedAt, setSignedAt] = useState<string | null>(null)
  const [unlockOpen, setUnlockOpen] = useState(false)
  // Điện thoại: giảm lề để phần nội dung và khung ký rộng hơn.
  const narrow = Grid.useBreakpoint().sm === false
  const cardSize = narrow ? 'small' : 'medium'
  const remote = !!session.remote

  const representative = form.representative
  const signerLabel = representative ? 'người đại diện' : 'người bệnh'
  const labels = form.definition.signatures
  const asksDecision = labels?.decision !== 'none'
  const agreeLabel = labels?.agreeLabel ?? decisionLabels.Agreed
  const refuseLabel = labels?.refuseLabel ?? decisionLabels.Refused
  const decisionQuestion = labels?.decisionLabel ?? `Ý kiến của ${signerLabel}`
  const statementConfig = labels?.statement
  const needsStatement = !!statementConfig?.required
  const missingChoices = missingSignerChoices(form.definition, choices)
  const ready =
    (!asksDecision || !!decision) && missingChoices === 0 && hasInk && (!needsStatement || statement.trim().length > 0)

  const submit = async () => {
    if (!ready || !pad.current) {
      return
    }
    setSubmitting(true)
    setError(null)
    try {
      const result = await consentFormsApi.signAsPatient(form.id, session.token, {
        decision: asksDecision ? decision : undefined,
        image: pad.current.toPngBase64(),
        statement: statementConfig && statement.trim() ? statement.trim() : undefined,
        choices: Object.keys(choices).length > 0 ? choices : undefined,
      })
      setSignedAt(result.signedAtUtc)
      setStage('signed')
      session.onSigned?.()
    } catch (e) {
      if (e instanceof ApiError && (e.status === 401 || e.status === 409)) {
        setStage('ended')
      }
      setError(errorMessage(e))
    } finally {
      setSubmitting(false)
    }
  }

  const canFullscreen = typeof document.documentElement.requestFullscreen === 'function' && !document.fullscreenElement

  return (
    <div style={{ minHeight: '100vh', background: '#f1f5f9', padding: narrow ? '12px 8px 40px' : '16px 16px 48px' }}>
      <Flex vertical gap={16} style={{ maxWidth: 960, margin: '0 auto' }}>
        <Flex justify="space-between" align="start" gap={12} wrap>
          <div>
            <Typography.Title level={3} style={{ margin: 0 }}>
              {form.templateName}
            </Typography.Title>
            <Typography.Text type="secondary">
              Số phiếu {form.formNo} · Người bệnh {form.patient.fullName} · Ngày sinh {formatDate(form.patient.dateOfBirth)}
            </Typography.Text>
          </div>
          {canFullscreen && (
            <Button icon={<FullscreenOutlined />} onClick={() => void document.documentElement.requestFullscreen().catch(() => {})}>
              Toàn màn hình
            </Button>
          )}
        </Flex>

        {stage === 'signed' ? (
          <Card>
            <Result
              status="success"
              title="Đã ghi nhận chữ ký"
              subTitle={`Ký lúc ${formatDateTime(signedAt)}${
                asksDecision && decision ? ` · ${decision === 'Agreed' ? agreeLabel : refuseLabel}` : ''
              }. ${signedHint(remote)}`}
            />
          </Card>
        ) : stage === 'ended' ? (
          <Alert
            type="warning"
            showIcon
            title="Phiên ký đã kết thúc"
            description={error ?? endedHint(remote)}
          />
        ) : (
          <>
            <Card title="Nội dung phiếu (chỉ đọc)" size={cardSize}>
              {/* Nội dung khóa nhưng phải dễ đọc: chữ của ô bị khóa đậm hơn mặc định. */}
              <ConfigProvider theme={{ token: { colorTextDisabled: 'rgba(0, 0, 0, 0.82)' } }}>
                <DynamicForm
                  definition={form.definition}
                  form={previewForm}
                  initialValues={form.data}
                  disabled
                  language={language}
                  onLanguageChange={setLanguage}
                />
              </ConfigProvider>
            </Card>

            <Card
              title={asksDecision ? `Ý kiến và chữ ký của ${signerLabel}` : `Chữ ký xác nhận của ${signerLabel}`}
              size={cardSize}
            >
              <Flex vertical gap={16}>
                <Typography.Text>
                  Người ký:{' '}
                  <Typography.Text strong>
                    {representative
                      ? `${representative.fullName} (${relationshipLabels[representative.relationship]}), ký thay cho người bệnh ${form.patient.fullName}`
                      : `${form.patient.fullName} (người bệnh)`}
                  </Typography.Text>
                </Typography.Text>
                {asksDecision && (
                  <div>
                    <Typography.Paragraph strong style={{ marginBottom: 8 }}>
                      <Bilingual text={decisionQuestion} />
                    </Typography.Paragraph>
                    <Radio.Group
                      aria-label={decisionQuestion}
                      optionType="button"
                      buttonStyle="solid"
                      size="large"
                      value={decision}
                      onChange={(e) => setDecision(e.target.value as ConsentDecision)}
                      options={[
                        { value: 'Agreed', label: <Bilingual text={agreeLabel} /> },
                        { value: 'Refused', label: <Bilingual text={refuseLabel} /> },
                      ]}
                    />
                  </div>
                )}
                <SignerChoices
                  definition={form.definition}
                  language={language}
                  values={choices}
                  onChange={(key, value) => setChoices((current) => ({ ...current, [key]: value }))}
                  disabled={submitting}
                />
                {statementConfig && (
                  <StatementBox config={statementConfig} value={statement} onChange={setStatement} disabled={submitting} />
                )}
                <SignaturePad ref={pad} onInkChange={setHasInk} disabled={submitting} />
                {error && <Alert type="error" showIcon title={error} />}
                <Button
                  type="primary"
                  size="large"
                  block
                  loading={submitting}
                  disabled={!ready}
                  onClick={() => void submit()}
                >
                  Xác nhận chữ ký
                </Button>
                {!ready && (
                  <Typography.Text type="secondary" style={{ textAlign: 'center' }}>
                    {readyHint(
                      [asksDecision && !decision ? `chọn ${agreeLabel} hoặc ${refuseLabel}` : null, missingChoices > 0 ? 'chọn câu trả lời ở trên' : null]
                        .filter(Boolean)
                        .join(', ') || null,
                      needsStatement,
                    )}
                  </Typography.Text>
                )}
              </Flex>
            </Card>
          </>
        )}

        {/* Điện thoại riêng của người bệnh: không có lối thoát cho nhân viên (máy không phải của bệnh viện). */}
        {remote ? null : stage === 'signing' && !unlockOpen ? (
          <Button type="link" icon={<LockOutlined />} onClick={() => setUnlockOpen(true)} style={{ alignSelf: 'center' }}>
            Nhân viên: thoát chế độ ký
          </Button>
        ) : (
          <StaffUnlock session={session} />
        )}
      </Flex>
    </div>
  )
}
