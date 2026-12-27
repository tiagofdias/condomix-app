import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { api, ApiError } from '../api'
import { canUsePasskeys, signInWithPasskey } from '../passkeys'
import { Brand, Field, Form, LanguageButton, Loaded, Motif, useApi, useSave } from '../ui'
import { lang, t } from '../lang'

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

/** Without the demo, this only shows the form. */
export function SignInPage() {
  const demo = useApi<boolean>('/demo')
  const [form, setForm] = useState(false)
  // A failed check still leaves the usual way in.
  if (form || demo.data === false || demo.error) return <SignInForm demo={demo.data === true} />
  return <Loaded query={demo}>{() => <DemoStart signIn={() => setForm(true)} />}</Loaded>
}

/** Making the copy takes seconds. Refreshing the page keeps the one it already has. */
async function prepareDemo() {
  const name = `demo-${lang}`
  const saved = sessionStorage.getItem(name)
  if (saved) return saved
  const { key } = await api<{ key: string }>('/demo/prepare', {})
  sessionStorage.setItem(name, key)
  return key
}

function DemoStart({ signIn }: { signIn: () => void }) {
  // It starts while the visitor is still reading.
  const copy = useRef<Promise<string>>(null)
  useEffect(() => { copy.current ??= prepareDemo(); copy.current.catch(() => { copy.current = null }) }, [])
  const start = useSave(async (asOwner: boolean) => {
    const enter = async () => api('/demo', { key: await (copy.current ?? prepareDemo()), asOwner })
    try { await enter() } catch (error) {
      if (!(error instanceof ApiError && error.status === 404)) throw error
      // Erased since then.
      sessionStorage.removeItem(`demo-${lang}`)
      copy.current = null
      await enter()
    }
  })
  return <Welcome title={t`Experimente o Condomix`}>
    <p>{t`Recebe um exemplo só seu, com dois prédios e dados inventados. Pode mudar tudo: é apagado todas as noites.`}</p>
    <p>{t`Não precisa de conta. Não escreva dados reais.`}</p>
    <button className="primary" onClick={() => start.mutate(false)} disabled={start.isPending}>{t`Entrar como administração`}</button>
    <button onClick={() => start.mutate(true)} disabled={start.isPending}>{t`Entrar como condómino`}</button>
    {start.isPending && <p className="quiet" role="status">{t`A preparar o seu exemplo. Demora alguns segundos.`}</p>}
    {start.error && <p className="notice bad" role="alert">{start.error.message}</p>}
    <p className="quiet">{t`Lá dentro pode trocar entre os dois lados.`}</p>
    <p><button className="linklike" onClick={signIn}>{t`Entrar com e-mail e palavra-passe`}</button></p>
  </Welcome>
}

function SignInForm({ demo }: { demo: boolean }) {
  const passkey = useSave(signInWithPasskey)
  return <Welcome title={t`Entrar`}>
    <Form submit={t`Entrar`} save={v => api('/auth/login', { email: v.text('email'), password: v.text('password') })}>
      <Field label={t`E-mail`} name="email" type="email" autoComplete="username" required />
      <Field label={t`Palavra-passe`} name="password" type="password" autoComplete="current-password" required />
    </Form>
    <p><Link to="/recuperar">{t`Esqueci-me da palavra-passe`}</Link></p>
    {canUsePasskeys && <button onClick={() => passkey.mutate(undefined)} disabled={passkey.isPending}>{t`Entrar com chave de acesso`}</button>}
    {passkey.error && <p className="notice bad" role="alert">{passkey.error.message}</p>}
    {!demo && <p>{t`Administra condomínios e ainda não tem conta? `}<Link to="/registar">{t`Registe a sua empresa`}</Link>{t`, é grátis.`}</p>}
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
