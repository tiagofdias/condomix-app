import { useState } from 'react'
import { api, caseKinds, day, today, type Building, type Debt, type LegalCase } from '../api'
import { Area, Dialog, Field, Form, Loaded, Select, useApi } from '../ui'
import { t } from '../lang'

export function CasesTab({ id }: { id: string }) {
  const cases = useApi<LegalCase[]>(`/buildings/${id}/cases`)
  return <section><header><h2>{t`Processos`}</h2><Dialog button={t`Novo processo`} title={t`Novo processo`} className="primary">{close => <CaseForm id={id} done={close} />}</Dialog></header>
    <p>{t`A administração tem de avisar os condóminos, por escrito ou por e-mail, quando o condomínio é citado ou notificado num processo, e depois pelo menos de seis em seis meses (Código Civil, artigo 1436.º).`}</p>
    <Loaded query={cases}>{list => list.length === 0 ? <p className="empty">{t`Não há processos.`}</p> : <>{list.map(c => <article key={c.id}><header className="title"><CaseTitle item={c} />
      <div className="actions"><Dialog button={t`Registar andamento`} title={t`Registar andamento`}>{close => <Form submit={t`Registar andamento`} done={close} save={v => api(`/buildings/${id}/cases/${c.id}/events`, { date: v.text('date'), text: v.text('text') })}>
        <Field label={t`Data`} name="date" type="date" max={today()} defaultValue={today()} required /><Area label={t`O que aconteceu`} name="text" required /></Form>}</Dialog>
        {!c.confidential && <Dialog button={t`Avisar condóminos`} title={t`Avisar condóminos`}>{close => <NoticeForm id={id} item={c} done={close} />}</Dialog>}
        <Dialog button={t`Editar`} title={t`Editar processo`}>{close => <CaseForm id={id} item={c} done={close} />}</Dialog></div></header>
      <Notice item={c} /><Events item={c} /></article>)}</>}</Loaded></section>
}

const CaseTitle = ({ item: c }: { item: LegalCase }) => <div><h3>{c.title}</h3><p>{caseKinds[c.kind]}{c.number && t`, n.º ${c.number}`}{c.court && `, ${c.court}`}. {c.closedOn ? t`De ${day(c.startedOn)} a ${day(c.closedOn)}` : t`Aberto desde ${day(c.startedOn)}`}.</p></div>

const Events = ({ item: c }: { item: LegalCase }) => c.events.length === 0 ? <p className="empty">{t`Ainda não há andamentos.`}</p>
  : <table><tbody>{c.events.map(e => <tr key={e.id}><td style={{ width: '8rem' }}>{day(e.date)}</td><td>{e.text}</td></tr>)}</tbody></table>

function Notice({ item: c }: { item: LegalCase }) {
  if (c.confidential) return <p className="notice">{t`Confidencial. Os condóminos não veem este processo.`}</p>
  if (!c.nextNotice) return <p>{t`Condóminos avisados em ${day(c.informedOn!)}.`}</p>
  if (!c.informedOn) return <p className="notice bad">{t`Avise os condóminos deste processo.`}</p>
  if (c.closedOn) return <p className="notice bad">{t`Avise os condóminos de que o processo acabou.`}</p>
  const late = c.nextNotice < today()
  return <p className={late ? 'notice bad' : ''}>{t`Condóminos avisados em ${day(c.informedOn)}. ${late ? t`O aviso seguinte devia ter seguido até ${day(c.nextNotice)}.` : t`Próximo aviso até ${day(c.nextNotice)}.`}`}</p>
}

