import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { api, choices, day, majorities, outcomes, thisYear, today, type AgendaItem, type Assembly, type AssemblySummary, type AttendanceRow, type Choice, type Majority, type NoticeEmail, type Presence } from '../api'
import { Area, Dialog, Field, Form, Loaded, Select, Table, useApi, useMe, type Values } from '../ui'

const hour = (time: string) => time.slice(0, 5).replace(':', 'h')
const status = (a: { noticeSentOn: string | null; closedOn: string | null; date: string }) =>
  a.closedOn ? 'Ata fechada' : !a.noticeSentOn ? 'Rascunho' : a.date > today() ? 'Convocada' : 'Ata por fechar'
const presences: Record<Presence, string> = { Absent: 'Ausente', Present: 'Presente', Represented: 'Representado' }
const plusDays = (date: string, days: number) => { const d = new Date(`${date}T12:00:00Z`); d.setUTCDate(d.getUTCDate() + days); return d.toISOString().slice(0, 10) }

export function AssembliesTab({ id }: { id: string }) {
  const assemblies = useApi<AssemblySummary[]>(`/buildings/${id}/assemblies`)
  const go = useNavigate()
  return <section><header><p>A lei pede uma assembleia na primeira quinzena de janeiro, para aprovar as contas e o orçamento. Pode ser até ao fim de março se o regulamento ou a maioria dos condóminos o permitir.</p>
    <Dialog button="Marcar assembleia" title="Marcar assembleia" className="primary">{() => <AssemblyForm building={id} done={a => go(`/assembleias/${a.id}`)} />}</Dialog></header>
    <Loaded query={assemblies}>{list => <Table head={['Data', 'Local', 'Estado']} empty="Ainda não há assembleias.">
      {list.map(a => <tr key={a.id}><td><Link to={`/assembleias/${a.id}`}>{day(a.date)}</Link><small>{hour(a.time)}</small></td><td>{a.place}</td><td>{status(a)}</td></tr>)}</Table>}</Loaded></section>
}

type Draft = { key: number; title: string; majority: Majority }

function AssemblyForm({ building, assembly, done }: { building?: string; assembly?: Assembly; done: (a: { id: string }) => void }) {
  const [items, setItems] = useState<Draft[]>(() => (assembly?.items ?? [
    { title: `Aprovação das contas de ${thisYear() - (today() < `${thisYear()}-07-01` ? 1 : 0)}`, majority: 'Simple' as const }, { title: `Aprovação do orçamento de ${thisYear() + (today() < `${thisYear()}-07-01` ? 0 : 1)}`, majority: 'Simple' as const },
    { title: 'Eleição da administração', majority: 'Simple' as const }, { title: 'Outros assuntos de interesse', majority: 'None' as const }]).map((i, key) => ({ key, title: i.title, majority: i.majority })))
  const change = (key: number, part: Partial<Draft>) => setItems(items.map(i => i.key === key ? { ...i, ...part } : i))
  const body = (v: Values) => ({ date: v.text('date'), time: `${v.text('time')}:00`, place: v.text('place'), onlineLink: v.text('link'), secondCall: v.text('secondCall'), items: items.map(({ title, majority }) => ({ title, majority })) })
  const update = (v: Values) => api(`/assemblies/${assembly!.id}`, body(v), 'PUT')
  const create = (v: Values) => api<{ id: string }>(`/buildings/${building}/assemblies`, body(v))
  return <Form submit={assembly ? 'Guardar alterações' : 'Marcar assembleia'} done={done} save={async v => assembly ? (await update(v), assembly) : create(v)}>
    <div className="pair"><Field label="Data" name="date" type="date" defaultValue={assembly?.date} required /><Field label="Hora" name="time" type="time" defaultValue={assembly?.time.slice(0, 5) ?? '20:30'} required /></div>
    <Field label="Local" name="place" defaultValue={assembly?.place} required />
    <Field label="Link da videochamada (opcional)" name="link" type="url" placeholder="https://" defaultValue={assembly?.onlineLink ?? ''} />
    <Select label="Segunda convocatória, se vier pouca gente" name="secondCall" defaultValue={assembly?.secondCall} options={[['WeekLater', 'Uma semana depois, à mesma hora'], ['HalfHourLater', '30 minutos depois, no mesmo dia']]} />
    <fieldset className="agenda"><legend>Ordem de trabalhos</legend><p>Só se pode decidir o que estiver aqui. Escolha a maioria que cada ponto exige. Na dúvida, confirme com um jurista.</p>
      {items.map((item, n) => <div className="point" key={item.key}><Field label={`Ponto ${n + 1}`} value={item.title} onChange={e => change(item.key, { title: e.target.value })} required />
        <Select label={`Votação do ponto ${n + 1}`} value={item.majority} onChange={e => change(item.key, { majority: e.target.value as Majority })} options={Object.entries(majorities)} /><small>{examples[item.majority]}</small>
        {items.length > 1 && <button type="button" onClick={() => setItems(items.filter(i => i.key !== item.key))}>Retirar ponto {n + 1}</button>}</div>)}
      <button type="button" onClick={() => setItems([...items, { key: Math.max(...items.map(i => i.key)) + 1, title: '', majority: 'Simple' }])}>Acrescentar ponto</button></fieldset>
  </Form>
}

