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
  formatBytes,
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
} from '@/lib/feature-comparison';
import { getLocale, type Locale } from '@/lib/i18n';
import { baseOptions } from '@/lib/layout.shared';
import { homeMeta } from '@/lib/seo';
import {
  analyzerRules,
  docsVersion,
  githubUrl,
  installCommand,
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
/** EasyEcs' own row of the headline tick: what the headline's allocation figure quotes */
const oursPeer = peerList.find((p) => p.ours);
/** "0 B": the memory one headline tick allocates */
const tickBytes = (
  oursPeer ? formatBytes(oursPeer.row.allocatedBytes) : text(tickAlloc)
).replace(' ', '\u00a0');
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
const shownLeads = 8;
/** How many times EasyEcs' time the next-fastest library takes for the whole tick, when EasyEcs is the fastest */
const tickLead =
  peerList[0]?.ours && peerList[1]?.row.ratio
    ? peerList[1].row.ratio
    : undefined;
/**
 * The headline says "fastest" only while the data backs it: EasyEcs runs the
 * full server tick fastest, is faster beyond the measurement error in more
 * than half of the head-to-head comparisons, and slower beyond it in at most
 * one in ten. Otherwise it says "high-performance".
 */
const fastest =
  tickLead !== undefined &&
  counts.ahead * 2 > counts.total &&
  counts.slower * 10 <= counts.total;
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
  pill: string;
  /** The h1 on two lines, the second in the gradient */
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
  ctaLlms: string;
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
world.Update();                                // 0 B once warmed up`,
];

