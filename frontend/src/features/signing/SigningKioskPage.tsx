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
import { FingerprintCaptureStep, FingerprintConsentStep } from '../fingerprint/FingerprintSteps'
import { relationshipLabels } from '../patients/labels'
import { SignaturePad, type SignaturePadHandle } from './SignaturePad'
import { signingSession, type SigningSession } from './signingSession'
import { Bilingual } from '../consents/Bilingual'
import { StatementBox } from './StatementBox'
import { SignerChoices } from './SignerChoices'
import { missingSignerChoices } from './signerChoiceBlocks'
import { languageFromAnswer, type FormLanguage } from '../../api/consentTemplates'
import { BundleKiosk } from './BundleKiosk'
import { FingerprintOffer } from './FingerprintOffer'
import { endedHint, readyHint, signedHint } from './kioskText'
import { StaffUnlock } from './StaffUnlock'
import { useSigningFingerprint } from './useSigningFingerprint'

type Stage = 'signing' | 'signed' | 'ended'

/**
 * Màn hình 6 – chế độ ký trên điện thoại (hoặc máy tính bảng). Phiên đăng nhập của nhân viên đã đóng; trang chỉ có token phiên ký để gửi
 * chữ ký cho đúng phiếu này. Muốn thoát phải đăng nhập lại bằng tài khoản nhân viên. Trên máy tính Windows của bệnh viện có máy đọc
 * vân tay, người bệnh tự ký có thêm nút "Điểm chỉ thay chữ ký" (quyết định 132).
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
  const [signedByFingerprint, setSignedByFingerprint] = useState(false)
  const [unlockOpen, setUnlockOpen] = useState(false)
  // Điểm chỉ thay chữ ký (quyết định 132): chỉ mời trên máy tính Windows của bệnh viện có máy đọc sẵn sàng, khi chính người bệnh ký.
  // Các ref (tiêu đề của bước, thông báo lỗi) tách riêng khỏi phần trạng thái đọc lúc dựng màn hình.
  const { headingRef, errorRef, errorAlertRef, ...fingerprint } = useSigningFingerprint({
    session,
    forms: [form],
    active: stage === 'signing',
    busy: submitting,
    error,
    setError,
    onPadReset: () => setHasInk(false),
  })
  const byFingerprint = fingerprint.step === 'capture'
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
  // Ở bước lấy dấu, dấu vân tay vừa lấy thay cho nét ký; ý kiến, câu người ký chọn và lời xác nhận vẫn như khi ký tay.
  const marked = byFingerprint ? fingerprint.image !== null : hasInk
  const ready =
    (!asksDecision || !!decision) && missingChoices === 0 && marked && (!needsStatement || statement.trim().length > 0)
  const signatureTitle = asksDecision ? `Ý kiến và chữ ký của ${signerLabel}` : `Chữ ký xác nhận của ${signerLabel}`

  const submit = async () => {
    // Gửi đúng một trong hai: dấu điểm chỉ (đang ở bước lấy dấu), hoặc ảnh chữ ký tay.
    const mark = fingerprint.payload()
    if (!ready || (!mark && !pad.current)) {
      return
    }
    setSubmitting(true)
    setError(null)
    try {
      const result = await consentFormsApi.signAsPatient(form.id, session.token, {
        decision: asksDecision ? decision : undefined,
        ...(mark ? { fingerprint: mark } : { image: pad.current?.toPngBase64() ?? '' }),
        statement: statementConfig && statement.trim() ? statement.trim() : undefined,
        choices: Object.keys(choices).length > 0 ? choices : undefined,
      })
      setSignedAt(result.signedAtUtc)
      setSignedByFingerprint(mark !== null)
      setStage('signed')
      fingerprint.clear()
      session.onSigned?.()
    } catch (e) {
      const ended = e instanceof ApiError && (e.status === 401 || e.status === 409)
      if (ended) {
        setStage('ended')
        fingerprint.clear()
      }
      if (mark && !ended) {
        // Máy chủ không nhận dấu điểm chỉ: lấy dấu lại, hoặc thôi điểm chỉ và về ký tay.
        fingerprint.submitFailed(e)
      } else {
        setError(errorMessage(e))
      }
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
              title={signedByFingerprint ? 'Đã ghi nhận điểm chỉ' : 'Đã ghi nhận chữ ký'}
              subTitle={`${signedByFingerprint ? 'Điểm chỉ' : 'Ký'} lúc ${formatDateTime(signedAt)}${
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
        ) : fingerprint.step === 'consent' && fingerprint.consent ? (
          // Đồng ý lấy dấu vân tay trên một màn hình riêng, như kiosk: tạm đóng nội dung phiếu và khối ký.
          <Card size={cardSize}>
            <FingerprintConsentStep
              look="signing"
              consent={fingerprint.consent}
              headingRef={headingRef}
              error={error}
              errorRef={errorRef}
              onAgree={fingerprint.agree}
              onHandwrite={() => fingerprint.handwrite()}
            />
          </Card>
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
              title={
                // Quay về khung ký tay sau một bước điểm chỉ: con trỏ (trình đọc màn hình) về tiêu đề của khối ký.
                fingerprint.stepped && !byFingerprint ? (
                  <span ref={headingRef} tabIndex={-1}>
                    {signatureTitle}
                  </span>
                ) : (
                  signatureTitle
                )
              }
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
                {byFingerprint ? (
                  <FingerprintCaptureStep
                    look="signing"
                    count={1}
                    finger={fingerprint.finger}
                    image={fingerprint.image}
                    capturing={fingerprint.capturing}
                    saving={submitting}
                    ready={ready}
                    picking={fingerprint.picking}
                    error={error}
                    headingRef={headingRef}
                    errorRef={errorRef}
                    onCapture={() => void fingerprint.take()}
                    onTogglePicker={fingerprint.togglePicker}
                    onFinger={fingerprint.chooseFinger}
                    onHandwrite={() => fingerprint.handwrite()}
                    onSubmit={() => void submit()}
                  />
                ) : (
                  <>
                    <SignaturePad ref={pad} onInkChange={setHasInk} disabled={submitting} />
                    {fingerprint.slot !== 'none' && (
                      <FingerprintOffer offered={fingerprint.slot === 'offered'} disabled={submitting} onStart={fingerprint.start} />
                    )}
                    {error && <Alert ref={errorAlertRef} type="error" showIcon title={error} />}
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
                  </>
                )}
                {!ready && (
                  <Typography.Text type="secondary" style={{ textAlign: 'center' }}>
                    {readyHint(
                      [asksDecision && !decision ? `chọn ${agreeLabel} hoặc ${refuseLabel}` : null, missingChoices > 0 ? 'chọn câu trả lời ở trên' : null]
                        .filter(Boolean)
                        .join(', ') || null,
                      needsStatement,
                      byFingerprint,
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
