import { useMutation, useQueryClient } from '@tanstack/react-query'
import { App, Modal, Spin, Typography } from 'antd'
import { Link } from 'react-router'
import {
  consentFormKeys,
  consentFormsApi,
  useConsentForm,
  type EncounterChoice,
  type StaffSignatureInput,
} from '../../api/consentForms'
import { useFeatures } from '../../api/features'
import { errorMessage, fieldErrorMessage } from '../../utils/formErrors'
import { useOrderConfirm } from '../signingTimes/useOrderConfirm'
import { formPath } from './formPaths'
import { StaffSignModal } from './SigningActions'

/**
 * Xác nhận ký nhanh từ danh sách phiếu (quyết định 110): nhân viên quét CCCD ra phiếu của người bệnh rồi ký xác nhận ngay
 * trên danh sách, không phải mở từng phiếu. Tải phiếu để biết bước tiếp theo (máy chủ quyết định ai được xác nhận): hoàn tất
 * phiếu, hoặc bước xác nhận trung gian; chưa đến lượt thì báo và cho mở phiếu.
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
        Phiếu chưa đến lượt bạn xác nhận: người bệnh chưa ký xong, hoặc bước này do người khác xác nhận.
      </Typography.Paragraph>
      <Link to={formPath(form.templateCode, form.id)}>Mở phiếu</Link>
    </Modal>
  )
}
