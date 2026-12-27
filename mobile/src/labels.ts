import type { AssemblySummary, Choice, Doc, Incident, Majority, Maintenance, Outcome, Payment } from '../../web/src/api'
import { day, today } from './api'
import { t } from './lang'

/* The same words as the web app. Functions, because the language can change. */

export const monthNames = () => [t`janeiro`, t`fevereiro`, t`março`, t`abril`, t`maio`, t`junho`, t`julho`, t`agosto`, t`setembro`, t`outubro`, t`novembro`, t`dezembro`]
export const methods = (m: Payment['method']) => ({ Transfer: t`Transferência`, Cash: t`Numerário`, Cheque: t`Cheque`, DirectDebit: t`Débito direto` })[m]
export const documentCategory = (c: Doc['category']) => ({ Building: t`Documentos do prédio`, Regulation: t`Regulamento`, Contract: t`Contrato`, Notification: t`Notificação ou processo`, Quote: t`Orçamento`, Invoice: t`Fatura`, Other: t`Outro` })[c]
export const incidentStates = (): Record<Incident['status'], string> => ({ New: t`Por responder`, InProgress: t`Em curso`, Solved: t`Resolvida` })
export const incidentState = (i: Incident) => i.status === 'Solved' ? t`Resolvida em ${day(i.solvedOn!)}` : incidentStates()[i.status]
export const majority = (m: Majority) => ({ Simple: t`Maioria simples`, TwoThirds: t`Dois terços do valor do prédio`, Innovation: t`Dois terços do valor e maioria dos condóminos`, NoOpposition: t`Maioria, sem votos contra`, Unanimous: t`Unanimidade`, None: t`Sem votação` })[m]
export const outcome = (o: Outcome) => ({ Information: t`Sem votação`, Approved: t`Aprovado`, Rejected: t`Não aprovado`, NoQuorum: t`Sem presenças suficientes para decidir`, WaitingForAbsent: t`À espera da resposta dos ausentes` })[o]
export const choice = (c: Choice) => ({ For: t`A favor`, Against: t`Contra`, Abstain: t`Abstenção` })[c]
export const assemblyState = (a: AssemblySummary) => a.closedOn ? t`Ata fechada` : a.date >= today() ? t`Convocada` : t`Ata por fechar`
export const every = (m: Maintenance['everyMonths']) => m === 1 ? t`Todos os meses` : m % 12 === 0 ? m === 12 ? t`Todos os anos` : t`De ${m / 12} em ${m / 12} anos` : t`De ${m} em ${m} meses`
