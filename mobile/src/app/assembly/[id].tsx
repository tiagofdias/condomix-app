import { router, useLocalSearchParams } from 'expo-router'
import { Linking } from 'react-native'
import type { Assembly } from '../../../../web/src/api'
import { day, hour } from '../../api'
import { choice, majority, outcome } from '../../labels'
import { t } from '../../lang'
import { Button, H1, H2, H3, Loaded, P, Screen, Section, Stack, Strong, TextLink, useApi } from '../../ui'

export default function AssemblyPage() {
  const { id } = useLocalSearchParams<{ id: string }>()
  const assembly = useApi<Assembly>(`/my/assemblies/${id}`)
  const document = (path: string, title: string) => router.push({ pathname: '/page', params: { path: `/assembleias/${id}/${path}`, title } })
  return <Screen><Loaded query={assembly}>{a => <>
    <Stack gap={4}><H1>{day(a.date)}, {hour(a.time)}</H1><P>{a.building.name}</P><P>{a.place}</P></Stack>
    {a.onlineLink && !a.closedOn && <TextLink onPress={() => void Linking.openURL(a.onlineLink!)}>{t`Participar por videochamada`}</TextLink>}
    <Stack><Button primary={!a.closedOn} onPress={() => document('convocatoria', t`Convocatória`)}>{t`Convocatória e procuração`}</Button>{a.closedOn && <Button primary onPress={() => document('ata', t`Ata`)}>{t`Ata`}</Button>}</Stack>
    <Section><H2>{t`Ordem de trabalhos`}</H2>{a.items.map(i => <Stack gap={4} key={i.id}><H3>{i.position}. {i.title}</H3>
      {i.outcome && i.majority !== 'None' ? <P><Strong>{outcome(i.outcome)}</Strong>{`. ${choice('For')}: ${i.inFavour}. ${choice('Against')}: ${i.against}. ${choice('Abstain')}: ${i.abstained}.`}</P> : i.majority !== 'None' && <P>{t`Exige: ${majority(i.majority).toLowerCase()}.`}</P>}
      {!!i.notes && <P>{i.notes}</P>}</Stack>)}</Section></>}</Loaded></Screen>
}
