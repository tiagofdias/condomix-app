import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { api, day, money, parseNumber, thisYear, today, type Coverage, type Insurance, type Statement, type StatementLine, type StatementRow, type Unit } from '../api'
import { Amount, Dialog, Field, Form, Loaded, Select, Table, useApi, useSave } from '../ui'

/* The declaration an owner needs to sell */

const waiting = (s: StatementRow) => `${s.deadline < today() ? 'O prazo terminou em' : 'Responda até'} ${day(s.deadline)}`

/** Shown on every tab of the building, because the law gives only 10 days. */
export function PendingStatements({ id }: { id: string }) {
  const { data } = useApi<StatementRow[]>(`/buildings/${id}/statements`)
  const open = data?.filter(s => !s.issuedOn) ?? []
  return open.length === 0 ? null : <div className={`notice title ${open.some(s => s.deadline < today()) ? 'bad' : ''}`}>
    <p>{open.map(s => `${s.person} pediu a declaração de dívidas da fração ${s.unit}. ${waiting(s)}.`).join(' ')}</p><Link to={`/condominios/${id}/dividas`}>{open.length === 1 ? 'Ver pedido' : 'Ver pedidos'}</Link></div>
}

export function StatementsSection({ id }: { id: string }) {
  const statements = useApi<StatementRow[]>(`/buildings/${id}/statements`)
  const units = useApi<Unit[]>(`/buildings/${id}/units`)
  const issue = useSave((statement: string) => api(`/statements/${statement}/issue`, {}))
  return <section><header><h2>Declarações para venda</h2><Dialog button="Registar pedido" title="Registar pedido de declaração">{close => <Loaded query={units}>{units =>
    <Form submit="Registar pedido" done={close} save={v => api(`/units/${v.text('unit')}/statements`, { requestedOn: v.text('on') })}>
      <Select label="Fração" name="unit" required options={[['', 'Escolha a fração'], ...units.filter(u => u.owner).map(u => [u.id, `${u.label}, ${u.owner!.name}`] as [string, string])]} />
      <Field label="Pedido em" name="on" type="date" max={today()} defaultValue={today()} required /></Form>}</Loaded>}</Dialog></header>
    <p>Quem vende uma fração precisa de uma declaração com os encargos e as dívidas. A administração tem 10 dias para a entregar (Código Civil, artigo 1424.º-A). Os condóminos também a podem pedir na conta deles.</p>
    {issue.error && <p className="notice bad" role="alert">{issue.error.message}</p>}
    <Loaded query={statements}>{list => <Table head={['Fração', 'Condómino', 'Pedida em', 'Estado', '']} empty="Ainda não há pedidos.">
      {list.map(s => <tr key={s.id}><td>{s.unit}</td><td>{s.person}</td><td>{day(s.requestedOn)}</td><td className={!s.issuedOn && s.deadline < today() ? 'alert' : ''}>{s.issuedOn ? `Emitida em ${day(s.issuedOn)}` : waiting(s)}</td>
        <td className="end">{s.issuedOn ? <Link to={`/declaracao/${s.id}`}>Ver declaração</Link> : <button className="primary" disabled={issue.isPending} onClick={() => issue.mutate(s.id)}>Emitir declaração</button>}</td></tr>)}</Table>}</Loaded></section>
}

export function MyStatement({ unit }: { unit: string }) {
  const statements = useApi<StatementRow[]>('/my/statements')
  const request = useSave(() => api(`/my/units/${unit}/statement`, {}))
  return <Loaded query={statements}>{list => {
    const mine = list.filter(s => s.unitId === unit)
    return <section><h3>Vai vender esta fração?</h3><p>Para a escritura precisa de uma declaração da administração com os encargos e as dívidas.</p>
      {mine.map(s => <p key={s.id}>{s.issuedOn ? <Link to={`/declaracao/${s.id}`}>Declaração de {day(s.issuedOn)}</Link> : `Pedida em ${day(s.requestedOn)}. A administração tem até ${day(s.deadline)} para a entregar.`}</p>)}
      {!mine.some(s => !s.issuedOn) && <button className="start" disabled={request.isPending} onClick={() => request.mutate(undefined)}>Pedir declaração</button>}
      {request.error && <p className="notice bad" role="alert">{request.error.message}</p>}</section>
  }}</Loaded>
}

const Charges = ({ rows, owner }: { rows: StatementLine[]; owner: string }) => <Table head={['Natureza', 'Constituída em', 'Vencimento', ['Valor', 'number']]} empty="">
  {rows.map((l, i) => <tr key={i}><td>{l.description}{l.debtor !== owner && <small>em nome de {l.debtor}</small>}</td><td>{day(l.createdOn)}</td><td>{day(l.dueDate)}</td><td className="number">{money(l.amount)}</td></tr>)}</Table>

