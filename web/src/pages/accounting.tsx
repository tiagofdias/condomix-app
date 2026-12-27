import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { api, day, download, money, moneyAccounts, parseNumber, thisYear, today, type AccountInfo, type AnnualReport, type Balance, type Building, type Entry, type Expense, type Me, type NamedAmount, type Supplier } from '../api'
import { Amount, Dialog, Field, Form, Loaded, Select, Table, useApi, useSave } from '../ui'
import { YearPicker } from './buildings'

const optional = (text: string) => text === '' ? 0 : parseNumber(text)

/* Suppliers and invoices */

export function SupplierForm({ supplier, done }: { supplier?: Supplier; done: (saved: { id: string }) => void }) {
  return <Form submit={supplier ? 'Guardar alterações' : 'Adicionar fornecedor'} save={v => api<{ id: string }>(supplier ? `/suppliers/${supplier.id}` : '/suppliers',
    { name: v.text('name'), nif: v.text('nif'), iban: v.text('iban'), email: v.text('email'), phone: v.text('phone') }, supplier ? 'PUT' : 'POST')} done={done}>
    <Field label="Nome" name="name" defaultValue={supplier?.name} required />
    <Field label="NIF (opcional)" name="nif" inputMode="numeric" maxLength={9} defaultValue={supplier?.nif ?? ''} />
    <Field label="IBAN (opcional)" name="iban" defaultValue={supplier?.iban ?? ''} />
    <Field label="E-mail (opcional)" name="email" type="email" defaultValue={supplier?.email ?? ''} />
    <Field label="Telefone (opcional)" name="phone" type="tel" defaultValue={supplier?.phone ?? ''} />
  </Form>
}

export function SuppliersPage() {
  const suppliers = useApi<Supplier[]>('/suppliers')
  return <>
    <header className="title"><h1>Fornecedores</h1><Dialog button="Novo fornecedor" title="Novo fornecedor" className="primary">{close => <SupplierForm done={close} />}</Dialog></header>
    <Loaded query={suppliers}>{list => <Table head={['Nome', 'NIF', 'Contacto', ['Por pagar', 'number'], '']} empty="Adicione as empresas que prestam serviços aos condomínios.">
      {list.map(s => <tr key={s.id}><td>{s.name}{s.iban && <small>{s.iban}</small>}</td><td>{s.nif}</td><td>{[s.email, s.phone].filter(Boolean).map(c => <div key={c}>{c}</div>)}</td><td className="number">{money(s.owed)}</td>
        <td className="end"><Dialog button="Editar" title={s.name}>{close => <SupplierForm supplier={s} done={close} />}</Dialog></td></tr>)}
    </Table>}</Loaded>
  </>
}

function ExpenseForm({ building, done }: { building: string; done: () => void }) {
  const suppliers = useApi<Supplier[]>('/suppliers')
  const accounts = useApi<AccountInfo[]>('/chart-of-accounts')
  const [adding, setAdding] = useState(false)
  const [supplier, setSupplier] = useState('')
  if (adding) return <SupplierForm done={s => { setSupplier(s.id); setAdding(false) }} />
  return <Loaded query={suppliers}>{suppliers => <Loaded query={accounts}>{accounts => <Form submit="Registar despesa" done={done} save={v => api(`/buildings/${building}/expenses`, {
    supplierId: v.text('supplier'), account: v.text('account'), description: v.text('description'), date: v.text('date'), dueDate: v.text('dueDate') || null, invoiceNumber: v.text('invoice'),
    amount: parseNumber(v.text('amount')), paidFromReserve: v.checked('reserve'), paidFrom: v.text('paidFrom') || null })}>
    <Select label="Fornecedor" name="supplier" required value={supplier} onChange={e => setSupplier(e.target.value)} options={[['', 'Escolha o fornecedor'], ...suppliers.map(s => [s.id, s.name] as [string, string])]} />
    <button type="button" onClick={() => setAdding(true)}>Adicionar fornecedor novo</button>
    <Select label="Tipo de despesa" name="account" required options={[['', 'Escolha o tipo'], ...accounts.filter(a => a.code.startsWith('6')).map(a => [a.code, a.name] as [string, string])]} />
    <Field label="Descrição" name="description" required />
    <div className="pair"><Field label="Número da fatura (opcional)" name="invoice" /><Amount label="Valor com IVA" name="amount" /></div>
    <div className="pair"><Field label="Data da fatura" name="date" type="date" defaultValue={today()} required /><Field label="Pagar até (opcional)" name="dueDate" type="date" /></div>
    <Select label="Pagamento" name="paidFrom" options={[['', 'Ainda por pagar'], ...Object.entries(moneyAccounts).map(([k, name]) => [k, `Já paga: ${name.toLowerCase()}`] as [string, string])]} />
    <label className="check"><input type="checkbox" name="reserve" /> É uma despesa do fundo de reserva</label>
  </Form>}</Loaded>}</Loaded>
}

