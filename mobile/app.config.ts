import type { ExpoConfig } from 'expo/config'

const font = (name: string) => `./node_modules/@expo-google-fonts/hanken-grotesk/${name}/HankenGrotesk_${name}.ttf`

const config: ExpoConfig = {
  name: 'Condomix', slug: 'condomix', scheme: 'condomix', version: '1.0.0',
  orientation: 'default', userInterfaceStyle: 'light', icon: './assets/icon.png',
  android: {
    package: 'pt.condomix.app', versionCode: 1, allowBackup: false,
    adaptiveIcon: { backgroundColor: '#1F3A93', foregroundImage: './assets/foreground.png', monochromeImage: './assets/mono.png' },
    blockedPermissions: ['android.permission.RECORD_AUDIO', 'android.permission.READ_EXTERNAL_STORAGE', 'android.permission.WRITE_EXTERNAL_STORAGE', 'android.permission.SYSTEM_ALERT_WINDOW'],
  },
  plugins: [
    'expo-router',
    'expo-background-task',
    ['expo-font', { fonts: ['400Regular', '600SemiBold', '700Bold'].map(font) }],
    ['expo-splash-screen', { image: './assets/splash.png', imageWidth: 160, backgroundColor: '#FBFCFE' }],
    ['expo-notifications', { icon: './assets/notification.png', color: '#1F3A93' }],
    ['expo-image-picker', { microphonePermission: false }],
    // Without encryption only in a test build, to reach a server on the same computer.
    ['expo-build-properties', { android: { usesCleartextTraffic: process.env.CONDOMIX_TEST === '1', buildArchs: process.env.CONDOMIX_TEST === '1' ? ['x86_64'] : ['arm64-v8a', 'armeabi-v7a'] } }],
  ],
}
export default config
