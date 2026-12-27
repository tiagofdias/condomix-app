import { router } from 'expo-router'
import { View } from 'react-native'
import type { Account, Announcement } from '../../../../web/src/api'
import { day, money } from '../../api'
import { t } from '../../lang'
import { turnOnNews } from '../../news'
import { settings } from '../../store'
import { Balance, YearTiles } from '../../unit'
import { Button, H1, H2, Loaded, Notice, P, Problem, Screen, Section, Small, Stack, Strong, useApi, useSave } from '../../ui'

export default function Home() {
  const accounts = useApi<Account[]>('/my/accounts')
  const announcements = useApi<Announcement[]>('/my/announcements')
  const { news } = settings.use()
  const turnOn = useSave(turnOnNews, on => { if (!on) settings.set({ ...settings.get(), news: false }) })
  return <Screen tab><H1>{t`As minhas frações`}</H1>
    {news === undefined && <Notice><P>{t`Quer saber neste telemóvel quando houver uma assembleia, um aviso ou uma resposta?`}</P><View style={{ flexDirection: 'row', gap: 10, marginTop: 6 }}><Button primary busy={turnOn.isPending} onPress={() => turnOn.mutate()}>{t`Receber avisos`}</Button><Button onPress={() => settings.set({ ...settings.get(), news: false })}>{t`Agora não`}</Button></View><Problem error={turnOn.error} /></Notice>}
    {announcements.data?.map(a => <Notice key={a.id}><P><Strong>{a.title}</Strong></P><Small>{a.building}, {day(a.publishedOn)}</Small><P>{a.text}</P></Notice>)}
    <Loaded query={accounts}>{list => list.length === 0 ? <P>{t`Ainda não há frações em seu nome. Contacte a administração.`}</P> : <>{list.map(a => <Section key={a.unitId}>
      <Stack gap={4}><H2>{a.unitLabel}, {a.buildingName}{!a.currentOwner && t` (vendida)`}</H2><Balance account={a} /></Stack>
      {a.currentOwner && <YearTiles charges={a.charges} />}
      <Button primary={a.dueNow > 0} onPress={() => router.push(`/unit/${a.unitId}`)}>{a.dueNow > 0 ? t`Pagar ${money(a.dueNow)}` : t`Ver pagamentos e recibos`}</Button></Section>)}</>}</Loaded></Screen>
}
