import { useMutation, useQueryClient } from '@tanstack/react-query'
import { App, Modal, Spin, Typography } from 'antd'
import { Link } from 'react-router'
import {
  consentFormKeys,
  consentFormsApi,
  formStatusLabels,
  isPatientSignature,
  useConsentForm,
  type ConsentFormDetail,
  type EncounterChoice,
  type StaffSignatureInput,
} from '../../api/consentForms'
import { useFeatures } from '../../api/features'
import { useAuth } from '../../auth/authContext'
import { errorMessage, fieldErrorMessage } from '../../utils/formErrors'
import { useOrderConfirm } from '../signingTimes/useOrderConfirm'
import { signerRoleLabel } from '../templates/signerRoles'
import { formPath } from './formPaths'
import { StaffSignModal } from './SigningActions'

/**
 * Xác nhận ký nhanh từ danh sách phiếu (quyết định 110): nhân viên quét CCCD ra phiếu của người bệnh rồi ký xác nhận ngay
 * trên danh sách, không phải mở từng phiếu. Tải phiếu để biết bước tiếp theo (máy chủ quyết định ai được xác nhận): hoàn tất
 * phiếu, hoặc bước xác nhận trung gian; chưa đến lượt thì nói rõ phiếu đang chờ ai và cho mở phiếu.
 */
export function QuickConfirm({ formId, onClose }: { formId: string; onClose: () => void }) {
  const { data: form, isPending, isError, error } = useConsentForm(formId)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const confirmOrder = useOrderConfirm()
  const features = useFeatures()

  const done = (text: string) => {
    void queryClient.invalidateQueries({ queryKey: consentFormKeys.all })
    message.success(text)
    onClose()
  }

  const complete = useMutation({
    mutationFn: ({ signature, encounter, accepted }: { signature: StaffSignatureInput; encounter: EncounterChoice | null; accepted?: boolean }) =>
      consentFormsApi.complete(formId, signature, encounter, accepted),
    onSuccess: (updated) =>
      done(
        updated.encounter
          ? `Đã xác nhận và hoàn tất phiếu ${updated.formNo}, gắn vào lượt tiếp nhận ${updated.encounter.encounterNo}.`
          : `Đã xác nhận và hoàn tất phiếu ${updated.formNo}.`,
      ),
    onError: (e, variables) => {
      if (confirmOrder(e, () => complete.mutate({ ...variables, accepted: true }))) {
        return
      }
      void queryClient.invalidateQueries({ queryKey: ['consent-forms', 'encounters'] })
      message.error(fieldErrorMessage(e, 'encounterNo'))
    },
  })

  const confirmStep = useMutation({
    mutationFn: ({ stepKey, signature }: { stepKey: string; signature: StaffSignatureInput }) =>
      consentFormsApi.confirmStep(formId, stepKey, signature),
    onSuccess: (updated) => done(`Đã xác nhận bước của bạn trên phiếu ${updated.formNo}.`),
    onError: (e) => message.error(errorMessage(e)),
  })

  if (isPending || isError) {
    return (
      <Modal open title="Xác nhận phiếu" footer={null} onCancel={onClose}>
        {isPending ? <Spin /> : <Typography.Text type="danger">{errorMessage(error)}</Typography.Text>}
      </Modal>
    )
  }

  const nextStep = form.steps.find((step) => step.isNext)
  if (form.actions.canConfirm) {
    return (
      <StaffSignModal
        title={`Ký xác nhận và hoàn tất phiếu ${form.formNo}`}
        description={`${form.templateName} — người bệnh ${form.patient.fullName}. Sau khi xác nhận, phiếu bị khóa và PDF đã ký được lưu kèm mã băm.`}
        okText="Ký và hoàn tất"
        loading={complete.isPending}
        encounterSource={features.patientSource ? { formId: form.id } : null}
        onSign={(signature, encounter) => complete.mutate({ signature, encounter })}
        onClose={onClose}
      />
    )
  }
  if (form.actions.canConfirmStep && nextStep) {
    return (
      <StaffSignModal
        title={`Ký xác nhận: ${nextStep.label} — phiếu ${form.formNo}`}
        description={`${form.templateName} — người bệnh ${form.patient.fullName}. Chữ ký được in vào ô của bạn trên phiếu.`}
        okText="Ký và xác nhận"
        loading={confirmStep.isPending}
        onSign={(signature) => confirmStep.mutate({ stepKey: nextStep.key, signature })}
        onClose={onClose}
      />
    )
  }
  return (
    <Modal open title={`Phiếu ${form.formNo}`} footer={null} onCancel={onClose}>
      <Typography.Paragraph>
        <WaitingFor form={form} />
      </Typography.Paragraph>
      <Link to={formPath(form.templateCode, form.id)}>Mở phiếu</Link>
    </Modal>
  )
}

/**
 * Phiếu đang chờ ai và vì sao tài khoản này chưa xác nhận được (quyết định 205), xét cùng thứ tự với máy chủ. Có quyền ký xác nhận nhưng
 * thiếu vai trò của mẫu phiếu thì nút Xác nhận vẫn hiện, nên phải nói ra tên vai trò.
 */
function WaitingFor({ form }: { form: ConsentFormDetail }) {
  const { user } = useAuth()
  if (form.status !== 'PendingSignature') {
    return `Phiếu đang ở trạng thái ${formStatusLabels[form.status]}, không còn chờ xác nhận.`
  }
  if (!form.signatures.some(isPatientSignature)) {
    return 'Người bệnh chưa ký phiếu này. Người bệnh ký xong thì nhân viên mới xác nhận được.'
  }
  const step = form.steps.find((s) => s.isNext)
  const roleCode = step?.roleCode ?? form.hospitalSignerRoleCode
  const role = <Typography.Text strong>{step?.roleName ?? signerRoleLabel(roleCode)}</Typography.Text>
  const task = step ? ` bước “${step.label}”` : ''
  // Mỗi bước phải một người khác nhau: người đã xác nhận bước trước có thêm vai trò cũng không xác nhận được nữa.
  const started = form.steps.some((s) => s.confirmation)
  if (user?.roles.some((r) => r.code === roleCode)) {
    return started ? (
      <>
        Bạn đã xác nhận một bước khác của phiếu này. Phiếu đang chờ một nhân viên khác có vai trò {role} xác nhận{task}.
      </>
    ) : (
      <>
        Phiếu đang chờ nhân viên có vai trò {role} xác nhận{task}. Tài khoản của bạn vừa có vai trò này: đóng hộp rồi bấm Xác nhận lại.
      </>
    )
  }
  return (
    <>
      Người bệnh đã ký, phiếu đang chờ nhân viên có vai trò {role} xác nhận{task}. Tài khoản của bạn chưa có vai trò này: nhờ người có vai trò
      đó xác nhận{started ? ' (mỗi bước phải một người khác nhau)' : ', hoặc nhờ quản trị gán thêm vai trò cho bạn rồi đăng nhập lại'}.
    </>
  )
}
