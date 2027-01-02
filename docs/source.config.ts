import { remarkMdxMermaid } from 'fumadocs-core/mdx-plugins';
import { remarkBlockId } from 'fumadocs-core/mdx-plugins/remark-block-id';
import { defineConfig } from 'fumadocs-mdx/config';
import remarkCjkFriendly from 'remark-cjk-friendly';
import remarkCjkFriendlyGfmStrikethrough from 'remark-cjk-friendly-gfm-strikethrough';
import { remarkCjkLineBreaks } from './src/lib/cjk';
import { remarkMermaidSvg } from './src/lib/mermaid';
import { remarkSearchSkip } from './src/lib/search-skip';

const contentOnly = process.env.DOCS_CONTENT_ONLY === '1';

export default defineConfig({
  mdxOptions: {
    rehypeCodeOptions: contentOnly
      ? false
      : {
          addLanguageClass: true,
          tokens: 'html',
          cache: new Map(),
        },
    remarkImageOptions: { external: false, publicDir: 'public' },
    remarkPlugins: [
      remarkCjkFriendly,
      remarkCjkFriendlyGfmStrikethrough,
      remarkCjkLineBreaks,
      remarkMdxMermaid,
      ...(contentOnly ? [] : [remarkMermaidSvg]),
      [remarkBlockId, { addDataAttribute: 'feedback' }],
      remarkSearchSkip,
    ],
  },
});
