import { Alert, Statistic, Typography } from 'antd'
import { Link } from 'react-router'
import { ATTENTION_COLOR } from './dashboardColors'
import type { Figure } from './figures'

/** Các số liệu của một chức năng; lỗi của chức năng nào chỉ hiện ở thẻ của chức năng đó. */
export function OverviewFigures({ items, note }: { items: Figure[]; note?: string }) {
  const errors = [...new Set(items.flatMap((item) => (item.error ? [item.error] : [])))]
  return (
    <>
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(94px, 1fr))', gap: '12px 14px' }}>
        {items.map((item) => (
          <Statistic
            key={item.label}
            title={item.label}
            value={0}
            formatter={() =>
              item.to ? (
                <Link to={item.to} aria-label={`${item.label}: ${item.value}`} style={item.attention ? { color: 'inherit' } : undefined}>
                  {item.value}
                </Link>
              ) : (
                item.value
              )
            }
            loading={item.loading}
            // Tên dài xuống hai dòng: con số vẫn thẳng hàng với các số bên cạnh.
            style={{ display: 'flex', flexDirection: 'column', justifyContent: 'space-between' }}
            styles={{ content: { fontSize: 24, fontWeight: 600, color: item.attention ? ATTENTION_COLOR : undefined } }}
          />
        ))}
      </div>
      {note && (
        <Typography.Text type="secondary" style={{ display: 'block', marginTop: 8, fontSize: 12 }}>
          {note}
        </Typography.Text>
      )}
      {errors.map((error) => (
        <Alert key={error} type="error" showIcon title={error} style={{ marginTop: 12 }} />
      ))}
    </>
  )
}
