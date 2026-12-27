import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { api, day, money, parseNumber, thisYear, today, type Coverage, type Insurance, type Statement, type StatementLine, type StatementRow, type Unit } from '../api'
import { Amount, Dialog, Field, Form, Loaded, Select, Table, Translation, useApi, useSave } from '../ui'
import { locale, recorded, t } from '../lang'

/* The declaration an owner needs to sell */

const waiting = (s: StatementRow) => `${s.deadline < today() ? t`O prazo terminou em` : t`Responda até`} ${day(s.deadline)}`

/** Shown on every tab of the building, because the law gives only 10 days. */
export function PendingStatements({ id }: { id: string }) {
  const { data } = useApi<StatementRow[]>(`/buildings/${id}/statements`)
  const open = data?.filter(s => !s.issuedOn) ?? []
  return open.length === 0 ? null : <div className={`notice title ${open.some(s => s.deadline < today()) ? 'bad' : ''}`}>
    <p>{open.map(s => t`${s.person} pediu a declaração de dívidas da fração ${s.unit}. ${waiting(s)}.`).join(' ')}</p><Link to={`/condominios/${id}/dividas`}>{open.length === 1 ? t`Ver pedido` : t`Ver pedidos`}</Link></div>
}

export function StatementsSection({ id }: { id: string }) {
  const statements = useApi<StatementRow[]>(`/buildings/${id}/statements`)
  const units = useApi<Unit[]>(`/buildings/${id}/units`)
  const issue = useSave((statement: string) => api(`/statements/${statement}/issue`, {}))
  return <section><header><h2>{t`Declarações para venda`}</h2><Dialog button={t`Registar pedido`} title={t`Registar pedido de declaração`}>{close => <Loaded query={units}>{units =>
    <Form submit={t`Registar pedido`} done={close} save={v => api(`/units/${v.text('unit')}/statements`, { requestedOn: v.text('on') })}>
      <Select label={t`Fração`} name="unit" required options={[['', t`Escolha a fração`], ...units.filter(u => u.owner).map(u => [u.id, `${u.label}, ${u.owner!.name}`] as [string, string])]} />
      <Field label={t`Pedido em`} name="on" type="date" max={today()} defaultValue={today()} required /></Form>}</Loaded>}</Dialog></header>
    <p>{t`Quem vende uma fração precisa de uma declaração com os encargos e as dívidas. A administração tem 10 dias para a entregar (Código Civil, artigo 1424.º-A). Os condóminos também a podem pedir na conta deles.`}</p>
    {issue.error && <p className="notice bad" role="alert">{issue.error.message}</p>}
    <Loaded query={statements}>{list => <Table head={[t`Fração`, t`Condómino`, t`Pedida em`, t`Estado`, '']} empty={t`Ainda não há pedidos.`}>
      {list.map(s => <tr key={s.id}><td>{s.unit}</td><td>{s.person}</td><td>{day(s.requestedOn)}</td><td className={!s.issuedOn && s.deadline < today() ? 'alert' : ''}>{s.issuedOn ? t`Emitida em ${day(s.issuedOn)}` : waiting(s)}</td>
        <td className="end">{s.issuedOn ? <Link to={`/declaracao/${s.id}`}>{t`Ver declaração`}</Link> : <button className="primary" disabled={issue.isPending} onClick={() => issue.mutate(s.id)}>{t`Emitir declaração`}</button>}</td></tr>)}</Table>}</Loaded></section>
}

