import { getLocales } from 'expo-localization'
import { english as web } from '../../web/src/english'
import { translate, translateRecord, type Language, type Value } from '../../web/src/translate'
import { english as own } from './english'
import { settings } from './store'

const english = { ...web, ...own }

/** What the person chose in the app. Before that, Portuguese, unless the phone lists English and no Portuguese. */
export function lang(): Language {
  const chosen = settings.get().language
  if (chosen) return chosen
  const wanted = getLocales().map(l => l.languageCode)
  return wanted.includes('en') && !wanted.includes('pt') ? 'en' : 'pt'
}
export const locale = () => lang() === 'en' ? 'en-GB' : 'pt-PT'

/** Call it while drawing, never when a file loads, because the language can change. */
export const t = (parts: TemplateStringsArray, ...values: Value[]) => translate(lang(), english, parts, values)
export const recorded = (text: string) => translateRecord(lang(), text)
