import { Redirect } from 'expo-router'
import { first, useMe } from '../ui'

export default function Index() {
  return <Redirect href={first(useMe().data?.role)} />
}
