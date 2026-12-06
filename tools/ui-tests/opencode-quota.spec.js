const { test, expect } = require('@playwright/test');

// Quotas widgets use the shared list in Settings › AI quotas unless they have their own provider selection.
test('Settings: ticking OpenCode adds it to the shared list', async ({ page }) => {
  await page.goto('/settings/');
  await page.waitForFunction(() => typeof cfg === 'object' && cfg && typeof bindCodexBar === 'function');
  await page.evaluate(() => { cfg.codexBar = { providers: ['claude'], rotate: true, pageSize: 2, rotateInterval: 8 }; bindCodexBar(); });
  const box = page.locator('#cb_opencode');
  await expect(box).not.toBeChecked();
  await box.evaluate((el) => { el.checked = true; el.dispatchEvent(new Event('change')); });
  expect(await page.evaluate(() => cfg.codexBar.providers)).toEqual(['claude', 'opencode']);
});

test('a quotas widget that follows the shared list shows the OpenCode card', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 360 });
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], display: { idleReturnSec: 0 },
      codexBar: { providers: ['opencode'], rotate: false, pageSize: 0, rotateInterval: 8 },
      pages: [{ id: 'q', title: 'Quotas', widgets: [{ id: 'q1', type: 'quotas', x: 0, y: 0, w: 12, h: 6, options: {} }] }] }));
  });
  await page.goto('/panel/');
  await expect(page.locator('.w-quotas')).toHaveCount(1);
  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    const now = Date.now();
    D.quotas = { providers: [{ id: 'opencode', name: 'OpenCode', plan: '', updatedAt: now, extra: '', error: null, source: 'codexbar',
      limits: [{ label: '5-hour', percent: 40, resetsAt: now + 3600_000 }, { label: 'Weekly', percent: 10, resetsAt: now + 5 * 86400_000 }] }] };
    emit('quotas');
  });
  await expect(page.locator('.w-quotas .q-card').filter({ hasText: 'OpenCode' })).toHaveCount(1);
  await expect(page.locator('.w-quotas')).not.toContainText('No quota providers enabled');

  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    D.quotas.providers[0] = { ...D.quotas.providers[0], source: 'opencode-local', limits: [], openCodeUsage: {
      startsAt: 1772323200000, totalTokens: 1400,
      models: [{ provider: 'first', model: 'shared', tokens: 1000 }, { provider: 'second', model: 'shared', tokens: 400 }],
    } };
    emit('quotas');
  });
  const card = page.locator('.w-quotas .q-card').filter({ hasText: 'OpenCode' });
  await expect(card.getByText('Month-to-date usage')).toBeVisible();
  await expect(card.getByText('1.4k tokens', { exact: true })).toBeVisible();
  await expect(card.getByText('first / shared')).toBeVisible();
  await expect(card.getByText('second / shared')).toBeVisible();
  await expect(card.locator('.q-ring')).toHaveCount(0);

  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    D.quotas.providers[0].openCodeUsage = { totalTokens: 0, models: [] };
    emit('quotas');
  });
  await expect(card.getByText('No recorded usage this month')).toBeVisible();

  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    D.quotas.providers[0].openCodeUsage = null;
    emit('quotas');
  });
  await expect(card.getByText('Local usage unavailable')).toBeVisible();
});
