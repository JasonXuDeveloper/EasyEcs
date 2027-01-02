import * as PageTree from 'fumadocs-core/page-tree';
import {
  deserializePageTree,
  type SerializedPageTree,
} from 'fumadocs-core/source/client';
import { Callout } from 'fumadocs-ui/components/callout';
import { Lightbox } from 'fumadocs-ui/components/image-zoom';
import { DocsLayout } from 'fumadocs-ui/layouts/docs';
import {
  DocsBody,
  DocsDescription,
  DocsPage,
  DocsTitle,
  EditOnGitHub,
} from 'fumadocs-ui/layouts/docs/page';
import { use, useMemo } from 'react';
import { preload } from 'react-dom';
import { Link } from 'react-router';
import { LLMCopyButton, ViewOptions } from '@/components/ai/page-actions';
import { handlePageFeedback } from '@/components/feedback/actions';
import { BlockFeedbackProvider, Feedback } from '@/components/feedback/client';
import { LastUpdated } from '@/components/last-updated';
import { docsClient } from '@/lib/collections';
import { firstCommitDate, hasFullHistory } from '@/lib/git-dates.server';
import { getLocale, type Locale } from '@/lib/i18n';
import { baseOptions } from '@/lib/layout.shared';
import { faqFromMarkdown, pageBodyMarkdown } from '@/lib/markdown';
import { type DocSeo, docMeta, markdownPath } from '@/lib/seo';
import { buildSidebar } from '@/lib/sidebar.server';
import { contentBlobUrl, contentEditUrl } from '@/lib/site';
import { getOwnPage, isFallback, source } from '@/lib/source';
import { mdxComponents } from '@/mdx-components';
import type { Route } from './+types/docs';

export async function loader({ params }: Route.LoaderArgs) {
  const lang = getLocale(params.lang);
  const slugs = params['*']?.split('/').filter(Boolean) ?? [];
  const page = source.getPage(slugs, lang);
  if (!page) throw new Response('Not found', { status: 404 });

  // A page without a file in this language shows the English page.
  const fallback = isFallback(page, lang);
  const englishUrl = fallback
    ? (getOwnPage(page.slugs, 'en')?.url ?? `/en/docs/${slugs.join('/')}`)
    : undefined;

  // From the docs home to this page, for the BreadcrumbList.
  const breadcrumbs = [
    { name: 'EasyEcs', url: `/${lang}` },
    {
      name: lang === 'zh' ? 'EasyEcs 文档' : 'EasyEcs Docs',
      url: `/${lang}/docs`,
    },
  ];
  // A folder's index page is named after its folder in the sidebar.
  const folderNames = new Map<string, string>();
  const collect = (nodes: PageTree.Node[]) => {
    for (const node of nodes) {
      if (node.type !== 'folder') continue;
      // $id is "<lang>:<folder path>", e.g. "en:guide"
      const folder = node.$id?.slice(node.$id.indexOf(':') + 1);
      if (folder && typeof node.name === 'string')
        folderNames.set(folder, node.name);
      collect(node.children);
    }
  };
  const tree = source.getPageTree(lang);
  collect(tree.children);
  for (let i = 1; i <= slugs.length; i++) {
    const parentSlugs = slugs.slice(0, i);
    const parent = source.getPage(parentSlugs, lang);
    if (parent)
      breadcrumbs.push({
        name: folderNames.get(parentSlugs.join('/')) ?? parent.data.title,
        url: parent.url,
      });
  }

  const lastModified = hasFullHistory ? page.data.lastModified : undefined;
  const own = (l: Locale) => getOwnPage(page.slugs, l)?.url;
  const seo: DocSeo = {
    lang,
    indexable: !fallback,
    url: page.url,
    canonicalUrl: englishUrl,
    title: page.data.title,
    seoTitle: page.data.seoTitle,
    description: page.data.description,
    lastModified:
      lastModified && !Number.isNaN(lastModified.getTime())
        ? lastModified.toISOString()
        : undefined,
    published: firstCommitDate(`content/${page.path}`),
    alternates: { en: own('en'), zh: own('zh') },
    breadcrumbs,
    faq: page.data.faq
      ? faqFromMarkdown(await pageBodyMarkdown(page, lang))
      : undefined,
  };

  const { previous, next } = PageTree.findNeighbour(tree, page.url);
  function footerItem(item?: PageTree.Item) {
    if (!item) return;
    const data = source.getNodePage(item, lang)?.data;
    return {
      url: item.url,
      name: typeof item.name === 'string' ? item.name : data?.title,
      description: data?.description,
    };
  }
  return {
    lang,
    englishUrl,
    path: page.path,
    full: page.data.full,
    footer: { previous: footerItem(previous), next: footerItem(next) },
    // The Markdown copy of a fallback page is the English one.
    markdownUrl: markdownPath(englishUrl ?? page.url),
    seo,
    sidebar: import.meta.env.DEV
      ? await source.serializePageTree(tree)
      : (await buildSidebar(lang)).url,
  };
}

