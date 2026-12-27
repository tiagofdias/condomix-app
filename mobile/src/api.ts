import { File, Paths, Directory } from 'expo-file-system'
import { useSyncExternalStore } from 'react'
import { lang, locale, t } from './lang'
import { saved, settings } from './store'

export class ApiError extends Error {
  constructor(readonly status: number, message: string) { super(message) }
}
const noConnection = () => new ApiError(0, t`Sem ligação ao servidor. Verifique a internet e tente novamente.`)

/** Since when the screens show saved answers, or null with a connection. */
let offlineSince: number | null = null
const followers = new Set<() => void>()
function setOffline(at: number | null) {
  if (at !== null && offlineSince !== null) at = Math.min(at, offlineSince)
  if (at === offlineSince) return
  offlineSince = at
  followers.forEach(f => f())
}
export const useOfflineSince = () => useSyncExternalStore(f => { followers.add(f); return () => { followers.delete(f) } }, () => offlineSince)

async function request(path: string, body: unknown, method: string): Promise<Response> {
  const stop = new AbortController()
  // A photo on a weak signal takes longer.
  const timer = setTimeout(() => stop.abort(), body instanceof FormData ? 90_000 : 30_000)
  const plain = body === undefined || body instanceof FormData
  try {
    // The phone keeps the session cookie, and the pages the app shows use the same one.
    return await fetch(`${settings.get().server}/api${path}`, { method, signal: stop.signal, headers: { 'Accept-Language': lang(), ...(plain ? {} : { 'Content-Type': 'application/json' }) }, body: plain ? body as FormData | undefined : JSON.stringify(body) })
  } catch { throw noConnection() } finally { clearTimeout(timer) }
}

async function problem(response: Response) {
  let detail: string | undefined
  try { detail = (await response.json()).detail } catch { /* The answer had no explanation. */ }
  return new ApiError(response.status, detail
    || (response.status === 429 ? t`Demasiadas tentativas. Espere um minuto e tente novamente.`
      : response.status === 400 ? t`Verifique os dados do formulário.` : t`Não foi possível concluir (erro ${response.status}). Tente novamente.`))
}

export async function api<T>(path: string, body?: unknown): Promise<T> {
  const response = await request(path, body, body === undefined ? 'GET' : 'POST')
  if (!response.ok) throw await problem(response)
  const text = await response.text()
  try { return (text ? JSON.parse(text) : undefined) as T } catch { throw new ApiError(502, t`Este endereço não é de um Condomix.`) }
}

/** Reads from the server and keeps a copy. Without a connection, gives the last copy. */
export async function read<T>(path: string): Promise<T> {
  try {
    const data = await api<T>(path)
    saved.set({ ...saved.get(), [path]: { at: Date.now(), data } })
    setOffline(null)
    return data
  } catch (error) {
    const copy = saved.get()[path]
    if (!(error instanceof ApiError && error.status === 0) || !copy) throw error
    setOffline(copy.at)
    return copy.data as T
  }
}

const downloads = new Directory(Paths.cache, 'files')
/** Downloads a file and opens it in another app of the phone. */
export async function openFile(path: string, name: string) {
  const response = await request(path, undefined, 'GET')
  if (!response.ok) throw await problem(response)
  downloads.create({ intermediates: true, idempotent: true })
  const file = new File(downloads, name.replace(/[^\p{L}\p{N}. _-]/gu, '_'))
  if (file.exists) file.delete()
  file.create()
  file.writeSync(new Uint8Array(await response.arrayBuffer()))
  try { await file.preview() } catch { throw new ApiError(0, t`Este telemóvel não tem uma aplicação para abrir este ficheiro.`) }
}

/** Nothing of one person stays on the phone for the next one. */
export function forget() {
  saved.set({})
  setOffline(null)
  if (downloads.exists) downloads.delete()
}

export const money = (value: number) => new Intl.NumberFormat(locale(), { style: 'currency', currency: 'EUR' }).format(value)
export const day = (date: string) => date.slice(0, 10).split('-').reverse().join('/')
export const today = () => { const part = new Map(new Intl.DateTimeFormat('en-GB', { timeZone: 'Europe/Lisbon', year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(new Date()).map(p => [p.type, p.value])); return `${part.get('year')}-${part.get('month')}-${part.get('day')}` }
export const hour = (time: string) => lang() === 'en' ? time.slice(0, 5) : time.slice(0, 5).replace(':', 'h')
export const spaced = (iban: string) => iban.replace(/(.{4})/g, '$1 ').trim()
