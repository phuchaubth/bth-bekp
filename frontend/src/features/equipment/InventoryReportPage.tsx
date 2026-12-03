import { ArrowLeftOutlined, PrinterOutlined } from '@ant-design/icons'
import { Alert, Button, Flex, Spin, Typography } from 'antd'
import { useNavigate, useParams } from 'react-router'
import { INVENTORY_CONDITION_LABELS, INVENTORY_RESULT_LABELS, useInventory, type InventoryLine } from '../../api/equipmentInventory'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import './equipment.css'

/** Nhóm dòng theo khoa trên sổ; tài sản thừa (ngoài danh sách) để riêng ở cuối. */
function groups(lines: InventoryLine[]): { title: string; lines: InventoryLine[] }[] {
  const listed = new Map<string, InventoryLine[]>()
  for (const line of lines.filter((l) => l.listed)) {
    const key = line.bookDepartmentName ?? '—'
    listed.set(key, [...(listed.get(key) ?? []), line])
  }
  const result = [...listed.entries()]
    .sort(([a], [b]) => a.localeCompare(b, 'vi'))
    .map(([title, items]) => ({ title, lines: items }))
  const extra = lines.filter((l) => !l.listed)
  return extra.length > 0 ? [...result, { title: 'Tài sản thừa (ngoài danh sách của đợt)', lines: extra }] : result
}

/**
 * Biên bản kiểm kê thiết bị CNTT (quyết định 70, phần 70c): trang riêng không có menu, khổ A4 dọc. Tổng hợp kết quả, danh sách từng
 * tài sản theo khoa trên sổ, tài sản thừa, chỗ ký của đại diện khoa, tổ kiểm kê, Phòng CNTT.
 */
export function InventoryReportPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const audit = useInventory(id)
  const data = audit.data

  return (
    <div className="inventory-report-page">
      <Flex className="asset-labels-toolbar" gap={12} wrap align="center" style={{ marginBottom: 16 }}>
        <Button icon={<ArrowLeftOutlined />} onClick={() => void navigate(-1)}>
          Quay lại
        </Button>
        <Button type="primary" icon={<PrinterOutlined />} disabled={!data} onClick={() => window.print()}>
          In biên bản
        </Button>
        <Typography.Text type="secondary">Khổ A4 dọc. Đại diện khoa, tổ kiểm kê, phòng quản lý thiết bị ký sau khi in.</Typography.Text>
      </Flex>
      {audit.isError ? (
        <Alert className="asset-labels-toolbar" type="error" showIcon title={errorMessage(audit.error)} />
      ) : !data ? (
        <Spin style={{ display: 'block', padding: 48 }} />
      ) : (
        <article className="inventory-report">
          <h1>BIÊN BẢN KIỂM KÊ THIẾT BỊ CÔNG NGHỆ THÔNG TIN</h1>
          <p className="inventory-report-center">{data.name}</p>
          <p>
            <strong>Phạm vi:</strong> {data.scopeLabel}
          </p>
          <p>
            <strong>Lập đợt:</strong> {`${formatDateTime(data.createdAtUtc)}, ${data.createdByName}`}
            {data.closedAtUtc ? (
              <>
                {' · '}
                <strong>Khóa sổ:</strong> {`${formatDateTime(data.closedAtUtc)}, ${data.closedByName}`}
              </>
            ) : null}
          </p>
          {data.note ? (
            <p>
              <strong>Ghi chú:</strong> {data.note}
            </p>
          ) : null}
          {data.status === 'Open' ? <p className="inventory-report-warning">Đợt chưa khóa sổ: số liệu tạm tính, tài sản chưa kiểm chưa tính là thiếu.</p> : null}
          <table className="inventory-report-table" aria-label="Tổng hợp">
            <tbody>
              <tr>
                <th>Trên sổ</th>
                <th>Đã kiểm</th>
                <th>Khớp</th>
                <th>Sai vị trí</th>
                <th>Sai tình trạng</th>
                <th>{data.status === 'Open' ? 'Chưa kiểm' : 'Thiếu'}</th>
                <th>Thừa</th>
                <th>Cần in lại tem</th>
              </tr>
              <tr>
                <td>{data.lines.filter((l) => l.listed).length}</td>
                <td>{data.lines.filter((l) => l.listed && l.found).length}</td>
                <td>{data.results.Matched}</td>
                <td>{data.results.WrongLocation}</td>
                <td>{data.results.WrongCondition}</td>
                <td>{data.status === 'Open' ? data.results.Pending : data.results.Missing}</td>
                <td>{data.results.Extra}</td>
                <td>{data.needsRelabel}</td>
              </tr>
            </tbody>
          </table>
          {groups(data.lines).map((group) => (
            <section key={group.title}>
              <h2>{group.title}</h2>
              <table className="inventory-report-table">
                <thead>
                  <tr>
                    <th>STT</th>
                    <th>Mã</th>
                    <th>Tên tài sản</th>
                    <th>Vị trí trên sổ</th>
                    <th>Nơi thấy</th>
                    <th>Tình trạng</th>
                    <th>Kết quả</th>
                    <th>Ghi chú</th>
                  </tr>
                </thead>
                <tbody>
                  {group.lines.map((line, index) => (
                    <tr key={line.id}>
                      <td>{index + 1}</td>
                      <td>{line.code ?? '—'}</td>
                      <td>{line.name}</td>
                      <td>{line.bookLocation ?? '—'}</td>
                      <td>{line.foundDepartmentName ?? '—'}</td>
                      <td>{line.condition ? INVENTORY_CONDITION_LABELS[line.condition] : '—'}</td>
                      <td>{INVENTORY_RESULT_LABELS[line.result]}</td>
                      <td>{[line.needsRelabel ? 'Cần in lại tem' : null, line.note].filter(Boolean).join('; ')}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </section>
          ))}
          <div className="inventory-report-signatures">
            {['Đại diện khoa', 'Tổ kiểm kê', 'Phòng Công nghệ thông tin'].map((role) => (
              <div key={role}>
                <strong>{role}</strong>
                <div>(Ký, ghi rõ họ tên)</div>
              </div>
            ))}
          </div>
        </article>
      )}
    </div>
  )
}
