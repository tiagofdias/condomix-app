import { Link, NavLink, useNavigate, useParams } from 'react-router'
import { useState } from 'react'
import { api, day, money, months, parseNumber, thisYear, today, unitTypes, type BankLine, type Budget, type Building, type BuildingSummary, type Debt, type Person, type Unit } from '../api'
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

export function BuildingsPage() {
  const buildings = useApi<BuildingSummary[]>('/buildings')
  const go = useNavigate()
  return <>
    <header className="title"><h1>Condomínios</h1>
      <Dialog button="Novo condomínio" title="Novo condomínio" className="primary">{() => <BuildingForm done={b => go(`/condominios/${b.id}/fracoes`)} />}</Dialog></header>
    <Loaded query={buildings}>{list => {
      const [active, archived] = [list.filter(b => !b.archived), list.filter(b => b.archived)]
      return <>
        {active.length === 0 ? <p className="empty">Comece por adicionar o primeiro condomínio. Depois junta as frações e aprova o orçamento.</p> : <BuildingList list={active} />}
        {archived.length > 0 && <section><h2>Arquivados</h2><BuildingList list={archived} /></section>}</>
    }}</Loaded>
  </>
}

const BuildingList = ({ list }: { list: BuildingSummary[] }) => <ul className="buildings">{list.map(b => <li key={b.id}>
  <Link to={`/condominios/${b.id}`}><strong>{b.name}</strong><span>{b.address}, {b.city}</span>
    <span>{b.units} {b.units === 1 ? 'fração' : 'frações'}{b.permilage !== 1000 && `, faltam ${1000 - b.permilage} de permilagem`}</span></Link>
  <div className="actions">{b.archived ? <Restore id={b.id} /> : <>
    <Dialog button="Editar" title={`Editar ${b.name}`}>{close => <EditBuilding id={b.id} done={close} />}</Dialog>
    <Dialog button={b.hasRecords ? 'Arquivar' : 'Apagar'} title={`${b.hasRecords ? 'Arquivar' : 'Apagar'} ${b.name}?`}>{close => <Form submit={b.hasRecords ? 'Arquivar condomínio' : 'Apagar condomínio'} done={close} save={() => api(`/buildings/${b.id}/remove`, {})}>
      <p>{b.hasRecords ? 'Este condomínio tem movimentos de dinheiro, por isso não se apaga. Sai da lista e deixa de emitir quotas, mas o histórico mantém-se e pode repô-lo quando quiser.'
        : 'O condomínio e as suas frações são apagados para sempre. As pessoas mantêm-se.'}</p></Form>}</Dialog></>}</div></li>)}</ul>

function EditBuilding({ id, done }: { id: string; done: () => void }) {
  const building = useApi<Building>(`/buildings/${id}`)
  return <Loaded query={building}>{b => <BuildingForm building={b} done={done} />}</Loaded>
}

function Restore({ id }: { id: string }) {
  const restore = useSave(() => api(`/buildings/${id}/restore`, {}))
  return <><button disabled={restore.isPending} onClick={() => restore.mutate(undefined)}>Repor</button>{restore.error && <small className="alert" role="alert">{restore.error.message}</small>}</>
}

function BuildingForm({ building, done }: { building?: Building; done: (b: Building) => void }) {
  return <Form submit={building ? 'Guardar alterações' : 'Criar condomínio'} done={done} save={v => api<Building>(building ? `/buildings/${building.id}` : '/buildings', {
    name: v.text('name'), address: v.text('address'), postalCode: v.text('postalCode'), city: v.text('city'), nif: v.text('nif'), iban: v.text('iban'), dueDay: Number(v.text('dueDay')),
  }, building ? 'PUT' : 'POST')}>
    <Field label="Nome" name="name" defaultValue={building?.name} required />
    <Field label="Morada" name="address" defaultValue={building?.address} required />
    <div className="pair"><Field label="Código postal" name="postalCode" placeholder="0000-000" pattern="\d{4}-\d{3}" defaultValue={building?.postalCode} required />
      <Field label="Localidade" name="city" defaultValue={building?.city} required /></div>
    <Field label="NIF do condomínio" name="nif" inputMode="numeric" maxLength={9} defaultValue={building?.nif} required />
    <Field label="IBAN" name="iban" defaultValue={building?.iban} hint="Os condóminos veem este IBAN para pagar as quotas." required />
    <Field label="Dia de vencimento das quotas" name="dueDay" type="number" min={1} max={28} defaultValue={building?.dueDay ?? 8} required />
  </Form>
}

