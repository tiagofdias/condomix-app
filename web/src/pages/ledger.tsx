import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { api, day, methods, money, parseNumber, thisYear, today, typed, type Account, type Charge, type Payment, type YearAccounts } from '../api'
import { Amount, Dialog, Field, Form, Loaded, Select, Table, useApi } from '../ui'
import { MyStatement } from './compliance'
import { MyAnnouncements } from './upkeep'
import { YearPicker } from './buildings'
import { recorded, t } from '../lang'

export function YearTable({ path }: { path: string }) {
  const accounts = useApi<YearAccounts>(path)
  const rows: [string, (a: YearAccounts) => number][] = [
    [t`Quotas orçamentadas`, a => a.budgetedQuotas], [t`Quotas emitidas`, a => a.chargedQuotas], [t`Fundo de reserva emitido`, a => a.chargedReserve], [t`Quotas extra emitidas`, a => a.chargedExtra], [t`Juros e multas lançados`, a => a.chargedLate],
    [t`Recebido dos condóminos`, a => a.received], [t`Despesas correntes`, a => a.expenses], [t`Despesas pagas pelo fundo de reserva`, a => a.expensesFromReserve]]
  return <Loaded query={accounts}>{a => <table className="sums"><tbody>{rows.map(([name, value]) => <tr key={name}><th scope="row">{name}</th><td className="number">{money(value(a))}</td></tr>)}</tbody>
    <tfoot><tr><th scope="row">{t`Saldo atual do fundo de reserva`}</th><td className="number">{money(a.reserveBalance)}</td></tr></tfoot></table>}</Loaded>
}

function Balance({ account }: { account: Account }) {
  return account.dueNow > 0 ? <p className="balance owed"><strong>{money(account.dueNow)}</strong>{t` por pagar`}</p>
    : <p className="balance"><strong>{t`Tudo pago`}</strong>{account.credit > 0 && t` e ${money(account.credit)} de crédito para as próximas quotas`}</p>
}

function Movements({ account, reverse }: { account: Account; reverse?: boolean }) {
  const open = account.charges.filter(c => c.outstanding > 0).reverse()
  return <>
    <section><h3>{t`Por pagar`}</h3><Table head={[t`Descrição`, t`Vence em`, [t`Falta pagar`, 'number'], ...(reverse ? [''] : [])]} empty={t`Não há quotas por pagar.`}>
      {open.map(c => <tr key={c.id}><td>{recorded(c.description)}</td><td className={c.dueDate < today() ? 'alert' : ''}>{day(c.dueDate)}{c.dueDate < today() && <small>{t`Em atraso`}</small>}</td><td className="number">{money(c.outstanding)}{c.paid > 0 && <small>{t`de ${money(c.amount)}`}</small>}</td>{reverse && <td className="end">{(c.kind === 'Interest' || c.kind === 'Penalty') && <ReverseCharge charge={c} />}</td>}</tr>)}</Table></section>
    <section><h3>{t`Pagamentos`}</h3><Table head={[t`Data`, t`Recibo`, t`Forma`, [t`Valor`, 'number'], '']} empty={t`Ainda não há pagamentos.`}>
      {account.payments.map(p => <tr key={p.id} className={p.cancelled || p.isReversal ? 'cancelled' : ''}><td>{day(p.date)}</td><td>{p.cancelled || p.isReversal ? p.receiptNumber : <Link to={`/recibo/${account.unitId}/${p.id}`} aria-label={t`Ver recibo ${p.receiptNumber}`}>{p.receiptNumber}</Link>}</td><td>{p.isReversal ? t`Anulação` : methods[p.method]}{p.note && <small>{p.note}</small>}</td><td className="number">{money(p.amount)}</td>
        <td className="end">{p.cancelled ? t`Anulado` : !p.isReversal && reverse && <Reverse payment={p} />}</td></tr>)}</Table></section>
  </>
}

const Reverse = ({ payment }: { payment: Payment }) => <Dialog button={t`Anular`} title={t`Anular o recibo ${payment.receiptNumber}`}>{close =>
  <Form submit={t`Anular pagamento`} done={close} save={v => api(`/payments/${payment.id}/reverse`, { reason: v.text('reason') })}>
    <p>{t`As quotas que este pagamento cobria voltam a ficar por pagar. O registo original mantém-se.`}</p><Field label={t`Motivo`} name="reason" required /></Form>}</Dialog>

const ReverseCharge = ({ charge }: { charge: Charge }) => <Dialog button={t`Anular`} title={t`Anular: ${recorded(charge.description)}`}>{close =>
  <Form submit={t`Anular valor`} done={close} save={v => api(`/charges/${charge.id}/reverse`, { reason: v.text('reason') })}>
    <p>{t`O valor deixa de estar em dívida. O registo original mantém-se.`}</p><Field label={t`Motivo`} name="reason" required /></Form>}</Dialog>

