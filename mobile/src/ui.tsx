import { StatusBar } from 'expo-status-bar'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type ComponentRef, type ReactNode } from 'react'
import { ActivityIndicator, KeyboardAvoidingView, Pressable, RefreshControl, ScrollView, StyleSheet, Text, TextInput, View, type StyleProp, type TextInputProps, type TextProps, type ViewStyle } from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import Svg, { Circle, G, Path, Rect } from 'react-native-svg'
import type { Me, Role } from '../../web/src/api'
import { api, ApiError, forget, read, useOfflineSince } from './api'
import { locale, t } from './lang'

/** The colours of the web app. */
export const color = { cobalt: '#1F3A93', deep: '#162970', tile: '#FBFCFE', ochre: '#D9A227', brick: '#B3382C', ink: '#16213E', pale: '#E6ECF7', grout: '#C4CFE6', quiet: '#53607F', rose: '#FBEAE7' }
export const font = { normal: 'HankenGrotesk_400Regular', strong: 'HankenGrotesk_600SemiBold', bold: 'HankenGrotesk_700Bold' }

export const useApi = <T,>(path: string) => useQuery({ queryKey: [path], queryFn: () => read<T>(path) })
/** Null means signed out. */
export const useMe = () => useQuery({ queryKey: ['/account/me'], queryFn: () => read<Me>('/account/me').catch(error => { if (error instanceof ApiError && error.status === 401) { forget(); return null }; throw error }) })

/** The first page of each kind of account. */
export const first = (role?: Role) => !role ? '/sign-in' : role === 'Owner' ? '/owner' : '/staff'

/** Runs a change and then refreshes everything on screen. */
export function useSave<T = void, R = unknown>(run: (input: T) => Promise<R>, done?: (result: R) => void) {
  const client = useQueryClient()
  return useMutation({ mutationFn: run, onSuccess: async result => {
    await client.cancelQueries()
    // The change is made, so the person does not wait for the rest.
    void client.invalidateQueries()
    done?.(result)
  } })
}
export const usePost = (path: string, done?: () => void) => useSave((body: unknown) => api(path, body ?? {}), done)

/* Text */

const text = StyleSheet.create({
  body: { fontFamily: font.normal, fontSize: 16, lineHeight: 24, color: color.ink },
  h1: { fontFamily: font.bold, fontSize: 30, lineHeight: 34, letterSpacing: -0.6, color: color.ink },
  h2: { fontFamily: font.bold, fontSize: 20, lineHeight: 26, letterSpacing: -0.2, color: color.ink },
  h3: { fontFamily: font.bold, fontSize: 16, lineHeight: 24, color: color.ink },
  small: { fontFamily: font.normal, fontSize: 14, lineHeight: 20, color: color.quiet },
})
export const P = ({ style, ...rest }: TextProps) => <Text {...rest} style={[text.body, style]} />
export const H1 = ({ style, ...rest }: TextProps) => <Text accessibilityRole="header" {...rest} style={[text.h1, style]} />
export const H2 = ({ style, ...rest }: TextProps) => <Text accessibilityRole="header" {...rest} style={[text.h2, style]} />
export const H3 = ({ style, ...rest }: TextProps) => <Text accessibilityRole="header" {...rest} style={[text.h3, style]} />
export const Small = ({ style, ...rest }: TextProps) => <Text {...rest} style={[text.small, style]} />
export const Strong = ({ style, ...rest }: TextProps) => <Text {...rest} style={[{ fontFamily: font.bold }, style]} />

/* Layout */

export const Stack = ({ gap = 12, style, children }: { gap?: number; style?: StyleProp<ViewStyle>; children: ReactNode }) => <View style={[{ gap }, style]}>{children}</View>
export const Section = ({ children }: { children: ReactNode }) => <View style={{ gap: 12, paddingTop: 20, borderTopWidth: 1, borderTopColor: color.grout }}>{children}</View>

