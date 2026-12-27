import { Link, NavLink, useNavigate, useParams } from 'react-router'
import { useState } from 'react'
import { api, day, money, months, parseNumber, thisYear, today, unitTypes, typed, type BankLine, type Budget, type Building, type BuildingSummary, type Debt, type Person, type Unit } from '../api'
import { Amount, Dialog, Field, Form, Loaded, Select, Table, useApi, useSave } from '../ui'
import { BooksTab, ExpensesTab } from './accounting'
import { AssembliesTab } from './assemblies'
import { InsuranceTab, PendingStatements, StatementsSection } from './compliance'
import { CasesTab } from './cases'
import { DocumentsTab, WorksTab } from './documents'
import { Alerts, AnnouncementsTab, IncidentsTab, MaintenanceTab } from './upkeep'
import { Facade } from './facade'
import { YearTable } from './ledger'
import { PersonForm } from './people'
import { locale, t } from '../lang'

export function BuildingsPage() {
  const buildings = useApi<BuildingSummary[]>('/buildings')
  const go = useNavigate()
  return <>
    <header className="title"><h1>{t`Condomínios`}</h1>
      <Dialog button={t`Novo condomínio`} title={t`Novo condomínio`} className="primary">{() => <BuildingForm done={b => go(`/condominios/${b.id}/fracoes`)} />}</Dialog></header>
    <Loaded query={buildings}>{list => {
      const [active, archived] = [list.filter(b => !b.archived), list.filter(b => b.archived)]
      return <>
        {active.length === 0 ? <p className="empty">{t`Comece por adicionar o primeiro condomínio. Depois junta as frações e aprova o orçamento.`}</p> : <BuildingList list={active} />}
        {archived.length > 0 && <section><h2>{t`Arquivados`}</h2><BuildingList list={archived} /></section>}</>
    }}</Loaded>
  </>
}

const BuildingList = ({ list }: { list: BuildingSummary[] }) => <ul className="buildings">{list.map(b => <li key={b.id}>
  <Link to={`/condominios/${b.id}`}><strong>{b.name}</strong><span>{b.address}, {b.city}</span>
    <span>{b.units} {b.units === 1 ? t`fração` : t`frações`}{b.permilage !== 1000 && t`, faltam ${1000 - b.permilage} de permilagem`}</span></Link>
  <div className="actions">{b.archived ? <Restore id={b.id} /> : <>
    <Dialog button={t`Editar`} title={t`Editar ${b.name}`}>{close => <EditBuilding id={b.id} done={close} />}</Dialog>
    <Dialog button={b.hasRecords ? t`Arquivar` : t`Apagar`} title={`${b.hasRecords ? t`Arquivar` : t`Apagar`} ${b.name}?`}>{close => <Form submit={b.hasRecords ? t`Arquivar condomínio` : t`Apagar condomínio`} done={close} save={() => api(`/buildings/${b.id}/remove`, {})}>
      <p>{b.hasRecords ? t`Este condomínio tem movimentos de dinheiro, por isso não se apaga. Sai da lista e deixa de emitir quotas, mas o histórico mantém-se e pode repô-lo quando quiser.`
        : t`O condomínio e as suas frações são apagados para sempre. As pessoas mantêm-se.`}</p></Form>}</Dialog></>}</div></li>)}</ul>

function EditBuilding({ id, done }: { id: string; done: () => void }) {
  const building = useApi<Building>(`/buildings/${id}`)
  return <Loaded query={building}>{b => <BuildingForm building={b} done={done} />}</Loaded>
}

function Restore({ id }: { id: string }) {
  const restore = useSave(() => api(`/buildings/${id}/restore`, {}))
  return <><button disabled={restore.isPending} onClick={() => restore.mutate(undefined)}>{t`Repor`}</button>{restore.error && <small className="alert" role="alert">{restore.error.message}</small>}</>
}

