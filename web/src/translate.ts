/* Shared by the web app and the Android app. */

export type Language = 'pt' | 'en'
export type Value = string | number | boolean | null | undefined

/** Text in the person's language. False and empty values print nothing, as in JSX. */
export function translate(lang: Language, english: Record<string, string>, parts: TemplateStringsArray, values: Value[]): string {
  const portuguese = parts.reduce((text, part, i) => `${text}{${i - 1}}${part}`)
  const key = portuguese.trim()
  const text = lang === 'en' ? portuguese.replace(key, () => english[key] ?? key) : portuguese
  return text.replace(/\{(\d+)\}/g, (_, i) => { const value = values[Number(i)]; return value === false || value === true || value == null ? '' : String(value) })
}

/** Descriptions the server writes in the records stay in Portuguese there. This shows them in English. */
export function translateRecord(lang: Language, text: string): string {
  if (lang === 'pt') return text
  const reversal = /^Anulação de (.*)$/s.exec(text)
  if (reversal) return `Reversal of ${translateRecord(lang, reversal[1])}`
  if (text.startsWith('Anulação: ')) return `Reversal: ${translateRecord(lang, text.slice(10))}`
  return text.replace(/^Quota (?=\d\d\/\d{4})/, 'Fee ').replace(/^Fundo de reserva (?=\d\d\/\d{4})/, 'Reserve fund ').replace(/^Juros de mora até (?=\d)/, 'Late interest up to ')
}
