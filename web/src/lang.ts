import { english } from './english'

type Value = string | number | boolean | null | undefined

/** What the person chose on this device. Before that, Portuguese, unless the browser lists English and no Portuguese. */
function choose(): 'pt' | 'en' {
  const saved = localStorage.getItem('language')
  if (saved === 'pt' || saved === 'en') return saved
  const wanted = navigator.languages.map(l => l.slice(0, 2))
  return wanted.includes('en') && !wanted.includes('pt') ? 'en' : 'pt'
}

export const lang = choose()
export const locale = lang === 'en' ? 'en-GB' : 'pt-PT'
document.documentElement.lang = locale

/** The page starts again, so text worked out when it loaded also changes. */
export function changeLanguage() {
  localStorage.setItem('language', lang === 'en' ? 'pt' : 'en')
  location.reload()
}

/** Text in the person's language: t`Recibo n.º ${number}`. False and empty values print nothing, as in JSX. */
export function t(parts: TemplateStringsArray, ...values: Value[]): string {
  const portuguese = parts.reduce((text, part, i) => `${text}{${i - 1}}${part}`)
  const key = portuguese.trim()
  const text = lang === 'en' ? portuguese.replace(key, () => english[key] ?? key) : portuguese
  return text.replace(/\{(\d+)\}/g, (_, i) => { const value = values[Number(i)]; return value === false || value === true || value == null ? '' : String(value) })
}

/** Descriptions the server writes in the records stay in Portuguese there. This shows them in English. */
export function recorded(text: string): string {
  if (lang === 'pt') return text
  const reversal = /^Anulação de (.*)$/s.exec(text)
  if (reversal) return `Reversal of ${recorded(reversal[1])}`
  if (text.startsWith('Anulação: ')) return `Reversal: ${recorded(text.slice(10))}`
  return text.replace(/^Quota (?=\d\d\/\d{4})/, 'Fee ').replace(/^Fundo de reserva (?=\d\d\/\d{4})/, 'Reserve fund ').replace(/^Juros de mora até (?=\d)/, 'Late interest up to ')
}