const examples: Record<Majority, string> = {
  Simple: 'Contas, orçamento, administração e a maioria dos assuntos.', TwoThirds: 'Obras que mudem o aspeto do prédio, ou mudar o uso de uma fração.', Innovation: 'Obras que criem algo novo nas partes comuns.',
  NoOpposition: 'Dividir uma fração em duas.', Unanimous: 'Alterar o título constitutivo. Os ausentes podem responder depois.', None: 'Informações e conversa, sem decisão.',
}

/* The staff page follows the order of the meeting. */

export function AssemblyPage() {
  const { id = '' } = useParams()
  const assembly = useApi<Assembly>(`/assemblies/${id}`)
  const go = useNavigate()
  return <Loaded query={assembly}>{a => {
    const attended = a.attendance.some(r => r.presence !== 'Absent')
    return <><Link to={`/condominios/${a.buildingId}/assembleias`}>{a.building.name}</Link>
      <header className="title"><div><h1>Assembleia de {day(a.date)}</h1><p>{hour(a.time)}, {a.place}. {status(a)}.</p></div>
        {!a.closedOn && <Dialog button="Anular assembleia" title="Anular esta assembleia?">{() => <Form submit="Anular assembleia" save={() => api(`/assemblies/${id}/remove`, {})} done={() => go(`/condominios/${a.buildingId}/assembleias`)}>
          <p>A assembleia e o que já registou sobre ela são apagados.{a.noticeSentOn && ' Avise os condóminos que já receberam a convocatória.'}</p></Form>}</Dialog>}</header>
      <Notice a={a} />
      {a.noticeSentOn && a.date <= today() && <Attendance key={`${a.heldOnSecondCall}${attended}`} a={a} />}
      {attended && <section><h2>Votações</h2>{a.items.map(i => <ItemResult key={i.id} a={a} item={i} />)}</section>}
      {attended && <Minutes a={a} />}
      {a.closedOn && <Absent a={a} />}</>
  }}</Loaded>
}

