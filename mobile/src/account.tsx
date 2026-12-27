import * as LocalAuthentication from 'expo-local-authentication'
import { useQueryClient } from '@tanstack/react-query'
import { router } from 'expo-router'
import { Alert, Switch, View } from 'react-native'
import { api, ApiError, forget, openFile } from './api'
import { lang, t } from './lang'
import { turnOffNews, turnOnNews } from './news'
import { discard } from './outbox'
import { outbox, settings } from './store'
import { Button, color, H1, H2, Loaded, P, Problem, Screen, Section, Small, Stack, TextLink, useMe, useSave } from './ui'

function Toggle({ label, detail, value, change }: { label: string; detail: string; value: boolean; change: (on: boolean) => void }) {
  return <View style={{ flexDirection: 'row', gap: 16, alignItems: 'center' }}><View style={{ flex: 1 }}><P>{label}</P><Small>{detail}</Small></View>
    <Switch accessibilityLabel={label} value={value} onValueChange={change} trackColor={{ true: color.cobalt, false: color.grout }} thumbColor={color.tile} /></View>
}

export default function Account() {
  const me = useMe()
  const client = useQueryClient()
  const { lock, news } = settings.use()
  const set = useSave(async (what: () => Promise<void>) => what())
  // The app then moves to the first page of the account it finds.
  const restart = () => { forget(); client.removeQueries({ predicate: q => q.queryKey[0] !== '/account/me' }); void client.invalidateQueries({ queryKey: ['/account/me'] }) }
  const swap = useSave(() => api('/demo/switch', {}), restart)
  const leave = useSave(async () => {
    // Without a connection the session ends on the phone only after it is back, so say it.
    await api('/account/logout', {})
    await turnOffNews()
    settings.set({ ...settings.get(), lock: false })
    outbox.get().forEach(discard)
  }, restart)
  const ask = () => outbox.get().length === 0 ? leave.mutate() : Alert.alert(t`Sair`, t`Há ocorrências por enviar neste telemóvel. Se sair, perdem-se.`, [{ text: t`Ficar` }, { text: t`Sair`, style: 'destructive', onPress: () => leave.mutate() }])
  return <Screen tab><Loaded query={me}>{me => me && <>
    <Stack gap={4}><H1>{me.fullName}</H1><P>{me.email}</P><Small>{me.companyName}</Small></Stack>
    {me.demo && <Stack><Small>{t`Esta é uma demonstração, com dados inventados. A cópia é só sua e é apagada todas as noites. Não escreva dados reais.`}</Small><Button busy={swap.isPending} onPress={() => swap.mutate()}>{me.role === 'Owner' ? t`Ver como administração` : t`Ver como condómino`}</Button><Problem error={swap.error} /></Stack>}
    <Section><H2>{t`Neste telemóvel`}</H2>
      <Toggle label={t`Receber avisos`} detail={me.role === 'Owner' ? t`Assembleias, avisos, documentos e respostas da administração. Chegam em poucas horas.` : t`Ocorrências novas dos condóminos. Chegam em poucas horas.`} value={!!news} change={on => set.mutate(async () => { if (!on) return turnOffNews(); if (!await turnOnNews()) throw new ApiError(0, t`Para receber avisos, autorize as notificações nas definições do telemóvel.`) })} />
      <Toggle label={t`Pedir a impressão digital`} detail={t`Ou o rosto ou o PIN do telemóvel, sempre que abrir a aplicação.`} value={lock} change={on => set.mutate(async () => {
        if (on && await LocalAuthentication.getEnrolledLevelAsync() === LocalAuthentication.SecurityLevel.NONE) throw new ApiError(0, t`Defina primeiro um PIN ou uma impressão digital nas definições do telemóvel.`)
        if (!(await LocalAuthentication.authenticateAsync({ promptMessage: t`Confirme que é o dono do telemóvel` })).success) return
        settings.set({ ...settings.get(), lock: on })
      })} /><Problem error={set.error} />
      <TextLink onPress={() => settings.set({ ...settings.get(), language: lang() === 'en' ? 'pt' : 'en' })}>{lang() === 'en' ? 'Mudar para português' : 'Change to English'}</TextLink></Section>
    <Section><H2>{t`Privacidade`}</H2>
      {me.role === 'Owner' && <TextLink onPress={() => set.mutate(() => openFile(`/my/data?lang=${lang()}`, 'condomix.json'))}>{t`Descarregar os meus dados`}</TextLink>}
      <TextLink onPress={() => router.push({ pathname: '/page', params: { path: '/privacidade', title: t`Privacidade` } })}>{t`Como tratamos os dados pessoais`}</TextLink></Section>
    <Problem error={leave.error} /><Button busy={leave.isPending} onPress={ask}>{t`Sair`}</Button></>}</Loaded></Screen>
}
