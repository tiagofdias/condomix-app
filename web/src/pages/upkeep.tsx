import { useState } from 'react'
import { Link } from 'react-router'
import { api, day, incidentStates, today, type Announcement, type Incident, type Maintenance, type Supplier } from '../api'
import { Area, Dialog, Field, Form, Loaded, Select, useApi, useMe, useSave, type Values } from '../ui'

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
  return <p className="notice">{data.newIncidents > 0 && <Link to={`/condominios/${id}/ocorrencias`}>{data.newIncidents === 1 ? '1 ocorrência por responder' : `${data.newIncidents} ocorrências por responder`}</Link>}
    {data.newIncidents > 0 && data.dueMaintenance > 0 && ' e '}{data.dueMaintenance > 0 && <Link to={`/condominios/${id}/manutencao`}>{data.dueMaintenance === 1 ? '1 manutenção por fazer' : `${data.dueMaintenance} manutenções por fazer`}</Link>}</p>
}

/* Incidents */

function IncidentForm({ save, buildings, done }: { save: (form: FormData) => Promise<unknown>; buildings?: { id: string; name: string }[]; done: () => void }) {
  return <Form submit="Comunicar ocorrência" done={done} save={v => save(pack(v, ['title', 'description'], buildings ? { building: v.text('building') || buildings[0].id } : {}))}>
    {buildings && buildings.length > 1 && <Select label="Condomínio" name="building" options={buildings.map(b => [b.id, b.name])} />}
    <Field label="O que se passa" name="title" placeholder="Luz fundida no 2.º andar" required /><Area label="Mais detalhes (opcional)" name="description" />
    <Field label="Fotografia (opcional)" name="file" type="file" accept={image} hint="JPG ou PNG, até 10 MB." /></Form>
}

const IncidentText = ({ incident: i, mine }: { incident: Incident; mine?: boolean }) => <>{i.description && <p className="text">{i.description}</p>}
  {i.notes.length > 0 && <table><tbody>{i.notes.map(n => <tr key={n.id}><td style={{ width: '8rem' }}>{day(n.date)}</td><td><strong>{n.fromStaff ? 'Administração' : mine ? 'Eu' : i.person}</strong><p className="text">{n.text}</p></td></tr>)}</tbody></table>}</>

const state = (i: Incident) => i.status === 'Solved' ? `Resolvida em ${day(i.solvedOn!)}` : incidentStates[i.status]

export function IncidentsTab({ id }: { id: string }) {
  const incidents = useApi<Incident[]>(`/buildings/${id}/incidents`)
  return <section><header><h2>Ocorrências</h2><Dialog button="Nova ocorrência" title="Nova ocorrência" className="primary">{close => <IncidentForm done={close} save={form => api(`/buildings/${id}/incidents`, form)} />}</Dialog></header>
    <p>Avarias e problemas do prédio. Os condóminos também os comunicam na conta deles, e veem as respostas.</p>
    <Loaded query={incidents}>{list => list.length === 0 ? <p className="empty">Não há ocorrências.</p> : <>{list.map(i => <article key={i.id}><header className="title"><div><h3>{i.title}</h3>
      <p><strong className={i.status === 'New' ? 'alert' : ''}>{state(i)}</strong>. {i.person ? `Comunicada por ${i.person}` : 'Registada pela administração'} em {day(i.reportedOn)}. {i.documentId && <a href={`/api/buildings/${id}/documents/${i.documentId}/file`} download>Ver fotografia</a>}</p></div>
      <Dialog button="Responder" title={i.title}>{close => <Form submit="Guardar resposta" done={close} save={v => api(`/buildings/${id}/incidents/${i.id}/answer`, { status: v.text('status'), text: v.text('text') })}>
        <Select label="Estado" name="status" defaultValue={i.status === 'New' ? 'InProgress' : i.status} options={Object.entries(incidentStates)} />
        <Area label="Resposta" name="text" />{i.person && <p>{i.person} vê esta resposta na conta.</p>}</Form>}</Dialog></header>
      <IncidentText incident={i} /></article>)}</>}</Loaded></section>
}