const copy: Record<Locale, Copy> = {
  en: {
    description: `C# ECS for .NET 10+: plain [ForEach] methods become SIMD loops, ${tickBytes} allocated per tick, faster than Friflo, Arch and DefaultEcs in ${counts.ahead} of ${counts.total} benchmarks.`,
    pill: `EasyEcs ${docsVersion} · C# ECS for .NET 10+`,
    headline: fastest ? 'The fastest ECS' : 'High-performance ECS',
    headlineAccent: 'for performance-critical .NET.',
    lede: `Write a [ForEach] method for one row. EasyEcs turns it into a vector loop and runs it over every matching entity${zeroAlloc ? ', allocating nothing per tick' : ''}. Faster than Friflo, Arch and DefaultEcs in ${counts.ahead} of ${counts.total} head-to-head benchmarks.`,
    definition: `EasyEcs is an open-source, high-performance archetype Entity Component System (ECS) for C# on .NET 10 and later, for anything that updates many entities every frame or tick: game servers, Godot 4 games, simulations and real-time backends. In ${counts.total} head-to-head benchmarks against Friflo.Engine.ECS, Arch and DefaultEcs, each library doing the same work its own way, it is faster in ${counts.ahead}${zeroAlloc ? ', and a full server tick allocates nothing' : ''}. Write plain data and [ForEach] methods; a source generator turns them into vector loops and struct jobs, and an analyzer catches design mistakes at compile time.`,
    start: 'Get started',
    github: 'View on GitHub',
    demo: 'Try it in the browser',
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
        label: 'Allocated per tick',
        value: text(tickAlloc),
        note: 'one world of 100,000 entities, after warm-up',
      },
    ],
    numbersNote: `Entities spawn, die, gain and lose components every tick. ${sourceLine(false)}`,
    numbersLink: 'What the tick simulates',
    codeTitle: 'You write one row. The generator writes the SIMD.',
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
        title: 'Write one method per system',
        text: 'A [ForEach] method is the whole system. The generator writes the loop over every matching entity; filters are attributes.',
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
        title: 'Vector loops from plain methods',
        text: 'A [ForEach] method for one row runs as a SIMD loop, with the same results bit for bit. The analyzer says why when a method stays scalar.',
        href: 'guide/performance/vector-loops',
      },
      {
        icon: Recycle,
        title: 'Zero garbage per tick',
        text: 'After warm-up, updates, queries and structural changes allocate nothing. Unit tests enforce it on every run.',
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
        title: 'Mistakes fail the build',
        text: `${analyzerRules} analyzer rules with code fixes catch stateful systems, systems that call each other, writes through in, and structural changes off the owner thread.`,
        href: 'guide/help/analyzer',
      },
      {
        icon: Cpu,
        title: 'Parallel without data races',
        text: 'Systems whose reads and writes do not conflict run side by side, and a parallel [ForEach] splits rows across cores. The analyzer rejects methods that would race.',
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
        title: 'Grid cells',
        text: 'Water, light, heat: write what one cell computes from its neighbors. The generator reads across tile edges and runs the tiles, in parallel if you ask.',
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
        text: 'Capture and restore a world in memory for undo, prediction and replays. Save a whole world, or move a group of entities to another world or process.',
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
      'No single trick: every layer, from the memory layout to the generated loop, is built so the CPU does only the work the simulation needs. Each claim below is a measured ratio.',
    speedLink: 'How each one works',
    speed: [
      {
        title: 'SIMD over whole columns',
        text: 'Write a [ForEach] method for one row; the generator writes it as a vector loop over contiguous rows, as wide as the CPU allows.',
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
        text: 'Pooled, pinned, recycled: after warm-up a tick allocates nothing, and a unit test fails the build if it ever does.',
        metric: zeroAlloc ? '0 B' : text(tickAlloc),
        note: 'per tick, enforced in CI',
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
        answer: `No. After warm-up, updates, queries and structural changes allocate 0 bytes, and a unit test enforces that budget on every run.${zeroAlloc ? ' A full server tick of 100,000 entities allocates 0 B.' : ''}`,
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
    ctaTitle: 'Build your first world in ten minutes',
    ctaText:
      'The tutorial walks through entities, components, queries, systems, singletons and the update loop, one runnable step at a time.',
    ctaStart: 'Read the tutorial',
    ctaExample: 'See a full battle server',
    ctaLlms: 'Docs for AI assistants',
  },
  zh: {
    description: `C# ECS 框架（.NET 10+）：[ForEach] 方法生成 SIMD 循环，每 tick 分配 ${tickBytes}，${counts.total} 项对比中 ${counts.ahead} 项领先。`,
    pill: `EasyEcs ${docsVersion} · C# 高性能 ECS 框架`,
    headline: fastest ? '最快的 ECS 框架' : '高性能 ECS 框架',
    headlineAccent: '为高性能场景而生。',
    lede: `按一行数据写一个 [ForEach] 方法，EasyEcs 把它变成向量循环，跑遍所有匹配的实体${zeroAlloc ? '，每个 tick 零分配' : ''}。与 Friflo、Arch、DefaultEcs 正面对比 ${counts.total} 项，${counts.ahead} 项更快。`,
    definition: `EasyEcs 是开源、高性能的 archetype（原型）实体组件系统（ECS），面向 C#（.NET 10 及以上），适合每帧或每个 tick 都要更新大量实体的程序：游戏服务器、Godot 4 游戏、模拟与实时后端。与 Friflo.Engine.ECS、Arch、DefaultEcs 的 ${counts.total} 项正面对比里，每个库用自己的写法做同样的事，它在 ${counts.ahead} 项更快${zeroAlloc ? '，完整的服务器 tick 也不分配任何内存' : ''}。你只写普通数据和 [ForEach] 方法：源生成器把它们编译成向量循环和结构体 job，分析器在编译期拦下设计错误。`,
    start: '快速开始',
    github: '在 GitHub 上查看',
    demo: '在浏览器里试试',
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
        label: '每个 tick 的分配',
        value: text(tickAlloc),
        note: '单个 World，10 万实体，预热之后',
      },
    ],
    numbersNote: `每个 tick 都有实体生成、死亡、增减组件。${sourceLine(true)}`,
    numbersLink: '这个 tick 模拟了什么',
    codeTitle: '你写一行的逻辑，SIMD 交给生成器',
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
        title: '一个系统一个方法',
        text: '一个 [ForEach] 方法就是整个系统。遍历匹配实体的循环由生成器来写，过滤条件写成特性即可。',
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
        title: '普通方法，向量循环',
        text: '按一行写的 [ForEach] 方法以 SIMD 循环运行，结果逐位一致。哪个方法没能向量化，分析器会说明原因。',
        href: 'guide/performance/vector-loops',
      },
      {
        icon: Recycle,
        title: '每个 tick 零垃圾',
        text: '预热之后，更新、查询和结构变更都不分配内存。单元测试每次运行都会检查这一点。',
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
        title: '写错了就编译不过',
        text: `${analyzerRules} 条带代码修复的分析器规则，拦下有状态的系统、系统互相调用、经 in 写入、在非所有者线程做结构变更等问题。`,
        href: 'guide/help/analyzer',
      },
      {
        icon: Cpu,
        title: '并行且无数据竞争',
        text: '读写不冲突的系统并行执行，并行 [ForEach] 把行分给多个核心。会产生竞争的方法，分析器直接拒绝。',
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
        title: '网格格子',
        text: '水、光照、热量：只写一个格子怎么根据邻居计算。跨瓦片边缘的读取由生成器处理，需要时瓦片并行执行。',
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
        text: '在内存里捕获和恢复 World，用于撤销、预测和回放。保存整个 World，或把一组实体迁到另一个 World 或进程。',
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
      '没有单一的秘诀：从内存布局到生成的循环，每一层都只让 CPU 做模拟真正需要的事。下面每一条都是实测的倍数。',
    speedLink: '逐项看原理',
    speed: [
      {
        title: '整列 SIMD',
        text: '按一行写一个 [ForEach] 方法，生成器把它写成在连续行上跑的向量循环，CPU 支持多宽就用多宽。',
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
        text: '池化、固定、复用：预热之后每个 tick 不分配任何内存，一旦分配，单元测试就会让构建失败。',
        metric: zeroAlloc ? '0 B' : text(tickAlloc),
        note: '每个 tick，CI 强制检查',
      },
    ],
    serversTitle: '为一跑就是几个月的进程而生',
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
        answer: `不会。预热之后，更新、查询和结构变更都分配 0 字节，单元测试在每次运行时都会检查这个预算。${zeroAlloc ? '10 万实体的完整服务器 tick 分配 0 B。' : ''}`,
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
    ctaTitle: '十分钟搭出你的第一个 World',
    ctaText:
      '教程一步一步带你走完实体、组件、查询、系统、单例和更新循环，每一步都能直接运行。',
    ctaStart: '阅读教程',
    ctaExample: '看一个完整的战斗服',
    ctaLlms: '给 AI 助手的文档',
  },
};