function PayForm({ expense, done }: { expense: Expense; done: () => void }) {
  return <Form submit="Registar pagamento" done={done} save={v => api(`/expenses/${expense.id}/pay`, { amount: parseNumber(v.text('amount')), date: v.text('date'), account: v.text('account') })}>
    <div className="pair"><Amount label="Valor" name="amount" defaultValue={(expense.amount - expense.paid).toFixed(2).replace('.', ',')} /><Field label="Data" name="date" type="date" max={today()} defaultValue={today()} required /></div>
    <Select label="Sai de" name="account" options={Object.entries(moneyAccounts)} defaultValue={expense.paidFromReserve ? 'Reserve' : 'Bank'} />
  </Form>
}

export function ExpensesTab({ id }: { id: string }) {
  const expenses = useApi<Expense[]>(`/buildings/${id}/expenses`)
  const reverse = useSave((expense: string) => api(`/expenses/${expense}/reverse`, {}))
  return <Loaded query={expenses}>{list => {
    const unpaid = list.filter(x => !x.cancelled && !x.isReversal && x.paid < x.amount).sort((a, b) => a.dueDate.localeCompare(b.dueDate))
    return <>
      <section><header><h2>Por pagar{unpaid.length > 0 && `: ${money(unpaid.reduce((sum, x) => sum + x.amount - x.paid, 0))}`}</h2><Dialog button="Nova despesa" title="Nova despesa" className="primary">{close => <ExpenseForm building={id} done={close} />}</Dialog></header>
        <Table head={['Pagar até', 'Fornecedor', 'Descrição', ['Falta pagar', 'number'], '']} empty="Não há faturas por pagar.">
          {unpaid.map(x => <tr key={x.id}><td className={x.dueDate < today() ? 'alert' : ''}>{day(x.dueDate)}{x.dueDate < today() && <small>Em atraso</small>}</td><td>{x.supplier}</td><td>{x.description}{x.invoiceNumber && <small>Fatura {x.invoiceNumber}</small>}</td>
            <td className="number">{money(x.amount - x.paid)}{x.paid > 0 && <small>de {money(x.amount)}</small>}</td><td className="end"><Dialog button="Pagar" title={`Pagar a ${x.supplier}`}>{close => <PayForm expense={x} done={close} />}</Dialog></td></tr>)}
        </Table></section>
      <section><h2>Todas as despesas</h2><p>As despesas não se apagam. Para corrigir, anule e registe de novo.</p>
        {reverse.error && <p className="notice bad" role="alert">{reverse.error.message}</p>}
        <Table head={['Data', 'Fornecedor', 'Descrição', ['Valor', 'number'], '']} empty="Ainda não há despesas.">
          {list.map(x => <tr key={x.id} className={x.cancelled || x.isReversal ? 'cancelled' : ''}><td>{day(x.date)}</td><td>{x.supplier}</td><td>{x.description}<small>{[x.invoiceNumber && `Fatura ${x.invoiceNumber}`, x.paidFromReserve && 'Fundo de reserva'].filter(Boolean).join(', ')}</small></td><td className="number">{money(x.amount)}</td>
            <td className="end">{x.cancelled ? 'Anulada' : !x.isReversal && <button onClick={() => confirm(`Anular "${x.description}" e os seus pagamentos?`) && reverse.mutate(x.id)}>Anular</button>}</td></tr>)}
        </Table></section></>
  }}</Loaded>
}