function BuildingForm({ building, done }: { building?: Building; done: (b: Building) => void }) {
  return <Form submit={building ? t`Guardar alterações` : t`Criar condomínio`} done={done} save={v => api<Building>(building ? `/buildings/${building.id}` : '/buildings', {
    name: v.text('name'), address: v.text('address'), postalCode: v.text('postalCode'), city: v.text('city'), nif: v.text('nif'), iban: v.text('iban'), dueDay: Number(v.text('dueDay')),
  }, building ? 'PUT' : 'POST')}>
    <Field label={t`Nome`} name="name" defaultValue={building?.name} required />
    <Field label={t`Morada`} name="address" defaultValue={building?.address} required />
    <div className="pair"><Field label={t`Código postal`} name="postalCode" placeholder="0000-000" pattern="\d{4}-\d{3}" defaultValue={building?.postalCode} required />
      <Field label={t`Localidade`} name="city" defaultValue={building?.city} required /></div>
    <Field label={t`NIF do condomínio`} name="nif" inputMode="numeric" maxLength={9} defaultValue={building?.nif} required />
    <Field label={t`IBAN`} name="iban" defaultValue={building?.iban} hint={t`Os condóminos veem este IBAN para pagar as quotas.`} required />
    <Field label={t`Dia de vencimento das quotas`} name="dueDay" type="number" min={1} max={28} defaultValue={building?.dueDay ?? 8} required />
  </Form>
}

/** Twelve pages in one row do not fit a screen, so they are grouped by what people come to do. */
const groups: [string, Record<string, string>][] = [
  [t`Dinheiro`, { quotas: t`Quotas`, dividas: t`Dívidas`, banco: t`Banco`, despesas: t`Despesas`, contas: t`Contas`, contabilidade: t`Contabilidade` }],
  [t`Prédio`, { fracoes: t`Frações`, ocorrencias: t`Ocorrências`, manutencao: t`Manutenção`, obras: t`Obras`, seguros: t`Seguros` }],
  [t`Condóminos`, { avisos: t`Avisos`, assembleias: t`Assembleias`, documentos: t`Documentos`, processos: t`Processos` }],
]

export function BuildingPage() {
  const { id = '', tab = 'quotas' } = useParams()
  const building = useApi<Building>(`/buildings/${id}`)
  const pages = { quotas: QuotasTab, fracoes: UnitsTab, dividas: DebtsTab, banco: BankTab, despesas: ExpensesTab, contas: AccountsTab, contabilidade: BooksTab, assembleias: AssembliesTab, seguros: InsuranceTab, obras: WorksTab, documentos: DocumentsTab, processos: CasesTab, ocorrencias: IncidentsTab, manutencao: MaintenanceTab, avisos: AnnouncementsTab }
  const Page = pages[tab as keyof typeof pages] ?? QuotasTab
  return <Loaded query={building}>{b => <>
    <header className="title"><div><h1>{b.name}</h1><p>{b.address}, {b.postalCode} {b.city}</p></div><Dialog button={t`Editar dados`} title={t`Editar condomínio`}>{close => <BuildingForm building={b} done={close} />}</Dialog></header>
    {b.archived && <div className="notice title"><p>{t`Este condomínio está arquivado e não emite quotas.`}</p><Restore id={id} /></div>}
    <PendingStatements id={id} />
    <Alerts id={id} />
    <div className="menu"><nav className="groups" aria-label={t`Áreas do condomínio`}>{groups.map(([name, tabs]) => <Link key={name} to={`/condominios/${id}/${Object.keys(tabs)[0]}`} className={tab in tabs ? 'active' : ''} aria-current={tab in tabs ? 'true' : undefined}>{name}</Link>)}</nav>
      <nav className="tabs" aria-label={t`Condomínio`}>{Object.entries((groups.find(([, tabs]) => tab in tabs) ?? groups[0])[1]).map(([key, name]) => <NavLink key={key} to={`/condominios/${id}/${key}`} className={tab === key ? 'active' : ''} aria-current={tab === key ? 'page' : undefined}>{name}</NavLink>)}</nav></div>
    <Page id={id} />
  </>}</Loaded>
}

export function YearPicker({ year, set }: { year: number; set: (year: number) => void }) {
  return <div className="year" role="group" aria-label={t`Ano`}><button aria-label={t`Ano anterior`} onClick={() => set(year - 1)}>‹</button><strong aria-live="polite">{year}</strong><button aria-label={t`Ano seguinte`} onClick={() => set(year + 1)}>›</button></div>
}

