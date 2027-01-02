import { readFile } from 'node:fs/promises';
import { getHighlighter } from 'fumadocs-core/highlight';
import { Card, Cards } from 'fumadocs-ui/components/card';
import { CodeBlock, Pre } from 'fumadocs-ui/components/codeblock';
import { HomeLayout } from 'fumadocs-ui/layouts/home';
import {
  ArrowRight,
  BookOpen,
  Bot,
  Check,
  ChevronDown,
  Cpu,
  Grid3x3,
  History,
  Layers,
  type LucideIcon,
  Network,
  Plug,
  Radar,
  Recycle,
  ShieldCheck,
  Stamp,
  Waypoints,
  Zap,
} from 'lucide-react';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { type Bar, Bars } from '@/components/bars';
import { Count } from '@/components/count';
import {
  type BenchNumber,
  bench,
  benchNumber,
  crowdTimes,
  formatRatio,
  formatTime,
  libraryName,
  peerLabel,
  peers,
  sourceLine,
} from '@/lib/benchmarks';
import { cn } from '@/lib/cn';
import {
  type FeatureResult,
  featureComparison,
  featureCounts,
  serverHeadline,
} from '@/lib/feature-comparison';
import { getLocale, type Locale } from '@/lib/i18n';
import { baseOptions } from '@/lib/layout.shared';
import { homeMeta } from '@/lib/seo';
import {
  analyzerRules,
  docsVersion,
  githubUrl,
  installCommand,
  skillCommand,
} from '@/lib/site';
import { button, surface } from '@/lib/ui';
import type { Route } from './+types/home';

/* ------------------------------------------------------------------ */
/* Numbers (src/data/bench.json through src/lib/benchmarks.ts)         */
/* ------------------------------------------------------------------ */

const num = (key: string) => benchNumber(key);
const text = (n: BenchNumber | undefined) => n?.text ?? '—';

const oneWorld = num('tick.oneWorld');
const fourWorlds = num('tick.fourWorlds');
const battle = num('tick.battle');
const perEntity = num('forEach.perEntity');
const rawArray = num('rawArray.perEntity');
const tickAlloc = num('tick.oneWorld.alloc');
const zeroAlloc = tickAlloc?.value === 0;

/** The peers of the headline tick, fastest first */
const peerList = peers();
/** "EasyEcs 4.1 1.79 ms, Friflo.Engine.ECS 3.6 1.96 ms, ..." */
const peerTimes = (zh: boolean) =>
  peerList
    .map(
      (p) => `${peerLabel(p.method, docsVersion)} ${formatTime(p.row.meanNs)}`,
    )
    .join(zh ? '，' : ', ');

/** The head-to-head comparisons, the biggest lead first (src/lib/feature-comparison.ts) */
const leads = featureComparison('lead');
const counts = featureCounts();
/** "saves 30×, bulk changes 15× and spawning 2.75×" */
const leadList = (zh: boolean, n = 3) => {
  const parts = leads
    .slice(0, n)
    .map((l) => `${l.short[zh ? 'zh' : 'en']} ${formatRatio(l.ratio)}`);
  if (zh) return parts.join('、');
  return parts.length > 1
    ? `${parts.slice(0, -1).join(', ')} and ${parts[parts.length - 1]}`
    : parts.join('');
};
/** "146\u00a0μs": a time that does not break across lines */
const time = (ns: number) => formatTime(ns).replace(' ', '\u00a0');
/** The lead figure under the hero: the biggest lead; the cards under it show the next ones */
const topLead = leads[0];
/** The comparison the home page's code sample is: burn or recover, clamped, with a total */
const burnLead = featureComparison().find(
  (l) => l.anchor === 'conditional-arithmetic',
);
/** Every other clear lead (the other library takes at least `leadRatio` times as long), biggest first */
const nextLeads = leads.slice(1);
/** How many of them show at once; the rest open on a click (still in the HTML) */
const shownLeads = 2;
/** "Friflo" -> "Friflo.Engine.ECS 3.6", with the version the comparison ran */
const versioned = (library: string) => peerLabel(library, docsVersion);
/** "Friflo.Engine.ECS 3.6, Arch 2.1 and DefaultEcs 0.17" */
const rivalNames = (zh: boolean) => {
  const names = peerList.filter((p) => !p.ours).map((p) => versioned(p.method));
  if (zh) return names.join('、');
  return names.length > 1
    ? `${names.slice(0, -1).join(', ')} and ${names[names.length - 1]}`
    : names.join('');
};

/**
 * The speed-ups behind the numbers, each as "how much faster than the alternative": a ratio of two rows of one
 * benchmark class, computed from the data so the copy never carries a number.
 */
const N100k = { Entities: '100000' };

function speedup(
  name: string,
  fast: string,
  slow: string,
  params: Record<string, string> = {},
) {
  const a = bench(name, fast, params);
  const b = bench(name, slow, params);
  return a && b && a.meanNs > 0 ? formatRatio(b.meanNs / a.meanNs) : '—';
}

const speed = {
  // the method against the same loop written with Vector<float> over Friflo's spans
  simd: speedup(
    'OperationBenchmark',
    'EasyEcs_Iterate2',
    'Friflo_Iterate2Simd',
    N100k,
  ),
  jobs: speedup('MicroBenchmarks', 'ForEachIterate', 'QueryIterate'),
  columns: speedup('MicroBenchmarks', 'ForEachSystemWrite', 'RawArrayWrite'),
  presence: speedup(
    'OperationBenchmark',
    'EasyEcs_Toggle',
    'Friflo_Toggle',
    N100k,
  ),
  ticks: speedup(
    'ChangeTrackingComparison',
    'EasyEcs_Changed',
    'EasyEcs_Scan',
    { Written: '10' },
  ),
  bulk: speedup(
    'BulkChangeComparison',
    'EasyEcs_SetAllRemoveAll',
    'Arch_AddRemoveByQuery',
  ),
  worlds:
    oneWorld && fourWorlds && fourWorlds.value > 0
      ? formatRatio(oneWorld.value / fourWorlds.value)
      : '—',
};

/* ------------------------------------------------------------------ */
/* Copy                                                                */
/* ------------------------------------------------------------------ */

interface Feature {
  icon: LucideIcon;
  title: string;
  text: string;
  href: string;
}

interface Faq {
  question: string;
  answer: string;
  /** A docs page that answers the question in depth, without the /{lang}/docs prefix */
  more?: { text: string; href: string };
}

interface Copy {
  description: string;
  headline: string;
  headlineAccent: string;
  /** The short paragraph under the h1 */
  lede: string;
  definition: string;
  start: string;
  github: string;
  demo: string;
  /** Over the lead figure: "Biggest lead, vs DefaultEcs" */
  statLabel: (library: string) => string;
  /** The lead figure's claim: what is measured, both times */
  statClaim: (lead: FeatureResult) => string;
  /** After a ratio: "faster" */
  faster: string;
  leadsTitle: string;
  /** Opens the leads past the first `shownLeads` */
  moreLeads: (count: number) => string;
  whatTitle: string;
  facts: { term: string; detail: string; mono?: boolean }[];
  numbersTitle: string;
  numbers: { label: string; value: string; note: string }[];
  numbersNote: string;
  numbersLink: string;
  codeTitle: string;
  codeText: string;
  /** Over the two halves of the code sample */
  codeYours: string;
  codeGenerated: string;
  /** Beside the bars under the code sample: the same rule measured in every library */
  codeResult: string;
  howTitle: string;
  howText: string;
  steps: { title: string; text: string; code: string }[];
  /** The link from the lead cards to the comparison page */
  compareLink: string;
  speedTitle: string;
  speedText: string;
  speedLink: string;
  speed: { title: string; text: string; metric: string; note: string }[];
  featuresTitle: string;
  featuresText: string;
  features: Feature[];
  serversTitle: string;
  serversText: string;
  serverPoints: string[];
  faqTitle: string;
  faq: Faq[];
  allFaq: string;
  ctaTitle: string;
  ctaText: string;
  ctaStart: string;
  ctaExample: string;
  ai: string;
}

const heroCode = `public record struct Burn(int Phase, float Damage) : IComponent;
public record struct Health(float Value) : IComponent;
public partial struct Burned : ISingletonComponent
{
    [Sum] public int Units;
}

[EcsSystem]
public ref struct BurnSystem
{
    [ForEach]
    static void Tick(ref Burn burn, ref Health health,
                     ref Reduce<Burned> burned)
    {
        if (++burn.Phase == 3) burn.Phase = 0;
        if (burn.Phase == 0)           // one tick in three
        {
            health.Value = Math.Max(health.Value - burn.Damage, 0);
            burned.Value.Units++;
        }
        else
            health.Value = Math.Min(health.Value + 2, 100);
    }
}`;

/**
 * What the generator writes for `Tick` above, as it runs with AVX-512: the loop of the generated file
 * (EmitCompilerGeneratedFiles) with its lane types written as the Vector512 calls they are (LaneKernel.cs), the locals
 * named after what they hold, the two selects of the if and its else written as one, and the constants' setup and the casts between int and float lanes left out
 * (docs/WRITING.md, "Generated code"). Refresh it when the generator changes this form (audit-docs).
 * ConditionalComparison measures the same rule in every library.
 */
