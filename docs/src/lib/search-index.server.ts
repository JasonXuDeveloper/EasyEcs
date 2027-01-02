import type { AdvancedOptions } from 'fumadocs-core/search/server';
import type { Locale } from './i18n';
import { source } from './source';

// Fumadocs 17 exports a single database. Keep each language a separate download.
export async function searchOptions(lang: Locale) {
  const indexes = await Promise.all(
    source.getPages(lang).map(async (page) => ({
      id: page.url,
      url: page.url,
      title: page.data.title,
      description: page.data.description,
      structuredData: await page.data.structuredData(),
    })),
  );
  return {
    language: lang === 'en' ? 'english' : 'multilingual',
    indexes,
  } satisfies AdvancedOptions;
}
