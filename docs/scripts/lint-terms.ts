/**
 * Fails on English left in a Chinese page (the label of a code tab, a comment written in a fence; the sources a page
 * includes keep theirs) and checks the terms of the Chinese pages against the glossary (tools/docs/ApiDocs/zh/README.md, glossary.zh.mdx): a
 * word the glossary replaced, or a link to a page labelled with another name than the page's title, fails. Code
 * (fences and inline) is skipped: identifiers stay as they are.
 *
 * Usage: bun run lint:terms
 */
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';

const content = join(import.meta.dirname, '..', 'content');

interface Rule {
  /** What the glossary does not use. */
  wrong: RegExp;
  /** What it uses instead. */
  right: string;
}

const rules: Rule[] = [
  { wrong: /过滤器/g, right: '过滤条件 (filter)' },
  { wrong: /结构门/g, right: '结构闸门 (structural gate)' },
  { wrong: /所属线程/g, right: '所有者线程 (owner thread)' },
  { wrong: /父节点/g, right: '父实体 (parent)' },
  { wrong: /跟踪/g, right: '追踪 (tracking)' },
  { wrong: /世界更新/g, right: 'World 更新 (the World, not a 世界)' },
  { wrong: /记 tick/g, right: '打 tick (stamp)' },
  { wrong: /步进/g, right: '推进 (one time step of a grid)' },
  // 分组 is a system group or an IGroup table group; neither names a set of entities or a ChangedAny set.
  { wrong: /分组存档/g, right: '实体存档 (a save of entities)' },
  { wrong: /OR 组/g, right: 'OR 集合 (the ChangedAny / RemovedAny set)' },
  // 块 is the parallel chunk only: an ordered table's block is a 簇, a change-tick block a 区段, a terrain chunk 地形.
  {
    wrong: /区块/g,
    right:
      '地形 (a terrain chunk of a sample) or 区段 (a change-tick block of 4,096 rows)',
  },
  { wrong: /4,096 行的?块/g, right: '4,096 行的区段 (a change-tick block)' },
  {
    wrong: /分片/g,
    right: '分帧 (Slices, a pass over 1/N of the rows; 分片 reads as sharding)',
  },
  {
    wrong: /成对方法|粒子对方法|配对方法/g,
    right: '邻居对方法 (a pair method)',
  },
  { wrong: /(?<!按)块对/g, right: '簇对 (a block pair of an ordered table)' },
  // A link to a page is labelled with the page's title, as its sidebar entry is.
  {
    wrong:
      /\[(?:多线程|线程模型|线程)\]\(\/zh\/docs\/guide\/performance\/threading/g,
    right: '[多线程与并行](/zh/docs/guide/performance/threading…)',
  },
  {
    wrong:
      /title="(?:多线程|线程模型)" href="\/zh\/docs\/guide\/performance\/threading/g,
    right: 'title="多线程与并行"',
  },
];

function* pages(dir: string): Generator<string> {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) yield* pages(path);
    else if (entry.name.endsWith('.zh.mdx')) yield path;
  }
}

// Code keeps its spelling; blank it out with the same number of lines, so line numbers stay right.
function prose(text: string) {
  return text
    .replace(/```[\s\S]*?```/g, (block) => block.replace(/[^\n]/g, ' '))
    .replace(/`[^`\n]*`/g, (code) => ' '.repeat(code.length));
}

const chinese = /[\u4e00-\u9fff]/;
/** Tab labels that are names in both languages */
const names = new Set(['Unity Entities', 'skills CLI']);

/** What a line of a fence, or the labels of a <Tabs>, leave in English; undefined when nothing does */
function english(line: string, fenced: boolean) {
  const labels = fenced
    ? []
    : [
        ...(line.match(/^\s*```.*\btab="([^"]*)"/)?.slice(1) ?? []),
        ...[
          ...(line.match(/<Tabs items=\{\[(.*?)\]\}/)?.[1] ?? '').matchAll(
            /'([^']*)'/g,
          ),
        ].map((m) => m[1]),
      ];
  const label = labels.find(
    (l) => /[A-Za-z]+ [A-Za-z]+/.test(l) && !chinese.test(l) && !names.has(l),
  );
  if (label) return label;
  // A comment of two words or more; a quoted one is a message of the analyzer, which speaks English
  const comment = fenced && line.match(/(?<![:"'\w])\/\/+\s*(.*)|^\s*#\s+(.*)/);
  const text = comment ? (comment[1] ?? comment[2]) : '';
  return /\b[a-z]{2,} [a-z]{2,}/.test(text) &&
    !chinese.test(text) &&
    !/^(?:\[!code|EECS\d+|[“"])/.test(text)
    ? text
    : undefined;
}

let problems = 0;
for (const path of pages(content)) {
  const file = relative(content, path).replaceAll('\\', '/');
  const source = readFileSync(path, 'utf8');
  let fenced = false;
  let quoted = false; // inside “...” over several comment lines
  source.split('\n').forEach((line, index) => {
    const fence = /^\s*```/.test(line);
    const left = quoted ? undefined : english(line, fenced && !fence);
    if (fence) fenced = !fenced;
    if (line.includes('“')) quoted = true;
    if (line.includes('”') || fence) quoted = false;
    if (left === undefined) return;
    console.error(`content/${file}:${index + 1}: "${left}" is not translated`);
    problems++;
  });
  const lines = prose(source).split('\n');
  lines.forEach((line, index) => {
    for (const rule of rules) {
      for (const match of line.matchAll(rule.wrong)) {
        console.error(
          `content/${file}:${index + 1}: "${match[0]}": the glossary writes ${rule.right}`,
        );
        problems++;
      }
    }
  });
}

if (problems > 0) {
  console.error(
    `${problems} term problem(s): see the glossary in tools/docs/ApiDocs/zh/README.md`,
  );
  process.exit(1);
}
console.log(
  'Chinese pages hold no untranslated label or comment; their terms follow the glossary',
);