export function MyIncidents() {
  const incidents = useApi<Incident[]>('/my/incidents')
  const buildings = useApi<{ id: string; name: string }[]>('/my/buildings')
  return <><header className="title"><h1>Ocorrências</h1>{buildings.data && buildings.data.length > 0 && <Dialog button="Comunicar ocorrência" title="Comunicar ocorrência" className="primary">{close => <IncidentForm buildings={buildings.data} done={close} save={form => api('/my/incidents', form)} />}</Dialog>}</header>
    <p>Comunique avarias e problemas nas partes comuns do prédio. Só a administração vê o que escrever aqui.</p>
    <Loaded query={incidents}>{list => list.length === 0 ? <p className="empty">Ainda não comunicou ocorrências.</p> : <>{list.map(i => <article key={i.id}><header className="title"><div><h2>{i.title}</h2><p><strong>{state(i)}</strong>. {i.building}, {day(i.reportedOn)}.</p></div>
      {i.status !== 'Solved' && <Dialog button="Escrever mensagem" title={i.title}>{close => <Form submit="Enviar mensagem" done={close} save={v => api(`/my/incidents/${i.id}/notes`, { text: v.text('text') })}><Area label="Mensagem" name="text" required /></Form>}</Dialog>}</header>
      <IncidentText incident={i} mine /></article>)}</>}</Loaded></>
}

/* Maintenance */

const every = (months: number) => months === 1 ? 'Todos os meses' : months % 12 === 0 ? months === 12 ? 'Todos os anos' : `De ${months / 12} em ${months / 12} anos` : `De ${months} em ${months} meses`

export function MaintenanceTab({ id }: { id: string }) {
  const tasks = useApi<Maintenance[]>(`/buildings/${id}/maintenance`)
  return <section><header><h2>Manutenção</h2><Dialog button="Nova manutenção" title="Nova manutenção" className="primary">{close => <TaskForm id={id} done={close} />}</Dialog></header>
    <p>Registe o que se repete, como a revisão do elevador, dos extintores ou do gás. Confirme com cada empresa de quanto em quanto tempo a lei obriga.</p>
    <Loaded query={tasks}>{list => list.length === 0 ? <p className="empty">Ainda não há manutenções.</p> : <>{list.map(t => <article key={t.id}><header className="title"><div><h3>{t.title}</h3>
      <p>{every(t.everyMonths)}{t.supplier && `, ${t.supplier}`}. {t.stopped ? 'Parada.' : <span className={t.daysLeft <= 30 ? 'alert' : ''}>{t.daysLeft < 0 ? `Devia ter sido feita até ${day(t.nextOn)}.` : `Próxima até ${day(t.nextOn)}.`}</span>}</p></div>
      <div className="actions">{!t.stopped && <Dialog button="Registar como feita" title={t.title}>{close => <Form submit="Registar como feita" done={close} save={v => api(`/buildings/${id}/maintenance/${t.id}/done`, pack(v, ['date', 'note']))}>
        <Field label="Feita em" name="date" type="date" max={today()} defaultValue={today()} required /><Field label="Nota (opcional)" name="note" />
        <Field label="Relatório ou certificado (opcional)" name="file" type="file" accept={file} hint="Fica também guardado nos documentos." /></Form>}</Dialog>}
        <Dialog button="Editar" title="Editar manutenção">{close => <TaskForm id={id} task={t} done={close} />}</Dialog></div></header>
      {t.records.length > 0 && <table><tbody>{t.records.map(d => <tr key={d.id}><td style={{ width: '8rem' }}>{day(d.doneOn)}</td><td>{d.note ?? 'Feita'}{d.documentId && <small><a href={`/api/buildings/${id}/documents/${d.documentId}/file`} download>Ver ficheiro</a></small>}</td></tr>)}</tbody></table>}</article>)}</>}</Loaded></section>
}

