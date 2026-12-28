import { expect, test } from '@playwright/test'

test.describe('DocuFlow AI End-to-End SaaS Workflows', () => {
  test('loads dashboard KPIs, navigates to documents table, and reviews an invoice extraction', async ({ page }) => {
    await page.goto('/')

    await expect(page.getByRole('heading', { name: /Operations Overview/i })).toBeVisible()
    await expect(page.getByText(/Total Documents/i)).toBeVisible()

    // Navigate to Documents list
    await page.getByRole('link', { name: /^Documents/i }).click()
    await expect(page.getByRole('heading', { name: 'Documents' })).toBeVisible()

    // Open first seeded demo document in Split-Screen Review
    await page.getByRole('button', { name: /Review/i }).first().click()
    await expect(page.getByText(/Extracted Invoice Fields/i)).toBeVisible()
    await expect(page.getByLabel('Invoice Number')).toBeVisible()
    await expect(page.getByRole('button', { name: /Export JSON/i })).toBeVisible()
    await expect(page.getByRole('button', { name: /Export CSV/i })).toBeVisible()
  })

  test('navigates to AI Analytics and displays measured ground-truth benchmark results', async ({ page }) => {
    await page.goto('/analytics')
    await expect(page.getByRole('heading', { name: /AI Analytics/i })).toBeVisible()
    await expect(page.getByText(/API Processing Success Rate/i)).toBeVisible()
  })
})
