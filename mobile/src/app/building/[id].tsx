import { router, Stack as Navigator, useLocalSearchParams } from 'expo-router'
import { useState } from 'react'
import { Alert, View } from 'react-native'
import type { Announcement, Building, Incident, Maintenance } from '../../../../web/src/api'
import { api, day, openFile } from '../../api'
import { IncidentCard, Kept } from '../../incidents'
import { every, incidentStates } from '../../labels'
import { t } from '../../lang'
import { Button, Choice, color, Field, H1, H3, Loaded, P, Problem, Screen, Section, Small, Stack, TextLink, useApi, usePost, useSave } from '../../ui'

type Tab = 'incidents' | 'maintenance' | 'announcements'

/** What is needed at the building. The rest opens as in the browser. */
export default function BuildingPage() {
  const { id } = useLocalSearchParams<{ id: string }>()
  const building = useApi<Building>(`/buildings/${id}`)
  const [tab, setTab] = useState<Tab>('incidents')
  return <Screen><Loaded query={building}>{b => <><Navigator.Screen options={{ title: b.name }} />
    <Stack gap={4}><H1>{b.name}</H1><P>{b.address}, {b.postalCode} {b.city}</P><TextLink onPress={() => router.push({ pathname: '/page', params: { path: `/condominios/${id}`, title: b.name } })}>{t`Quotas, contas e frações`}</TextLink></Stack>
    <Kept under={`/buildings/${id}/`} />
    <Choice label={t`Secção`} value={tab} onChange={setTab} options={[['incidents', t`Ocorrências`], ['maintenance', t`Manutenção`], ['announcements', t`Avisos`]]} />
    {tab === 'incidents' ? <Incidents id={id} /> : tab === 'maintenance' ? <MaintenanceList id={id} /> : <Announcements id={id} />}</>}</Loaded></Screen>
}

function Incidents({ id }: { id: string }) {
  const incidents = useApi<Incident[]>(`/buildings/${id}/incidents`)
  const open = useSave((document: string) => openFile(`/buildings/${id}/documents/${document}/file`, `${document}.jpg`))
  return <><Button primary onPress={() => router.push({ pathname: '/report', params: { building: id } })}>{t`Nova ocorrência`}</Button><Problem error={open.error} />
    <Loaded query={incidents}>{list => list.length === 0 ? <P>{t`Não há ocorrências.`}</P> : <>{list.map(i => <IncidentCard key={i.id} incident={i}>
      {i.documentId && <TextLink onPress={() => { if (!open.isPending) open.mutate(i.documentId!) }}>{t`Ver fotografia`}</TextLink>}<Answer building={id} incident={i} /></IncidentCard>)}</>}</Loaded></>
}

function Answer({ building, incident: i }: { building: string; incident: Incident }) {
  const [open, setOpen] = useState(false), [text, setText] = useState(''), [status, setStatus] = useState<Incident['status']>('InProgress')
  const save = usePost(`/buildings/${building}/incidents/${i.id}/answer`, () => { setOpen(false); setText('') })
  if (!open) return <Button onPress={() => { setStatus(i.status === 'New' ? 'InProgress' : i.status); setOpen(true) }}>{t`Responder`}</Button>
  return <><Choice label={t`Estado`} value={status} onChange={setStatus} options={Object.entries(incidentStates()) as [Incident['status'], string][]} /><Field label={t`Resposta`} value={text} onChangeText={setText} multiline />
    {i.person && <Small>{t`${i.person} vê esta resposta na conta.`}</Small>}<Problem error={save.error} /><Button primary busy={save.isPending} onPress={() => save.mutate({ status, text })}>{t`Guardar resposta`}</Button><Button onPress={() => setOpen(false)}>{t`Cancelar`}</Button></>
}

function MaintenanceList({ id }: { id: string }) {
  const tasks = useApi<Maintenance[]>(`/buildings/${id}/maintenance`)
  return <Loaded query={tasks}>{list => { const active = list.filter(m => !m.stopped)
    return active.length === 0 ? <P>{t`Ainda não há manutenções.`}</P> : <>{active.map(m => <Section key={m.id}><View><H3>{m.title}</H3><P style={m.daysLeft <= 30 && { color: color.brick }}>{m.daysLeft < 0 ? t`Devia ter sido feita até ${day(m.nextOn)}.` : t`Próxima até ${day(m.nextOn)}.`}</P>
      <Small>{every(m.everyMonths)}{m.supplier && `, ${m.supplier}`}</Small>{m.records[0] && <Small>{t`Feita em ${day(m.records[0].doneOn)}`}{m.records[0].note && `: ${m.records[0].note}`}</Small>}</View>
      <Button onPress={() => router.push({ pathname: '/done', params: { building: id, task: m.id, title: m.title } })}>{t`Registar como feita`}</Button></Section>)}</> }}</Loaded>
}

function Announcements({ id }: { id: string }) {
  const announcements = useApi<Announcement[]>(`/buildings/${id}/announcements`)
  const [open, setOpen] = useState(false), [title, setTitle] = useState(''), [text, setText] = useState('')
  const publish = usePost(`/buildings/${id}/announcements`, () => { setOpen(false); setTitle(''); setText('') })
  const remove = useSave((item: string) => api(`/buildings/${id}/announcements/${item}/remove`, {}))
  return <>{open ? <><Field label={t`Título`} placeholder={t`Corte de água`} value={title} onChangeText={setTitle} /><Field label={t`Texto`} value={text} onChangeText={setText} multiline /><Problem error={publish.error} />
    <Button primary busy={publish.isPending} disabled={!title.trim() || !text.trim()} onPress={() => publish.mutate({ title, text })}>{t`Publicar aviso`}</Button><Button onPress={() => setOpen(false)}>{t`Cancelar`}</Button></> : <Button primary onPress={() => setOpen(true)}>{t`Novo aviso`}</Button>}
    <Problem error={remove.error} />
    <Loaded query={announcements}>{list => list.length === 0 ? <P>{t`Ainda não há avisos.`}</P> : <>{list.map(a => <Section key={a.id}><View><H3>{a.title}</H3><Small>{day(a.publishedOn)}</Small></View><P>{a.text}</P>
      <Button onPress={() => Alert.alert(t`Apagar ${a.title}?`, undefined, [{ text: t`Cancelar` }, { text: t`Apagar`, style: 'destructive', onPress: () => remove.mutate(a.id) }])}>{t`Apagar`}</Button></Section>)}</>}</Loaded></>
}
