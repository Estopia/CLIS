import { expect, test } from '@playwright/test';
import { routes } from '../src/lib/config/routes';

test('all module routes, metadata, landmarks and desktop navigation', async ({ page }) => {
  const errors: string[] = [];
  const externalRequests: string[] = [];
  page.on('request', (request) => {
    if (new URL(request.url()).hostname !== '127.0.0.1') externalRequests.push(request.url());
  });
  page.on('pageerror', (error) => errors.push(error.message));
  page.on('console', (message) => {
    if (message.type() === 'error') errors.push(message.text());
  });
  await page.setViewportSize({ width: 1440, height: 1000 });

  for (const route of routes) {
    const response = await page.goto(route.href);
    expect(response?.status()).toBe(200);
    await expect(page).toHaveTitle(`${route.title} | CLIS`);
    await expect(page.getByRole('main')).toHaveCount(1);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(route.title);
    if (route.id === 'administration') {
      await expect(page.locator('.access-status')).toBeVisible();
      await expect(page.getByRole('heading', { name: 'Access prerequisites' })).toBeVisible();
      await expect(page.locator('.readiness-list dd')).toHaveText([
        'Private credential not connected',
        'Durable storage not connected',
        'Persistent permissions not implemented',
        'Not verified against Entra',
      ]);
      await expect(page.getByRole('button', { name: /sign in|grant access/i })).toHaveCount(0);
      await page.screenshot({
        path: 'test-results/administration-desktop.png',
        fullPage: true,
        animations: 'disabled',
      });
    }
    const nav = page.getByRole('navigation', { name: 'Modules' });
    const navigationBounds = await nav.boundingBox();
    const contentBounds = await page.getByRole('main').boundingBox();
    expect(contentBounds?.x).toBeGreaterThanOrEqual(
      (navigationBounds?.x ?? 0) + (navigationBounds?.width ?? 0),
    );
    await expect(nav.getByRole('link', { name: route.title, exact: true })).toHaveAttribute(
      'aria-current',
      'page',
    );
    await expect(nav.getByRole('link')).toHaveCount(15);
    expect(await page.locator('a a').count()).toBe(0);
    await expect(page.getByText('Early development. Not for clinical use.')).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(
      true,
    );
  }

  await page.goto('/');
  await expect(page.locator('.access-status')).toBeVisible();
  for (const [label, value] of [
    ['Authentication', 'Disabled'],
    ['Laboratory', 'Not selected'],
    ['Laboratory access', 'Unavailable'],
    ['Data mode', 'Synthetic only'],
  ]) {
    await expect(
      page
        .locator('.access-status > div')
        .filter({ has: page.getByText(label, { exact: true }) })
        .locator('dd'),
    ).toHaveText(value);
  }
  await expect(page.getByText('Samples today', { exact: true })).toHaveCount(0);
  await expect(page.getByText('Critical results', { exact: true })).toHaveCount(0);
  await expect(
    page.getByRole('main').getByRole('link', { name: 'Review access readiness' }),
  ).toHaveAttribute('href', '/administration');
  await expect(page.locator('.workspace-modules a')).toHaveCount(6);
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Skip to main content' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('main')).toBeFocused();
  const contrasts = await page.evaluate(async () => {
    await document.fonts.ready;
    function luminance(colour: string) {
      const components =
        colour
          .match(/[\d.]+/g)
          ?.slice(0, 3)
          .map(Number) ?? [];
      const linear = components.map((component) => {
        const value = component / 255;
        return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
      });
      return linear[0] * 0.2126 + linear[1] * 0.7152 + linear[2] * 0.0722;
    }
    function ratio(foreground: string, background: string) {
      const values = [luminance(foreground), luminance(background)].sort(
        (first, second) => second - first,
      );
      return (values[0] + 0.05) / (values[1] + 0.05);
    }
    const main = getComputedStyle(document.querySelector('main')!);
    const header = getComputedStyle(document.querySelector('header')!);
    const description = getComputedStyle(document.querySelector('.page-description')!);
    const brand = getComputedStyle(document.querySelector("header a[href='/']")!);
    const accessLabel = getComputedStyle(document.querySelector('.access-status dt')!);
    const accessValue = getComputedStyle(document.querySelector('.access-status dd')!);
    const workspaceLink = getComputedStyle(document.querySelector('.workspace-link')!);
    const moduleState = getComputedStyle(document.querySelector('.module-state')!);
    return {
      body: ratio(main.color, main.backgroundColor),
      secondary: ratio(description.color, main.backgroundColor),
      header: ratio(brand.color, header.backgroundColor),
      focus: ratio(main.outlineColor, main.backgroundColor),
      accessLabel: ratio(accessLabel.color, main.backgroundColor),
      accessValue: ratio(accessValue.color, main.backgroundColor),
      workspaceLink: ratio(workspaceLink.color, main.backgroundColor),
      moduleState: ratio(moduleState.color, main.backgroundColor),
      fontLoaded: [...document.fonts].some(
        (font) => font.family.includes('IBM Plex Sans') && font.status === 'loaded',
      ),
    };
  });
  expect(contrasts.body).toBeGreaterThanOrEqual(4.5);
  expect(contrasts.secondary).toBeGreaterThanOrEqual(4.5);
  expect(contrasts.header).toBeGreaterThanOrEqual(4.5);
  expect(contrasts.focus).toBeGreaterThanOrEqual(3);
  expect(contrasts.accessLabel).toBeGreaterThanOrEqual(4.5);
  expect(contrasts.accessValue).toBeGreaterThanOrEqual(4.5);
  expect(contrasts.workspaceLink).toBeGreaterThanOrEqual(4.5);
  expect(contrasts.moduleState).toBeGreaterThanOrEqual(4.5);
  expect(contrasts.fontLoaded).toBe(true);
  await page.screenshot({
    path: 'test-results/desktop.png',
    fullPage: true,
    animations: 'disabled',
  });
  await page.getByRole('link', { name: 'Review access readiness' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Administration');
  await expect(page.locator('.access-status dd').first()).toHaveText('Disabled');
  expect(errors).toEqual([]);
  expect(externalRequests).toEqual([]);
});

test('320px navigation, hidden tab stops, Escape and selection focus', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', (error) => errors.push(error.message));
  page.on('console', (message) => {
    if (message.type() === 'error') errors.push(message.text());
  });
  await page.setViewportSize({ width: 320, height: 740 });
  await page.goto('/');
  await expect(
    page.getByText('Cloud Laboratory Information System', { exact: true }),
  ).toBeVisible();
  const toggle = page.locator('#navigation-toggle');
  await expect(toggle).toHaveAccessibleName('Open navigation');
  const nav = page.locator('#module-navigation');
  await expect(nav).toHaveAttribute('inert', '');
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Skip to main content' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('main')).toBeFocused();

  await toggle.focus();
  await page.keyboard.press('Enter');
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await page.keyboard.press('Tab');
  await page.keyboard.press('Escape');
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await expect(toggle).toBeFocused();
  await expect(nav).toHaveAttribute('inert', '');

  await toggle.click();
  await page.getByRole('link', { name: 'Patients', exact: true }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Patients');
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await expect(toggle).toBeFocused();
  await expect(nav).toHaveAttribute('inert', '');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await expect
    .poll(async () => {
      const bounds = await nav.boundingBox();
      return bounds ? bounds.x + bounds.width : 0;
    })
    .toBeLessThanOrEqual(0);
  const brandBounds = await page
    .getByText('Cloud Laboratory Information System', { exact: true })
    .boundingBox();
  expect(brandBounds?.x).toBeGreaterThanOrEqual(0);
  expect((brandBounds?.x ?? 0) + (brandBounds?.width ?? 0)).toBeLessThanOrEqual(320);
  expect((brandBounds?.y ?? 0) + (brandBounds?.height ?? 0)).toBeLessThanOrEqual(64);
  await page.screenshot({
    path: 'test-results/mobile.png',
    fullPage: true,
    animations: 'disabled',
  });

  await page.emulateMedia({ forcedColors: 'active', reducedMotion: 'reduce' });
  await expect(toggle.locator('svg')).toHaveCSS(
    'fill',
    await toggle.evaluate((button) => getComputedStyle(button).color),
  );
  await expect(toggle.locator('svg path').first()).toHaveCSS(
    'fill',
    await toggle.evaluate((button) => getComputedStyle(button).color),
  );
  await toggle.click();
  await expect(page.getByRole('link', { name: 'Patients', exact: true })).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(toggle).toBeFocused();
  await expect(toggle.locator('svg')).toHaveCSS(
    'fill',
    await toggle.evaluate((button) => getComputedStyle(button).color),
  );
  await expect(toggle.locator('svg path').first()).toHaveCSS(
    'fill',
    await toggle.evaluate((button) => getComputedStyle(button).color),
  );
  await expect
    .poll(async () => {
      const bounds = await nav.boundingBox();
      return bounds ? bounds.x + bounds.width : 0;
    })
    .toBeLessThanOrEqual(0);
  await page.screenshot({
    path: 'test-results/forced-colours.png',
    fullPage: true,
    animations: 'disabled',
  });
  for (const route of routes) {
    await page.goto(route.href);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(route.title);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(
      true,
    );
  }
  await expect(page.locator('.readiness-list')).toBeVisible();
  await expect(page.locator('.access-status')).toBeVisible();
  await page.screenshot({
    path: 'test-results/administration-mobile-forced-colours.png',
    fullPage: true,
    animations: 'disabled',
  });
  await page.emulateMedia({ forcedColors: 'none', reducedMotion: 'reduce' });
  await page.goto('/');
  await expect(page.locator('.access-status dd').first()).toHaveText('Disabled');
  await expect(page.locator('.access-status')).toBeVisible();
  await page.screenshot({
    path: 'test-results/dashboard-mobile.png',
    fullPage: true,
    animations: 'disabled',
  });
  await page.getByRole('link', { name: 'Review access readiness' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Administration');
  await expect(page.locator('.readiness-list dd')).toHaveCount(4);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  expect(errors).toEqual([]);
});

test('unknown routes remain honest placeholders', async ({ page }) => {
  const response = await page.goto('/not-a-module');
  expect(response?.status()).toBe(404);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Page not found');
  await expect(page.getByRole('main')).toHaveCount(1);
  await page.getByRole('link', { name: 'Return to dashboard' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dashboard');
});

test('auth endpoints stay disconnected, non-cacheable and do not expose session credentials', async ({
  request,
}) => {
  const session = await request.get('/auth/session');
  expect(session.status()).toBe(200);
  expect(await session.json()).toEqual({ status: 'disabled', laboratoryAccess: 'unavailable' });
  expect(session.headers()['cache-control']).toBe('no-store');
  expect(session.headers()['referrer-policy']).toBe('no-referrer');
  expect(session.headers()['set-cookie']).toBeUndefined();
  for (const action of ['sign-in', 'sign-out']) {
    const unsafe = await request.get(`/auth/${action}`);
    expect(unsafe.status()).toBe(405);
    expect(unsafe.headers()['allow']).toBe('POST');
    const disabled = await request.post(`/auth/${action}`);
    expect(disabled.status()).toBe(503);
    expect(disabled.headers()['set-cookie']).toBeUndefined();
  }
  const callback = await request.get('/auth/callback?code=synthetic-code&state=synthetic-state');
  expect(callback.status()).toBe(503);
  expect(await callback.text()).not.toContain('synthetic-code');
});
