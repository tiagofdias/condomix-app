import { useState, type ReactNode } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { api } from '../api'
import { canUsePasskeys, signInWithPasskey } from '../passkeys'
import { Brand, Field, Form, LanguageButton, Motif, useSave } from '../ui'
import { t } from '../lang'

function Welcome({ title, children }: { title: string; children: ReactNode }) {
  return <div className="welcome">
    <svg className="wall" aria-hidden="true">
      <defs><pattern id="wall" width="80" height="80" patternUnits="userSpaceOnUse">
        <g transform="scale(2)"><g fill="var(--tile)"><Motif /></g><circle cx="20" cy="20" r="3" fill="var(--ochre)" />
          <g fill="none" stroke="var(--tile)" strokeWidth="1.4"><circle r="8" /><circle cx="40" r="8" /><circle cy="40" r="8" /><circle cx="40" cy="40" r="8" /></g>
          <path d="M0 0H40V40" fill="none" stroke="#16297033" strokeWidth=".6" /></g>
      </pattern></defs><rect width="100%" height="100%" fill="url(#wall)" />
    </svg>
    <main><div className="brandline"><Brand /><LanguageButton /></div><h1>{title}</h1>{children}<p className="quiet"><Link to="/privacidade">{t`Privacidade`}</Link></p></main>
  </div>
}

export function SignInPage() {
  const passkey = useSave(signInWithPasskey)
  return <Welcome title={t`Entrar`}>
    <Form submit={t`Entrar`} save={v => api('/auth/login', { email: v.text('email'), password: v.text('password') })}>
      <Field label={t`E-mail`} name="email" type="email" autoComplete="username" required />
      <Field label={t`Palavra-passe`} name="password" type="password" autoComplete="current-password" required />
    </Form>
    <p><Link to="/recuperar">{t`Esqueci-me da palavra-passe`}</Link></p>
    {canUsePasskeys && <button onClick={() => passkey.mutate(undefined)} disabled={passkey.isPending}>{t`Entrar com chave de acesso`}</button>}
    {passkey.error && <p className="notice bad" role="alert">{passkey.error.message}</p>}
    <p>{t`Administra condomínios e ainda não tem conta? `}<Link to="/registar">{t`Registe a sua empresa`}</Link>{t`, é grátis.`}</p>
    <p className="quiet">{t`É condómino? Peça um convite à sua administração.`}</p>
  </Welcome>
}

export function RegisterPage() {
  const go = useNavigate()
  return <Welcome title={t`Registar a empresa`}>
    <Form submit={t`Criar conta`} done={() => go('/')} save={v => api('/auth/register', { companyName: v.text('company'), nif: v.text('nif'), fullName: v.text('name'), email: v.text('email'), password: v.text('password') })}>
      <Field label={t`Nome da empresa`} name="company" autoComplete="organization" required />
      <Field label={t`NIF da empresa`} name="nif" inputMode="numeric" maxLength={9} required />
      <Field label={t`O seu nome`} name="name" autoComplete="name" required />
      <Field label={t`E-mail`} name="email" type="email" autoComplete="username" required />
      <Field label={t`Palavra-passe`} name="password" type="password" autoComplete="new-password" minLength={12} hint={t`Pelo menos 12 caracteres. Uma frase curta é fácil de lembrar.`} required />
    </Form>
    <p><Link to="/entrar">{t`Já tenho conta`}</Link></p>
  </Welcome>
}

export function ForgotPage() {
  const [sent, setSent] = useState(false)
  return <Welcome title={t`Recuperar a palavra-passe`}>
    {sent ? <p className="notice" role="status">{t`Se este e-mail tiver uma conta, vai receber um link dentro de alguns minutos. Veja também no lixo eletrónico.`}</p>
      : <><p>{t`Enviamos-lhe um link para escolher uma palavra-passe nova.`}</p>
        <Form submit={t`Enviar link`} done={() => setSent(true)} save={v => api('/auth/forgot', { email: v.text('email') })}>
          <Field label={t`E-mail`} name="email" type="email" autoComplete="username" required />
        </Form></>}
    <p><Link to="/entrar">{t`Voltar a entrar`}</Link></p>
  </Welcome>
}

export function NewPasswordPage() {
  const [query] = useSearchParams()
  const go = useNavigate()
  return <Welcome title={t`Escolher uma palavra-passe nova`}>
    <Form submit={t`Guardar e entrar`} done={() => go('/')} save={v => api('/auth/new-password', { userId: query.get('id'), token: query.get('codigo'), password: v.text('password') })}>
      <Field label={t`Palavra-passe nova`} name="password" type="password" autoComplete="new-password" minLength={12} hint={t`Pelo menos 12 caracteres. Uma frase curta é fácil de lembrar.`} required />
    </Form>
    <p><Link to="/recuperar">{t`Pedir outro link`}</Link></p>
  </Welcome>
}

export function InvitePage() {
  const [query] = useSearchParams()
  const go = useNavigate()
  return <Welcome title={t`Bem-vindo ao Condomix`}>
    <p>{t`Escolha uma palavra-passe para entrar na sua conta.`}</p>
    <Form submit={t`Entrar`} done={() => go('/')} save={v => api('/auth/accept-invite', { userId: query.get('id'), token: query.get('codigo'), password: v.text('password') })}>
      <Field label={t`Palavra-passe`} name="password" type="password" autoComplete="new-password" minLength={12} hint={t`Pelo menos 12 caracteres. Uma frase curta é fácil de lembrar.`} required />
    </Form>
  </Welcome>
}
