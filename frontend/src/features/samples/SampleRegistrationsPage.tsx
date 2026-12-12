import { FileExcelOutlined, FilePdfOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  DatePicker,
  Empty,
  Flex,
  Grid,
  Input,
  Pagination,
  Select,
  Spin,
  Table,
  Tag,
  Typography,
  type TableColumnsType,
} from 'antd'
import type { Dayjs } from 'dayjs'
import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import {
  filterOf,
  sampleApi,
  useSampleContext,
  useSampleRegistrations,
  useSampleUnits,
  type SampleRegistrationListItem,
  type SampleRegistrationQuery,
  type SampleRegistrationState,
} from '../../api/sampleRegistrations'
import { BORDER } from '../../app/theme'
import { PageHeader } from '../../components/PageHeader'
import { saveBlob } from '../../utils/download'
import { errorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { PdfModal } from '../nursing/NursingReportFields'
import { genderLabels } from '../patients/labels'
import { SAMPLE_CREATE_PATH, sampleDetailPath } from './sampleAccess'
import { registerBlockedReason } from './sampleForm'

const stateOptions: { value: SampleRegistrationState; label: string }[] = [
  { value: 'Active', label: 'Chưa hủy' },
  { value: 'Cancelled', label: 'Đã hủy' },
]

/** In nhiều phiếu một lần: máy chủ nhận tối đa bấy nhiêu phiếu (mỗi phiếu một trang). */
const PRINT_LIMIT = 200

const numberStyle = { fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' } as const

/**
 * Danh sách phiếu đăng ký thông tin người bệnh gửi mẫu (quyết định 118). Tài khoản đơn vị gửi mẫu chỉ thấy phiếu của đơn vị mình;
 * bệnh viện thấy mọi đơn vị, lọc theo đơn vị. Xuất Excel và in PDF theo bộ lọc đang chọn. Điện thoại, máy tính bảng dựng dọc: mỗi
 * phiếu một dòng bấm được.
 */
export function SampleRegistrationsPage() {
  const navigate = useNavigate()
  const { message } = App.useApp()
  const screens = Grid.useBreakpoint()
  // Điện thoại và máy tính bảng dựng dọc: mỗi phiếu một dòng bấm được thay cho bảng phải cuộn ngang.
  const compact = screens.lg === false
  const context = useSampleContext()
  const canReadAll = context.data?.canReadAll ?? false
  const units = useSampleUnits(canReadAll)
  // Mặc định chỉ hiện phiếu chưa hủy; bỏ chọn trạng thái là xem cả phiếu đã hủy.
  const [query, setQuery] = useState<SampleRegistrationQuery>({ state: 'Active', page: 1, pageSize: 20 })
  const { data, isPending, isFetching, isError, error, dataUpdatedAt } = useSampleRegistrations(query)
  const [keyword, setKeyword] = useState('')
  const [printOpen, setPrintOpen] = useState(false)
  const update = (patch: Partial<SampleRegistrationQuery>) => setQuery((current) => ({ ...current, ...patch, page: 1 }))
  const total = data?.totalCount ?? 0
  const blocked = registerBlockedReason(context.data)
  const filtered = !!(query.keyword || query.unitId || query.from || query.to || query.state !== 'Active')
  const emptyText = filtered ? 'Không có phiếu nào khớp bộ lọc.' : 'Chưa có phiếu nào.'

  const exportExcel = useMutation({
    mutationFn: () => sampleApi.export(filterOf(query)),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (e) => message.error(errorMessage(e)),
  })

  const columns: TableColumnsType<SampleRegistrationListItem> = [
    {
      title: 'Số phiếu',
      dataIndex: 'number',
      width: 170,
      fixed: 'left',
      render: (number: string, item) => (
        <Link to={sampleDetailPath(item.id)} style={numberStyle}>
          {number}
        </Link>
      ),
    },
    {
      title: 'Người bệnh',
      key: 'patient',
      width: 230,
      render: (_, item) => (
        <Flex vertical>
          <Typography.Text strong delete={item.isCancelled}>
            {item.fullName}
          </Typography.Text>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {genderLabels[item.gender]} · {formatDate(item.dateOfBirth)}
          </Typography.Text>
        </Flex>
      ),
    },
    ...(canReadAll
      ? [
          {
            title: 'Đơn vị gửi mẫu',
            key: 'unit',
            width: 220,
            render: (_: unknown, item: SampleRegistrationListItem) => `${item.sampleUnitCode} – ${item.sampleUnitName}`,
          },
        ]
      : []),
    { title: 'Số căn cước/hộ chiếu', dataIndex: 'citizenIdMasked', width: 160, render: (value: string | null) => value ?? '—' },
    { title: 'Điện thoại', dataIndex: 'phoneNumberMasked', width: 120 },
    {
      title: 'Ngày lập, người lập',
      key: 'created',
      width: 190,
      render: (_, item) => (
        <Flex vertical>
          <span>{formatDateTime(item.createdAtUtc)}</span>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {item.createdByName}
          </Typography.Text>
        </Flex>
      ),
    },
    {
      title: 'Trạng thái',
      dataIndex: 'isCancelled',
      width: 110,
      render: (cancelled: boolean) => (cancelled ? <Tag color="red">Đã hủy</Tag> : <Tag color="green">Đang dùng</Tag>),
    },
  ]

  return (
    <>
      <PageHeader
        title="Phiếu đăng ký gửi mẫu"
        extra={
          context.data?.canRegister && (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => navigate(SAMPLE_CREATE_PATH)}>
              Lập phiếu
            </Button>
          )
        }
      />
      {context.data?.unit && !blocked && (
        <Typography.Paragraph type="secondary">
          Đơn vị gửi mẫu: <Typography.Text strong>{context.data.unit.name}</Typography.Text> ({context.data.unit.code}). Lập phiếu cho từng
          người bệnh trước khi gửi mẫu tới bệnh viện.
        </Typography.Paragraph>
      )}
      {blocked && <Alert type="warning" showIcon title={blocked} style={{ marginBottom: 16 }} />}
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }}>
          <Input.Search
            allowClear
            placeholder="Tìm theo họ tên, số phiếu, số căn cước/hộ chiếu"
            aria-label="Tìm phiếu"
            value={keyword}
            onChange={(e) => setKeyword(e.target.value)}
            onSearch={(text) => {
              setKeyword(text)
              update({ keyword: text.trim() || undefined })
            }}
            style={{ width: 340, maxWidth: '100%' }}
          />
          {canReadAll && (
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              placeholder="Đơn vị gửi mẫu"
              aria-label="Lọc theo đơn vị gửi mẫu"
              loading={units.isPending}
              options={(units.data ?? []).map((u) => ({ value: u.id, label: `${u.code} – ${u.name}${u.isActive ? '' : ' (ngưng dùng)'}` }))}
              onChange={(unitId?: string) => update({ unitId })}
              style={{ width: 280, maxWidth: '100%' }}
              popupMatchSelectWidth={false}
            />
          )}
          <DatePicker.RangePicker
            format="DD/MM/YYYY"
            placeholder={['Lập từ ngày', 'Đến ngày']}
            onChange={(range) => {
              const [from, to] = (range ?? []) as (Dayjs | null)[]
              update({ from: from?.format('YYYY-MM-DD'), to: to?.format('YYYY-MM-DD') })
            }}
          />
          <Select
            allowClear
            placeholder="Mọi trạng thái"
            aria-label="Lọc theo trạng thái"
            value={query.state}
            options={stateOptions}
            onChange={(state?: SampleRegistrationState) => update({ state })}
            style={{ width: 150 }}
          />
          <Button icon={<FileExcelOutlined />} disabled={total === 0} loading={exportExcel.isPending} onClick={() => exportExcel.mutate()}>
            Xuất Excel
          </Button>
          <Button
            icon={<FilePdfOutlined />}
            disabled={total === 0 || total > PRINT_LIMIT}
            title={total > PRINT_LIMIT ? `In được tối đa ${PRINT_LIMIT} phiếu một lần: lọc theo ngày hoặc đơn vị cho ít phiếu hơn.` : undefined}
            onClick={() => setPrintOpen(true)}
          >
            In các phiếu
          </Button>
        </Flex>
        {isError && <Alert type="error" showIcon title={errorMessage(error)} style={{ marginBottom: 16 }} />}
        {compact ? (
          // Điện thoại, máy tính bảng dựng dọc: mỗi phiếu một dòng bấm được, không cần cuộn ngang bảng.
          <Spin spinning={isPending || isFetching}>
            {data && data.items.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={emptyText} />}
            <ul aria-label="Danh sách phiếu đăng ký" style={{ listStyle: 'none', margin: 0, padding: 0 }}>
              {(data?.items ?? []).map((item) => (
                <li key={item.id} style={{ borderBottom: `1px solid ${BORDER}` }}>
                  <Link to={sampleDetailPath(item.id)} style={{ display: 'block', padding: '12px 0', color: 'inherit' }}>
                    <Flex justify="space-between" align="center" gap={8}>
                      <Typography.Text strong delete={item.isCancelled}>
                        {item.fullName}
                      </Typography.Text>
                      {item.isCancelled && <Tag color="red">Đã hủy</Tag>}
                    </Flex>
                    <Typography.Text type="secondary" style={{ display: 'block', fontSize: 13 }}>
                      {genderLabels[item.gender]} · {formatDate(item.dateOfBirth)} · <span style={numberStyle}>{item.number}</span>
                    </Typography.Text>
                    <Typography.Text type="secondary" style={{ display: 'block', fontSize: 13 }}>
                      {canReadAll ? `${item.sampleUnitName} · ` : ''}
                      {formatDateTime(item.createdAtUtc)}
                    </Typography.Text>
                  </Link>
                </li>
              ))}
            </ul>
            {total > query.pageSize && (
              <Pagination
                simple
                current={query.page}
                pageSize={query.pageSize}
                total={total}
                onChange={(page) => setQuery((current) => ({ ...current, page }))}
                style={{ marginTop: 12, justifyContent: 'center' }}
              />
            )}
          </Spin>
        ) : (
          <Table<SampleRegistrationListItem>
            rowKey="id"
            columns={columns}
            dataSource={data?.items}
            loading={isPending || isFetching}
            scroll={{ x: canReadAll ? 1200 : 980 }}
            locale={{ emptyText }}
            pagination={{
              current: query.page,
              pageSize: query.pageSize,
              total,
              showSizeChanger: true,
              showTotal: (count) => `Tổng ${count} phiếu`,
              onChange: (page, pageSize) => setQuery((current) => ({ ...current, page, pageSize })),
            }}
            onRow={(item) => ({ onDoubleClick: () => navigate(sampleDetailPath(item.id)) })}
          />
        )}
      </Card>
      <PdfModal
        open={printOpen}
        title={`In ${total} phiếu đăng ký theo bộ lọc`}
        fileName="phieu-dang-ky-gui-mau.pdf"
        // Danh sách vừa tải lại (có phiếu mới, phiếu vừa hủy) thì tạo lại PDF, không dùng bản đã tạo trước đó.
        queryKey={['sample-registration-pdf', 'many', filterOf(query), dataUpdatedAt]}
        load={() => sampleApi.pdfMany(filterOf(query))}
        onClose={() => setPrintOpen(false)}
      />
    </>
  )
}
