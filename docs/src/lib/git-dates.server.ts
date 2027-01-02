import { execFileSync } from 'node:child_process';

/** A shallow clone reports its oldest commit as the last edit of untouched files. */
export const hasFullHistory = (() => {
  try {
    return (
      execFileSync('git', ['rev-parse', '--is-shallow-repository'], {
        encoding: 'utf8',
        stdio: ['ignore', 'pipe', 'ignore'],
      }).trim() === 'false'
    );
  } catch {
    // git-history.ts already reports missing Git and failed fetches.
    return false;
  }
})();

// Follow renames from doc/ and copies (notably translated reference pages)
// in one history walk instead of launching a git log process for every page.
function readDates() {
  const dates = new Map<string, string>();
  const history = execFileSync(
    'git',
    [
      '-C',
      '..',
      '-c',
      'core.quotepath=off',
      'log',
      '--reverse',
      '--format=%aI',
      '--diff-filter=ACR',
      '--find-copies-harder',
      '--name-status',
      '--',
      'doc',
      'docs/content',
    ],
    { encoding: 'utf8', maxBuffer: 16 * 1024 * 1024 },
  );
  let date: string | undefined;
  for (const line of history.split('\n')) {
    if (!line) continue;
    if (/^\d/.test(line)) {
      date = new Date(line).toISOString();
      continue;
    }
    const [status, from, to] = line.split('\t');
    const file = to ?? from;
    if (date && !dates.has(file)) {
      dates.set(file, status === 'A' ? date : (dates.get(from) ?? date));
    }
  }
  return dates;
}

let dates: Map<string, string> | undefined;

export function firstCommitDate(file: string) {
  if (!hasFullHistory) return undefined;
  dates ??= readDates();
  return dates.get(`docs/${file}`);
}
