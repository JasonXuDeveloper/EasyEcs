// @ts-check
// The Node side of EasyEcs.Native's ABI (docs/plans/designs/interop.md WP3): drives the world of SmokeWorld.cs through the
// generated module (koffi). tests/EasyEcs.Native.Aot/smoke.sh node installs and runs it.
import assert from 'node:assert/strict';
import { ABI_VERSION, EasyEcsError, Status, World, layouts } from 'easyecs-world';

const world = World.create();
assert.equal(world.entityCount(), 4);

// Each update moves every entity by 1 and spawns one at 0; the Reap group destroys those at 3 or further.
for (let i = 0; i < 3; i++) world.update();
assert.equal(world.entityCount(), 7);
world.updateGroup(world.group('Reap'));
assert.equal(world.entityCount(), 3);

// A system's exception comes back as an EasyEcsError with its message.
assert.throws(() => world.updateGroup(world.group('Fail')), { name: 'EasyEcsError', status: Status.Failed, message: /the Fail group failed/ });
assert.ok(new EasyEcsError(Status.Failed, 'x') instanceof Error);
assert.throws(() => world.group('Nowhere'), { status: Status.InvalidArgument, message: /Nowhere/ });

// Spawn from typed arrays (a position is one float), read and write by id, as objects and as arrays.
const ids = world.spawnMovers(3, { position: new Float32Array([10, 20, 30]) });
assert.equal(ids.length, 3);
assert.equal(world.entityCount(), 6);
assert.deepEqual(world.getVelocity(ids[0]), { x: 0 });
assert.equal(world.setVelocityMany(ids, new Float32Array([1, 1, 1])), 3);
assert.equal(world.setPosition(ids[1], { x: 25 }), true);
const got = new Float32Array(3);
assert.equal(world.getPositionMany(ids, got), 3);
assert.deepEqual([...got], [10, 25, 30]);

// The runs: typed arrays over the world's rows, written in place.
let sum = 0;
let rows = 0;
for (const run of world.moversRuns()) {
  assert.equal(run.entities.length, run.count);
  for (let i = 0; i < run.count; i++) {
    sum += run.position[i];
    run.position[i] += 100;
  }
  rows += run.count;
}
assert.equal(rows, 6);
assert.equal(sum, 2 + 1 + 0 + 10 + 25 + 30);
world.update();
assert.deepEqual(world.getPosition(ids[0]), { x: 111 });

// The singleton, and a layout of mixed fields.
const clock = world.getClock();
assert.ok(clock);
world.setClock({ ticks: 40 });
world.update();
assert.equal(world.getClock()?.ticks, 41);
assert.equal(layouts.Unit.size, 32);
world.setUnit(ids[0], { team: 1, alive: true, health: 75, reach: { min: 0.5, max: 8 }, target: ids[1], slots: [7, -8, 9] });
const unit = world.getUnit(ids[0]);
assert.ok(unit);
assert.equal(unit.team, 1);
assert.equal(unit.alive, true);
assert.equal(unit.health, 75);
assert.deepEqual(unit.reach, { min: 0.5, max: 8 });
assert.equal(BigInt(unit.target), ids[1]);
assert.deepEqual(Array.from(unit.slots), [7, -8, 9]);

// A host system: a function over every run of the movers, after Move, writing positions.
let lifts = 0;
const before = world.getPosition(ids[1])?.x ?? NaN;
const lift = world.addMoversSystem('Lift', (runs) => {
  lifts++;
  for (const run of runs) for (let i = 0; i < run.count; i++) run.position[i] += 1000;
}, { after: 'Move', writes: ['position'] });
assert.equal(typeof lift, 'bigint');
world.update();
assert.equal(lifts, 1);
assert.deepEqual(world.getPosition(ids[1]), { x: before + 1 + 1000 });
assert.throws(() => world.addMoversSystem('Lost', () => {}, { after: 'Nowhere' }), { status: Status.InvalidArgument, message: /Nowhere/ });
assert.throws(() => world.addMoversSystem('Wide', () => {}, { writes: /** @type {any} */ (['speed']) }), RangeError);

// Its throw fails the update: an EasyEcsError naming the system, the throw as its cause; removed, it runs no more.
const failing = world.addMoversSystem('Failing', () => { throw new TypeError('no'); });
assert.throws(() => world.update(), (error) => error instanceof EasyEcsError && /Failing/.test(error.message) && error.cause instanceof TypeError);
assert.equal(world.removeSystem(failing), true);
assert.equal(world.removeSystem(failing), false);
assert.equal(world.removeSystem(lift), true);
world.update();
assert.equal(lifts, 2);

// A destroyed entity reads nothing; a destroyed world's handle is refused.
assert.equal(world.destroyEntity(ids[0]), true);
assert.equal(world.getPosition(ids[0]), null);
assert.equal(world.isAlive(ids[0]), false);
world.destroy();
assert.throws(() => world.update(), { status: Status.InvalidWorld });

console.log(`easyecs node smoke: ABI ${ABI_VERSION >>> 16}.${ABI_VERSION & 0xffff}, every check passed`);