const vectorCode = `// Each step takes 16 units
for (; i < end; i += Vector512<float>.Count)
{
    Load2(ref burns, i, out var phase, out var damage);
    var health = Vector512.LoadUnsafe(ref healths, i);

    // if (++phase == 3) phase = 0
    phase = phase + one;
    phase = Vector512.ConditionalSelect(
        Vector512.Equals(phase, three), zero, phase);

    // if (phase == 0): a mask, not a branch
    var burning = Vector512.Equals(phase, zero);
    var hurt = Vector512.Max(health - damage, none);
    var healed = Vector512.Min(health + two, full);
    health = Vector512.ConditionalSelect(burning, hurt, healed);
    units = units - burning;   // a set lane is -1

    Store2(phase, damage, ref burns, i);
    health.StoreUnsafe(ref healths, i);
}
burned.Units += Vector512.Sum(units);`;

const stepCode = [
  `public record struct Position(float X, float Y) : IComponent;
public record struct Velocity(float X, float Y) : IComponent;
public struct Stunned : IComponent;            // a tag`,
  `[EcsSystem]
public ref struct MovementSystem
{
    [ForEach, Without<Stunned>]
    static void Move(ref Position p, in Velocity v)
        => p = new(p.X + v.X, p.Y + v.Y);
}`,
  `using var world = new World();
world.AddSystem<MovementSystem>();
world.CreateEntity(new Position(0, 0), new Velocity(1, 0));
world.Update();                                // one tick, no garbage`,
];