function Notice({ a }: { a: Assembly }) {
  const me = useMe()
  return <section><header><h2>Convocatória</h2><div className="actions">
    {!a.noticeSentOn && <Dialog button="Editar" title="Editar assembleia">{close => <AssemblyForm assembly={a} done={close} />}</Dialog>}
    <Link className="button" to={`/assembleias/${a.id}/convocatoria`}>Ver e imprimir</Link>
    {me.data?.emailEnabled && !a.closedOn && a.date > today() && <Dialog button="Enviar por e-mail" title="Enviar a convocatória por e-mail">{close => <SendNotice a={a} close={close} />}</Dialog>}
    {!a.noticeSentOn && <Dialog button="Já enviei" title="Registar o envio" className="primary">{close => <Form submit="Registar envio" done={close} save={v => api(`/assemblies/${a.id}/send`, { sentOn: v.text('sentOn') })}>
      <p>Depois disto a convocatória deixa de se poder mudar e os condóminos com conta passam a vê-la.</p><Field label="Enviada em" name="sentOn" type="date" max={today()} defaultValue={today()} required /></Form>}</Dialog>}</div></header>
    {a.noticeSentOn ? <p className={a.lateNotice ? 'notice bad' : 'notice'}>Enviada em {day(a.noticeSentOn)}.{a.lateNotice && ` A lei pede 10 dias de antecedência, ou seja, até ${day(a.lastDayToSend)}. Um condómino pode contestar as decisões.`}</p>
      : <p className={a.lastDayToSend < today() ? 'notice bad' : 'notice'}>{a.lastDayToSend < today() ? `O prazo para enviar terminou em ${day(a.lastDayToSend)}. Escolha uma data mais tarde.` : `Envie até ${day(a.lastDayToSend)}, por carta registada ou entregue em mão com recibo assinado. O e-mail só serve para quem o pediu numa assembleia anterior.`}</p>}
    <ol>{a.items.map(i => <li key={i.id}>{i.title}{i.majority !== 'None' && <small>{majorities[i.majority]}</small>}</li>)}</ol>
    {a.noticeSentOn && <Deliveries a={a} />}</section>
}

function SendNotice({ a, close }: { a: Assembly; close: () => void }) {
  const owners = useApi<NoticeEmail[]>(`/assemblies/${a.id}/email`)
  const [failed, setFailed] = useState<string[]>([])
  if (failed.length > 0) return <p className="notice bad" role="alert">Não foi possível enviar a: {failed.join(', ')}. Tente mais tarde ou use carta registada. Os outros e-mails foram enviados.</p>
  return <Loaded query={owners}>{list => {
    const open = list.filter(p => !p.delivery)
    const ready = open.filter(p => p.email)
    if (ready.length === 0) return <p>Não há mais proprietários com e-mail na ficha.</p>
    return <Form submit="Enviar por e-mail" done={(r: { failed: string[] }) => r.failed.length ? setFailed(r.failed) : close()} save={v => api<{ failed: string[] }>(`/assemblies/${a.id}/email`, { people: ready.filter(p => v.checked(p.id)).map(p => p.id) })}>
      <p>Escolha só quem pediu a convocatória por e-mail numa assembleia anterior, com o endereço escrito na ata. Para os outros, a lei pede carta registada ou entrega em mão com recibo.</p>
      <div className="stack">{ready.map(p => <label key={p.id} className="check"><input type="checkbox" name={p.id} defaultChecked={p.before} /><span>{p.name}<small>{p.email}</small></span></label>)}</div>
      {!a.noticeSentOn && <p>Depois disto a convocatória deixa de se poder mudar.</p>}</Form>
  }}</Loaded>
}

/** The law asks owners to confirm the email. Without it, a letter is the safe way. */
function Deliveries({ a }: { a: Assembly }) {
  const { data } = useApi<NoticeEmail[]>(`/assemblies/${a.id}/email`)
  const sent = data?.filter(p => p.delivery) ?? []
  return sent.length === 0 ? null : <><h3>Enviadas por e-mail</h3>
    <p>Cada condómino tem de responder a dizer que recebeu. Se alguém não responder, envie-lhe também uma carta registada dentro do prazo.</p>
    <Table head={['Condómino', 'Enviada em', 'Confirmada em', '']} empty="">{sent.map(p => <tr key={p.id}><td>{p.name}</td><td>{day(p.delivery!.sentOn)}</td><td>{p.delivery!.confirmedOn ? day(p.delivery!.confirmedOn) : 'Por confirmar'}</td>
      <td className="end">{!p.delivery!.confirmedOn && <Dialog button="Confirmou" title={`Confirmação de ${p.name}`}>{close => <Form submit="Registar confirmação" done={close} save={v => api(`/assemblies/${a.id}/confirmed`, { personId: p.id, on: v.text('on') })}>
        <Field label="Respondeu em" name="on" type="date" min={p.delivery!.sentOn} max={today()} defaultValue={today()} required /></Form>}</Dialog>}</td></tr>)}</Table></>
}