function TaskForm({ id, task, done }: { id: string; task?: Maintenance; done: () => void }) {
  const suppliers = useApi<Supplier[]>('/suppliers')
  return <Loaded query={suppliers}>{suppliers => <Form submit="Guardar manutenção" done={done} save={v => api(`/buildings/${id}/maintenance${task ? `/${task.id}` : ''}`,
    { title: v.text('title'), everyMonths: Number(v.text('months')), nextOn: v.text('next'), supplierId: v.text('supplier') || null, stopped: v.checked('stopped') }, task ? 'PUT' : 'POST')}>
    <Field label="O que é preciso fazer" name="title" placeholder="Revisão do elevador" defaultValue={task?.title} required />
    <div className="pair"><Field label="Repete-se a cada (meses)" name="months" type="number" min={1} max={240} defaultValue={task?.everyMonths ?? 12} required /><Field label="Próxima data" name="next" type="date" defaultValue={task?.nextOn} required /></div>
    <Select label="Fornecedor" name="supplier" defaultValue={task?.supplierId ?? ''} options={[['', 'Sem fornecedor'], ...suppliers.map(s => [s.id, s.name] as [string, string])]} />
    {task && <label className="check"><input type="checkbox" name="stopped" defaultChecked={task.stopped} />Já não é preciso</label>}</Form>}</Loaded>
}

/* Announcements */

export function AnnouncementsTab({ id }: { id: string }) {
  const announcements = useApi<Announcement[]>(`/buildings/${id}/announcements`)
  const me = useMe()
  const [sent, setSent] = useState<{ emailed: number; failed: string[] }>()
  const remove = useSave((item: string) => api(`/buildings/${id}/announcements/${item}/remove`, {}))
  return <section><header><h2>Avisos</h2><Dialog button="Novo aviso" title="Novo aviso" className="primary">{close => <Form submit="Publicar aviso" done={(r: { emailed: number; failed: string[] }) => { setSent(r); close() }} save={v => api<{ emailed: number; failed: string[] }>(`/buildings/${id}/announcements`, { email: v.checked('email'), title: v.text('title'), text: v.text('text'), until: v.text('until') || null })}>
      <Field label="Título" name="title" placeholder="Corte de água" required /><Area label="Texto" name="text" rows={5} required /><Field label="Mostrar até (opcional)" name="until" type="date" min={today()} />
      {me.data?.emailEnabled && <label className="check"><input type="checkbox" name="email" />Enviar também por e-mail aos condóminos</label>}</Form>}</Dialog></header>
    {sent && sent.emailed > 0 && <p className="notice" role="status">Aviso enviado por e-mail a {sent.emailed === 1 ? '1 condómino' : `${sent.emailed} condóminos`}.</p>}
    {sent && sent.failed.length > 0 && <p className="notice bad" role="alert">O aviso foi publicado, mas não foi possível enviar o e-mail a: {sent.failed.join(', ')}.</p>}
    <p>Aparecem na primeira página da conta de cada condómino. Não servem de convocatória nem de aviso obrigatório por lei.</p>
    {remove.error && <p className="notice bad" role="alert">{remove.error.message}</p>}
    <Loaded query={announcements}>{list => list.length === 0 ? <p className="empty">Ainda não há avisos.</p> : <>{list.map(a => <article key={a.id}><header className="title"><div><h3>{a.title}</h3>
      <p>Publicado em {day(a.publishedOn)}.{a.until && (a.until < today() ? ` Deixou de aparecer em ${day(a.until)}.` : ` Aparece até ${day(a.until)}.`)}</p></div>
      <button aria-label={`Apagar ${a.title}`} onClick={() => confirm(`Apagar ${a.title}?`) && remove.mutate(a.id)}>Apagar</button></header><p className="text">{a.text}</p></article>)}</>}</Loaded></section>
}

export function MyAnnouncements() {
  const { data } = useApi<Announcement[]>('/my/announcements')
  return data && data.length > 0 ? <section aria-label="Avisos">{data.map(a => <div key={a.id} className="notice stack"><p><strong>{a.title}</strong><br />{a.building}, {day(a.publishedOn)}</p><p className="text">{a.text}</p></div>)}</section> : null
}
