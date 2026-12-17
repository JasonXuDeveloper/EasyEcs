// The Rust side of EasyEcs.Native's ABI (docs/plans/designs/interop.md WP3): drives the world of SmokeWorld.cs through the
// generated easyecs-world crate (over the published easyecs and easyecs-sys). tests/EasyEcs.Native.Aot/smoke.sh rust builds and runs it.
use easyecs_world::{Entity, Group, MoversRun, Position, Reach, Unit, Velocity, World};
use std::sync::atomic::{AtomicUsize, Ordering};
use std::sync::Arc;

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let mut world = World::create()?;
    assert_eq!(world.entity_count()?, 4);

    // Each update moves every entity by 1 and spawns one at 0; the Reap group destroys those at 3 or further.
    for _ in 0..3 {
        world.update()?;
    }
    assert_eq!(world.entity_count()?, 7);
    let reap = world.group("Reap")?;
    world.update_group(reap)?;
    assert_eq!(world.entity_count()?, 3);

    // A system's exception comes back as an error with its message.
    let fail = world.group("Fail")?;
    let error = world.update_group(fail).unwrap_err();
    assert_eq!(error.status, easyecs_world::sys::EASYECS_FAILED);
    assert!(error.message.contains("the Fail group failed"), "{error}");
    assert!(world.group("Nowhere").unwrap_err().message.contains("Nowhere"));

    // Spawn from slices, read and write by id.
    let positions = [Position { x: 10.0 }, Position { x: 20.0 }, Position { x: 30.0 }];
    let ids = world.spawn_movers(3, Some(&positions), None)?;
    assert_eq!(world.entity_count()?, 6);
    assert_eq!(world.get_velocity(ids[0])?.map(|v| v.x), Some(0.0), "no velocities given: default values");
    world.set_velocity_many(&ids, &[Velocity { x: 1.0 }; 3])?;
    assert!(world.set_position(ids[1], &Position { x: 25.0 })?);
    let mut got = [Position::default(); 3];
    assert_eq!(world.get_position_many(&ids, &mut got)?, 3);
    assert_eq!((got[0].x, got[1].x, got[2].x), (10.0, 25.0, 30.0));

    // The runs: the world's rows as slices, written in place.
    let mut sum = 0.0;
    let mut rows = 0;
    for run in world.movers_runs()? {
        assert_eq!(run.entities.len(), run.position.len());
        for p in run.position.iter_mut() {
            sum += p.x;
            p.x += 100.0;
        }
        rows += run.entities.len();
    }
    assert_eq!(rows, 6);
    assert_eq!(sum, 2.0 + 1.0 + 0.0 + 10.0 + 25.0 + 30.0, "the survivors at 2, 1 and 0, the spawned three");
    world.update()?;
    assert_eq!(world.get_position(ids[0])?.map(|p| p.x), Some(111.0));

    // The singleton, and a layout of mixed fields.
    let mut clock = world.get_clock()?.expect("Tick adds the clock");
    clock.ticks = 40;
    world.set_clock(&clock)?;
    world.update()?;
    assert_eq!(world.get_clock()?.map(|c| c.ticks), Some(41));
    let unit = Unit { team: 1, alive: true, health: 75, reach: Reach { min: 0.5, max: 8.0 }, target: ids[1].0, slots: [7, -8, 9] };
    assert!(world.set_unit(ids[0], &unit)?);
    let back = world.get_unit(ids[0])?.expect("set above");
    assert_eq!((back.team, back.alive, back.health, back.reach.min, back.reach.max), (1, true, 75, 0.5, 8.0));
    assert_eq!((Entity(back.target), back.slots), (ids[1], [7, -8, 9]));

    // A host system: a closure over every run of the movers, after Move, writing positions.
    let lifts = Arc::new(AtomicUsize::new(0));
    let counted = lifts.clone();
    let before = world.get_position(ids[1])?.expect("alive").x;
    let lift = world.add_movers_system("Lift", Group(0), Some("Move"), None, MoversRun::POSITION, move |runs| {
        counted.fetch_add(1, Ordering::Relaxed);
        for run in runs {
            for p in run.position.iter_mut() {
                p.x += 1000.0;
            }
        }
        Ok(())
    })?;
    world.update()?;
    assert_eq!(lifts.load(Ordering::Relaxed), 1);
    assert_eq!(world.get_position(ids[1])?.map(|p| p.x), Some(before + 1.0 + 1000.0), "Move's step, then Lift's");
    assert!(world.add_movers_system("Lost", Group(0), Some("Nowhere"), None, 0, |_| Ok(())).unwrap_err().message.contains("Nowhere"));

    // Its error, or its panic, fails the update with the system's name; removed, it runs no more.
    let failing = world.add_movers_system("Failing", Group(0), None, None, 0, |_| {
        Err(easyecs_world::Error { status: easyecs_world::sys::EASYECS_FAILED, message: String::from("no") })
    })?;
    let error = world.update().unwrap_err();
    assert!(error.message.contains("Failing"), "{error}");
    assert!(world.remove_system(failing)?);
    assert!(!world.remove_system(failing)?);
    let hook = std::panic::take_hook();
    std::panic::set_hook(Box::new(|_| {}));
    let panicking = world.add_movers_system("Panicking", Group(0), None, None, 0, |_| panic!("boom"))?;
    assert!(world.update().unwrap_err().message.contains("Panicking"));
    std::panic::set_hook(hook);
    assert!(world.remove_system(panicking)?);
    assert!(world.remove_system(lift)?);
    world.update()?;
    assert_eq!(lifts.load(Ordering::Relaxed), 3, "the two failed updates ran Lift first");

    // A destroyed entity reads nothing; a world moves to another thread (Send) and is destroyed when dropped there.
    assert!(world.destroy_entity(ids[0])?);
    assert!(world.get_position(ids[0])?.is_none());
    assert!(!world.is_alive(ids[0])?);
    std::thread::spawn(move || {
        assert_eq!(world.entity_count().unwrap(), 11);
    })
    .join()
    .unwrap();

    let version = easyecs_world::abi_version();
    println!("easyecs rust smoke: ABI {}.{}, every check passed", version >> 16, version & 0xFFFF);
    Ok(())
}