function Attendance({ a }: { a: Assembly }) {
  // Before the first save there are no rows yet, so the units come from the building.
  const units = useApi<{ id: string; label: string; permilage: number; owner: { name: string } | null }[]>(`/buildings/${a.buildingId}/units`)
  const known = new Map(a.attendance.map(r => [r.unitId, r]))
  const [chosen, setChosen] = useState<Record<string, Presence>>(() => Object.fromEntries(a.attendance.map(r => [r.unitId, r.presence])))
  if (a.closedOn) return <section><h2>Presenças</h2><PresenceTable rows={a.attendance} /></section>
  return <Loaded query={units}>{units => {
    const owned = units.filter(u => u.owner || known.has(u.id))
    const present = owned.filter(u => (chosen[u.id] ?? 'Absent') !== 'Absent').reduce((sum, u) => sum + u.permilage, 0)
    return <section><h2>Presenças</h2><Form submit="Guardar presenças" save={v => api(`/assemblies/${a.id}/attendance`, { secondCall: v.text('call') === 'second',
      units: owned.map(u => ({ unitId: u.id, presence: chosen[u.id] ?? 'Absent', representative: v.text(`by-${u.id}`) || null })) }, 'PUT')}>
      <Select label="A assembleia realizou-se" name="call" defaultValue={a.heldOnSecondCall ? 'second' : 'first'} options={[['first', 'À primeira convocatória'], ['second', a.secondCall === 'WeekLater' ? `À segunda, em ${day(plusDays(a.date, 7))}` : 'À segunda, 30 minutos depois']]} />
      <Table head={['Fração', 'Condómino', ['Permilagem', 'number'], 'Presença']} empty="Este condomínio não tem frações com proprietário.">
        {owned.map(u => <tr key={u.id}><td>{u.label}</td><td>{known.get(u.id)?.person ?? u.owner?.name}</td><td className="number">{u.permilage.toLocaleString('pt-PT')}</td>
          <td className="stack"><select aria-label={`Presença de ${u.label}`} value={chosen[u.id] ?? 'Absent'} onChange={e => setChosen({ ...chosen, [u.id]: e.target.value as Presence })}>{Object.entries(presences).map(([k, name]) => <option key={k} value={k}>{name}</option>)}</select>
            {chosen[u.id] === 'Represented' && <input name={`by-${u.id}`} aria-label={`Quem representa ${u.label}`} placeholder="Nome de quem representa" defaultValue={known.get(u.id)?.representative ?? ''} required />}</td></tr>)}</Table>
      <p>Estão representados <strong>{present.toLocaleString('pt-PT')}</strong> de 1000. {present > 500 ? 'Chega para decidir à primeira convocatória.' : present >= 250 ? 'Só chega para decidir à segunda convocatória.' : 'Não chega para decidir, nem à segunda convocatória.'}</p></Form></section>
  }}</Loaded>
}

const PresenceTable = ({ rows }: { rows: AttendanceRow[] }) => <Table head={['Fração', 'Condómino', ['Permilagem', 'number'], 'Presença']} empty="Ainda não há presenças.">
  {rows.map(r => <tr key={r.unitId}><td>{r.unit}</td><td>{r.person}</td><td className="number">{r.permilage.toLocaleString('pt-PT')}</td><td>{presences[r.presence]}{r.representative && <small>por {r.representative}</small>}</td></tr>)}</Table>

const count = (i: AgendaItem) => `${i.inFavour} votos a favor, ${i.against} contra e ${i.abstained} abstenções`