const copy: Record<Locale, Copy> = {
  en: {
    description:
      'A high-performance C# ECS for .NET 10+ game servers, Godot 4 and simulations. Compare benchmarks, try automatic SIMD or install the official AI agent skill.',
    headline: 'High-performance C# ECS',
    headlineAccent:
      'Less boilerplate, with an official skill to get your AI agent started',
    lede: 'Write game rules in plain C#. EasyEcs generates SIMD loops where possible, combines compatible passes and sizes parallel jobs based on measured cost.',
    definition:
      'EasyEcs is an open-source Entity Component System for .NET 10+. Components are plain C# structs. A method’s parameters tell EasyEcs which entities to visit and what it can read or change. You can test movement without running combat or connecting a game client.',
    start: 'Get started',
    github: 'View on GitHub',
    demo: 'Live particle demo',
    statLabel: (library) =>
      `Biggest lead, against the fastest of the others (${library})`,
    statClaim: (l) =>
      `${l.label.en}: ${time(l.ours.meanNs)} with EasyEcs, ${time(l.versus.row.meanNs)} with ${libraryName(l.versus.library)}.`,
    faster: 'faster',
    leadsTitle: 'The next biggest leads',
    moreLeads: (count) => `Show the other ${count} clear leads`,
    whatTitle: 'What is EasyEcs?',
    facts: [
      { term: 'Install', detail: installCommand, mono: true },
      {
        term: 'Runs on',
        detail:
          'Any process on .NET 10 or later: game servers, Godot 4 .NET games, simulations, tools and tests. Not Unity yet.',
      },
      {
        term: 'Compared with',
        detail: `${rivalNames(false)}: faster in ${counts.ahead} of ${counts.total} head-to-head benchmarks`,
      },
      {
        term: 'Ships with',
        detail: `The source generator, ${analyzerRules} analyzer rules and their code fixes, in one NuGet package`,
      },
      { term: 'License', detail: 'MIT, open source on GitHub' },
    ],
    numbersTitle: 'One server tick, measured',
    numbers: [
      {
        label: 'Four worlds, one per thread',
        value: text(fourWorlds),
        note: '4 × 25,000 entities',
      },
      {
        label: 'Battle server, most features',
        value: text(battle),
        note: '100,000 units, parallel, replication, indexes',
      },
      {
        label: '[ForEach] write',
        value: text(perEntity),
        note: `per entity; a plain loop over two arrays takes ${text(rawArray)}`,
      },
      {
        label: 'Garbage per update',
        value: text(tickAlloc),
        note: '100,000 entities, after warm-up: nothing for the GC to collect',
      },
    ],
    numbersNote: `Entities spawn, die, gain and lose components every tick. ${sourceLine(false)}`,
    numbersLink: 'What the tick simulates',
    codeTitle: 'Another example: burn damage, healing and a count',
    codeText:
      'An if, two limits and a count: the kind of rule a compiler usually leaves as a branch per unit. The build turns it into a loop without branches that works on up to 16 units at once and counts them on the way, with the same results bit for bit.',
    codeYours: 'You write',
    codeGenerated: 'What runs with AVX-512 (simplified)',
    codeResult:
      "The same rule over 100,000 units, measured in every library. Friflo's bar is a vector loop written by hand, masks and all; Arch and DefaultEcs run a plain loop, one unit at a time.",
    howTitle: 'You write the logic. The generator writes the plumbing.',
    howText:
      'Systems cooperate only through the data they write, so each one does one job and can be read, tested and reordered on its own.',
    steps: [
      {
        title: 'Describe the data',
        text: 'Components are plain structs. Tags are empty structs; singletons hold per-world state. No base classes, no registration.',
        code: stepCode[0],
      },
      {
        title: 'Skip stunned units',
        text: 'Add Without<Stunned> to the method. The movement formula stays the same, and the unit moves again when the tag is removed.',
        code: stepCode[1],
      },
      {
        title: 'Tick the world',
        text: 'The host owns the world. Systems run in registration order unless [UpdateBefore] or [UpdateAfter] say otherwise.',
        code: stepCode[2],
      },
    ],
    compareLink: "Full comparison, including where we're not ahead",
    featuresTitle: 'Everything a long-running simulation needs',
    featuresText: 'A world pays only for what it uses.',
    features: [
      {
        icon: Zap,
        title: 'SIMD from plain methods',
        text: 'A [ForEach] method for one entity runs over up to 16 at once, with the same results bit for bit. The analyzer says why when a method cannot.',
        href: 'guide/performance/vector-loops',
      },
      {
        icon: Recycle,
        title: 'Allocation-free updates',
        text: 'Reserve room before a spawn wave. After warm-up, updates, queries and structural changes reuse memory instead of creating garbage.',
        href: 'performance',
      },
      {
        icon: Layers,
        title: 'Immediate structural changes',
        text: 'Add, remove, spawn and destroy in the middle of a pass, with no command buffer to flush. Toggling a status flips a presence bit; the entity stays put.',
        href: 'guide/changes/structural-changes',
      },
      {
        icon: Radar,
        title: 'Change tracking built in',
        text: '[Changed<T>] visits only the rows written since a system last ran, writes through ref included. [Removed<T>] finds the entities that lost a component.',
        href: 'guide/changes/change-tracking',
      },
      {
        icon: ShieldCheck,
        title: 'Checks as you type',
        text: 'The analyzer flags shared writes in parallel code and explains missed SIMD opportunities. Many diagnostics include a code fix.',
        href: 'guide/help/analyzer',
      },
      {
        icon: Cpu,
        title: 'Adaptive parallelism',
        text: 'Run independent systems together or split a heavy method across cores. EasyEcs measures the work to size each chunk and can keep small jobs on one thread.',
        href: 'guide/performance/threading',
      },
      {
        icon: Waypoints,
        title: 'Neighbor pairs',
        text: 'With a [Neighbor] parameter a method runs for every pair of entities within a distance. The generator keeps the rows sorted by position and writes the search.',
        href: 'guide/performance/pairs',
      },
      {
        icon: Grid3x3,
        title: 'Water, light and heat',
        text: 'Write the rule for one cell. EasyEcs handles tile boundaries and can skip tiles that have settled until a nearby change wakes them.',
        href: 'guide/performance/grids',
      },
      {
        icon: Network,
        title: 'Indexes, relations, hierarchy',
        text: 'Find entities by value, follow links both ways, walk children and cascade destroys. Every Set keeps them current.',
        href: 'guide/data/indexes-and-relations',
      },
      {
        icon: Stamp,
        title: 'Prefabs outside the world',
        text: 'A prefab is a recipe that belongs to no world, so no query has to filter templates out. Instantiate spawns a whole wave in one pass.',
        href: 'guide/basics/prefabs',
      },
      {
        icon: History,
        title: 'Snapshots, saves, migration',
        text: 'Roll back a simulation, save it or move entities between worlds. Without structural changes, a reused snapshot skips untouched rows of tracked components and copies untracked columns in full.',
        href: 'guide/saves/snapshots',
      },
      {
        icon: Plug,
        title: 'C, Rust, Node and Go',
        text: 'EasyEcs.Native publishes a world as a C shared library, and the build writes the bindings. The program that calls it needs no .NET installed.',
        href: 'guide/production/interop',
      },
    ],
    speedTitle: 'Why it is fast',
    speedText:
      'Gravity and movement can stay in separate methods. If they visit the same entities and the order is safe, EasyEcs can run both in one pass.',
    speedLink: 'How each one works',
    speed: [
      {
        title: 'SIMD over whole columns',
        text: 'Write a [ForEach] method for one entity; the generator runs it over as many at once as the CPU allows.',
        metric: speed.simd,
        note: "two-component update: your method vs hand-written SIMD on Friflo's spans",
      },
      {
        title: 'Struct jobs, not delegates',
        text: 'A pass runs as a struct the JIT inlines: no delegate, no enumerator, no virtual call per entity, for [ForEach] methods and the jobs you write.',
        metric: speed.jobs,
        note: 'a struct job vs a foreach over Query, same work',
      },
      {
        title: '64-byte aligned columns',
        text: 'Each component is its own column, aligned to the cache line and walked front to back, so a vector loop loads it straight into registers.',
        metric: speed.columns,
        note: 'a [ForEach] addition vs a plain loop over two arrays',
      },
      {
        title: 'Presence bits',
        text: 'Adding a status back that an entity lost flips a bit in its row; the entity never moves between tables.',
        metric: speed.presence,
        note: 'toggling a status vs Friflo',
      },
      {
        title: 'Change-tick summaries',
        text: 'Write ticks are summarized per 64 rows and per 4,096 rows, so [Changed<T>] skips everything nobody wrote.',
        metric: speed.ticks,
        note: '10 of 100,000 written, vs a scan',
      },
      {
        title: 'Whole words of rows',
        text: 'SetAll and RemoveAll change 64 rows per step through presence bits instead of moving each entity.',
        metric: speed.bulk,
        note: 'stun 100,000 and lift it, vs Arch',
      },
      {
        title: 'One world per core',
        text: 'Worlds share nothing, so one world per thread scales without locks; parallel systems and [ForEach] use the cores of one world.',
        metric: speed.worlds,
        note: 'four worlds vs one, same 100,000 entities',
      },
      {
        title: 'Zero allocation',
        text: 'Pooled, pinned, recycled: after warm-up an update allocates nothing, and a unit test fails the build if it ever does.',
        metric: zeroAlloc ? '0 B' : text(tickAlloc),
        note: 'of garbage per update, enforced in CI',
      },
    ],
    serversTitle: 'Made for processes that run for months',
    serversText:
      'One owner thread per world and one world per thread: game servers, simulations and other real-time backends scale across cores without locks in your code.',
    serverPoints: [
      'Entity ids are recycled behind version-checked handles, so a stale handle never reaches the wrong entity.',
      'Memory is bounded by the peak entity count; tables can be compacted while the server runs.',
      'A structural change from the wrong thread throws, or is reported at compile time, instead of corrupting the tables.',
      'Plugin types unload with their collectible AssemblyLoadContext, so game logic can be hot-reloaded.',
    ],
    faqTitle: 'Questions about EasyEcs and ECS in C#',
    faq: [
      {
        question: 'Can I use EasyEcs with my AI coding agent?',
        answer: `Yes. Run ${skillCommand} in your project for agents that support Agent Skills. For other assistants, share the Markdown docs. The analyzer checks both handwritten and AI-generated C# at build time.`,
        more: { text: 'Set up your agent', href: 'ai#agent-skill' },
      },
      {
        question: 'What is an Entity Component System (ECS)?',
        answer:
          'An Entity Component System is a way to structure a program around data. Entities are ids, components are plain data attached to entities, and systems are the logic that runs over every entity with a given set of components. Systems cooperate only through the data they write, so each does one job and can be tested and reordered on its own. EasyEcs is an archetype ECS: entities with the same set of components share a table whose columns are walked front to back.',
        more: { text: 'What is an ECS?', href: 'what-is-ecs' },
      },
      {
        question: 'What is the fastest ECS for C# and .NET?',
        answer: `It depends on the work. The EasyEcs repository measures it against Friflo.Engine.ECS, Arch and DefaultEcs in ${counts.total} head-to-head benchmarks with BenchmarkDotNet on .NET 10, each library doing the same work its own idiomatic way, with identical results checked in setup. EasyEcs is faster in ${counts.ahead} of them. Its biggest leads over the next-fastest library: ${leadList(false, 5)}. On the full 100,000-entity server tick: ${peerTimes(false)}.`,
        more: {
          text: 'Comparison with Friflo, Arch and DefaultEcs',
          href: 'comparison',
        },
      },
      {
        question:
          'How is EasyEcs different from Arch, Friflo.Engine.ECS and DefaultEcs?',
        answer: `Structural changes apply immediately, even in the middle of a query, so there is no command buffer to flush. A [ForEach] method over numbers runs as a vector loop without any SIMD code of yours, and ${analyzerRules} analyzer rules check your systems at compile time. Change tracking, removal detection, prefabs, value indexes, relations and in-memory snapshots are built in. The other three run on Unity and older runtimes; Friflo also offers events and JSON serialization, and DefaultEcs reactive sets and serializers.`,
        more: { text: 'Which library to pick', href: 'comparison' },
      },
      {
        question: 'Does EasyEcs allocate memory during updates?',
        answer: `No. After warm-up, updates, queries and structural changes allocate 0 bytes, and a unit test enforces that budget on every run.${zeroAlloc ? ' So EasyEcs never causes a garbage collection while your game or server runs.' : ''}`,
        more: { text: 'Performance guide', href: 'performance' },
      },
      {
        question: 'Does EasyEcs work with Unity or Godot?',
        answer:
          'Godot, yes: a Godot 4 .NET project that targets net10.0 runs EasyEcs, generator and analyzer included, and a Godot sample in the repository runs in CI. Unity, not yet: it runs C# on Mono and IL2CPP, which lack the .NET 10 features EasyEcs is built on, and Unity support is on the roadmap. For Unity or older runtimes today, Friflo.Engine.ECS, Arch and DefaultEcs are the alternatives.',
        more: { text: 'Unity and Godot', href: 'faq#unity-godot' },
      },
      {
        question: 'How do I install EasyEcs?',
        answer: `Run "${installCommand}" in a project targeting .NET 10 or later. The NuGet package includes the source generator, the analyzer and its code fixes; nothing else needs to be registered. To start from a laid-out server project instead, run "dotnet new install EasyEcs.Templates" and "dotnet new easyecs".`,
        more: { text: 'Getting started', href: 'getting-started' },
      },
      {
        question: 'Is EasyEcs free and open source?',
        answer:
          'Yes. EasyEcs is open source under the MIT license, and its source, tests and benchmarks are on GitHub.',
      },
    ],
    allFaq: 'All design questions',
    ctaTitle: 'Build a simulation with 1,000 moving units',
    ctaText:
      'The tutorial walks through entities, components, queries, systems, singletons and the update loop, one runnable step at a time.',
    ctaStart: 'Read the tutorial',
    ctaExample: 'See a full battle server',
    ai: 'Set up your AI agent',
  },
  zh: {
    description:
      'EasyEcs 是面向游戏服务器、Godot 4 和模拟的高性能 C# ECS 框架。查看 .NET 10 性能对比、自动 SIMD 示例，或安装官方 AI 编程技能。',
    headline: '高性能 C# ECS',
    headlineAccent: '少写样板代码，AI 也能快速上手',
    lede: '用普通 C# 写游戏逻辑。EasyEcs 为适合的计算生成 SIMD 循环，能合并的遍历只走一遍，并根据实际开销调整并行任务的大小。',
    definition:
      'EasyEcs 是面向 .NET 10 及以上版本的开源实体组件系统。组件就是普通的 C# 结构体。看方法参数就知道它处理哪些实体、读什么、改什么。要测试移动规则，不用启动战斗系统，也不用接入游戏客户端。',
    start: '快速开始',
    github: '在 GitHub 上查看',
    demo: '在线粒子演示',
    statLabel: (library) => `领先最多的一项，对比其余库中最快的 ${library}`,
    statClaim: (l) =>
      `${l.label.zh}：EasyEcs 用时 ${time(l.ours.meanNs)}，${libraryName(l.versus.library)} 要 ${time(l.versus.row.meanNs)}。`,
    faster: '更快',
    leadsTitle: '领先幅度紧随其后的项目',
    moreLeads: (count) => `展开其余 ${count} 项明显领先`,
    whatTitle: 'EasyEcs 是什么？',
    facts: [
      { term: '安装', detail: installCommand, mono: true },
      {
        term: '运行环境',
        detail:
          '任何运行 .NET 10 及以上版本的进程：游戏服务器、Godot 4 .NET 游戏、模拟、工具与测试。暂不支持 Unity。',
      },
      {
        term: '对比',
        detail: `${rivalNames(true)}：${counts.total} 项正面对比中 ${counts.ahead} 项更快`,
      },
      {
        term: '包含',
        detail: `源生成器、${analyzerRules} 条分析器规则及代码修复，都在同一个 NuGet 包里`,
      },
      { term: '协议', detail: 'MIT，在 GitHub 上开源' },
    ],
    numbersTitle: '一个服务器 tick 的实测耗时',
    numbers: [
      {
        label: '4 个 World，每线程一个',
        value: text(fourWorlds),
        note: '4 × 2.5 万实体',
      },
      {
        label: '战斗服示例，大部分功能',
        value: text(battle),
        note: '10 万单位，含并行、同步、索引',
      },
      {
        label: '[ForEach] 写入',
        value: text(perEntity),
        note: `每个实体；两个普通数组上的循环要 ${text(rawArray)}`,
      },
      {
        label: '每次更新产生的垃圾',
        value: text(tickAlloc),
        note: '10 万实体，预热之后：GC 没有东西要回收',
      },
    ],
    numbersNote: `每个 tick 都有实体生成、死亡、增减组件。${sourceLine(true)}`,
    numbersLink: '这个 tick 模拟了什么',
    codeTitle: '再看一个例子：灼烧、回血和计数',
    codeText:
      '一个 if、两个上下限、一个计数：这样的规则，编译器通常会给每个单位留一次分支。构建时它变成没有分支的循环，一次最多处理 16 个单位，边算边数，结果逐位一致。',
    codeYours: '你写的',
    codeGenerated: 'AVX-512 上实际运行的循环（简化过）',
    codeResult:
      '同样的规则，10 万个单位，每个库都测过。Friflo 那条是手写的向量循环，掩码都得自己写；Arch 和 DefaultEcs 跑的是普通循环，一次处理一个单位。',
    howTitle: '你写业务逻辑，样板代码交给生成器',
    howText:
      '系统之间只通过数据协作，每个系统只做一件事，可以单独阅读、测试和调整顺序。',
    steps: [
      {
        title: '定义数据',
        text: '组件是普通结构体，空结构体就是标签，单例存放 World 级别的状态。不用继承基类，也不用注册。',
        code: stepCode[0],
      },
      {
        title: '跳过被击晕的单位',
        text: '加上 Without<Stunned> 就行，移动公式不用改。眩晕标记一去掉，单位下一次更新就能继续移动。',
        code: stepCode[1],
      },
      {
        title: '驱动 World',
        text: 'World 由宿主持有。系统按注册顺序运行，除非用 [UpdateBefore] 或 [UpdateAfter] 指定先后。',
        code: stepCode[2],
      },
    ],
    compareLink: '完整对比，包括我们没有领先的项目',
    featuresTitle: '长时间运行的模拟需要的，都在这里',
    featuresText: 'World 只为用到的功能付开销。',
    features: [
      {
        icon: Zap,
        title: '普通方法，SIMD 速度',
        text: '按一个实体写的 [ForEach] 方法，运行时一次最多处理 16 个，结果逐位一致。哪个方法没能向量化，分析器会说明原因。',
        href: 'guide/performance/vector-loops',
      },
      {
        icon: Recycle,
        title: '更新时不产生垃圾',
        text: '刷怪前可以先预留容量。预热后，更新、查询和结构变更都复用已有内存，不产生 GC 垃圾。',
        href: 'performance',
      },
      {
        icon: Layers,
        title: '结构变更立即生效',
        text: '遍历途中也能增删组件、创建销毁实体，没有命令缓冲要提交。切换状态只翻转一个存在位，实体原地不动。',
        href: 'guide/changes/structural-changes',
      },
      {
        icon: Radar,
        title: '内置变更追踪',
        text: '[Changed<T>] 只访问系统上次运行后被写过的行，经 ref 的写入也算。[Removed<T>] 找出失去某个组件的实体。',
        href: 'guide/changes/change-tracking',
      },
      {
        icon: ShieldCheck,
        title: '写代码时就能发现问题',
        text: '并行代码写了共享数据、方法没法生成 SIMD 循环，分析器会指出原因。许多问题还可以直接在编辑器里修复。',
        href: 'guide/help/analyzer',
      },
      {
        icon: Cpu,
        title: '自适应并行',
        text: '独立系统可以同时跑，一个耗时的方法也能分给多个核心。EasyEcs 根据实测开销调整每块的大小，任务很小时可以留在当前线程。',
        href: 'guide/performance/threading',
      },
      {
        icon: Waypoints,
        title: '邻居对',
        text: '加一个 [Neighbor] 参数，方法就对距离之内的每一对实体运行。行按位置排序、邻居怎么找，都由生成器负责。',
        href: 'guide/performance/pairs',
      },
      {
        icon: Grid3x3,
        title: '水流、光照与热量',
        text: '只写一个格子怎么算，跨瓦片的读取由 EasyEcs 处理。水面静下来后，稳定的瓦片可以休眠，等附近有变化再唤醒。',
        href: 'guide/performance/grids',
      },
      {
        icon: Network,
        title: '索引、关系与层级',
        text: '按值查找实体，双向跟踪链接，遍历子实体并级联销毁。每次 Set 都会自动维护。',
        href: 'guide/data/indexes-and-relations',
      },
      {
        icon: Stamp,
        title: 'World 之外的预制体',
        text: '预制体是一份不属于任何 World 的配方，查询不必过滤模板。Instantiate 一次就能生成一整波实体。',
        href: 'guide/basics/prefabs',
      },
      {
        icon: History,
        title: '快照、存档与迁移',
        text: '支持模拟回滚、存档和跨 World 迁移。没有结构变更时，复用快照只需复制已追踪组件中写过的行，未追踪的组件仍然整列复制。',
        href: 'guide/saves/snapshots',
      },
      {
        icon: Plug,
        title: 'C、Rust、Node、Go 调用',
        text: 'EasyEcs.Native 把一个 World 发布成 C 动态库，构建时顺带生成绑定。调用它的程序不需要安装 .NET。',
        href: 'guide/production/interop',
      },
    ],
    speedTitle: '为什么这么快',
    speedText:
      '重力和移动可以分开写。如果两个方法处理同一批实体，合在一起跑也不影响结果，EasyEcs 就有机会把两次遍历合成一次。',
    speedLink: '逐项看原理',
    speed: [
      {
        title: '整列 SIMD',
        text: '按一个实体写一个 [ForEach] 方法，CPU 一次能处理多少个，生成器就让它一次跑多少个。',
        metric: speed.simd,
        note: '双组件更新：你写的方法，对比在 Friflo 的 span 上手写的 SIMD',
      },
      {
        title: '结构体 job，不用委托',
        text: '遍历以 JIT 能内联的结构体运行：每个实体不经过委托、枚举器或虚调用。[ForEach] 方法和手写的 job 都一样。',
        metric: speed.jobs,
        note: '同样的工作，结构体 job 对比 foreach 遍历 Query',
      },
      {
        title: '64 字节对齐的列',
        text: '每个组件单独一列，按缓存行对齐，从头到尾顺序扫描，向量循环可以直接整段载入寄存器。',
        metric: speed.columns,
        note: '[ForEach] 加法，对比两个普通数组上的循环',
      },
      {
        title: '存在位',
        text: '实体失去又重新获得某个状态时，只翻转所在行的一个位，实体不会在表之间搬家。',
        metric: speed.presence,
        note: '切换状态，对比 Friflo',
      },
      {
        title: '变更 tick 摘要',
        text: '写入 tick 按每 64 行、每 4,096 行汇总，[Changed<T>] 直接跳过没人写过的部分。',
        metric: speed.ticks,
        note: '10 万中写了 10 个，对比全表扫描',
      },
      {
        title: '按字批量处理行',
        text: 'SetAll、RemoveAll 通过存在位一步处理 64 行，而不是逐个搬动实体。',
        metric: speed.bulk,
        note: '给 10 万个单位上眩晕再解除，对比 Arch',
      },
      {
        title: '一核一个 World',
        text: 'World 之间不共享任何东西，一个线程一个 World 就能无锁扩展；单个 World 内也有并行系统和并行 [ForEach]。',
        metric: speed.worlds,
        note: '同样 10 万实体，4 个 World 对比 1 个',
      },
      {
        title: '零分配',
        text: '池化、固定、复用：预热之后每次更新都不分配内存，一旦分配，单元测试就会让构建失败。',
        metric: zeroAlloc ? '0 B' : text(tickAlloc),
        note: '每次更新产生的垃圾，CI 强制检查',
      },
    ],
    serversTitle: '游戏服务器长期运行时',
    serversText:
      '每个 World 一个所有者线程，每个线程一个 World：游戏服务器、模拟和其他实时后端可以铺满多核，业务代码里不用加锁。',
    serverPoints: [
      '实体 id 会回收，句柄带版本校验，过期的句柄不会误伤复用了 id 的新实体。',
      '内存上限由实体数量峰值决定；服务器运行中也可以压缩表。',
      '在错误的线程上做结构变更会直接抛异常，或者在编译期就被报出来，不会悄悄破坏表。',
      '插件类型随可回收的 AssemblyLoadContext 一起卸载，游戏逻辑可以热重载。',
    ],
    faqTitle: '关于 EasyEcs 与 C# ECS 的常见问题',
    faq: [
      {
        question: '我用的 AI 编程助手能写 EasyEcs 吗？',
        answer: `支持 Agent Skills 的工具可以在项目里运行 ${skillCommand} 安装官方技能。其他助手也能直接读 Markdown 文档。无论谁写的 C#，构建时分析器都会检查。`,
        more: { text: '安装和使用', href: 'ai#agent-skill' },
      },
      {
        question: '什么是实体组件系统（ECS）？',
        answer:
          '实体组件系统是一种围绕数据组织程序的方式。实体就是一个 id，组件是挂在实体上的普通数据，系统是逻辑，对拥有某组组件的所有实体统一执行。系统之间只通过写入的数据协作，所以每个系统只做一件事，可以单独测试、调整顺序。EasyEcs 是 archetype（原型）ECS：组件组合相同的实体共用一张表，按列从头到尾遍历。',
        more: { text: '什么是 ECS？', href: 'what-is-ecs' },
      },
      {
        question: 'C# / .NET 里最快的 ECS 是哪个？',
        answer: `取决于负载。EasyEcs 仓库在 .NET 10 上用 BenchmarkDotNet 把它和 Friflo.Engine.ECS、Arch、DefaultEcs 做了 ${counts.total} 项正面对比，每个库都用自己惯用的写法做同样的事，并在 setup 中校验结果一致。EasyEcs 在其中 ${counts.ahead} 项更快。领先次快的库最多的几项：${leadList(true, 5)}。10 万实体的完整服务器 tick：${peerTimes(true)}。`,
        more: {
          text: '与 Friflo、Arch、DefaultEcs 的对比',
          href: 'comparison',
        },
      },
      {
        question: 'EasyEcs 和 Arch、Friflo.Engine.ECS、DefaultEcs 有什么不同？',
        answer: `结构变更立即生效，查询途中也一样，没有命令缓冲需要提交。处理数值的 [ForEach] 方法不用写任何 SIMD 代码就以向量循环运行；系统在编译期接受 ${analyzerRules} 条分析器规则的检查。变更追踪、移除检测、预制体、值索引、关系和内存快照都是内置的。另外三个库支持 Unity 和更老的运行时；Friflo 还提供事件和 JSON 序列化，DefaultEcs 提供响应式集合和序列化器。`,
        more: { text: '该选哪个库', href: 'comparison' },
      },
      {
        question: 'EasyEcs 在更新时会分配内存吗？',
        answer: `不会。预热之后，更新、查询和结构变更都分配 0 字节，单元测试在每次运行时都会检查这个预算。${zeroAlloc ? '所以游戏或服务器运行期间，不会因为 EasyEcs 触发垃圾回收。' : ''}`,
        more: { text: '性能指南', href: 'performance' },
      },
      {
        question: 'EasyEcs 能在 Unity 或 Godot 里用吗？',
        answer:
          'Godot 可以：面向 net10.0 的 Godot 4 .NET 项目就能运行 EasyEcs，生成器和分析器照常工作，仓库里的 Godot 示例在 CI 中运行。Unity 暂时不行：它用 Mono 和 IL2CPP 运行 C#，缺少 EasyEcs 依赖的 .NET 10 特性，Unity 支持已列入路线图。现在要用 Unity 或更老的运行时，可以选择 Friflo.Engine.ECS、Arch 或 DefaultEcs。',
        more: { text: 'Unity 与 Godot', href: 'faq#unity-godot' },
      },
      {
        question: '怎么安装 EasyEcs？',
        answer: `在面向 .NET 10 及以上版本的项目里运行 "${installCommand}"。NuGet 包里已经带了源生成器、分析器和代码修复，不需要再注册任何东西。想直接从组织好的服务器项目开始，运行 "dotnet new install EasyEcs.Templates" 和 "dotnet new easyecs"。`,
        more: { text: '快速开始', href: 'getting-started' },
      },
      {
        question: 'EasyEcs 免费开源吗？',
        answer:
          '是的。EasyEcs 采用 MIT 协议开源，源码、测试和基准测试都在 GitHub 上。',
      },
    ],
    allFaq: '全部设计问答',
    ctaTitle: '从空项目到一千个会移动的单位',
    ctaText:
      '教程一步一步带你走完实体、组件、查询、系统、单例和更新循环，每一步都能直接运行。',
    ctaStart: '阅读教程',
    ctaExample: '看一个完整的战斗服',
    ai: '用 AI 开发',
  },
};

