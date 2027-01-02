import { prerender } from 'react-dom/static';
import { type EntryContext, ServerRouter } from 'react-router';

export const streamTimeout = 5_000;

export default async function handleRequest(
  request: Request,
  status: number,
  headers: Headers,
  context: EntryContext,
) {
  if (request.method === 'HEAD') return new Response(null, { status, headers });

  const { prelude, postponed } = await prerender(
    <ServerRouter context={context} url={request.url} />,
    {
      signal: AbortSignal.any([
        request.signal,
        AbortSignal.timeout(streamTimeout + 1000),
      ]),
      progressiveChunkSize: Number.POSITIVE_INFINITY,
      onError(error) {
        status = 500;
        console.error(error);
      },
    },
  );
  if (postponed) throw new Error(`Incomplete static page: ${request.url}`);
  headers.set('Content-Type', 'text/html; charset=utf-8');
  return new Response(prelude, { status, headers });
}
