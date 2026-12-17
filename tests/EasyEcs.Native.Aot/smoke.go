// The Go side of EasyEcs.Native's ABI (docs/plans/designs/interop.md WP3): drives the world of SmokeWorld.cs through the
// generated package (cgo). tests/EasyEcs.Native.Aot/smoke.sh go builds and runs it.
package main

import (
	"errors"
	"fmt"
	"os"
	"strings"
	"sync"

	easyecs "easyecs-world"
)

func must[T any](value T, err error) T {
	if err != nil {
		panic(err)
	}
	return value
}

func expect(ok bool, format string, args ...any) {
	if !ok {
		fmt.Fprintf(os.Stderr, "smoke.go: "+format+"\n", args...)
		os.Exit(1)
	}
}

func main() {
	world := must(easyecs.Create())
	expect(must(world.EntityCount()) == 4, "four entities to start")

	// Each update moves every entity by 1 and spawns one at 0; the Reap group destroys those at 3 or further.
	for i := 0; i < 3; i++ {
		must(0, world.Update())
	}
	expect(must(world.EntityCount()) == 7, "seven after three updates")
	must(0, world.UpdateGroup(must(world.Group("Reap"))))
	expect(must(world.EntityCount()) == 3, "three after the reap")

	// A system's exception comes back as an *easyecs.Error with its message.
	var failure *easyecs.Error
	err := world.UpdateGroup(must(world.Group("Fail")))
	expect(errors.As(err, &failure) && failure.Status == easyecs.StatusFailed && strings.Contains(failure.Message, "the Fail group failed"), "the failure: %v", err)
	_, err = world.Group("Nowhere")
	expect(errors.As(err, &failure) && failure.Status == easyecs.StatusInvalidArgument, "an unknown group: %v", err)

	// Spawn from slices, read and write by id.
	ids := must(world.SpawnMovers(3, []easyecs.Position{{X: 10}, {X: 20}, {X: 30}}, nil))
	expect(must(world.EntityCount()) == 6, "six after the spawn")
	velocity, found, err := world.GetVelocity(ids[0])
	expect(err == nil && found && velocity.X == 0, "no velocities given: default values")
	expect(must(world.SetVelocityMany(ids, []easyecs.Velocity{{X: 1}, {X: 1}, {X: 1}})) == 3, "three velocities set")
	expect(must(world.SetPosition(ids[1], easyecs.Position{X: 25})), "a position set")
	got := make([]easyecs.Position, 3)
	expect(must(world.GetPositionMany(ids, got)) == 3 && got[0].X == 10 && got[1].X == 25 && got[2].X == 30, "positions read: %v", got)

	// The runs: slices over the world's rows, written in place.
	var sum float32
	rows := 0
	for _, run := range must(world.MoversRuns()) {
		expect(len(run.Entities) == len(run.Position), "a run's columns are as long as its entities")
		for i := range run.Position {
			sum += run.Position[i].X
			run.Position[i].X += 100
		}
		rows += len(run.Entities)
	}
	expect(rows == 6 && sum == 2+1+0+10+25+30, "six rows summing 68: %d, %v", rows, sum)
	must(0, world.Update())
	position, _, _ := world.GetPosition(ids[0])
	expect(position.X == 111, "the run's write, then Move: %v", position.X)

	// The singleton, and a layout of mixed fields.
	must(0, world.SetClock(easyecs.Clock{Ticks: 40}))
	must(0, world.Update())
	clock, found, _ := world.GetClock()
	expect(found && clock.Ticks == 41, "the clock ticked: %v", clock.Ticks)
	unit := easyecs.Unit{Team: 1, Alive: true, Health: 75, Reach: easyecs.Reach{Min: 0.5, Max: 8}, Target: uint64(ids[1]), Slots: [3]int16{7, -8, 9}}
	expect(must(world.SetUnit(ids[0], unit)), "a unit set")
	back, found, _ := world.GetUnit(ids[0])
	expect(found && back == unit, "the unit read back: %+v", back)

	// A host system: a function over every run of the movers, after Move, writing positions.
	lifts := 0
	before, _, _ := world.GetPosition(ids[1])
	lift := must(world.AddMoversSystem("Lift", 0, "Move", "", easyecs.MoversWritesPosition, func(runs []easyecs.MoversRun) error {
		lifts++
		for _, run := range runs {
			for i := range run.Position {
				run.Position[i].X += 1000
			}
		}
		return nil
	}))
	must(0, world.Update())
	after, _, _ := world.GetPosition(ids[1])
	expect(lifts == 1 && after.X == before.X+1+1000, "Move's step, then Lift's: %v -> %v", before.X, after.X)
	_, err = world.AddMoversSystem("Lost", 0, "Nowhere", "", 0, func([]easyecs.MoversRun) error { return nil })
	expect(errors.As(err, &failure) && strings.Contains(failure.Message, "Nowhere"), "an unknown system to order by: %v", err)

	// Its error, or its panic, fails the update with the system's name and the error as the cause.
	refused := errors.New("no")
	failing := must(world.AddMoversSystem("Failing", 0, "", "", 0, func([]easyecs.MoversRun) error { return refused }))
	err = world.Update()
	expect(errors.As(err, &failure) && strings.Contains(failure.Message, "Failing") && errors.Is(err, refused), "a failing system: %v", err)
	expect(must(world.RemoveSystem(failing)) && !must(world.RemoveSystem(failing)), "removed once")
	panicking := must(world.AddMoversSystem("Panicking", 0, "", "", 0, func([]easyecs.MoversRun) error { panic("boom") }))
	err = world.Update()
	expect(errors.As(err, &failure) && strings.Contains(failure.Message, "Panicking") && failure.Cause != nil, "a panicking system: %v", err)
	expect(must(world.RemoveSystem(panicking)) && must(world.RemoveSystem(lift)), "removed")
	must(0, world.Update())
	expect(lifts == 3, "the two failed updates ran Lift first: %d", lifts)

	// Goroutines share a world: its mutex serializes their calls.
	var group sync.WaitGroup
	for i := 0; i < 8; i++ {
		group.Add(1)
		go func() {
			defer group.Done()
			for j := 0; j < 100; j++ {
				_, found, err := world.GetPosition(ids[1])
				expect(found && err == nil, "a position read from a goroutine: %v", err)
				must(world.EntityCount())
			}
		}()
	}
	group.Wait()

	// A destroyed entity reads nothing; a destroyed world's handle is refused.
	expect(must(world.DestroyEntity(ids[0])), "destroyed")
	_, found, _ = world.GetPosition(ids[0])
	expect(!found && !must(world.IsAlive(ids[0])), "a destroyed entity reads nothing")
	must(0, world.Destroy())
	err = world.Update()
	expect(errors.As(err, &failure) && failure.Status == easyecs.StatusInvalidWorld, "a destroyed world: %v", err)

	version := easyecs.AbiVersion()
	fmt.Printf("easyecs go smoke: ABI %d.%d, every check passed\n", version>>16, version&0xFFFF)
}