// Search result titles: the product and the category people search for.
const seoTitle: Record<Locale, string> = {
  en: 'EasyEcs – High-Performance ECS for C# and .NET 10',
  zh: 'EasyEcs – 高性能 C# / .NET 10 ECS 框架',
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
        'home-code overflow-x-auto font-mono text-[13px] leading-relaxed [&_pre]:p-5',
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

export default function HomePage({ params, loaderData }: Route.ComponentProps) {
  const lang = getLocale(params.lang);
  const t = copy[lang];
  const docs = `/${lang}/docs`;

  return (
    <HomeLayout {...baseOptions(lang)}>
      <main className="flex flex-1 flex-col items-center">
        {/* Hero, as on the family sites: centred claim, the second line in the gradient */}
        <section className="relative isolate w-full px-4 pt-12 pb-12 sm:px-6 md:pt-20 md:pb-16">
          <div
            aria-hidden="true"
            className="ecs-hero-glow pointer-events-none absolute inset-0 -z-10"
          />
          <div className="mx-auto flex max-w-5xl flex-col items-center text-center">
            <span className="mb-4 rounded-full border bg-fd-secondary/50 px-3 py-1 text-xs font-medium text-fd-muted-foreground">
              {t.pill}
            </span>
            <h1 className="text-4xl font-extrabold tracking-tight text-balance break-keep sm:text-5xl lg:text-6xl">
              {t.headline}{' '}
              <span className="ecs-gradient-text mx-auto block w-fit pb-1">
                {t.headlineAccent}
              </span>
            </h1>
            <p className="mt-3 max-w-xl text-base leading-relaxed text-balance text-fd-muted-foreground md:text-lg">
              {t.lede}
            </p>
            <div className="mt-6 flex flex-wrap items-center justify-center gap-3">
              <Link to={`${docs}/getting-started`} className={button()}>
                {t.start}
                <ArrowRight />
              </Link>
              <a
                href={githubUrl}
                target="_blank"
                rel="noopener noreferrer"
                className={button('secondary')}
              >
                <GitHubIcon />
                {t.github}
              </a>
            </div>
            {/* Fumadocs' code block: the same copy button as every code sample in the docs */}
            <CodeBlock
              className="my-0 mt-4 w-full max-w-sm text-start"
              keepBackground={false}
            >
              <Pre className="px-4">
                <code>{installCommand}</code>
              </Pre>
            </CodeBlock>
            <p className="mt-4">
              <MoreLink to={`${docs}/demo`}>{t.demo}</MoreLink>
            </p>
          </div>
        </section>

        {/* Code sample: the method the user writes beside the loop the generator writes for it */}
        <Section title={t.codeTitle} text={t.codeText}>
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
        </Section>

        {/* The biggest lead as one figure, then the next leads and the whole tick */}
        {topLead && (
          <section className="w-full border-t px-4 py-12 sm:px-6 md:py-16">
            <div className="mx-auto flex max-w-5xl flex-col gap-10">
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
          <p className="mt-10">
            <MoreLink to={`${docs}/why-fast`}>{t.speedLink}</MoreLink>
          </p>
        </Section>

        {/* How it works */}
        <Section title={t.howTitle} text={t.howText}>
          <ol className={cn(surface, 'divide-y overflow-hidden')}>
            {t.steps.map((s, i) => (
              <li
                key={s.title}
                className="grid min-w-0 md:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]"
              >
                <div className="flex gap-4 p-5 md:p-6">
                  <span className="font-mono text-xs leading-6 text-fd-muted-foreground">
                    {String(i + 1).padStart(2, '0')}
                  </span>
                  <div>
                    <h3 className="font-medium">{s.title}</h3>
                    <p className="mt-1.5 text-sm leading-relaxed text-fd-muted-foreground">
                      {s.text}
                    </p>
                  </div>
                </div>
                <div className="flex min-w-0 items-center border-t bg-fd-background/60 md:border-t-0 md:border-s">
                  <Code html={loaderData.steps[i]} className="w-full" />
                </div>
              </li>
            ))}
          </ol>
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
              <a
                href={lang === 'zh' ? '/llms-full.zh.txt' : '/llms-full.txt'}
                className={button('secondary')}
              >
                <Bot />
                {t.ctaLlms}
              </a>
            </div>
          </div>
        </section>
      </main>
    </HomeLayout>
  );
}