// Search result titles: the product and the category people search for.
const seoTitle: Record<Locale, string> = {
  en: 'EasyEcs – High-performance C# ECS for .NET 10+ | AI skill',
  zh: 'EasyEcs – 高性能 C# ECS 框架与 AI 编程技能 | .NET 10+',
};

/** The home FAQ as plain text, for the FAQPage JSON-LD */
function homeFaq(lang: Locale) {
  return copy[lang].faq.map(({ question, answer }) => ({ question, answer }));
}

/* ------------------------------------------------------------------ */
/* Route                                                               */
/* ------------------------------------------------------------------ */

// Code is highlighted at build time (the page is prerendered), with both
// themes in the HTML: app.css switches them with the dark class.
export async function loader() {
  // Share the DocCheck-compiled example with GitHub, without shipping the README to the browser.
  const readme = await readFile('../README.md', 'utf8');
  const snippet = (name: string) => {
    const block = readme
      .split(`<!-- crowd:${name} -->`)[1]
      ?.match(/^\s*```csharp[^\n]*\n([\s\S]*?)\n```/);
    if (!block) throw new Error(`Missing README crowd example: ${name}`);
    return block[1];
  };
  const highlighter = await getHighlighter('js', {
    langs: ['csharp'],
    themes: ['github-light', 'github-dark'],
  });
  const html = (code: string) =>
    highlighter.codeToHtml(code, {
      lang: 'csharp',
      themes: { light: 'github-light', dark: 'github-dark' },
      defaultColor: false,
    });
  return {
    system: html(snippet('system')),
    program: html(snippet('program')),
    simd: html(snippet('vector')),
    parallel: html(snippet('parallel')),
    hero: html(heroCode),
    vector: html(vectorCode),
    steps: stepCode.map(html),
  };
}

