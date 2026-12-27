import { useState } from 'react'
import { api, type Link, type Person } from '../api'
import { Dialog, Field, Form, InviteLink, Loaded, PasswordLink, Table, useApi, useSave } from '../ui'
import { lang, t } from '../lang'

export function PersonForm({ person, done }: { person?: Person; done: (saved: { id: string }) => void }) {
  return <Form submit={person ? t`Guardar alterações` : t`Adicionar pessoa`} done={done} save={v =>
    api<{ id: string }>(person ? `/people/${person.id}` : '/people', { name: v.text('name'), nif: v.text('nif'), email: v.text('email'), phone: v.text('phone') }, person ? 'PUT' : 'POST')}>
    <Field label={t`Nome`} name="name" defaultValue={person?.name} required />
    <Field label={t`NIF (opcional)`} name="nif" inputMode="numeric" maxLength={9} defaultValue={person?.nif ?? ''} />
    <Field label={t`E-mail (opcional)`} name="email" type="email" defaultValue={person?.email ?? ''} hint={t`Necessário para dar acesso à área do condómino.`} />
    <Field label={t`Telefone (opcional)`} name="phone" type="tel" defaultValue={person?.phone ?? ''} />
  </Form>
}

export function PeoplePage() {
  const people = useApi<Person[]>('/people')
  const [search, setSearch] = useState('')
  const plain = (text: string) => text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
  return <>
    <header className="title"><h1>{t`Pessoas`}</h1><Dialog button={t`Nova pessoa`} title={t`Nova pessoa`} className="primary">{close => <PersonForm done={close} />}</Dialog></header>
    <Field label={t`Procurar por nome ou fração`} type="search" value={search} onChange={e => setSearch(e.target.value)} />
    <Loaded query={people}>{list => <Table head={[t`Nome`, t`Frações`, t`Contacto`, t`Acesso`, '']} empty={t`Ainda não há pessoas. Adicione os proprietários das frações.`}>
      {list.filter(p => plain([p.name, ...p.units].join(' ')).includes(plain(search))).map(p => <tr key={p.id}>
        <td>{p.name}</td><td>{p.units.map(u => <div key={u}>{u}</div>)}</td><td>{[p.email, p.phone].filter(Boolean).map(c => <div key={c}>{c}</div>)}</td>
        <td>{p.hasAccount ? t`Ativo` : t`Sem conta`}</td>
        <td className="end">{!p.hasAccount && p.email && <Dialog button={t`Convidar`} title={t`Convidar ${p.name}`}>{() => <Invite person={p} />}</Dialog>}
          {p.hasAccount && <Dialog button={t`Nova palavra-passe`} title={t`Nova palavra-passe para ${p.name}`}>{() => <PasswordLink path={`/people/${p.id}/password-link`} name={p.name} />}</Dialog>}
          <Dialog button={t`Editar`} title={p.name}>{close => <div className="stack"><PersonForm person={p} done={close} /><PersonData person={p} done={close} /></div>}</Dialog></td>
      </tr>)}
    </Table>}</Loaded>
  </>
}

function PersonData({ person, done }: { person: Person; done: () => void }) {
  const erase = useSave(() => api(`/people/${person.id}/erase`, {}), done)
  return <section><h3>{t`Dados pessoais`}</h3>
    <p><a href={`/api/people/${person.id}/data?lang=${lang}`} download>{t`Descarregar uma cópia dos dados`}</a>{t`, para entregar a esta pessoa se ela a pedir. Não inclui processos confidenciais.`}</p>
    {person.units.length > 0 ? <p className="quiet">{t`Só pode apagar os dados de quem já não é proprietário de nenhuma fração.`}</p> : <>
      <p>{t`Pode apagar o e-mail, o telefone e a conta. O nome e o NIF ficam se houver registos do condomínio que precisem deles.`}</p>
      {erase.error && <p className="notice bad" role="alert">{erase.error.message}</p>}
      <button className="start" disabled={erase.isPending} onClick={() => confirm(t`Apagar os dados pessoais de ${person.name}? Não é possível desfazer.`) && erase.mutate(undefined)}>{t`Apagar dados pessoais`}</button></>}
  </section>
}

function Invite({ person }: { person: Person }) {
  const invite = useSave(() => api<Link>(`/people/${person.id}/invite`, {}))
  if (invite.data) return <InviteLink {...invite.data} />
  return <div className="stack"><p>{t`${person.name} vai ver as suas quotas, pagamentos e recibos, e as contas do condomínio.`}</p>
    {invite.error && <p className="notice bad" role="alert">{invite.error.message}</p>}
    <button className="primary" disabled={invite.isPending} onClick={() => invite.mutate(undefined)}>{t`Criar convite`}</button></div>
}