function CaseForm({ id, item, done }: { id: string; item?: LegalCase; done: () => void }) {
  const debts = useApi<Debt[]>(`/buildings/${id}/debts`)
  return <Loaded query={debts}>{debts => {
    const about = item?.unitId ? `${item.unitId}|${item.personId}` : ''
    const options: [string, string][] = [['', t`Não é sobre uma dívida`], ...debts.map(d => [`${d.unitId}|${d.personId}`, `${d.unitLabel}, ${d.personName}`] as [string, string])]
    if (about && !options.some(([value]) => value === about)) options.push([about, t`Dívida já paga`])
    return <Form submit={t`Guardar processo`} done={done} save={v => {
      const [unitId, personId] = v.text('about').split('|')
      return api(`/buildings/${id}/cases${item ? `/${item.id}` : ''}`, { kind: v.text('kind'), title: v.text('title'), number: v.text('number'), court: v.text('court'), startedOn: v.text('started'), closedOn: v.text('closed') || null,
        confidential: v.checked('confidential'), unitId: unitId || null, personId: personId || null }, item ? 'PUT' : 'POST')
    }}>
      <Field label={t`Assunto`} name="title" defaultValue={item?.title} hint={t`Os condóminos veem este texto.`} required />
      <Select label={t`Tipo`} name="kind" defaultValue={item?.kind} options={Object.entries(caseKinds)} />
      <Select label={t`Dívida de`} name="about" defaultValue={about} options={options} />
      <div className="pair"><Field label={t`Número`} name="number" defaultValue={item?.number ?? ''} /><Field label={t`Tribunal ou entidade`} name="court" defaultValue={item?.court ?? ''} /></div>
      <div className="pair"><Field label={t`Começou em`} name="started" type="date" max={today()} defaultValue={item?.startedOn ?? today()} required />{item && <Field label={t`Acabou em`} name="closed" type="date" max={today()} defaultValue={item.closedOn ?? ''} />}</div>
      <label className="check"><input type="checkbox" name="confidential" defaultChecked={item?.confidential} />{t`Está em segredo de justiça ou é confidencial`}</label></Form>
  }}</Loaded>
}

function NoticeForm({ id, item: c, done }: { id: string; item: LegalCase; done: () => void }) {
  const building = useApi<Building>(`/buildings/${id}`)
  const [copied, setCopied] = useState(false)
  return <Loaded query={building}>{b => {
    const news = c.events.filter(e => !c.informedOn || e.date >= c.informedOn).reverse()
    const text = [t`Assunto: ${b.name}, processo sobre ${c.title}`, '', t`Caros condóminos,`, '',
      t`Informamos sobre o processo "${c.title}" (${caseKinds[c.kind].toLowerCase()}${c.number ? t`, n.º ${c.number}` : ''}${c.court ? `, ${c.court}` : ''}), que começou em ${day(c.startedOn)}${c.closedOn ? t` e acabou em ${day(c.closedOn)}` : ''}.`, '',
      ...(news.length ? news.map(e => `${day(e.date)}: ${e.text}`) : [t`Não há novidades desde o último aviso.`]), '', t`A administração do condomínio`].join('\n')
    return <Form submit={t`Registar aviso`} done={done} save={v => api(`/buildings/${id}/cases/${c.id}/informed`, { on: v.text('on') })}>
      <p>{t`O Condomix não envia e-mails. Copie o texto, envie-o aos condóminos e registe aqui o dia.`}</p>
      <Area label={t`Texto do aviso`} readOnly rows={9} value={text} />
      <button type="button" onClick={async () => { await navigator.clipboard.writeText(text); setCopied(true) }}>{copied ? t`Copiado` : t`Copiar texto`}</button>
      <Field label={t`Enviado em`} name="on" type="date" min={c.startedOn} max={today()} defaultValue={today()} required /></Form>
  }}</Loaded>
}

export function MyCases() {
  const cases = useApi<LegalCase[]>('/my/cases')
  return <Loaded query={cases}>{list => list.length === 0 ? null : <section><h2>{t`Processos do condomínio`}</h2>{list.map(c => <article key={c.id}><CaseTitle item={c} /><Events item={c} /></article>)}</section>}</Loaded>
}
