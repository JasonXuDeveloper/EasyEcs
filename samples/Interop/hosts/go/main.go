// A wave of monsters walks at the tower: the Go host of the world in ../../World.cs.
package main

import (
	"fmt"
	"log"

	easyecs "easyecs-world"
)

const wave = 1000

func check(err error) {
	if err != nil {
		log.Fatal(err)
	}
}

func report(world *easyecs.World, ticks int) {
	score, _, err := world.GetScore()
	check(err)
	alive, err := world.EntityCount()
	check(err)
	fmt.Printf("after %d ticks: %d alive, %d killed, %d leaked\n", ticks, alive, score.Killed, score.Leaked)
}

func main() {
	world, err := easyecs.Create() // checks the library against these bindings
	check(err)
	defer world.Destroy()

	tower, _, err := world.GetTower()
	check(err)
	tower.Range = 16
	check(world.SetTower(tower))
	fmt.Printf("tower: range %v, damage %d\n", tower.Range, tower.Damage)

	// The whole wave in one call: a slice per component.
	positions := make([]easyecs.Position, wave)
	velocities := make([]easyecs.Velocity, wave)
	healths := make([]easyecs.Health, wave)
	for i := range wave {
		positions[i] = easyecs.Position{X: float32(20 + i%40), Y: float32(i % 8)}
		velocities[i] = easyecs.Velocity{X: float32(-(1 + i%2))}
		healths[i] = easyecs.Health{Value: int32(20 + 10*(i%3))}
	}
	ids, err := world.SpawnMonsters(wave, positions, velocities, healths)
	check(err)
	count, err := world.EntityCount()
	check(err)
	fmt.Printf("wave: %d monsters\n", count)

	for range 20 {
		check(world.Update())
	}
	report(world, 20)

	// The runs are slices over the world's rows: no copy.
	runs, err := world.MonstersRuns()
	check(err)
	health := int32(0)
	nearest := float32(1000)
	for _, run := range runs {
		for i := range run.Entities {
			health += run.Health[i].Value
			nearest = min(nearest, run.Position[i].X)
		}
	}
	fmt.Printf("the living: %d health left, the nearest at x = %v\n", health, nearest)

	// Copy by ids: the values of many entities in one call. A dead one reads as zero.
	first := make([]easyecs.Health, 4)
	alive, err := world.GetHealthMany(ids[8:12], first)
	check(err)
	fmt.Printf("of monsters 8 to 11, %d alive, health %d %d %d %d\n",
		alive, first[0].Value, first[1].Value, first[2].Value, first[3].Value)

	// The host system: monsters closer than 10 wade through mud at half speed. A function the update calls once with
	// every run of the query, between the C# systems that walk and burn. It must not call the world.
	slowed := 0
	mud, err := world.AddMonstersSystem("Mud", 0, "MoveSystem", "BurnSystem", easyecs.MonstersWritesPosition,
		func(runs []easyecs.MonstersRun) error {
			for _, run := range runs {
				for i := range run.Position {
					if run.Position[i].X < 10 {
						run.Position[i].X -= 0.5 * run.Velocity[i].X
						slowed++
					}
				}
			}
			return nil
		})
	check(err)
	for tick := 20; tick < 80; tick++ {
		check(world.Update())
	}
	report(world, 80)
	fmt.Printf("the mud slowed %d steps\n", slowed)

	_, err = world.RemoveSystem(mud)
	check(err)
}
