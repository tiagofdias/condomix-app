import { useState } from 'react'
import { Link } from 'react-router'
import { api, day, type Link as InviteResult, type Me } from '../api'
import { addPasskey, canUsePasskeys } from '../passkeys'
import { Dialog, Field, Form, InviteLink, Loaded, PasswordLink, Select, Table, useApi, useSave } from '../ui'

export function AccountPage({ me }: { me: Me }) {
  const passkeys = useApi<{ id: string; name: string; createdAt: string }[]>('/account/passkeys')
  const remove = useSave((id: string) => api('/account/passkeys/remove', { credential: id }))
  return <>
    <h1>{me.fullName}</h1>
    <p>{me.email}, {me.companyName}</p>
    <section><header><h2>Chaves de acesso</h2>
      {canUsePasskeys && <Dialog button="Adicionar chave de acesso" title="Adicionar chave de acesso">{close =>
        <Form submit="Continuar" done={close} save={v => addPasskey(v.text('name'))}>
          <Field label="Nome" name="name" placeholder="O meu telemóvel" hint="Ajuda a saber que dispositivo é." />
        </Form>}</Dialog>}</header>
      <p>Entre com a impressão digital, o rosto ou o PIN do dispositivo, sem escrever a palavra-passe.</p>
      {remove.error && <p className="notice bad" role="alert">{remove.error.message}</p>}
      <Loaded query={passkeys}>{list => <Table head={['Nome', 'Adicionada', '']} empty="Ainda não tem chaves de acesso.">
        {list.map(p => <tr key={p.id}><td>{p.name}</td><td>{day(p.createdAt)}</td><td className="end"><button onClick={() => confirm(`Remover "${p.name}"?`) && remove.mutate(p.id)}>Remover</button></td></tr>)}
      </Table>}</Loaded>
    </section>
    <section><h2>Privacidade</h2>
      {me.role === 'Owner' && <p>Pode <a href="/api/my/data" download>descarregar os seus dados</a>. Se algum estiver errado, peça à administração para o corrigir.</p>}
      <p><Link to="/privacidade">Como tratamos os dados pessoais</Link></p></section>
  </>
}

export function TeamPage() {
  const team = useApi<{ id: string; fullName: string; email: string; role: string; active: boolean }[]>('/team')
  return <>
    <header className="title"><h1>Equipa</h1>
      <Dialog button="Convidar pessoa" title="Convidar para a equipa" className="primary">{() => <Invite />}</Dialog></header>
    <Loaded query={team}>{list => <Table head={['Nome', 'E-mail', 'Função', 'Estado', '']} empty="">
      {list.map(u => <tr key={u.id}><td>{u.fullName}</td><td>{u.email}</td><td>{u.role === 'Admin' ? 'Administrador' : 'Colaborador'}</td><td>{u.active ? 'Ativo' : 'Convite por aceitar'}</td>
        <td className="end">{u.active && <Dialog button="Nova palavra-passe" title={`Nova palavra-passe para ${u.fullName}`}>{() => <PasswordLink path={`/team/${u.id}/password-link`} name={u.fullName} />}</Dialog>}</td></tr>)}
    </Table>}</Loaded>
  </>
}

function Invite() {
  const [link, setLink] = useState<InviteResult>()
  if (link) return <InviteLink {...link} />
  return <Form submit="Criar convite" save={v => api<InviteResult>('/team', { fullName: v.text('name'), email: v.text('email'), role: v.text('role') })} done={r => setLink(r)}>
    <Field label="Nome" name="name" required />
    <Field label="E-mail" name="email" type="email" required />
    <Select label="Função" name="role" options={[['Staff', 'Colaborador'], ['Admin', 'Administrador (também gere a equipa)']]} />
  </Form>
}
