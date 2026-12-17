/* The fixed part of EasyEcs.Native from Node: the types of index.mjs. A project's generated module (easyecs-world)
 * extends WorldCore and re-exports the rest. */

import * as koffi from 'koffi';
import type { LibraryHandle, TypeObject } from 'koffi';

export { koffi };

/** The ABI this package was written for: major << 16 | minor. */
export declare const ABI_VERSION: number;
export declare const Status: Readonly<{ Ok: 0; Failed: -1; InvalidWorld: -2; InvalidArgument: -3 }>;

export declare class EasyEcsError extends Error {
  readonly status: number;
  /** A host system's own error (what its function threw), when the update failed for it. */
  readonly cause?: unknown;
  constructor(status: number, message: string, cause?: unknown);
}

/** An entity: its EntityId's 8 bytes (the version in the low 32 bits, the index in the high 32). */
export type Entity = bigint;

/** The fixed functions of a loaded library, by C name. */
export type FixedFunctions = Readonly<Record<string, (...args: any[]) => any>>;

/** Loads the library at `file` once: the koffi library and its fixed functions. */
export declare function load(file: string): { readonly lib: LibraryHandle; readonly c: FixedFunctions };
export declare function check(status: number): number;
export declare function abiVersion(): number;
export declare function checkAbi(want: number): void;
export declare function checkSizes(sizes: Record<string, number>): void;
export declare function writesOf(writes: readonly string[], columns: readonly string[], query: string): number;

export declare class WorldCore {
  static createHandle(): bigint;
  constructor(handle: bigint);
  /** The handle, as the C functions take it. */
  readonly handle: bigint;
  destroy(): void;
  update(): void;
  group(name: string): number;
  updateGroup(group: number): void;
  entityCount(): number;
  isAlive(entity: Entity): boolean;
  destroyEntity(entity: Entity): boolean;
  removeSystem(system: bigint): boolean;
  protected _addSystem<R>(
    proto: TypeObject,
    system: (runs: R) => void,
    decode: (runs: unknown, count: number) => R,
    add: (callback: bigint, id: BigUint64Array) => number,
  ): bigint;
}
