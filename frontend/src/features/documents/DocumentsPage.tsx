import { FileAddOutlined, SendOutlined } from '@ant-design/icons'
import { Alert, Button, Flex, Input, Select, Space, Table, Tabs, Tag, Typography } from 'antd'
import type { ColumnsType } from 'antd/es/table'
import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import {
  DOC_STATUS_COLORS,
  DOC_STATUS_LABELS,
  DOC_TYPE_LABELS,
  useDocList,
  useDocSummary,
  type DocListItem,
  type DocStatus,
} from '../../api/documents'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { DOC_TABS, docWhere, parseDocTab, type DocTab } from './documentHelpers'
import { SaveDocModal } from './DocumentModals'

const STATUS_OPTIONS = [
  { value: '', label: 'Mọi trạng thái' },
  ...(Object.keys(DOC_STATUS_LABELS) as DocStatus[]).map((value) => ({ value, label: DOC_STATUS_LABELS[value] })),
]

export function DocStatusTag({ doc }: { doc: Pick<DocListItem, 'status' | 'round' | 'isOverdue'> }) {
  return (
    <Space size={4} wrap>
      <Tag color={DOC_STATUS_COLORS[doc.status]} style={{ marginInlineEnd: 0 }}>
        {DOC_STATUS_LABELS[doc.status]}
        {doc.round > 1 && (doc.status === 'InReview' || doc.status === 'Returned') ? ` (lần ${doc.round})` : ''}
      </Tag>
      {doc.isOverdue ? (
        <Tag color="error" style={{ marginInlineEnd: 0 }}>
          Quá hạn
        </Tag>
      ) : null}
    </Space>
  )
}

/**
 * Trình ký văn bản (quyết định 93). Các ngăn: Chờ tôi xử lý (nhận việc, soạn, sửa hồ sơ bị trả lại, ký, ban hành), Tôi soạn, Tôi giao,
 * Trình tôi ký, Tất cả (hồ sơ tôi có tên; văn thư và người theo dõi thấy mọi hồ sơ), Sổ văn bản đã ban hành. Tìm theo mã hồ sơ, trích
 * yếu, số văn bản; lọc theo trạng thái.
 */
