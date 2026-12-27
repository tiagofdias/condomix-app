import { expect, test, type Page } from '@playwright/test'

const password = 'uma frase longa'

function newNif() {
  const digits = '5' + String(Date.now()).slice(-7)
  const rest = [...digits].reduce((sum, d, i) => sum + Number(d) * (9 - i), 0) % 11
  return digits + (rest < 2 ? 0 : 11 - rest)
}

async function addPasskeyDevice(page: Page) {
  const client = await page.context().newCDPSession(page)
  await client.send('WebAuthn.enable')
  await client.send('WebAuthn.addVirtualAuthenticator', { options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true } })
}

async function open(page: Page, group: string, tab: string) {
  await page.getByRole('navigation', { name: 'Áreas do condomínio' }).getByRole('link', { name: group }).click()
  await page.getByRole('navigation', { name: 'Condomínio', exact: true }).getByRole('link', { name: tab, exact: true }).click()
}

test('a company sets up a building, collects quotas and invites an owner', async ({ page, browser }) => {
  test.setTimeout(120_000)
  const errors: string[] = []
  page.on('console', m => { if (m.type() === 'error' && !m.text().includes('status of 4')) errors.push(m.text()) })
  page.on('pageerror', e => errors.push(e.message))
  const nif = newNif()
  const dialog = page.getByRole('dialog')

  await page.goto('/registar')
  await page.getByLabel('Nome da empresa').fill('Administração Teste')
  await page.getByLabel('NIF da empresa').fill(nif)
  await page.getByLabel('O seu nome').fill('Alice Teste')
  await page.getByLabel('E-mail').fill(`alice${nif}@exemplo.pt`)
  await page.getByLabel('Palavra-passe').fill(password)
  await page.getByRole('button', { name: 'Criar conta' }).click()
  await expect(page.getByText('Comece por adicionar o primeiro condomínio')).toBeVisible()

  await page.getByRole('button', { name: 'Novo condomínio' }).click()
  await dialog.getByLabel('Nome').fill('Edifício Teste')
  await dialog.getByLabel('Morada').fill('Rua Inventada 1')
  await dialog.getByLabel('Código postal').fill('4000-001')
  await dialog.getByLabel('Localidade').fill('Porto')
  await dialog.getByLabel('NIF do condomínio').fill('900000007')
  await dialog.getByLabel('IBAN').fill('PT50 0002 0123 1234 5678 9015 4')
  await dialog.getByRole('button', { name: 'Criar condomínio' }).click()

  for (const [label, permilage] of [['R/C', '400,5'], ['1.º', '599,5']]) {
    await page.getByRole('button', { name: 'Nova fração' }).click()
    await dialog.getByLabel('Identificação').fill(label)
    await dialog.getByLabel('Permilagem').fill(permilage)
    await dialog.getByRole('button', { name: 'Adicionar fração' }).click()
    await expect(page.getByRole('link', { name: label })).toBeVisible()
  }
  await expect(page.getByText('Permilagem: 1000 de 1000')).toBeVisible()

  for (const [label, name] of [['R/C', 'Bruno Teste'], ['1.º', 'Carla Teste']]) {
    await page.getByRole('row', { name: label }).getByRole('button', { name: 'Definir proprietário' }).click()
    await dialog.getByRole('button', { name: 'Adicionar pessoa nova' }).click()
    await dialog.getByLabel('Nome').fill(name)
    await dialog.getByLabel('E-mail').fill(`${name[0]}${nif}@exemplo.pt`)
    await dialog.getByRole('button', { name: 'Adicionar pessoa' }).click()
    await expect(dialog.getByLabel('Proprietário', { exact: true })).toContainText(name)
    await dialog.getByRole('button', { name: 'Guardar proprietário' }).click()
    await expect(page.getByRole('cell', { name })).toBeVisible()
  }

  await open(page, 'Dinheiro', 'Contas')
  await page.getByRole('button', { name: 'Aprovar orçamento' }).click()
  await dialog.getByLabel('Despesas previstas para 12 meses').fill('1.200,00')
  await dialog.getByRole('button', { name: 'Aprovar orçamento' }).click()
  await expect(page.getByRole('row', { name: /janeiro 1 200,00 €/ })).toBeVisible()

  await open(page, 'Dinheiro', 'Quotas')
  await page.getByRole('button', { name: 'Emitir quotas em falta' }).click()
  await expect(page.getByRole('status')).toContainText('emitida')

  // One transfer arrives with the unit's reference: 40,05 of quota plus 4,01 of reserve.
  await open(page, 'Prédio', 'Frações')
  const reference = await page.getByRole('row', { name: 'R/C' }).getByText(/^CDX/).innerText()
  const now = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Lisbon' }).format(new Date()).split('-').reverse().join('-')
  await open(page, 'Dinheiro', 'Banco')
  await page.getByLabel('Importar extrato').setInputFiles({ name: 'extrato.csv', mimeType: 'text/csv', buffer: Buffer.from(`Data;Descrição;Valor\n${now};TRF ${reference};44,06\n${now};Eletricidade;-20,00\n`, 'latin1') })
  await expect(page.getByText('Reconhecida pela referência.')).toBeVisible()
  await page.getByRole('button', { name: 'Registar pagamento' }).click()
  await expect(page.getByText('Não há entradas por associar.')).toBeVisible()
  await open(page, 'Dinheiro', 'Quotas')
  await expect(page.getByRole('row', { name: 'R/C' }).getByText('Paga: 44,06 € de 44,06 €')).toHaveCount(1)

  // An invoice is entered, paid in full, and shows up in the books by itself.
  await open(page, 'Dinheiro', 'Despesas')
  await page.getByRole('button', { name: 'Nova despesa' }).click()
  await dialog.getByRole('button', { name: 'Adicionar fornecedor novo' }).click()
  await dialog.getByLabel('Nome').fill('Limpezas Teste')
  await dialog.getByRole('button', { name: 'Adicionar fornecedor' }).click()
  await dialog.getByLabel('Tipo de despesa').selectOption({ label: 'Limpeza, higiene e conforto' })
  await dialog.getByLabel('Descrição').fill('Limpeza das escadas')
  await dialog.getByLabel('Valor com IVA').fill('30,50')
  await dialog.getByRole('button', { name: 'Registar despesa' }).click()
  await expect(page.getByRole('heading', { name: 'Por pagar: 30,50 €' })).toBeVisible()
  await page.getByRole('button', { name: 'Pagar', exact: true }).click()
  await dialog.getByRole('button', { name: 'Registar pagamento' }).click()
  await expect(page.getByText('Não há faturas por pagar.')).toBeVisible()

  await open(page, 'Dinheiro', 'Contabilidade')
  await page.getByRole('button', { name: 'Transferir entre contas' }).click()
  await dialog.getByLabel('Valor').fill('4,01')
  await dialog.getByRole('button', { name: 'Registar transferência' }).click()
  await page.getByRole('button', { name: '12 Conta à ordem' }).click()
  await expect(page.getByRole('row', { name: /Transferência entre contas/ })).toContainText('9,55 €')
  await page.getByRole('button', { name: 'Diário' }).click()
  const exported = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Exportar para Excel' }).click()
  expect((await exported).suggestedFilename()).toMatch(/^diario-\d{4}\.csv$/)
  await page.getByRole('link', { name: 'Relatório anual' }).click()
  await expect(page.getByRole('row', { name: /Limpeza, higiene e conforto/ })).toContainText('30,50 €')
  await expect(page.getByRole('row', { name: /Na conta do fundo/ })).toContainText('4,01 €')

  // A meeting that took place yesterday: notice, who came, votes, and closed minutes.
  const daysAgo = (n: number) => new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Lisbon' }).format(new Date(Date.now() - n * 86_400_000))
  await page.goto(page.url().replace(/\/relatorio.*/, '/assembleias'))
  await page.getByRole('button', { name: 'Marcar assembleia' }).click()
  await dialog.getByLabel('Data').fill(daysAgo(1))
  await dialog.getByLabel('Local').fill('Átrio do prédio')
  await dialog.getByRole('button', { name: 'Retirar ponto 3' }).click()
  await dialog.getByRole('button', { name: 'Retirar ponto 2' }).click()
  await dialog.getByRole('button', { name: 'Marcar assembleia' }).click()
  await expect(page.getByRole('heading', { name: /^Assembleia de/ })).toBeVisible()
  await page.getByRole('button', { name: 'Já enviei' }).click()
  await dialog.getByLabel('Enviada em').fill(daysAgo(20))
  await dialog.getByRole('button', { name: 'Registar envio' }).click()
  await page.getByLabel('Presença de R/C').selectOption('Present')
  await page.getByLabel('Presença de 1.º').selectOption('Represented')
  await page.getByLabel('Quem representa 1.º').fill('Bruno Teste')
  await page.getByRole('button', { name: 'Guardar presenças' }).click()
  await page.getByRole('button', { name: 'Registar', exact: true }).first().click()
  await dialog.getByRole('button', { name: 'Todos a favor' }).click()
  await dialog.getByLabel('O que foi discutido e decidido').fill('As contas foram explicadas.')
  await dialog.getByRole('button', { name: 'Guardar ponto' }).click()
  await expect(page.getByText('Aprovado: 999 votos a favor')).toBeVisible()
  await page.getByRole('button', { name: 'Fechar ata' }).click()
  await dialog.getByLabel('Quem presidiu à assembleia').fill('Alice Teste')
  await dialog.getByLabel('A ata foi lida e aprovada').check()
  await dialog.getByRole('button', { name: 'Fechar ata' }).click()
  await expect(page.getByText(/^Fechada em/)).toBeVisible()

  // The owner accepts the invite, adds a passkey, and signs in with it.
  await page.getByRole('link', { name: 'Pessoas' }).click()
  await page.getByRole('row', { name: 'Bruno' }).getByRole('button', { name: 'Convidar' }).click()
  // The window opens from a table row, and still has to sit in the middle.
  const box = (await dialog.boundingBox())!
  expect(Math.abs(box.x + box.width / 2 - page.viewportSize()!.width / 2)).toBeLessThan(12)
  await dialog.getByRole('button', { name: 'Criar convite' }).click()
  const invite = await dialog.getByLabel('Link do convite').inputValue()

  const phone = await (await browser.newContext({ viewport: { width: 390, height: 844 }, locale: 'pt-PT' })).newPage()
  await addPasskeyDevice(phone)
  await phone.goto(invite)
  await phone.getByLabel('Palavra-passe').fill(password)
  await phone.getByRole('button', { name: 'Entrar' }).click()
  await expect(phone.getByRole('heading', { name: 'R/C, Edifício Teste' })).toBeVisible()
  await expect(phone.getByText('1.º')).toHaveCount(0)
  await phone.getByRole('button', { name: 'Pedir declaração' }).click()
  await expect(phone.getByText(/A administração tem até/)).toBeVisible()
  await phone.getByRole('link', { name: 'Ver recibo 1' }).click()
  await expect(phone.getByRole('heading', { name: 'Recibo n.º 1' })).toBeVisible()
  await expect(phone.getByText('44,06 €')).toBeVisible()

  expect(await phone.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  await phone.getByRole('link', { name: 'Assembleias' }).click()
  await phone.getByRole('link', { name: 'Ata', exact: true }).click()
  await expect(phone.getByText('As contas foram explicadas.')).toBeVisible()
  expect(await phone.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  await phone.getByRole('link', { name: 'Conta', exact: true }).click()
  await phone.getByRole('button', { name: 'Adicionar chave de acesso' }).click()
  await phone.getByRole('dialog').getByLabel('Nome').fill('Telemóvel')
  await phone.getByRole('button', { name: 'Continuar' }).click()
  await expect(phone.getByRole('cell', { name: 'Telemóvel' })).toBeVisible()
  await phone.getByRole('button', { name: 'Sair' }).click()
  await phone.getByRole('button', { name: 'Entrar com chave de acesso' }).click()
  await expect(phone.getByRole('heading', { name: 'As minhas frações' })).toBeVisible()

  // Only the shared document reaches the owner.
  await page.goto('/condominios')
  await page.getByRole('link', { name: 'Edifício Teste' }).click()
  await open(page, 'Condóminos', 'Documentos')
  await page.getByRole('button', { name: 'Adicionar documento' }).click()
  await dialog.getByLabel('Ficheiro').setInputFiles({ name: 'regulamento.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF') })
  await dialog.getByLabel('Título').fill('Regulamento de teste')
  await dialog.getByLabel('Mostrar aos condóminos').check()
  await dialog.getByRole('button', { name: 'Adicionar documento' }).click()
  await expect(page.getByRole('cell', { name: 'Podem ver' })).toBeVisible()
  await phone.getByRole('link', { name: 'Documentos' }).click()
  const download = phone.waitForEvent('download')
  await phone.getByRole('link', { name: 'Regulamento de teste' }).click()
  expect((await download).suggestedFilename()).toBe('regulamento.pdf')

  await open(page, 'Prédio', 'Obras')
  await page.getByRole('button', { name: 'Nova obra' }).click()
  await dialog.getByLabel('Que obra é').fill('Pintura')
  await dialog.getByRole('button', { name: 'Guardar obra' }).click()
  await page.getByRole('button', { name: 'Adicionar orçamento' }).click()
  await dialog.getByLabel('Fornecedor').selectOption({ label: 'Limpezas Teste' })
  await dialog.getByLabel('Valor com IVA').fill('1.250,50')
  await dialog.getByRole('button', { name: 'Guardar orçamento' }).click()
  await expect(page.getByText('Faltam 2 orçamentos de outras empresas.')).toBeVisible()

  await open(page, 'Condóminos', 'Processos')
  await page.getByRole('button', { name: 'Novo processo' }).click()
  await dialog.getByLabel('Assunto').fill('Infiltração na cave')
  await dialog.getByRole('button', { name: 'Guardar processo' }).click()
  await expect(page.getByText('Avise os condóminos deste processo.')).toBeVisible()
  await page.getByRole('button', { name: 'Avisar condóminos' }).click()
  await expect(dialog.getByLabel('Texto do aviso')).toHaveValue(/Infiltração na cave/)
  await dialog.getByRole('button', { name: 'Registar aviso' }).click()
  await expect(page.getByText(/Próximo aviso até/)).toBeVisible()

  await phone.getByRole('link', { name: 'Ocorrências' }).click()
  await phone.getByRole('button', { name: 'Comunicar ocorrência' }).click()
  await phone.getByLabel('O que se passa').fill('Luz fundida')
  await phone.getByRole('dialog').getByRole('button', { name: 'Comunicar ocorrência' }).click()
  await expect(phone.getByText('Por responder')).toBeVisible()
  await open(page, 'Prédio', 'Ocorrências')
  await page.getByRole('button', { name: 'Responder' }).click()
  await dialog.getByLabel('Estado').selectOption('Solved')
  await dialog.getByLabel('Resposta').fill('Lâmpada trocada.')
  await dialog.getByRole('button', { name: 'Guardar resposta' }).click()
  await expect(page.getByText('Lâmpada trocada.')).toBeVisible()
  await phone.getByRole('link', { name: 'As minhas frações' }).click()
  await phone.getByRole('link', { name: 'Ocorrências' }).click()

  // The staff see the owner's request and answer it.
  await page.goto('/condominios')
  await page.getByRole('link', { name: 'Edifício Teste' }).click()
  await page.getByRole('link', { name: 'Ver pedido' }).click()
  await page.getByRole('button', { name: 'Emitir declaração' }).click()
  await page.getByRole('link', { name: 'Ver declaração' }).click()
  await expect(page.getByRole('heading', { name: 'Declaração de encargos e dívidas' })).toBeVisible()

  // A building with quotas is archived, not deleted, and comes back.
  await page.goto('/condominios')
  await page.getByRole('button', { name: 'Editar' }).click()
  await dialog.getByLabel('Nome').fill('Edifício Novo')
  await dialog.getByRole('button', { name: 'Guardar alterações' }).click()
  await page.getByRole('button', { name: 'Arquivar' }).click()
  await dialog.getByRole('button', { name: 'Arquivar condomínio' }).click()
  await expect(page.getByRole('heading', { name: 'Arquivados' })).toBeVisible()
  await page.getByRole('button', { name: 'Repor' }).click()
  await expect(page.getByRole('heading', { name: 'Arquivados' })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Edifício Novo' })).toBeVisible()
  expect(errors).toEqual([])
})
