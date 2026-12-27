import { useState } from 'react'
import { Link } from 'react-router'
import { api, day, incidentStates, today, type Announcement, type Incident, type Maintenance, type Supplier } from '../api'
import { Area, Dialog, Field, Form, Loaded, Select, useApi, useMe, useSave, type Values } from '../ui'
import { t } from '../lang'

const image = '.jpg,.jpeg,.png', file = '.pdf,.jpg,.jpeg,.png,.doc,.docx'
/** Puts the named fields in a form that can carry a file. */
function pack(v: Values, fields: string[], more: Record<string, string> = {}) {
  const form = new FormData()
  for (const name of fields) form.set(name, v.text(name))
  for (const [name, value] of Object.entries(more)) form.set(name, value)
  const attached = v.file('file')
  if (attached) form.set('file', attached)
  return form
}

/** Shown on every page of the building. */
export function Alerts({ id }: { id: string }) {
  const { data } = useApi<{ newIncidents: number; dueMaintenance: number }>(`/buildings/${id}/alerts`)
  if (!data || data.newIncidents + data.dueMaintenance === 0) return null
  return <p className="notice">{data.newIncidents > 0 && <Link to={`/condominios/${id}/ocorrencias`}>{data.newIncidents === 1 ? t`1 ocorrência por responder` : t`${data.newIncidents} ocorrências por responder`}</Link>}
    {data.newIncidents > 0 && data.dueMaintenance > 0 && t` e `}{data.dueMaintenance > 0 && <Link to={`/condominios/${id}/manutencao`}>{data.dueMaintenance === 1 ? t`1 manutenção por fazer` : t`${data.dueMaintenance} manutenções por fazer`}</Link>}</p>
}

/* Incidents */

function IncidentForm({ save, buildings, done }: { save: (form: FormData) => Promise<unknown>; buildings?: { id: string; name: string }[]; done: () => void }) {
  return <Form submit={t`Comunicar ocorrência`} done={done} save={v => save(pack(v, ['title', 'description'], buildings ? { building: v.text('building') || buildings[0].id } : {}))}>
    {buildings && buildings.length > 1 && <Select label={t`Condomínio`} name="building" options={buildings.map(b => [b.id, b.name])} />}
    <Field label={t`O que se passa`} name="title" placeholder={t`Luz fundida no 2.º andar`} required /><Area label={t`Mais detalhes (opcional)`} name="description" />
    <Field label={t`Fotografia (opcional)`} name="file" type="file" accept={image} hint={t`JPG ou PNG, até 10 MB.`} /></Form>
}

const IncidentText = ({ incident: i, mine }: { incident: Incident; mine?: boolean }) => <>{i.description && <p className="text">{i.description}</p>}
  {i.notes.length > 0 && <table><tbody>{i.notes.map(n => <tr key={n.id}><td style={{ width: '8rem' }}>{day(n.date)}</td><td><strong>{n.fromStaff ? t`Administração` : mine ? t`Eu` : i.person}</strong><p className="text">{n.text}</p></td></tr>)}</tbody></table>}</>

const state = (i: Incident) => i.status === 'Solved' ? t`Resolvida em ${day(i.solvedOn!)}` : incidentStates[i.status]

export function IncidentsTab({ id }: { id: string }) {
  const incidents = useApi<Incident[]>(`/buildings/${id}/incidents`)
  return <section><header><h2>{t`Ocorrências`}</h2><Dialog button={t`Nova ocorrência`} title={t`Nova ocorrência`} className="primary">{close => <IncidentForm done={close} save={form => api(`/buildings/${id}/incidents`, form)} />}</Dialog></header>
    <p>{t`Avarias e problemas do prédio. Os condóminos também os comunicam na conta deles, e veem as respostas.`}</p>
    <Loaded query={incidents}>{list => list.length === 0 ? <p className="empty">{t`Não há ocorrências.`}</p> : <>{list.map(i => <article key={i.id}><header className="title"><div><h3>{i.title}</h3>
      <p><strong className={i.status === 'New' ? 'alert' : ''}>{state(i)}</strong>{t`. ${i.person ? t`Comunicada por ${i.person}` : t`Registada pela administração`} em ${day(i.reportedOn)}. `}{i.documentId && <a href={`/api/buildings/${id}/documents/${i.documentId}/file`} download>{t`Ver fotografia`}</a>}</p></div>
      <Dialog button={t`Responder`} title={i.title}>{close => <Form submit={t`Guardar resposta`} done={close} save={v => api(`/buildings/${id}/incidents/${i.id}/answer`, { status: v.text('status'), text: v.text('text') })}>
        <Select label={t`Estado`} name="status" defaultValue={i.status === 'New' ? 'InProgress' : i.status} options={Object.entries(incidentStates)} />
        <Area label={t`Resposta`} name="text" />{i.person && <p>{t`${i.person} vê esta resposta na conta.`}</p>}</Form>}</Dialog></header>
      <IncidentText incident={i} /></article>)}</>}</Loaded></section>
}

