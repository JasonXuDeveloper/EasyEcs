import { hash } from 'node:crypto';
import type { Locale } from './i18n';
import { source } from './source';

async function sidebar(lang: Locale) {
  const tree = await source.serializePageTree(source.getPageTree(lang));
  const key = hash('sha256', tree.data).slice(0, 16);
  return { url: `/assets/sidebar-${lang}-${key}.json`, tree };
}

// Only used during a static build. Dev sends the current tree with the route.
const sidebars = new Map<Locale, ReturnType<typeof sidebar>>();

export function buildSidebar(lang: Locale) {
  let result = sidebars.get(lang);
  if (!result) {
    result = sidebar(lang);
    sidebars.set(lang, result);
  }
  return result;
}
