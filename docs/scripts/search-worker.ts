import { writeFile } from 'node:fs/promises';
import { workerData } from 'node:worker_threads';
import {
  type AdvancedOptions,
  initAdvancedSearch,
} from 'fumadocs-core/search/server';

const { file, options }: { file: string; options: AdvancedOptions } =
  workerData;
const index = await initAdvancedSearch(options).export();
await writeFile(file, JSON.stringify(index));