export function meta({ params }: Route.MetaArgs) {
  const lang = getLocale(params.lang);
  return homeMeta({
    lang,
    title: seoTitle[lang],
    description: copy[lang].description,
    faq: homeFaq(lang),
  });
}

function Code({ html, className }: { html: string; className?: string }) {
  return (
    <div
      className={cn(
        'home-code overflow-x-auto font-mono text-[13px] leading-relaxed [&_pre]:p-5 max-sm:[&_pre]:whitespace-pre-wrap max-sm:[&_pre]:break-words max-sm:[&_pre]:p-3',
        className,
      )}
      // biome-ignore lint/security/noDangerouslySetInnerHtml: Shiki's HTML for the page's own code samples, made at build time
      dangerouslySetInnerHTML={{ __html: html }}
    />
  );
}

/** A text link with an arrow: "The full comparison →" */
function MoreLink({ to, children }: { to: string; children: ReactNode }) {
  return (
    <Link
      to={to}
      className="group inline-flex items-center gap-1 text-sm font-medium text-fd-foreground underline-offset-4 hover:underline"
    >
      {children}
      <ArrowRight
        className="size-3.5 transition-transform group-hover:translate-x-0.5"
        aria-hidden="true"
      />
    </Link>
  );
}

/** GitHub's mark, for the outlined GitHub button (lucide has no brand icons) */
function GitHubIcon() {
  return (
    <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
      <path d="M12 0c-6.626 0-12 5.373-12 12 0 5.302 3.438 9.8 8.207 11.387.599.111.793-.261.793-.577v-2.234c-3.338.726-4.033-1.416-4.033-1.416-.546-1.387-1.333-1.756-1.333-1.756-1.089-.745.083-.729.083-.729 1.205.084 1.839 1.237 1.839 1.237 1.07 1.834 2.807 1.304 3.492.997.107-.775.418-1.305.762-1.604-2.665-.305-5.467-1.334-5.467-5.931 0-1.311.469-2.381 1.236-3.221-.124-.303-.535-1.524.117-3.176 0 0 1.008-.322 3.301 1.23.957-.266 1.983-.399 3.003-.404 1.02.005 2.047.138 3.006.404 2.291-1.552 3.297-1.23 3.297-1.23.653 1.653.242 2.874.118 3.176.77.84 1.235 1.911 1.235 3.221 0 4.609-2.807 5.624-5.479 5.921.43.372.823 1.102.823 2.222v3.293c0 .319.192.694.801.576 4.765-1.589 8.199-6.086 8.199-11.386 0-6.627-5.373-12-12-12z" />
    </svg>
  );
}

/** EasyEcs against the library a comparison is measured against */
const leadBars = (l: FeatureResult): Bar[] => [
  { name: 'EasyEcs', ns: l.ours.meanNs, ours: true },
  { name: l.versus.library, ns: l.versus.row.meanNs },
];

/** EasyEcs against each of the other libraries, with how many times its time each takes */
const allBars = (l: FeatureResult): Bar[] => [
  { name: 'EasyEcs', ns: l.ours.meanNs, ours: true },
  ...l.rivals.map((r) => ({
    name: r.library,
    ns: r.row.meanNs,
    vs: formatRatio(r.vs),
  })),
];

