// File paths match across languages, even when the title has a translated suffix.
export function accordionId(title: string) {
  const file = /^[\w./-]+\.cs(?:proj)?\b/.exec(title)?.[0];
  return file && `file-${file.toLowerCase().replaceAll('/', '-')}`;
}
