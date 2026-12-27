import { english } from './english'
import { translate, translateRecord, type Language, type Value } from './translate'

/** What the person chose on this device. Before that, Portuguese, unless the browser lists English and no Portuguese. */
function choose(): Language {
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

/** Text in the person's language: t`Recibo n.º ${number}`. */
export const t = (parts: TemplateStringsArray, ...values: Value[]) => translate(lang, english, parts, values)
export const recorded = (text: string) => translateRecord(lang, text)
