import { LeftOutlined, RightOutlined, SearchOutlined } from '@ant-design/icons'
import { Alert, Card, Col, Empty, Grid, Input, Row, Typography } from 'antd'
import { useDeferredValue, useEffect, useMemo, useRef, useState, type CSSProperties } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router'
import { markdown } from 'virtual:user-guide'
import { BORDER, SELECTED_BG, SELECTED_TEXT, TEXT_SECONDARY } from '../../app/theme'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { GuideBlocks } from './GuideContent'
import {
  INTRO_SECTION_ID,
  locate,
  parseGuide,
  searchGuide,
  topicKey,
  type Guide,
  type GuideSearchHit,
  type GuideSection,
} from './guideParser'
import { permittedGuide } from './helpAccess'
import { helpUrl } from './helpTopics'

/** Số kết quả tìm kiếm hiện tối đa. */
const SEARCH_LIMIT = 30

/** Mục lục bám dưới thanh trên (cao 56 px) khi cuộn trên máy tính. */
const STICKY_TOP = 72

/** Khóa của phần trong địa chỉ: số phần; phần giới thiệu không có số thì dùng id. */
const sectionKey = (section: GuideSection) => section.number ?? section.id

const numbered = (item: { number?: string; title: string }) => (item.number ? `${item.number}. ${item.title}` : item.title)

/** Cuộn tới phần tử (môi trường test không có scrollIntoView). */
function scrollToElement(element: Element | null) {
  if (element && typeof element.scrollIntoView === 'function') {
    element.scrollIntoView({ block: 'start' })
  }
}

/** Người dùng tự cuộn, bấm, gõ phím: không tự cuộn nữa. */
const USER_SCROLL_EVENTS = ['wheel', 'touchstart', 'keydown', 'mousedown'] as const

/**
 * Cuộn tới phần tử. Mở trang lần đầu thì font chữ của phần mềm thường tải xong sau khi đã cuộn, chữ phía trên đổi cỡ một chút làm
 * mục cần xem trôi lên dưới thanh trên: cuộn lại một lần khi font tải xong, trừ khi người dùng đã tự cuộn hoặc đã chuyển mục khác.
 */
function scrollIntoPlace(element: Element, stillWanted: () => boolean) {
  scrollToElement(element)
  if (!('fonts' in document)) {
    return
  }
  let userMoved = false
  const onUser = () => {
    userMoved = true
  }
  USER_SCROLL_EVENTS.forEach((name) => window.addEventListener(name, onUser, { passive: true }))
  void document.fonts.ready.then(() => {
    USER_SCROLL_EVENTS.forEach((name) => window.removeEventListener(name, onUser))
    if (!userMoved && stillWanted() && element.isConnected) {
      scrollToElement(element)
    }
  })
}

/** Phần nội dung nằm khuất dưới (điện thoại: mục lục ở trên nội dung). */
const isFarBelow = (element: Element | null) => element !== null && element.getBoundingClientRect().top > window.innerHeight * 0.6

function tocLinkStyle(active: boolean, nested = false): CSSProperties {
  return {
    display: 'block',
    padding: nested ? '4px 8px 4px 22px' : '6px 8px',
    borderRadius: 6,
    lineHeight: 1.45,
    fontSize: nested ? 13 : 14,
    color: active ? SELECTED_TEXT : 'inherit',
    background: active ? SELECTED_BG : undefined,
  }
}

const listStyle: CSSProperties = { listStyle: 'none', margin: 0, padding: 0 }

/** Mục lục: các phần của hướng dẫn; phần đang xem mở các mục con. */
function GuideToc({ guide, sectionId, headingId }: { guide: Guide; sectionId: string; headingId?: string }) {
  // Tiêu đề con (####) không có trong mục lục: tô mục chứa nó.
  const at = guide.headings.findIndex((h) => h.id === headingId)
  const activeId = guide.headings.slice(0, at + 1).findLast((h) => h.level <= 3)?.id
  return (
    <nav aria-label="Mục lục hướng dẫn">
      <ul style={listStyle}>
        {guide.sections.map((section) => {
          const current = section.id === sectionId
          const children = current ? guide.headings.filter((h) => h.sectionId === section.id && h.id !== section.id && h.level <= 3) : []
          return (
            <li key={section.id}>
              <Link
                to={helpUrl(sectionKey(section))}
                aria-current={current ? 'page' : undefined}
                style={{ ...tocLinkStyle(current && !headingId), fontWeight: current ? 600 : undefined }}
              >
                {numbered(section)}
              </Link>
              {children.length > 0 && (
                <ul style={{ ...listStyle, margin: '2px 0 6px' }}>
                  {children.map((heading) => (
                    <li key={heading.id}>
                      <Link
                        to={helpUrl(topicKey(heading))}
                        aria-current={heading.id === activeId ? 'location' : undefined}
                        style={tocLinkStyle(heading.id === activeId, true)}
                      >
                        {numbered(heading)}
                      </Link>
                    </li>
                  ))}
                </ul>
              )}
            </li>
          )
        })}
      </ul>
    </nav>
  )
}

