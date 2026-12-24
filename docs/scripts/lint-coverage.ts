/**
 * Lists the public names no guide page explains (WRITING.md, "Order and completeness"): every public type of
 * EasyEcs.Core and EasyEcs.Native not marked EditorBrowsable(Never), every public member of World and WorldOptions,
 * and every public enum value and attribute property. A name counts where an English page of content/guide/ writes it
 * as a whole word inside code (a span or a fence): prose does not count, so common words (Matches, Export) are not
 * found by accident. An attribute is matched with or without its suffix. An enum value or attribute property also
 * needs its enum or attribute on the same page (`Off` alone says nothing). Then the names an English page writes that
 * its Chinese page does not. Exits 1 when either list has a name.
 *
 * The names come from the C# sources. What ArityGenerator writes (World's members of 2 to 9 components, QueryItem)
 * is taken from its templates and from the API reference. Out of scope: the members the other generators write for a
 * user's own types (entity.AddHealth and the like), which have no fixed name.
 *
 * Usage: bun run lint:coverage [Name ...]   (with names: the guide pages that count for each, in both languages)
 */
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';

const root = join(import.meta.dirname, '..', '..');
const guide = join(root, 'docs', 'content', 'guide');
const reference = join(root, 'docs', 'content', 'reference');
const arityGenerator = join(
  root,
  'src',
  'EasyEcs.Generator',
  'Arity',
  'ArityGenerator.cs',
);

/** Names that need no guide page of their own, each with the reason. */
const allowed: Record<string, string> = {
  Enumerator: 'users receive it from foreach and never write its name',
  QueryEnumerator: 'users receive it from foreach over world.Query',
  ReadEnumerator: 'users receive it from foreach over world.Read',
  EntityEnumerator: 'users receive it from foreach over world.Entities',
  GetEnumerator: 'called by foreach',
  QueryItem: 'the item of foreach over world.Query, never written',
  ReadItem: 'the item of foreach over world.Read, never written',
  LookupExtensions:
    'holds the key lookups a user calls on a Lookup<T>, never written',
};

interface Item {
  /** The word a page has to write. */
  name: string;
  /** How the report shows it. */
  label: string;
  /** For an enum value or attribute property: the word that must be on the same page. */
  owner?: string;
  kind: 'type' | 'member' | 'enum value' | 'attribute property';
  from: string;
}

interface Type {
  name: string;
  kind: string;
  hidden: boolean;
  public: boolean;
  /** The type it is nested in: a hidden one hides it, whichever of its parts carries the attribute. */
  parent?: Type;
  attribute: boolean;
  from: string;
  /** Public members, or an enum's values. */
  members: Map<string, { hidden: boolean; from: string }>;
}

/** By name and arity: IIndexed and IIndexed<TKey> are two types, and only one of them is hidden. */
const types = new Map<string, Type>();

/** The number of type parameters of the list that opens \`text\`, 0 without one. */
function arity(text: string): number {
  if (!/^\s*</.test(text)) return 0;
  let depth = 0;
  let count = 1;
  for (const c of text.trim()) {
    if (c === '<' || c === '(') depth++;
    else if (c === '>' || c === ')') {
      if (--depth === 0) return count;
    } else if (c === ',' && depth === 1) count++;
  }
  return count;
}

