import { useMutation, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  Flex,
  Form,
  Modal,
  Popconfirm,
  Select,
  Space,
  Spin,
  Table,
  Tag,
  TreeSelect,
  Typography,
  type TableColumnsType,
} from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import {
  emrApi,
  emrKeys,
  useEmrCatalog,
  useEmrPlaces,
  useHisAccountLink,
  type EmrCatalog,
  type EmrPlace,
  type EmrTemplatePlace,
} from '../../api/emr'
import { PageHeader } from '../../components/PageHeader'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { EmrTargetBanner } from './EmrTargetBanner'
import { branchName, folderGroups, foldersOf, folderTree, groupOf, groupsByType, nodesIn, positionsIn } from './folderTree'
import { HisAccountLinkStatus } from './HisAccountLinkStatus'

interface PlaceValues {
  documentTypeId: string
  /** Chỉ để lọc vị trí, không lưu: cây của HIS cho biết vị trí thuộc nhóm nào. */
  groupId?: string
  folderId: string
}

/** Mẫu phiếu có được nằm ở nhánh này của cây bệnh án không (máy chủ cho biết mẫu nào chỉ được một nhánh, quyết định 205). */
const allows = (row: EmrTemplatePlace, inpatient: boolean) => row.inpatient === null || row.inpatient === inpatient

const onlyOne = <T,>(items: T[]): T | undefined => (items.length === 1 ? items[0] : undefined)

/** Nơi lưu chọn từ trước mà nay sai nhánh: phiếu chưa gửi được cho tới khi chọn lại. */
const misplaced = (row: EmrTemplatePlace) => row.place !== null && !allows(row, row.place.folderInpatient)

/**
 * Quyết định 196, 201, 205, 207, 208: chọn nơi lưu PDF trên HIS cho từng mẫu phiếu theo ba bước của tài liệu kết nối HIS: xác thực với HIS, lấy
 * loại tài liệu và cây bệnh án (nhánh ngoại trú, nhánh nội trú), rồi chọn cho từng mẫu. Mẫu chưa chọn thì phiếu chưa đẩy lên HIS được.
 */
export function EmrPlacesPage() {
  const account = useHisAccountLink(true)
  const linked = Boolean(account.data?.linked)
  const catalog = useEmrCatalog(linked)
  // Lấy lại mà HIS báo lỗi thì danh mục cũ coi như không dùng được.
  const ready = linked && !catalog.isError ? catalog.data : undefined
  // Đọc lại cả tài khoản đã liên kết: máy chủ có thể vừa chuyển sang HIS khác, hoặc liên kết đã bỏ ở nơi khác.
  const queryClient = useQueryClient()
  const reload = () => void queryClient.invalidateQueries({ queryKey: emrKeys.all })

  return (
    <>
      <PageHeader title="Nơi lưu trên HIS" />
      <Typography.Paragraph type="secondary">
        Chọn cho từng mẫu phiếu: PDF đã ký mang loại tài liệu nào, nằm trong nhóm hồ sơ nào và ở vị trí nào trên cây bệnh án của HIS. Giấy cam
        kết nhập viện nằm ở nhánh nội trú; phiếu đăng ký khám và phiếu nhận định nằm ở nhánh ngoại trú. Phiếu đã lên HIS rồi không bị chuyển
        chỗ khi đổi nơi lưu.
      </Typography.Paragraph>
      <Flex vertical gap={16}>
        <Card title="1. Xác thực với HIS" loading={account.isPending}>
          {account.isError && <Alert type="error" showIcon title={errorMessage(account.error)} />}
          {account.data?.target && (
            <>
              <EmrTargetBanner target={account.data.target} />
              <HisAccountLinkStatus account={account.data} />
            </>
          )}
          {account.data && !account.data.target && (
            <Alert type="warning" showIcon title="Máy chủ chưa cấu hình nối HIS để đẩy PDF. Liên hệ phòng CNTT." />
          )}
        </Card>
        <Card title="2. Lấy danh mục từ HIS">
          {!linked ? (
            <Typography.Text type="secondary">Xác thực với HIS xong thì loại tài liệu và cây bệnh án tự tải về.</Typography.Text>
          ) : catalog.isError ? (
            <Alert
              type="error"
              showIcon
              title={errorMessage(catalog.error)}
              action={
                <Button size="small" loading={catalog.isFetching} onClick={reload}>
                  Thử lại
                </Button>
              }
            />
          ) : ready ? (
            <CatalogSummary catalog={ready} loadedAt={catalog.dataUpdatedAt} loading={catalog.isFetching} onReload={reload} />
          ) : (
            <Space>
              <Spin size="small" />
              Đang lấy danh mục từ HIS…
            </Space>
          )}
        </Card>
        <Card title="3. Chọn nơi lưu cho từng mẫu phiếu">
          <PlacesTable catalog={ready} />
        </Card>
      </Flex>
    </>
  )
}

