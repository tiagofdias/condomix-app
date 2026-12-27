import { router, useLocalSearchParams } from 'expo-router'
import { useState } from 'react'
import { Alert } from 'react-native'
import { today, day } from '../api'
import { PhotoField } from '../incidents'
import { t } from '../lang'
import { send } from '../outbox'
import { Button, Field, H1, P, Problem, Screen, useMe, useSave } from '../ui'

export default function Done() {
  const { building, task, title } = useLocalSearchParams<{ building: string; task: string; title: string }>()
  const me = useMe()
  const [note, setNote] = useState(''), [picture, setPicture] = useState<string>()
  const save = useSave(() => send({ user: me.data!.id, title, photo: picture, path: `/buildings/${building}/maintenance/${task}/done`, fields: { date: today(), note } }), result => {
    if (result === 'kept') Alert.alert(t`Guardada neste telemóvel`, t`Não há ligação. Quando houver, abra o condomínio e toque em Enviar agora.`)
    router.back()
  })
  return <Screen><H1>{title}</H1><P>{t`Feita em ${day(today())}`}</P><Field label={t`Nota (opcional)`} value={note} onChangeText={setNote} multiline /><PhotoField value={picture} onChange={setPicture} />
    <Problem error={save.error} /><Button primary busy={save.isPending} disabled={!me.data} onPress={() => save.mutate()}>{t`Registar como feita`}</Button></Screen>
}
