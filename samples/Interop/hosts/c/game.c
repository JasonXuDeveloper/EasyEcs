/* A wave of monsters walks at the tower: the C host of the world in ../../World.cs. It links the published library and
 * includes the header the build wrote. */
#include <stdio.h>
#include <stdlib.h>
#include "easyecs.g.h"

#define WAVE 1000

/* A failed call returns a negative status; the message is the calling thread's. */
static int32_t ok(int32_t status)
{
    if (status < 0)
    {
        fprintf(stderr, "easyecs: %s\n", easyecs_last_error());
        exit(1);
    }
    return status;
}

/* The host system: monsters closer than 10 wade through mud at half speed. Called once per update with every run of the
 * query, between the C# systems that walk and burn. */
static int32_t mud(void* user, const easyecs_monsters_run* runs, int32_t count)
{
    long* slowed = user;
    for (int32_t r = 0; r < count; r++)
        for (intptr_t i = 0; i < runs[r].count; i++)
            if (runs[r].position[i].x < 10)
            {
                runs[r].position[i].x -= 0.5f * runs[r].velocity[i].x;
                (*slowed)++;
            }
    return 0; /* negative: fail the system */
}

static void report(uint64_t world, int ticks)
{
    easyecs_score score;
    ok(easyecs_score_get(world, &score));
    printf("after %d ticks: %d alive, %d killed, %d leaked\n",
        ticks, ok(easyecs_entity_count(world)), score.killed, score.leaked);
}

int main(void)
{
    uint64_t world = 0;
    ok(easyecs_world_create(&world));

    easyecs_tower tower;
    ok(easyecs_tower_get(world, &tower));
    tower.range = 16;
    ok(easyecs_tower_set(world, &tower));
    printf("tower: range %g, damage %d\n", tower.range, tower.damage);

    /* The whole wave in one call: an array per component. */
    static easyecs_position positions[WAVE];
    static easyecs_velocity velocities[WAVE];
    static easyecs_health healths[WAVE];
    static uint64_t ids[WAVE];
    for (int i = 0; i < WAVE; i++)
    {
        positions[i] = (easyecs_position){(float)(20 + i % 40), (float)(i % 8)};
        velocities[i] = (easyecs_velocity){(float)-(1 + i % 2), 0};
        healths[i] = (easyecs_health){20 + 10 * (i % 3)};
    }
    ok(easyecs_monsters_spawn(world, WAVE, positions, velocities, healths, ids));
    printf("wave: %d monsters\n", ok(easyecs_entity_count(world)));

    for (int tick = 0; tick < 20; tick++)
        ok(easyecs_world_update(world));
    report(world, 20);

    /* The runs are the world's own rows: no copy. Two calls, as the array may be too small the first time. */
    int32_t found = ok(easyecs_monsters_runs(world, NULL, 0));
    easyecs_monsters_run* runs = malloc((size_t)found * sizeof *runs);
    ok(easyecs_monsters_runs(world, runs, found));
    long health = 0;
    float nearest = 1000;
    for (int32_t r = 0; r < found; r++)
        for (intptr_t i = 0; i < runs[r].count; i++)
        {
            health += runs[r].health[i].value;
            if (runs[r].position[i].x < nearest)
                nearest = runs[r].position[i].x;
        }
    free(runs);
    printf("the living: %ld health left, the nearest at x = %g\n", health, nearest);

    /* Copy by ids: the values of many entities in one call. A dead one reads as zero. */
    easyecs_health first[4];
    int32_t alive = ok(easyecs_health_get_many(world, ids + 8, 4, first));
    printf("of monsters 8 to 11, %d alive, health %d %d %d %d\n",
        alive, first[0].value, first[1].value, first[2].value, first[3].value);

    long slowed = 0;
    uint64_t system = 0;
    ok(easyecs_monsters_add_system(world, "Mud", 0, "MoveSystem", "BurnSystem", EASYECS_MONSTERS_WRITES_POSITION,
        mud, &slowed, &system));
    for (int tick = 20; tick < 80; tick++)
        ok(easyecs_world_update(world));
    report(world, 80);
    printf("the mud slowed %ld steps\n", slowed);

    ok(easyecs_world_remove_system(world, system));
    ok(easyecs_world_destroy(world));
    return 0;
}
