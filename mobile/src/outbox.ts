import { File } from 'expo-file-system'
import { ImageManipulator, SaveFormat } from 'expo-image-manipulator'
import * as ImagePicker from 'expo-image-picker'
import { api, ApiError } from './api'
import { t } from './lang'
import { folder, outbox, type Draft } from './store'

/** A photo in a size that is quick to send and still shows the problem. Null when the person gave up. */
export async function photo(camera: boolean): Promise<string | null> {
  if (camera && !(await ImagePicker.requestCameraPermissionsAsync()).granted) throw new ApiError(0, t`Para tirar fotografias, autorize a câmara nas definições do telemóvel.`)
  const options: ImagePicker.ImagePickerOptions = { mediaTypes: 'images', quality: 1 }
  const picked = camera ? await ImagePicker.launchCameraAsync(options) : await ImagePicker.launchImageLibraryAsync(options)
  if (picked.canceled) return null
  const { uri, width, height } = picked.assets[0]
  const image = ImageManipulator.manipulate(uri)
  if (Math.max(width, height) > 1600) image.resize(width > height ? { width: 1600 } : { height: 1600 })
  return (await (await image.renderAsync()).saveAsync({ format: SaveFormat.JPEG, compress: 0.6 })).uri
}

async function deliver({ path, fields, photo }: Draft) {
  const form = new FormData()
  for (const [name, value] of Object.entries(fields)) form.append(name, value)
  if (photo) form.append('file', new File(photo) as unknown as Blob)
  await api(path, form)
}

/** Sends it now or, without a connection, keeps it on the phone. */
export async function send(draft: Omit<Draft, 'id'>): Promise<'sent' | 'kept'> {
  const item = { ...draft, id: `${Date.now()}` }
  try { await deliver(item); return 'sent' } catch (error) {
    if (!(error instanceof ApiError && error.status === 0)) throw error
    if (item.photo) {
      // The phone can clean the place where new photos are.
      folder.create({ intermediates: true, idempotent: true })
      const kept = new File(folder, `${item.id}.jpg`)
      await new File(item.photo).copy(kept)
      item.photo = kept.uri
    }
    outbox.set([...outbox.get(), item])
    return 'kept'
  }
}

export function discard(item: Draft) {
  outbox.set(outbox.get().filter(d => d.id !== item.id))
  if (item.photo) { const file = new File(item.photo); if (file.exists) file.delete() }
}
export async function sendKept(item: Draft) { await deliver(item); discard(item) }
