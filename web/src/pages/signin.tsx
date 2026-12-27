import type { ReactNode } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { api } from '../api'
import { canUsePasskeys, signInWithPasskey } from '../passkeys'
import { Brand, Field, Form, Motif, useSave } from '../ui'

function Welcome({ title, children }: { title: string; children: ReactNode }) {
  return <div className="welcome">
    <svg className="wall" aria-hidden="true">
      <defs><pattern id="wall" width="80" height="80" patternUnits="userSpaceOnUse">
        <g transform="scale(2)"><g fill="var(--tile)"><Motif /></g><circle cx="20" cy="20" r="3" fill="var(--ochre)" />
          <g fill="none" stroke="var(--tile)" strokeWidth="1.4"><circle r="8" /><circle cx="40" r="8" /><circle cy="40" r="8" /><circle cx="40" cy="40" r="8" /></g>
          <path d="M0 0H40V40" fill="none" stroke="#16297033" strokeWidth=".6" /></g>
      </pattern></defs><rect width="100%" height="100%" fill="url(#wall)" />
    </svg>
    <main><Brand /><h1>{title}</h1>{children}<p className="quiet"><Link to="/privacidade">Privacidade</Link></p></main>
  </div>
}

export function SignInPage() {
  const passkey = useSave(signInWithPasskey)
  return <Welcome title="Entrar">
    <Form submit="Entrar" save={v => api('/auth/login', { email: v.text('email'), password: v.text('password') })}>
      <Field label="E-mail" name="email" type="email" autoComplete="username" required />
      <Field label="Palavra-passe" name="password" type="password" autoComplete="current-password" required />
    </Form>
    {canUsePasskeys && <button onClick={() => passkey.mutate(undefined)} disabled={passkey.isPending}>Entrar com chave de acesso</button>}
    {passkey.error && <p className="notice bad" role="alert">{passkey.error.message}</p>}
    <p>Administra condomínios e ainda não tem conta? <Link to="/registar">Registe a sua empresa</Link>, é grátis.</p>
    <p className="quiet">É condómino? Peça um convite à sua administração.</p>
  </Welcome>
}

export function RegisterPage() {
  const go = useNavigate()
  return <Welcome title="Registar a empresa">
    <Form submit="Criar conta" done={() => go('/')} save={v => api('/auth/register', { companyName: v.text('company'), nif: v.text('nif'), fullName: v.text('name'), email: v.text('email'), password: v.text('password') })}>
      <Field label="Nome da empresa" name="company" autoComplete="organization" required />
      <Field label="NIF da empresa" name="nif" inputMode="numeric" maxLength={9} required />
      <Field label="O seu nome" name="name" autoComplete="name" required />
      <Field label="E-mail" name="email" type="email" autoComplete="username" required />
      <Field label="Palavra-passe" name="password" type="password" autoComplete="new-password" minLength={12} hint="Pelo menos 12 caracteres. Uma frase curta é fácil de lembrar." required />
    </Form>
    <p><Link to="/entrar">Já tenho conta</Link></p>
  </Welcome>
}

export function InvitePage() {
  const [query] = useSearchParams()
  const go = useNavigate()
  return <Welcome title="Bem-vindo ao Condomix">
    <p>Escolha uma palavra-passe para entrar na sua conta.</p>
    <Form submit="Entrar" done={() => go('/')} save={v => api('/auth/accept-invite', { userId: query.get('id'), token: query.get('codigo'), password: v.text('password') })}>
      <Field label="Palavra-passe" name="password" type="password" autoComplete="new-password" minLength={12} hint="Pelo menos 12 caracteres. Uma frase curta é fácil de lembrar." required />
    </Form>
  </Welcome>
}
