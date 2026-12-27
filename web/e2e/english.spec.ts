import { expect, test } from '@playwright/test'
import { newNif } from './nif'

test('the app works in English', async ({ page }) => {
  await page.goto('/registar')
  await page.getByRole('button', { name: 'English' }).click()
  await expect(page.getByRole('heading', { name: 'Register your company' })).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('lang', 'en-GB')
  await page.getByLabel('Company name').fill('Example Management')
  await page.getByLabel('Company tax number (NIF)').fill(newNif())
  await page.getByLabel('Your name').fill('Alice')
  await page.getByLabel('Email').fill(`english-${Date.now()}@exemplo.pt`)
  await page.getByLabel('Password').fill('one short sentence')
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByRole('heading', { name: 'Buildings' })).toBeVisible()

  await page.getByRole('button', { name: 'New building' }).click()
  const dialog = page.getByRole('dialog')
  for (const [label, value] of [['Name', 'Tile House'], ['Address', 'Rua Inventada 1'], ['Postcode', '1000-001'], ['Town', 'Lisboa'], ['Tax number (NIF) of the building', '111111111'], ['IBAN', 'PT50000201231234567890154']])
    await dialog.getByLabel(label, { exact: true }).fill(value)
  await dialog.getByRole('button', { name: 'Create building' }).click()
  // The server answers in the same language.
  await expect(dialog.getByRole('alert')).toHaveText('The tax number (NIF) of the building is not valid.')
  await dialog.getByLabel('Tax number (NIF) of the building').fill('501964843')
  await dialog.getByRole('button', { name: 'Create building' }).click()
  await expect(page.getByRole('heading', { name: 'Tile House' })).toBeVisible()

  // An English amount: the comma groups thousands.
  await page.getByRole('link', { name: 'Money', exact: true }).click()
  await page.getByRole('link', { name: 'Expenses', exact: true }).click()
  await page.getByRole('button', { name: 'New expense' }).click()
  await dialog.getByRole('button', { name: 'Add a new supplier' }).click()
  await dialog.getByLabel('Name').fill('Example Lifts')
  await dialog.getByRole('button', { name: 'Add supplier' }).click()
  await dialog.getByLabel('Type of expense').selectOption({ label: 'Maintenance and repairs' })
  await dialog.getByLabel('Description').fill('Lift repair')
  await dialog.getByLabel('Amount with VAT').fill('1,234.56')
  await dialog.getByRole('button', { name: 'Record expense' }).click()
  await expect(page.getByText('To pay: €1,234.56')).toBeVisible()

  await page.reload()
  await expect(page.getByRole('link', { name: 'People' })).toBeVisible()
  await page.getByRole('button', { name: 'Português' }).click()
  await expect(page.getByRole('link', { name: 'Pessoas' })).toBeVisible()
})