const sidebars = new Map<string, Promise<PageTree.Root>>();

async function readSidebar(url: string, lang: Locale) {
  if (import.meta.env.SSR) {
    const { source } = await import('@/lib/source');
    return deserializePageTree(
      await source.serializePageTree(source.getPageTree(lang)),
    );
  }
  const response = await fetch(url);
  if (!response.ok) throw new Error(`Sidebar ${response.status}: ${url}`);
  return deserializePageTree({
    $fumadocs_loader: 'page-tree',
    data: await response.text(),
  });
}

function useSidebar(sidebar: string | SerializedPageTree, lang: Locale) {
  const value = useMemo(
    () =>
      typeof sidebar === 'string' ? sidebar : deserializePageTree(sidebar),
    [sidebar],
  );
  if (typeof value !== 'string') return value;
  preload(value, { as: 'fetch', crossOrigin: 'anonymous' });
  let tree = sidebars.get(value);
  if (!tree) {
    tree = readSidebar(value, lang);
    sidebars.set(value, tree);
  }
  return use(tree);
}

export function meta({ loaderData }: Route.MetaArgs) {
  if (!loaderData) return [];
  return docMeta(loaderData.seo);
}

/** On a Chinese URL whose page has no Chinese file yet */
function FallbackNotice({ englishUrl }: { englishUrl: string }) {
  return (
    <Callout type="info" title="本页暂无中文版">
      下面是英文原文，中文版正在编写中。
      <Link to={englishUrl} className="font-medium underline">
        打开英文页面
      </Link>
    </Callout>
  );
}

export default function DocsRoute({ loaderData }: Route.ComponentProps) {
  const { sidebar, lang, path, markdownUrl, englishUrl, seo, full, footer } =
    loaderData;
  const page = docsClient.getPage(path);
  if (!page) throw new Error(`Missing MDX page: ${path}`);
  const content = page.load();
  const pageTree = useSidebar(sidebar, lang);
  const { toc } = use(content);
  return (
    <DocsLayout tree={pageTree} {...baseOptions(lang)}>
      <DocsPage toc={toc} full={full} footer={{ items: footer }}>
        <DocsTitle>{seo.title}</DocsTitle>
        <DocsDescription className="mb-0">{seo.description}</DocsDescription>
        <div className="mb-4 flex flex-row items-center gap-2 border-b pt-2 pb-4">
          <LLMCopyButton markdownUrl={markdownUrl} locale={lang} />
          <ViewOptions
            markdownUrl={markdownUrl}
            githubUrl={`${contentBlobUrl}/${path}`}
            locale={lang}
          />
        </div>
        {englishUrl && <FallbackNotice englishUrl={englishUrl} />}
        <DocsBody>
          <Lightbox key={path}>
            <BlockFeedbackProvider>
              <page.body components={mdxComponents} />
            </BlockFeedbackProvider>
          </Lightbox>
        </DocsBody>
        <div className="flex flex-row flex-wrap items-center justify-between gap-4">
          <EditOnGitHub href={`${contentEditUrl}/${path}`} />
          <LastUpdated
            date={seo.lastModified ? new Date(seo.lastModified) : undefined}
            lang={lang}
          />
        </div>
        <Feedback onSendAction={handlePageFeedback} />
      </DocsPage>
    </DocsLayout>
  );
}
