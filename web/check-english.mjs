// Every text in t`...` needs an English version in src/english.ts, and nothing there may be left over.
import { readdirSync, readFileSync } from 'node:fs'

const files = readdirSync('src', { recursive: true }).filter(f => /\.tsx?$/.test(f) && f !== 'english.ts' && f !== 'lang.ts')
const used = new Set()

/** Reads one template from after its first backtick and returns where it ends. */
function read(source, start, keep) {
  let [text, values, i] = ['', 0, start]
  for (; source[i] !== '`'; i++) {
    if (source[i] === '\\') text += source[++i]
    else if (source.startsWith('${', i)) { text += `{${values++}}`; i = code(source, i + 2, '}') }
    else text += source[i]
  }
  if (keep) used.add(text.trim())
  return i
}

/** Reads code until its closing character, and the templates inside it. */
function code(source, i, end) {
  for (let depth = 0; i < source.length; i++) {
    if (source[i] === '`') i = read(source, i + 1, source[i - 1] === 't' && !/\w/.test(source[i - 2]))
    else if (source[i] === end && depth === 0) return i
    else if (source[i] === '{') depth++
    else if (source[i] === '}') depth--
  }
  return i
}
// A comment can hold an odd backtick.
for (const file of files) code(readFileSync(`src/${file}`, 'utf8').replace(/^\s*\/\/.*$|\/\*[\s\S]*?\*\//gm, ''), 0, '')

const unquote = s => s.replace(/\\(.)/g, '$1')
const known = new Set([...readFileSync('src/english.ts', 'utf8').matchAll(/^ {2}'((?:\\.|[^'])*)': '(?:\\.|[^'])+',$/gm)].map(m => unquote(m[1])))
const missing = [...used].filter(k => !known.has(k)), unused = [...known].filter(k => !used.has(k))
if (missing.length) console.error('No English for:\n  ' + missing.join('\n  '))
if (unused.length) console.error('Not used any more:\n  ' + unused.join('\n  '))
if (missing.length || unused.length || used.size === 0) process.exit(1)
console.log(`${used.size} texts, all in English too.`)