/** Kết quả tìm kiếm: mục khớp và đoạn trích quanh chỗ khớp. */
function SearchResults({ hits, headingId }: { hits: GuideSearchHit[]; headingId?: string }) {
  if (hits.length === 0) {
    return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Không thấy mục nào có các từ này. Thử từ khác ngắn hơn." />
  }
  return (
    <nav aria-label="Kết quả tìm trong hướng dẫn">
      <Typography.Paragraph type="secondary" style={{ margin: '0 8px 8px', fontSize: 13 }}>
        {hits.length < SEARCH_LIMIT ? `Thấy ${hits.length} mục.` : `Hiện ${SEARCH_LIMIT} mục đầu; thêm từ để tìm sát hơn.`}
      </Typography.Paragraph>
      <ul style={listStyle}>
        {hits.map(({ heading, snippet }) => (
          <li key={heading.id} style={{ marginBottom: 6 }}>
            <Link to={helpUrl(topicKey(heading))} style={{ ...tocLinkStyle(heading.id === headingId), fontWeight: 600 }}>
              {numbered(heading)}
              {snippet && <span style={{ display: 'block', marginTop: 2, fontSize: 13, fontWeight: 400, color: TEXT_SECONDARY }}>{snippet}</span>}
            </Link>
          </li>
        ))}
      </ul>
    </nav>
  )
}

const pagerStyle: CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  gap: 10,
  flex: '1 1 240px',
  maxWidth: 420,
  padding: '10px 14px',
  border: `1px solid ${BORDER}`,
  borderRadius: 8,
  color: 'inherit',
}

/** Nút sang phần trước, phần sau ở cuối phần đang xem. */
function SectionPager({ prev, next }: { prev?: GuideSection; next?: GuideSection }) {
  // Hướng dẫn chỉ có một phần (tài khoản đơn vị gửi mẫu): không có phần nào để sang.
  if (!prev && !next) {
    return null
  }
  return (
    <nav aria-label="Phần trước, phần sau" style={{ display: 'flex', flexWrap: 'wrap', gap: 12, marginTop: 24, paddingTop: 16, borderTop: `1px solid ${BORDER}` }}>
      {prev && (
        <Link to={helpUrl(sectionKey(prev))} style={pagerStyle}>
          <LeftOutlined aria-hidden />
          <span>
            <span style={{ display: 'block', fontSize: 12, color: TEXT_SECONDARY }}>Phần trước</span>
            {numbered(prev)}
          </span>
        </Link>
      )}
      {next && (
        <Link to={helpUrl(sectionKey(next))} style={{ ...pagerStyle, marginInlineStart: 'auto', justifyContent: 'flex-end', textAlign: 'right' }}>
          <span>
            <span style={{ display: 'block', fontSize: 12, color: TEXT_SECONDARY }}>Phần sau</span>
            {numbered(next)}
          </span>
          <RightOutlined aria-hidden />
        </Link>
      )}
    </nav>
  )
}

/**
 * Trang Hỗ trợ (quyết định 79): hướng dẫn sử dụng ngay trong phần mềm. Mục lục theo phần, tìm kiếm không cần gõ dấu, đọc từng phần,
 * sang phần trước/phần sau. Địa chỉ `?muc=8.5` mở đúng mục (nút **Hướng dẫn** trên thanh trên của mọi trang dùng địa chỉ này).
 * Quyết định 122: chỉ hiện phần, mục hướng dẫn của tính năng tài khoản được cấp quyền (helpAccess.ts).
 */
