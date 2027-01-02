/**
 * Site-wide facts used by the page metadata, the structured data (JSON-LD),
 * the sitemap, robots.txt and llms.txt. Change the domain here only.
 */
import type { Locale } from './i18n';

export const siteUrl = 'https://ecs.xgamedev.net';
export const siteName = 'EasyEcs';

export const githubUrl = 'https://github.com/JasonXuDeveloper/EasyEcs';
/** The docs live in the library's repository, under docs/ */
export const docsRepoUrl = githubUrl;
/** The content folder on GitHub: edit links and "Open in GitHub" */
export const contentBlobUrl = `${githubUrl}/blob/master/docs/content`;
export const contentEditUrl = `${githubUrl}/edit/master/docs/content`;
export const nugetUrl = 'https://www.nuget.org/packages/EasyEcs';
/** The fixed part of the bindings, one package per registry */
export const bindingUrls = [
  `${nugetUrl}.Native`,
  `${nugetUrl}.Templates`,
  'https://crates.io/crates/easyecs',
  'https://crates.io/crates/easyecs-sys',
  'https://www.npmjs.com/package/easyecs-native',
  'https://pkg.go.dev/github.com/JasonXuDeveloper/EasyEcs/bindings/go/easyecs/v4',
];
export const licenseUrl = `${githubUrl}/blob/master/LICENSE`;
export const author = {
  name: 'Jason Xu',
  url: 'https://github.com/JasonXuDeveloper',
};

declare const __DOCS_VERSION__: string;

/** The release the docs describe: major.minor of the changelog's newest section (vite.config.ts) */
export const docsVersion = __DOCS_VERSION__;

declare const __ANALYZER_RULES__: number;

/** How many rules the analyzer has: the EECS ids in src/EasyEcs.Generator (vite.config.ts) */
export const analyzerRules = __ANALYZER_RULES__;
export const installCommand = 'dotnet add package EasyEcs';
export const skillCommand = 'npx skills add JasonXuDeveloper/EasyEcs';

/** BCP 47 tags: `<html lang>`, hreflang, JSON-LD inLanguage */
export const languageTag: Record<Locale, string> = {
  en: 'en',
  zh: 'zh-CN',
};
/** Open Graph og:locale */
export const ogLocale: Record<Locale, string> = {
  en: 'en_US',
  zh: 'zh_CN',
};

/**
 * Search engine verification codes, read at build time from Vite env
 * variables (set them on the Cloudflare Pages project). Empty ones are not
 * rendered. See docs/AGENTS.md, "SEO and GEO".
 */
export const siteVerification = {
  google: import.meta.env.VITE_GOOGLE_SITE_VERIFICATION as string | undefined,
  bing: import.meta.env.VITE_BING_SITE_VERIFICATION as string | undefined,
  baidu: import.meta.env.VITE_BAIDU_SITE_VERIFICATION as string | undefined,
};

/**
 * One-paragraph definition of EasyEcs, quoted by llms.txt and the JSON-LD.
 * Keep it true to the EasyEcs repository (README, src/EasyEcs.Core/EasyEcs.Core.csproj,
 * Directory.Build.props) and to the docs.
 */
export const productSummary: Record<Locale, string> = {
  en: 'EasyEcs is an open-source C# Entity Component System (ECS) for game servers, Godot 4 .NET games and simulations on .NET 10+. Write rules in plain C# with an optional AI agent skill and built-in compile-time checks. EasyEcs generates SIMD loops for suitable methods, fuses compatible passes and adapts parallel work to its measured cost. Updates allocate nothing after warm-up. It includes bulk updates, change tracking, spatial queries, grids, snapshots and saves.',
  zh: 'EasyEcs 是开源的 C# 实体组件系统（ECS），适用于 .NET 10 及以上版本的游戏服务器、Godot 4 .NET 游戏和模拟。用普通 C# 写规则，编译时有分析器检查，也可以给 AI 编程助手安装官方技能。EasyEcs 为适合的计算生成 SIMD 循环，合并兼容的遍历，并按实测开销调度并行任务。预热后更新不产生 GC 垃圾。内置批量操作、变更追踪、空间查询、网格、快照和存档。',
};