export function DocumentsPage() {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const tab = parseDocTab(params.get('xem'))
  const text = params.get('tim') ?? ''
  const status = tab === 'so' ? null : ((params.get('tt') as DocStatus | null) ?? null)
  const summary = useDocSummary(true).data
  const { box, status: fixed } = DOC_TABS[tab]
  const list = useDocList(box, fixed ?? status, text)
  const [creating, setCreating] = useState<'assign' | 'self' | null>(null)
  const register = tab === 'so'

  const update = (values: Record<string, string | null>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(values)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    setParams(next, { replace: true })
  }

  const titleColumn: ColumnsType<DocListItem>[number] = {
    title: 'Trích yếu',
    key: 'title',
    render: (_, doc) => (
      <>
        <Link to={`/trinh-ky/${doc.id}`}>{doc.title}</Link>
        <br />
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {DOC_TYPE_LABELS[doc.docType]} · {doc.code}
        </Typography.Text>
      </>
    ),
  }
  const columns: ColumnsType<DocListItem> = register
    ? [
        { title: 'Số, ký hiệu', dataIndex: 'issuedNumber', width: 160 },
        { title: 'Ngày văn bản', key: 'issuedDate', width: 120, render: (_, doc) => formatDate(doc.issuedDate) },
        titleColumn,
        { title: 'Người soạn', key: 'drafter', width: 200, render: (_, doc) => <DrafterCell doc={doc} /> },
        { title: 'Ban hành lúc', key: 'issuedAt', width: 150, render: (_, doc) => formatDateTime(doc.issuedAtUtc) },
      ]
    : [
        titleColumn,
        { title: 'Trạng thái', key: 'status', width: 190, render: (_, doc) => <DocStatusTag doc={doc} /> },
        { title: 'Đang ở', key: 'where', width: 260, render: (_, doc) => docWhere(doc) },
        { title: 'Người soạn', key: 'drafter', width: 200, render: (_, doc) => <DrafterCell doc={doc} /> },
        {
          title: 'Hạn',
          key: 'due',
          width: 110,
          render: (_, doc) =>
            doc.dueDate ? <Typography.Text type={doc.isOverdue ? 'danger' : undefined}>{formatDate(doc.dueDate)}</Typography.Text> : '—',
        },
        { title: 'Lập lúc', key: 'created', width: 150, render: (_, doc) => formatDateTime(doc.createdAtUtc) },
      ]

  const todo = summary?.todo ?? 0
  return (
    <>
      <PageHeader
        title="Trình ký văn bản"
        extra={
          <Space wrap>
            {summary?.canAssign ? (
              <Button icon={<SendOutlined />} onClick={() => setCreating('assign')}>
                Giao soạn văn bản
              </Button>
            ) : null}
            <Button type="primary" icon={<FileAddOutlined />} onClick={() => setCreating('self')}>
              Lập hồ sơ trình ký
            </Button>
          </Space>
        }
      />
      <Tabs
        activeKey={tab}
        onChange={(key) => update({ xem: key === 'cho-toi' ? null : key })}
        items={(
          [
            ['cho-toi', `Chờ tôi xử lý${todo > 0 ? ` (${todo})` : ''}`],
            ['toi-soan', 'Tôi soạn'],
            ...(summary?.canAssign ? [['toi-giao', 'Tôi giao']] : []),
            ['trinh-toi', 'Trình tôi ký'],
            ['tat-ca', summary?.canSeeAll ? 'Tất cả hồ sơ' : 'Tất cả hồ sơ của tôi'],
            ['so', 'Sổ văn bản đã ban hành'],
          ] as [DocTab, string][]
        ).map(([key, label]) => ({ key, label }))}
      />
      <Flex align="center" gap={8} wrap style={{ marginBottom: 12 }}>
        <Input.Search
          aria-label="Tìm hồ sơ"
          allowClear
          defaultValue={text}
          key={tab}
          placeholder="Tìm theo mã hồ sơ, trích yếu, số văn bản"
          onSearch={(value) => update({ tim: value.trim() || null })}
          style={{ width: 340, maxWidth: '100%' }}
        />
        {register ? null : (
          <Select
            aria-label="Trạng thái"
            value={status ?? ''}
            onChange={(value) => update({ tt: value || null })}
            options={STATUS_OPTIONS}
            style={{ width: 240 }}
          />
        )}
      </Flex>
      {list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} style={{ marginBottom: 16 }} /> : null}
      <Table<DocListItem>
        rowKey="id"
        size="middle"
        columns={columns}
        dataSource={list.data ?? []}
        loading={list.isFetching}
        scroll={{ x: 1000 }}
        pagination={{ pageSize: 20, hideOnSinglePage: true, showSizeChanger: false }}
        locale={{
          emptyText:
            tab === 'cho-toi'
              ? 'Không có hồ sơ nào chờ bạn xử lý.'
              : register
                ? 'Chưa có văn bản nào đã ban hành.'
                : 'Không có hồ sơ nào.',
        }}
      />
      {creating ? (
        <SaveDocModal mode={creating} onClose={() => setCreating(null)} onSaved={(doc) => void navigate(`/trinh-ky/${doc.info.id}`)} />
      ) : null}
    </>
  )
}

function DrafterCell({ doc }: { doc: DocListItem }) {
  return (
    <>
      {doc.drafterName}
      {doc.departmentName ? (
        <>
          <br />
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {doc.departmentName}
          </Typography.Text>
        </>
      ) : null}
      {doc.requestedByName ? (
        <>
          <br />
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            Giao bởi {doc.requestedByName}
          </Typography.Text>
        </>
      ) : null}
    </>
  )
}
