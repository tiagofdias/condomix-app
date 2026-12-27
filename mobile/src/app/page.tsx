import * as Print from 'expo-print'
import { Stack, useLocalSearchParams } from 'expo-router'
import { useEffect, useRef, useState } from 'react'
import { ActivityIndicator, BackHandler, Linking, View } from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import { WebView } from 'react-native-webview'
import { lang, t } from '../lang'
import { settings } from '../store'
import { Button, color, Notice, Problem, useSave } from '../ui'

/** Hides what the app already has around the page, and gives its print button to the phone. */
const FIT = `(() => {
  const style = document.createElement('style');
  style.textContent = '.top, .demo, .skip, .brand, a.noprint, button.plain.noprint { display: none !important; }';
  document.head.append(style);
  window.print = () => {
    const css = [...document.styleSheets].flatMap(s => [...s.cssRules]).map(r => r.cssText).join('\\n').replace(/url\\("?\\//g, m => m.replace('/', location.origin + '/'));
    window.ReactNativeWebView.postMessage('<!doctype html><html lang="' + document.documentElement.lang + '"><head><meta charset="utf-8"><style>' + css + '</style></head><body>' + document.getElementById('content').outerHTML + '</body></html>');
  };
})(); true;`

/** Receipts, notices, minutes and declarations are the same pages as in the web app, so the words of legal documents exist only once. */
export default function Page() {
  const params = useLocalSearchParams<{ path: string; title: string }>()
  // Another app can open this page through a link, and must not choose the site.
  const path = params.path?.startsWith('/') ? params.path : '/', title = params.title ?? ''
  const { server } = settings.use()
  const edge = useSafeAreaInsets()
  const view = useRef<WebView<object>>(null)
  const [back, setBack] = useState(false), [failed, setFailed] = useState(false)
  const print = useSave((html: string) => Print.printAsync({ html }))
  useEffect(() => { const press = BackHandler.addEventListener('hardwareBackPress', () => { if (back) view.current?.goBack(); return back }); return () => press.remove() }, [back])
  return <View style={{ flex: 1, backgroundColor: color.tile, paddingBottom: edge.bottom }}><Stack.Screen options={{ title }} /><Problem error={print.error} />
    {failed ? <View style={{ padding: 20, gap: 12 }}><Notice bad>{t`Sem ligação ao servidor. Verifique a internet e tente novamente.`}</Notice><Button onPress={() => setFailed(false)}>{t`Tentar novamente`}</Button></View>
      : <WebView<object> ref={view} source={{ uri: server + path }} sharedCookiesEnabled originWhitelist={['https://*', 'http://*']} style={{ backgroundColor: color.tile }}
        injectedJavaScriptBeforeContentLoaded={`localStorage.setItem('language', '${lang()}'); true;`} injectedJavaScript={FIT}
        onMessage={e => { if (`${e.nativeEvent.url}/`.startsWith(`${server}/`)) print.mutate(e.nativeEvent.data) }} onNavigationStateChange={s => setBack(s.canGoBack)} onError={() => setFailed(true)}
        onShouldStartLoadWithRequest={r => { if (r.url.startsWith(`${server}/`)) return true; void Linking.openURL(r.url); return false }}
        startInLoadingState renderLoading={() => <ActivityIndicator color={color.cobalt} style={{ position: 'absolute', alignSelf: 'center', top: 40 }} />} />}</View>
}