function CatalogSummary({
  catalog,
  loadedAt,
  loading,
  onReload,
}: {
  catalog: EmrCatalog
  loadedAt: number
  loading: boolean
  onReload: () => void
}) {
  const [outpatient, inpatient] = [false, true].map(
    (branch) => positionsIn(folderTree(catalog.folders.filter((folder) => folder.inpatient === branch)).roots).length,
  )
  const empty = [
    catalog.documentTypes.length === 0 && 'loại tài liệu',
    outpatient === 0 && 'vị trí ngoại trú',
    inpatient === 0 && !catalog.inpatientProblem && 'vị trí nội trú',
  ].filter(Boolean)
  return (
    <>
      {empty.length > 0 && (
        <Alert
          type="warning"
          showIcon
          title={`Chưa lấy được ${empty.join(', ')} nào từ HIS. Báo Phòng CNTT xem danh mục trên HIS và câu truy vấn trên máy chủ, rồi bấm Lấy lại.`}
          style={{ marginBottom: 16 }}
        />
      )}
      {catalog.inpatientProblem && (
        <Alert
          type="warning"
          showIcon
          title={`Chưa lấy được vị trí nội trú (${catalog.inpatientProblem}). Báo Phòng CNTT.`}
          description="Giấy cam kết nhập viện chưa chọn được nơi lưu. Mẫu ở ngoại trú vẫn chọn và gửi như thường."
          style={{ marginBottom: 16 }}
        />
      )}
      <Flex gap={8} wrap align="center">
        <Typography.Text>
          Đã lấy <Typography.Text strong>{catalog.documentTypes.length}</Typography.Text> loại tài liệu,{' '}
          <Typography.Text strong>{outpatient}</Typography.Text> vị trí ngoại trú và <Typography.Text strong>{inpatient}</Typography.Text> vị
          trí nội trú trên cây bệnh án
          <Typography.Text type="secondary"> (lúc {dayjs(loadedAt).format('HH:mm')})</Typography.Text>
        </Typography.Text>
        <Button size="small" loading={loading} onClick={onReload}>
          Lấy lại
        </Button>
      </Flex>
    </>
  )
}

