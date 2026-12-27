import { router, useLocalSearchParams } from 'expo-router'
import { useState } from 'react'
import { Alert } from 'react-native'
import { PhotoField } from '../incidents'
import { t } from '../lang'
import { send } from '../outbox'
import { Button, Choice, Field, Loaded, P, Problem, Screen, useApi, useMe, useSave } from '../ui'

/** Owners choose one of their buildings. Staff come from the page of a building. */
export default function Report() {
  const { building } = useLocalSearchParams<{ building?: string }>()
  return <Screen>{building ? <ReportForm building={building} /> : <Mine />}</Screen>
}

function Mine() {
  const buildings = useApi<{ id: string; name: string }[]>('/my/buildings')
  return <Loaded query={buildings}>{list => list.length === 0 ? <P>{t`Ainda não há frações em seu nome. Contacte a administração.`}</P> : <ReportForm mine={list} />}</Loaded>
}

function ReportForm({ building, mine }: { building?: string; mine?: { id: string; name: string }[] }) {
  const me = useMe()
  const [title, setTitle] = useState(''), [description, setDescription] = useState(''), [picture, setPicture] = useState<string>(), [place, setPlace] = useState(building ?? mine![0].id)
  const save = useSave(() => send({ user: me.data!.id, title: title.trim(), photo: picture, path: mine ? '/my/incidents' : `/buildings/${place}/incidents`, fields: { title, description, ...(mine ? { building: place } : {}) } }), result => {
    if (result === 'kept') Alert.alert(t`Guardada neste telemóvel`, t`Não há ligação. Quando houver, abra as ocorrências e toque em Enviar agora.`)
    router.back()
  })
  return <>{mine && mine.length > 1 && <Choice label={t`Condomínio`} value={place} onChange={setPlace} options={mine.map(b => [b.id, b.name])} />}
    <Field label={t`O que se passa`} placeholder={t`Luz fundida no 2.º andar`} value={title} onChangeText={setTitle} />
    <Field label={t`Mais detalhes (opcional)`} value={description} onChangeText={setDescription} multiline />
    <PhotoField value={picture} onChange={setPicture} /><Problem error={save.error} />
    <Button primary busy={save.isPending} disabled={!title.trim() || !me.data} onPress={() => save.mutate()}>{t`Comunicar ocorrência`}</Button></>
}