/* Books */

export function BooksTab({ id }: { id: string }) {
  const [year, setYear] = useState(thisYear())
  const [view, setView] = useState<'balances' | 'journal'>('balances')
  const [account, setAccount] = useState('')
  const me = useApi<Me>('/account/me')
  const report = useApi<AnnualReport>(`/buildings/${id}/report/${year}`)
  const change = useSave((action: 'close' | 'reopen') => api(`/buildings/${id}/years/${year}/${action}`, {}))
  const closed = report.data?.closed
  return <section>
    <header><YearPicker year={year} set={y => { setYear(y); change.reset() }} />
      <div className="actions"><Link className="button" to={`/condominios/${id}/relatorio/${year}`}>Relatório anual</Link>
        <Dialog button="Transferir entre contas" title="Transferir entre contas">{close => <TransferForm id={id} done={close} />}</Dialog>
        <Dialog button="Saldos iniciais" title="Saldos iniciais">{close => <OpeningForm id={id} year={year} done={close} />}</Dialog>
        <Dialog button="Outro lançamento" title="Outro lançamento">{close => <EntryForm id={id} done={close} />}</Dialog></div></header>
    <p>As quotas, os pagamentos e as faturas entram aqui sozinhos. Só precisa de lançar o que a aplicação não sabe, como saldos iniciais, transferências e comissões do banco.</p>
    {closed ? <div className="notice title"><p>As contas de {year} estão fechadas. Já não aceitam movimentos.</p>{me.data?.role === 'Admin' && <button disabled={change.isPending} onClick={() => change.mutate('reopen')}>Reabrir {year}</button>}</div>
      : year < thisYear() && <div className="notice title"><p>Depois de a assembleia aprovar as contas, feche o ano para ninguém as alterar.</p><button disabled={change.isPending} onClick={() => change.mutate('close')}>Fechar {year}</button></div>}
    {change.error && <p className="notice bad" role="alert">{change.error.message}</p>}
    <div className="switch" role="group" aria-label="Mostrar"><button aria-pressed={view === 'balances'} onClick={() => setView('balances')}>Balancete</button><button aria-pressed={view === 'journal'} onClick={() => { setAccount(''); setView('journal') }}>Diário</button></div>
    {view === 'balances' ? <Balances id={id} year={year} open={code => { setAccount(code); setView('journal') }} /> : <Journal key={account} id={id} year={year} account={account} setAccount={setAccount} />}
  </section>
}