export function MyIncidents() {
  const incidents = useApi<Incident[]>('/my/incidents')
  const buildings = useApi<{ id: string; name: string }[]>('/my/buildings')
  return <><header className="title"><h1>{t`Ocorrências`}</h1>{buildings.data && buildings.data.length > 0 && <Dialog button={t`Comunicar ocorrência`} title={t`Comunicar ocorrência`} className="primary">{close => <IncidentForm buildings={buildings.data} done={close} save={form => api('/my/incidents', form)} />}</Dialog>}</header>
    <p>{t`Comunique avarias e problemas nas partes comuns do prédio. Só a administração vê o que escrever aqui.`}</p>
    <Loaded query={incidents}>{list => list.length === 0 ? <p className="empty">{t`Ainda não comunicou ocorrências.`}</p> : <>{list.map(i => <article key={i.id}><header className="title"><div><h2>{i.title}</h2><p><strong>{state(i)}</strong>. {i.building}, {day(i.reportedOn)}.</p></div>
      {i.status !== 'Solved' && <Dialog button={t`Escrever mensagem`} title={i.title}>{close => <Form submit={t`Enviar mensagem`} done={close} save={v => api(`/my/incidents/${i.id}/notes`, { text: v.text('text') })}><Area label={t`Mensagem`} name="text" required /></Form>}</Dialog>}</header>
      <IncidentText incident={i} mine /></article>)}</>}</Loaded></>
}

/* Maintenance */

const every = (months: number) => months === 1 ? t`Todos os meses` : months % 12 === 0 ? months === 12 ? t`Todos os anos` : t`De ${months / 12} em ${months / 12} anos` : t`De ${months} em ${months} meses`

export function MaintenanceTab({ id }: { id: string }) {
  const tasks = useApi<Maintenance[]>(`/buildings/${id}/maintenance`)
  return <section><header><h2>{t`Manutenção`}</h2><Dialog button={t`Nova manutenção`} title={t`Nova manutenção`} className="primary">{close => <TaskForm id={id} done={close} />}</Dialog></header>
    <p>{t`Registe o que se repete, como a revisão do elevador, dos extintores ou do gás. Confirme com cada empresa de quanto em quanto tempo a lei obriga.`}</p>
    <Loaded query={tasks}>{list => list.length === 0 ? <p className="empty">{t`Ainda não há manutenções.`}</p> : <>{list.map(task => <article key={task.id}><header className="title"><div><h3>{task.title}</h3>
      <p>{every(task.everyMonths)}{task.supplier && `, ${task.supplier}`}. {task.stopped ? t`Parada.` : <span className={task.daysLeft <= 30 ? 'alert' : ''}>{task.daysLeft < 0 ? t`Devia ter sido feita até ${day(task.nextOn)}.` : t`Próxima até ${day(task.nextOn)}.`}</span>}</p></div>
      <div className="actions">{!task.stopped && <Dialog button={t`Registar como feita`} title={task.title}>{close => <Form submit={t`Registar como feita`} done={close} save={v => api(`/buildings/${id}/maintenance/${task.id}/done`, pack(v, ['date', 'note']))}>
        <Field label={t`Feita em`} name="date" type="date" max={today()} defaultValue={today()} required /><Field label={t`Nota (opcional)`} name="note" />
        <Field label={t`Relatório ou certificado (opcional)`} name="file" type="file" accept={file} hint={t`Fica também guardado nos documentos.`} /></Form>}</Dialog>}
        <Dialog button={t`Editar`} title={t`Editar manutenção`}>{close => <TaskForm id={id} task={task} done={close} />}</Dialog></div></header>
      {task.records.length > 0 && <table><tbody>{task.records.map(d => <tr key={d.id}><td style={{ width: '8rem' }}>{day(d.doneOn)}</td><td>{d.note ?? t`Feita`}{d.documentId && <small><a href={`/api/buildings/${id}/documents/${d.documentId}/file`} download>{t`Ver ficheiro`}</a></small>}</td></tr>)}</tbody></table>}</article>)}</>}</Loaded></section>
}

