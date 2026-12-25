// A wave of monsters walks at the tower: the Node host of the world in ../../World.cs.
import { World } from 'easyecs-world';

const wave = 1000;
const world = World.create(); // loads the library and checks it against these bindings

const report = (ticks) => {
  const score = world.getScore();
  console.log(`after ${ticks} ticks: ${world.entityCount()} alive, ${score.killed} killed, ${score.leaked} leaked`);
};

const tower = world.getTower();
tower.range = 16;
world.setTower(tower);
console.log(`tower: range ${tower.range}, damage ${tower.damage}`);

// The whole wave in one call: a typed array per component. Positions and velocities are two floats each: x, y, x, y, ...
const positions = new Float32Array(2 * wave);
const velocities = new Float32Array(2 * wave);
const healths = new Int32Array(wave);
for (let i = 0; i < wave; i++) {
  positions.set([20 + (i % 40), i % 8], 2 * i);
  velocities[2 * i] = -(1 + (i % 2));
  healths[i] = 20 + 10 * (i % 3);
}
const ids = world.spawnMonsters(wave, { position: positions, velocity: velocities, health: healths });
console.log(`wave: ${world.entityCount()} monsters`);

for (let tick = 0; tick < 20; tick++) world.update();
report(20);

// The runs are typed arrays over the world's rows: no copy.
let health = 0;
let nearest = 1000;
for (const run of world.monstersRuns()) {
  for (let i = 0; i < run.count; i++) {
    health += run.health[i];
    nearest = Math.min(nearest, run.position[2 * i]);
  }
}
console.log(`the living: ${health} health left, the nearest at x = ${nearest}`);

// Copy by ids: the values of many entities in one call. A dead one reads as zero.
const first = new Int32Array(4);
const alive = world.getHealthMany(ids.slice(8, 12), first);
console.log(`of monsters 8 to 11, ${alive} alive, health ${first.join(' ')}`);

// The host system: monsters closer than 10 wade through mud at half speed. A function the update calls once with every
// run of the query, between the C# systems that walk and burn.
let slowed = 0;
const mud = world.addMonstersSystem('Mud', (runs) => {
  for (const run of runs) {
    for (let i = 0; i < run.count; i++) {
      if (run.position[2 * i] < 10) {
        run.position[2 * i] -= 0.5 * run.velocity[2 * i];
        slowed++;
      }
    }
  }
}, { after: 'MoveSystem', before: 'BurnSystem', writes: ['position'] });
for (let tick = 20; tick < 80; tick++) world.update();
report(80);
console.log(`the mud slowed ${slowed} steps`);

world.removeSystem(mud);
world.destroy();
