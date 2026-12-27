import '@fontsource-variable/hanken-grotesk'
import { QueryClient, QueryClientProvider, useMutation, useQueryClient } from '@tanstack/react-query'
import { StrictMode, useEffect } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Link, Navigate, NavLink, Outlet, Route, Routes, useLocation, useNavigationType } from 'react-router'
import { api, ApiError, type Me } from './api'
import { AccountPage, TeamPage } from './pages/account'
import { StatementPage } from './pages/compliance'
import { ReportPage, SuppliersPage } from './pages/accounting'
import { AssemblyPage, MinutesPage, MyAssemblies, NoticePage } from './pages/assemblies'
import { BuildingPage, BuildingsPage } from './pages/buildings'
import { MyDocuments } from './pages/documents'
import { MyAccounts, ReceiptPage, UnitPage } from './pages/ledger'
import { MyIncidents } from './pages/upkeep'
import { PeoplePage } from './pages/people'
import { PrivacyPage } from './pages/privacy'
import { ForgotPage, InvitePage, NewPasswordPage, RegisterPage, SignInPage } from './pages/signin'
import './styles.css'
import { Brand, LanguageButton, Loaded, useMe } from './ui'
import { t } from './lang'

const client = new QueryClient({ defaultOptions: { queries: { staleTime: 10_000, retry: (count, error) => count < 2 && !(error instanceof ApiError && error.status >= 400 && error.status < 500) } } })

function DemoBar({ me }: { me: Me }) {
  // Not useSave: it would ask again for pages that the other account may not see.
  const swap = useMutation({ mutationFn: () => api('/demo/switch', {}), onSuccess: () => location.assign('/') })
  return <div className="demo noprint">
    <p>{t`Esta é uma demonstração, com dados inventados. A cópia é só sua e é apagada todas as noites. Não escreva dados reais.`}</p>
    <button onClick={() => swap.mutate()} disabled={swap.isPending}>{me.role === 'Owner' ? t`Ver como administração` : t`Ver como condómino`}</button>
    {swap.error && <p role="alert">{swap.error.message}</p>}
  </div>
}

function Shell({ me }: { me: Me }) {
  const queries = useQueryClient()
  const { pathname } = useLocation()
  const back = useNavigationType() === 'POP'
  // The tabs of a building are one page. Going to any other page starts at its top, and going back stays where it was.
  useEffect(() => { document.getElementById('content')?.focus({ preventScroll: true }); if (!back) scrollTo(0, 0) }, [pathname.replace(/^(\/condominios\/[^/]+)\/[^/]+$/, '$1')])
  return <>
    <a className="skip" href="#content">{t`Saltar para o conteúdo`}</a>
    {me.demo && <DemoBar me={me} />}
    <header className="top">
      <NavLink to="/" aria-label={t`Condomix, início`}><Brand /></NavLink>
      <nav aria-label={t`Principal`}>
        {me.role === 'Owner' ? <><NavLink to="/minha-conta">{t`As minhas frações`}</NavLink><NavLink to="/assembleias">{t`Assembleias`}</NavLink><NavLink to="/ocorrencias">{t`Ocorrências`}</NavLink><NavLink to="/documentos">{t`Documentos`}</NavLink></> : <><NavLink to="/condominios">{t`Condomínios`}</NavLink><NavLink to="/pessoas">{t`Pessoas`}</NavLink><NavLink to="/fornecedores">{t`Fornecedores`}</NavLink></>}
        {me.role === 'Admin' && <NavLink to="/equipa">{t`Equipa`}</NavLink>}
        <NavLink to="/conta">{t`Conta`}</NavLink>
      </nav>
      <LanguageButton />
      <button className="plain" onClick={async () => { await api('/account/logout', {}); queries.clear(); location.assign('/entrar') }}>{t`Sair`}</button>
    </header>
    <main id="content" tabIndex={-1}><Outlet /></main>
  </>
}

function Pages() {
  const me = useMe()
  if (me.data === null) return <Routes>
    <Route path="/registar" element={<RegisterPage />} />
    <Route path="/recuperar" element={<ForgotPage />} />
    <Route path="/nova-palavra-passe" element={<NewPasswordPage />} />
    <Route path="/convite" element={<InvitePage />} />
    <Route path="/privacidade" element={<main id="content"><Link to="/entrar"><Brand /></Link><PrivacyPage /></main>} />
    <Route path="*" element={<SignInPage />} />
  </Routes>
  return <Loaded query={me}>{me => me && <Routes><Route path="/nova-palavra-passe" element={<NewPasswordPage />} /><Route element={<Shell me={me} />}>
    {me.role === 'Owner' ? <><Route path="/minha-conta" element={<MyAccounts />} /><Route path="/recibo/:unitId/:paymentId" element={<ReceiptPage source="/my/accounts" />} />
      <Route path="/declaracao/:id" element={<StatementPage source="/my/statements" />} />
      <Route path="/ocorrencias" element={<MyIncidents />} />
      <Route path="/documentos" element={<MyDocuments />} />
      <Route path="/assembleias" element={<MyAssemblies />} /><Route path="/assembleias/:id/convocatoria" element={<NoticePage source="/my/assemblies" />} /><Route path="/assembleias/:id/ata" element={<MinutesPage source="/my/assemblies" />} /></> : <>
      <Route path="/condominios" element={<BuildingsPage />} />
      <Route path="/condominios/:id/:tab?" element={<BuildingPage />} />
      <Route path="/condominios/:id/relatorio/:year" element={<ReportPage />} />
      <Route path="/declaracao/:id" element={<StatementPage />} />
      <Route path="/assembleias/:id" element={<AssemblyPage />} />
      <Route path="/assembleias/:id/convocatoria" element={<NoticePage />} />
      <Route path="/assembleias/:id/ata" element={<MinutesPage />} />
      <Route path="/fornecedores" element={<SuppliersPage />} />
      <Route path="/fracoes/:id" element={<UnitPage />} />
      <Route path="/recibo/:unitId/:paymentId" element={<ReceiptPage />} />
      <Route path="/pessoas" element={<PeoplePage />} />
    </>}
    {me.role === 'Admin' && <Route path="/equipa" element={<TeamPage />} />}
    <Route path="/privacidade" element={<PrivacyPage />} />
    <Route path="/conta" element={<AccountPage me={me} />} />
    <Route path="*" element={<Navigate to={me.role === 'Owner' ? '/minha-conta' : '/condominios'} replace />} />
  </Route></Routes>}</Loaded>
}

createRoot(document.getElementById('root')!).render(<StrictMode><QueryClientProvider client={client}><BrowserRouter><Pages /></BrowserRouter></QueryClientProvider></StrictMode>)