/** C# source with comments and literals blanked and preprocessor lines dropped, so braces and words are code. */
function code(source: string): string {
  const literal =
    /\/\/[^\n]*|\/\*[\s\S]*?\*\/|\$*("{3,})[\s\S]*?\1|(?:\$@|@\$|@)"(?:""|[^"])*"|\$?"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])+'/g;
  return source
    .replace(literal, (match) => (match.startsWith('/') ? ' ' : ' "" '))
    .replace(/^[ \t]*#.*$/gm, '');
}

/** Splits a declaration into its attributes and the rest. */
function attributes(header: string): [string, string] {
  let at = 0;
  let found = '';
  while (true) {
    while (/\s/.test(header[at] ?? '')) at++;
    if (header[at] !== '[') return [found, header.slice(at)];
    let depth = 0;
    const start = at;
    do {
      if (header[at] === '[') depth++;
      else if (header[at] === ']') depth--;
      at++;
    } while (depth > 0 && at < header.length);
    found += header.slice(start, at);
  }
}

const modifiers = new Set(
  'public private protected internal static readonly ref sealed override virtual abstract unsafe new extern partial required const volatile event async'.split(
    ' ',
  ),
);

/** The name a member declaration declares; undefined for constructors, operators and indexers. */
function memberName(declaration: string, type: string): string | undefined {
  if (/\boperator\b|\bthis\s*\[/.test(declaration)) return undefined;
  const head = declaration.split(/=>|(?<![=!<>+\-*/|&^])=(?![=>])/)[0];
  let generic = 0;
  for (let i = 0; i < head.length; i++) {
    if (head[i] === '<') generic++;
    else if (head[i] === '>') generic--;
    else if (head[i] === '(' && generic === 0) {
      let before = head.slice(0, i).trimEnd();
      if (before.endsWith('>')) {
        let depth = 0;
        let j = before.length - 1;
        for (; j >= 0; j--) {
          if (before[j] === '>') depth++;
          else if (before[j] === '<' && --depth === 0) break;
        }
        before = before.slice(0, j).trimEnd();
      }
      const word = /(\w+)$/.exec(before)?.[1];
      if (word && !modifiers.has(word)) return word === type ? undefined : word;
      // A tuple return type: skip it.
      let depth = 0;
      for (; i < head.length; i++) {
        if (head[i] === '(') depth++;
        else if (head[i] === ')' && --depth === 0) break;
      }
    }
  }
  return /(\w+)\s*$/.exec(head)?.[1];
}

function declare(
  name: string,
  from: Partial<Type> & { from: string },
  parameters: number | 'template' = 0,
): Type {
  const key = `${name}/${parameters}`;
  let type = types.get(key);
  if (!type) {
    type = {
      name,
      kind: from.kind ?? 'class',
      hidden: false,
      public: false,
      attribute: false,
      members: new Map(),
      from: from.from,
    };
    types.set(key, type);
  }
  // A partial type is public, hidden or an attribute when any of its parts says so.
  type.public ||= from.public ?? false;
  type.hidden ||= from.hidden ?? false;
  type.attribute ||= from.attribute ?? false;
  type.parent ??= from.parent;
  return type;
}

interface Frame {
  /** 'type' declares members, 'namespace' types, 'body' nothing. */
  scope: 'namespace' | 'type' | 'body';
  type?: Type;
}

function parse(file: string): void {
  const source = code(readFileSync(file, 'utf8'));
  const from = relative(root, file);
  const stack: Frame[] = [];
  let start = 0;
  for (let i = 0; i < source.length; i++) {
    const c = source[i];
    if (c !== '{' && c !== '}' && c !== ';') continue;
    const frame = stack.at(-1) ?? { scope: 'namespace' };
    const header = source.slice(start, i);
    start = i + 1;
    if (c === '}') {
      stack.pop();
      continue;
    }
    if (frame.scope === 'body') {
      if (c === '{') stack.push({ scope: 'body' });
      continue;
    }

    const [marks, rest] = attributes(header);
    const declaration = rest
      .replace(/\bwhere\s+\w+\s*:[\s\S]*?(?=\bwhere\s|=>|$)/g, '')
      .trim();
    const hidden = /EditorBrowsableState\s*\.\s*Never/.test(marks);
    const inInterface = frame.type?.kind === 'interface';
    const visible =
      /\bpublic\b/.test(declaration) ||
      (inInterface && !/\b(private|internal|protected)\b/.test(declaration));
    const isPublic = visible && (frame.type?.public ?? true);
    const delegate = /\bdelegate\s[^(]*?(\w+)\s*(?:<[^(]*>)?\s*\(/.exec(
      declaration,
    );
    const match =
      /\b(class|struct|interface|enum|record(?:\s+(?:struct|class))?)\s+(\w+)/.exec(
        declaration,
      );
    const extension =
      /\bextension\s*(?:<[^(]*>)?\s*\(\s*(?:[\w.]+\s+)*?(\w+)\b/.exec(
        declaration,
      );

    if (delegate) {
      declare(delegate[1], {
        kind: 'delegate',
        public: isPublic,
        hidden,
        parent: frame.type,
        from,
      });
    } else if (match && !declaration.includes('=')) {
      const type = declare(
        match[2],
        {
          kind: match[1],
          public: isPublic,
          hidden,
          parent: frame.type,
          attribute:
            match[2].endsWith('Attribute') ||
            /:\s*\w*Attribute\b/.test(declaration),
          from,
        },
        arity(declaration.slice(match.index + match[0].length)),
      );
      if (c === ';') continue;
      if (type.kind === 'enum') {
        const end = source.indexOf('}', i);
        for (const value of source.slice(i + 1, end).split(',')) {
          const [valueMarks, text] = attributes(value);
          const name = /^\w+/.exec(text.trim())?.[0];
          if (name)
            type.members.set(name, {
              hidden: /EditorBrowsableState\s*\.\s*Never/.test(valueMarks),
              from,
            });
        }
        i = end;
        start = end + 1;
      } else stack.push({ scope: 'type', type });
    } else if (extension) {
      // extension(World world) { ... }: what a user writes as world.Name.
      const receiver = declare(extension[1], { from });
      stack.push({ scope: 'type', type: receiver });
    } else if (/^(?:file\s+)?namespace\b/.test(declaration)) {
      if (c === '{') stack.push({ scope: 'namespace' });
    } else {
      if (
        frame.type &&
        isPublic &&
        declaration &&
        !declaration.startsWith('=')
      ) {
        const name = memberName(declaration, frame.type.name);
        if (name && !frame.type.members.has(name))
          frame.type.members.set(name, { hidden, from });
      }
      if (c === '{') stack.push({ scope: 'body' });
    }
  }
  if (stack.some((frame) => frame.scope !== 'namespace'))
    throw new Error(`${from}: braces do not balance`);
}

function* files(dir: string, extension: string): Generator<string> {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (entry.name === 'bin' || entry.name === 'obj') continue;
    const path = join(dir, entry.name);
    if (entry.isDirectory()) yield* files(path, extension);
    else if (entry.name.endsWith(extension)) yield path;
  }
}

for (const project of ['EasyEcs.Core', 'EasyEcs.Native'])
  for (const file of files(join(root, 'src', project), '.cs')) parse(file);

// What ArityGenerator writes: types its templates declare, and the generic types and World members the API
// reference lists whose names it spells.
const templates = readFileSync(arityGenerator, 'utf8');
const templateFrom = relative(root, arityGenerator);
for (const [, kind, name] of templates.matchAll(
  /^\s*public (?:(?:sealed|static|readonly|ref) )*(class|struct|interface) (\w+)<\{\{/gm,
))
  declare(
    name,
    {
      kind,
      public: true,
      attribute: name.endsWith('Attribute'),
      from: templateFrom,
    },
    'template',
  );
const spelled = new Set(templates.match(/\w+/g));
if (existsSync(reference))
  for (const entry of readdirSync(reference)) {
    if (!entry.endsWith('.mdx') || entry.endsWith('.zh.mdx')) continue;
    const page = readFileSync(join(reference, entry), 'utf8');
    const full = /^title: "([\w.]+)/m.exec(page)?.[1];
    const title = full?.split('.').at(-1);
    const known = [...types.values()].some((type) => type.name === title);
    if (title && spelled.has(title) && !known)
      declare(title, {
        public: true,
        attribute: title.endsWith('Attribute'),
        from: templateFrom,
      });
    if (full !== 'World') continue;
    const world = declare('World', { from: templateFrom });
    for (const [, name] of page.matchAll(/^### `(\w+)` \[#/gm))
      if (name !== 'World' && spelled.has(name) && !world.members.has(name))
        world.members.set(name, { hidden: false, from: templateFrom });
  }

const isHidden = (type: Type): boolean =>
  type.hidden || (type.parent !== undefined && isHidden(type.parent));

const bare = (name: string) => name.replace(/(?<=.)Attribute$/, '');

const items = new Map<string, Item>();
const add = (item: Item) => {
  if (!(item.name in allowed))
    items.set(`${item.owner ?? ''}.${item.name}`, item);
};
for (const type of types.values()) {
  if (!type.public || isHidden(type)) continue;
  const name = type.attribute ? bare(type.name) : type.name;
  add({ name, label: name, kind: 'type', from: type.from });
  const whole = type.name === 'World' || type.name === 'WorldOptions';
  const kind = whole
    ? 'member'
    : type.kind === 'enum'
      ? 'enum value'
      : type.attribute
        ? 'attribute property'
        : undefined;
  if (!kind) continue;
  for (const [member, { hidden, from }] of type.members) {
    if (hidden) continue;
    add({
      name: member,
      label: `${name}.${member}`,
      owner: whole ? undefined : name,
      kind,
      from,
    });
  }
}

/** The words a page writes as code: its fences and inline spans, not its prose, frontmatter or comments. */
function codeWords(path: string): Set<string> {
  const text = readFileSync(path, 'utf8')
    .replace(/^---\n[\s\S]*?\n---\n/, '')
    .replace(/\{\/\*[\s\S]*?\*\/\}/g, '');
  const spans: string[] = [];
  const prose = text.replace(
    /^[ \t]*(`{3,})[^\n]*\n([\s\S]*?)^[ \t]*\1[ \t]*$/gm,
    (_, __, body: string) => {
      spans.push(body);
      return '\n';
    },
  );
  for (const paragraph of prose.split(/\n\s*\n/))
    for (const [, , span] of paragraph.matchAll(/(`+)([\s\S]*?)\1/g))
      spans.push(span);
  return new Set(spans.join('\n').match(/[A-Za-z_]\w*/g));
}

const names = (words: Set<string>, item: Item) => {
  const has = (word: string) =>
    words.has(word) || words.has(`${word}Attribute`);
  return has(item.name) && (!item.owner || has(item.owner));
};

const pages = [...files(guide, '.mdx')]
  .filter((path) => !path.endsWith('.zh.mdx'))
  .sort()
  .map((path) => {
    const zh = path.replace(/\.mdx$/, '.zh.mdx');
    return {
      page: relative(guide, path).replace(/\.mdx$/, ''),
      en: codeWords(path),
      zh: existsSync(zh) ? codeWords(zh) : new Set<string>(),
    };
  });

const asked = process.argv.slice(2);
if (asked.length > 0) {
  for (const wanted of asked) {
    const found = [...items.values()].filter(
      (item) => item.name === wanted || item.label === wanted,
    );
    if (found.length === 0) console.log(`${wanted}: not a name this checks`);
    for (const item of found) {
      console.log(`${item.label} (${item.kind}, ${item.from})`);
      for (const language of ['en', 'zh'] as const) {
        const where = pages.filter((page) => names(page[language], item));
        console.log(
          `  ${language}: ${where.map((page) => page.page).join(', ') || '-'}`,
        );
      }
    }
  }
  process.exit(0);
}

const all = [...items.values()].sort((a, b) => a.label.localeCompare(b.label));
const missing = all.filter((item) => !pages.some((p) => names(p.en, item)));
const untranslated = all
  .map((item) => ({
    item,
    pages: pages
      .filter((p) => names(p.en, item) && !names(p.zh, item))
      .map((p) => p.page),
  }))
  .filter((entry) => entry.pages.length > 0);

console.log(
  `${all.length} public names, ${missing.length} in no English guide page`,
);
for (const kind of [
  'type',
  'member',
  'enum value',
  'attribute property',
] as const) {
  const of = missing.filter((item) => item.kind === kind);
  if (of.length === 0) continue;
  console.log(`\n${kind} (${of.length}):`);
  for (const item of of) console.log(`  ${item.label}  ${item.from}`);
}
console.log(
  `\n${untranslated.length} names an English guide page writes and its Chinese page does not`,
);
for (const { item, pages } of untranslated)
  console.log(`  ${item.label}: ${pages.join(', ')}`);

process.exit(missing.length + untranslated.length > 0 ? 1 : 0);
