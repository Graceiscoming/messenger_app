// ============================================================================
// api/client.ts — ตัวกลางยิง REST API (/api/v1) ฝั่ง Frontend (Presentation Layer)
// หน้าที่หลัก:
//  1) เก็บ Access Token ใน memory เท่านั้น และเก็บ Refresh Token ใน localStorage
//  2) แนบ Header "Authorization: Bearer <token>" ให้อัตโนมัติทุก request
//  3) เมื่อเจอ 401 จะเรียก POST /auth/refresh แบบ single-flight (ยิงพร้อมกันหลายตัวจะรอแค่รอบเดียว)
//     และรองรับกรณีอีกแท็บหมุน token ไปก่อนหน้าแล้ว จากนั้นยิง request เดิมซ้ำให้อัตโนมัติ
//  4) แปลง ProblemDetails จาก API เป็น ApiError พร้อมข้อความภาษาไทย
// ============================================================================
import { translate } from '../i18n'
import type { AuthResultDto, ProblemDetails } from '../types/api'

const BASE = '/api/v1'
const REFRESH_KEY = 'messenger.refreshToken' // trade-off documented in docs/decisions.md (localStorage)

export class ApiError extends Error {
  status: number
  problem: ProblemDetails | null
  constructor(status: number, problem: ProblemDetails | null, fallback: string) {
    super(problem?.detail || problem?.title || fallback)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }
}

/** Human-readable (Thai fallback) message from any thrown value. */
export function errorMessage(e: unknown): string {
  if (e instanceof ApiError) {
    const fieldErrors = e.problem?.errors ? Object.values(e.problem.errors).flat() : []
    if (fieldErrors.length > 0 && !e.problem?.detail) return fieldErrors.join(' / ')
    if (e.problem?.detail || e.problem?.title) return e.message
    if (e.status === 413) return translate('err.fileTooLarge')
    if (e.status === 403) return translate('err.forbidden')
    if (e.status === 404) return translate('err.notFound')
    if (e.status === 409) return translate('err.conflict')
    return translate('err.generic')
  }
  if (e instanceof TypeError) return translate('err.network')
  return translate('err.generic')
}

// ---- token state (access token in memory only) ----
let accessToken: string | null = null
let expiresAt = 0
let authLostHandler: (() => void) | null = null

export const tokens = {
  get access() { return accessToken },
  get refresh() { try { return localStorage.getItem(REFRESH_KEY) } catch { return null } },
  /** True when the access token is missing or expires within `skewMs`. */
  isStale(skewMs = 30_000) { return !accessToken || Date.now() > expiresAt - skewMs },
  set(r: AuthResultDto) {
    accessToken = r.accessToken
    expiresAt = Date.now() + r.expiresIn * 1000
    try { localStorage.setItem(REFRESH_KEY, r.refreshToken) } catch { /* ignore */ }
  },
  clear() {
    accessToken = null
    expiresAt = 0
    try { localStorage.removeItem(REFRESH_KEY) } catch { /* ignore */ }
  },
}

export function setAuthLostHandler(fn: (() => void) | null) { authLostHandler = fn }

async function parseProblem(res: Response): Promise<ProblemDetails | null> {
  try { return (await res.json()) as ProblemDetails } catch { return null }
}

type RefreshOutcome =
  | { kind: 'ok'; data: AuthResultDto }
  | { kind: 'rejected' } // server said the refresh token is invalid (400/401/403); tokens cleared
  | { kind: 'transient' } // 429/5xx/network error: session is kept

let refreshing: Promise<RefreshOutcome> | null = null

async function refreshOnce(rt: string): Promise<{ outcome: RefreshOutcome; status?: number }> {
  try {
    const res = await fetch(`${BASE}/auth/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken: rt }),
    })
    if (res.ok) return { outcome: { kind: 'ok', data: (await res.json()) as AuthResultDto } }
    if (res.status === 400 || res.status === 401 || res.status === 403) return { outcome: { kind: 'rejected' }, status: res.status }
    return { outcome: { kind: 'transient' }, status: res.status }
  } catch {
    return { outcome: { kind: 'transient' } }
  }
}

/** Single-flight refresh that distinguishes a rejected token from a transient failure. */
function refreshOutcome(): Promise<RefreshOutcome> {
  if (refreshing) return refreshing
  const rt = tokens.refresh
  if (!rt) return Promise.resolve({ kind: 'rejected' })
  refreshing = (async (): Promise<RefreshOutcome> => {
    try {
      let sent = rt
      let r = await refreshOnce(sent)
      if (r.outcome.kind === 'rejected') {
        const stored = tokens.refresh
        if (stored && stored !== sent) {
          // another tab rotated the token: retry once with the new stored one
          sent = stored
          r = await refreshOnce(sent)
        }
        if (r.outcome.kind === 'rejected' && tokens.refresh === sent) tokens.clear()
      }
      if (r.outcome.kind === 'ok') tokens.set(r.outcome.data)
      return r.outcome
    } finally {
      refreshing = null
    }
  })()
  return refreshing
}

/** Returns the new session, or null when it could not be refreshed (tokens are cleared only if rejected). */
export async function refreshSession(): Promise<AuthResultDto | null> {
  const o = await refreshOutcome()
  return o.kind === 'ok' ? o.data : null
}

// ยิง fetch พร้อมแนบ JWT; ถ้าเจอ 401 จะรีเฟรช token ให้อัตโนมัติแล้วยิงซ้ำ 1 ครั้ง (ถ้า refresh ถูกปฏิเสธจะเด้งออกหน้า login)
async function authedFetch(url: string, init: RequestInit, auth: boolean): Promise<Response> {
  const run = () => {
    const headers = new Headers(init.headers)
    if (auth && tokens.access) headers.set('Authorization', `Bearer ${tokens.access}`)
    return fetch(url, { ...init, headers })
  }
  let res = await run()
  if (res.status === 401 && auth) {
    const r = await refreshOutcome()
    if (r.kind === 'rejected') {
      tokens.clear()
      authLostHandler?.()
      return res
    }
    if (r.kind === 'transient') return res // keep the session; surface the original 401
    res = await run()
  }
  return res
}

interface Options {
  body?: unknown
  form?: FormData
  query?: Record<string, string | number | undefined | null>
  auth?: boolean
}

export async function request<T>(method: string, path: string, opts: Options = {}): Promise<T> {
  let url = BASE + path
  if (opts.query) {
    const qs = new URLSearchParams()
    for (const [k, v] of Object.entries(opts.query)) if (v !== undefined && v !== null && v !== '') qs.set(k, String(v))
    const s = qs.toString()
    if (s) url += `?${s}`
  }
  const init: RequestInit = { method }
  if (opts.form) init.body = opts.form
  else if (opts.body !== undefined) {
    init.body = JSON.stringify(opts.body)
    init.headers = { 'Content-Type': 'application/json' }
  }
  const res = await authedFetch(url, init, opts.auth !== false)
  if (!res.ok) throw new ApiError(res.status, await parseProblem(res), res.statusText)
  if (res.status === 204) return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

/** Fetch a protected file (image/avatar) as a Blob using the Bearer token. */
export async function fetchBlob(url: string): Promise<Blob> {
  const full = /^(https?:)?\/\//.test(url) || url.startsWith('/') ? url : `/${url}`
  const res = await authedFetch(full, {}, true)
  if (!res.ok) throw new ApiError(res.status, null, res.statusText)
  return res.blob()
}
