import { docs } from 'collections/server';
import type { LoaderPlugin } from 'fumadocs-core/source';
import { loader } from 'fumadocs-core/source';
import { lucideIconsPlugin } from 'fumadocs-core/source/plugins/lucide-icons';
import { i18n } from './i18n';

// content/README.md is the docs index for readers on GitHub; the site's
// index is index.mdx, so README.md is left out. (Filtered here: the
// collection's `files` globs cannot exclude it, Fumadocs prefixes each
// pattern with "./" and the build's import.meta.glob has no extglobs.)
const files = docs.toFumadocsSource();
files.files = files.files.filter((file) => file.path !== 'README.md');

/** The sidebar shows a page's `navTitle` when it has one (source.config.ts). */
const navTitlePlugin: LoaderPlugin = {
  name: 'nav-title',
  transformPageTree: {
    file(node, path) {
      const file = path ? this.storage.read(path) : undefined;
      const navTitle =
        file?.format === 'page' ? (file.data as DocExtras).navTitle : undefined;
      return navTitle ? { ...node, name: navTitle } : node;
    },
  },
};

// Pages are served at /{lang}/docs/{page}; content/index.mdx is /{lang}/docs.
export const source = loader({
  baseUrl: '/docs',
  source: files,
  i18n,
  plugins: [lucideIconsPlugin(), navTitlePlugin],
});

/** Frontmatter fields added in source.config.ts (`docSchema`) */
export interface DocExtras {
  seoTitle?: string;
  navTitle?: string;
  faq?: boolean;
}

export function docExtras(page: { data: object }): DocExtras {
  return page.data as DocExtras;
}

type Page = NonNullable<ReturnType<typeof source.getPage>>;

/**
 * True when a page is shown in a language it has no file for: a Chinese URL
 * whose content is the English page (i18n fallback, src/lib/i18n.ts).
 */
export function isFallback(page: Page, lang: string) {
  if (lang === 'en') return false;
  return (
    !page.path.endsWith(`.${lang}.mdx`) && !page.path.endsWith(`.${lang}.md`)
  );
}

/** The page in a language, only when it has its own file in that language */
export function getOwnPage(slugs: string[], lang: string) {
  const page = source.getPage(slugs, lang);
  return page && !isFallback(page, lang) ? page : undefined;
}

/**
 * A page about earlier versions and how the library came to be: `llms-full.txt` links it instead of carrying it, so
 * its growth never crowds out the pages that say how to use the library.
 */
export function isHistory(page: { slugs: string[] }) {
  return (
    page.slugs.length === 1 &&
    ['decisions', 'changelog', 'migration'].includes(page.slugs[0])
  );
}