/** Twelve pages in one row do not fit a screen, so they are grouped by what people come to do. */
const groups: [string, Record<string, string>][] = [
  ['Dinheiro', { quotas: 'Quotas', dividas: 'Dívidas', banco: 'Banco', despesas: 'Despesas', contas: 'Contas', contabilidade: 'Contabilidade' }],
  ['Prédio', { fracoes: 'Frações', ocorrencias: 'Ocorrências', manutencao: 'Manutenção', obras: 'Obras', seguros: 'Seguros' }],
  ['Condóminos', { avisos: 'Avisos', assembleias: 'Assembleias', documentos: 'Documentos', processos: 'Processos' }],
]

export function BuildingPage() {
  const { id = '', tab = 'quotas' } = useParams()
  const building = useApi<Building>(`/buildings/${id}`)
  const pages = { quotas: QuotasTab, fracoes: UnitsTab, dividas: DebtsTab, banco: BankTab, despesas: ExpensesTab, contas: AccountsTab, contabilidade: BooksTab, assembleias: AssembliesTab, seguros: InsuranceTab, obras: WorksTab, documentos: DocumentsTab, processos: CasesTab, ocorrencias: IncidentsTab, manutencao: MaintenanceTab, avisos: AnnouncementsTab }
  const Page = pages[tab as keyof typeof pages] ?? QuotasTab
  return <Loaded query={building}>{b => <>
    <header className="title"><div><h1>{b.name}</h1><p>{b.address}, {b.postalCode} {b.city}</p></div><Dialog button="Editar dados" title="Editar condomínio">{close => <BuildingForm building={b} done={close} />}</Dialog></header>
    {b.archived && <div className="notice title"><p>Este condomínio está arquivado e não emite quotas.</p><Restore id={id} /></div>}
    <PendingStatements id={id} />
    <Alerts id={id} />
    <div className="menu"><nav className="groups" aria-label="Áreas do condomínio">{groups.map(([name, tabs]) => <Link key={name} to={`/condominios/${id}/${Object.keys(tabs)[0]}`} className={tab in tabs ? 'active' : ''} aria-current={tab in tabs ? 'true' : undefined}>{name}</Link>)}</nav>
      <nav className="tabs" aria-label="Condomínio">{Object.entries((groups.find(([, tabs]) => tab in tabs) ?? groups[0])[1]).map(([key, name]) => <NavLink key={key} to={`/condominios/${id}/${key}`} className={tab === key ? 'active' : ''} aria-current={tab === key ? 'page' : undefined}>{name}</NavLink>)}</nav></div>
    <Page id={id} />
  </>}</Loaded>
}

export function YearPicker({ year, set }: { year: number; set: (year: number) => void }) {
  return <div className="year" role="group" aria-label="Ano"><button aria-label="Ano anterior" onClick={() => set(year - 1)}>‹</button><strong aria-live="polite">{year}</strong><button aria-label="Ano seguinte" onClick={() => set(year + 1)}>›</button></div>
}