export function MyStatement({ unit }: { unit: string }) {
  const statements = useApi<StatementRow[]>('/my/statements')
  const request = useSave(() => api(`/my/units/${unit}/statement`, {}))
  return <Loaded query={statements}>{list => {
    const mine = list.filter(s => s.unitId === unit)
    return <section><h3>{t`Vai vender esta fração?`}</h3><p>{t`Para a escritura precisa de uma declaração da administração com os encargos e as dívidas.`}</p>
      {mine.map(s => <p key={s.id}>{s.issuedOn ? <Link to={`/declaracao/${s.id}`}>{t`Declaração de ${day(s.issuedOn)}`}</Link> : t`Pedida em ${day(s.requestedOn)}. A administração tem até ${day(s.deadline)} para a entregar.`}</p>)}
      {!mine.some(s => !s.issuedOn) && <button className="start" disabled={request.isPending} onClick={() => request.mutate(undefined)}>{t`Pedir declaração`}</button>}
      {request.error && <p className="notice bad" role="alert">{request.error.message}</p>}</section>
  }}</Loaded>
}

const Charges = ({ rows, owner }: { rows: StatementLine[]; owner: string }) => <Table head={[t`Natureza`, t`Constituída em`, t`Vencimento`, [t`Valor`, 'number']]} empty="">
  {rows.map((l, i) => <tr key={i}><td>{recorded(l.description)}{l.debtor !== owner && <small>{t`em nome de ${l.debtor}`}</small>}</td><td>{day(l.createdOn)}</td><td>{day(l.dueDate)}</td><td className="number">{money(l.amount)}</td></tr>)}</Table>

export function StatementPage({ source = '/statements' }: { source?: string }) {
  const { id = '' } = useParams()
  const statement = useApi<Statement>(`${source}/${id}`)
  const go = useNavigate()
  return <Loaded query={statement}>{({ content: c, ...s }) => <><button className="plain noprint" onClick={() => go(-1)}>{t`Voltar`}</button>
    <article className="document"><header className="title"><h1>{t`Declaração de encargos e dívidas`}</h1><button className="primary noprint" onClick={() => print()}>{t`Imprimir ou guardar em PDF`}</button></header><Translation />
      <p>{t`${c.company}, na qualidade de administração do condomínio ${c.building}, ${c.address}, NIF ${c.buildingNif}, declara, nos termos do artigo 1424.º-A do Código Civil e a pedido de ${c.owner}${c.ownerNif && t`, NIF ${c.ownerNif}`}, feito em ${day(s.requestedOn)}, o seguinte sobre a fração `}<strong>{c.unit}</strong>{t`, com ${c.permilage.toLocaleString(locale)} de permilagem:`}</p>
      <section><h2>{t`Encargos em vigor`}</h2>{c.monthlyQuota + c.monthlyReserve === 0 ? <p>{t`Não há quotas aprovadas para este mês.`}</p> : <table className="sums"><tbody>
        <tr><th scope="row">{t`Quota mensal`}</th><td className="number">{money(c.monthlyQuota)}</td></tr><tr><th scope="row">{t`Fundo comum de reserva, por mês`}</th><td className="number">{money(c.monthlyReserve)}</td></tr></tbody>
        <tfoot><tr><th scope="row">{t`Total por mês, a pagar até ao dia ${c.dueDay}`}</th><td className="number">{money(c.monthlyQuota + c.monthlyReserve)}</td></tr></tfoot></table>}
        {c.upcoming.length > 0 && <><p>{t`Já emitidos e ainda dentro do prazo:`}</p><Charges rows={c.upcoming} owner={c.owner} /></>}</section>
      <section><h2>{t`Dívidas`}</h2>{c.debts.length === 0 ? <p>{t`Não existem dívidas ao condomínio relativas a esta fração.`}</p> : <><Charges rows={c.debts} owner={c.owner} />
        <p><strong>{t`Total em dívida: ${money(c.debts.reduce((sum, l) => sum + l.amount, 0))}`}</strong>{t`. Pode ser pago para o IBAN ${c.iban.replace(/(.{4})/g, '$1 ').trim()}, com a referência ${c.paymentReference}.`}</p></>}</section>
      <div className="stack"><p>{t`Emitida em ${day(s.issuedOn)}. Mostra a situação nesse dia.`}</p><p className="signature">{t`Pela administração, ${c.company}`}</p></div></article></>}</Loaded>
}

/* Fire insurance */

