import { existsSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import * as path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { reactRouter } from '@react-router/dev/vite';
import tailwindcss from '@tailwindcss/vite';
import { fumadocsMdx } from 'fumadocs-mdx/vite';
import { defineConfig, type Plugin } from 'vite';

const root = path.dirname(fileURLToPath(import.meta.url));

/**
 * The search records are only used to build /api/search/{lang}.json.
 */
function serverOnlyPageExports(): Plugin {
  return {
    name: 'easyecs:server-only-page-exports',
    enforce: 'post',
    applyToEnvironment: (environment) => environment.name === 'client',
    transform(code, id) {
      if (!id.includes('.mdx?') || !id.includes('macro_id=')) return;
      return code.replace(
        /^export (?:const|let) (structuredData) = /gm,
        'const $1 = ',
      );
    },
  };
}

interface AfterBuild {
  beforePrerender(): void;
  afterPrerender(): Promise<void>;
}

/**
 * scripts/after-build.ts (the static files, social cards and SEO checks)
 * becomes an entry of the server build and runs in this process, on the
 * modules the prerender loads: the pages are compiled once for everything.
 * Load it in writeBundle to start drawing cards. React Router 8 prerenders
 * in buildApp, so the static files must wait for its post hook.
 *
 * The entry also splits a chunk off the server build, named after it, with
 * the CSS of the components it shares with the docs route. React Router moves
 * server CSS that the client build lacks into the client assets, where no
 * page links it: those files are removed again.
 */
function afterBuild(): Plugin {
  const entry = 'after-build.js';
  const client = path.resolve(root, 'build/client');
  let script: AfterBuild | undefined;
  let serverOnlyCss: string[] = [];
  return {
    name: 'easyecs:after-build',
    apply: 'build',
    enforce: 'post',
    sharedDuringBuild: true,
    applyToEnvironment: (environment) => environment.name === 'ssr',
    buildStart() {
      this.emitFile({
        type: 'chunk',
        id: path.resolve(root, 'scripts/after-build.ts'),
        fileName: entry,
      });
    },
    generateBundle(_, bundle) {
      serverOnlyCss = Object.keys(bundle).filter(
        (file) => file.endsWith('.css') && !existsSync(path.join(client, file)),
      );
    },
    writeBundle: {
      order: 'pre',
      async handler({ dir = '' }) {
        script = await import(pathToFileURL(path.join(dir, entry)).href);
        script?.beforePrerender();
      },
    },
    buildApp: {
      order: 'post',
      async handler() {
        for (const file of serverOnlyCss)
          rmSync(path.join(client, file), { force: true });
        if (!script) throw new Error('The static build entry did not load');
        await script.afterPrerender();
      },
    },
  };
}

/**
 * The release the docs describe: the newest "## X.Y.Z" section of the changelog, which is written for the coming
 * release before it is cut (docs/AGENTS.md), shown as major.minor.
 */
function docsVersion() {
  const changelog = readFileSync(
    path.join(root, 'content/changelog.mdx'),
    'utf8',
  );
  const match = /^## (\d+)\.(\d+)\.\d+/m.exec(changelog);
  if (!match)
    throw new Error('content/changelog.mdx has no "## X.Y.Z" section');
  return `${match[1]}.${match[2]}`;
}

/** The analyzer's rules (EECS002…), counted in the generator's source, so the site never states a stale count */
function analyzerRules() {
  const dir = path.join(root, '../src/EasyEcs.Generator');
  const ids = new Set<string>();
  for (const file of readdirSync(dir, { recursive: true }) as string[]) {
    if (!file.endsWith('.cs') || /(^|[\\/])(bin|obj)[\\/]/.test(file)) continue;
    const source = readFileSync(path.join(dir, file), 'utf8');
    for (const match of source.matchAll(/"(EECS\d{3})"/g)) ids.add(match[1]);
  }
  if (ids.size === 0)
    throw new Error('No analyzer rules found in src/EasyEcs.Generator');
  return ids.size;
}

// `--mode scripts`: the scripts in scripts/ (run with vite-node) only load the
// content, compiled without diagrams or highlighting (source.config.ts).
export default defineConfig(({ mode }) => {
  if (mode === 'scripts') process.env.DOCS_CONTENT_ONLY = '1';
  const mdx = fumadocsMdx({ macro: { include: 'src/lib/collections.ts' } });
  return {
    plugins:
      mode === 'scripts'
        ? [mdx]
        : [
            mdx,
            serverOnlyPageExports(),
            tailwindcss(),
            reactRouter(),
            afterBuild(),
          ],
    build: { reportCompressedSize: false },
    define: {
      __DOCS_VERSION__: JSON.stringify(docsVersion()),
      __ANALYZER_RULES__: JSON.stringify(analyzerRules()),
    },
    optimizeDeps:
      mode === 'scripts' ? { noDiscovery: true, include: [] } : undefined,
    resolve: {
      alias: {
        '@': path.resolve(root, 'src'),
      },
    },
  };
});