function QuotasTab({ id }: { id: string }) {
  const [year, setYear] = useState(thisYear())
  const issue = useSave(() => api<{ issued: number; withoutOwner: number }>(`/buildings/${id}/issue-quotas`, {}))
  return <section>
    <header><YearPicker year={year} set={setYear} />
      <div className="actions"><Dialog button={t`Quota extra`} title={t`Quota extra`}>{close => <Form submit={t`Lançar quota extra`} done={close} save={v => api(`/buildings/${id}/extra-charges`, { description: v.text('description'), amount: parseNumber(v.text('amount')), dueDate: v.text('dueDate') })}>
        <p>{t`O valor total é dividido por todas as frações, segundo a permilagem.`}</p>
        <Field label={t`Motivo`} name="description" placeholder={t`Obras na cobertura`} required /><Amount label={t`Valor total`} name="amount" /><Field label={t`Data limite`} name="dueDate" type="date" required />
      </Form>}</Dialog>
        <button className="primary" disabled={issue.isPending} onClick={() => issue.mutate(undefined)}>{t`Emitir quotas em falta`}</button></div></header>
    {issue.error && <p className="notice bad" role="alert">{issue.error.message}</p>}
    {issue.data && <p className="notice" role="status">{issue.data.issued === 0 ? t`Não havia quotas por emitir.` : issue.data.issued === 1 ? t`Foi emitida 1 quota.` : t`Foram emitidas ${issue.data.issued} quotas.`}{issue.data.withoutOwner > 0 && t` ${issue.data.withoutOwner} ficaram por emitir porque a fração não tinha proprietário nessa data.`}</p>}
    <Facade id={id} year={year} />
  </section>
}

function UnitForm({ building, unit, done }: { building: string; unit?: Unit; done: () => void }) {
  return <Form submit={unit ? t`Guardar alterações` : t`Adicionar fração`} done={done} save={v => api(unit ? `/units/${unit.id}` : `/buildings/${building}/units`, { label: v.text('label'), type: v.text('type'), permilage: parseNumber(v.text('permilage')) }, unit ? 'PUT' : 'POST')}>
    <Field label={t`Identificação`} name="label" placeholder={t`1.º Esq`} defaultValue={unit?.label} required />
    <Select label={t`Tipo`} name="type" options={Object.entries(unitTypes)} defaultValue={unit?.type} />
    <Amount label={t`Permilagem`} name="permilage" defaultValue={unit && typed(String(unit.permilage))} hint={unit ? t`Só muda os orçamentos que aprovar a partir de agora.` : t`Está no título constitutivo. Todas as frações somam 1000.`} />
  </Form>
}

function OwnerForm({ unit, done }: { unit: Unit; done: () => void }) {
  const people = useApi<Person[]>('/people')
  const [adding, setAdding] = useState(false)
  const [chosen, setChosen] = useState('')
  if (adding) return <PersonForm done={p => { setChosen(p.id); setAdding(false) }} />
  return <Loaded query={people}>{list => <Form submit={t`Guardar proprietário`} done={done} save={v => api(`/units/${unit.id}/owner`, { personId: v.text('person'), from: v.text('from') })}>
    {unit.owner && <p>{t`As quotas já emitidas continuam em nome de ${unit.owner.name}.`}</p>}
    <Select label={t`Proprietário`} name="person" value={chosen} onChange={e => setChosen(e.target.value)} required options={[['', t`Escolha uma pessoa`], ...list.filter(p => p.id !== unit.owner?.id).map(p => [p.id, p.name] as [string, string])]} />
    <button type="button" onClick={() => setAdding(true)}>{t`Adicionar pessoa nova`}</button>
    <Field label={t`Proprietário desde`} name="from" type="date" defaultValue={unit.owner ? today() : `${thisYear()}-01-01`} required />
  </Form>}</Loaded>
}

function UnitsTab({ id }: { id: string }) {
  const units = useApi<Unit[]>(`/buildings/${id}/units`)
  return <Loaded query={units}>{list => {
    const total = Math.round(list.reduce((sum, u) => sum + u.permilage, 0) * 1000) / 1000
    return <section><header><p>{t`Permilagem: `}<strong>{total.toLocaleString(locale)}</strong>{t` de 1000${total !== 1000 && list.length > 0 && t`. Complete-a para poder aprovar o orçamento.`}`}</p>
      <Dialog button={t`Nova fração`} title={t`Nova fração`} className="primary">{close => <UnitForm building={id} done={close} />}</Dialog></header>
      <Table head={[t`Fração`, t`Proprietário`, [t`Permilagem`, 'number'], t`Referência`, '']} empty={t`Adicione as frações deste condomínio.`}>
        {list.map(u => <tr key={u.id}><td><Link to={`/fracoes/${u.id}`}>{u.label}</Link><small>{unitTypes[u.type]}</small></td><td>{u.owner?.name ?? t`Sem proprietário`}</td>
          <td className="number">{u.permilage.toLocaleString(locale)}</td><td>{u.paymentReference}</td>
          <td className="end"><Dialog button={u.owner ? t`Mudar proprietário` : t`Definir proprietário`} title={t`Proprietário de ${u.label}`}>{close => <OwnerForm unit={u} done={close} />}</Dialog>
            <Dialog button={t`Editar`} title={u.label}>{close => <UnitForm building={id} unit={u} done={close} />}</Dialog></td></tr>)}
      </Table></section>
  }}</Loaded>
}