export function StatementPage({ source = '/statements' }: { source?: string }) {
  const { id = '' } = useParams()
  const statement = useApi<Statement>(`${source}/${id}`)
  const go = useNavigate()
  return <Loaded query={statement}>{({ content: c, ...s }) => <><button className="plain noprint" onClick={() => go(-1)}>Voltar</button>
    <article className="document"><header className="title"><h1>Declaração de encargos e dívidas</h1><button className="primary noprint" onClick={() => print()}>Imprimir ou guardar em PDF</button></header>
      <p>{c.company}, na qualidade de administração do condomínio {c.building}, {c.address}, NIF {c.buildingNif}, declara, nos termos do artigo 1424.º-A do Código Civil e a pedido de {c.owner}{c.ownerNif && `, NIF ${c.ownerNif}`}, feito em {day(s.requestedOn)}, o seguinte sobre a fração <strong>{c.unit}</strong>, com {c.permilage.toLocaleString('pt-PT')} de permilagem:</p>
      <section><h2>Encargos em vigor</h2>{c.monthlyQuota + c.monthlyReserve === 0 ? <p>Não há quotas aprovadas para este mês.</p> : <table className="sums"><tbody>
        <tr><th scope="row">Quota mensal</th><td className="number">{money(c.monthlyQuota)}</td></tr><tr><th scope="row">Fundo comum de reserva, por mês</th><td className="number">{money(c.monthlyReserve)}</td></tr></tbody>
        <tfoot><tr><th scope="row">Total por mês, a pagar até ao dia {c.dueDay}</th><td className="number">{money(c.monthlyQuota + c.monthlyReserve)}</td></tr></tfoot></table>}
        {c.upcoming.length > 0 && <><p>Já emitidos e ainda dentro do prazo:</p><Charges rows={c.upcoming} owner={c.owner} /></>}</section>
      <section><h2>Dívidas</h2>{c.debts.length === 0 ? <p>Não existem dívidas ao condomínio relativas a esta fração.</p> : <><Charges rows={c.debts} owner={c.owner} />
        <p><strong>Total em dívida: {money(c.debts.reduce((sum, l) => sum + l.amount, 0))}</strong>. Pode ser pago para o IBAN {c.iban.replace(/(.{4})/g, '$1 ').trim()}, com a referência {c.paymentReference}.</p></>}</section>
      <div className="stack"><p>Emitida em {day(s.issuedOn)}. Mostra a situação nesse dia.</p><p className="signature">Pela administração, {c.company}</p></div></article></>}</Loaded>
}

/* Fire insurance */

const coverages: Record<Coverage, string> = { WholeBuilding: 'Todo o prédio (frações e partes comuns)', CommonParts: 'Só as partes comuns', Unit: 'Só uma fração' }

export function InsuranceTab({ id }: { id: string }) {
  const insurance = useApi<Insurance>(`/buildings/${id}/insurance`)
  const remove = useSave((policy: string) => api(`/insurance/${policy}/remove`, {}))
  return <Loaded query={insurance}>{({ policies, commonPartsCovered, uncoveredUnits }) => <section>
    <header><h2>Seguro contra incêndio</h2><Dialog button="Adicionar apólice" title="Adicionar apólice" className="primary">{close => <PolicyForm id={id} done={close} />}</Dialog></header>
    {commonPartsCovered && uncoveredUnits.length === 0 ? <p className="notice">As partes comuns e todas as frações têm seguro válido.</p>
      : <div className="notice bad stack">{!commonPartsCovered && <p>As partes comuns não têm um seguro válido registado.</p>}{uncoveredUnits.length > 0 && <p>Sem seguro válido registado: {uncoveredUnits.join('; ')}.</p>}</div>}
    <p>O seguro contra incêndio é obrigatório para as frações e para as partes comuns, e o valor tem de ser atualizado todos os anos. Se um condómino não fizer o seu no prazo e pelo valor decididos em assembleia, a administração faz o seguro e cobra-lhe o valor.</p>
    {remove.error && <p className="notice bad" role="alert">{remove.error.message}</p>}
    <Table head={['Cobre', 'Seguradora', ['Valor seguro', 'number'], 'Válida até', '']} empty="Ainda não há apólices registadas.">
      {policies.map(p => <tr key={p.id}><td>{p.unit ? `Fração ${p.unit}` : coverages[p.coverage]}</td><td>{p.insurer}<small>Apólice {p.number}</small></td><td className="number">{money(p.insuredAmount)}</td>
        <td className={p.daysLeft <= 30 ? 'alert' : ''}>{day(p.until)}{p.daysLeft < 0 ? <small>Terminou</small> : p.daysLeft <= 30 && <small>{p.daysLeft === 0 ? 'Termina hoje' : p.daysLeft === 1 ? 'Falta 1 dia' : `Faltam ${p.daysLeft} dias`}</small>}</td>
        <td className="end"><button aria-label={`Apagar a apólice ${p.number}`} onClick={() => confirm(`Apagar a apólice ${p.number}?`) && remove.mutate(p.id)}>Apagar</button></td></tr>)}</Table></section>}</Loaded>
}

function PolicyForm({ id, done }: { id: string; done: () => void }) {
  const units = useApi<Unit[]>(`/buildings/${id}/units`)
  const [coverage, setCoverage] = useState<Coverage>('WholeBuilding')
  return <Loaded query={units}>{units => <Form submit="Adicionar apólice" done={done} save={v => api(`/buildings/${id}/insurance`, { coverage, unitId: v.text('unit') || null, insurer: v.text('insurer'), number: v.text('number'), insuredAmount: parseNumber(v.text('amount')), until: v.text('until') })}>
    <Select label="O que cobre" value={coverage} onChange={e => setCoverage(e.target.value as Coverage)} options={Object.entries(coverages)} />
    {coverage === 'Unit' && <Select label="Fração" name="unit" required options={[['', 'Escolha a fração'], ...units.map(u => [u.id, u.label] as [string, string])]} />}
    <Field label="Seguradora" name="insurer" required /><Field label="Número da apólice" name="number" required />
    <div className="pair"><Amount label="Valor seguro" name="amount" /><Field label="Válida até" name="until" type="date" defaultValue={`${thisYear()}-12-31`} required /></div>
    <p>O valor seguro deve ser o custo de reconstruir, não o preço de venda.</p></Form>}</Loaded>
}