export function HelpPage() {
  const screens = Grid.useBreakpoint()
  // Màn hình rộng: mục lục một cột bên trái, bám khi cuộn. Điện thoại: mục lục ở trên, nội dung ở dưới.
  const wide = screens.lg === true
  // Quyết định 122: chỉ phần, mục của tính năng được cấp quyền. Tài khoản đơn vị gửi mẫu (người ngoài bệnh viện, quyết định 118)
  // chỉ đọc phần Gửi mẫu cận lâm sàng, các phần khác là quy trình nội bộ của bệnh viện.
  const { hasPermission } = useAuth()
  const full = useMemo(() => parseGuide(markdown), [])
  const guide = useMemo(() => permittedGuide(full, hasPermission), [full, hasPermission])
  const [params] = useSearchParams()
  // Mỗi lần bấm liên kết là một lượt mở, kể cả bấm lại mục đang mở.
  const { key: visit } = useLocation()
  const key = params.get('muc')
  const found = useMemo(() => locate(guide, key), [guide, key])
  // Mục có trong hướng dẫn nhưng của tính năng tài khoản chưa được cấp quyền.
  const forbidden = useMemo(() => key !== null && found === null && locate(full, key) !== null, [full, key, found])
  const [query, setQuery] = useState('')
  const searchText = useDeferredValue(query).trim()
  const hits = useMemo(() => searchGuide(guide, searchText, SEARCH_LIMIT), [guide, searchText])
  const contentRef = useRef<HTMLDivElement>(null)
  const lastVisit = useRef<string | undefined>(undefined)

  const index = Math.max(found ? guide.sections.findIndex((s) => s.id === found.sectionId) : 0, 0)
  const section: GuideSection | undefined = guide.sections[index]
  const headingId = found?.headingId

  // Mở một mục: cuộn tới tiêu đề của mục, hoặc lên đầu phần. Lần đầu mở trang chỉ cuộn khi có mục cần xem.
  useEffect(() => {
    if (lastVisit.current === visit) {
      return
    }
    const firstVisit = lastVisit.current === undefined
    lastVisit.current = visit
    const stillWanted = () => lastVisit.current === visit
    const heading = headingId ? document.getElementById(headingId) : null
    if (heading) {
      scrollIntoPlace(heading, stillWanted)
    } else if (contentRef.current && (!firstVisit || (key && isFarBelow(contentRef.current)))) {
      scrollIntoPlace(contentRef.current, stillWanted)
    }
  }, [visit, key, headingId])

  if (!section) {
    return (
      <>
        <PageHeader title="Hỗ trợ" />
        {full.sections.length === 0 ? (
          <Alert
            type="warning"
            showIcon
            title="Bản cài này chưa kèm hướng dẫn sử dụng"
            description="Báo phòng CNTT cài lại gói cài đầy đủ (gói cài có kèm hướng dẫn sử dụng và ảnh minh họa)."
          />
        ) : (
          <Alert
            type="info"
            showIcon
            title="Tài khoản của bạn chưa được cấp quyền dùng tính năng nào có hướng dẫn"
            description="Trang Hỗ trợ chỉ hiện hướng dẫn của các tính năng bạn được dùng. Nhờ quản trị hệ thống cấp quyền."
          />
        )}
      </>
    )
  }

  return (
    <>
      <PageHeader title="Hỗ trợ" />
      <Typography.Paragraph type="secondary">
        Hướng dẫn sử dụng các tính năng tài khoản của bạn được cấp quyền. Chọn phần ở mục lục hoặc gõ
        từ khóa vào ô tìm.
      </Typography.Paragraph>
      {forbidden && (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          title={`Bạn chưa được cấp quyền xem mục “${key}”`}
          description="Mục này hướng dẫn tính năng tài khoản của bạn chưa được cấp quyền dùng. Cần dùng tính năng này thì nhờ quản trị hệ thống cấp quyền."
        />
      )}
      {key && !found && !forbidden && (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={`Không thấy mục “${key}” trong hướng dẫn`}
          description="Hướng dẫn có thể đã đổi số mục. Chọn mục ở mục lục hoặc tìm theo từ khóa."
        />
      )}
      <Row gutter={[16, 16]}>
        <Col xs={24} lg={8} xl={7} style={wide ? { position: 'sticky', top: STICKY_TOP, alignSelf: 'flex-start' } : undefined}>
          <Card size="small" style={wide ? { maxHeight: `calc(100vh - ${STICKY_TOP + 16}px)`, overflowY: 'auto' } : undefined}>
            <Input
              allowClear
              prefix={<SearchOutlined aria-hidden />}
              placeholder="Tìm trong hướng dẫn (gõ không dấu cũng được)"
              aria-label="Tìm trong hướng dẫn"
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              style={{ marginBottom: 12 }}
            />
            {searchText ? <SearchResults hits={hits} headingId={headingId} /> : <GuideToc guide={guide} sectionId={section.id} headingId={headingId} />}
          </Card>
        </Col>
        <Col xs={24} lg={16} xl={17}>
          <div ref={contentRef} style={{ scrollMarginTop: STICKY_TOP }}>
            <Card>
              <article aria-label={numbered(section)}>
                {section.id === INTRO_SECTION_ID && (
                  <Typography.Title level={3} style={{ marginTop: 0 }}>
                    {guide.title || 'Hướng dẫn sử dụng'}
                  </Typography.Title>
                )}
                <GuideBlocks blocks={section.blocks} />
              </article>
              <SectionPager prev={guide.sections[index - 1]} next={guide.sections[index + 1]} />
            </Card>
          </div>
        </Col>
      </Row>
    </>
  )
}
