import { router, Stack as Navigator, useLocalSearchParams } from 'expo-router'
import { useState } from 'react'
import { Share, View } from 'react-native'
import type { Account, StatementRow, YearAccounts } from '../../../../web/src/api'
import { day, money, spaced, today } from '../../api'
import { methods } from '../../labels'
import { recorded, t } from '../../lang'
import { Balance } from '../../unit'
import { Button, H1, H2, Loaded, P, Problem, Row, Screen, Section, Small, Stack, TextLink, useApi, usePost } from '../../ui'

export default function UnitPage() {
  const { id } = useLocalSearchParams<{ id: string }>()
  const accounts = useApi<Account[]>('/my/accounts')
  return <Screen><Loaded query={accounts}>{list => { const a = list.find(a => a.unitId === id); return a ? <Unit account={a} /> : <P>{t`Ainda não há frações em seu nome. Contacte a administração.`}</P> }}</Loaded></Screen>
}

function Unit({ account: a }: { account: Account }) {
  const open = a.charges.filter(c => c.outstanding > 0).reverse()
  return <><Navigator.Screen options={{ title: a.unitLabel }} />
    <Stack gap={4}><H1>{a.unitLabel}</H1><P>{a.buildingName}</P><Balance account={a} /></Stack>
    {a.dueNow > 0 && <Section><H2>{t`Pagar por transferência`}</H2>
      <View><Row title={t`IBAN`} detail={spaced(a.iban)} /><Row title={t`Escreva na descrição da transferência`} detail={a.paymentReference} /><Row title={t`Valor`} detail={money(a.dueNow)} /></View>
      <Button primary onPress={() => void Share.share({ message: `${t`IBAN`}: ${a.iban}\n${t`Descrição`}: ${a.paymentReference}\n${t`Valor`}: ${money(a.dueNow)}` })}>{t`Copiar ou partilhar`}</Button>
      <Small>{t`O pagamento aparece aqui depois de a administração o confirmar no banco.`}</Small></Section>}
    <Section><H2>{t`Por pagar`}</H2>{open.length === 0 ? <P>{t`Não há quotas por pagar.`}</P> : <View>{open.map(c => { const late = c.dueDate < today()
      return <Row key={c.id} title={recorded(c.description)} alert={late} detail={late ? t`Em atraso desde ${day(c.dueDate)}` : t`Vence em ${day(c.dueDate)}`} value={money(c.outstanding)} /> })}</View>}</Section>
    <Section><H2>{t`Pagamentos`}</H2>{a.payments.length === 0 ? <P>{t`Ainda não há pagamentos.`}</P> : <View>{a.payments.map(p => p.cancelled || p.isReversal
      ? <Row key={p.id} struck title={t`Recibo n.º ${p.receiptNumber}`} detail={`${day(p.date)}, ${p.isReversal ? t`Anulação` : t`Anulado`}`} value={money(p.amount)} />
      : <Row key={p.id} title={t`Recibo n.º ${p.receiptNumber}`} detail={`${day(p.date)}, ${methods(p.method)}`} value={money(p.amount)} onPress={() => router.push({ pathname: '/page', params: { path: `/recibo/${a.unitId}/${p.id}`, title: t`Recibo n.º ${p.receiptNumber}` } })} />)}</View>}</Section>
    {a.currentOwner && <><BuildingYear id={a.buildingId} name={a.buildingName} /><Selling unit={a.unitId} /></>}</>
}

function BuildingYear({ id, name }: { id: string; name: string }) {
  const [year, setYear] = useState(Number(today().slice(0, 4)))
  const accounts = useApi<YearAccounts>(`/my/buildings/${id}/accounts/${year}`)
  return <Section><H2>{t`Contas de ${name}`}</H2>
    <View style={{ flexDirection: 'row', gap: 10, alignItems: 'center' }}><Button onPress={() => setYear(year - 1)}>{String(year - 1)}</Button><H2>{year}</H2>{year < Number(today().slice(0, 4)) && <Button onPress={() => setYear(year + 1)}>{String(year + 1)}</Button>}</View>
    <Loaded query={accounts}>{a => <View><Row title={t`Quotas emitidas`} value={money(a.chargedQuotas + a.chargedReserve + a.chargedExtra)} /><Row title={t`Recebido dos condóminos`} value={money(a.received)} /><Row title={t`Despesas correntes`} value={money(a.expenses)} /><Row title={t`Despesas pagas pelo fundo de reserva`} value={money(a.expensesFromReserve)} /><Row title={t`Saldo atual do fundo de reserva`} value={money(a.reserveBalance)} /></View>}</Loaded></Section>
}

function Selling({ unit }: { unit: string }) {
  const statements = useApi<StatementRow[]>('/my/statements')
  const request = usePost(`/my/units/${unit}/statement`)
  return <Loaded query={statements}>{list => { const mine = list.filter(s => s.unitId === unit)
    return <Section><H2>{t`Vai vender esta fração?`}</H2><P>{t`Para a escritura precisa de uma declaração da administração com os encargos e as dívidas.`}</P>
      {mine.map(s => s.issuedOn ? <TextLink key={s.id} onPress={() => router.push({ pathname: '/page', params: { path: `/declaracao/${s.id}`, title: t`Declaração` } })}>{t`Declaração de ${day(s.issuedOn)}`}</TextLink> : <P key={s.id}>{t`Pedida em ${day(s.requestedOn)}. A administração tem até ${day(s.deadline)} para a entregar.`}</P>)}
      {!mine.some(s => !s.issuedOn) && <Button busy={request.isPending} onPress={() => request.mutate(undefined)}>{t`Pedir declaração`}</Button>}<Problem error={request.error} /></Section> }}</Loaded>
}
