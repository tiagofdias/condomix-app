export type Role = 'Admin' | 'Staff' | 'Owner'
export type Me = { id: string; fullName: string; email: string; role: Role; companyName: string }
export type BuildingSummary = { id: string; name: string; address: string; city: string; units: number; permilage: number; archived: boolean; hasRecords: boolean }
export type Building = { id: string; name: string; address: string; postalCode: string; city: string; nif: string; iban: string; dueDay: number; archived: boolean }
export type UnitType = keyof typeof unitTypes
export type Unit = { id: string; label: string; type: UnitType; permilage: number; paymentReference: string; owner: { id: string; name: string; from: string } | null }
export type Person = { id: string; name: string; nif: string | null; email: string | null; phone: string | null; units: string[]; hasAccount: boolean }
export type Budget = { id: string; year: number; fromMonth: number; annualAmount: number; reservePercent: number }
export type MapRow = { unitId: string; unitLabel: string; ownerName: string | null; months: { month: number; amount: number; paid: number; status: 'none' | 'open' | 'paid' | 'partial' | 'late' }[] }
export type Debt = { unitId: string; unitLabel: string; personId: string; personName: string; total: number; oldestDueDate: string; daysLate: number; legalDeadline: string; daysToLegalDeadline: number; legalMinimum: number }
export type YearAccounts = Record<'budgetedQuotas' | 'budgetedReserve' | 'chargedQuotas' | 'chargedReserve' | 'chargedExtra' | 'received' | 'expenses' | 'expensesFromReserve' | 'reserveBalance', number>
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
export type Charge = { id: string; description: string; dueDate: string; amount: number; paid: number; outstanding: number }
export type Account = {
  unitId: string; unitLabel: string; buildingId: string; buildingName: string; buildingNif: string; iban: string; paymentReference: string
  personId: string; personName: string; currentOwner: boolean; dueNow: number; credit: number; charges: Charge[]; payments: Payment[]
}

export const unitTypes = { Apartment: 'Habitação', Shop: 'Loja', Garage: 'Garagem', Storage: 'Arrecadação', Office: 'Escritório', Other: 'Outra' }
export const methods = { Transfer: 'Transferência', Cash: 'Numerário', Cheque: 'Cheque', DirectDebit: 'Débito direto' }
export const moneyAccounts = { Bank: 'Conta à ordem', Reserve: 'Conta do fundo de reserva', Cash: 'Caixa' }
export const months = ['janeiro', 'fevereiro', 'março', 'abril', 'maio', 'junho', 'julho', 'agosto', 'setembro', 'outubro', 'novembro', 'dezembro']

export class ApiError extends Error {
  constructor(readonly status: number, message: string) { super(message) }
}

export async function api<T>(path: string, body?: unknown, method = body === undefined ? 'GET' : 'POST'): Promise<T> {
  let response: Response
  try {
    response = await fetch(`/api${path}`, { method, headers: body === undefined ? {} : { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) })
  } catch {
    throw new ApiError(0, 'Sem ligação ao servidor. Verifique a internet e tente novamente.')
  }
  const text = await response.text()
  if (response.ok) return (text ? JSON.parse(text) : undefined) as T
  let detail: string | undefined
  try { detail = JSON.parse(text).detail } catch { /* The answer had no explanation. */ }
  throw new ApiError(response.status, detail
    || (response.status === 429 ? 'Demasiadas tentativas. Espere um minuto e tente novamente.'
      : response.status === 400 ? 'Verifique os dados do formulário.' : `Não foi possível concluir (erro ${response.status}). Tente novamente.`))
}

const euros = new Intl.NumberFormat('pt-PT', { style: 'currency', currency: 'EUR', useGrouping: 'always' })
export const money = (value: number) => euros.format(value)
export const day = (date: string) => date.slice(0, 10).split('-').reverse().join('/')
export const today = () => new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Lisbon' }).format(new Date())
export const thisYear = () => Number(today().slice(0, 4))

/** Reads what people type: "1.234,56", "1234,56" and "1234.56" are the same amount. */
export function parseNumber(text: string): number {
  const clean = text.replace(/[\s€]/g, '')
  const plain = clean.includes(',') ? clean.replaceAll('.', '').replace(',', '.') : /^\d{1,3}(\.\d{3})+$/.test(clean) ? clean.replaceAll('.', '') : clean
  if (!/^-?\d+(\.\d+)?$/.test(plain)) throw new ApiError(400, `"${text}" não é um número válido.`)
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
