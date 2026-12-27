import { useState } from 'react'
import { api, caseKinds, day, today, type Building, type Debt, type LegalCase } from '../api'
import { Area, Dialog, Field, Form, Loaded, Select, useApi } from '../ui'

export function CasesTab({ id }: { id: string }) {
  const cases = useApi<LegalCase[]>(`/buildings/${id}/cases`)
  return <section><header><h2>Processos</h2><Dialog button="Novo processo" title="Novo processo" className="primary">{close => <CaseForm id={id} done={close} />}</Dialog></header>
    <p>A administração tem de avisar os condóminos, por escrito ou por e-mail, quando o condomínio é citado ou notificado num processo, e depois pelo menos de seis em seis meses (Código Civil, artigo 1436.º).</p>
    <Loaded query={cases}>{list => list.length === 0 ? <p className="empty">Não há processos.</p> : <>{list.map(c => <article key={c.id}><header className="title"><CaseTitle item={c} />
      <div className="actions"><Dialog button="Registar andamento" title="Registar andamento">{close => <Form submit="Registar andamento" done={close} save={v => api(`/buildings/${id}/cases/${c.id}/events`, { date: v.text('date'), text: v.text('text') })}>
        <Field label="Data" name="date" type="date" max={today()} defaultValue={today()} required /><Area label="O que aconteceu" name="text" required /></Form>}</Dialog>
        {!c.confidential && <Dialog button="Avisar condóminos" title="Avisar condóminos">{close => <NoticeForm id={id} item={c} done={close} />}</Dialog>}
        <Dialog button="Editar" title="Editar processo">{close => <CaseForm id={id} item={c} done={close} />}</Dialog></div></header>
      <Notice item={c} /><Events item={c} /></article>)}</>}</Loaded></section>
}

const CaseTitle = ({ item: c }: { item: LegalCase }) => <div><h3>{c.title}</h3><p>{caseKinds[c.kind]}{c.number && `, n.º ${c.number}`}{c.court && `, ${c.court}`}. {c.closedOn ? `De ${day(c.startedOn)} a ${day(c.closedOn)}` : `Aberto desde ${day(c.startedOn)}`}.</p></div>

const Events = ({ item: c }: { item: LegalCase }) => c.events.length === 0 ? <p className="empty">Ainda não há andamentos.</p>
  : <table><tbody>{c.events.map(e => <tr key={e.id}><td style={{ width: '8rem' }}>{day(e.date)}</td><td>{e.text}</td></tr>)}</tbody></table>

function Notice({ item: c }: { item: LegalCase }) {
  if (c.confidential) return <p className="notice">Confidencial. Os condóminos não veem este processo.</p>
  if (!c.nextNotice) return <p>Condóminos avisados em {day(c.informedOn!)}.</p>
  if (!c.informedOn) return <p className="notice bad">Avise os condóminos deste processo.</p>
  if (c.closedOn) return <p className="notice bad">Avise os condóminos de que o processo acabou.</p>
  const late = c.nextNotice < today()
  return <p className={late ? 'notice bad' : ''}>Condóminos avisados em {day(c.informedOn)}. {late ? `O aviso seguinte devia ter seguido até ${day(c.nextNotice)}.` : `Próximo aviso até ${day(c.nextNotice)}.`}</p>
}

function CaseForm({ id, item, done }: { id: string; item?: LegalCase; done: () => void }) {
  const debts = useApi<Debt[]>(`/buildings/${id}/debts`)
  return <Loaded query={debts}>{debts => {
    const about = item?.unitId ? `${item.unitId}|${item.personId}` : ''
    const options: [string, string][] = [['', 'Não é sobre uma dívida'], ...debts.map(d => [`${d.unitId}|${d.personId}`, `${d.unitLabel}, ${d.personName}`] as [string, string])]
    if (about && !options.some(([value]) => value === about)) options.push([about, 'Dívida já paga'])
    return <Form submit="Guardar processo" done={done} save={v => {
      const [unitId, personId] = v.text('about').split('|')
      return api(`/buildings/${id}/cases${item ? `/${item.id}` : ''}`, { kind: v.text('kind'), title: v.text('title'), number: v.text('number'), court: v.text('court'), startedOn: v.text('started'), closedOn: v.text('closed') || null,
        confidential: v.checked('confidential'), unitId: unitId || null, personId: personId || null }, item ? 'PUT' : 'POST')
    }}>
      <Field label="Assunto" name="title" defaultValue={item?.title} hint="Os condóminos veem este texto." required />
      <Select label="Tipo" name="kind" defaultValue={item?.kind} options={Object.entries(caseKinds)} />
      <Select label="Dívida de" name="about" defaultValue={about} options={options} />
      <div className="pair"><Field label="Número" name="number" defaultValue={item?.number ?? ''} /><Field label="Tribunal ou entidade" name="court" defaultValue={item?.court ?? ''} /></div>
      <div className="pair"><Field label="Começou em" name="started" type="date" max={today()} defaultValue={item?.startedOn ?? today()} required />{item && <Field label="Acabou em" name="closed" type="date" max={today()} defaultValue={item.closedOn ?? ''} />}</div>
      <label className="check"><input type="checkbox" name="confidential" defaultChecked={item?.confidential} />Está em segredo de justiça ou é confidencial</label></Form>
  }}</Loaded>
}

function NoticeForm({ id, item: c, done }: { id: string; item: LegalCase; done: () => void }) {
  const building = useApi<Building>(`/buildings/${id}`)
  const [copied, setCopied] = useState(false)
  return <Loaded query={building}>{b => {
    const news = c.events.filter(e => !c.informedOn || e.date >= c.informedOn).reverse()
    const text = [`Assunto: ${b.name}, processo sobre ${c.title}`, '', 'Caros condóminos,', '',
      `Informamos sobre o processo "${c.title}" (${caseKinds[c.kind].toLowerCase()}${c.number ? `, n.º ${c.number}` : ''}${c.court ? `, ${c.court}` : ''}), que começou em ${day(c.startedOn)}${c.closedOn ? ` e acabou em ${day(c.closedOn)}` : ''}.`, '',
      ...(news.length ? news.map(e => `${day(e.date)}: ${e.text}`) : ['Não há novidades desde o último aviso.']), '', 'A administração do condomínio'].join('\n')
    return <Form submit="Registar aviso" done={done} save={v => api(`/buildings/${id}/cases/${c.id}/informed`, { on: v.text('on') })}>
      <p>O Condomix não envia e-mails. Copie o texto, envie-o aos condóminos e registe aqui o dia.</p>
      <Area label="Texto do aviso" readOnly rows={9} value={text} />
      <button type="button" onClick={async () => { await navigator.clipboard.writeText(text); setCopied(true) }}>{copied ? 'Copiado' : 'Copiar texto'}</button>
      <Field label="Enviado em" name="on" type="date" min={c.startedOn} max={today()} defaultValue={today()} required /></Form>
  }}</Loaded>
}

export function MyCases() {
  const cases = useApi<LegalCase[]>('/my/cases')
  return <Loaded query={cases}>{list => list.length === 0 ? null : <section><h2>Processos do condomínio</h2>{list.map(c => <article key={c.id}><CaseTitle item={c} /><Events item={c} /></article>)}</section>}</Loaded>
}
