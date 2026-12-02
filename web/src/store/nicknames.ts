import { useSyncExternalStore } from 'react'
import type { NicknameDto } from '../types/api'

// Private nicknames the signed-in user gave other people (GET /users/nicknames). Kept in a tiny external
// store so plain helpers (convTitle, notifications) can use them too; components subscribe via useNames().
let map = new Map<string, string>()
const listeners = new Set<() => void>()
const emit = () => listeners.forEach((l) => l())

export function setNicknames(list: NicknameDto[]) {
  map = new Map(list.map((n) => [n.userId, n.nickname]))
  emit()
}

export function setNickname(userId: string, nickname: string | null) {
  const next = new Map(map)
  if (nickname) next.set(userId, nickname)
  else next.delete(userId)
  map = next
  emit()
}

export const nicknameOf = (userId: string): string | undefined => map.get(userId)

/** The name to show for a user: your nickname for them, else their display name. */
export const nameOf = (u: { id: string; displayName: string }): string => map.get(u.id) ?? u.displayName

const subscribe = (l: () => void) => { listeners.add(l); return () => { listeners.delete(l) } }

/** Re-renders the component when nicknames change; returns nameOf for convenience. */
export function useNames() {
  useSyncExternalStore(subscribe, () => map)
  return nameOf
}
