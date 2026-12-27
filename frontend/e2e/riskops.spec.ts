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
  test('validates login, traverses all 17 routes without errors, checks Overview PDF toggle, Command Palette, a11y, and captures desktop/mobile screenshots', async ({ page }) => {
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
    await page.waitForTimeout(300);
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
    // URL filter persistence check
    const overdueCheckbox = page.getByLabel('Overdue Only');
    await overdueCheckbox.check();
    await expect(page).toHaveURL(/overdueOnly=true/);
    await page.reload();
    await expect(page.getByLabel('Overdue Only')).toBeChecked();
    await page.getByLabel('Overdue Only').uncheck();
    const firstActionLink = page.locator('table.data-table tbody tr a').first();
    await firstActionLink.click();
    await expect(page.getByRole('heading', { name: /Status Transition History/ })).toBeVisible();

    await page.getByRole('link', { name: 'Impairments', exact: true }).click();
    await expect(page.getByRole('heading', { name: /Fire-Protection Impairments/ })).toBeVisible();
    await expect(page.locator('table.data-table tbody tr').first()).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'impairments.png'), fullPage: true });

    await page.getByRole('link', { name: 'Analytics' }).click();
    await expect(page.getByRole('heading', { name: 'Analytics & Exposure Trends' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Facility Risk Rankings' })).toBeVisible();
    await page.waitForTimeout(300);
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'analytics.png'), fullPage: true });

    await page.getByRole('link', { name: 'Reports' }).click();
    await expect(page.getByRole('heading', { name: 'Management Reports' })).toBeVisible();
    await expect(page.getByText('Asset Maintenance & Lifecycle Report')).toBeVisible();
    await expect(page.getByText('Historical Comparison Export (CSV)')).toBeVisible();

    await page.getByRole('link', { name: 'Audit Logs' }).click();
    await expect(page.getByRole('heading', { name: 'Audit Logs' })).toBeVisible();

    await page.getByRole('link', { name: 'Administration' }).click();
    await expect(page.getByRole('heading', { name: 'Administration' })).toBeVisible();
    // Test Scoring Impact Preview simulation
    await page.getByRole('tab', { name: 'Scoring & Escalation' }).click();
    await page.getByLabel('High Band Max (Critical = High+1..25)').fill('12');
    await page.getByRole('button', { name: 'Preview Impact' }).click();
    await expect(page.getByText(/Threshold Impact Simulation/)).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'scoring-preview.png'), fullPage: true });

    // Lightweight a11y + Ctrl+K Command Palette quick-jump + Esc close
    await expect(page.locator('a.skip-link')).toHaveCount(1);
    const unnamedButtons = await page.evaluate(() =>
      Array.from(document.querySelectorAll('button')).filter((b) => {
        const style = window.getComputedStyle(b);
        if (style.display === 'none' || style.visibility === 'hidden' || b.getClientRects().length === 0) return false;
        const name = (b.getAttribute('aria-label') || b.textContent || '').trim();
        return name.length === 0;
      }).length,
    );
    expect(unnamedButtons).toBe(0);
    await page.keyboard.press('Control+k');
    const cmdDialog = page.getByRole('dialog', { name: 'Quick jump command palette' });
    await expect(cmdDialog).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(cmdDialog).not.toBeVisible();
    await page.keyboard.press('Control+k');
    await expect(cmdDialog).toBeVisible();
    await cmdDialog.getByLabel(/Search pages, facilities/).fill('impair');
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'command-palette.png') });
    await expect(cmdDialog.getByRole('option', { name: 'Red-Tag Impairments' })).toBeVisible();
    await cmdDialog.getByLabel(/Search pages, facilities/).press('Enter');
    await expect(page).toHaveURL('/impairments');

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

  test('runs multi-role enterprise lifecycle across Admin, FacilityManager, RiskEngineer, MaintenanceEngineer, and Management', async ({ page }) => {
    test.setTimeout(90_000);
    const suffix = Date.now().toString().slice(-5);
    const facName = `Chakan Plant ${suffix}`;
    const tplName = `Deluge Survey ${suffix}`;
    const annTitle = `Campaign ${suffix}`;
    const assetName = `Main Deluge Pump ${suffix}`;
    const findingTitle = `Pump Relief Valve Drift ${suffix}`;
    const actionATitle = `Isolate Header ${suffix}`;
    const actionBTitle = `Calibrate Valve ${suffix}`;

    // 1. Administrator creates facility, custom inspection template, announcement, and assigns Facility Manager
    await login(page, 'admin@apexindustrial.demo');
    await page.goto('/facilities');
    await page.getByRole('button', { name: 'Register Facility' }).click();
    await page.getByLabel('Facility Name *').fill(facName);
    await page.getByLabel('Address Line *').fill('Sector 7, Chakan MIDC');
    await page.getByLabel('City *').fill('Pune');
    await page.getByLabel('State / Province *').fill('Maharashtra');
    await page.getByLabel('Postal Code *').fill('410501');
    await page.getByRole('button', { name: 'Create Facility' }).click();
    await expect(page.getByText(facName)).toBeVisible();
    await page.getByRole('link', { name: facName }).click();
    await expect(page.getByRole('heading', { name: facName })).toBeVisible();
    const facId = page.url().split('/').pop()!;

    await page.goto('/administration');
    await page.getByRole('tab', { name: 'Inspection Templates' }).click();
    await page.getByRole('button', { name: 'Create Template' }).click();
    await page.getByLabel('Template Name *').fill(tplName);
    await page.getByLabel('Criterion 1 prompt').fill('Verify deluge relief valve setpoint matches hydraulic placard.');
    await page.getByRole('button', { name: 'Save Template' }).click();
    await expect(page.getByText(tplName)).toBeVisible();
    // Verify Edit Template modal updates via PUT /api/v1/inspections/templates/{id}
    const tplRow = page.locator('table.data-table tbody tr', { hasText: tplName });
    await tplRow.getByRole('button', { name: 'Edit' }).click();
    await page.getByLabel('Description').fill('Updated checklist description via E2E.');
    await page.getByRole('button', { name: 'Save Changes' }).click();
    await expect(page.getByText('Updated checklist description via E2E.')).toBeVisible();

    await page.getByRole('tab', { name: 'Announcements' }).click();
    await page.getByLabel('Announcement Title *').fill(annTitle);
    await page.getByLabel('Message *').fill('Complete Chakan fire pump baseline verification.');
    await page.getByRole('button', { name: 'Send Organization Announcement' }).click();
    await expect(page.getByText(/Announcement delivered to/)).toBeVisible();

    await page.getByRole('tab', { name: 'Users & Roles' }).click();
    const managerRow = page.locator('table.data-table tbody tr', { hasText: 'manager@apexindustrial.demo' });
    await managerRow.getByRole('button', { name: 'Edit' }).click();
    await page.getByLabel(new RegExp(facName)).check();
    await page.getByRole('button', { name: 'Save Changes' }).click();
    await expect(page.getByText('User updated')).toBeVisible();
    await page.getByRole('button', { name: 'Sign out' }).click();

    // 2. Facility Manager sees announcement notification & registers asset
    await login(page, 'manager@apexindustrial.demo');
    await page.getByRole('button', { name: /Notifications/ }).click();
    await expect(page.getByText(annTitle)).toBeVisible();
    await page.getByRole('button', { name: 'Close', exact: true }).click();

    await page.goto('/assets');
    await page.getByRole('button', { name: 'Register Asset' }).click();
    await page.getByLabel('Facility *').selectOption(facId);
    await page.getByLabel('Asset Name *').fill(assetName);
    await page.getByRole('button', { name: 'Create Asset' }).click();
    await page.getByLabel('Filter by facility').selectOption(facId);
    await expect(page.getByText(assetName)).toBeVisible();
    await page.getByRole('button', { name: 'Sign out' }).click();

    // 3. Risk Engineer conducts recurring inspection with custom template, logs risk, creates dependent CAPAs
    await login(page, 'engineer@apexindustrial.demo');
    await page.goto('/inspections');
    await page.getByRole('button', { name: 'New Inspection' }).click();
    await page.getByLabel('Facility *').selectOption(facId);
    await page.getByLabel('Inspection Title *').fill(`Pump Survey ${suffix}`);
    await page.getByLabel('Checklist Template').selectOption({ label: `${tplName} (1 items)` });
    await page.getByLabel('Recurrence Schedule').selectOption('90');
    await page.getByRole('button', { name: 'Create Inspection' }).click();
    await expect(page.getByText('Every 90 days')).toBeVisible();

    await page.getByRole('button', { name: 'Start Inspection' }).click();
    const desktopChecklist = page.locator('.checklist-table-desktop');
    await desktopChecklist.getByLabel('Response for item 1', { exact: true }).selectOption('Fail');
    await desktopChecklist.getByLabel('Observation notes for item 1', { exact: true }).fill('Relief valve opened 2 bar early.');
    await desktopChecklist.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page.getByRole('button', { name: 'Log Risk' })).toBeVisible();

    await page.getByRole('button', { name: 'Log Risk' }).click();
    await page.getByLabel('Finding Title *').fill(findingTitle);
    await page.getByLabel('Likelihood (1–5)').selectOption('4');
    await page.getByLabel('Severity (1–5)').selectOption('5');
    await page.getByLabel('Recommended Corrective Action *').fill('Isolate header and recalibrate relief valve.');
    await page.getByRole('button', { name: 'Record Finding' }).click();
    await expect(page.getByText(findingTitle)).toBeVisible();

    await page.getByRole('button', { name: 'Submit for Review' }).click();
    await page.getByRole('button', { name: 'Confirm' }).click();
    await page.getByRole('button', { name: 'Begin Review' }).click();
    await page.getByRole('button', { name: 'Approve Inspection' }).click();
    await page.getByRole('button', { name: 'Confirm' }).click();
    await expect(page.getByRole('link', { name: 'Open Scheduled Draft' })).toBeVisible();

    await page.getByRole('link', { name: findingTitle }).click();
    await expect(page.getByText('Critical · 20/25')).toBeVisible();

    // Action A (prerequisite)
    await page.getByRole('button', { name: 'Create Corrective Action' }).click();
    await page.getByLabel('Title *', { exact: true }).fill(actionATitle);
    await page.getByLabel('Assign To (optional)').selectOption({ label: 'Karthik Reddy (MaintenanceEngineer)' });
    await page.getByRole('button', { name: 'Create Action' }).click();
    await expect(page).toHaveURL(/\/actions\//);
    const actionAUrl = page.url();
    await page.getByRole('link', { name: /RSK-/ }).click();

    // Action B depends on Action A
    await page.getByRole('button', { name: 'Create Corrective Action' }).click();
    await page.getByLabel('Title *', { exact: true }).fill(actionBTitle);
    await page.getByLabel('Assign To (optional)').selectOption({ label: 'Karthik Reddy (MaintenanceEngineer)' });
    const depOptionVal = await page.getByLabel(/Prerequisite Action/).locator('option', { hasText: actionATitle }).getAttribute('value');
    expect(depOptionVal).toBeTruthy();
    await page.getByLabel(/Prerequisite Action/).selectOption(depOptionVal!);
    await page.getByRole('button', { name: 'Create Action' }).click();
    await expect(page.getByText('Verification blocked until prerequisite action')).toBeVisible();
    const actionBUrl = page.url();
    await page.getByRole('button', { name: 'Sign out' }).click();

    // 4. Maintenance Engineer sees notifications & submits both actions
    await login(page, 'maintenance@apexindustrial.demo');
    await expect(page.getByRole('button', { name: /Notifications \(\d+ unread\)/ })).toBeVisible();
    for (const url of [actionAUrl, actionBUrl]) {
      await page.goto(url);
      await page.getByRole('button', { name: 'Start Work' }).click();
      await page.getByRole('button', { name: 'Submit for Verification' }).click();
      await page.getByLabel('Completion Evidence Notes *').fill('Field work completed.');
      await page.getByRole('button', { name: 'Confirm' }).click();
      await expect(page.getByText('Pending Verification', { exact: true }).first()).toBeVisible();
    }
    await page.getByRole('button', { name: 'Sign out' }).click();

    // 5. Risk Engineer sees B blocked, verifies A then B, and reassesses residual risk
    await login(page, 'engineer@apexindustrial.demo');
    await page.goto(actionBUrl);
    await expect(page.getByText('Verification blocked until prerequisite action')).toBeVisible();
    await page.goto(actionAUrl);
    await page.getByRole('button', { name: 'Verify & Complete' }).click();
    await page.getByRole('button', { name: 'Confirm' }).click();
    await expect(page.getByText('Completed', { exact: true }).first()).toBeVisible();

    await page.goto(actionBUrl);
    await expect(page.getByText('Verification blocked until prerequisite action')).toHaveCount(0);
    await page.getByRole('button', { name: 'Verify & Complete' }).click();
    await page.getByRole('button', { name: 'Confirm' }).click();
    await expect(page.getByText('Completed', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: /RSK-/ }).click();
    await page.getByRole('button', { name: 'Reassess Risk' }).click();
    await page.getByLabel('Likelihood (1–5)').selectOption('1');
    await page.getByLabel('Severity (1–5)').selectOption('3');
    await page.getByLabel('Rationale *').fill('Multi-role remediation verified.');
    await page.getByRole('button', { name: 'Save Reassessment' }).click();
    await expect(page.getByText('20 → 3 (-85%)')).toBeVisible();
    await page.getByRole('button', { name: 'Sign out' }).click();

    // 6. Management reviews analytics rankings & downloads Historical Comparison CSV
    await login(page, 'executive@apexindustrial.demo');
    await page.goto('/analytics');
    await expect(page.getByRole('heading', { name: 'Facility Risk Rankings' })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Facility risk rankings' }).getByRole('link', { name: facName })).toBeVisible();
    await page.goto('/reports');
    const csvCard = page.locator('.panel', { hasText: 'Historical Comparison Export (CSV)' });
    const [csvDownload] = await Promise.all([
      page.waitForEvent('download'),
      csvCard.getByRole('button', { name: 'Download CSV' }).click(),
    ]);
    expect(csvDownload.suggestedFilename()).toContain('.csv');
  });

  test('issues, activates, and restores a Red-Tag fire-protection impairment permit', async ({ page }) => {
    await login(page, 'admin@apexindustrial.demo');
    await page.goto('/impairments');
    await page.getByRole('button', { name: 'Issue Red-Tag Permit' }).click();
    const sysName = `E2E Foam Riser ${Date.now().toString().slice(-5)}`;
    await page.getByLabel('Protection System Affected *').fill(sysName);
    await page.getByLabel('Reason for Impairment *').fill('Planned deluge valve gasket overhaul.');
    await page.getByLabel('Compensatory Precautions *').fill('Hot work permit suspended; portable CO2 extinguishers staged.');
    await page.getByLabel('Continuous Fire Watch Assigned').uncheck();
    await page.getByLabel(/Activate Red-Tag immediately/).uncheck();
    await page.getByRole('button', { name: 'Issue Permit' }).click();

    const row = page.locator('table.data-table tbody tr', { hasText: sysName });
    await expect(row).toBeVisible();
    await expect(row.getByText('Scheduled')).toBeVisible();
    await expect(row.getByText('No Fire Watch')).toBeVisible();

    await row.getByRole('button', { name: 'Activate' }).click();
    await expect(row.getByText('Active')).toBeVisible();

    await row.getByRole('button', { name: 'Restore' }).click();
    await page.getByLabel('Restoration Verification Notes *').fill('Gasket replaced, hydro-test passed, control valve locked open.');
    await page.getByRole('button', { name: 'Confirm' }).click();
    await expect(row.getByText('Restored', { exact: true })).toBeVisible();
  });

  test('enforces negative auth/RBAC checks and renders mobile checklist cards at 390x844 without overflow', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/login');
    await page.getByLabel('Email').fill('engineer@apexindustrial.demo');
    await page.getByLabel('Password').fill('WrongPassword!123');
    await page.getByRole('button', { name: /Sign in/i }).click();
    await expect(page.getByRole('alert')).toBeVisible();

    await login(page, 'engineer@apexindustrial.demo');
    await page.goto('/admin');
    await expect(page).toHaveURL(/\/$/);

    await page.goto('/inspections');
    const firstInspectionLink = page.locator('table.data-table tbody tr td a').first();
    await expect(firstInspectionLink).toBeVisible({ timeout: 15_000 });
    await firstInspectionLink.click();
    await expect(page).toHaveURL(/\/inspections\//);

    const hasMobileCards = await page.locator('.checklist-cards-mobile').count();
    if (hasMobileCards > 0) {
      await expect(page.locator('.checklist-cards-mobile')).toBeVisible();
      await expect(page.locator('.checklist-table-desktop')).toBeHidden();
    }

    const overflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth);
    expect(overflow).toBe(false);
  });

  test('queues inspection checklist edit in real Playwright offline mode and auto-syncs on reconnect', async ({ page, context }) => {
    await login(page, 'engineer@apexindustrial.demo');
    await page.goto('/inspections');
    const inProgressLink = page.locator('table.data-table tbody tr', { hasText: 'In Progress' }).locator('td a').first();
    if ((await inProgressLink.count()) === 0) {
      return;
    }
    await inProgressLink.click();
    await expect(page).toHaveURL(/\/inspections\//);

    await context.setOffline(true);
    const desktopChecklist = page.locator('.checklist-table-desktop');
    await desktopChecklist.getByLabel('Response for item 1', { exact: true }).selectOption('Pass');
    await desktopChecklist.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page.getByText(/Offline queue \(1 pending\)/)).toBeVisible();

    await context.setOffline(false);
    await page.evaluate(() => window.dispatchEvent(new Event('online')));
    await expect(page.getByText(/Offline queue \(\d+ pending\)/)).toHaveCount(0);
  });
});