function Balances({ id, year, open }: { id: string; year: number; open: (code: string) => void }) {
  const balances = useApi<Balance[]>(`/buildings/${id}/balances/${year}`)
  return <Loaded query={balances}>{list => {
    const total = (pick: (b: Balance) => number) => list.reduce((sum, b) => sum + pick(b), 0)
    return list.length === 0 ? <p className="empty">Ainda não há movimentos até ao fim de {year}.</p> : <>
      <div className="scroll"><table><thead><tr><th scope="col">Conta</th>{['Saldo inicial', 'Débito', 'Crédito', 'Saldo devedor', 'Saldo credor'].map(h => <th key={h} scope="col" className="number">{h}</th>)}</tr></thead>
        <tbody>{list.map(b => <tr key={b.code}><td><button className="linklike" onClick={() => open(b.code)}>{b.code} {b.name}</button></td><td className="number">{money(b.opening)}</td><td className="number">{money(b.debit)}</td><td className="number">{money(b.credit)}</td>
          <td className="number">{b.balance > 0 && money(b.balance)}</td><td className="number">{b.balance < 0 && money(-b.balance)}</td></tr>)}</tbody>
        <tfoot><tr><th scope="row">Total</th><td /><td className="number">{money(total(b => b.debit))}</td><td className="number">{money(total(b => b.credit))}</td><td className="number">{money(total(b => Math.max(b.balance, 0)))}</td><td className="number">{money(total(b => Math.max(-b.balance, 0)))}</td></tr></tfoot></table></div>
      <button className="start" onClick={() => download(`balancete-${year}.csv`, [['Conta', 'Nome', 'Saldo inicial', 'Débito', 'Crédito', 'Saldo'], ...list.map(b => [b.code, b.name, b.opening, b.debit, b.credit, b.balance])])}>Exportar para Excel</button></>
  }}</Loaded>
}

function Journal({ id, year, account, setAccount }: { id: string; year: number; account: string; setAccount: (code: string) => void }) {
  const journal = useApi<Entry[]>(`/buildings/${id}/journal/${year}`)
  const balances = useApi<Balance[]>(`/buildings/${id}/balances/${year}`)
  const accounts = useApi<AccountInfo[]>('/chart-of-accounts')
  const reverse = useSave((entry: string) => api(`/entries/${entry}/reverse`, {}))
  return <Loaded query={journal}>{entries => <Loaded query={balances}>{balances => <Loaded query={accounts}>{accounts => {
    const name = (code: string) => `${code} ${accounts.find(a => a.code === code)?.name ?? ''}`
    let running = Math.round((balances.find(b => b.code === account)?.opening ?? 0) * 100)
    const rows = entries.flatMap(e => e.lines.filter(l => !account || l.account === account).map((l, i) => ({ e, l, first: i === 0, balance: (running += Math.round((l.debit - l.credit) * 100)) / 100 })))
    return <>
      <Select label="Conta" value={account} onChange={e => setAccount(e.target.value)} options={[['', 'Todas (diário)'], ...accounts.map(a => [a.code, name(a.code)] as [string, string])]} />
      {reverse.error && <p className="notice bad" role="alert">{reverse.error.message}</p>}
      <Table head={['N.º', 'Data', 'Descrição', ...(account ? [] : ['Conta']), ['Débito', 'number'], ['Crédito', 'number'], account ? ['Saldo', 'number'] : '']} empty={`Não há movimentos em ${year}.`}>
        {rows.map(({ e, l, first, balance }, i) => <tr key={i} className={first ? 'first' : 'more'}><td>{first && e.number}</td><td>{first && day(e.date)}</td><td>{first && e.description}{l.party && (first || l.party !== e.lines[0].party) && <small>{l.party}</small>}</td>{!account && <td>{name(l.account)}</td>}
          <td className="number">{l.debit > 0 && money(l.debit)}</td><td className="number">{l.credit > 0 && money(l.credit)}</td>
          {account ? <td className="number">{money(balance)}</td> : <td className="end">{first && e.canReverse && <button onClick={() => confirm(`Anular "${e.description}"?`) && reverse.mutate(e.sourceId)}>Anular</button>}</td>}</tr>)}
      </Table>
      {rows.length > 0 && <button className="start" onClick={() => download(`${account ? `conta-${account}` : 'diario'}-${year}.csv`, [['N.º', 'Data', 'Descrição', 'Entidade', 'Conta', 'Nome da conta', 'Débito', 'Crédito'],
        ...rows.map(({ e, l }) => [e.number, day(e.date), e.description, l.party ?? '', l.account, accounts.find(a => a.code === l.account)?.name ?? '', l.debit, l.credit])])}>Exportar para Excel</button>}</>
  }}</Loaded>}</Loaded>}</Loaded>
}