/** A page. Tabs have no bar above them, so they start below the clock of the phone. */
export function Screen({ tab, children }: { tab?: boolean; children: ReactNode }) {
  const client = useQueryClient()
  const [pulling, setPulling] = useState(false)
  const edge = useSafeAreaInsets()
  const offline = useOfflineSince()
  return <KeyboardAvoidingView behavior="padding" keyboardVerticalOffset={tab ? 0 : 56 + edge.top} style={{ flex: 1, backgroundColor: color.tile }}>
    {offline !== null && tab && <StatusBar style="light" />}
    {offline !== null && <View accessibilityLiveRegion="polite" style={{ backgroundColor: color.ink, paddingHorizontal: 20, paddingBottom: 10, paddingTop: tab ? edge.top + 10 : 10 }}>
      <P style={{ color: color.tile, fontSize: 14, lineHeight: 20 }}>{t`Sem ligação. Está a ver o que foi guardado em ${new Date(offline).toLocaleString(locale(), { day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit' })}.`}</P></View>}
    <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ gap: 20, padding: 20, paddingTop: tab && offline === null ? edge.top + 20 : 20, paddingBottom: 32 + (tab ? 0 : edge.bottom), width: '100%', maxWidth: 720, alignSelf: 'center' }}
      refreshControl={<RefreshControl refreshing={pulling} colors={[color.cobalt]} progressViewOffset={tab ? edge.top : 0} onRefresh={async () => { setPulling(true); await client.refetchQueries({ type: 'active' }); setPulling(false) }} />}>
      {children}
    </ScrollView>
  </KeyboardAvoidingView>
}

export function Loaded<T>({ query, children }: { query: { data?: T; error: Error | null; refetch: () => unknown }; children: (data: T) => ReactNode }) {
  if (query.data !== undefined) return <>{children(query.data)}</>
  if (query.error) return <Stack><Notice bad>{query.error.message}</Notice><Button onPress={() => query.refetch()}>{t`Tentar novamente`}</Button></Stack>
  return <ActivityIndicator color={color.cobalt} accessibilityLabel={t`A carregar…`} style={{ alignSelf: 'flex-start' }} />
}

export const Notice = ({ bad, children }: { bad?: boolean; children: ReactNode }) => <View accessibilityLiveRegion="polite" style={{ backgroundColor: bad ? color.rose : color.pale, padding: 14, gap: 6, borderRadius: 2 }}>
  {typeof children === 'string' ? <P style={bad && { color: color.brick }}>{children}</P> : children}</View>
export const Problem = ({ error }: { error: Error | null }) => error && <Notice bad>{error.message}</Notice>

export function Button({ primary, busy, disabled, onPress, children }: { primary?: boolean; busy?: boolean; disabled?: boolean; onPress: () => void; children: string }) {
  const off = busy || disabled
  return <Pressable accessibilityRole="button" accessibilityState={{ disabled: off, busy }} disabled={off} onPress={onPress} android_ripple={{ color: primary ? color.deep : color.pale }}
    style={{ minHeight: 48, justifyContent: 'center', alignItems: 'center', paddingHorizontal: 18, paddingVertical: 10, borderRadius: 2, borderWidth: 1, borderColor: color.cobalt, backgroundColor: primary ? color.cobalt : color.tile, opacity: off ? 0.55 : 1 }}>
    <Text style={{ fontFamily: font.strong, fontSize: 16, textAlign: 'center', color: primary ? color.tile : color.cobalt }}>{children}</Text></Pressable>
}
export const TextLink = ({ onPress, children }: { onPress: () => void; children: string }) => <Pressable accessibilityRole="link" onPress={onPress} hitSlop={10} style={{ alignSelf: 'flex-start', minHeight: 32, justifyContent: 'center' }}>
  <Text style={[text.body, { color: color.cobalt, textDecorationLine: 'underline' }]}>{children}</Text></Pressable>

/** One line of a list. With onPress it opens something. */
export function Row({ title, detail, value, alert, struck, onPress }: { title: string; detail?: string; value?: string; alert?: boolean; struck?: boolean; onPress?: () => void }) {
  return <Pressable disabled={!onPress} accessibilityRole={onPress ? 'button' : undefined} onPress={onPress} android_ripple={{ color: color.pale }} style={{ flexDirection: 'row', gap: 16, alignItems: 'center', paddingVertical: 12, minHeight: 52, borderBottomWidth: 1, borderBottomColor: color.pale }}>
    <View style={{ flex: 1 }}><P style={[onPress && { color: color.cobalt, fontFamily: font.strong }, struck && { textDecorationLine: 'line-through', color: color.quiet }]}>{title}</P>{!!detail && <Small style={alert && { color: color.brick }}>{detail}</Small>}</View>
    {!!value && <P style={[{ fontVariant: ['tabular-nums'], textAlign: 'right' }, struck && { textDecorationLine: 'line-through', color: color.quiet }]}>{value}</P>}
  </Pressable>
}

/* Forms */

