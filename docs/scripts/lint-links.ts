/**
 * Checks every internal link in the docs: the target page must exist and,
 * when the link has a #fragment, the target page must have that heading or accordion.
 * Also checks every page and folder icon: Fumadocs looks it up in lucide's
 * `icons` table, which leaves out alias names such as `History`, and only
 * logs a warning for a name it does not find (the sidebar shows no icon).
 *
 * Usage: bun run lint:links
 */
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { icons } from 'lucide-react';
import { accordionId } from '../src/lib/accordion';
import { isFallback, source } from '../src/lib/source';

type Page = ReturnType<typeof source.getPages>[number];

// Every URL, fallback pages included (/zh/docs/x shows the English x)...
const allPages = [...source.getPages('en'), ...source.getPages('zh')];
const byUrl = new Map(allPages.map((page) => [page.url, page]));
// ...but each file is checked once: a fallback page is the English file.
const pages = allPages.filter((page) => !isFallback(page, page.locale ?? 'en'));
// Links to pages that are not docs pages
const otherPages = new Set(['/en', '/zh']);

async function pageLinks(page: Page, errors: string[]) {
  const { toc, extractedReferences } = await page.data.load();
  if (!extractedReferences) throw new Error(`Missing links: ${page.path}`);
  const ids = new Set(toc.map((item) => decodeURIComponent(item.url.slice(1))));
  const links = extractedReferences.map(({ href }) => href);
  // Fumadocs resolves Markdown links and definitions, but not JSX props on Cards.
  const content = await page.data.getText('raw');
  const text = content.replace(/```[\s\S]*?```/g, '').replace(/`[^`\n]*`/g, '');
  for (const match of text.matchAll(/href=["']([^"']+)["']/g))
    links.push(match[1]);
  for (const [tag] of text.matchAll(/<Accordion\s[^>]*>/g)) {
    const title = /\btitle=["']([^"']+)["']/.exec(tag)?.[1];
    const id =
      /\bid=["']([^"']+)["']/.exec(tag)?.[1] ?? (title && accordionId(title));
    if (!id) errors.push(`${page.path}: missing accordion id on ${tag}`);
    else if (ids.has(id)) errors.push(`${page.path}: duplicate anchor #${id}`);
    else ids.add(id);
  }
  return { page, links, ids };
}

function iconErrors(dir = 'content'): string[] {
  const errors: string[] = [];
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const file = join(dir, entry.name);
    if (entry.isDirectory()) {
      errors.push(...iconErrors(file));
      continue;
    }
    const text = readFileSync(file, 'utf8');
    const icon = entry.name.endsWith('.json')
      ? (JSON.parse(text) as { icon?: string }).icon
      : /^---\n[\s\S]*?^icon:\s*['"]?(\w+)/m.exec(text)?.[1];
    if (icon && !(icon in icons))
      errors.push(`${file}: unknown lucide icon ${icon}`);
  }
  return errors;
}

async function main() {
  const errors = iconErrors();
  const index = new Map<string, Awaited<ReturnType<typeof pageLinks>>>();
  for (const page of pages) {
    index.set(page.path, await pageLinks(page, errors));
  }
  for (const { page, links } of index.values()) {
    for (const link of links) {
      if (/^(https?:|mailto:)/.test(link)) continue;

      const [rawPath, rawHash] = link.split('#');
      const path = rawPath === '' ? page.url : rawPath.replace(/\/$/, '');
      if (!path.startsWith('/')) {
        errors.push(`${page.path}: relative link ${link}`);
        continue;
      }
      if (otherPages.has(path)) continue;

      const target = byUrl.get(decodeURI(path));
      if (!target) {
        errors.push(`${page.path}: broken link ${link}`);
        continue;
      }
      const hash = rawHash && decodeURIComponent(rawHash);
      if (hash && !index.get(target.path)?.ids.has(hash)) {
        errors.push(`${page.path}: no anchor #${hash} in ${path}`);
      }
    }
  }

  if (errors.length > 0) {
    console.error(errors.join('\n'));
    console.error(`\n${errors.length} problem(s)`);
    process.exit(1);
  }
  console.log(
    `Checked ${pages.length} pages: all internal links and icons resolve.`,
  );
}

await main();