function QuotasTab({ id }: { id: string }) {
  const [year, setYear] = useState(thisYear())
  const issue = useSave(() => api<{ issued: number; withoutOwner: number }>(`/buildings/${id}/issue-quotas`, {}))
  return <section>
    <header><YearPicker year={year} set={setYear} />
      <div className="actions"><Dialog button="Quota extra" title="Quota extra">{close => <Form submit="Lançar quota extra" done={close} save={v => api(`/buildings/${id}/extra-charges`, { description: v.text('description'), amount: parseNumber(v.text('amount')), dueDate: v.text('dueDate') })}>
        <p>O valor total é dividido por todas as frações, segundo a permilagem.</p>
        <Field label="Motivo" name="description" placeholder="Obras na cobertura" required /><Amount label="Valor total" name="amount" /><Field label="Data limite" name="dueDate" type="date" required />
      </Form>}</Dialog>
        <button className="primary" disabled={issue.isPending} onClick={() => issue.mutate(undefined)}>Emitir quotas em falta</button></div></header>
    {issue.error && <p className="notice bad" role="alert">{issue.error.message}</p>}
    {issue.data && <p className="notice" role="status">{issue.data.issued === 0 ? 'Não havia quotas por emitir.' : issue.data.issued === 1 ? 'Foi emitida 1 quota.' : `Foram emitidas ${issue.data.issued} quotas.`}{issue.data.withoutOwner > 0 && ` ${issue.data.withoutOwner} ficaram por emitir porque a fração não tinha proprietário nessa data.`}</p>}
    <Facade id={id} year={year} />
  </section>
}

function UnitForm({ building, unit, done }: { building: string; unit?: Unit; done: () => void }) {
  return <Form submit={unit ? 'Guardar alterações' : 'Adicionar fração'} done={done} save={v => api(unit ? `/units/${unit.id}` : `/buildings/${building}/units`, { label: v.text('label'), type: v.text('type'), permilage: parseNumber(v.text('permilage')) }, unit ? 'PUT' : 'POST')}>
    <Field label="Identificação" name="label" placeholder="1.º Esq" defaultValue={unit?.label} required />
    <Select label="Tipo" name="type" options={Object.entries(unitTypes)} defaultValue={unit?.type} />
    <Amount label="Permilagem" name="permilage" defaultValue={unit && String(unit.permilage).replace('.', ',')} hint={unit ? 'Só muda os orçamentos que aprovar a partir de agora.' : 'Está no título constitutivo. Todas as frações somam 1000.'} />
  </Form>
}

function OwnerForm({ unit, done }: { unit: Unit; done: () => void }) {
  const people = useApi<Person[]>('/people')
  const [adding, setAdding] = useState(false)
  const [chosen, setChosen] = useState('')
  if (adding) return <PersonForm done={p => { setChosen(p.id); setAdding(false) }} />
  return <Loaded query={people}>{list => <Form submit="Guardar proprietário" done={done} save={v => api(`/units/${unit.id}/owner`, { personId: v.text('person'), from: v.text('from') })}>
    {unit.owner && <p>As quotas já emitidas continuam em nome de {unit.owner.name}.</p>}
    <Select label="Proprietário" name="person" value={chosen} onChange={e => setChosen(e.target.value)} required options={[['', 'Escolha uma pessoa'], ...list.filter(p => p.id !== unit.owner?.id).map(p => [p.id, p.name] as [string, string])]} />
    <button type="button" onClick={() => setAdding(true)}>Adicionar pessoa nova</button>
    <Field label="Proprietário desde" name="from" type="date" defaultValue={unit.owner ? today() : `${thisYear()}-01-01`} required />
  </Form>}</Loaded>
}

function UnitsTab({ id }: { id: string }) {
  const units = useApi<Unit[]>(`/buildings/${id}/units`)
  return <Loaded query={units}>{list => {
    const total = Math.round(list.reduce((sum, u) => sum + u.permilage, 0) * 1000) / 1000
    return <section><header><p>Permilagem: <strong>{total.toLocaleString('pt-PT')}</strong> de 1000{total !== 1000 && list.length > 0 && '. Complete-a para poder aprovar o orçamento.'}</p>
      <Dialog button="Nova fração" title="Nova fração" className="primary">{close => <UnitForm building={id} done={close} />}</Dialog></header>
      <Table head={['Fração', 'Proprietário', ['Permilagem', 'number'], 'Referência', '']} empty="Adicione as frações deste condomínio.">
        {list.map(u => <tr key={u.id}><td><Link to={`/fracoes/${u.id}`}>{u.label}</Link><small>{unitTypes[u.type]}</small></td><td>{u.owner?.name ?? 'Sem proprietário'}</td>
          <td className="number">{u.permilage.toLocaleString('pt-PT')}</td><td>{u.paymentReference}</td>
          <td className="end"><Dialog button={u.owner ? 'Mudar proprietário' : 'Definir proprietário'} title={`Proprietário de ${u.label}`}>{close => <OwnerForm unit={u} done={close} />}</Dialog>
            <Dialog button="Editar" title={u.label}>{close => <UnitForm building={id} unit={u} done={close} />}</Dialog></td></tr>)}
      </Table></section>
  }}</Loaded>
}