function DebtsTab({ id }: { id: string }) {
  const debts = useApi<Debt[]>(`/buildings/${id}/debts`)
  return <><Loaded query={debts}>{list => <section>
    {list.length > 0 && <p>{t`Total em atraso: `}<strong>{money(list.reduce((sum, d) => sum + d.total, 0))}</strong>{t`. Quando a dívida chega a ${money(list[0].legalMinimum)}, a lei dá ao administrador 90 dias, desde o primeiro incumprimento, para agir em tribunal, salvo se a assembleia decidir outra coisa (Decreto-Lei 268/94, artigo 6.º).`}</p>}
    <Table head={[t`Fração`, t`Devedor`, [t`Em dívida`, 'number'], [t`Juros por lançar`, 'number'], t`Desde`, t`Prazo para agir`, '']} empty={t`Não há quotas em atraso.`}>
      {list.map(d => <tr key={d.unitId + d.personId}><td><Link to={`/fracoes/${d.unitId}`}>{d.unitLabel}</Link></td><td>{d.personName}</td><td className="number">{money(d.total)}</td><td className="number">{money(d.interest)}</td>
        <td>{day(d.oldestDueDate)}<small>{t`${d.daysLate} ${d.daysLate === 1 ? t`dia` : t`dias`} de atraso`}</small></td>
        {d.hasCase ? <td>{t`Processo aberto`}<small><Link to={`/condominios/${id}/processos`}>{t`Ver processos`}</Link></small></td> : d.total < d.legalMinimum ? <td>{t`Sem prazo`}<small>{t`Abaixo do valor mínimo`}</small></td> : <td className={d.daysToLegalDeadline <= 15 ? 'alert' : ''}>{day(d.legalDeadline)}<small>{d.daysToLegalDeadline < 0 ? t`Prazo ultrapassado` : d.daysToLegalDeadline === 0 ? t`Termina hoje` : t`Faltam ${d.daysToLegalDeadline} ${d.daysToLegalDeadline === 1 ? t`dia` : t`dias`}`}</small></td>}
        <td className="end"><LateCharges id={id} debt={d} /></td></tr>)}
    </Table></section>}</Loaded><StatementsSection id={id} /></>
}

function LateCharges({ id, debt: d }: { id: string; debt: Debt }) {
  const path = `/buildings/${id}/debts/${d.unitId}/${d.personId}`
  return <>{d.interest > 0 && <Dialog button={t`Lançar juros`} title={t`Lançar juros a ${d.personName}`}>{close => <Form submit={t`Lançar juros`} done={close} save={() => api(`${path}/interest`, {})}>
      <p>{t`São `}<strong>{money(d.interest)}</strong>{t` até hoje, à taxa legal de 4% ao ano, sobre as quotas que ainda estão por pagar. Ficam na conta do condómino e na contabilidade.`}</p></Form>}</Dialog>} <Dialog button={t`Multa`} title={t`Multa a ${d.personName}`}>{close =>
    <Form submit={t`Lançar multa`} done={close} save={v => api(`${path}/penalty`, { amount: parseNumber(v.text('amount')), dueDate: v.text('due'), reason: v.text('reason') })}>
      <p>{t`Só pode cobrar multas aprovadas em assembleia ou previstas no regulamento (Decreto-Lei 268/94, artigo 6.º). A lei também limita o total de multas por ano. Confirme o limite antes de lançar.`}</p>
      <Field label={t`Onde foi aprovada`} name="reason" placeholder={t`Assembleia de 10/01/2026, ponto 4`} required />
      <div className="pair"><Amount label={t`Valor`} name="amount" /><Field label={t`Data limite`} name="due" type="date" min={today()} defaultValue={today()} required /></div></Form>}</Dialog></>
}

