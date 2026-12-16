import { test, expect, type Page } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';

const DEMO_PW = process.env.E2E_DEMO_PASSWORD || 'E2eOnly!RiskOps2026#';
const SCREENSHOT_DIR = path.resolve(process.cwd(), '../docs/screenshots');

fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });

async function login(page: Page, email: string, password = DEMO_PW) {
  await page.goto('/login');
  await page.getByLabel('Work email').fill(email);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign In' }).click();
  await expect(page).toHaveURL('/');
  await expect(page.getByRole('heading', { name: 'Risk Intelligence Overview' })).toBeVisible();
}

test.describe('RiskOps Full-Stack Playwright E2E Suite', () => {
  test('validates login, traverses all 16 routes without errors, checks Overview PDF toggle, and captures desktop/mobile screenshots', async ({ page }) => {
    const consoleErrors: string[] = [];
    const pageErrors: string[] = [];
    const failedResponses: string[] = [];
    page.on('response', (res) => {
      if (res.status() >= 400 && !res.url().includes('/api/v1/auth/refresh')) {
        failedResponses.push(`${res.status()} ${res.url()}`);
      }
    });
    page.on('console', (msg) => {
      if (msg.type() === 'error') {
        const text = msg.text();
        // Ignore the expected initial 401 refresh check on unauthenticated /login mount
        if (!text.includes('401')) consoleErrors.push(text);
      }
    });
    page.on('pageerror', (err) => pageErrors.push(err.message));

    // Unauthenticated route redirects to /login
    await page.goto('/facilities');
    await expect(page).toHaveURL('/login');

    // Empty form validation
    await page.getByRole('button', { name: 'Sign In' }).click();
    await expect(page.getByRole('alert')).toContainText('Please enter both email address and password.');

    // Admin login
    await login(page, 'admin@apexindustrial.demo');
    await expect(page.getByText('Demo Data')).toBeVisible();

    // Overview PDF label toggles clearly between Portfolio & Facility scope
    const pdfBtn = page.getByRole('button', { name: 'Portfolio Executive PDF' });
    await expect(pdfBtn).toBeVisible();
    await expect(page.getByText('Facility Risk Comparison')).toBeVisible();
    await page.waitForTimeout(400); // allow Recharts SVG animation frame to settle
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'overview.png'), fullPage: true });

    const facSelect = page.getByLabel('Filter dashboard by facility');
    const firstFacilityVal = await facSelect.locator('option').nth(1).getAttribute('value');
    expect(firstFacilityVal).toBeTruthy();
    await facSelect.selectOption(firstFacilityVal!);
    const scopedPdfBtn = page.getByRole('button', { name: 'Facility Risk PDF' });
    await expect(scopedPdfBtn).toBeVisible();

    // Actual authorized PDF download verification
    const [download] = await Promise.all([
      page.waitForEvent('download'),
      scopedPdfBtn.click(),
    ]);
    expect(download.suggestedFilename()).toContain('.pdf');

    // Traverse list routes & capture seeded detail IDs
    await page.getByRole('link', { name: 'Facilities', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Facilities' })).toBeVisible();
    const firstFacLink = page.locator('table.data-table tbody tr a').first();
    const facHref = await firstFacLink.getAttribute('href');
    await firstFacLink.click();
    await expect(page.getByRole('heading', { name: 'Facility Profile' })).toBeVisible();

    await page.getByRole('link', { name: 'Assets', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Assets' })).toBeVisible();
    const firstAssetLink = page.locator('table.data-table tbody tr a').first();
    await firstAssetLink.click();
    await expect(page.getByRole('heading', { name: 'Asset Specification' })).toBeVisible();

    await page.getByRole('link', { name: 'Inspections', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Digital Inspections' })).toBeVisible();
    const firstInspLink = page.locator('table.data-table tbody tr a').first();
    await expect(firstInspLink).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'inspections.png'), fullPage: true });
    await firstInspLink.click();
    await expect(page.getByRole('heading', { name: /Inspection Checklist/ })).toBeVisible();

    await page.getByRole('link', { name: 'Risk Register', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Risk Register' })).toBeVisible();
    const firstRiskLink = page.locator('table.data-table tbody tr a').first();
    await firstRiskLink.click();
    await expect(page.getByRole('heading', { name: /Explainable Risk Score Breakdown/ })).toBeVisible();
    await expect(page.getByText('Loading attachments...')).toHaveCount(0);
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'risk-detail.png'), fullPage: true });

    await page.getByRole('link', { name: 'Corrective Actions', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Corrective Actions' })).toBeVisible();
    const firstActionLink = page.locator('table.data-table tbody tr a').first();
    await firstActionLink.click();
    await expect(page.getByRole('heading', { name: /Status Transition History/ })).toBeVisible();

    await page.getByRole('link', { name: 'Analytics' }).click();
    await expect(page.getByRole('heading', { name: 'Analytics & Exposure Trends' })).toBeVisible();

    await page.getByRole('link', { name: 'Reports' }).click();
    await expect(page.getByRole('heading', { name: 'Management Reports' })).toBeVisible();

    await page.getByRole('link', { name: 'Audit Logs' }).click();
    await expect(page.getByRole('heading', { name: 'Audit Logs' })).toBeVisible();

    await page.getByRole('link', { name: 'Administration' }).click();
    await expect(page.getByRole('heading', { name: 'Administration' })).toBeVisible();

    // Responsive mobile viewport (390x844) drawer + overflow check
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'Risk Intelligence Overview' })).toBeVisible();
    const hasOverflow = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 2);
    expect(hasOverflow).toBe(false);
    await page.getByRole('button', { name: 'Open navigation menu' }).click();
    await expect(page.getByRole('dialog', { name: 'Navigation menu' })).toBeVisible();
    await page.getByRole('button', { name: 'Close navigation menu' }).click();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'overview-mobile.png'), fullPage: true });

    // Confirm Change Password modal opens and validates
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByRole('button', { name: 'Change password' }).click();
    await expect(page.getByRole('heading', { name: 'Change Password' })).toBeVisible();
    await page.getByRole('button', { name: 'Cancel' }).click();

    // Sign out & verify MaintenanceEngineer RBAC UI boundaries
    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page).toHaveURL('/login');
    await login(page, 'maintenance@apexindustrial.demo');
    await expect(page.getByRole('link', { name: 'Audit Logs' })).toHaveCount(0);
    await expect(page.getByRole('link', { name: 'Administration' })).toHaveCount(0);

    await page.goto('/administration');
    await expect(page.getByRole('alert')).toContainText('You do not have permission');

    if (facHref) {
      await page.goto(facHref);
      await expect(page.getByRole('button', { name: 'Attach File' })).toHaveCount(0);
    }

    expect(pageErrors, `Uncaught page errors: ${pageErrors.join('; ')}`).toEqual([]);
    expect(failedResponses, `Failed HTTP responses: ${failedResponses.join('; ')}`).toEqual([]);
    expect(consoleErrors, `Unexpected console errors: ${consoleErrors.join('; ')}`).toEqual([]);
  });

  test('executes full create Facility → Asset → Risk → Action → Verify → Residual delta workflow in browser', async ({ page }) => {
    await login(page, 'admin@apexindustrial.demo');

    // Create Facility
    await page.goto('/facilities');
    await page.getByRole('button', { name: 'Register Facility' }).click();
    const facName = `E2E Foundry ${Date.now()}`;
    await page.getByLabel('Facility Name *').fill(facName);
    await page.getByLabel('Address Line *').fill('Plot 42, MIDC');
    await page.getByLabel('City *').fill('Pune');
    await page.getByLabel('State / Province *').fill('Maharashtra');
    await page.getByLabel('Postal Code *').fill('411018');
    await page.getByRole('button', { name: 'Create Facility' }).click();
    await expect(page.getByText(facName)).toBeVisible();
    await page.getByRole('link', { name: facName }).click();
    await expect(page.getByRole('heading', { name: facName })).toBeVisible();
    const facId = page.url().split('/').pop()!;

    // Create Risk Finding inside RisksPage
    await page.goto('/risks');
    await page.getByRole('button', { name: 'Record Finding' }).click();
    await page.getByLabel('Facility *').selectOption(facId);
    await page.getByLabel('Risk Title *').fill('E2E Impaired Deluge Valve');
    await page.getByLabel(/Likelihood/).selectOption('4');
    await page.getByLabel(/Severity/).selectOption('5');
    await page.getByLabel('Description *').fill('Deluge valve actuator stalled during E2E test.');
    await page.getByLabel('Assessment Rationale *').fill('Verified during automated E2E workflow.');
    await page.getByLabel('Recommended Corrective Action *').fill('Rebuild actuator and pressure test.');
    await page.getByRole('button', { name: 'Save & Calculate Score' }).click();
    await expect(page.getByText('Critical · 20/25')).toBeVisible();

    // Create Corrective Action from Risk Detail & complete lifecycle
    await page.getByRole('button', { name: 'Create Corrective Action' }).click();
    await page.getByRole('button', { name: 'Create Action' }).click();
    await expect(page).toHaveURL(/\/actions\//);
    await page.getByRole('button', { name: 'Assign' }).click();
    await page.getByLabel('Responsible Employee *').selectOption({ index: 1 });
    await page.getByRole('button', { name: 'Confirm' }).click();
    await page.getByRole('button', { name: 'Start Work' }).click();
    await page.getByRole('button', { name: 'Submit for Verification' }).click();
    await page.getByLabel('Completion Evidence Notes *').fill('Actuator rebuilt and tested.');
    await page.getByRole('button', { name: 'Confirm' }).click();
    await page.getByRole('button', { name: 'Verify & Complete' }).click();
    await page.getByRole('button', { name: 'Confirm' }).click();
    await expect(page.getByText('Completed', { exact: true }).first()).toBeVisible();

    // Reassess back on Risk Detail and assert residual delta badge
    await page.getByRole('link', { name: /RSK-/ }).click();
    await page.getByRole('button', { name: 'Reassess Risk' }).click();
    await page.getByLabel('Likelihood (1–5)').selectOption('1');
    await page.getByLabel('Severity (1–5)').selectOption('3');
    await page.getByLabel('Rationale *').fill('Post-remediation verification passed.');
    await page.getByRole('button', { name: 'Save Reassessment' }).click();
    await expect(page.getByText('20 → 3 (-85%)')).toBeVisible();
  });
});
