import { initAdvancedSearch } from 'fumadocs-core/search/server';
import type { LoaderFunctionArgs } from 'react-router';
import { searchOptions } from '@/lib/search-index.server';

export async function loader({ params }: LoaderFunctionArgs) {
  const lang = params.file?.replace(/\.json$/, '');
  if (lang !== 'en' && lang !== 'zh')
    throw new Response('Not found', { status: 404 });
  const search = initAdvancedSearch(await searchOptions(lang));
  return Response.json(await search.export());
}
