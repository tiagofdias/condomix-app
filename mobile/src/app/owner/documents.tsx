import { View } from 'react-native'
import type { Doc, LegalCase } from '../../../../web/src/api'
import { day, openFile } from '../../api'
import { documentCategory } from '../../labels'
import { t } from '../../lang'
import { H1, H2, H3, Loaded, P, Problem, Row, Screen, Section, Small, Stack, useApi, useSave } from '../../ui'

export default function Documents() {
  const documents = useApi<Doc[]>('/my/documents'), cases = useApi<LegalCase[]>('/my/cases')
  const open = useSave((d: Doc) => openFile(`/my/documents/${d.id}/file`, d.fileName))
  return <Screen tab><H1>{t`Documentos`}</H1><Problem error={open.error} />{open.isPending && <Small>{t`A abrir ${open.variables.title}…`}</Small>}
    <Loaded query={documents}>{list => list.length === 0 ? <P>{t`A administração ainda não partilhou documentos.`}</P> : <View>{list.map(d => <Row key={d.id} title={d.title} detail={`${documentCategory(d.category)}, ${d.building}, ${day(d.date)}`} onPress={() => { if (!open.isPending) open.mutate(d) }} />)}</View>}</Loaded>
    {cases.data && cases.data.length > 0 && <Section><H2>{t`Processos do condomínio`}</H2>{cases.data.map(c => <Stack gap={4} key={c.id}><H3>{c.title}</H3><Small>{c.closedOn ? t`De ${day(c.startedOn)} a ${day(c.closedOn)}` : t`Aberto desde ${day(c.startedOn)}`}</Small>{c.events.map(e => <P key={e.id}>{day(e.date)}: {e.text}</P>)}</Stack>)}</Section>}</Screen>
}
