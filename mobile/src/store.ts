import { Directory, File, Paths } from 'expo-file-system'
import { useSyncExternalStore } from 'react'
import type { Language } from '../../web/src/translate'

export const folder = new Directory(Paths.document, 'condomix')

/** A value kept in a small private file, that screens can follow. */
function box<T>(name: string, empty: T) {
  const file = new File(folder, `${name}.json`)
  const followers = new Set<() => void>()
  let value = empty, loaded = false
  const get = (): T => {
    if (!loaded) {
      loaded = true
      // A damaged file only loses what it had. It must not stop the app from opening.
      try { if (file.exists) value = JSON.parse(file.textSync()).v ?? empty } catch { /* Starts again. */ }
    }
    return value
  }
  const set = (next: T) => {
    [value, loaded] = [next, true]
    folder.create({ intermediates: true, idempotent: true })
    if (!file.exists) file.create()
    file.writeSync(JSON.stringify({ v: next }))
    followers.forEach(f => f())
  }
  const follow = (f: () => void) => { followers.add(f); return () => { followers.delete(f) } }
  return { get, set, use: () => useSyncExternalStore(follow, get) }
}

export type Settings = { server: string; language?: Language; lock: boolean; news?: boolean }
/** Something written without a connection. It belongs to one person, who may not be the next one to sign in. */
export type Draft = { id: string; user: string; path: string; title: string; fields: Record<string, string>; photo?: string }

// A company that builds its own app can start it at its own address.
export const settings = box<Settings>('settings', { server: process.env.EXPO_PUBLIC_SERVER ?? 'https://condomix-demo.vercel.app', lock: false })
/** The last answers of the server, to read without a connection. */
export const saved = box<Record<string, { at: number; data: unknown }>>('saved', {})
export const outbox = box<Draft[]>('outbox', [])
export const seen = box<{ user: string; ids: string[] }>('seen', { user: '', ids: [] })
