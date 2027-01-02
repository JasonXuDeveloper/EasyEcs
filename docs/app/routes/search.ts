import type { LoaderFunctionArgs } from 'react-router';
import { searchIndex } from '@/lib/search-index.server';

export async function loader({ params }: LoaderFunctionArgs) {
  const lang = params.file?.replace(/\.json$/, '');
  if (lang !== 'en' && lang !== 'zh')
    throw new Response('Not found', { status: 404 });
  return Response.json(await searchIndex(lang));
}
