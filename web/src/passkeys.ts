import { api, ApiError } from './api'
import { t } from './lang'

export const canUsePasskeys = 'PublicKeyCredential' in window && 'parseRequestOptionsFromJSON' in PublicKeyCredential

async function ask(run: () => Promise<Credential | null>): Promise<string> {
  try {
    const credential = await run()
    if (credential) return JSON.stringify(credential)
  } catch (error) {
    if ((error as Error).name === 'InvalidStateError') throw new ApiError(0, t`Este dispositivo já tem uma chave de acesso guardada.`)
  }
  throw new ApiError(0, t`A chave de acesso não foi usada. Tente novamente ou entre com a palavra-passe.`)
}

export async function signInWithPasskey() {
  const options = await api<PublicKeyCredentialRequestOptionsJSON>('/auth/passkey/options', {})
  const credential = await ask(() => navigator.credentials.get({ publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options) }))
  await api('/auth/passkey/login', { credential })
}

export async function addPasskey(name: string) {
  const options = await api<PublicKeyCredentialCreationOptionsJSON>('/account/passkeys/options', {})
  const credential = await ask(() => navigator.credentials.create({ publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options) }))
  await api('/account/passkeys', { credential, name })
}
