import { useMutation, useQueryClient } from '@tanstack/react-query'
import { App, Button, Flex, Popconfirm, Typography } from 'antd'
import { useState } from 'react'
import { emrApi, emrKeys, type HisAccountLink } from '../../api/emr'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { LinkHisAccountModal } from './LinkHisAccountModal'

/** Tài khoản HIS đã liên kết hay chưa, kèm nút liên kết, đổi, bỏ (trang Đẩy lên HIS và Tài khoản của tôi). */
export function HisAccountLinkStatus({ account }: { account: HisAccountLink }) {
  const [linking, setLinking] = useState(false)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const unlink = useMutation({
    mutationFn: () => emrApi.unlink(),
    onSuccess: (saved) => {
      queryClient.setQueryData(emrKeys.account, saved)
      void queryClient.invalidateQueries({ queryKey: emrKeys.forms })
      message.success('Đã bỏ liên kết tài khoản HIS.')
    },
    onError: (error) => message.error(errorMessage(error)),
  })

  return (
    <Flex gap={8} wrap align="center">
      {account.linked ? (
        <>
          <Typography.Text>
            Tài khoản HIS: <Typography.Text strong>{account.employeeName ?? account.employeeId}</Typography.Text>
            <Typography.Text type="secondary"> (liên kết {formatDateTime(account.linkedAtUtc)})</Typography.Text>
          </Typography.Text>
          <Button size="small" onClick={() => setLinking(true)}>
            Đổi tài khoản HIS
          </Button>
          <Popconfirm title="Bỏ liên kết tài khoản HIS?" okText="Bỏ liên kết" cancelText="Không" onConfirm={() => unlink.mutate()}>
            <Button size="small" danger loading={unlink.isPending}>
              Bỏ liên kết
            </Button>
          </Popconfirm>
        </>
      ) : (
        <>
          <Typography.Text type="warning">Chưa liên kết tài khoản HIS.</Typography.Text>
          {account.waitingForms > 0 && (
            <Typography.Text>{account.waitingForms} phiếu bạn đã ký đang chờ bạn liên kết để lên HIS.</Typography.Text>
          )}
          <Button size="small" type="primary" onClick={() => setLinking(true)}>
            Liên kết tài khoản HIS
          </Button>
        </>
      )}
      {linking && <LinkHisAccountModal target={account.target} onClose={() => setLinking(false)} />}
    </Flex>
  )
}
