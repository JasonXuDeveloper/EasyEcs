/**
 * The static files and the SEO checks, run inside `react-router build` by the
 * `afterBuild` plugin (vite.config.ts): this file is an entry of the server
 * build, so it shares the compiled pages (src/lib/source) with the prerender
 * instead of compiling every page a third time.
 *
 * - `beforePrerender`: draw cards and index the compiled pages on other threads.
 * - `afterPrerender`: the files made from the prerendered pages, then the
 *   checks over the finished build/client (they need the cards).
 */
import {
  drawCards,
  generateStatic,
  writeSearchIndexes,
} from './generate-static';
import { lintSeo } from './lint-seo';

async function buildAssets() {
  await Promise.all([drawCards(), writeSearchIndexes()]);
}

let assets: Promise<void> | undefined;

export function beforePrerender() {
  assets = buildAssets();
  // Awaited after the prerender; a failure before that is not unhandled.
  assets.catch(() => {});
}

export async function afterPrerender() {
  if (!assets) throw new Error('Static assets were not started');
  await Promise.all([generateStatic(), assets]);
  lintSeo();
}
