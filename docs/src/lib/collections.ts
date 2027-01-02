import { pageSchema } from 'fumadocs-core/source/schema';
import { defineDocs } from 'fumadocs-mdx/macro';
import { z } from 'zod';

// README.md is the GitHub index. Only MDX pages belong in the site.
export const docs = defineDocs({
  dir: 'content',
  docs: {
    files: ['**/*.mdx'],
    schema: pageSchema.extend({
      title: z.string(),
      seoTitle: z.string().optional(),
      navTitle: z.string().optional(),
      faq: z.boolean().optional(),
    }),
    lastModified: true,
    // The site's Markdown renderer expands benchmark and demo components itself.
    postprocess: {
      includeProcessedMarkdown: false,
      extractLinkReferences: process.env.DOCS_CONTENT_ONLY === '1',
    },
  },
});

export const docsClient = docs.client();
