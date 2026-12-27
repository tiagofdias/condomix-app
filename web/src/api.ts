import { lang, locale, t } from './lang'

export type Role = 'Admin' | 'Staff' | 'Owner'
export type Me = { id: string; fullName: string; email: string; role: Role; companyName: string; emailEnabled: boolean; demo: boolean }
export type BuildingSummary = { id: string; name: string; address: string; city: string; units: number; permilage: number; archived: boolean; hasRecords: boolean }
export type Building = { id: string; name: string; address: string; postalCode: string; city: string; nif: string; iban: string; dueDay: number; archived: boolean }
export type UnitType = keyof typeof unitTypes
export type Unit = { id: string; label: string; type: UnitType; permilage: number; paymentReference: string; owner: { id: string; name: string; from: string } | null }
export type Person = { id: string; name: string; nif: string | null; email: string | null; phone: string | null; units: string[]; hasAccount: boolean }
export type Budget = { id: string; year: number; fromMonth: number; annualAmount: number; reservePercent: number }
export type MapRow = { unitId: string; unitLabel: string; ownerName: string | null; months: { month: number; amount: number; paid: number; status: 'none' | 'open' | 'paid' | 'partial' | 'late' }[] }
export type Debt = { unitId: string; unitLabel: string; personId: string; personName: string; total: number; oldestDueDate: string; daysLate: number; legalDeadline: string; daysToLegalDeadline: number; legalMinimum: number; interest: number; hasCase: boolean }
export type YearAccounts = Record<'budgetedQuotas' | 'budgetedReserve' | 'chargedQuotas' | 'chargedReserve' | 'chargedExtra' | 'chargedLate' | 'received' | 'expenses' | 'expensesFromReserve' | 'reserveBalance', number>
export type Supplier = { id: string; name: string; nif: string | null; iban: string | null; email: string | null; phone: string | null; owed: number }
export type Expense = { id: string; date: string; dueDate: string; invoiceNumber: string | null; supplier: string; account: string; description: string; amount: number; paid: number; paidFromReserve: boolean; isReversal: boolean; cancelled: boolean }
export type AccountInfo = { code: string; name: string; manualEntry: boolean }
export type Balance = { code: string; name: string; opening: number; debit: number; credit: number; balance: number }
export type Entry = { number: number; date: string; kind: string; sourceId: string; description: string; canReverse: boolean; lines: { account: string; debit: number; credit: number; party: string | null }[] }
export type NamedAmount = { name: string; amount: number }
export type AnnualReport = {
  year: number; closed: boolean; money: { name: string; opening: number; in: number; out: number; closing: number }[]; income: NamedAmount[]; costs: NamedAmount[]; result: number
  owedByOwners: NamedAmount[]; owedToSuppliers: NamedAmount[]; ownersCredit: number; reserveFund: number; reserveBank: number; reserveUnpaid: number; budgeted: number; earlierResults: number
}
export type BankLine = { id: string; date: string; description: string; amount: number; suggestedUnitId: string | null; reason: 'reference' | 'amount' | null }
export type Payment = { id: string; receiptNumber: number; date: string; amount: number; method: keyof typeof methods; note: string | null; cancelled: boolean; isReversal: boolean }
export type Charge = { id: string; kind: 'Quota' | 'Reserve' | 'Extra' | 'Interest' | 'Penalty'; description: string; dueDate: string; amount: number; paid: number; outstanding: number }
export type Account = {
  unitId: string; unitLabel: string; buildingId: string; buildingName: string; buildingNif: string; iban: string; paymentReference: string
  personId: string; personName: string; currentOwner: boolean; dueNow: number; credit: number; charges: Charge[]; payments: Payment[]
}

export const unitTypes = { Apartment: t`Habitação`, Shop: t`Loja`, Garage: t`Garagem`, Storage: t`Arrecadação`, Office: t`Escritório`, Other: t`Outra` }
export const methods = { Transfer: t`Transferência`, Cash: t`Numerário`, Cheque: t`Cheque`, DirectDebit: t`Débito direto` }
export type StatementRow = { id: string; unitId: string; unit: string; person: string; requestedOn: string; issuedOn: string | null; deadline: string }
export type StatementLine = { description: string; amount: number; createdOn: string; dueDate: string; debtor: string }
export type Statement = { id: string; requestedOn: string; issuedOn: string; content: {
  building: string; address: string; buildingNif: string; iban: string; paymentReference: string; unit: string; permilage: number; owner: string; ownerNif: string | null; company: string
  monthlyQuota: number; monthlyReserve: number; dueDay: number; upcoming: StatementLine[]; debts: StatementLine[] } }
