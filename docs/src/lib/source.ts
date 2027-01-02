import type { LoaderPlugin } from 'fumadocs-core/source';
import { loader } from 'fumadocs-core/source';
import { lucideIconsPlugin } from 'fumadocs-core/source/plugins/lucide-icons';
import { docs } from './collections';
import { i18n } from './i18n';

/** The sidebar shows a page's `navTitle` when it has one. */
const navTitlePlugin: LoaderPlugin = {
  name: 'nav-title',
  transformPageTree: {
    file(node, path) {
      const file = path ? this.storage.read(path) : undefined;
      const navTitle =
        file?.format === 'page' && 'navTitle' in file.data
          ? file.data.navTitle
          : undefined;
      // Only the previous/next links use page descriptions. The loader supplies those two.
      return {
        ...node,
        name: typeof navTitle === 'string' ? navTitle : node.name,
        description: undefined,
      };
    },
  },
};

// Pages are served at /{lang}/docs/{page}; content/index.mdx is /{lang}/docs.
export const source = loader({
  baseUrl: '/docs',
  source: docs.toFumadocsSource(),
  i18n,
  plugins: [lucideIconsPlugin(), navTitlePlugin],
});

type Page = NonNullable<ReturnType<typeof source.getPage>>;

/**
 * True when a page is shown in a language it has no file for: a Chinese URL
 * whose content is the English page (i18n fallback, src/lib/i18n.ts).
 */
export function isFallback(page: Page, lang: string) {
  if (lang === 'en') return false;
  return !page.path.endsWith(`.${lang}.mdx`);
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
