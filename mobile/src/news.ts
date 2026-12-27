import * as BackgroundTask from 'expo-background-task'
import * as Notifications from 'expo-notifications'
import * as TaskManager from 'expo-task-manager'
import type { Announcement, AssemblySummary, BuildingSummary, Doc, Incident, Me } from '../../web/src/api'
import { api, day } from './api'
import { t } from './lang'
import { seen, settings } from './store'

/*
 * The phone asks the server a few times a day if there is something new, and shows it itself.
 * Instant messages would need an account at Google, and would tell Google when each building has news.
 */
const TASK = 'news', EVERY_MINUTES = 240, AT_MOST = 4
type Item = { id: string; title: string; body: string; url: string }

async function find(): Promise<{ user: string; items: Item[] }> {
  const me = await api<Me>('/account/me')
  if (me.role === 'Owner') {
    const [announcements, assemblies, incidents, documents] = await Promise.all([api<Announcement[]>('/my/announcements'), api<AssemblySummary[]>('/my/assemblies'), api<Incident[]>('/my/incidents'), api<Doc[]>('/my/documents')])
    return { user: me.id, items: [
      ...assemblies.map(a => a.closedOn ? { id: `minutes ${a.id}`, title: t`Ata da assembleia disponível`, body: `${a.building}, ${day(a.date)}`, url: `/assembly/${a.id}` } : { id: `assembly ${a.id}`, title: t`Assembleia marcada para ${day(a.date)}`, body: `${a.building}, ${a.place}`, url: `/assembly/${a.id}` }),
      ...announcements.map(a => ({ id: `announcement ${a.id}`, title: a.title, body: a.text, url: '/owner' })),
      ...incidents.flatMap(i => i.notes.filter(n => n.fromStaff).map(n => ({ id: `answer ${n.id}`, title: t`Resposta: ${i.title}`, body: n.text, url: '/owner/incidents' }))),
      ...documents.map(d => ({ id: `document ${d.id}`, title: t`Documento novo`, body: d.title, url: '/owner/documents' })),
    ] }
  }
  const buildings = (await api<BuildingSummary[]>('/buildings')).filter(b => !b.archived)
  const items: Item[] = []
  for (const b of buildings) {
    if ((await api<{ newIncidents: number }>(`/buildings/${b.id}/alerts`)).newIncidents === 0) continue
    for (const i of await api<Incident[]>(`/buildings/${b.id}/incidents`)) if (i.status === 'New' && i.person) items.push({ id: `incident ${i.id}`, title: t`Ocorrência nova: ${i.title}`, body: `${b.name}, ${i.person}`, url: `/building/${b.id}` })
  }
  return { user: me.id, items }
}

/** Shows what is new since the last time. The first time for each person, everything counts as already seen. */
export async function checkNews(quiet: boolean) {
  const { user, items } = await find()
  const before = seen.get()
  const fresh = before.user === user ? items.filter(i => !before.ids.includes(i.id)) : []
  seen.set({ user, ids: items.map(i => i.id) })
  if (quiet) return
  for (const { title, body, url } of fresh.slice(0, AT_MOST)) await Notifications.scheduleNotificationAsync({ content: { title, body, data: { url } }, trigger: { channelId: 'news' } })
}

TaskManager.defineTask(TASK, async () => {
  if (!settings.get().news) return BackgroundTask.BackgroundTaskResult.Success
  try { await checkNews(false); return BackgroundTask.BackgroundTaskResult.Success } catch { return BackgroundTask.BackgroundTaskResult.Failed }
})

/** False when the person does not let the app show notices. */
export async function turnOnNews(): Promise<boolean> {
  await Notifications.setNotificationChannelAsync('news', { name: t`Novidades do condomínio`, importance: Notifications.AndroidImportance.DEFAULT })
  if (!(await Notifications.requestPermissionsAsync()).granted) return false
  await checkNews(true)
  await BackgroundTask.registerTaskAsync(TASK, { minimumInterval: EVERY_MINUTES })
  settings.set({ ...settings.get(), news: true })
  return true
}
export async function turnOffNews() {
  settings.set({ ...settings.get(), news: false })
  if (await TaskManager.isTaskRegisteredAsync(TASK)) await BackgroundTask.unregisterTaskAsync(TASK)
}