function BankTab({ id }: { id: string }) {
  const lines = useApi<BankLine[]>(`/buildings/${id}/bank`)
  const units = useApi<Unit[]>(`/buildings/${id}/units`)
  const upload = useSave(async (file: File) => {
    const bytes = await file.arrayBuffer()
    // Older bank files are not UTF-8.
    let csv: string
    try { csv = new TextDecoder('utf-8', { fatal: true }).decode(bytes) } catch { csv = new TextDecoder('windows-1252').decode(bytes) }
    return api<{ added: number; repeated: number; debits: number }>(`/buildings/${id}/bank`, { csv })
  })
  return <section>
    <p>{t`Descarregue o extrato em CSV no site do banco e importe-o aqui. As transferências com a referência da fração são reconhecidas. Pode importar o mesmo ficheiro outra vez: nada fica repetido.`}</p>
    <label className="upload">{t`Importar extrato`}<input type="file" accept=".csv,.txt,text/csv" disabled={upload.isPending} onChange={e => { const file = e.target.files?.[0]; if (file) upload.mutate(file); e.target.value = '' }} /></label>
    {upload.error && <p className="notice bad" role="alert">{upload.error.message}</p>}
    {upload.data && <p className="notice" role="status">{t`Entradas novas: ${upload.data.added}. Já importadas: ${upload.data.repeated}. Saídas ignoradas: ${upload.data.debits}.`}</p>}
    <Loaded query={lines}>{list => <Loaded query={units}>{units => <Table head={[t`Data`, t`Descrição`, [t`Valor`, 'number'], t`Fração`]} empty={t`Não há entradas por associar.`}>
      {list.map(l => <BankRow key={l.id} line={l} units={units} />)}</Table>}</Loaded>}</Loaded>
  </section>
}

function BankRow({ line, units }: { line: BankLine; units: Unit[] }) {
  const [unit, setUnit] = useState(line.suggestedUnitId ?? '')
  const match = useSave(() => api(`/bank-transactions/${line.id}/match`, { unitId: unit }))
  const ignore = useSave(() => api(`/bank-transactions/${line.id}/ignore`, {}))
  const error = match.error ?? ignore.error
  return <tr><td>{day(line.date)}</td><td>{line.description}</td><td className="number">{money(line.amount)}</td>
    <td><div className="actions"><select aria-label={t`Fração para ${line.description}`} value={unit} onChange={e => setUnit(e.target.value)}><option value="">{t`Escolha a fração`}</option>{units.map(u => <option key={u.id} value={u.id}>{u.label}{u.owner && `, ${u.owner.name}`}</option>)}</select>
      <button className="primary" disabled={!unit || match.isPending} onClick={() => match.mutate(undefined)}>{t`Registar pagamento`}</button><button disabled={ignore.isPending} onClick={() => ignore.mutate(undefined)}>{t`Não é quota`}</button></div>
      {line.reason && unit === line.suggestedUnitId && <small>{line.reason === 'reference' ? t`Reconhecida pela referência.` : t`Sugestão: o valor é igual ao que a fração deve.`}</small>}
      {error && <small className="alert" role="alert">{error.message}</small>}</td></tr>
}

function AccountsTab({ id }: { id: string }) {
  const [year, setYear] = useState(thisYear())
  const budgets = useApi<Budget[]>(`/buildings/${id}/budgets`)
  return <>
    <section><header><YearPicker year={year} set={setYear} /></header><YearTable path={`/buildings/${id}/accounts/${year}`} /></section>
    <section><header><h2>{t`Orçamentos aprovados`}</h2><Dialog button={t`Aprovar orçamento`} title={t`Aprovar orçamento`}>{close => <Form submit={t`Aprovar orçamento`} done={close} save={v => api(`/buildings/${id}/budgets`, {
      year: Number(v.text('year')), fromMonth: Number(v.text('month')), annualAmount: parseNumber(v.text('amount')), reservePercent: parseNumber(v.text('reserve')) })}>
      <p>{t`Registe aqui o orçamento que a assembleia aprovou. Depois de aprovado não se altera: uma revisão entra em vigor num mês seguinte.`}</p>
      <div className="pair"><Field label={t`Ano`} name="year" type="number" defaultValue={year} required /><Select label={t`A partir de`} name="month" options={months.map((m, i) => [String(i + 1), m])} /></div>
      <Amount label={t`Despesas previstas para 12 meses`} name="amount" /><Amount label={t`Fundo de reserva (%)`} name="reserve" defaultValue="10" hint={t`Soma-se à quota. A lei exige, no mínimo, 10%.`} />
    </Form>}</Dialog></header>
      <Loaded query={budgets}>{list => <Table head={[t`Ano`, t`A partir de`, [t`Valor anual`, 'number'], [t`Fundo de reserva`, 'number']]} empty={t`Aprove o primeiro orçamento para começar a emitir quotas.`}>
        {list.map(b => <tr key={b.id}><td>{b.year}</td><td>{months[b.fromMonth - 1]}</td><td className="number">{money(b.annualAmount)}</td><td className="number">{b.reservePercent.toLocaleString(locale)}%</td></tr>)}
      </Table>}</Loaded></section>
  </>
}