function ItemResult({ a, item }: { a: Assembly; item: AgendaItem }) {
  const present = a.attendance.filter(r => r.presence !== 'Absent')
  return <div className="stack"><header className="title"><div><h3>{item.position}. {item.title}</h3>
    <p>{item.votes.length > 0 ? <><strong>{item.outcome && outcomes[item.outcome]}</strong>: {count(item)}. Exige: {majorities[item.majority].toLowerCase()}.</> : item.majority === 'None' ? 'Sem votação.' : `Por votar. Exige: ${majorities[item.majority].toLowerCase()}.`}</p>
    {item.notes && <p>{item.notes}</p>}</div>
    {!a.closedOn && <Dialog button={item.votes.length > 0 || item.notes ? 'Editar' : 'Registar'} title={item.title} className={item.votes.length > 0 || item.majority === 'None' ? '' : 'primary'}>{close => <ItemForm a={a} item={item} present={present} done={close} />}</Dialog>}</header></div>
}

function ItemForm({ a, item, present, done }: { a: Assembly; item: AgendaItem; present: AttendanceRow[]; done: () => void }) {
  const [votes, setVotes] = useState<Record<string, Choice | ''>>(() => Object.fromEntries(present.map(r => [r.unitId, item.votes.find(v => v.unitId === r.unitId)?.choice ?? ''])))
  const voting = item.majority !== 'None'
  return <Form submit="Guardar ponto" done={done} save={v => api(`/assemblies/${a.id}/items/${item.id}`, { notes: v.text('notes'), votes: voting ? Object.entries(votes).map(([unitId, choice]) => ({ unitId, choice })) : [] }, 'PUT')}>
    <Area label="O que foi discutido e decidido" name="notes" defaultValue={item.notes} />
    {voting && <><button type="button" onClick={() => setVotes(Object.fromEntries(present.map(r => [r.unitId, 'For'])))}>Todos a favor</button>
      {present.map(r => <Select key={r.unitId} label={`${r.unit}, ${r.person} (${r.votes} votos)`} required value={votes[r.unitId]} onChange={e => setVotes({ ...votes, [r.unitId]: e.target.value as Choice })} options={[['', 'Escolha o voto'], ...Object.entries(choices)]} />)}</>}
  </Form>
}

function Minutes({ a }: { a: Assembly }) {
  return <section><header><h2>Ata</h2><div className="actions"><Link className="button" to={`/assembleias/${a.id}/ata`}>Ver e imprimir</Link>
    {!a.closedOn && <Dialog button="Fechar ata" title="Fechar a ata" className="primary">{close => <Form submit="Fechar ata" done={close} save={v => api(`/assemblies/${a.id}/close`, { chair: v.text('chair') })}>
      <p>Depois de fechada, a ata não se pode mudar, e os condóminos com conta passam a vê-la.</p><Field label="Quem presidiu à assembleia" name="chair" required />
      <label className="check"><input type="checkbox" required /> A ata foi lida e aprovada</label></Form>}</Dialog>}</div></header>
    <p>{a.closedOn ? `Fechada em ${day(a.closedOn)}. Tem de ser assinada por quem presidiu e por todos os presentes, à mão, com assinatura eletrónica qualificada, ou com um e-mail de cada um a dizer que concorda.` : 'Registe as votações, leia a ata aos presentes e feche-a.'}</p></section>
}

