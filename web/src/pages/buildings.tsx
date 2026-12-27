import { Link, NavLink, useNavigate, useParams } from 'react-router'
import { useState } from 'react'
import { api, day, money, months, parseNumber, thisYear, today, unitTypes, type BankLine, type Budget, type Building, type BuildingSummary, type Debt, type Expense, type Person, type Unit } from '../api'
import { Amount, Dialog, Field, Form, Loaded, Select, Table, useApi, useSave } from '../ui'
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

const tabs = { quotas: 'Quotas', fracoes: 'Frações', dividas: 'Dívidas', banco: 'Banco', despesas: 'Despesas', contas: 'Contas' }

export function BuildingPage() {
  const { id = '', tab = 'quotas' } = useParams()
  const building = useApi<Building>(`/buildings/${id}`)
  const pages = { quotas: QuotasTab, fracoes: UnitsTab, dividas: DebtsTab, banco: BankTab, despesas: ExpensesTab, contas: AccountsTab }
  const Page = pages[tab as keyof typeof pages] ?? QuotasTab
  return <Loaded query={building}>{b => <>
    <header className="title"><div><h1>{b.name}</h1><p>{b.address}, {b.postalCode} {b.city}</p></div><Dialog button="Editar dados" title="Editar condomínio">{close => <BuildingForm building={b} done={close} />}</Dialog></header>
    {b.archived && <div className="notice title"><p>Este condomínio está arquivado e não emite quotas.</p><Restore id={id} /></div>}
    <nav className="tabs" aria-label="Condomínio">{Object.entries(tabs).map(([key, name]) => <NavLink key={key} to={`/condominios/${id}/${key}`} className={tab === key ? 'active' : ''} aria-current={tab === key ? 'page' : undefined}>{name}</NavLink>)}</nav>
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
  return <Loaded query={debts}>{list => <section>
    {list.length > 0 && <p>Total em atraso: <strong>{money(list.reduce((sum, d) => sum + d.total, 0))}</strong>. A lei dá 90 dias ao administrador, desde o primeiro incumprimento, para agir em tribunal (Decreto-Lei 268/94, artigo 6.º). Confirme com um advogado os casos em que a assembleia decidiu de outra forma.</p>}
    <Table head={['Fração', 'Devedor', ['Em dívida', 'number'], 'Desde', 'Prazo para agir']} empty="Não há quotas em atraso.">
      {list.map(d => <tr key={d.unitId + d.personId}><td><Link to={`/fracoes/${d.unitId}`}>{d.unitLabel}</Link></td><td>{d.personName}</td><td className="number">{money(d.total)}</td>
        <td>{day(d.oldestDueDate)}<small>{d.daysLate} {d.daysLate === 1 ? 'dia' : 'dias'} de atraso</small></td>
        <td className={d.daysToLegalDeadline <= 15 ? 'alert' : ''}>{day(d.legalDeadline)}<small>{d.daysToLegalDeadline < 0 ? 'Prazo ultrapassado' : d.daysToLegalDeadline === 0 ? 'Termina hoje' : `Faltam ${d.daysToLegalDeadline} ${d.daysToLegalDeadline === 1 ? 'dia' : 'dias'}`}</small></td></tr>)}
    </Table></section>}</Loaded>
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

function ExpensesTab({ id }: { id: string }) {
  const expenses = useApi<Expense[]>(`/buildings/${id}/expenses`)
  const reverse = useSave((expense: string) => api(`/expenses/${expense}/reverse`, {}))
  return <section><header><p>As despesas não se apagam. Para corrigir, anule e registe de novo.</p>
    <Dialog button="Nova despesa" title="Nova despesa" className="primary">{close => <Form submit="Registar despesa" done={close} save={v => api(`/buildings/${id}/expenses`, {
      date: v.text('date'), supplier: v.text('supplier'), category: v.text('category'), description: v.text('description'), amount: parseNumber(v.text('amount')), paidFromReserve: v.checked('reserve') })}>
      <Field label="Descrição" name="description" required /><div className="pair"><Field label="Data" name="date" type="date" defaultValue={today()} required /><Amount label="Valor" name="amount" /></div>
      <Field label="Fornecedor" name="supplier" required /><Field label="Categoria" name="category" list="categories" required /><datalist id="categories">{['Limpeza', 'Eletricidade', 'Água', 'Elevador', 'Seguro', 'Manutenção', 'Obras', 'Administração'].map(c => <option key={c} value={c} />)}</datalist>
      <label className="check"><input type="checkbox" name="reserve" /> Paga pelo fundo de reserva</label>
    </Form>}</Dialog></header>
    {reverse.error && <p className="notice bad" role="alert">{reverse.error.message}</p>}
    <Loaded query={expenses}>{list => <Table head={['Data', 'Descrição', 'Categoria', ['Valor', 'number'], '']} empty="Ainda não há despesas.">
      {list.map(x => <tr key={x.id} className={x.cancelled || x.isReversal ? 'cancelled' : ''}><td>{day(x.date)}</td><td>{x.description}<small>{x.supplier}{x.paidFromReserve && ', fundo de reserva'}</small></td><td>{x.category}</td><td className="number">{money(x.amount)}</td>
        <td className="end">{x.cancelled ? 'Anulada' : !x.isReversal && <button onClick={() => confirm(`Anular a despesa "${x.description}"?`) && reverse.mutate(x.id)}>Anular</button>}</td></tr>)}
    </Table>}</Loaded></section>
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
