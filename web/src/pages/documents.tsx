import { useState } from 'react'
import { api, day, documentCategories, money, parseNumber, today, type Doc, type Quote, type Supplier, type Work, type WorkKind } from '../api'
import { Amount, Dialog, Field, Form, Loaded, Select, Table, useApi, useSave } from '../ui'
import { SupplierForm } from './accounting'
import { MyCases } from './cases'

const accepted = '.pdf,.jpg,.jpeg,.png,.doc,.docx,.xls,.xlsx,.odt,.ods,.txt,.csv'
const size = (bytes: number) => bytes >= 1048576 ? `${(bytes / 1048576).toLocaleString('pt-PT', { maximumFractionDigits: 1 })} MB` : `${Math.ceil(bytes / 1024)} KB`

/* Documents */

export function DocumentsTab({ id }: { id: string }) {
  const documents = useApi<Doc[]>(`/buildings/${id}/documents`)
  const remove = useSave((document: string) => api(`/buildings/${id}/documents/${document}/remove`, {}))
  return <section><header><h2>Documentos</h2><Dialog button="Adicionar documento" title="Adicionar documento" className="primary">{close => <DocumentForm id={id} done={close} />}</Dialog></header>
    <p>A administração tem de guardar todos os documentos do condomínio (Código Civil, artigo 1436.º). Os condóminos só veem os que escolher mostrar.</p>
    {remove.error && <p className="notice bad" role="alert">{remove.error.message}</p>}
    <Loaded query={documents}>{list => <Table head={['Documento', 'Tipo', 'Data', 'Condóminos', '']} empty="Ainda não há documentos.">
      {list.map(d => <tr key={d.id}><td><a href={`/api/buildings/${id}/documents/${d.id}/file`} download>{d.title}</a><small>{d.fileName}, {size(d.size)}</small></td><td>{documentCategories[d.category]}</td><td>{day(d.date)}</td><td>{d.sharedWithOwners ? 'Podem ver' : 'Não veem'}</td>
        <td className="end"><Dialog button="Editar" title="Editar documento">{close => <DocumentForm id={id} document={d} done={close} />}</Dialog> <button aria-label={`Apagar ${d.title}`} onClick={() => confirm(`Apagar ${d.title}? O ficheiro deixa de existir.`) && remove.mutate(d.id)}>Apagar</button></td></tr>)}</Table>}</Loaded></section>
}

function DocumentForm({ id, document, done }: { id: string; document?: Doc; done: () => void }) {
  const [category, setCategory] = useState<string>(document?.category ?? 'Building')
  return <Form submit={document ? 'Guardar alterações' : 'Adicionar documento'} done={done} save={v => {
    if (document) return api(`/buildings/${id}/documents/${document.id}`, { title: v.text('title'), category, date: v.text('date'), sharedWithOwners: v.checked('shared') }, 'PUT')
    const form = new FormData()
    form.set('file', v.file('file') ?? ''); form.set('title', v.text('title')); form.set('category', category); form.set('date', v.text('date'))
    if (v.checked('shared')) form.set('shared', 'on')
    return api(`/buildings/${id}/documents`, form)
  }}>
    {!document && <Field label="Ficheiro" name="file" type="file" accept={accepted} hint="PDF, imagem, Word, Excel ou texto, até 10 MB." required />}
    <Field label="Título" name="title" defaultValue={document?.title} required />
    <div className="pair"><Select label="Tipo" value={category} onChange={e => setCategory(e.target.value)} options={Object.entries(documentCategories)} />
      <Field label="Data" name="date" type="date" defaultValue={document?.date ?? today()} required /></div>
    <label className="check"><input type="checkbox" name="shared" defaultChecked={document?.sharedWithOwners} />Mostrar aos condóminos</label>
    {category === 'Notification' && <p className="notice">A lei manda dar a conhecer aos condóminos as notificações que o condomínio recebe. Mostre-lhes este documento e avise-os por escrito se for de um processo.</p>}
  </Form>
}

export function MyDocuments() {
  const documents = useApi<Doc[]>('/my/documents')
  return <><h1>Documentos</h1><Loaded query={documents}>{list => <Table head={['Documento', 'Condomínio', 'Data']} empty="A administração ainda não partilhou documentos.">
    {list.map(d => <tr key={d.id}><td><a href={`/api/my/documents/${d.id}/file`} download>{d.title}</a><small>{documentCategories[d.category]}, {size(d.size)}</small></td><td>{d.building}</td><td>{day(d.date)}</td></tr>)}</Table>}</Loaded><MyCases /></>
}

/* Works and their quotes */

const kinds: Record<WorkKind, string> = { Extraordinary: 'Conservação extraordinária', Innovation: 'Inovação', Ordinary: 'Conservação normal' }

export function WorksTab({ id }: { id: string }) {
  const works = useApi<Work[]>(`/buildings/${id}/works`)
  return <section><header><h2>Obras</h2><Dialog button="Nova obra" title="Nova obra" className="primary">{close => <WorkForm id={id} done={close} />}</Dialog></header>
    <p>Antes de a assembleia decidir obras de conservação extraordinária ou inovações, a administração tem de apresentar pelo menos três orçamentos de empresas diferentes. O regulamento ou a assembleia podem decidir outra coisa (Código Civil, artigo 1436.º).</p>
    <Loaded query={works}>{list => list.length === 0 ? <p className="empty">Ainda não há obras.</p> : <>{list.map(w => <WorkItem key={w.id} building={id} work={w} />)}</>}</Loaded></section>
}