function DebtsTab({ id }: { id: string }) {
  const debts = useApi<Debt[]>(`/buildings/${id}/debts`)
  return <><Loaded query={debts}>{list => <section>
    {list.length > 0 && <p>Total em atraso: <strong>{money(list.reduce((sum, d) => sum + d.total, 0))}</strong>. Quando a dívida chega a {money(list[0].legalMinimum)}, a lei dá ao administrador 90 dias, desde o primeiro incumprimento, para agir em tribunal, salvo se a assembleia decidir outra coisa (Decreto-Lei 268/94, artigo 6.º).</p>}
    <Table head={['Fração', 'Devedor', ['Em dívida', 'number'], ['Juros por lançar', 'number'], 'Desde', 'Prazo para agir', '']} empty="Não há quotas em atraso.">
      {list.map(d => <tr key={d.unitId + d.personId}><td><Link to={`/fracoes/${d.unitId}`}>{d.unitLabel}</Link></td><td>{d.personName}</td><td className="number">{money(d.total)}</td><td className="number">{money(d.interest)}</td>
        <td>{day(d.oldestDueDate)}<small>{d.daysLate} {d.daysLate === 1 ? 'dia' : 'dias'} de atraso</small></td>
        {d.hasCase ? <td>Processo aberto<small><Link to={`/condominios/${id}/processos`}>Ver processos</Link></small></td> : d.total < d.legalMinimum ? <td>Sem prazo<small>Abaixo do valor mínimo</small></td> : <td className={d.daysToLegalDeadline <= 15 ? 'alert' : ''}>{day(d.legalDeadline)}<small>{d.daysToLegalDeadline < 0 ? 'Prazo ultrapassado' : d.daysToLegalDeadline === 0 ? 'Termina hoje' : `Faltam ${d.daysToLegalDeadline} ${d.daysToLegalDeadline === 1 ? 'dia' : 'dias'}`}</small></td>}
        <td className="end"><LateCharges id={id} debt={d} /></td></tr>)}
    </Table></section>}</Loaded><StatementsSection id={id} /></>
}

function LateCharges({ id, debt: d }: { id: string; debt: Debt }) {
  const path = `/buildings/${id}/debts/${d.unitId}/${d.personId}`
  return <>{d.interest > 0 && <Dialog button="Lançar juros" title={`Lançar juros a ${d.personName}`}>{close => <Form submit="Lançar juros" done={close} save={() => api(`${path}/interest`, {})}>
      <p>São <strong>{money(d.interest)}</strong> até hoje, à taxa legal de 4% ao ano, sobre as quotas que ainda estão por pagar. Ficam na conta do condómino e na contabilidade.</p></Form>}</Dialog>} <Dialog button="Multa" title={`Multa a ${d.personName}`}>{close =>
    <Form submit="Lançar multa" done={close} save={v => api(`${path}/penalty`, { amount: parseNumber(v.text('amount')), dueDate: v.text('due'), reason: v.text('reason') })}>
      <p>Só pode cobrar multas aprovadas em assembleia ou previstas no regulamento (Decreto-Lei 268/94, artigo 6.º). A lei também limita o total de multas por ano. Confirme o limite antes de lançar.</p>
      <Field label="Onde foi aprovada" name="reason" placeholder="Assembleia de 10/01/2026, ponto 4" required />
      <div className="pair"><Amount label="Valor" name="amount" /><Field label="Data limite" name="due" type="date" min={today()} defaultValue={today()} required /></div></Form>}</Dialog></>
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
    <p>Descarregue o extrato em CSV no site do banco e importe-o aqui. As transferências com a referência da fração são reconhecidas. Pode importar o mesmo ficheiro outra vez: nada fica repetido.</p>
    <label className="upload">Importar extrato<input type="file" accept=".csv,.txt,text/csv" disabled={upload.isPending} onChange={e => { const file = e.target.files?.[0]; if (file) upload.mutate(file); e.target.value = '' }} /></label>
    {upload.error && <p className="notice bad" role="alert">{upload.error.message}</p>}
    {upload.data && <p className="notice" role="status">Entradas novas: {upload.data.added}. Já importadas: {upload.data.repeated}. Saídas ignoradas: {upload.data.debits}.</p>}
    <Loaded query={lines}>{list => <Loaded query={units}>{units => <Table head={['Data', 'Descrição', ['Valor', 'number'], 'Fração']} empty="Não há entradas por associar.">
      {list.map(l => <BankRow key={l.id} line={l} units={units} />)}</Table>}</Loaded>}</Loaded>
  </section>
}

