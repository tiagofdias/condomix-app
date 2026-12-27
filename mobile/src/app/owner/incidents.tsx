import { router } from 'expo-router'
import { useState } from 'react'
import type { Incident } from '../../../../web/src/api'
import { IncidentCard, Kept } from '../../incidents'
import { t } from '../../lang'
import { Button, Field, H1, Loaded, P, Problem, Screen, useApi, usePost } from '../../ui'

export default function MyIncidents() {
  const incidents = useApi<Incident[]>('/my/incidents')
  return <Screen tab><H1>{t`Ocorrências`}</H1><P>{t`Comunique avarias e problemas nas partes comuns do prédio. Só a administração vê o que escrever aqui.`}</P>
    <Button primary onPress={() => router.push('/report')}>{t`Comunicar ocorrência`}</Button><Kept under="/my/" />
    <Loaded query={incidents}>{list => list.length === 0 ? <P>{t`Ainda não comunicou ocorrências.`}</P> : <>{list.map(i => <IncidentCard key={i.id} mine incident={i}>{i.status !== 'Solved' && <Message incident={i.id} />}</IncidentCard>)}</>}</Loaded></Screen>
}

function Message({ incident }: { incident: string }) {
  const [text, setText] = useState<string>()
  const send = usePost(`/my/incidents/${incident}/notes`, () => setText(undefined))
  if (text === undefined) return <Button onPress={() => setText('')}>{t`Escrever mensagem`}</Button>
  return <><Field label={t`Mensagem`} value={text} onChangeText={setText} multiline autoFocus /><Problem error={send.error} /><Button primary busy={send.isPending} disabled={!text.trim()} onPress={() => send.mutate({ text })}>{t`Enviar mensagem`}</Button><Button onPress={() => setText(undefined)}>{t`Cancelar`}</Button></>
}