const coverages: Record<Coverage, string> = { WholeBuilding: t`Todo o prédio (frações e partes comuns)`, CommonParts: t`Só as partes comuns`, Unit: t`Só uma fração` }

export function InsuranceTab({ id }: { id: string }) {
  const insurance = useApi<Insurance>(`/buildings/${id}/insurance`)
  const remove = useSave((policy: string) => api(`/insurance/${policy}/remove`, {}))
  return <Loaded query={insurance}>{({ policies, commonPartsCovered, uncoveredUnits }) => <section>
    <header><h2>{t`Seguro contra incêndio`}</h2><Dialog button={t`Adicionar apólice`} title={t`Adicionar apólice`} className="primary">{close => <PolicyForm id={id} done={close} />}</Dialog></header>
    {commonPartsCovered && uncoveredUnits.length === 0 ? <p className="notice">{t`As partes comuns e todas as frações têm seguro válido.`}</p>
      : <div className="notice bad stack">{!commonPartsCovered && <p>{t`As partes comuns não têm um seguro válido registado.`}</p>}{uncoveredUnits.length > 0 && <p>{t`Sem seguro válido registado: ${uncoveredUnits.join('; ')}.`}</p>}</div>}
    <p>{t`O seguro contra incêndio é obrigatório para as frações e para as partes comuns, e o valor tem de ser atualizado todos os anos. Se um condómino não fizer o seu no prazo e pelo valor decididos em assembleia, a administração faz o seguro e cobra-lhe o valor.`}</p>
    {remove.error && <p className="notice bad" role="alert">{remove.error.message}</p>}
    <Table head={[t`Cobre`, t`Seguradora`, [t`Valor seguro`, 'number'], t`Válida até`, '']} empty={t`Ainda não há apólices registadas.`}>
      {policies.map(p => <tr key={p.id}><td>{p.unit ? t`Fração ${p.unit}` : coverages[p.coverage]}</td><td>{p.insurer}<small>{t`Apólice ${p.number}`}</small></td><td className="number">{money(p.insuredAmount)}</td>
        <td className={p.daysLeft <= 30 ? 'alert' : ''}>{day(p.until)}{p.daysLeft < 0 ? <small>{t`Terminou`}</small> : p.daysLeft <= 30 && <small>{p.daysLeft === 0 ? t`Termina hoje` : p.daysLeft === 1 ? t`Falta 1 dia` : t`Faltam ${p.daysLeft} dias`}</small>}</td>
        <td className="end"><button aria-label={t`Apagar a apólice ${p.number}`} onClick={() => confirm(t`Apagar a apólice ${p.number}?`) && remove.mutate(p.id)}>{t`Apagar`}</button></td></tr>)}</Table></section>}</Loaded>
}

function PolicyForm({ id, done }: { id: string; done: () => void }) {
  const units = useApi<Unit[]>(`/buildings/${id}/units`)
  const [coverage, setCoverage] = useState<Coverage>('WholeBuilding')
  return <Loaded query={units}>{units => <Form submit={t`Adicionar apólice`} done={done} save={v => api(`/buildings/${id}/insurance`, { coverage, unitId: v.text('unit') || null, insurer: v.text('insurer'), number: v.text('number'), insuredAmount: parseNumber(v.text('amount')), until: v.text('until') })}>
    <Select label={t`O que cobre`} value={coverage} onChange={e => setCoverage(e.target.value as Coverage)} options={Object.entries(coverages)} />
    {coverage === 'Unit' && <Select label={t`Fração`} name="unit" required options={[['', t`Escolha a fração`], ...units.map(u => [u.id, u.label] as [string, string])]} />}
    <Field label={t`Seguradora`} name="insurer" required /><Field label={t`Número da apólice`} name="number" required />
    <div className="pair"><Amount label={t`Valor seguro`} name="amount" /><Field label={t`Válida até`} name="until" type="date" defaultValue={`${thisYear()}-12-31`} required /></div>
    <p>{t`O valor seguro deve ser o custo de reconstruir, não o preço de venda.`}</p></Form>}</Loaded>
}