/** Mọi mẫu phiếu và nơi lưu đã chọn; chọn, đổi được khi đã lấy danh mục từ HIS. */
function PlacesTable({ catalog }: { catalog: EmrCatalog | undefined }) {
  const places = useEmrPlaces()
  // Giữ danh mục lúc mở hộp: đang chọn mà danh mục tải lại bị lỗi thì hộp vẫn còn.
  const [editing, setEditing] = useState<{ row: EmrTemplatePlace; catalog: EmrCatalog } | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const clear = useMutation({
    mutationFn: (row: EmrTemplatePlace) => emrApi.clearPlace(row.kind, row.templateCode),
    onSuccess: async () => {
      // Danh sách ở trang Đẩy lên HIS ghi mẫu nào chưa chọn nơi lưu.
      void queryClient.invalidateQueries({ queryKey: emrKeys.forms })
      await queryClient.invalidateQueries({ queryKey: emrKeys.places })
      message.success('Đã bỏ nơi lưu trên HIS.')
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const missing = places.data?.filter((row) => row.isActive && (!row.place || misplaced(row))).length ?? 0
  const tree = catalog && folderTree(catalog.folders)
  const folders = tree?.nodes
  const gone = <Tag color="red">Không còn trên HIS, chọn lại</Tag>
  // Chưa đọc được cây nội trú thì chưa biết vị trí đó còn hay không.
  const folderGone = ({ folderId, folderInpatient }: EmrPlace) =>
    folders && !folders.has(folderId) && !(folderInpatient && catalog?.inpatientProblem)
  // Thư mục gốc có thư mục con chỉ là nhóm hồ sơ (quyết định 207): nơi chọn từ trước ở đó thì phiếu vẫn vào đó cho tới khi chọn lại.
  const groupOnly = ({ folderId }: EmrPlace) => tree?.nodes.has(folderId) && !groupOf(tree.roots, folderId)
  // Câu lấy cây vừa sửa nên vị trí đã chọn nay thuộc nhánh kia: máy chủ vẫn ghi theo nhánh lúc chọn cho tới khi chọn lại.
  const branchChanged = ({ folderId, folderInpatient }: EmrPlace) =>
    catalog?.folders.some((folder) => folder.id === folderId && folder.inpatient !== folderInpatient)

  const columns: TableColumnsType<EmrTemplatePlace> = [
    {
      title: 'Mẫu phiếu',
      key: 'template',
      render: (_, row) => (
        <Space orientation="vertical" size={0}>
          <span>
            <Typography.Text strong>{row.templateCode}</Typography.Text> – {row.templateName}
          </span>
          {!row.isActive && <Tag>Ngừng sử dụng</Tag>}
        </Space>
      ),
    },
    {
      title: 'Loại tài liệu',
      key: 'documentType',
      width: 220,
      render: (_, { place }) =>
        place ? (
          <Space orientation="vertical" size={0}>
            {`${place.documentTypeCode} – ${place.documentTypeName}`}
            {catalog && !catalog.documentTypes.some((d) => d.id === place.documentTypeId) && gone}
          </Space>
        ) : (
          <Tag color="orange">Chưa chọn</Tag>
        ),
    },
    {
      title: 'Vị trí trên cây bệnh án',
      key: 'folder',
      width: 240,
      render: (_, row) =>
        row.place ? (
          <Space orientation="vertical" size={0}>
            {folders?.get(row.place.folderId)?.value ?? `${branchName(row.place.folderInpatient)} › ${row.place.folderName}`}
            {branchChanged(row.place) ? (
              <Tag color="red">HIS đã đổi nhánh của vị trí này, chọn lại</Tag>
            ) : misplaced(row) ? (
              <Tag color="red">Phải nằm ở {branchName(!row.place.folderInpatient).toLowerCase()}, chọn lại</Tag>
            ) : groupOnly(row.place) ? (
              <Tag color="red">Chỉ là nhóm hồ sơ, chọn vị trí bên trong</Tag>
            ) : (
              folderGone(row.place) && gone
            )}
          </Space>
        ) : (
          '—'
        ),
    },
    { title: 'Cập nhật', key: 'updated', width: 130, render: (_, row) => (row.place ? formatDateTime(row.place.updatedAtUtc) : '—') },
    {
      title: '',
      key: 'actions',
      width: 150,
      render: (_, row) => (
        <Flex gap={8}>
          <Button
            size="small"
            aria-label={`Chọn nơi lưu của mẫu ${row.templateCode}`}
            disabled={!catalog}
            onClick={() => catalog && setEditing({ row, catalog })}
          >
            {row.place ? 'Đổi' : 'Chọn nơi lưu'}
          </Button>
          {row.place && (
            <Popconfirm
              title={`Bỏ nơi lưu của mẫu ${row.templateCode}?`}
              description="Phiếu của mẫu này không đẩy lên HIS được cho tới khi chọn lại."
              okText="Bỏ"
              cancelText="Không"
              onConfirm={() => clear.mutate(row)}
            >
              <Button size="small" danger aria-label={`Bỏ nơi lưu của mẫu ${row.templateCode}`}>
                Bỏ
              </Button>
            </Popconfirm>
          )}
        </Flex>
      ),
    },
  ]

  return (
    <>
      {places.isError && <Alert type="error" showIcon title={errorMessage(places.error)} style={{ marginBottom: 16 }} />}
      {!catalog && (
        <Typography.Paragraph type="secondary">Lấy được danh mục ở bước 2 rồi mới chọn, đổi được nơi lưu.</Typography.Paragraph>
      )}
      {missing > 0 && (
        <Alert
          type="warning"
          showIcon
          title={`${missing} mẫu đang dùng chưa có nơi lưu dùng được: phiếu của các mẫu này chưa đẩy lên HIS được.`}
          style={{ marginBottom: 16 }}
        />
      )}
      <Table<EmrTemplatePlace>
        rowKey={(row) => `${row.kind}:${row.templateCode}`}
        columns={columns}
        dataSource={places.data}
        loading={places.isPending}
        pagination={false}
        // Vừa màn hình 1366 có menu: nút ở cột cuối không bị khuất.
        scroll={{ x: 960 }}
      />
      {editing && <PlaceModal {...editing} onClose={() => setEditing(null)} />}
    </>
  )
}

function PlaceModal({ row, catalog, onClose }: { row: EmrTemplatePlace; catalog: EmrCatalog; onClose: () => void }) {
  const [form] = Form.useForm<PlaceValues>()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const folders = catalog.folders.filter((folder) => allows(row, folder.inpatient))
  const { roots, nodes } = folderTree(folders)
  const byType = groupsByType(roots, catalog.documentTypes.map((d) => d.id))
  const treeGroups = folderGroups(roots)
  const hasGroups = byType !== undefined || treeGroups.length > 0
  /** Nhóm hồ sơ để chọn khi đã chọn loại tài liệu này. */
  const groupsIn = (typeId: string | undefined) => (byType ? (byType.get(typeId ?? '') ?? []) : treeGroups)
  const tree = row.inpatient === null ? 'cây bệnh án' : `cây bệnh án ${branchName(row.inpatient).toLowerCase()}`
  const choicesIn = (groupId: string | undefined) => (!hasGroups ? roots : groupId ? foldersOf(nodes.get(groupId)!) : [])
  /** Vị trí đang chọn nếu nằm trong nhóm này, không thì vị trí duy nhất của nhóm; còn lại để trống cho người dùng chọn. */
  const folderIn = (groupId: string | undefined, current: string | undefined) => {
    const choices = nodesIn(choicesIn(groupId))
    return (choices.find((folder) => folder.id === current) ?? onlyOne(choices))?.id
  }
  // Nơi đã chọn từ trước, nếu HIS còn; HIS chỉ có một loại tài liệu, một nhóm thì điền sẵn.
  const savedFolder = row.place?.folderId
  const types = catalog.documentTypes.filter((d) => !byType || byType.has(d.id))
  const firstType = (types.find((d) => d.id === row.place?.documentTypeId) ?? onlyOne(types))?.id
  const savedGroup = savedFolder && (byType ? groupsIn(firstType).find((group) => groupOf([group], savedFolder)) : groupOf(roots, savedFolder))
  const firstGroup = (savedGroup || onlyOne(groupsIn(firstType)))?.id
  const initialValues = { documentTypeId: firstType, groupId: firstGroup, folderId: folderIn(firstGroup, savedFolder) }
  const { documentTypeId, groupId, folderId } = { ...initialValues, ...Form.useWatch((values: Partial<PlaceValues>) => values, form) }
  const groups = groupsIn(documentTypeId)
  const needsType = byType !== undefined && !documentTypeId
  const needsGroup = hasGroups && !groupId
  // Lỗi đứng yên trong hộp cho tới lần lưu sau: câu báo có lý do để đọc hoặc chép gửi phòng CNTT.
  const [problem, setProblem] = useState<string | null>(null)
  const save = useMutation({
    mutationFn: ({ documentTypeId, folderId }: PlaceValues) =>
      emrApi.setPlace({ kind: row.kind, templateCode: row.templateCode, documentTypeId, folderId }),
    onMutate: () => setProblem(null),
    onSuccess: async () => {
      void queryClient.invalidateQueries({ queryKey: emrKeys.forms })
      await queryClient.invalidateQueries({ queryKey: emrKeys.places })
      message.success(`Đã lưu nơi lưu của mẫu ${row.templateCode}.`)
      onClose()
    },
    onError: (error) => {
      if (applyServerFieldErrors(form, error)) {
        // Loại tài liệu, vị trí vừa chọn không còn trên HIS: danh mục đang hiện đã cũ.
        void queryClient.invalidateQueries({ queryKey: emrKeys.catalog })
      } else {
        setProblem(errorMessage(error))
      }
    },
  })

  return (
    <Modal
      open
      title={`Nơi lưu trên HIS: ${row.templateCode}`}
      okText="Lưu"
      cancelText="Hủy"
      onOk={() => form.submit()}
      onCancel={onClose}
      confirmLoading={save.isPending}
    >
      <Typography.Paragraph>{row.templateName}</Typography.Paragraph>
      {folders.length === 0 && (
        <Alert type="warning" showIcon title={`Chưa lấy được vị trí nào trên ${tree} từ HIS. Xem lý do ở bước 2.`} style={{ marginBottom: 16 }} />
      )}
      {folders.length > 0 && row.place?.folderInpatient && catalog.inpatientProblem && (
        <Alert
          type="warning"
          showIcon
          title="Chưa lấy được vị trí nội trú nên vị trí đang dùng không có trong danh sách. Xem lý do ở bước 2."
          style={{ marginBottom: 16 }}
        />
      )}
      {problem && <Alert type="error" showIcon title={problem} style={{ marginBottom: 16 }} />}
      <Form<PlaceValues>
        form={form}
        layout="vertical"
        onFinish={(values) => save.mutate(values)}
        initialValues={initialValues}
      >
        <Form.Item label="Loại tài liệu" name="documentTypeId" rules={[{ required: true, message: 'Vui lòng chọn loại tài liệu.' }]}>
          <Select
            showSearch
            optionFilterProp="label"
            placeholder="Chọn loại tài liệu"
            options={catalog.documentTypes.map((d) => {
              const label = `${d.code} – ${d.name}`
              return types.includes(d) ? { value: d.id, label } : { value: d.id, label: `${label} (không có vị trí cho mẫu này)`, disabled: true }
            })}
            onChange={(id: string) => {
              if (byType) {
                // Nhóm và vị trí đang chọn nằm trong loại trước.
                const group = onlyOne(groupsIn(id))?.id
                form.setFieldsValue({ groupId: group, folderId: folderIn(group, undefined) })
              }
            }}
          />
        </Form.Item>
        {hasGroups && (
          <Form.Item label="Nhóm hồ sơ" name="groupId" rules={[{ required: true, message: 'Vui lòng chọn nhóm hồ sơ.' }]}>
            <TreeSelect
              showSearch={{ treeNodeFilterProp: 'title' }}
              treeDefaultExpandedKeys={nodesIn(groups).map((group) => group.id)}
              treeLine={!byType}
              fieldNames={{ value: 'id' }}
              placeholder={needsType ? 'Chọn loại tài liệu trước' : 'Chọn nhóm hồ sơ'}
              disabled={needsType}
              // Nhóm của một loại chỉ là các thư mục ngay dưới loại đó; cấp sâu hơn nằm ở ô vị trí.
              treeData={byType ? groups.map((group) => ({ ...group, children: [] })) : groups}
              onChange={(id: string) => form.setFieldValue('folderId', folderIn(id, form.getFieldValue('folderId')))}
            />
          </Form.Item>
        )}
        <Form.Item
          label={`Vị trí trên ${tree}`}
          name="folderId"
          rules={[{ required: true, message: `Vui lòng chọn vị trí trên ${tree}.` }]}
          // Ô chỉ đủ chỗ cho tên thư mục; cả đường trên cây ghi ở dòng dưới để kiểm tra trước khi lưu.
          extra={folderId && nodes.get(folderId)?.value}
        >
          <TreeSelect
            // Các nhánh đang mở chỉ đặt được lúc dựng ô: đổi nhóm là cây khác nên dựng lại.
            key={groupId}
            showSearch={{ treeNodeFilterProp: 'title' }}
            // Ghi rõ các nhánh đang mở: treeDefaultExpandAll thì tìm xong một lần là cây thu lại.
            treeDefaultExpandedKeys={[...nodes.keys()]}
            treeLine
            fieldNames={{ value: 'id' }}
            placeholder={needsGroup ? 'Chọn nhóm hồ sơ trước' : 'Chọn vị trí'}
            disabled={needsGroup}
            treeData={choicesIn(groupId)}
          />
        </Form.Item>
      </Form>
    </Modal>
  )
}
