import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { createPortal } from 'react-dom'
import { useId, useRef, useState, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from 'react'
import { api, ApiError, type Me } from './api'
import { changeLanguage, lang, t } from './lang'

export const useApi = <T,>(path: string) => useQuery({ queryKey: [path], queryFn: () => api<T>(path) })

/** Null means signed out. As an error, each new check would clear the page and what someone was typing in it. */
export const useMe = () => useQuery({ queryKey: ['/account/me'], queryFn: () => api<Me>('/account/me').catch(error => { if (error instanceof ApiError && error.status === 401) return null; throw error }) })

/** Runs a change and then refreshes everything on screen, since one payment can move many numbers. */
export function useSave<T = unknown, R = unknown>(run: (input: T) => Promise<R>, done?: (result: R) => void) {
  const client = useQueryClient()
  return useMutation({ mutationFn: run, onSuccess: async result => {
    // A first load that started before the change would otherwise be kept, with the old numbers.
    await client.cancelQueries()
    await client.invalidateQueries()
    done?.(result)
  } })
}

export function Loaded<T>({ query, children }: { query: { data?: T; error: Error | null; refetch: () => unknown }; children: (data: T) => ReactNode }) {
  if (query.data !== undefined) return <>{children(query.data)}</>
  if (query.error) return <div className="notice bad" role="alert"><p>{query.error.message}</p><button onClick={() => query.refetch()}>{t`Tentar novamente`}</button></div>
  return <p className="quiet" role="status">{t`A carregar…`}</p>
}

export function Field({ label, hint, ...input }: { label: string; hint?: string } & InputHTMLAttributes<HTMLInputElement>) {
  const id = useId()
  return <div className="field"><label htmlFor={id}>{label}</label>
    <input id={id} aria-describedby={hint ? `${id}-hint` : undefined} {...input} />{hint && <small id={`${id}-hint`}>{hint}</small>}</div>
}

export const Amount = (props: { label: string; hint?: string; name: string; defaultValue?: string; required?: boolean }) =>
  <Field inputMode="decimal" autoComplete="off" required {...props} />

export function Select({ label, options, ...select }: { label: string; options: [string, string][] } & SelectHTMLAttributes<HTMLSelectElement>) {
  const id = useId()
  return <div className="field"><label htmlFor={id}>{label}</label>
    <select id={id} {...select}>{options.map(([value, text]) => <option key={value} value={value}>{text}</option>)}</select></div>
}

export function Area({ label, ...area }: { label: string } & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  const id = useId()
  return <div className="field wide"><label htmlFor={id}>{label}</label><textarea id={id} rows={3} {...area} /></div>
}

export type Values = { text: (name: string) => string; checked: (name: string) => boolean; file: (name: string) => File | null }

export function Form<R>({ submit, save, done, children }: { submit: string; save: (values: Values) => Promise<R>; done?: (result: R) => void; children: ReactNode }) {
  const mutation = useSave(async (data: FormData) => save({ text: name => String(data.get(name) ?? '').trim(), checked: name => data.has(name), file: name => { const file = data.get(name); return file instanceof File && file.size > 0 ? file : null } }), done)
  return <form onSubmit={e => { e.preventDefault(); mutation.mutate(new FormData(e.currentTarget)) }}>
    {children}
    {mutation.error && <p className="notice bad" role="alert">{mutation.error.message}</p>}
    <button className="primary" disabled={mutation.isPending}>{mutation.isPending ? t`A guardar…` : submit}</button>
  </form>
}

/** A button that opens a dialog. The content is created on each opening, so old text never comes back. */
export function Dialog({ button, title, className, children }: { button: string; title: string; className?: string; children: (close: () => void) => ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null)
  const [open, setOpen] = useState(false)
  const id = useId()
  const close = () => ref.current?.close()
  return <>
    <button type="button" className={className} onClick={() => { setOpen(true); ref.current?.showModal() }}>{button}</button>
    {/* Outside the page, so a table row cannot pass its alignment on to the window. */}
    {createPortal(<dialog ref={ref} aria-labelledby={id} onClose={() => setOpen(false)}>
      {open && <><header><h2 id={id}>{title}</h2><button type="button" className="plain" onClick={close}>{t`Fechar`}</button></header>{children(close)}</>}
    </dialog>, document.body)}
  </>
}

export function Table({ head, children, empty }: { head: (string | [string, 'number'])[]; children: ReactNode[]; empty: string }) {
  if (children.length === 0) return <p className="empty">{empty}</p>
  return <div className="scroll"><table>
    <thead><tr>{head.map((h, i) => <th key={i} scope="col" className={Array.isArray(h) ? 'number' : ''}>{Array.isArray(h) ? h[0] : h}</th>)}</tr></thead>
    <tbody>{children}</tbody></table></div>
}

/** The link is always on the screen, because email can be off or not arrive. */
export function InviteLink({ path, emailed, label = t`Link do convite`, lasts = t`7 dias` }: { path: string; emailed?: boolean; label?: string; lasts?: string }) {
  const link = location.origin + path
  const [copied, setCopied] = useState(false)
  return <div className="stack">
    <p>{t`${emailed ? t`Enviámos este link por e-mail. Se não chegar, envie-o de outra forma.` : t`Envie este link à pessoa.`} Funciona uma vez e expira ao fim de ${lasts}.`}</p>
    <Field label={label} readOnly value={link} onFocus={e => e.target.select()} />
    <button className="primary" onClick={async () => { await navigator.clipboard.writeText(link); setCopied(true) }}>{copied ? t`Copiado` : t`Copiar link`}</button>
  </div>
}

/** For someone who forgot the password. */
export function PasswordLink({ path, name }: { path: string; name: string }) {
  const create = useSave(() => api<{ path: string }>(path, {}))
  if (create.data) return <InviteLink path={create.data.path} label={t`Link para a palavra-passe`} lasts={t`24 horas`} />
  return <div className="stack"><p>{t`Crie um link para ${name} escolher uma palavra-passe nova. A atual continua a funcionar até lá.`}</p>
    {create.error && <p className="notice bad" role="alert">{create.error.message}</p>}
    <button className="primary" disabled={create.isPending} onClick={() => create.mutate(undefined)}>{t`Criar link`}</button></div>
}

export const Motif = () => <><path d="M20 20C12 18 9 14 9 9c5 0 9 3 11 11Z" /><path d="M20 20c2-8 6-11 11-11 0 5-3 9-11 11Z" /><path d="M20 20c8 2 11 6 11 11-5 0-9-3-11-11Z" /><path d="M20 20c-2 8-6 11-11 11 0-5 3-9 11-11Z" /></>
export const LanguageButton = () => <button type="button" className="plain" lang={lang === 'en' ? 'pt' : 'en'} onClick={changeLanguage}>{lang === 'en' ? 'Português' : 'English'}</button>
/** The law works with the Portuguese text, so the English page of a legal document says what it is. */
export const Translation = () => lang === 'en' ? <p className="notice">This is a translation. For official use, switch to Portuguese and print that version.</p> : null
export const Brand = () => <span className="brand"><img src="/icon.svg" alt="" width="28" height="28" />Condomix</span>
