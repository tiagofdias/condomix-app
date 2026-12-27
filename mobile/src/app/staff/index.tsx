import { router } from 'expo-router'
import { View } from 'react-native'
import type { BuildingSummary } from '../../../../web/src/api'
import { t } from '../../lang'
import { H1, Loaded, P, Row, Screen, useApi } from '../../ui'

export default function Buildings() {
  const buildings = useApi<BuildingSummary[]>('/buildings')
  return <Screen tab><H1>{t`Condomínios`}</H1><Loaded query={buildings}>{list => { const open = list.filter(b => !b.archived)
    return open.length === 0 ? <P>{t`Ainda não há condomínios. Crie o primeiro no computador.`}</P> : <View>{open.map(b => <Building key={b.id} building={b} />)}</View> }}</Loaded></Screen>
}

function Building({ building: b }: { building: BuildingSummary }) {
  const { data } = useApi<{ newIncidents: number; dueMaintenance: number }>(`/buildings/${b.id}/alerts`)
  const waiting = data ? [data.newIncidents > 0 && (data.newIncidents === 1 ? t`1 ocorrência por responder` : t`${data.newIncidents} ocorrências por responder`), data.dueMaintenance > 0 && (data.dueMaintenance === 1 ? t`1 manutenção por fazer` : t`${data.dueMaintenance} manutenções por fazer`)].filter(Boolean).join(', ') : ''
  return <Row title={b.name} detail={waiting || `${b.address}, ${b.city}`} alert={!!waiting} onPress={() => router.push(`/building/${b.id}`)} />
}
