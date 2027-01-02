import { InputNumber, Tag, Tooltip, Typography, type InputNumberProps } from 'antd'
import {
  BASIS_LABELS,
  CLASSIFICATION_COLORS,
  CLASSIFICATION_LABELS,
  type AssetClassification,
  type DepreciationBasis,
  type DepreciationLine,
} from '../../api/equipmentDepreciation'

/** Ô nhập số tiền (đồng), có dấu chấm ngăn hàng nghìn. */
export function MoneyInput(props: InputNumberProps<number>) {
  return (
    <InputNumber<number>
      min={0}
      max={100_000_000_000}
      step={100_000}
      precision={0}
      style={{ width: '100%' }}
      suffix="đ"
      formatter={(value) => `${value ?? ''}`.replace(/\B(?=(\d{3})+(?!\d))/g, '.')}
      parser={(value) => (value ?? '').replace(/\./g, '') as unknown as number}
      {...props}
    />
  )
}

export function ClassificationTag({ value }: { value: AssetClassification }) {
  return <Tag color={CLASSIFICATION_COLORS[value]}>{CLASSIFICATION_LABELS[value]}</Tag>
}

const BASIS_COLORS: Partial<Record<DepreciationBasis, string>> = {
  Missing: 'error',
  FullyDepreciated: 'warning',
  Expired: 'warning',
  FinalYear: 'gold',
  Transition: 'cyan',
}

/** Cách tính của một dòng hao mòn; dòng thiếu thông tin ghi rõ thiếu gì. */
export function BasisText({ line }: { line: Pick<DepreciationLine, 'basis' | 'issue'> }) {
  if (line.basis === 'Missing') {
    return (
      <Tooltip title={line.issue}>
        <Tag color="error">{BASIS_LABELS.Missing}</Tag>
        <Typography.Text type="danger">{line.issue}</Typography.Text>
      </Tooltip>
    )
  }
  return line.basis === 'Rate' ? <>{BASIS_LABELS.Rate}</> : <Tag color={BASIS_COLORS[line.basis]}>{BASIS_LABELS[line.basis]}</Tag>
}

/** Loại tài sản cố định trong bảng: mã (nếu có) và tên; tên dài thì cắt bớt, rê chuột xem đủ. */
export function CategoryCell({ code, name }: { code?: string | null; name: string | null }) {
  if (!name) return <Typography.Text type="secondary">Chưa gắn</Typography.Text>
  const text = code ? `${code} · ${name}` : name
  return (
    <Typography.Text style={{ maxWidth: 250 }} ellipsis={{ tooltip: text }}>
      {text}
    </Typography.Text>
  )
}