export function UnitPage() {
  const { id = '' } = useParams()
  const accounts = useApi<Account[]>(`/units/${id}/accounts`)
  return <Loaded query={accounts}>{list => list.length === 0 ? <p className="empty">{t`Esta fração ainda não tem proprietário. Defina-o na lista de frações do condomínio.`}</p> : <>
    <Link to={`/condominios/${list[0].buildingId}`}>{list[0].buildingName}</Link>
    <h1>{list[0].unitLabel}</h1>
    {list.map(a => <article key={a.personId}><header className="title"><div><h2>{a.personName}{!a.currentOwner && t` (antigo proprietário)`}</h2><Balance account={a} /></div>
      <Dialog button={t`Registar pagamento`} title={t`Registar pagamento`} className={a.currentOwner ? 'primary' : ''}>{close => <Form submit={t`Registar pagamento`} done={close} save={v => api('/payments', { unitId: id, personId: a.personId, date: v.text('date'), amount: parseNumber(v.text('amount')), method: v.text('method'), note: v.text('note') })}>
        <p>{t`O valor paga primeiro as quotas mais antigas de ${a.personName}.`}</p>
        <div className="pair"><Amount label={t`Valor`} name="amount" defaultValue={a.dueNow > 0 ? typed(a.dueNow.toFixed(2)) : ''} /><Field label={t`Data`} name="date" type="date" max={today()} defaultValue={today()} required /></div>
        <Select label={t`Forma de pagamento`} name="method" options={Object.entries(methods)} /><Field label={t`Nota (opcional)`} name="note" />
      </Form>}</Dialog></header><Movements account={a} reverse /></article>)}</>}</Loaded>
}

export function MyAccounts() {
  const accounts = useApi<Account[]>('/my/accounts')
  const [year, setYear] = useState(thisYear())
  return <Loaded query={accounts}>{list => {
    const buildings = [...new Map(list.filter(a => a.currentOwner).map(a => [a.buildingId, a.buildingName]))]
    return <><h1>{t`As minhas frações`}</h1><MyAnnouncements />
      {list.length === 0 && <p className="empty">{t`Ainda não há frações em seu nome. Contacte a administração.`}</p>}
      {list.map(a => <article key={a.unitId}><header className="title"><div><h2>{a.unitLabel}, {a.buildingName}{!a.currentOwner && t` (vendida)`}</h2><Balance account={a} /></div></header>
        {a.dueNow > 0 && <dl className="pay"><div><dt>{t`IBAN`}</dt><dd>{a.iban.replace(/(.{4})/g, '$1 ').trim()}</dd></div><div><dt>{t`Escreva na descrição da transferência`}</dt><dd>{a.paymentReference}</dd></div></dl>}
        <Movements account={a} />{a.currentOwner && <MyStatement unit={a.unitId} />}</article>)}
      {buildings.map(([id, name]) => <section key={id}><header><h2>{t`Contas de ${name}`}</h2><YearPicker year={year} set={setYear} /></header><YearTable path={`/my/buildings/${id}/accounts/${year}`} /></section>)}</>
  }}</Loaded>
}

export function ReceiptPage({ source }: { source?: string }) {
  const { unitId, paymentId } = useParams()
  const accounts = useApi<Account[]>(source ?? `/units/${unitId}/accounts`)
  return <Loaded query={accounts}>{list => {
    const account = list.find(a => a.payments.some(p => p.id === paymentId))
    const payment = account?.payments.find(p => p.id === paymentId)
    if (!account || !payment) return <p className="empty">{t`Este recibo não existe.`}</p>
    return <><article className="receipt"><h1>{t`Recibo n.º ${payment.receiptNumber}`}</h1>{payment.cancelled && <p className="notice bad">{t`Este recibo foi anulado.`}</p>}
      <p><strong>{account.buildingName}</strong><br />{t`NIF ${account.buildingNif}`}</p>
      <p>{t`Recebemos de `}<strong>{account.personName}</strong>{t`, relativo à fração ${account.unitLabel}, a quantia de:`}</p><p className="amount">{money(payment.amount)}</p>
      <p>{t`Pago a ${day(payment.date)} por ${methods[payment.method].toLowerCase()}.`}</p><p className="quiet">{t`A administração do condomínio`}</p></article>
      <button className="primary noprint" onClick={() => print()}>{t`Imprimir ou guardar em PDF`}</button></>
  }}</Loaded>
}