function WorkForm({ id, work, done }: { id: string; work?: Work; done: () => void }) {
  const [kind, setKind] = useState<WorkKind>(work?.kind ?? 'Extraordinary')
  return <Form submit="Guardar obra" done={done} save={v => api(`/buildings/${id}/works${work ? `/${work.id}` : ''}`, { title: v.text('title'), kind, fewerQuotesAllowed: v.checked('fewer') }, work ? 'PUT' : 'POST')}>
    <Field label="Que obra é" name="title" placeholder="Pintura da fachada" defaultValue={work?.title} required />
    <Select label="Tipo de obra" value={kind} onChange={e => setKind(e.target.value as WorkKind)} options={Object.entries(kinds)} />
    {kind !== 'Ordinary' && <label className="check"><input type="checkbox" name="fewer" defaultChecked={work?.fewerQuotesAllowed} />O regulamento ou a assembleia aceitam menos de três orçamentos</label>}</Form>
}

function WorkItem({ building, work: w }: { building: string; work: Work }) {
  const path = `/buildings/${building}/works/${w.id}`
  const change = useSave((action: string) => api(`${path}${action}`, {}))
  const lowest = Math.min(...w.quotes.map(q => q.amount))
  const chosen = w.quotes.some(q => q.chosen)
  const difference = (q: Quote) => q.amount === lowest ? w.quotes.length > 1 && <small>O mais baixo</small> : <small>Mais {money(q.amount - lowest)}</small>
  return <article><header className="title"><div><h3>{w.title}</h3><p>{kinds[w.kind]}</p></div>
    <div className="actions"><Dialog button="Adicionar orçamento" title={`Orçamento para ${w.title}`}>{close => <QuoteForm path={path} done={close} />}</Dialog>
      <Dialog button="Editar" title="Editar obra">{close => <WorkForm id={building} work={w} done={close} />}</Dialog>
      {!chosen && <button aria-label={`Apagar ${w.title}`} onClick={() => confirm(`Apagar ${w.title} e os seus orçamentos?`) && change.mutate('/remove')}>Apagar</button>}</div></header>
    {w.missingQuotes > 0 && <p className="notice">{w.missingQuotes === 1 ? 'Falta 1 orçamento de outra empresa.' : `Faltam ${w.missingQuotes} orçamentos de ${w.quotes.length ? 'outras empresas' : 'empresas diferentes'}.`}</p>}
    {change.error && <p className="notice bad" role="alert">{change.error.message}</p>}
    <Table head={['Empresa', 'Data', ['Valor com IVA', 'number'], '']} empty="Ainda não há orçamentos.">
      {w.quotes.map(q => <tr key={q.id}><td>{q.supplier}{q.chosen && <small><strong>Escolhido</strong></small>}{q.note && <small>{q.note}</small>}{q.documentId && <small><a href={`/api/buildings/${building}/documents/${q.documentId}/file`} download>Ver ficheiro</a></small>}</td><td>{day(q.date)}</td>
        <td className="number">{money(q.amount)}{difference(q)}</td>
        <td className="end">{!q.chosen && <>{w.missingQuotes === 0 && <button onClick={() => change.mutate(`/quotes/${q.id}/choose`)} aria-label={`Escolher ${q.supplier}`} disabled={change.isPending}>Escolher</button>} <button aria-label={`Apagar o orçamento de ${q.supplier}`} onClick={() => confirm(`Apagar o orçamento de ${q.supplier}?`) && change.mutate(`/quotes/${q.id}/remove`)}>Apagar</button></>}</td></tr>)}</Table></article>
}

function QuoteForm({ path, done }: { path: string; done: () => void }) {
  const suppliers = useApi<Supplier[]>('/suppliers')
  const [adding, setAdding] = useState(false)
  const [supplier, setSupplier] = useState('')
  if (adding) return <SupplierForm done={s => { setSupplier(s.id); setAdding(false) }} />
  return <Loaded query={suppliers}>{suppliers => <Form submit="Guardar orçamento" done={done} save={v => {
    const form = new FormData()
    form.set('supplier', supplier); form.set('amount', String(parseNumber(v.text('amount')))); form.set('date', v.text('date')); form.set('note', v.text('note'))
    const file = v.file('file')
    if (file) form.set('file', file)
    return api(`${path}/quotes`, form)
  }}>
    <Select label="Fornecedor" required value={supplier} onChange={e => setSupplier(e.target.value)} options={[['', 'Escolha o fornecedor'], ...suppliers.map(s => [s.id, s.name] as [string, string])]} />
    <button type="button" className="plain" onClick={() => setAdding(true)}>Adicionar fornecedor novo</button>
    <div className="pair"><Amount label="Valor com IVA" name="amount" /><Field label="Data do orçamento" name="date" type="date" defaultValue={today()} required /></div>
    <Field label="Nota" name="note" placeholder="Prazo, garantia, o que inclui" />
    <Field label="Ficheiro do orçamento" name="file" type="file" accept={accepted} hint="Fica também guardado nos documentos." /></Form>}</Loaded>
}