export function Field({ label, hint, multiline, ...input }: { label: string; hint?: string } & TextInputProps) {
  const [focused, setFocused] = useState(false)
  const box = useRef<ComponentRef<typeof TextInput>>(null)
  return <View style={{ gap: 6 }}><Text style={{ fontFamily: font.strong, fontSize: 15, color: color.ink }} onPress={() => box.current?.focus()}>{label}</Text>
    <TextInput ref={box} accessibilityLabel={label} accessibilityHint={hint} multiline={multiline} placeholderTextColor={color.quiet} onFocus={() => setFocused(true)} onBlur={() => setFocused(false)} {...input}
      style={{ fontFamily: font.normal, fontSize: 16, color: color.ink, backgroundColor: '#fff', borderWidth: focused ? 2 : 1, borderColor: focused ? color.cobalt : color.grout, borderRadius: 2, paddingHorizontal: focused ? 11 : 12, paddingVertical: 10, minHeight: multiline ? 112 : 48, textAlignVertical: multiline ? 'top' : 'center' }} />
    {hint && <Small>{hint}</Small>}</View>
}

/** A few options side by side, one of them chosen. */
export function Choice<K extends string>({ label, options, value, onChange }: { label: string; options: [K, string][]; value: K; onChange: (value: K) => void }) {
  return <View accessibilityRole="radiogroup" accessibilityLabel={label} style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 8 }}>
    {options.map(([key, name]) => { const on = key === value
      return <Pressable key={key} accessibilityRole="radio" accessibilityState={{ checked: on }} onPress={() => onChange(key)} style={{ minHeight: 44, justifyContent: 'center', paddingHorizontal: 14, borderRadius: 2, backgroundColor: on ? color.cobalt : color.pale }}>
        <Text style={{ fontFamily: font.strong, fontSize: 15, color: on ? color.tile : color.ink }}>{name}</Text></Pressable> })}</View>
}

/* The tiles */

export type TileStatus = 'none' | 'open' | 'paid' | 'partial' | 'late'
const Motif = () => <><Path d="M20 20C12 18 9 14 9 9c5 0 9 3 11 11Z" /><Path d="M20 20c2-8 6-11 11-11 0 5-3 9-11 11Z" /><Path d="M20 20c8 2 11 6 11 11-5 0-9-3-11-11Z" /><Path d="M20 20c-2 8-6 11-11 11 0-5 3-9 11-11Z" /></>
/** Each state also has its own drawing, so it can be read without telling the colours apart. */
export const Tile = ({ status }: { status: TileStatus }) => <Svg viewBox="0 0 40 40" width="100%" height="100%">
  <Rect width="40" height="40" fill={status === 'paid' ? color.cobalt : status === 'late' ? color.brick : status === 'none' ? color.tile : color.pale} stroke={color.grout} strokeWidth={status === 'none' ? 1 : 0} />
  {status === 'paid' && <><G fill={color.tile}><Motif /></G><Circle cx="20" cy="20" r="3" fill={color.ochre} /></>}
  {status === 'partial' && <Path d="M0 40V0L40 40Z" fill={color.cobalt} />}
  {status === 'late' && <Path d="M23 0l-6 13 8 7-9 9 4 11" fill="none" stroke={color.tile} strokeWidth="2" />}
  {status === 'open' && <Circle cx="20" cy="20" r="4" fill={color.cobalt} />}
</Svg>
export const Brand = () => <View style={{ flexDirection: 'row', gap: 10, alignItems: 'center' }}><Svg width={32} height={32} viewBox="0 0 40 40"><Rect width="40" height="40" fill={color.cobalt} /><G fill={color.tile}><Motif /></G><Circle cx="20" cy="20" r="3" fill={color.ochre} /></Svg>
  <Text style={{ fontFamily: font.bold, fontSize: 20, color: color.ink }}>Condomix</Text></View>
/** The wall of the sign-in page. */
export const Wall = () => <View aria-hidden style={{ flexDirection: 'row', height: 88, overflow: 'hidden', backgroundColor: color.cobalt }}>{Array.from({ length: 12 }, (_, i) => <View key={i} style={{ width: 88, height: 88 }}><Svg viewBox="0 0 40 40" width="100%" height="100%">
  <Rect width="40" height="40" fill={color.cobalt} /><G fill={color.tile}><Motif /></G><Circle cx="20" cy="20" r="3" fill={color.ochre} />
  <G fill="none" stroke={color.tile} strokeWidth="1.4"><Circle r="8" /><Circle cx="40" r="8" /><Circle cy="40" r="8" /><Circle cx="40" cy="40" r="8" /></G></Svg></View>)}</View>
