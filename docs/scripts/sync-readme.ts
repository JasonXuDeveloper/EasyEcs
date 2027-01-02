/**
 * Writes the benchmark numbers of the repository's README from src/data/bench.json, between `<!-- bench:NAME -->` and
 * `<!-- /bench:NAME -->` comments. The tiers, ratios, formats and reasons are the site's own (src/lib/benchmarks.ts,
 * src/lib/feature-comparison.ts), so the README and the site say the same.
 *
 *   bun run sync:readme    rewrite the README's blocks (after every sync of bench.json)
 *   bun run lint:readme    fail when the README is not what the data gives (part of `bun run check`)
 */
import { readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import {
  benchNumber,
  formatBytes,
  formatRatio,
  formatTime,
  libraryName,
  peerLabel,
  peers,
  sourceLine,
} from '../src/lib/benchmarks';
import {
  type FeatureResult,
  featureComparison,
  featureCounts,
  leadRatio,
} from '../src/lib/feature-comparison';

const readme = path.resolve(import.meta.dirname, '../../README.md');
const site = 'https://ecs.xgamedev.net/en/docs';

function value(key: string) {
  const number = benchNumber(key);
  if (!number) throw new Error(`bench.json has no "${key}"`);
  return number.text;
}

/** "1.48 ms" that does not break inside a table cell */
const keep = (value: string) => value.replace(' ', '\u00a0');
const time = (ns: number) => keep(formatTime(ns));

/** "a, b and c" */
const list = (items: string[]) =>
  items.length > 1
    ? `${items.slice(0, -1).join(', ')} and ${items[items.length - 1]}`
    : items.join('');

const tickPeers = peers();
const rivals = tickPeers.filter((p) => !p.ours);
const counts = featureCounts();

/** The other libraries with the versions the comparison ran */
const rivalNames = list(rivals.map((p) => peerLabel(p.method, '')));

/** What the headline update takes of one frame at 60 frames per second */
function frameShare() {
  const tick = tickPeers.find((p) => p.ours);
  if (!tick) return '';
  const percent = (tick.row.meanNs / (1e9 / 60)) * 100;
  return ` (about ${percent.toFixed(0)}% of a frame at 60 fps)`;
}

const garbage =
  benchNumber('tick.oneWorld.alloc')?.value === 0
    ? 'no garbage'
    : `${value('tick.oneWorld.alloc')} of garbage`;

function intro() {
  return [
    `One update of **100,000 entities** through nine game systems takes **${value('tick.oneWorld')}**${frameShare()} and creates **${garbage}**. In ${counts.total} head-to-head benchmarks against ${list(rivals.map((p) => libraryName(p.method)))},`,
    `EasyEcs is faster in ${counts.ahead}, within the measurement error in ${counts.even} and slower in ${counts.slower}`,
    `([full comparison](${site}/comparison#feature-by-feature)).`,
  ].join('\n');
}

function tick() {
  const row = (name: string, entities: string, key: string, alloc: string) =>
    `| ${name} | ${entities} | ${keep(value(key))} | ${keep(value(alloc))} |`;
  return [
    sourceLine(false),
    '',
    '| One server tick | Entities | Time | Allocated per tick |',
    '|---|---:|---:|---:|',
    row('One world', '10,000', 'tick.oneWorld10k', 'tick.oneWorld10k.alloc'),
    row('One world', '100,000', 'tick.oneWorld', 'tick.oneWorld.alloc'),
    row(
      'Four worlds, one per thread',
      '4 × 25,000',
      'tick.fourWorlds',
      'tick.fourWorlds.alloc',
    ),
    row(
      `[Battle server](${site}/example), most features`,
      '100,000',
      'tick.battle',
      'tick.battle.alloc',
    ),
    '',
    `A \`[ForEach]\` method adding \`Velocity\` to \`Position\` costs ${value('forEach.perEntity')} per entity (one archetype, a vector loop);`,
    `the same addition written as a plain loop over two arrays costs ${value('rawArray.perEntity')}.`,
  ].join('\n');
}

/** "Friflo.Engine.ECS 380 μs", with what it allocated when `allocated` asks */
function other(r: FeatureResult, allocated = false) {
  const bytes = r.versus.row.allocatedBytes ?? 0;
  return `${libraryName(r.versus.library)} ${time(r.versus.row.meanNs)}${
    allocated && bytes >= 1024 * 1024
      ? `, ${keep(formatBytes(bytes))} allocated`
      : ''
  }`;
}

const link = (r: FeatureResult) =>
  `[${r.label.en}](${site}/comparison#${r.anchor})`;

const times = (r: FeatureResult) =>
  `${formatRatio(r.ratio)}${r.withinError ? ' (within error)' : ''}`;

function table(results: FeatureResult[]) {
  return [
    '| What is measured | EasyEcs | Next fastest | Its time vs EasyEcs |',
    '|---|---:|---|---:|',
    ...results.map(
      (r) =>
        `| ${link(r)} | ${time(r.ours.meanNs)} | ${other(r, true)} | ${r.tier === 'lead' ? `**${times(r)}**` : times(r)} |`,
    ),
  ];
}

function comparisonSummary() {
  const tickLine = tickPeers
    .map(
      (p) =>
        `${p.name} ${formatTime(p.row.meanNs)} (${formatBytes(p.row.allocatedBytes)})`,
    )
    .join(', ');
  return [
    `${counts.total} head-to-head benchmarks (project \`EasyEcs.Comparison\`, same machine) port the same work to ${rivalNames},`,
    'each library its own idiomatic way, and check in setup that every library computes the same result. EasyEcs is',
    `faster in ${counts.ahead}, within the measurement error in ${counts.even} and slower in ${counts.slower}. "Its time vs EasyEcs" is the time of the`,
    'fastest other library over the time of EasyEcs (2× = it takes twice as long); the site sorts the same data live',
    `([feature by feature](${site}/comparison#feature-by-feature)).`,
    '',
    `The full server tick over 100,000 entities, with what each library allocates per tick: ${tickLine}.`,
  ].join('\n');
}

/** How many leads the README shows before the fold */
const shownLeads = 10;

function comparisonTables() {
  const leads = featureComparison('lead');
  const close = featureComparison('close');
  const behind = featureComparison('behind');
  const out = [
    `The ${shownLeads} biggest of ${leads.length} clear leads (the next-fastest library takes at least ${leadRatio} times as long):`,
    '',
    ...table(leads.slice(0, shownLeads)),
    '',
    '<details>',
    `<summary><b>The other ${leads.length - shownLeads} clear leads</b></summary>`,
    '',
    ...table(leads.slice(shownLeads)),
    '',
    '</details>',
    '',
    '<details>',
    `<summary><b>The ${close.length} close results and the ${behind.length} where another library is faster</b></summary>`,
    '',
    '**Close**, EasyEcs ahead by less than that:',
    '',
    ...table(close),
  ];
  if (behind.length) {
    out.push(
      '',
      '**Where another library is faster**, with the reason where the benchmark source gives one:',
      '',
      '| What is measured | EasyEcs | Faster library | Its time vs EasyEcs | Why |',
      '|---|---:|---|---:|---|',
      ...behind.map(
        (r) =>
          `| ${link(r)} | ${time(r.ours.meanNs)} | ${other(r)} | ${times(r)} | ${r.why?.en ?? '—'} |`,
      ),
    );
  }
  out.push('', '</details>');
  return out.join('\n');
}

const blocks: Record<string, () => string> = {
  intro,
  tick,
  'comparison-summary': comparisonSummary,
  'comparison-tables': comparisonTables,
};

const before = readFileSync(readme, 'utf8');
let after = before;
for (const [name, write] of Object.entries(blocks)) {
  const open = `<!-- bench:${name} -->\n`;
  const close = `\n<!-- /bench:${name} -->`;
  const from = after.indexOf(open);
  const to = after.indexOf(close);
  if (from < 0 || to < from)
    throw new Error(`README.md has no bench:${name} block`);
  after = after.slice(0, from + open.length) + write() + after.slice(to);
}

if (process.argv.includes('--check')) {
  if (after !== before) {
    console.error(
      'README.md does not match src/data/bench.json: run `bun run sync:readme` in docs/.',
    );
    process.exit(1);
  }
  console.log('README.md matches src/data/bench.json');
} else {
  writeFileSync(readme, after);
  console.log(after === before ? 'README.md unchanged' : 'README.md rewritten');
}
