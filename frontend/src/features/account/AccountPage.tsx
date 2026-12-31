import { Alert, Card, Col, Descriptions, Row, Space, Tag, Typography } from 'antd'
import { accountDepartments } from '../../api/auth'
import { useHisAccountLink } from '../../api/emr'
import { useFeatures } from '../../api/features'
import { useSampleContext } from '../../api/sampleRegistrations'
import { useAuth } from '../../auth/authContext'
import { hasAnyPermission, isSampleUnitAccount, Permissions } from '../../auth/permissions'
import { errorMessage } from '../../utils/formErrors'
import { HIS_SIGNER_PERMISSIONS } from '../emr/emrAccess'
import { HisAccountLinkStatus } from '../emr/HisAccountLinkStatus'
import { ChangePasswordForm } from './ChangePasswordForm'
import { AvatarCard } from './AvatarCard'
import { PushSettings } from './PushSettings'
import { SignatureSpecimenCard } from './SignatureSpecimen'

export function AccountPage() {
  const { user, hasPermission } = useAuth()
  // Tài khoản đơn vị gửi mẫu (quyết định 118) là người ngoài bệnh viện: không thuộc khoa/phòng, không ký phiếu, không nhận thông báo
  // của bệnh viện; trang này chỉ có thông tin tài khoản và đổi mật khẩu.
  const isSampleUnit = isSampleUnitAccount(user?.permissions)
  const sampleUnit = useSampleContext(isSampleUnit).data?.unit
  // Tài khoản HIS (quyết định 196), khi máy chủ đã nối HIS: người đẩy PDF lên HIS luôn có thẻ này. Phiếu tự gửi đứng tên người ký (quyết
  // định 206) nên người ký cũng có, nhưng chỉ khi việc đẩy PDF đang bật.
  const sendsToHis = hasPermission(Permissions.EmrSend)
  const signs = hasAnyPermission(HIS_SIGNER_PERMISSIONS, hasPermission)
  const usesHisAccount = Boolean(useFeatures().emrFiling) && (sendsToHis || signs)
  const hisAccount = useHisAccountLink(usesHisAccount)
  const showsHisAccount = usesHisAccount && (sendsToHis || Boolean(hisAccount.data?.target && hisAccount.data.enabled))
  if (!user) {
    return null
  }

  return (
    <>
      <Typography.Title level={3} style={{ marginTop: 0 }}>
        Tài khoản của tôi
      </Typography.Title>
      <Row gutter={[16, 16]}>
        <Col xs={24} lg={12}>
          <Card title="Thông tin tài khoản">
            <Descriptions column={1} size="small">
              <Descriptions.Item label="Họ tên">{user.fullName}</Descriptions.Item>
              <Descriptions.Item label="Tên đăng nhập">{user.userName}</Descriptions.Item>
              <Descriptions.Item label="Chức danh">{user.title ?? '—'}</Descriptions.Item>
              {isSampleUnit ? (
                <Descriptions.Item label="Đơn vị gửi mẫu">{sampleUnit ? `${sampleUnit.name} (${sampleUnit.code})` : '—'}</Descriptions.Item>
              ) : (
                <Descriptions.Item label="Khoa/phòng chính">{user.departmentName ?? '—'}</Descriptions.Item>
              )}
              {accountDepartments(user).length > 1 && (
                <Descriptions.Item label="Khoa/phòng khác">
                  {accountDepartments(user)
                    .slice(1)
                    .map((d) => d.name)
                    .join(', ')}
                </Descriptions.Item>
              )}
              <Descriptions.Item label="Vai trò">
                <Space size={[4, 4]} wrap>
                  {user.roles.map((role) => (
                    <Tag key={role.id} color="blue">
                      {role.name}
                    </Tag>
                  ))}
                </Space>
              </Descriptions.Item>
            </Descriptions>
          </Card>
        </Col>
        {!isSampleUnit && (
          <>
            <Col xs={24} lg={12}>
              <Card title="Hình đại diện">
                <AvatarCard user={user} />
              </Card>
            </Col>
            <Col xs={24} lg={12}>
              <Card title="Chữ ký mẫu">
                <SignatureSpecimenCard />
              </Card>
            </Col>
            <Col xs={24} lg={12}>
              <Card title="Thông báo trên điện thoại" id="thong-bao">
                <PushSettings />
              </Card>
            </Col>
          </>
        )}
        {showsHisAccount && (
          <Col xs={24} lg={12}>
            <Card title="Tài khoản HIS" loading={hisAccount.isPending}>
              {hisAccount.isError && <Alert type="error" showIcon title={errorMessage(hisAccount.error)} />}
              {hisAccount.data && <HisAccountLinkStatus account={hisAccount.data} />}
            </Card>
          </Col>
        )}
        <Col xs={24} lg={12}>
          <Card title="Đổi mật khẩu">
            <ChangePasswordForm />
          </Card>
        </Col>
      </Row>
    </>
  )
}