function Absent({ a }: { a: Assembly }) {
  const absent = [...new Map(a.attendance.filter(r => r.presence === 'Absent').map(r => [r.personId, r])).values()]
  const open = a.items.filter(i => i.majority === 'Unanimous')
  if (absent.length === 0) return null
  return <section><h2>Comunicar aos ausentes</h2><p>Envie a ata até {day(a.lastDayToInform)}, por carta registada com aviso de receção. O e-mail só serve para quem o pediu numa assembleia anterior.{open.length > 0 && ' Nos pontos por unanimidade, quem não responder em 90 dias conta como estando a favor.'}</p>
    <Table head={['Condómino', 'Recebeu em', ...(open.length > 0 ? ['Resposta'] : []), '']} empty="">
      {absent.map(r => <tr key={r.personId}><td>{r.person}</td><td>{r.informedOn ? day(r.informedOn) : 'Ainda não registado'}</td>
        {open.length > 0 && <td>{open.map(i => { const vote = i.votes.find(v => v.unitId === r.unitId); return <div key={i.id}>Ponto {i.position}: {vote ? choices[vote.choice].toLowerCase() : r.answerUntil ? `sem resposta, prazo até ${day(r.answerUntil)}` : 'sem resposta'}</div> })}</td>}
        <td className="end"><Dialog button="Registar receção" title={`Receção por ${r.person}`}>{close => <Form submit="Guardar data" done={close} save={v => api(`/assemblies/${a.id}/informed`, { personId: r.personId, on: v.text('on') })}>
          <Field label="Recebeu a ata em" name="on" type="date" min={a.heldOn} max={today()} defaultValue={r.informedOn ?? today()} required /></Form>}</Dialog>
          {r.informedOn && open.filter(i => !i.votes.some(v => v.unitId === r.unitId)).map(i => <Dialog key={i.id} button={`Resposta ao ponto ${i.position}`} title={i.title}>{close => <Form submit="Registar resposta" done={close} save={v => api(`/assemblies/${a.id}/answers`, { itemId: i.id, personId: r.personId, choice: v.text('choice') })}>
            <p>Registe a resposta que {r.person} deu por escrito. Não se pode mudar depois.</p><Select label="Resposta" name="choice" options={[['For', 'A favor'], ['Against', 'Contra']]} /></Form>}</Dialog>)}</td></tr>)}</Table></section>
}

/* Documents to print, sign and send. Owners read the same ones. */

