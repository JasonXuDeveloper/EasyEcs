/* The fixed part of EasyEcs.Native from Node, over koffi: what every world published as a Native AOT library exports,
 * whatever its components. A C# project's build writes its own module (easyecs-world) beside the library: its open()
 * loads the library through load() below, declares the project's functions on the same koffi library, and its World
 * extends WorldCore with the project's components, singletons, queries and host systems. Depend on that module: it
 * re-exports what is here. Node calls from one thread, so a world is never called from two at once. */

import koffi from 'koffi';

/** koffi itself: the generated module declares its types and functions with this instance (a type registered by one
 * copy of koffi is unknown to another). */
export { koffi };

/** The ABI this package was written for: major << 16 | minor. */
export const ABI_VERSION = 0x00010002;

/** A function's status: 0 or a count when it succeeded, negative when it failed. */
export const Status = Object.freeze({ Ok: 0, Failed: -1, InvalidWorld: -2, InvalidArgument: -3 });

/** A failed call: its status and the library's message. */
export class EasyEcsError extends Error {
  constructor(status, message, cause) {
    super(message, cause === undefined ? undefined : { cause });
    this.name = 'EasyEcsError';
    this.status = status;
  }
}

let loaded = null;

/**
 * Loads the library at `file` once and declares its fixed functions: the koffi library (for the project's own
 * functions) and those functions. A second call returns the first library, whatever its file.
 */
export function load(file) {
  if (loaded) return loaded;
  const lib = koffi.load(file);
  const c = {
    easyecs_abi_version: lib.func('uint32_t easyecs_abi_version()'),
    easyecs_last_error: lib.func('const char * easyecs_last_error()'),
    easyecs_world_create: lib.func('int32_t easyecs_world_create(void * world)'),
    easyecs_world_destroy: lib.func('int32_t easyecs_world_destroy(uint64_t world)'),
    easyecs_world_update: lib.func('int32_t easyecs_world_update(uint64_t world)'),
    easyecs_world_group: lib.func('int32_t easyecs_world_group(uint64_t world, const char * name, void * group)'),
    easyecs_world_update_group: lib.func('int32_t easyecs_world_update_group(uint64_t world, int32_t group)'),
    easyecs_entity_count: lib.func('int32_t easyecs_entity_count(uint64_t world)'),
    easyecs_entity_destroy: lib.func('int32_t easyecs_entity_destroy(uint64_t world, uint64_t entity)'),
    easyecs_entity_is_alive: lib.func('int32_t easyecs_entity_is_alive(uint64_t world, uint64_t entity)'),
    easyecs_size_of: lib.func('int32_t easyecs_size_of(const char * name)'),
    easyecs_world_remove_system: lib.func('int32_t easyecs_world_remove_system(uint64_t world, uint64_t system)'),
  };
  loaded = { lib, c };
  return loaded;
}

function fixed() {
  if (!loaded) throw new EasyEcsError(Status.InvalidArgument, 'the library is not loaded: open() it first');
  return loaded.c;
}

/** A call's status, or the EasyEcsError of a negative one with the library's message. */
export function check(status) {
  if (status < 0) throw new EasyEcsError(status, fixed().easyecs_last_error());
  return status;
}

/** The library's ABI version: major << 16 | minor. */
export function abiVersion() {
  return fixed().easyecs_abi_version();
}

/** Throws unless the library serves the ABI `want` (major << 16 | minor): the same major, at least its minor. */
export function checkAbi(want) {
  const version = abiVersion();
  if (version >>> 16 !== want >>> 16 || (version & 0xffff) < (want & 0xffff))
    throw new EasyEcsError(Status.InvalidArgument, `the library's ABI is ${version >>> 16}.${version & 0xffff}, these bindings were written for ${want >>> 16}.${want & 0xffff}`);
}