export type Coverage = 'WholeBuilding' | 'CommonParts' | 'Unit'
export type Insurance = { policies: { id: string; coverage: Coverage; unit: string | null; insurer: string; number: string; insuredAmount: number; until: string; daysLeft: number }[]; commonPartsCovered: boolean; uncoveredUnits: string[] }
export const documentCategories = { Building: t`Documentos do prédio`, Regulation: t`Regulamento`, Contract: t`Contrato`, Notification: t`Notificação ou processo`, Quote: t`Orçamento`, Invoice: t`Fatura`, Other: t`Outro` }
export type Doc = { id: string; building: string; title: string; category: keyof typeof documentCategories; date: string; sharedWithOwners: boolean; fileName: string; size: number }
export type WorkKind = 'Ordinary' | 'Extraordinary' | 'Innovation'
export type Quote = { id: string; supplier: string; date: string; amount: number; note: string | null; documentId: string | null; chosen: boolean }
export type Work = { id: string; title: string; kind: WorkKind; fewerQuotesAllowed: boolean; quotes: Quote[]; missingQuotes: number }
export const caseKinds = { Court: t`Ação em tribunal`, Injunction: t`Injunção`, Arbitration: t`Arbitragem`, Offence: t`Contraordenação`, Administrative: t`Procedimento administrativo` }
export type LegalCase = { id: string; building: string; kind: keyof typeof caseKinds; title: string; number: string | null; court: string | null; startedOn: string; closedOn: string | null; confidential: boolean; informedOn: string | null
  nextNotice: string | null; unitId: string | null; personId: string | null; events: { id: string; date: string; text: string }[] }
export const incidentStates = { New: t`Por responder`, InProgress: t`Em curso`, Solved: t`Resolvida` }
export type Incident = { id: string; building: string; person: string | null; title: string; description: string; status: keyof typeof incidentStates; reportedOn: string; solvedOn: string | null; documentId: string | null
  notes: { id: string; date: string; text: string; fromStaff: boolean }[] }
export type Maintenance = { id: string; title: string; supplierId: string | null; supplier: string | null; everyMonths: number; nextOn: string; stopped: boolean; daysLeft: number; records: { id: string; doneOn: string; note: string | null; documentId: string | null }[] }
export type Announcement = { id: string; building: string; title: string; text: string; publishedOn: string; until: string | null }
export type Majority = 'None' | 'Simple' | 'TwoThirds' | 'Innovation' | 'NoOpposition' | 'Unanimous'
export type Choice = 'For' | 'Against' | 'Abstain'
export type Presence = 'Absent' | 'Present' | 'Represented'
export type Outcome = 'Information' | 'Approved' | 'Rejected' | 'NoQuorum' | 'WaitingForAbsent'
export type AssemblySummary = { id: string; date: string; time: string; place: string; noticeSentOn: string | null; closedOn: string | null; building?: string }
export type AttendanceRow = { unitId: string; unit: string; personId: string; person: string; permilage: number; votes: number; presence: Presence; representative: string | null; informedOn: string | null; answerUntil: string | null }
export type AgendaItem = { id: string; position: number; title: string; majority: Majority; notes: string; outcome: Outcome | null; inFavour: number; against: number; abstained: number; votes: { unitId: string; choice: Choice }[] }
export type NoticeEmail = { id: string; name: string; email: string | null; before: boolean; delivery: { sentOn: string; confirmedOn: string | null } | null }
export type Link = { path: string; emailed?: boolean }
export type Assembly = {
  id: string; buildingId: string; date: string; time: string; place: string; onlineLink: string | null; secondCall: 'WeekLater' | 'HalfHourLater'; noticeSentOn: string | null; heldOnSecondCall: boolean; heldOn: string
  chair: string | null; closedOn: string | null; building: { name: string; address: string; postalCode: string; city: string; nif: string }; company: string; lastDayToSend: string; lateNotice: boolean; lastDayToInform: string
  attendance: AttendanceRow[]; items: AgendaItem[]
}
export const majorities: Record<Majority, string> = {
  Simple: t`Maioria simples`, TwoThirds: t`Dois terços do valor do prédio`, Innovation: t`Dois terços do valor e maioria dos condóminos`, NoOpposition: t`Maioria, sem votos contra`, Unanimous: t`Unanimidade`, None: t`Sem votação`,
}
export const outcomes: Record<Outcome, string> = { Information: t`Sem votação`, Approved: t`Aprovado`, Rejected: t`Não aprovado`, NoQuorum: t`Sem presenças suficientes para decidir`, WaitingForAbsent: t`À espera da resposta dos ausentes` }
export const choices: Record<Choice, string> = { For: t`A favor`, Against: t`Contra`, Abstain: t`Abstenção` }
export const moneyAccounts = { Bank: t`Conta à ordem`, Reserve: t`Conta do fundo de reserva`, Cash: t`Caixa` }
export const months = [t`janeiro`, t`fevereiro`, t`março`, t`abril`, t`maio`, t`junho`, t`julho`, t`agosto`, t`setembro`, t`outubro`, t`novembro`, t`dezembro`]

