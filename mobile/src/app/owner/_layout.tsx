import { t } from '../../lang'
import { TabBar } from '../../tabs'

export default function Layout() {
  return <TabBar tabs={[['index', t`Frações`, 'home'], ['assemblies', t`Assembleias`, 'people'], ['incidents', t`Ocorrências`, 'tool'], ['documents', t`Documentos`, 'paper'], ['account', t`Conta`, 'person']]} />
}
