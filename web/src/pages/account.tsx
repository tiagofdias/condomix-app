import { useState } from 'react'
import { Link } from 'react-router'
import { api, day, type Link as InviteResult, type Me } from '../api'
import { addPasskey, canUsePasskeys } from '../passkeys'
import { Dialog, Field, Form, InviteLink, Loaded, PasswordLink, Select, Table, useApi, useSave } from '../ui'
import { lang, t } from '../lang'

export function AccountPage({ me }: { me: Me }) {
  const passkeys = useApi<{ id: string; name: string; createdAt: string }[]>('/account/passkeys')
  const remove = useSave((id: string) => api('/account/passkeys/remove', { credential: id }))
  return <>
    <h1>{me.fullName}</h1>
    <p>{me.email}, {me.companyName}</p>
    <section><header><h2>{t`Chaves de acesso`}</h2>
      {canUsePasskeys && <Dialog button={t`Adicionar chave de acesso`} title={t`Adicionar chave de acesso`}>{close =>
        <Form submit={t`Continuar`} done={close} save={v => addPasskey(v.text('name'))}>
          <Field label={t`Nome`} name="name" placeholder={t`O meu telemóvel`} hint={t`Ajuda a saber que dispositivo é.`} />
        </Form>}</Dialog>}</header>
      <p>{t`Entre com a impressão digital, o rosto ou o PIN do dispositivo, sem escrever a palavra-passe.`}</p>
      {remove.error && <p className="notice bad" role="alert">{remove.error.message}</p>}
      <Loaded query={passkeys}>{list => <Table head={[t`Nome`, t`Adicionada`, '']} empty={t`Ainda não tem chaves de acesso.`}>
        {list.map(p => <tr key={p.id}><td>{p.name}</td><td>{day(p.createdAt)}</td><td className="end"><button onClick={() => confirm(t`Remover "${p.name}"?`) && remove.mutate(p.id)}>{t`Remover`}</button></td></tr>)}
      </Table>}</Loaded>
    </section>
    <section><h2>{t`Privacidade`}</h2>
      {me.role === 'Owner' && <p>{t`Pode `}<a href={`/api/my/data?lang=${lang}`} download>{t`descarregar os seus dados`}</a>{t`. Se algum estiver errado, peça à administração para o corrigir.`}</p>}
      <p><Link to="/privacidade">{t`Como tratamos os dados pessoais`}</Link></p></section>
  </>
}

export function TeamPage() {
  const team = useApi<{ id: string; fullName: string; email: string; role: string; active: boolean }[]>('/team')
  return <>
    <header className="title"><h1>{t`Equipa`}</h1>
      <Dialog button={t`Convidar pessoa`} title={t`Convidar para a equipa`} className="primary">{() => <Invite />}</Dialog></header>
    <Loaded query={team}>{list => <Table head={[t`Nome`, t`E-mail`, t`Função`, t`Estado`, '']} empty="">
      {list.map(u => <tr key={u.id}><td>{u.fullName}</td><td>{u.email}</td><td>{u.role === 'Admin' ? t`Administrador` : t`Colaborador`}</td><td>{u.active ? t`Ativo` : t`Convite por aceitar`}</td>
        <td className="end">{u.active && <Dialog button={t`Nova palavra-passe`} title={t`Nova palavra-passe para ${u.fullName}`}>{() => <PasswordLink path={`/team/${u.id}/password-link`} name={u.fullName} />}</Dialog>}</td></tr>)}
    </Table>}</Loaded>
  </>
}

function Invite() {
  const [link, setLink] = useState<InviteResult>()
  if (link) return <InviteLink {...link} />
  return <Form submit={t`Criar convite`} save={v => api<InviteResult>('/team', { fullName: v.text('name'), email: v.text('email'), role: v.text('role') })} done={r => setLink(r)}>
    <Field label={t`Nome`} name="name" required />
    <Field label={t`E-mail`} name="email" type="email" required />
    <Select label={t`Função`} name="role" options={[['Staff', t`Colaborador`], ['Admin', t`Administrador (também gere a equipa)`]]} />
  </Form>
}