const post = (id: string, date: string, description: string, lines: { account: string; debit: number; credit: number }[]) => api(`/buildings/${id}/entries`, { date, description, lines })

function TransferForm({ id, done }: { id: string; done: () => void }) {
  const options: [string, string][] = [['12', 'Conta à ordem'], ['13', 'Conta do fundo de reserva'], ['11', 'Caixa']]
  return <Form submit="Registar transferência" done={done} save={v => {
    const amount = parseNumber(v.text('amount'))
    if (v.text('from') === v.text('to')) throw new Error('Escolha duas contas diferentes.')
    return post(id, v.text('date'), 'Transferência entre contas', [{ account: v.text('to'), debit: amount, credit: 0 }, { account: v.text('from'), debit: 0, credit: amount }])
  }}>
    <p>Registe aqui o que já transferiu no banco. A aplicação não movimenta dinheiro.</p>
    <Select label="Sai de" name="from" options={options} /><Select label="Entra em" name="to" options={options} defaultValue="13" />
    <div className="pair"><Amount label="Valor" name="amount" /><Field label="Data" name="date" type="date" max={today()} defaultValue={today()} required /></div>
  </Form>
}

function OpeningForm({ id, year, done }: { id: string; year: number; done: () => void }) {
  return <Form submit="Registar saldos iniciais" done={done} save={v => {
    const cents = (name: string) => Math.round(optional(v.text(name)) * 100)
    const [bank, reserve, cash, fund] = ['bank', 'reserve', 'cash', 'fund'].map(cents)
    const line = (account: string, value: number) => ({ account, debit: Math.max(value, 0) / 100, credit: Math.max(-value, 0) / 100 })
    return post(id, v.text('date'), 'Saldos iniciais', [line('12', bank), line('13', reserve), line('11', cash), line('551', -fund), line('56', fund - bank - reserve - cash)].filter(l => l.debit || l.credit))
  }}>
    <p>Use uma só vez, para o dinheiro que o condomínio já tinha quando começou a usar o Condomix.</p>
    <Field label="Data" name="date" type="date" max={today()} defaultValue={`${Math.min(year, thisYear())}-01-01`} required />
    <Amount label="Conta à ordem" name="bank" required={false} /><Amount label="Conta do fundo de reserva" name="reserve" required={false} /><Amount label="Caixa" name="cash" required={false} />
    <Amount label="Quanto deste dinheiro é fundo de reserva" name="fund" required={false} hint="Normalmente é igual ao saldo da conta do fundo." />
  </Form>
}

function EntryForm({ id, done }: { id: string; done: () => void }) {
  const accounts = useApi<AccountInfo[]>('/chart-of-accounts')
  return <Loaded query={accounts}>{list => {
    const options = list.filter(a => a.manualEntry).map(a => [a.code, `${a.code} ${a.name}`] as [string, string])
    return <Form submit="Registar lançamento" done={done} save={v => { const amount = parseNumber(v.text('amount')); return post(id, v.text('date'), v.text('description'), [{ account: v.text('debit'), debit: amount, credit: 0 }, { account: v.text('credit'), debit: 0, credit: amount }]) }}>
      <p>Exemplo: uma comissão do banco vai a débito em "Comissões bancárias" e a crédito em "Conta à ordem".</p>
      <Field label="Descrição" name="description" required />
      <Select label="Conta a débito" name="debit" options={options} defaultValue="6888" /><Select label="Conta a crédito" name="credit" options={options} defaultValue="12" />
      <div className="pair"><Amount label="Valor" name="amount" /><Field label="Data" name="date" type="date" max={today()} defaultValue={today()} required /></div>
    </Form>
  }}</Loaded>
}

/* The report for the assembly */

