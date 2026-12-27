import { Tabs } from 'expo-router'
import Svg, { Path } from 'react-native-svg'
import { color, font } from './ui'

const icons = {
  home: 'M4 11 12 4l8 7v9h-5v-6H9v6H4Z', people: 'M4 19c0-3 2-5 5-5s5 2 5 5M9 11a3 3 0 1 0 0-6 3 3 0 0 0 0 6M15 14c3 0 5 2 5 5M15 5a3 3 0 0 1 0 6',
  tool: 'M12 4 21 20H3ZM12 10v4M12 17v.5', paper: 'M6 3h8l4 4v14H6ZM9 12h6M9 16h6', person: 'M5 20c0-4 3-6 7-6s7 2 7 6M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8', building: 'M5 21V4h14v17M9 8h2M13 8h2M9 12h2M13 12h2M10 21v-5h4v5M3 21h18',
}
export function TabBar({ tabs }: { tabs: [name: string, title: string, icon: keyof typeof icons][] }) {
  return <Tabs screenOptions={{ headerShown: false, tabBarActiveTintColor: color.cobalt, tabBarInactiveTintColor: color.quiet, tabBarStyle: { backgroundColor: color.tile, borderTopColor: color.grout }, tabBarLabelStyle: { fontFamily: font.strong, fontSize: 12 }, sceneStyle: { backgroundColor: color.tile } }}>
    {tabs.map(([name, title, icon]) => <Tabs.Screen key={name} name={name} options={{ title, tabBarIcon: ({ color, size }) => <Svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke={color} strokeWidth={1.8} strokeLinejoin="round" strokeLinecap="round"><Path d={icons[icon]} /></Svg> }} />)}
  </Tabs>
}
