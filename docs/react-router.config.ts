import { glob } from 'node:fs/promises';
import type { Config } from '@react-router/dev/config';

// content/guide/changes/change-tracking.zh.mdx -> guide/changes/change-tracking
function getDocSlug(file: string) {
  const parts = file.replace(/\\/g, '/').split('/');
  const stem = (parts.pop() ?? '').replace(/(\.zh)?\.mdx?$/, '');
  return (stem === 'index' ? parts : [...parts, stem]).join('/');
}

export default {
  // Fully static: every page is prerendered into build/client, no server.
  ssr: false,
  prerender: {
    concurrency: 4,
    async paths({ getStaticPaths }) {
      const paths = new Set(['/', '/en', '/zh', '/404', ...getStaticPaths()]);
      // React Router validates every loader against this list even in the dev server.
      if (process.env.NODE_ENV !== 'production') {
        paths.add('/api/search/en.json');
        paths.add('/api/search/zh.json');
      }
      // Every page in both languages: a page without a Chinese file is served
      // in the Chinese tree too, in English (i18n fallback, src/lib/i18n.ts).
      for await (const file of glob('**/*.mdx', { cwd: 'content' })) {
        const slug = getDocSlug(file);
        for (const lang of ['en', 'zh'])
          paths.add(slug ? `/${lang}/docs/${slug}` : `/${lang}/docs`);
      }
      return [...paths];
    },
  },
} satisfies Config;