const Lines = ({ title, rows, total, empty }: { title: string; rows: NamedAmount[]; total: string; empty: string }) => <section><h2>{title}</h2>{rows.length === 0 ? <p>{empty}</p> : <table className="sums">
  <tbody>{rows.map(r => <tr key={r.name}><th scope="row">{r.name}</th><td className="number">{money(r.amount)}</td></tr>)}</tbody>
  <tfoot><tr><th scope="row">{total}</th><td className="number">{money(rows.reduce((sum, r) => sum + r.amount, 0))}</td></tr></tfoot></table>}</section>

export function ReportPage() {
  const { id = '', year = '' } = useParams()
  const building = useApi<Building>(`/buildings/${id}`)
  const report = useApi<AnnualReport>(`/buildings/${id}/report/${year}`)
  return <Loaded query={building}>{b => <Loaded query={report}>{r => {
    const missing = r.reserveFund - r.reserveUnpaid - r.reserveBank
    return <><Link className="noprint" to={`/condominios/${id}/contabilidade`}>{b.name}</Link>
      <header className="title"><div><h1>Relatório e contas de {r.year}</h1><p>{b.name}, {b.address}, {b.postalCode} {b.city}. NIF {b.nif}</p></div><button className="primary noprint" onClick={() => print()}>Imprimir ou guardar em PDF</button></header>
      {!r.closed && <p className="notice">Contas provisórias: o ano ainda não está fechado.</p>}
      <section><h2>Dinheiro do condomínio</h2><Table head={['Conta', ['No início do ano', 'number'], ['Entrou', 'number'], ['Saiu', 'number'], ['No fim do ano', 'number']]} empty="">
        {r.money.map(m => <tr key={m.name}><td>{m.name}</td><td className="number">{money(m.opening)}</td><td className="number">{money(m.in)}</td><td className="number">{money(m.out)}</td><td className="number"><strong>{money(m.closing)}</strong></td></tr>)}</Table></section>
      <Lines title="Rendimentos" rows={r.income} total="Total de rendimentos" empty="Não houve rendimentos." />
      <Lines title="Gastos" rows={r.costs} total="Total de gastos" empty="Não houve gastos." />
      <section><h2>Resultado</h2><table className="sums"><tbody><tr><th scope="row">Rendimentos</th><td className="number">{money(r.income.reduce((sum, i) => sum + i.amount, 0))}</td></tr><tr><th scope="row">Gastos</th><td className="number">{money(-r.costs.reduce((sum, c) => sum + c.amount, 0))}</td></tr></tbody>
        <tfoot><tr><th scope="row">{r.result >= 0 ? 'Resultado do ano (positivo)' : 'Resultado do ano (negativo)'}</th><td className="number">{money(r.result)}</td></tr></tfoot></table>
        <p>O orçamento aprovado para o ano era de {money(r.budgeted)}.{r.earlierResults !== 0 && ` Dos anos anteriores transitaram ${money(r.earlierResults)}.`}</p></section>
      <section><h2>Fundo de reserva</h2><table className="sums"><tbody><tr><th scope="row">Valor do fundo</th><td className="number">{money(r.reserveFund)}</td></tr><tr><th scope="row">Ainda por pagar pelos condóminos</th><td className="number">{money(r.reserveUnpaid)}</td></tr><tr><th scope="row">Na conta do fundo</th><td className="number">{money(r.reserveBank)}</td></tr></tbody></table>
        {missing > 0.004 && <p className="notice noprint">Faltam {money(missing)} na conta do fundo de reserva. Transfira esse valor no banco e registe a transferência na contabilidade.</p>}</section>
      <Lines title="Dívidas dos condóminos" rows={r.owedByOwners} total="Total em dívida" empty="Nenhum condómino tem valores em dívida." />
      <Lines title="Dívidas a fornecedores" rows={r.owedToSuppliers} total="Total por pagar" empty="Não há faturas por pagar." />
      {r.ownersCredit > 0 && <p>Os condóminos têm {money(r.ownersCredit)} pagos a mais, que serão usados nas próximas quotas.</p>}
      <p className="signature">O administrador</p></>
  }}</Loaded>}</Loaded>
}