/** Throws unless each of the library's types (by C name) is as many bytes as `sizes` says. */
export function checkSizes(sizes) {
  const c = fixed();
  for (const [name, size] of Object.entries(sizes)) {
    const got = c.easyecs_size_of(name);
    if (got !== size) throw new EasyEcsError(Status.InvalidArgument, `${name} is ${got} bytes in the library, ${size} in these bindings: build them again`);
  }
}

/** The mask of a host system's writes: each name a column of the query (`columns`). */
export function writesOf(writes, columns, query) {
  let mask = 0;
  for (const name of writes) {
    const bit = columns.indexOf(name);
    if (bit < 0) throw new RangeError(`query ${query} has no column ${name} (${columns.join(', ')})`);
    mask |= 1 << bit;
  }
  return mask;
}

/** A world of the library: the calls every world has; its handle and entities are BigInts. */
export class WorldCore {
  /** A new world's handle, made by the library's [ExportWorld] method. */
  static createHandle() {
    const handle = new BigUint64Array(1);
    check(fixed().easyecs_world_create(handle));
    return handle[0];
  }

  constructor(handle) {
    /** The handle, as the C functions take it. */
    this.handle = handle;
    /** The host systems' registered callbacks, by system handle (unregistered when removed or destroyed). */
    this._systems = new Map();
    /** The first error a host system's function threw during the running update. */
    this._failure = null;
  }

  /** Destroys the world: its handle turns stale, its host systems' callbacks are released. */
  destroy() {
    check(fixed().easyecs_world_destroy(this.handle));
    for (const callback of this._systems.values()) koffi.unregister(callback);
    this._systems.clear();
  }

  /** Runs every system once; a host system's error is thrown as the cause of the update's. */
  update() {
    this._ran(fixed().easyecs_world_update(this.handle));
  }

  /** The status of an update: a host system's own error (thrown from its function) rethrown as its cause. */
  _ran(status) {
    const failure = this._failure;
    this._failure = null;
    if (status < 0) throw new EasyEcsError(status, fixed().easyecs_last_error(), failure ?? undefined);
  }

  /** The id of the group whose type is named `name` ("Default" is 0): look it up once, keep it. */
  group(name) {
    const group = new Int32Array(1);
    check(fixed().easyecs_world_group(this.handle, name, group));
    return group[0];
  }

  /** Runs the systems of one group. */
  updateGroup(group) {
    this._ran(fixed().easyecs_world_update_group(this.handle, group));
  }

  /** How many entities are alive. */
  entityCount() {
    return check(fixed().easyecs_entity_count(this.handle));
  }

  /** Whether the entity (that incarnation) is alive. */
  isAlive(entity) {
    return check(fixed().easyecs_entity_is_alive(this.handle, entity)) === 1;
  }

  /** Destroys the entity: true, or false when it was not alive. */
  destroyEntity(entity) {
    return check(fixed().easyecs_entity_destroy(this.handle, entity)) === 1;
  }

  /** Takes a host system out of the schedule: true, or false when it was not there. */
  removeSystem(system) {
    const removed = check(fixed().easyecs_world_remove_system(this.handle, system)) === 1;
    if (removed) {
      koffi.unregister(this._systems.get(system));
      this._systems.delete(system);
    }
    return removed;
  }

  /**
   * Adds a host system through a query's add function: `proto` is its callback's koffi prototype, `decode` turns the
   * callback's (runs, count) into the runs `system` takes, and `add(callback, id)` makes the call, writing the handle
   * into `id`. The function's throw is kept as the update's cause and fails the system. Its handle.
   */
  _addSystem(proto, system, decode, add) {
    const callback = koffi.register((user, runs, count) => {
      try {
        system(decode(runs, count));
        return 0;
      } catch (error) {
        this._failure ??= error;
        return Status.Failed;
      }
    }, koffi.pointer(proto));
    const id = new BigUint64Array(1);
    try {
      check(add(callback, id));
    } catch (error) {
      koffi.unregister(callback);
      throw error;
    }
    this._systems.set(id[0], callback);
    return id[0];
  }
}
