import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Button, Flex, Result, Spin, Typography } from 'antd'
import { useEffect } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { equipmentApi, equipmentKeys, normalizeAssetCode } from '../../api/equipment'
import { ApiError } from '../../api/http'
import { errorMessage } from '../../utils/formErrors'

const BACK = (
  <Link to="/thiet-bi/tai-san">
    <Button type="primary">Danh sách tài sản</Button>
  </Link>
)

/**
 * Trang mở từ mã QR trên tem (…/thiet-bi/ma?ma=MÃ): tra mã rồi chuyển sang hồ sơ tài sản (kèm &baohong=1 khi quét từ nút Báo hỏng
 * thì hồ sơ mở ngay hộp báo hỏng). Chưa đăng nhập thì đăng nhập trước rồi quay lại đây; tài sản của khoa khác thì báo không thuộc
 * khoa của mình.
 */
export function AssetCodePage() {
  const [params] = useSearchParams()
  const code = normalizeAssetCode(params.get('ma'))
  const report = params.get('baohong') === '1'
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const lookup = useQuery({
    queryKey: equipmentKeys.lookup(code ?? ''),
    queryFn: ({ signal }) => equipmentApi.lookup(code ?? '', signal),
    enabled: code !== null,
    retry: false,
  })

  useEffect(() => {
    if (lookup.data) {
      queryClient.setQueryData(equipmentKeys.asset(lookup.data.id), lookup.data)
      void navigate(`/thiet-bi/tai-san/${lookup.data.id}${report ? '?baohong=1' : ''}`, { replace: true })
    }
  }, [lookup.data, navigate, queryClient, report])

  if (code === null) {
    return <Result status="warning" title="Mã tài sản không hợp lệ" subTitle="Mã QR này không phải tem thiết bị của phần mềm." extra={BACK} />
  }
  if (lookup.isError) {
    const status = lookup.error instanceof ApiError ? lookup.error.status : 0
    return status === 404 ? (
      <Result status="404" title={`Không tìm thấy thiết bị mã ${code}`} subTitle="Tem có thể đã cũ hoặc hồ sơ chưa được lập." extra={BACK} />
    ) : status === 403 ? (
      <Result status="403" title={`Thiết bị ${code} không thuộc khoa của bạn`} subTitle="Liên hệ phòng quản lý thiết bị nếu thiết bị đang đặt ở khoa." extra={BACK} />
    ) : (
      <Result status="error" title="Không tra được mã tài sản" subTitle={errorMessage(lookup.error)} extra={BACK} />
    )
  }
  return (
    <Flex vertical align="center" gap={12} style={{ padding: 48 }}>
      <Spin />
      <Typography.Text type="secondary">{`Đang mở hồ sơ ${code}…`}</Typography.Text>
    </Flex>
  )
}
