import '@fontsource-variable/hanken-grotesk'
import { QueryClient, QueryClientProvider, useQueryClient } from '@tanstack/react-query'
import { StrictMode, useEffect } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Link, Navigate, NavLink, Outlet, Route, Routes, useLocation } from 'react-router'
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
import { Brand, Loaded, useMe } from './ui'

const client = new QueryClient({ defaultOptions: { queries: { staleTime: 10_000, retry: (count, error) => count < 2 && !(error instanceof ApiError && error.status >= 400 && error.status < 500) } } })

function Shell({ me }: { me: Me }) {
  const queries = useQueryClient()
  const { pathname } = useLocation()
  useEffect(() => { document.getElementById('content')?.focus() }, [pathname.split('/').slice(0, 3).join('/')])
  return <>
    <a className="skip" href="#content">Saltar para o conteúdo</a>
    <header className="top">
      <NavLink to="/" aria-label="Condomix, início"><Brand /></NavLink>
      <nav aria-label="Principal">
        {me.role === 'Owner' ? <><NavLink to="/minha-conta">As minhas frações</NavLink><NavLink to="/assembleias">Assembleias</NavLink><NavLink to="/ocorrencias">Ocorrências</NavLink><NavLink to="/documentos">Documentos</NavLink></> : <><NavLink to="/condominios">Condomínios</NavLink><NavLink to="/pessoas">Pessoas</NavLink><NavLink to="/fornecedores">Fornecedores</NavLink></>}
        {me.role === 'Admin' && <NavLink to="/equipa">Equipa</NavLink>}
        <NavLink to="/conta">Conta</NavLink>
      </nav>
      <button className="plain" onClick={async () => { await api('/account/logout', {}); queries.clear(); location.assign('/entrar') }}>Sair</button>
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
