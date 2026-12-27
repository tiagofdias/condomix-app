import { router } from 'expo-router'
import { StatusBar } from 'expo-status-bar'
import { useEffect, useRef, useState } from 'react'
import { ScrollView, View, KeyboardAvoidingView } from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, ApiError, forget } from '../api'
import { lang, t } from '../lang'
import { settings } from '../store'
import { Brand, Button, color, Field, H1, H2, Notice, P, Problem, Section, Small, Stack, TextLink, useSave, Wall } from '../ui'

export default function SignIn() {
  const { server } = settings.use()
  const [part, setPart] = useState<'enter' | 'server' | 'forgot'>('enter')
  const edge = useSafeAreaInsets()
  const client = useQueryClient()
  const demo = useQuery({ queryKey: ['demo', server], queryFn: () => api<boolean>('/demo') })
  return <KeyboardAvoidingView behavior="padding" style={{ flex: 1, backgroundColor: color.tile }}>
    <StatusBar style="light" /><View style={{ height: edge.top, backgroundColor: color.cobalt }} /><Wall />
    <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ gap: 20, padding: 20, paddingBottom: 32 + edge.bottom, width: '100%', maxWidth: 520, alignSelf: 'center' }}>
      <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' }}><Brand /><TextLink onPress={() => settings.set({ ...settings.get(), language: lang() === 'en' ? 'pt' : 'en' })}>{lang() === 'en' ? 'Português' : 'English'}</TextLink></View>
      {part === 'server' ? <Server done={() => setPart('enter')} /> : part === 'forgot' ? <Forgot done={() => setPart('enter')} /> : <>
        {demo.error && <><Problem error={demo.error} /><Button busy={demo.isFetching} onPress={() => { void demo.refetch(); void client.invalidateQueries({ queryKey: ['/account/me'] }) }}>{t`Tentar novamente`}</Button></>}
        {demo.data === true && <DemoStart key={server} />}
        <Enter demo={demo.data === true} forgot={() => setPart('forgot')} />
        <Section><P>{t`Ligado a ${server.replace('https://', '')}`}</P><TextLink onPress={() => setPart('server')}>{t`Mudar o endereço`}</TextLink>
          <Small>{t`É condómino? Peça um convite à sua administração.`}</Small><TextLink onPress={() => router.push({ pathname: '/page', params: { path: '/privacidade', title: t`Privacidade` } })}>{t`Privacidade`}</TextLink></Section></>}
    </ScrollView></KeyboardAvoidingView>
}

/** Making the copy takes seconds, so it starts while the visitor is still reading. */
function DemoStart() {
  const copy = useRef<Promise<{ key: string }>>(null)
  const prepare = () => { copy.current ??= api<{ key: string }>('/demo/prepare', {}); copy.current.catch(() => { copy.current = null }); return copy.current }
  useEffect(() => { prepare().catch(() => { /* The button tries again and says what is wrong. */ }) }, [])
  const start = useSave(async (asOwner: boolean) => {
    const enter = async () => api('/demo', { key: (await prepare()).key, asOwner })
    try { await enter() } catch (error) {
      if (!(error instanceof ApiError && error.status === 404)) throw error
      // Erased since then.
      copy.current = null
      await enter()
    }
  }, forget)
  return <Stack gap={16}><H1>{t`Experimente o Condomix`}</H1><P>{t`Recebe um exemplo só seu, com dois prédios e dados inventados. Pode mudar tudo: é apagado todas as noites.`}</P><P>{t`Não precisa de conta. Não escreva dados reais.`}</P>
    <Button primary busy={start.isPending} onPress={() => start.mutate(true)}>{t`Entrar como condómino`}</Button><Button busy={start.isPending} onPress={() => start.mutate(false)}>{t`Entrar como administração`}</Button>
    {start.isPending && <Small>{t`A preparar o seu exemplo. Demora alguns segundos.`}</Small>}<Problem error={start.error} /></Stack>
}

function Enter({ demo, forgot }: { demo: boolean; forgot: () => void }) {
  const [email, setEmail] = useState(''), [password, setPassword] = useState('')
  const enter = useSave(() => api('/auth/login', { email, password }), forget)
  const form = <><Field label={t`E-mail`} value={email} onChangeText={setEmail} autoComplete="email" keyboardType="email-address" autoCapitalize="none" autoCorrect={false} />
    <Field label={t`Palavra-passe`} value={password} onChangeText={setPassword} autoComplete="current-password" secureTextEntry autoCapitalize="none" onSubmitEditing={() => enter.mutate()} />
    <Problem error={enter.error} /><Button primary={!demo} busy={enter.isPending} disabled={!email.trim() || !password} onPress={() => enter.mutate()}>{t`Entrar`}</Button><TextLink onPress={forgot}>{t`Esqueci-me da palavra-passe`}</TextLink></>
  return demo ? <Section><H2>{t`Entrar com e-mail e palavra-passe`}</H2>{form}</Section> : <Stack gap={16}><H1>{t`Entrar`}</H1>{form}</Stack>
}

function Server({ done }: { done: () => void }) {
  const [address, setAddress] = useState(settings.get().server)
  const save = useSave(async () => {
    const typed = address.trim().replace(/\/+$/, '')
    const server = /^https?:\/\//.exec(typed) ? typed : `https://${typed}`
    if (!/^https?:\/\/[^\s/]+$/.test(server)) throw new ApiError(400, t`Escreva só o endereço, como condomix.exemplo.pt.`)
    const before = settings.get()
    settings.set({ ...before, server })
    try { if (typeof await api('/demo') !== 'boolean') throw new ApiError(502, t`Este endereço não é de um Condomix.`) } catch (error) {
      settings.set({ ...settings.get(), server: before.server })
      throw error
    }
    forget()
  }, done)
  return <Stack gap={16}><H1>{t`Endereço do Condomix`}</H1><P>{t`Cada administração tem o seu. É o mesmo que abre no navegador, e vem no convite.`}</P>
    <Field label={t`Endereço`} value={address} onChangeText={setAddress} keyboardType="url" autoCapitalize="none" autoCorrect={false} selectTextOnFocus />
    <Problem error={save.error} /><Button primary busy={save.isPending} onPress={() => save.mutate()}>{t`Guardar`}</Button><Button onPress={done}>{t`Voltar a entrar`}</Button></Stack>
}

function Forgot({ done }: { done: () => void }) {
  const [email, setEmail] = useState('')
  const send = useSave(() => api('/auth/forgot', { email }))
  return <Stack gap={16}><H1>{t`Recuperar a palavra-passe`}</H1>
    {send.isSuccess ? <Notice>{t`Se este e-mail tiver uma conta, vai receber um link dentro de alguns minutos. Veja também no lixo eletrónico.`}</Notice> : <><P>{t`Enviamos-lhe um link para escolher uma palavra-passe nova.`}</P>
      <Field label={t`E-mail`} value={email} onChangeText={setEmail} autoComplete="email" keyboardType="email-address" autoCapitalize="none" /><Problem error={send.error} /><Button primary busy={send.isPending} disabled={!email.trim()} onPress={() => send.mutate()}>{t`Enviar link`}</Button></>}
    <Button onPress={done}>{t`Voltar a entrar`}</Button></Stack>
}
