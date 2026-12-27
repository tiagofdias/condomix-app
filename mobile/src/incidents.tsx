import { useState, type ReactNode } from 'react'
import { Image, View } from 'react-native'
import type { Incident } from '../../web/src/api'
import { day } from './api'
import { t } from './lang'
import { discard, photo, sendKept } from './outbox'
import { outbox } from './store'
import { Button, color, H2, H3, Notice, P, Problem, Section, Small, Strong, useMe, useSave } from './ui'
import { incidentState } from './labels'

export function IncidentCard({ incident: i, mine, children }: { incident: Incident; mine?: boolean; children?: ReactNode }) {
  return <Section><View><H3>{i.title}</H3><P style={i.status === 'New' && !mine && { color: color.brick }}>{incidentState(i)}</P><Small>{mine ? i.building : i.person ? t`Comunicada por ${i.person}` : t`Registada pela administração`}, {day(i.reportedOn)}</Small></View>
    {!!i.description && <P>{i.description}</P>}
    {i.notes.map(n => <View key={n.id} style={{ paddingLeft: 12, borderLeftWidth: 3, borderLeftColor: n.fromStaff ? color.cobalt : color.grout }}><P><Strong>{n.fromStaff ? t`Administração` : mine ? t`Eu` : i.person}</Strong></P><P>{n.text}</P><Small>{day(n.date)}</Small></View>)}{children}</Section>
}

/** What was written without a connection. */
export function Kept({ under }: { under: string }) {
  const { data: me } = useMe()
  const drafts = outbox.use().filter(d => d.user === me?.id && d.path.startsWith(under))
  const send = useSave(async () => { for (const d of drafts) await sendKept(d) })
  return drafts.length === 0 ? null : <Notice><H2>{t`Por enviar`}</H2><P>{t`Ficaram guardadas neste telemóvel, porque não havia ligação.`}</P>
    {drafts.map(d => <View key={d.id} style={{ gap: 6 }}><P><Strong>{d.title}</Strong></P><View style={{ alignSelf: 'flex-start' }}><Button onPress={() => discard(d)}>{t`Apagar`}</Button></View></View>)}
    <Problem error={send.error} /><Button primary busy={send.isPending} onPress={() => send.mutate()}>{t`Enviar agora`}</Button></Notice>
}

export function PhotoField({ value, onChange }: { value?: string; onChange: (uri?: string) => void }) {
  const take = useSave(async (camera: boolean) => { const uri = await photo(camera); if (uri) onChange(uri) })
  const [shape, setShape] = useState(4 / 3)
  return <View style={{ gap: 10 }}><P><Strong>{t`Fotografia (opcional)`}</Strong></P>
    {value ? <><Image source={{ uri: value }} accessibilityLabel={t`Fotografia escolhida`} onLoad={e => setShape(e.nativeEvent.source.width / e.nativeEvent.source.height || 4 / 3)} style={{ width: '100%', maxHeight: 320, aspectRatio: shape }} resizeMode="contain" /><Button onPress={() => onChange(undefined)}>{t`Retirar fotografia`}</Button></>
      : <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 10 }}><Button busy={take.isPending} onPress={() => take.mutate(true)}>{t`Tirar fotografia`}</Button><Button busy={take.isPending} onPress={() => take.mutate(false)}>{t`Escolher da galeria`}</Button></View>}
    <Problem error={take.error} /></View>
}
