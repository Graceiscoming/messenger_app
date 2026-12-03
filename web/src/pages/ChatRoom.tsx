// ============================================================================
// pages/ChatRoom.tsx — หน้าห้องแชทหลัก (รองรับทั้ง 1:1 และกลุ่ม)
// ฟีเจอร์หลักในหน้านี้:
//  - โหลดประวัติข้อความแบบ infinite scroll (เลื่อนขึ้นสุด → fetchNextPage ด้วย cursor beforeId พร้อมคงตำแหน่งสกรอลล์)
//  - ส่งสัญญาณ "อ่านแล้ว" (markRead) อัตโนมัติเมื่อหน้าต่างเปิดอยู่และมีข้อความใหม่
//  - ค้นหาข้อความในห้องแบบ debounce 300ms + กดผลลัพธ์หรือแถบปักหมุดเพื่อกระโดดไปหาข้อความ (โหลดหน้าเก่าเพิ่มได้สูงสุด 40 หน้า)
//  - แสดงสถานะกำลังพิมพ์ (typing), Reply, Reaction, ปักหมุด, Unsend, ดูข้อมูลกลุ่ม และดูรูปขยาย (lightbox)
// ============================================================================
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { errorMessage } from '../api/client'
import { conversationsApi, messagesApi } from '../api/endpoints'
import Avatar from '../components/Avatar'
import Composer from '../components/Composer'
import GroupInfoDialog from '../components/GroupInfoDialog'
import { BackIcon, ChatIcon, CloseIcon, InfoIcon, PinIcon, SearchIcon } from '../components/icons'
import MessageBubble from '../components/MessageBubble'
import { EmptyState, MessagesSkeleton } from '../components/Skeletons'
import { patchConversation, patchMessage, upsertConversation, useConversation, useFriends, useMessages } from '../hooks/queries'
import { useT } from '../i18n'
import { activeConversation } from '../store/activeConversation'
import { useMe } from '../store/authContext'
import { useOpenProfile } from '../store/profileViewer'
import { useTypingUsers } from '../store/typing'
import type { MessageDto } from '../types/api'
import { convAvatar, convTitle, formatDay, formatTime, otherMember, parseDate, sameDay } from '../utils/format'
import { useNames } from '../store/nicknames'

const GROUP_GAP_MS = 5 * 60_000
const SEARCH_DEBOUNCE_MS = 300
const HIGHLIGHT_MS = 2500
/** Older pages loaded at most while jumping to a search result / the pinned message. */
const MAX_JUMP_PAGES = 40

/** Wraps case-insensitive matches of q in <mark>. */
function Highlighted({ text, q }: { text: string; q: string }) {
  const needle = q.trim().toLowerCase()
  if (!needle) return <>{text}</>
  const parts: ReactNode[] = []
  const lower = text.toLowerCase()
  let from = 0
  for (let i = lower.indexOf(needle); i >= 0; i = lower.indexOf(needle, from)) {
    if (i > from) parts.push(text.slice(from, i))
    parts.push(<mark key={i}>{text.slice(i, i + needle.length)}</mark>)
    from = i + needle.length
  }
  parts.push(text.slice(from))
  return <>{parts}</>
}

export default function ChatRoom() {
  const { id = '' } = useParams()
  return <ChatRoomInner key={id} id={id} />
}

