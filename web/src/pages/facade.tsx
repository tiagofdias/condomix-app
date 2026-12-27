import { Link } from 'react-router'
import { money, months, type MapRow } from '../api'
import { Loaded, Motif, useApi } from '../ui'
import { t } from '../lang'

type Status = MapRow['months'][number]['status']
const names: Record<Status, string> = { paid: t`Paga`, partial: t`Paga em parte`, late: t`Em atraso`, open: t`Por vencer`, none: t`Por emitir` }

/** Each state also has its own drawing, so it can be read without telling the colours apart. */
export const Tile = ({ status }: { status: Status }) => <svg viewBox="0 0 40 40" className={`tile ${status}`} aria-hidden="true">
  <rect width="40" height="40" className="glaze" />
  {status === 'paid' && <><g className="motif"><Motif /></g><circle cx="20" cy="20" r="3" className="heart" /></>}
  {status === 'partial' && <path d="M0 40V0L40 40Z" className="half" />}
  {status === 'late' && <path d="M23 0l-6 13 8 7-9 9 4 11" className="crack" />}
  {status === 'open' && <circle cx="20" cy="20" r="4" className="dot" />}
</svg>

/** The building's front: one row of tiles per unit, one tile per month. */
export function Facade({ id, year }: { id: string; year: number }) {
  const map = useApi<MapRow[]>(`/buildings/${id}/map/${year}`)
  return <Loaded query={map}>{rows => rows.length === 0 ? <p className="empty">{t`Adicione as frações para ver aqui a fachada do edifício, com um azulejo por cada mês pago.`}</p> : <>
    <div className="scroll"><table className="facade"><caption className="hidden">{t`Quotas de ${year} por fração e mês`}</caption>
      <thead><tr><td />{months.map(m => <th key={m} scope="col"><abbr title={m}>{m.slice(0, 3)}</abbr></th>)}</tr></thead>
      <tbody>{rows.map(r => <tr key={r.unitId}><th scope="row"><Link to={`/fracoes/${r.unitId}`}>{r.unitLabel}</Link><small>{r.ownerName ?? t`Sem proprietário`}</small></th>
        {r.months.map(m => { const text = m.status === 'none' ? names.none : t`${names[m.status]}: ${money(m.paid)} de ${money(m.amount)}`
          return <td key={m.month} title={`${months[m.month - 1]}. ${text}`}><Tile status={m.status} /><span className="hidden">{text}</span></td> })}</tr>)}</tbody>
    </table></div>
    <ul className="legend">{(Object.keys(names) as Status[]).map(s => <li key={s}><Tile status={s} />{names[s]}</li>)}</ul></>}</Loaded>
}