function TaskForm({ id, task, done }: { id: string; task?: Maintenance; done: () => void }) {
  const suppliers = useApi<Supplier[]>('/suppliers')
  return <Loaded query={suppliers}>{suppliers => <Form submit={t`Guardar manutenção`} done={done} save={v => api(`/buildings/${id}/maintenance${task ? `/${task.id}` : ''}`,
    { title: v.text('title'), everyMonths: Number(v.text('months')), nextOn: v.text('next'), supplierId: v.text('supplier') || null, stopped: v.checked('stopped') }, task ? 'PUT' : 'POST')}>
    <Field label={t`O que é preciso fazer`} name="title" placeholder={t`Revisão do elevador`} defaultValue={task?.title} required />
    <div className="pair"><Field label={t`Repete-se a cada (meses)`} name="months" type="number" min={1} max={240} defaultValue={task?.everyMonths ?? 12} required /><Field label={t`Próxima data`} name="next" type="date" defaultValue={task?.nextOn} required /></div>
    <Select label={t`Fornecedor`} name="supplier" defaultValue={task?.supplierId ?? ''} options={[['', t`Sem fornecedor`], ...suppliers.map(s => [s.id, s.name] as [string, string])]} />
    {task && <label className="check"><input type="checkbox" name="stopped" defaultChecked={task.stopped} />{t`Já não é preciso`}</label>}</Form>}</Loaded>
}

/* Announcements */

export function AnnouncementsTab({ id }: { id: string }) {
  const announcements = useApi<Announcement[]>(`/buildings/${id}/announcements`)
  const me = useMe()
  const [sent, setSent] = useState<{ emailed: number; failed: string[] }>()
  const remove = useSave((item: string) => api(`/buildings/${id}/announcements/${item}/remove`, {}))
  return <section><header><h2>{t`Avisos`}</h2><Dialog button={t`Novo aviso`} title={t`Novo aviso`} className="primary">{close => <Form submit={t`Publicar aviso`} done={(r: { emailed: number; failed: string[] }) => { setSent(r); close() }} save={v => api<{ emailed: number; failed: string[] }>(`/buildings/${id}/announcements`, { email: v.checked('email'), title: v.text('title'), text: v.text('text'), until: v.text('until') || null })}>
      <Field label={t`Título`} name="title" placeholder={t`Corte de água`} required /><Area label={t`Texto`} name="text" rows={5} required /><Field label={t`Mostrar até (opcional)`} name="until" type="date" min={today()} />
      {me.data?.emailEnabled && <label className="check"><input type="checkbox" name="email" />{t`Enviar também por e-mail aos condóminos`}</label>}</Form>}</Dialog></header>
    {sent && sent.emailed > 0 && <p className="notice" role="status">{t`Aviso enviado por e-mail a ${sent.emailed === 1 ? t`1 condómino` : t`${sent.emailed} condóminos`}.`}</p>}
    {sent && sent.failed.length > 0 && <p className="notice bad" role="alert">{t`O aviso foi publicado, mas não foi possível enviar o e-mail a: ${sent.failed.join(', ')}.`}</p>}
    <p>{t`Aparecem na primeira página da conta de cada condómino. Não servem de convocatória nem de aviso obrigatório por lei.`}</p>
    {remove.error && <p className="notice bad" role="alert">{remove.error.message}</p>}
    <Loaded query={announcements}>{list => list.length === 0 ? <p className="empty">{t`Ainda não há avisos.`}</p> : <>{list.map(a => <article key={a.id}><header className="title"><div><h3>{a.title}</h3>
      <p>{t`Publicado em ${day(a.publishedOn)}.${a.until && (a.until < today() ? t` Deixou de aparecer em ${day(a.until)}.` : t` Aparece até ${day(a.until)}.`)}`}</p></div>
      <button aria-label={t`Apagar ${a.title}`} onClick={() => confirm(t`Apagar ${a.title}?`) && remove.mutate(a.id)}>{t`Apagar`}</button></header><p className="text">{a.text}</p></article>)}</>}</Loaded></section>
}

export function MyAnnouncements() {
  const { data } = useApi<Announcement[]>('/my/announcements')
  return data && data.length > 0 ? <section aria-label={t`Avisos`}>{data.map(a => <div key={a.id} className="notice stack"><p><strong>{a.title}</strong><br />{a.building}, {day(a.publishedOn)}</p><p className="text">{a.text}</p></div>)}</section> : null
}