function BankRow({ line, units }: { line: BankLine; units: Unit[] }) {
  const [unit, setUnit] = useState(line.suggestedUnitId ?? '')
  const match = useSave(() => api(`/bank-transactions/${line.id}/match`, { unitId: unit }))
  const ignore = useSave(() => api(`/bank-transactions/${line.id}/ignore`, {}))
  const error = match.error ?? ignore.error
  return <tr><td>{day(line.date)}</td><td>{line.description}</td><td className="number">{money(line.amount)}</td>
    <td><div className="actions"><select aria-label={`Fração para ${line.description}`} value={unit} onChange={e => setUnit(e.target.value)}><option value="">Escolha a fração</option>{units.map(u => <option key={u.id} value={u.id}>{u.label}{u.owner && `, ${u.owner.name}`}</option>)}</select>
      <button className="primary" disabled={!unit || match.isPending} onClick={() => match.mutate(undefined)}>Registar pagamento</button><button disabled={ignore.isPending} onClick={() => ignore.mutate(undefined)}>Não é quota</button></div>
      {line.reason && unit === line.suggestedUnitId && <small>{line.reason === 'reference' ? 'Reconhecida pela referência.' : 'Sugestão: o valor é igual ao que a fração deve.'}</small>}
      {error && <small className="alert" role="alert">{error.message}</small>}</td></tr>
}

function AccountsTab({ id }: { id: string }) {
  const [year, setYear] = useState(thisYear())
  const budgets = useApi<Budget[]>(`/buildings/${id}/budgets`)
  return <>
    <section><header><YearPicker year={year} set={setYear} /></header><YearTable path={`/buildings/${id}/accounts/${year}`} /></section>
    <section><header><h2>Orçamentos aprovados</h2><Dialog button="Aprovar orçamento" title="Aprovar orçamento">{close => <Form submit="Aprovar orçamento" done={close} save={v => api(`/buildings/${id}/budgets`, {
      year: Number(v.text('year')), fromMonth: Number(v.text('month')), annualAmount: parseNumber(v.text('amount')), reservePercent: parseNumber(v.text('reserve')) })}>
      <p>Registe aqui o orçamento que a assembleia aprovou. Depois de aprovado não se altera: uma revisão entra em vigor num mês seguinte.</p>
      <div className="pair"><Field label="Ano" name="year" type="number" defaultValue={year} required /><Select label="A partir de" name="month" options={months.map((m, i) => [String(i + 1), m])} /></div>
      <Amount label="Despesas previstas para 12 meses" name="amount" /><Amount label="Fundo de reserva (%)" name="reserve" defaultValue="10" hint="Soma-se à quota. A lei exige, no mínimo, 10%." />
    </Form>}</Dialog></header>
      <Loaded query={budgets}>{list => <Table head={['Ano', 'A partir de', ['Valor anual', 'number'], ['Fundo de reserva', 'number']]} empty="Aprove o primeiro orçamento para começar a emitir quotas.">
        {list.map(b => <tr key={b.id}><td>{b.year}</td><td>{months[b.fromMonth - 1]}</td><td className="number">{money(b.annualAmount)}</td><td className="number">{b.reservePercent.toLocaleString('pt-PT')}%</td></tr>)}
      </Table>}</Loaded></section>
  </>
}
