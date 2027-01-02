/** Exercise the built site with no server and no requests outside the checkout. */
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { extname, join } from 'node:path';
import { chromium } from 'playwright';

const root = 'build/client';
const origin = 'http://localhost';
const browser = await chromium.launch();
try {
  const page = await browser.newPage({ reducedMotion: 'reduce' });
  const errors: string[] = [];
  const sidebars: string[] = [];
  page.on('pageerror', (error) => errors.push(error.message));
  await page.route('**/*', async (route) => {
    const url = new URL(route.request().url());
    if (url.origin !== origin || route.request().method() !== 'GET')
      return route.abort();
    const path = url.pathname;
    if (path.startsWith('/assets/sidebar-')) sidebars.push(path);
    await route.fulfill({
      path: join(root, extname(path) ? path : `${path}.html`),
    });
  });

  await page.goto(`${origin}/en/docs/getting-started`, {
    waitUntil: 'networkidle',
  });
  await page
    .getByRole('tab', { name: 'The generator writes', exact: true })
    .click();
  await page
    .getByRole('tabpanel')
    .filter({ hasText: 'Vector512' })
    .first()
    .waitFor();
  await page
    .getByRole('tab', { name: 'Components.cs', exact: true })
    .first()
    .click();
  assert.ok(
    await page.locator('article pre code .line span').count(),
    'C# tokens missing',
  );

  // The raw HTML must include inactive examples even without hydration.
  const html = await readFile(
    join(root, 'en/docs/getting-started.html'),
    'utf8',
  );
  const tabs = html.match(/role="tab"/g) ?? [];
  assert.ok(tabs.length > 0, 'No tabs in prerendered HTML');
  assert.equal(html.match(/role="tabpanel"/g)?.length, tabs.length);
  const markdown = await readFile(
    join(root, 'en/docs/getting-started.md'),
    'utf8',
  );
  assert.match(markdown, /```csharp\n[\s\S]*Vector512/);
  assert.match(markdown, /```mermaid\nflowchart/);
  await page.context().grantPermissions(['clipboard-write', 'clipboard-read']);
  await page.getByRole('button', { name: 'Copy Markdown' }).click();
  await page.getByRole('button', { name: 'Copied Markdown' }).waitFor();
  assert.equal(
    await page.evaluate(() => navigator.clipboard.readText()),
    markdown,
  );

  await page.locator('#nd-sidebar a[href="/en/docs/ai"]').click();
  await page
    .locator('#nd-sidebar a[href="/en/docs/ai"][aria-current="page"]')
    .waitFor();
  await page
    .locator('article a[href="/en/docs/getting-started"]')
    .last()
    .click();
  await page
    .locator(
      '#nd-sidebar a[href="/en/docs/getting-started"][aria-current="page"]',
    )
    .waitFor();
  assert.equal(sidebars.length, 1, 'Navigation must reuse the English sidebar');
  assert.match(sidebars[0], /^\/assets\/sidebar-en-/);

  await page.setViewportSize({ width: 390, height: 850 });
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.goto(`${origin}/zh/docs/getting-started`, {
    waitUntil: 'networkidle',
  });
  assert.ok(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  );
  await page.getByRole('button', { name: '放大图表' }).first().press('Enter');
  const viewer = page.getByRole('dialog', { name: '查看大图' });
  await viewer.getByRole('img', { name: '放大图表' }).waitFor();
  await page.keyboard.press('Escape');
  await viewer.waitFor({ state: 'hidden' });

  await page.keyboard.press('Control+k');
  await page.locator('input:visible').first().fill('AI 编程助手');
  const first = page.getByRole('option').first();
  await first.waitFor();
  assert.match(await first.innerText(), /EasyEcs/);
  await first.click();
  await page.waitForURL(`${origin}/zh/docs/ai**`);
  await page.getByRole('tab', { name: '手动安装' }).click();
  await page.getByRole('tabpanel').filter({ hasText: 'SKILL.md' }).waitFor();
  await page
    .locator('article a[href="/zh/docs/getting-started"]')
    .filter({ hasText: '快速开始' })
    .first()
    .waitFor();
  assert.equal(sidebars.length, 2, 'One sidebar request per language');
  assert.match(sidebars[1], /^\/assets\/sidebar-zh-/);
  await page.getByRole('button', { name: '打开', exact: true }).click();
  await page.getByRole('link', { name: '查看 Markdown 原文' }).waitFor();
  for (const name of ['Cursor', 'T3 Chat', 'ChatGPT', 'Claude', 'Scira AI']) {
    const href = await page
      .getByRole('link', { name: `在 ${name} 中打开` })
      .getAttribute('href');
    assert.ok(href);
    const params = new URL(href).searchParams;
    assert.ok(
      params
        .get(name === 'Cursor' ? 'text' : 'q')
        ?.includes('https://ecs.xgamedev.net/zh/docs/ai.md'),
    );
  }

  await page.goto(
    `${origin}/zh/docs/guide/changes/change-tracking#file-systems.cs`,
  );
  const example = page.locator('[id="file-systems.cs"]');
  await example.locator('button[aria-expanded="true"]').waitFor();
  await example.getByRole('button', { name: '复制链接' }).click();
  await example.getByRole('button', { name: '已复制链接' }).waitFor();
  assert.equal(
    await page.evaluate(() => navigator.clipboard.readText()),
    page.url(),
  );
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
