import { MutationCache, QueryCache, QueryClient, QueryClientProvider, focusManager } from '@tanstack/react-query'
import * as LocalAuthentication from 'expo-local-authentication'
import * as Notifications from 'expo-notifications'
import { router, Stack } from 'expo-router'
import { StatusBar } from 'expo-status-bar'
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { AppState, View } from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import { ApiError } from '../api'
import { lang, t } from '../lang'
import { checkNews } from '../news'
import { settings } from '../store'
import { Brand, Button, color, first, font, Loaded, useMe } from '../ui'

// A session that ended anywhere in the app shows the sign-in page.
const ended = (error: Error) => { if (error instanceof ApiError && error.status === 401) void client.invalidateQueries({ queryKey: ['/account/me'] }) }
const client: QueryClient = new QueryClient({ queryCache: new QueryCache({ onError: ended }), mutationCache: new MutationCache({ onError: ended }), defaultOptions: { queries: { staleTime: 10_000, networkMode: 'always', retry: (count, error) => count < 1 && error instanceof ApiError && error.status >= 500 }, mutations: { networkMode: 'always' } } })

Notifications.setNotificationHandler({ handleNotification: async () => ({ shouldShowBanner: true, shouldShowList: true, shouldPlaySound: false, shouldSetBadge: false }) })

const LOCK_AFTER = 60_000
/** Asks for the fingerprint, face or PIN of the phone, when the person turned that on. */
function Lock({ children }: { children: ReactNode }) {
  const { lock } = settings.use()
  const [open, setOpen] = useState(false)
  const ask = useCallback(async () => { if ((await LocalAuthentication.authenticateAsync({ promptMessage: t`Abrir o Condomix` })).success) setOpen(true) }, [])
  useEffect(() => {
    let left = 0
    const watch = AppState.addEventListener('change', state => {
      focusManager.setFocused(state === 'active')
      if (state === 'background') left = Date.now()
      // Taking a photo also leaves the app, so a short time away does not lock it.
      else if (state === 'active' && left && Date.now() - left > LOCK_AFTER) { left = 0; setOpen(false) }
    })
    return () => watch.remove()
  }, [])
  // Someone who turns it on is already inside.
  useEffect(() => { if (!lock) setOpen(true) }, [lock])
  useEffect(() => { if (lock && !open) void ask() }, [lock, open, ask])
  const closed = lock && !open
  // The pages stay as they were, so a text being written is not lost.
  return <View style={{ flex: 1 }}>{children}{closed && <View accessibilityViewIsModal style={{ position: 'absolute', inset: 0, backgroundColor: color.tile, justifyContent: 'center', gap: 24, padding: 32 }}><Brand /><Button primary onPress={ask}>{t`Desbloquear`}</Button></View>}</View>
}

function Pages() {
  const me = useMe()
  const edge = useSafeAreaInsets()
  const [role, id] = [me.data?.role, me.data?.id]
  const settled = me.data !== undefined || !!me.error, last = useRef<string | null>(null)
  // Signing in, signing out and changing account each start at the first page of the new account.
  useEffect(() => {
    if (!settled) return
    const now = `${role ?? ''} ${id ?? ''}`
    if (last.current !== null && last.current !== now) router.replace(first(role))
    last.current = now
  }, [settled, role, id])
  const pressed = Notifications.useLastNotificationResponse()
  useEffect(() => {
    const url = pressed?.notification.request.content.data?.url
    if (!role || typeof url !== 'string') return
    router.push(url as '/')
    Notifications.clearLastNotificationResponse()
  }, [pressed, role])
  // What the person sees in the app does not come again as a notice.
  useEffect(() => { if (id && settings.get().news) checkNews(true).catch(() => { /* Without a connection there is nothing new. */ }) }, [id])
  // Someone signed in has a saved copy. Without one, the sign-in page says what is wrong and lets the address change.
  if (me.data === undefined && !me.error) return <View style={{ flex: 1, justifyContent: 'center', gap: 24, padding: 32, paddingTop: edge.top, backgroundColor: color.tile }}><Brand /><Loaded query={me}>{() => null}</Loaded></View>
  return <Stack screenOptions={{ headerTintColor: color.cobalt, headerStyle: { backgroundColor: color.tile }, headerShadowVisible: false, headerTitleStyle: { fontFamily: font.bold, fontSize: 18 }, contentStyle: { backgroundColor: color.tile } }}>
    <Stack.Screen name="index" options={{ headerShown: false }} />
    <Stack.Protected guard={!role}><Stack.Screen name="sign-in" options={{ headerShown: false }} /></Stack.Protected>
    <Stack.Protected guard={role === 'Owner'}><Stack.Screen name="owner" options={{ headerShown: false }} /><Stack.Screen name="unit/[id]" options={{ title: '' }} /><Stack.Screen name="assembly/[id]" options={{ title: t`Assembleia` }} /></Stack.Protected>
    <Stack.Protected guard={role === 'Admin' || role === 'Staff'}><Stack.Screen name="staff" options={{ headerShown: false }} /><Stack.Screen name="building/[id]" options={{ title: '' }} /><Stack.Screen name="done" options={{ title: t`Registar como feita` }} /></Stack.Protected>
    <Stack.Protected guard={!!role}><Stack.Screen name="report" options={{ title: t`Comunicar ocorrência` }} /></Stack.Protected>
    <Stack.Screen name="page" options={{ title: '' }} />
  </Stack>
}

export default function Root() {
  settings.use()
  return <QueryClientProvider client={client}><StatusBar style="dark" /><Lock><Pages key={lang()} /></Lock></QueryClientProvider>
}