export class ApiError extends Error {
  constructor(readonly status: number, message: string) { super(message) }
}

export async function api<T>(path: string, body?: unknown, method = body === undefined ? 'GET' : 'POST'): Promise<T> {
  let response: Response
  // The browser itself describes a form that carries a file.
  const plain = body === undefined || body instanceof FormData
  try {
    response = await fetch(`/api${path}`, { method, headers: { 'Accept-Language': lang, ...(plain ? {} : { 'Content-Type': 'application/json' }) }, body: plain ? body as FormData | undefined : JSON.stringify(body) })
  } catch {
    throw new ApiError(0, t`Sem ligação ao servidor. Verifique a internet e tente novamente.`)
  }
  const text = await response.text()
  if (response.ok) return (text ? JSON.parse(text) : undefined) as T
  let detail: string | undefined
  try { detail = JSON.parse(text).detail } catch { /* The answer had no explanation. */ }
  throw new ApiError(response.status, detail
    || (response.status === 429 ? t`Demasiadas tentativas. Espere um minuto e tente novamente.`
      : response.status === 400 ? t`Verifique os dados do formulário.` : t`Não foi possível concluir (erro ${response.status}). Tente novamente.`))
}

const euros = new Intl.NumberFormat(locale, { style: 'currency', currency: 'EUR', useGrouping: 'always' })
export const money = (value: number) => euros.format(value)
export const day = (date: string) => date.slice(0, 10).split('-').reverse().join('/')
export const today = () => new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Lisbon' }).format(new Date())
export const thisYear = () => Number(today().slice(0, 4))

const [decimal, thousands] = lang === 'en' ? ['.', ','] : [',', '.']
/** A number as people type it in their language, to start a field with. */
export const typed = (plain: string) => plain.replace('.', decimal)

/** Reads what people type: "1.234,56", "1,234.56", "1234,56" and "1234.56" are the same amount. "1.234" is a thousand in Portuguese, and "1,234" in English. */
export function parseNumber(text: string): number {
  const clean = text.replace(/[\s€]/g, '')
  const [comma, dot] = [clean.lastIndexOf(','), clean.lastIndexOf('.')]
  const grouped = new RegExp(`^-?\\d{1,3}(\\${thousands}\\d{3})+$`).test(clean)
  const plain = grouped ? clean.replaceAll(thousands, '') : comma > dot ? clean.replaceAll('.', '').replace(',', '.') : clean.replaceAll(',', '')
  if (!/^-?\d+(\.\d+)?$/.test(plain)) throw new ApiError(400, t`"${text}" não é um número válido.`)
  return Number(plain)
}

/** Saves a table that Excel opens directly in Portuguese: semicolons and decimal commas. */
export function download(name: string, rows: (string | number)[][]) {
  const cell = (value: string | number) => typeof value === 'number' ? String(value).replace('.', ',')
    // A leading = + - @ would make Excel run the text as a formula.
    : `"${(/^[=+\-@\t\r]/.test(value) ? `'${value}` : value).replaceAll('"', '""')}"`
  const url = URL.createObjectURL(new Blob(['\uFEFF' + rows.map(r => r.map(cell).join(';')).join('\r\n')], { type: 'text/csv' }))
  Object.assign(document.createElement('a'), { href: url, download: name }).click()
  URL.revokeObjectURL(url)
}