/** One lead in a card: what is measured, the ratio, the two bars */
function LeadRow({
  lead,
  lang,
  faster,
}: {
  lead: FeatureResult;
  lang: Locale;
  faster: string;
}) {
  return (
    <div className="flex flex-col gap-3 bg-fd-card px-5 py-5 sm:px-6">
      <div className="flex items-start justify-between gap-4">
        <h3 className="text-sm font-medium">{lead.label[lang]}</h3>
        <p className="flex shrink-0 items-baseline gap-1.5 leading-none">
          <Count className="text-2xl font-semibold tracking-tight" spin>
            {formatRatio(lead.ratio)}
          </Count>
          <span className="text-xs text-fd-muted-foreground">{faster}</span>
        </p>
      </div>
      <Bars rows={leadBars(lead)} />
    </div>
  );
}

/** Leads in two columns, hairlines between the cells: the grid's gap shows the border color */
function LeadGrid({
  leads,
  lang,
  faster,
}: {
  leads: FeatureResult[];
  lang: Locale;
  faster: string;
}) {
  return (
    <div className="grid gap-px bg-fd-border sm:grid-cols-2 sm:[&>:last-child:nth-child(odd)]:col-span-2">
      {leads.map((l) => (
        <LeadRow
          key={l.label.en + l.versus.library}
          lead={l}
          lang={lang}
          faster={faster}
        />
      ))}
    </div>
  );
}

/** A card of the lead section: a title, rows split by hairlines, a link at the foot */
function StatCard({
  title,
  link,
  children,
}: {
  title: string;
  link: { to: string; text: string };
  children: ReactNode;
}) {
  return (
    <section className={cn(surface, 'flex flex-col')}>
      <h2 className="px-5 pt-5 pb-1 font-semibold tracking-tight sm:px-6">
        {title}
      </h2>
      <div className="mt-4 flex-1 border-t">{children}</div>
      <p className="border-t px-5 py-4 sm:px-6">
        <MoreLink to={link.to}>{link.text}</MoreLink>
      </p>
    </section>
  );
}

function Section({
  id,
  title,
  text,
  children,
}: {
  id?: string;
  title: string;
  text?: string;
  children: ReactNode;
}) {
  return (
    <section id={id} className="w-full border-t px-4 py-16 sm:px-6 md:py-24">
      <div className="mx-auto max-w-6xl">
        <h2 className="max-w-3xl text-2xl font-bold tracking-tight text-balance sm:text-3xl">
          {title}
        </h2>
        {text && (
          <p className="mt-3 max-w-2xl leading-relaxed text-fd-muted-foreground">
            {text}
          </p>
        )}
        <div className="mt-10">{children}</div>
      </div>
    </section>
  );
}

function Crowd({
  lang,
  code,
}: {
  lang: Locale;
  code: Route.ComponentProps['loaderData'];
}) {
  const zh = lang === 'zh';
  const labels = zh
    ? ['网格存 ID', '网格存副本', '单线程', '并行']
    : ['Grid: IDs', 'Grid: copies', 'One thread', 'Parallel'];
  const details = [
    {
      title: zh
        ? '怎么找到附近的怪物？'
        : 'How does EasyEcs find nearby monsters?',
      text: zh
        ? '生成器从 d2 >= Range2 读出搜索范围。EasyEcs 把位置相近的实体排在一起，整组跳过太远的怪物，再检查候选邻居的实际距离。d2 == 0 会跳过自己，也会跳过位置完全重合的怪物。'
        : 'The generator reads the radius from d2 >= Range2. EasyEcs groups nearby positions, skips distant groups and checks the exact distance to each candidate. The zero check skips the monster itself and any other monster at the same point.',
    },
    {
      title: zh
        ? '生成的 SIMD 循环怎么处理 if？'
        : 'What happens to the if in the SIMD loop?',
      text: zh
        ? '同一个邻居和一组怪物同时算距离。ConditionalSelect 只更新范围内且不重合的怪物。下面是生成代码中 X 轴的计算，已简化变量名。Vector<float> 的宽度取决于 CPU。'
        : 'Compare one neighbor with several monsters at once. ConditionalSelect keeps the old push for excluded pairs. This is the X step of the generated loop, trimmed and renamed. The CPU determines the width of Vector<float>.',
      html: code.simd,
    },
    {
      title: zh
        ? '多个线程能同时读同一只怪物吗？'
        : 'Can two threads read the same neighbor?',
      text: zh
        ? '可以。运行时把当前怪物分块，每只怪物的 Push 只由一个线程写。工作量小时，调用线程就能做完。下面是生成的调用，名字已简化。2 指二维空间，不是两个线程。'
        : 'Yes. The runtime divides the current monsters into chunks. Only one thread writes each Push. Small jobs can stay on the calling thread. In this generated call (names shortened), 2 means two spatial axes, not two threads.',
      html: code.parallel,
    },
    {
      title: zh
        ? '运行示例：先拿两只怪物试试'
        : 'Run the example with two monsters',
      text: zh
        ? '新建 .NET 10 控制台项目，添加 EasyEcs，把上面的系统和下面的代码依次放进 Program.cs，执行 dotnet run。左侧怪物受到向左的推力，输出 -0.375。'
        : 'In a .NET 10 console project with EasyEcs installed, replace Program.cs with the system above followed by this code. Run dotnet run. The left monster gets a push to the left: -0.375.',
      html: code.program,
    },
  ];
  return (
    <Section
      id="crowd"
      title={
        zh
          ? '十万只怪物，代码里只写两只'
          : '100,000 monsters. Write the rule for two.'
      }
      text={
        zh
          ? '试着告诉 AI：“怪物挨得太近时要互相推开，周围的怪物往哪跑，自己也跟着偏一点。每轮先把推力清零。”'
          : 'Try asking your agent: “Push nearby monsters apart and nudge each one toward its neighbors’ velocity. Reset the push every tick.”'
      }
    >
      <div className="grid items-center gap-7 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <Code html={code.system} className={cn(surface, 'min-w-0')} />
        <div className="min-w-0 space-y-6 text-sm">
          <figure className="text-center">
            <div className="grid grid-cols-2 gap-2">
              {[
                zh ? '当前怪物' : 'Current monster',
                zh ? '邻居' : 'Neighbor',
              ].map((name, i) => (
                <div key={name}>
                  <div className={cn(surface, 'px-1 py-3')}>
                    <strong>{name}</strong>
                    <code className="mt-1 block text-xs">
                      Position, Velocity
                    </code>
                  </div>
                  <code className="mt-2 block text-xs">
                    {i === 1 && '[Neighbor] '}in
                  </code>
                  <span aria-hidden="true">↓</span>
                </div>
              ))}
            </div>
            <div className="rounded-md bg-fd-secondary py-2 font-mono">
              Separate
            </div>
            <div className="py-2">
              ↓ <code>ref Push</code>
            </div>
            <figcaption>
              {zh
                ? '两边的位置和速度都只读，推力只加到当前怪物身上。'
                : 'Read both positions and velocities. Add to the current monster’s push only.'}
            </figcaption>
          </figure>
          <div className="space-y-3 border-t pt-5">
            <h3 className="font-medium">
              {zh
                ? '十万只怪物每轮计算推力的耗时'
                : 'Time to compute pushes for 100,000 monsters'}
            </h3>
            <Bars
              rows={crowdTimes().map((r, i) => ({
                name: labels[i],
                ns: r.meanNs,
                ours: i >= 2,
              }))}
            />
            <p className="text-xs text-fd-muted-foreground">
              {zh
                ? '每只约有 24 个邻居。包括清零和累加，不含移动和渲染。'
                : 'About 24 neighbors each. Includes reset and accumulation, not movement or rendering.'}
            </p>
            <MoreLink
              to={`/${lang}/docs/guide/performance/pairs#what-it-costs`}
            >
              {zh ? '测试环境与完整结果' : 'Benchmark setup and results'}
            </MoreLink>
          </div>
        </div>
      </div>
      <div className="mt-6 divide-y border-y">
        {details.map((item) => (
          <details key={item.title} className="min-w-0">
            <summary className="cursor-pointer py-4 font-medium">
              {item.title}
            </summary>
            <p className="mb-4 max-w-3xl text-sm leading-relaxed text-fd-muted-foreground">
              {item.text}
            </p>
            {item.html && <Code html={item.html} className="mb-4 bg-fd-card" />}
          </details>
        ))}
      </div>
    </Section>
  );
}

