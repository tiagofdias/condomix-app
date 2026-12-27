import { router } from 'expo-router'
import { View } from 'react-native'
import type { AssemblySummary } from '../../../../web/src/api'
import { day, hour } from '../../api'
import { assemblyState } from '../../labels'
import { t } from '../../lang'
import { H1, Loaded, P, Row, Screen, useApi } from '../../ui'

export default function Assemblies() {
  const assemblies = useApi<AssemblySummary[]>('/my/assemblies')
  return <Screen tab><H1>{t`Assembleias`}</H1><Loaded query={assemblies}>{list => list.length === 0 ? <P>{t`Ainda não há assembleias marcadas.`}</P>
    : <View>{list.map(a => <Row key={a.id} title={`${day(a.date)}, ${hour(a.time)}`} detail={`${a.building}. ${assemblyState(a)}`} onPress={() => router.push(`/assembly/${a.id}`)} />)}</View>}</Loaded></Screen>
}
