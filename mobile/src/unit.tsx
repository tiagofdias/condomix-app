import { View } from 'react-native'
import type { Account, Charge } from '../../web/src/api'
import { money, today } from './api'
import { monthNames } from './labels'
import { t } from './lang'
import { color, P, Small, Strong, Tile, type TileStatus } from './ui'

export function Balance({ account }: { account: Account }) {
  return account.dueNow > 0 ? <P><Strong style={{ fontSize: 24, color: color.brick }}>{money(account.dueNow)}</Strong>{t` por pagar`}</P>
    : <P><Strong>{t`Tudo pago`}</Strong>{account.credit > 0 && t` e ${money(account.credit)} de crédito para as próximas quotas`}</P>
}

export function monthStatus(charges: Charge[], month: string, now: string): TileStatus {
  const due = charges.filter(c => (c.kind === 'Quota' || c.kind === 'Reserve') && c.dueDate.startsWith(month))
  if (due.length === 0) return 'none'
  const open = due.filter(c => c.outstanding > 0)
  return open.length === 0 ? 'paid' : open.some(c => c.dueDate < now) ? 'late' : due.some(c => c.paid > 0) ? 'partial' : 'open'
}

/** The year as twelve tiles, like the front of the building in the web app. */
export function YearTiles({ charges }: { charges: Charge[] }) {
  const now = today(), names = { paid: t`Paga`, partial: t`Paga em parte`, late: t`Em atraso`, open: t`Por vencer`, none: t`Por emitir` }
  return <View style={{ flexDirection: 'row', flexWrap: 'wrap' }}>{monthNames().map((name, i) => {
    const status = monthStatus(charges, `${now.slice(0, 4)}-${String(i + 1).padStart(2, '0')}`, now)
    return <View key={name} accessible accessibilityLabel={`${name}: ${names[status]}`} style={{ width: '16.666%', padding: 1, paddingBottom: 6 }}><View style={{ aspectRatio: 1 }}><Tile status={status} /></View><Small style={{ textAlign: 'center', fontSize: 13 }}>{name.slice(0, 3)}</Small></View>
  })}</View>
}
