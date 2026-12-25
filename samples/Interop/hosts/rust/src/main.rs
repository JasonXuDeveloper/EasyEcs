//! A wave of monsters walks at the tower: the Rust host of the world in ../../World.cs.

use std::sync::atomic::{AtomicUsize, Ordering};
use std::sync::Arc;

use easyecs_world::{Error, Group, Health, MonstersRun, Position, Velocity, World};

const WAVE: usize = 1000;

fn report(world: &World, ticks: u32) -> Result<(), Error> {
    let score = world.get_score()?.expect("World.cs adds it");
    println!("after {ticks} ticks: {} alive, {} killed, {} leaked", world.entity_count()?, score.killed, score.leaked);
    Ok(())
}

fn main() -> Result<(), Error> {
    let mut world = World::create()?; // checks the library against these bindings

    let mut tower = world.get_tower()?.expect("World.cs adds it");
    tower.range = 16.0;
    world.set_tower(&tower)?;
    println!("tower: range {}, damage {}", tower.range, tower.damage);

    // The whole wave in one call: a slice per component.
    let positions: Vec<_> = (0..WAVE).map(|i| Position { x: (20 + i % 40) as f32, y: (i % 8) as f32 }).collect();
    let velocities: Vec<_> = (0..WAVE).map(|i| Velocity { x: -((1 + i % 2) as f32), y: 0.0 }).collect();
    let healths: Vec<_> = (0..WAVE).map(|i| Health { value: (20 + 10 * (i % 3)) as i32 }).collect();
    let ids = world.spawn_monsters(WAVE, Some(&positions), Some(&velocities), Some(&healths))?;
    println!("wave: {} monsters", world.entity_count()?);

    for _ in 0..20 {
        world.update()?;
    }
    report(&world, 20)?;

    // The runs are slices over the world's rows: no copy, and the world stays borrowed while you hold them.
    let mut health = 0;
    let mut nearest = 1000.0_f32;
    for run in world.monsters_runs()? {
        health += run.health.iter().map(|h| h.value).sum::<i32>();
        nearest = run.position.iter().fold(nearest, |nearest, p| nearest.min(p.x));
    }
    println!("the living: {health} health left, the nearest at x = {nearest}");

    // Copy by ids: the values of many entities in one call. A dead one reads as zero.
    let mut first = [Health::default(); 4];
    let alive = world.get_health_many(&ids[8..12], &mut first)?;
    let [a, b, c, d] = first.map(|h| h.value);
    println!("of monsters 8 to 11, {alive} alive, health {a} {b} {c} {d}");

    // The host system: monsters closer than 10 wade through mud at half speed. A closure the update calls once with
    // every run of the query, between the C# systems that walk and burn.
    let slowed = Arc::new(AtomicUsize::new(0));
    let counter = slowed.clone();
    let mud = world.add_monsters_system("Mud", Group(0), Some("MoveSystem"), Some("BurnSystem"), MonstersRun::POSITION, move |runs| {
        for run in runs {
            for (position, velocity) in run.position.iter_mut().zip(run.velocity.iter()) {
                if position.x < 10.0 {
                    position.x -= 0.5 * velocity.x;
                    counter.fetch_add(1, Ordering::Relaxed);
                }
            }
        }
        Ok(())
    })?;
    for _ in 20..80 {
        world.update()?;
    }
    report(&world, 80)?;
    println!("the mud slowed {} steps", slowed.load(Ordering::Relaxed));

    world.remove_system(mud)?;
    Ok(()) // dropping the world destroys it
}