const Print = () => <button className="primary noprint" onClick={() => print()}>Imprimir ou guardar em PDF</button>
const where = (a: Assembly) => `${a.building.name}, ${a.building.address}, ${a.building.postalCode} ${a.building.city}, NIF ${a.building.nif}`
const long = (date: string) => new Date(`${date}T12:00:00Z`).toLocaleDateString('pt-PT', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' })
const Back = ({ id, owner }: { id: string; owner: boolean }) => <Link className="noprint" to={owner ? '/assembleias' : `/assembleias/${id}`}>Voltar {owner ? 'às assembleias' : 'à assembleia'}</Link>

export function NoticePage({ source = '/assemblies' }: { source?: string }) {
  const { id = '' } = useParams()
  const assembly = useApi<Assembly>(`${source}/${id}`)
  return <Loaded query={assembly}>{a => <><Back id={id} owner={source !== '/assemblies'} />
    <article className="document"><header className="title"><h1>Convocatória</h1><Print /></header>
      <p>{where(a)}</p>
      <p>Nos termos do artigo 1432.º do Código Civil, convocam-se os condóminos para a assembleia que se realiza no dia <strong>{long(a.date)}</strong>, às <strong>{hour(a.time)}</strong>, no seguinte local: <strong>{a.place}</strong>. A ordem de trabalhos é a seguinte:</p>
      <ol>{a.items.map(i => <li key={i.id}>{i.title}{i.majority === 'Unanimous' && ' (exige a aprovação por unanimidade)'}</li>)}</ol>
      {a.onlineLink && <p>Também pode participar por videochamada: <a href={a.onlineLink}>{a.onlineLink}</a></p>}
      <p>{a.secondCall === 'WeekLater' ? `Se não comparecerem condóminos suficientes, a assembleia realiza-se em segunda convocatória no dia ${long(plusDays(a.date, 7))}, à mesma hora e no mesmo local.` : 'Se não comparecerem condóminos suficientes, a assembleia realiza-se em segunda convocatória 30 minutos depois, no mesmo local.'} Nesse caso decide por maioria dos votos dos presentes, desde que representem pelo menos um quarto do valor total do prédio.</p>
      <p>Quem não puder ir pode fazer-se representar, com a procuração abaixo.</p>
      <p>{a.building.city}, {long(a.noticeSentOn ?? today())}</p><p className="signature">Pela administração, {a.company}</p>
      <section className="slip"><h2>Procuração</h2><p>Eu, ______________________________________________, proprietário da fração ____________, do condomínio {a.building.name}, dou poderes a ______________________________________________ para me representar e votar na assembleia de {long(a.date)} e na sua segunda convocatória.</p>
        <p>Data: ____ / ____ / ________</p><p className="signature">Assinatura</p></section></article></>}</Loaded>
}

export function MinutesPage({ source = '/assemblies' }: { source?: string }) {
  const { id = '' } = useParams()
  const assembly = useApi<Assembly>(`${source}/${id}`)
  return <Loaded query={assembly}>{a => {
    const [here, away] = [a.attendance.filter(r => r.presence !== 'Absent'), a.attendance.filter(r => r.presence === 'Absent')]
    const signers = [...new Set(here.map(r => r.representative ?? r.person))]
    return <><Back id={id} owner={source !== '/assemblies'} />
      <article className="document"><header className="title"><h1>Ata da assembleia de {long(a.heldOn)}</h1><Print /></header>
        {!a.closedOn && <p className="notice">Rascunho: a ata ainda não está fechada.</p>}
        <p>No dia {long(a.heldOn)}, reuniu a assembleia de condóminos de {where(a)}, no seguinte local: {a.place}. Realizou-se em {a.heldOnSecondCall ? 'segunda' : 'primeira'} convocatória.{a.chair && ` Presidiu ${a.chair}.`}</p>
        <section><h2>Presentes e representados</h2><PresenceTable rows={here} /><p>No total, {here.reduce((sum, r) => sum + r.permilage, 0).toLocaleString('pt-PT')} de 1000 do valor do prédio.</p></section>
        <section><h2>Ausentes</h2><p>{away.length === 0 ? 'Não houve ausentes.' : `${away.map(r => `${r.unit}, ${r.person}`).join('; ')}.`}</p></section>
        <section><h2>Ordem de trabalhos</h2>{a.items.map(i => <div className="stack" key={i.id}><h3>{i.position}. {i.title}</h3>{i.notes && <p>{i.notes}</p>}
          {i.outcome && i.majority !== 'None' && <><p><strong>{outcomes[i.outcome]}</strong>, com {count(i)}.</p>{i.against + i.abstained > 0 && <p>{(['Against', 'Abstain'] as const).map(c => [c, here.filter(r => i.votes.some(v => v.unitId === r.unitId && v.choice === c))] as const).filter(([, rows]) => rows.length > 0)
            .map(([c, rows]) => `${choices[c]}: ${rows.map(r => `${r.unit}, ${r.person}`).join('; ')}.`).join(' ')}</p>}</>}</div>)}</section>
        {a.closedOn && <p>A ata foi lida e aprovada, e vai ser assinada por quem presidiu e pelos condóminos presentes.</p>}
        <div className="signatures"><p className="signature">{a.chair ?? 'Quem presidiu'}, presidente</p>{signers.map(name => <p className="signature" key={name}>{name}</p>)}</div></article></>
  }}</Loaded>
}

export function MyAssemblies() {
  const assemblies = useApi<AssemblySummary[]>('/my/assemblies')
  return <><h1>Assembleias</h1><Loaded query={assemblies}>{list => <Table head={['Data', 'Condomínio', 'Local', '']} empty="Ainda não há assembleias marcadas.">
    {list.map(a => <tr key={a.id}><td>{day(a.date)}<small>{hour(a.time)}</small></td><td>{a.building}</td><td>{a.place}</td>
      <td className="end"><Link to={`/assembleias/${a.id}/convocatoria`}>Convocatória</Link>{a.closedOn && <Link to={`/assembleias/${a.id}/ata`}>Ata</Link>}</td></tr>)}</Table>}</Loaded></>
}
