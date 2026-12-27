import { t } from '../../lang'
import { TabBar } from '../../tabs'

export default function Layout() {
  return <TabBar tabs={[['index', t`Condomínios`, 'building'], ['account', t`Conta`, 'person']]} />
}