function ChatRoomInner({ id }: { id: string }) {
  const { t } = useT()
  const me = useMe()
  const qc = useQueryClient()
  const navigate = useNavigate()
  const conv = useConversation(id)
  const { data: friends } = useFriends()
  const msgs = useMessages(id)
  const typingIds = useTypingUsers(id)
  const openProfile = useOpenProfile()
  const name = useNames()

  const [visible, setVisible] = useState(document.visibilityState === 'visible')
  const [menuFor, setMenuFor] = useState<number | null>(null)
  const [reply, setReply] = useState<MessageDto | null>(null)
  const [forbidden, setForbidden] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [showInfo, setShowInfo] = useState(false)
  const [lightbox, setLightbox] = useState<string | null>(null)
  const [searchOpen, setSearchOpen] = useState(false)
  const [query, setQuery] = useState('')
  // Results remember which query produced them, so "searching" is derived instead of stored.
  const [found, setFound] = useState<{ q: string; items: MessageDto[] } | null>(null)
  const [highlight, setHighlight] = useState<number | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  // Messages with an id above this arrived after the room finished loading -> animate them in.
  const [baseline, setBaseline] = useState<number | null>(null)

  const scrollRef = useRef<HTMLDivElement>(null)
  const stick = useRef(true)
  const anchor = useRef<{ height: number; top: number } | null>(null)
  const lastMarked = useRef(0)

  // newest -> oldest pages flattened, then reversed for display
  const messages = useMemo(() => (msgs.data?.pages.flat() ?? []).slice().reverse(), [msgs.data])
  const newest = messages[messages.length - 1]
  if (baseline === null && msgs.isSuccess) setBaseline(newest?.id ?? 0)

  useEffect(() => {
    activeConversation.set(id)
    return () => activeConversation.set(null)
  }, [id])

  useEffect(() => {
    const on = () => setVisible(document.visibilityState === 'visible')
    document.addEventListener('visibilitychange', on)
    return () => document.removeEventListener('visibilitychange', on)
  }, [])

  // Mark read when the newest message is on screen.
  const unread = conv.data?.unreadCount ?? 0
  useEffect(() => {
    if (!newest || !visible || newest.id <= lastMarked.current) return
    if (newest.sender.id === me.id && unread === 0) { lastMarked.current = newest.id; return }
    lastMarked.current = newest.id
    patchConversation(qc, id, (c) => ({
      ...c,
      unreadCount: 0,
      members: c.members.map((m) => (m.user.id === me.id ? { ...m, lastReadMessageId: newest.id } : m)),
    }))
    conversationsApi.markRead(id, newest.id).catch(() => { lastMarked.current = 0 })
  }, [newest, visible, unread, id, me.id, qc])

  // Debounced search; stale responses are ignored.
  const q = query.trim()
  const results = found && found.q === q ? found.items : null
  const searching = !!q && results === null
  useEffect(() => {
    if (!searchOpen || !q) return
    let stale = false
    const timer = setTimeout(() => {
      messagesApi.search(id, q)
        .then((items) => { if (!stale) setFound({ q, items }) })
        .catch((err) => { if (!stale) { setFound({ q, items: [] }); setError(errorMessage(err)) } })
    }, SEARCH_DEBOUNCE_MS)
    return () => { stale = true; clearTimeout(timer) }
  }, [q, searchOpen, id])

  useEffect(() => {
    if (highlight === null) return
    const timer = setTimeout(() => setHighlight(null), HIGHLIGHT_MS)
    return () => clearTimeout(timer)
  }, [highlight])

  const scrollBottom = useCallback(() => {
    const el = scrollRef.current
    if (el) el.scrollTop = el.scrollHeight
  }, [])

  useLayoutEffect(() => {
    const el = scrollRef.current
    if (!el) return
    if (anchor.current) {
      el.scrollTop = el.scrollHeight - anchor.current.height + anchor.current.top
      anchor.current = null
    } else if (stick.current || newest?.sender.id === me.id) {
      scrollBottom()
    }
  }, [messages.length, newest, me.id, scrollBottom])

  const onScroll = () => {
    const el = scrollRef.current
    if (!el) return
    stick.current = el.scrollHeight - el.scrollTop - el.clientHeight < 80
    if (el.scrollTop < 60 && msgs.hasNextPage && !msgs.isFetchingNextPage) {
      anchor.current = { height: el.scrollHeight, top: el.scrollTop }
      void msgs.fetchNextPage()
    }
  }

  /** Loads older pages until the message is in the list, then scrolls to it and highlights it. */
  const jumpTo = async (messageId: number) => {
    setNotice(null)
    const loaded = (pages?: MessageDto[][]) => !!pages?.some((p) => p.some((m) => m.id === messageId))
    stick.current = false
    let data = msgs.data
    let more = msgs.hasNextPage
    for (let i = 0; !loaded(data?.pages) && more && i < MAX_JUMP_PAGES; i++) {
      const r = await msgs.fetchNextPage()
      data = r.data
      more = r.hasNextPage
    }
    if (!loaded(data?.pages)) { setNotice(t('search.notLoaded')); return }
    setHighlight(messageId)
    requestAnimationFrame(() =>
      document.getElementById(`msg-${messageId}`)?.scrollIntoView({ block: 'center', behavior: 'smooth' }))
  }

  const react = async (m: MessageDto, emoji: string) => {
    setMenuFor(null)
    setError(null)
    const mine = m.reactions?.find((r) => r.userIds.includes(me.id))?.emoji
    try {
      const reactions = mine === emoji ? await messagesApi.unreact(m.id) : await messagesApi.react(m.id, emoji)
      patchMessage(qc, id, m.id, { reactions })
    } catch (err) {
      setError(errorMessage(err))
    }
  }

  const togglePin = async (messageId: number | null) => {
    setMenuFor(null)
    setError(null)
    try {
      upsertConversation(qc, messageId === null ? await conversationsApi.unpin(id) : await conversationsApi.pin(id, messageId))
    } catch (err) {
      setError(errorMessage(err))
    }
  }

  const closeSearch = () => { setSearchOpen(false); setQuery(''); setFound(null) }

  const unsend = async (m: MessageDto) => {
    setMenuFor(null)
    if (!window.confirm(t('msg.confirmUnsend'))) return
    setError(null)
    try {
      await messagesApi.unsend(m.id)
      const patch = { isUnsent: true, content: null, attachmentUrl: null, sticker: null, reactions: [] }
      patchMessage(qc, id, m.id, patch)
      patchConversation(qc, id, (c) => (c.lastMessage?.id === m.id ? { ...c, lastMessage: { ...c.lastMessage, ...patch } } : c))
    } catch (err) {
      setError(errorMessage(err))
    }
  }

  if (conv.isError) {
    return (
      <div className="chat-empty">
        <EmptyState icon={<ChatIcon />} title={t('chat.notFound')} action={<button className="btn" onClick={() => navigate('/')}>{t('common.back')}</button>} />
      </div>
    )
  }
  const c = conv.data
  const other = c?.type === 'Direct' ? otherMember(c, me.id) : null
  const friend = other ? friends?.find((f) => f.user.id === other.id) : undefined
  const readOnlyDirect = !!other && !!friends && !friend
  const readOnly = c?.isReadOnly === true || readOnlyDirect || forbidden !== null
  const title = c ? convTitle(c, me.id) : ''
  const myRole = c?.members.find((m) => m.user.id === me.id)?.role
  const canReact = !!c && !readOnly
  // BR-13: groups -> owner/admin; direct rooms -> either member while writable.
  const canPin = !!c && (c.type === 'Group' ? myRole === 'Owner' || myRole === 'Admin' : !readOnly)
  const pinned = c?.pinnedMessage ?? null
  const preview = (m: MessageDto) =>
    m.type === 'Sticker' ? t('preview.sticker') : m.type === 'Image' ? (m.content || t('preview.image')) : (m.content ?? '')
  const bars = (searchOpen ? 1 : 0) + (pinned ? 1 : 0)
  const typingNames = typingIds
    .map((u) => { const mu = c?.members.find((m) => m.user.id === u)?.user; return mu && name(mu) })
    .filter(Boolean) as string[]

  const readLabel = (m: MessageDto): string | null => {
    if (!c || m.sender.id !== me.id || m.isUnsent) return null
    const others = c.members.filter((x) => x.user.id !== me.id)
    const n = others.filter((x) => (x.lastReadMessageId ?? 0) >= m.id).length
    if (n === 0) return null
    return c.type === 'Direct' ? t('msg.read') : t('msg.readN', { n })
  }

  const grouped = (a: MessageDto | undefined, b: MessageDto) =>
    !!a && a.type !== 'System' && b.type !== 'System' && a.sender.id === b.sender.id && sameDay(a.createdAt, b.createdAt)
    && parseDate(b.createdAt).getTime() - parseDate(a.createdAt).getTime() < GROUP_GAP_MS

  return (
    <div className="chat">
      <header className="chat-header">
        <button className="icon-btn back" onClick={() => navigate('/')} aria-label={t('common.back')}><BackIcon /></button>
        <button type="button" className="chat-peer" disabled={!c}
          onClick={() => (other ? openProfile(other) : c?.type === 'Group' && setShowInfo(true))}
          aria-label={other ? t('userProfile.open', { name: title }) : t('chat.groupInfo')}>
        {c && <Avatar url={convAvatar(c, me.id)} name={title} group={c.type === 'Group' && !c.avatarUrl} online={friend?.isOnline} />}
        <div className="chat-title">
          <strong>{title}</strong>
          <small className={typingNames.length > 0 || friend?.isOnline ? 'accent' : ''}>
            {typingNames.length > 0 ? t('chat.typing')
              : c?.type === 'Group' ? t('chat.members', { n: c.members.length })
              : friend ? (friend.isOnline ? t('common.online') : t('common.offline')) : ''}
          </small>
        </div>
        </button>
        <button className={`icon-btn${searchOpen ? ' on' : ''}`} onClick={() => (searchOpen ? closeSearch() : setSearchOpen(true))}
          aria-label={t('search.open')} title={t('search.open')} aria-expanded={searchOpen} disabled={!c}><SearchIcon /></button>
        {c?.type === 'Group' && (
          <button className="icon-btn" onClick={() => setShowInfo(true)} aria-label={t('chat.groupInfo')} title={t('chat.groupInfo')}><InfoIcon /></button>
        )}
      </header>

      {bars > 0 && (
        <div className="chat-bars">
          {searchOpen && (
            <div className="search-bar" role="search">
              <SearchIcon />
              <input autoFocus value={query} onChange={(e) => setQuery(e.target.value)} maxLength={100}
                placeholder={t('search.placeholder')} aria-label={t('search.placeholder')}
                onKeyDown={(e) => { if (e.key === 'Escape') closeSearch() }} />
              {q && results && !searching && <small>{t('search.results', { n: results.length })}</small>}
              <button className="icon-btn" onClick={closeSearch} aria-label={t('search.close')}><CloseIcon /></button>
              {q && results && (
                <ul className="search-results" aria-live="polite">
                  {results.length === 0 && <li className="empty">{t('search.none')}</li>}
                  {results.map((m) => (
                    <li key={m.id}>
                      <button type="button" onClick={() => { closeSearch(); void jumpTo(m.id) }}>
                        <Avatar url={m.sender.avatarUrl} name={m.sender.displayName} size={28} />
                        <span className="search-main">
                          <span className="search-head"><b>{name(m.sender)}</b><small>{formatDay(m.createdAt)} {formatTime(m.createdAt)}</small></span>
                          <span className="search-text"><Highlighted text={preview(m)} q={query} /></span>
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}
          {pinned && (
            <div className="pin-bar">
              <button type="button" className="pin-main" onClick={() => void jumpTo(pinned.message.id)} aria-label={t('pin.jump')}>
                <PinIcon />
                <span className="pin-text">
                  <small>{pinned.pinnedBy ? t('pin.by', { name: name(pinned.pinnedBy) }) : t('pin.label')}</small>
                  <span>{name(pinned.message.sender)}: {preview(pinned.message)}</span>
                </span>
              </button>
              {canPin && <button className="icon-btn" onClick={() => void togglePin(null)} aria-label={t('msg.unpin')} title={t('msg.unpin')}><CloseIcon /></button>}
            </div>
          )}
        </div>
      )}

      <div className="messages" ref={scrollRef} onScroll={onScroll} onClick={() => setMenuFor(null)}
        style={bars > 0 ? { paddingTop: `calc(var(--header-h) + ${bars} * var(--bar-h) + var(--sp-3))` } : undefined}>
        {msgs.isFetchingNextPage && <div className="loading-older">{t('chat.loadingOlder')}</div>}
        {msgs.isLoading && <MessagesSkeleton />}
        {msgs.isError && <div className="empty error">{t('chat.loadError')} <button className="link" onClick={() => void msgs.refetch()}>{t('common.retry')}</button></div>}
        {msgs.isSuccess && messages.length === 0 && (
          <EmptyState icon={<ChatIcon />} title={t('chat.empty')} hint={t('chat.emptyHint')} />
        )}
        {messages.map((m, i) => {
          const prev = messages[i - 1]
          const next = messages[i + 1]
          return (
            <div key={m.id} id={`msg-${m.id}`}>
              {(i === 0 || !sameDay(prev.createdAt, m.createdAt)) && (
                <div className="day-sep"><span>{formatDay(m.createdAt)}</span></div>
              )}
              <MessageBubble
                msg={m}
                mine={m.sender.id === me.id}
                isGroup={c?.type === 'Group'}
                groupedPrev={grouped(prev, m)}
                groupedNext={!!next && grouped(m, next)}
                animate={baseline !== null && m.id > baseline}
                readLabel={readLabel(m)}
                menuOpen={menuFor === m.id}
                meId={me.id}
                canReact={canReact}
                canPin={canPin}
                pinned={pinned?.message.id === m.id}
                highlighted={highlight === m.id}
                onToggleMenu={() => setMenuFor(menuFor === m.id ? null : m.id)}
                onReply={() => { setReply(m); setMenuFor(null) }}
                onUnsend={() => void unsend(m)}
                onReact={(e) => void react(m, e)}
                onTogglePin={() => void togglePin(pinned?.message.id === m.id ? null : m.id)}
                onImageClick={setLightbox}
                onMediaLoad={() => { if (stick.current) scrollBottom() }}
              />
            </div>
          )
        })}
        {typingNames.length > 0 && (
          <div className="typing" aria-live="polite">
            <span className="typing-dots"><i /><i /><i /></span>
            <span>{t('chat.typingNames', { names: typingNames.join(', ') })}</span>
          </div>
        )}
      </div>

      {error && <p className="error pad" role="alert">{error}</p>}
      {notice && <p className="notice pad" role="status">{notice}</p>}
      {readOnly && <div className="readonly-note">{forbidden ?? t('chat.readonly')}</div>}
      <Composer
        conversationId={id}
        disabled={readOnly || !c}
        reply={reply}
        onClearReply={() => setReply(null)}
        onForbidden={setForbidden}
        onSent={() => { stick.current = true }}
      />

      {showInfo && <GroupInfoDialog conversationId={id} onClose={() => setShowInfo(false)} />}
      {lightbox && (
        <div className="lightbox" onClick={() => setLightbox(null)}>
          <img src={lightbox} alt={t('msg.imageAlt')} />
        </div>
      )}
    </div>
  )
}