export default function HomePage({ params, loaderData }: Route.ComponentProps) {
  const lang = getLocale(params.lang);
  const zh = lang === 'zh';
  const t = copy[lang];
  const docs = `/${lang}/docs`;

  return (
    <HomeLayout {...baseOptions(lang)}>
      <main className="flex flex-1 flex-col items-center">
        <section className="relative isolate w-full px-4 pt-12 pb-12 sm:px-6 md:pt-20 md:pb-16">
          <div
            aria-hidden="true"
            className="ecs-hero-glow pointer-events-none absolute inset-0 -z-10"
          />
          <div className="mx-auto flex max-w-5xl flex-col items-center text-center">
            <h1 className="text-4xl font-extrabold tracking-tight text-balance break-keep sm:text-5xl lg:text-6xl">
              {t.headline}{' '}
              <span className="mt-3 block text-xl font-semibold tracking-tight sm:text-3xl">
                {t.headlineAccent}
              </span>
            </h1>
            <Link
              to={`${docs}/comparison#the-same-server-tick`}
              className="mt-6 max-w-2xl font-medium text-balance underline-offset-4 hover:underline"
            >
              {serverHeadline(lang)}{' '}
              <ArrowRight className="inline size-4" aria-hidden="true" />
            </Link>
            <p className="mt-3 max-w-2xl text-base leading-relaxed text-balance text-fd-muted-foreground">
              {t.lede}
            </p>
            <div className="mt-6 flex flex-wrap items-center justify-center gap-3">
              <Link
                to={`${docs}/ai#agent-skill`}
                className={button('secondary')}
              >
                <Bot />
                {t.ai}
              </Link>
              <Link to={`${docs}/getting-started`} className={button()}>
                {t.start}
                <ArrowRight />
              </Link>
              <Link to={`${docs}/demo`} className={button('secondary')}>
                {t.demo}
              </Link>
              <a
                href={githubUrl}
                target="_blank"
                rel="noopener noreferrer"
                className={button('ghost')}
              >
                <GitHubIcon />
                {t.github}
              </a>
            </div>
            <div className="mt-6 grid w-full max-w-3xl gap-3 text-start md:grid-cols-[.85fr_1.15fr]">
              {[
                [`EasyEcs ${docsVersion} · .NET 10+`, installCommand],
                [
                  zh
                    ? '可选：安装官方 AI 技能'
                    : 'Optional: install the AI skill',
                  skillCommand,
                ],
              ].map(([label, command]) => (
                <CodeBlock key={command} title={label} className="my-0 min-w-0">
                  <Pre className="px-3 text-xs">
                    <code>{command}</code>
                  </Pre>
                </CodeBlock>
              ))}
            </div>
          </div>
        </section>

        <Crowd lang={lang} code={loaderData} />
        <details className="w-full max-w-6xl px-4 pb-6">
          <summary className="cursor-pointer font-medium">
            {t.codeTitle}
          </summary>
          <p className="my-4 max-w-3xl text-fd-muted-foreground">
            {t.codeText}
          </p>
          <div className="grid gap-4 lg:grid-cols-2">
            {[
              { title: t.codeYours, html: loaderData.hero },
              { title: t.codeGenerated, html: loaderData.vector },
            ].map((half) => (
              <div
                key={half.title}
                className={cn(surface, 'flex min-w-0 flex-col overflow-hidden')}
              >
                <h3 className="border-b px-5 py-3 text-xs font-medium text-fd-muted-foreground">
                  {half.title}
                </h3>
                <Code html={half.html} />
              </div>
            ))}
          </div>
          {burnLead && (
            <figure
              className={cn(
                surface,
                'mt-4 grid items-center gap-x-10 gap-y-4 p-5 lg:grid-cols-2',
              )}
            >
              <figcaption className="text-sm leading-relaxed text-fd-muted-foreground">
                {t.codeResult}
              </figcaption>
              <Bars rows={allBars(burnLead)} />
            </figure>
          )}
        </details>

        {/* The biggest lead as one figure, then the next leads and the whole tick */}
        {topLead && (
          <section className="w-full border-t px-4 py-12 sm:px-6 md:py-16">
            <div className="mx-auto flex max-w-5xl flex-col gap-10">
              <StatCard
                title={
                  zh
                    ? '同一轮服务器更新，四款 ECS 各用多久？'
                    : 'The same server tick in four C# ECS libraries'
                }
                link={{
                  to: `${docs}/comparison#the-same-server-tick`,
                  text: zh ? '查看测试方法' : 'How we measured it',
                }}
              >
                <div className="p-5">
                  <Bars
                    rows={peerList.map((p) => ({
                      name: p.method,
                      ns: p.row.meanNs,
                      ours: p.ours,
                    }))}
                  />
                </div>
              </StatCard>
              <div className="grid items-end gap-x-14 gap-y-5 lg:grid-cols-[auto_minmax(0,1fr)]">
                <div>
                  <p className="text-sm text-fd-muted-foreground">
                    {t.statLabel(libraryName(topLead.versus.library))}
                  </p>
                  <p className="mt-2 text-[5.5rem] leading-none font-extrabold tracking-tighter sm:text-9xl">
                    <Count
                      className="ecs-gradient-text pb-2"
                      duration={1800}
                      spin
                    >
                      {formatRatio(topLead.ratio)}
                    </Count>
                  </p>
                </div>
                <div className="flex flex-col gap-4 lg:pb-4">
                  <p className="max-w-md text-base leading-snug text-pretty sm:text-lg">
                    {t.statClaim(topLead)}
                  </p>
                  <Bars rows={allBars(topLead)} />
                </div>
              </div>
              {nextLeads.length > 0 && (
                <StatCard
                  title={t.leadsTitle}
                  link={{
                    to: `${docs}/comparison#feature-by-feature`,
                    text: t.compareLink,
                  }}
                >
                  <LeadGrid
                    leads={nextLeads.slice(0, shownLeads)}
                    lang={lang}
                    faster={t.faster}
                  />
                  {nextLeads.length > shownLeads && (
                    // <details>: every lead stays in the HTML (crawlers read it) and opens on click.
                    <details className="group border-t">
                      <summary className="flex cursor-pointer list-none items-center justify-between gap-4 px-5 py-4 text-sm font-medium transition-colors hover:bg-fd-accent/40 sm:px-6 [&::-webkit-details-marker]:hidden">
                        {t.moreLeads(nextLeads.length - shownLeads)}
                        <ChevronDown
                          className="size-4 shrink-0 text-fd-muted-foreground transition-transform group-open:rotate-180"
                          aria-hidden="true"
                        />
                      </summary>
                      <div className="border-t">
                        <LeadGrid
                          leads={nextLeads.slice(shownLeads)}
                          lang={lang}
                          faster={t.faster}
                        />
                      </div>
                    </details>
                  )}
                </StatCard>
              )}
              <p className="text-xs leading-relaxed text-fd-muted-foreground">
                {sourceLine(lang === 'zh')}
              </p>
            </div>
          </section>
        )}

        {/* What EasyEcs is, in a paragraph and the facts beside it */}
        <section className="w-full border-t px-4 py-16 sm:px-6 md:py-20">
          <div className="mx-auto grid max-w-5xl gap-10 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)] lg:gap-14">
            <div>
              <h2 className="text-2xl font-bold tracking-tight sm:text-3xl">
                {t.whatTitle}
              </h2>
              <p className="mt-4 leading-relaxed text-fd-muted-foreground sm:text-lg">
                {t.definition}
              </p>
            </div>
            <dl className={cn(surface, 'flex flex-col gap-4 p-5 text-sm')}>
              {t.facts.map((f) => (
                <div key={f.term}>
                  <dt className="font-medium">{f.term}</dt>
                  <dd
                    className={cn(
                      'mt-1 leading-relaxed text-fd-muted-foreground',
                      f.mono && 'font-mono text-xs',
                    )}
                  >
                    {f.detail}
                  </dd>
                </div>
              ))}
            </dl>
          </div>
        </section>

        {/* Headline numbers */}
        <section className="w-full border-t px-4 py-12 sm:px-6">
          <div className="mx-auto max-w-6xl">
            <h2 className="sr-only">{t.numbersTitle}</h2>
            <dl className="grid grid-cols-2 gap-y-8 lg:grid-cols-4">
              {t.numbers.map((n, i) => (
                <div
                  key={n.label}
                  className={cn(
                    'px-4 sm:px-6',
                    // The first column of each row starts at the content edge
                    i % 2 === 0 ? 'ps-0 sm:ps-0' : 'border-s',
                    i === 2 && 'lg:border-s lg:ps-6',
                  )}
                >
                  <dt className="text-xs text-fd-muted-foreground sm:text-sm">
                    {n.label}
                  </dt>
                  <dd className="mt-2 text-2xl font-semibold tracking-tight sm:text-3xl">
                    <Count duration={1200} spin>
                      {n.value}
                    </Count>
                  </dd>
                  <dd className="mt-1 text-xs text-fd-muted-foreground">
                    {n.note}
                  </dd>
                </div>
              ))}
            </dl>
            <p className="mt-6 text-xs leading-relaxed text-fd-muted-foreground">
              {t.numbersNote}{' '}
              <Link
                to={`${docs}/performance#benchmarks`}
                className="text-fd-foreground underline underline-offset-2"
              >
                {t.numbersLink}
              </Link>
            </p>
          </div>
        </section>

        <Section title={t.howTitle} text={t.howText}>
          <ol className={cn(surface, 'divide-y overflow-hidden')}>
            {t.steps.map((s, i) => (
              <li
                key={s.title}
                className="grid min-w-0 md:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]"
              >
                <div className="p-5 md:p-6">
                  <h3 className="font-medium">{s.title}</h3>
                  <p className="mt-1.5 text-sm leading-relaxed text-fd-muted-foreground">
                    {s.text}
                  </p>
                </div>
                <div className="flex min-w-0 items-center border-t bg-fd-background/60 md:border-t-0 md:border-s">
                  <Code html={loaderData.steps[i]} className="w-full" />
                </div>
              </li>
            ))}
          </ol>
        </Section>

        {/* Why it is fast: each mechanism with its measured ratio */}
        <Section title={t.speedTitle} text={t.speedText}>
          <dl className="grid gap-x-8 gap-y-10 sm:grid-cols-2 lg:grid-cols-4">
            {t.speed.map((item) => (
              // The metric reads first on screen, the title first in the markup (<dt> before <dd>)
              <div key={item.title} className="flex flex-col border-t pt-5">
                <dt className="mt-5 text-sm font-medium">{item.title}</dt>
                <dd className="order-first">
                  <Count
                    className="text-3xl font-semibold tracking-tight"
                    duration={1200}
                    spin
                  >
                    {item.metric}
                  </Count>
                  <span className="mt-1 block text-xs text-fd-muted-foreground">
                    {item.note}
                  </span>
                </dd>
                <dd className="mt-1.5 text-sm leading-relaxed text-fd-muted-foreground">
                  {item.text}
                </dd>
              </div>
            ))}
          </dl>
          <div className="mt-8 flex flex-wrap gap-x-6 gap-y-3">
            <MoreLink to={`${docs}/guide/basics/systems#fusion`}>
              {zh ? '遍历融合' : 'Loop fusion'}
            </MoreLink>
            <MoreLink
              to={`${docs}/guide/basics/entities-and-components#prefetch`}
            >
              {zh ? '大世界的内存预取' : 'Prefetching in large worlds'}
            </MoreLink>
            <MoreLink to={`${docs}/guide/basics/systems#slices`}>
              {zh ? '分帧' : 'Spread work across ticks'}
            </MoreLink>
            <MoreLink to={`${docs}/guide/basics/systems#max-rows`}>
              {zh ? '每轮预算' : 'Per-tick budgets'}
            </MoreLink>
            <MoreLink to={`${docs}/guide/performance/high-performance#memory`}>
              {zh ? '预留内存与大页' : 'Reserving memory and huge pages'}
            </MoreLink>
            <MoreLink to={`${docs}/guide/performance/settling-steps#sleep`}>
              {zh ? '跳过静止的水面' : 'Sleeping tiles in a water simulation'}
            </MoreLink>
            <MoreLink to={`${docs}/guide/saves/snapshots`}>
              {zh ? '增量快照与回滚' : 'Incremental snapshots for rollback'}
            </MoreLink>
            <MoreLink to={`${docs}/why-fast`}>{t.speedLink}</MoreLink>
          </div>
        </Section>

        <Section
          id="ai"
          title={
            zh
              ? '让 AI 写规则，怎么知道改完还快不快？'
              : 'Did your agent’s edit keep the fast path?'
          }
          text={
            zh
              ? '给编程助手安装官方技能后，试试让它改上面的怪潮示例：“把搜索半径改成两倍，检查方法还能不能用 SIMD。”'
              : 'Install the official skill, then try this on the crowd example: “Double the search radius and check whether the method still gets a SIMD loop.”'
          }
        >
          <div className="grid gap-6 md:grid-cols-2">
            <div className="space-y-4">
              <p className="text-sm leading-relaxed">
                Claude Code, Codex, GitHub Copilot, Cursor, Gemini CLI,
                OpenCode, Antigravity, Cline, Kiro CLI, Trae, Qwen Code, Kimi
                Code CLI
              </p>
              <a
                className="text-sm underline underline-offset-4"
                href="https://github.com/vercel-labs/skills/blob/main/docs/agents.md"
              >
                {zh
                  ? '查看 skills CLI 支持的所有工具'
                  : 'All tools supported by the skills CLI'}
              </a>
            </div>
            <div className="min-w-0 space-y-4">
              <code className="block break-words text-sm">
                Console.WriteLine(world.DescribeSchedule());
              </code>
              <p className="text-sm leading-relaxed text-fd-muted-foreground">
                {zh
                  ? '调度信息列出生成的循环、哪些方法共用一次遍历、哪些系统需要等待。想看实际耗时和内存分配，用 MeasureSystems 单独测量。'
                  : 'Inspect generated loops, shared passes and why systems wait. Measure time and allocations separately with MeasureSystems.'}
              </p>
            </div>
          </div>
          <div className="mt-6 flex flex-wrap gap-6">
            <MoreLink to={`${docs}/ai#agent-skill`}>{t.ai}</MoreLink>
            <MoreLink to={`${docs}/guide/production/diagnostics#schedule`}>
              {zh ? '读懂调度结果' : 'Read the schedule'}
            </MoreLink>
            <MoreLink to={`${docs}/ai#docs-as-text`}>
              {zh ? '给聊天助手的文档' : 'Docs for chat assistants'}
            </MoreLink>
          </div>
        </Section>

        {/* Features: Fumadocs' own cards, the same as the docs pages' */}
        <Section title={t.featuresTitle} text={t.featuresText}>
          <Cards className="gap-4 lg:grid-cols-3">
            {t.features.map((f) => (
              <Card
                key={f.href}
                href={`${docs}/${f.href}`}
                icon={<f.icon />}
                title={f.title}
                description={f.text}
              />
            ))}
          </Cards>
          <div className="mt-6 flex flex-wrap gap-6">
            <MoreLink to={`${docs}/features`}>
              {zh ? '全部功能' : 'All features'}
            </MoreLink>
            <MoreLink to={`${docs}/example`}>
              {zh ? '战斗服务器' : 'Battle server'}
            </MoreLink>
            <MoreLink to={`${docs}/samples/godot`}>Godot 4 .NET</MoreLink>
            <MoreLink to={`${docs}/samples/interop`}>
              C, Rust, Go, Node.js
            </MoreLink>
          </div>
        </Section>

        {/* Built for servers */}
        <Section title={t.serversTitle} text={t.serversText}>
          <ul className="grid gap-x-10 gap-y-5 sm:grid-cols-2">
            {t.serverPoints.map((point) => (
              <li key={point} className="flex gap-3 text-sm leading-relaxed">
                <Check
                  className="mt-0.5 size-4 shrink-0 text-fd-primary"
                  aria-hidden="true"
                />
                <span>{point}</span>
              </li>
            ))}
          </ul>
        </Section>

        {/* FAQ: the same text is the page's FAQPage JSON-LD (meta) */}
        <Section id="faq" title={t.faqTitle}>
          <div className={cn(surface, 'divide-y')}>
            {t.faq.map((item) => (
              // <details>: the answer stays in the HTML (crawlers read it) and opens on click.
              <details key={item.question} className="group">
                <summary className="flex cursor-pointer list-none items-center justify-between gap-4 rounded-xl px-5 py-4 transition-colors hover:bg-fd-accent/40 [&::-webkit-details-marker]:hidden">
                  <h3 className="text-sm font-medium">{item.question}</h3>
                  <ChevronDown
                    className="size-4 shrink-0 text-fd-muted-foreground transition-transform group-open:rotate-180"
                    aria-hidden="true"
                  />
                </summary>
                <p className="px-5 pb-5 text-sm leading-relaxed text-fd-muted-foreground">
                  {item.answer}
                  {item.more && (
                    <>
                      {' '}
                      <Link
                        to={`${docs}/${item.more.href}`}
                        className="text-fd-foreground underline underline-offset-4"
                      >
                        {item.more.text}
                      </Link>
                    </>
                  )}
                </p>
              </details>
            ))}
          </div>
          <p className="mt-6">
            <MoreLink to={`${docs}/faq`}>{t.allFaq}</MoreLink>
          </p>
        </Section>

        {/* Call to action */}
        <section className="w-full px-4 pb-20 sm:px-6 md:pb-28">
          <div
            className={cn(
              surface,
              'mx-auto flex max-w-6xl flex-col gap-8 p-8 md:flex-row md:items-end md:justify-between md:p-12',
            )}
          >
            <div className="max-w-xl">
              <h2 className="text-2xl font-bold tracking-tight sm:text-3xl">
                {t.ctaTitle}
              </h2>
              <p className="mt-3 leading-relaxed text-fd-muted-foreground">
                {t.ctaText}
              </p>
            </div>
            <div className="flex flex-wrap gap-3">
              <Link to={`${docs}/getting-started`} className={button()}>
                <BookOpen />
                {t.ctaStart}
              </Link>
              <Link to={`${docs}/example`} className={button('secondary')}>
                {t.ctaExample}
              </Link>
              <Link
                to={`${docs}/ai#agent-skill`}
                className={button('secondary')}
              >
                <Bot />
                {t.ai}
              </Link>
            </div>
          </div>
        </section>
      </main>
    </HomeLayout>
  );
}
