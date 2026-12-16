/* The C side of EasyEcs.Native's ABI (docs/plans/designs/interop.md WP1-WP3): drives the world of SmokeWorld.cs through the
 * library Native AOT published, as a host of any language does, with the declarations of the header the bindings writer
 * generated (easyecs.g.h: its _Static_asserts check every struct against .NET's layout). tests/EasyEcs.Native.Aot/smoke.sh c
 * publishes, compiles and runs it (CI too). */
#include <stdio.h>
#include <string.h>

#include "easyecs.g.h"

/* An entity is its EntityId's 8 bytes: the version in the low 32 bits, the index in the high 32. */
static uint64_t entity(uint32_t index, uint32_t version) { return (uint64_t)index << 32 | version; }

static int failures = 0;

#define CHECK(expression, expected) check(#expression, (long long)(expression), (long long)(expected), __LINE__)
static void check(const char* what, long long got, long long expected, int line)
{
    if (got == expected) return;
    fprintf(stderr, "smoke.c:%d: %s is %lld, expected %lld (last error: %s)\n", line, what, got, expected, easyecs_last_error());
    failures++;
}

/* 1.2: host systems. Lift adds 1000 to every position the movers query holds, after Move; Breaker tries a structural
 * change inside its callback (refused: the world's structure is frozen there), Reenter an update of its own world. */
static int32_t lift(void* user, const easyecs_movers_run* runs, int32_t count)
{
    ++*(int*)user;
    for (int32_t r = 0; r < count; r++)
        for (intptr_t i = 0; i < runs[r].count; i++) runs[r].position[i].x += 1000;
    return 0;
}

static int32_t breaker(void* user, const easyecs_movers_run* runs, int32_t count)
{
    uint64_t world = *(const uint64_t*)user;
    return count > 0 ? easyecs_entity_destroy(world, runs[0].entities[0]) : 0; /* a status: no exception reaches C */
}

static int32_t reenter(void* user, const easyecs_movers_run* runs, int32_t count)
{
    (void)runs;
    (void)count;
    return easyecs_world_update(*(const uint64_t*)user);
}

int main(void)
{
    uint32_t version = easyecs_abi_version();
    CHECK(version >> 16, EASYECS_ABI_VERSION >> 16); /* the major the header was written for */
    CHECK((version & 0xFFFF) >= (EASYECS_ABI_VERSION & 0xFFFF), 1); /* and at least its minor */
    CHECK(strlen(easyecs_last_error()), 0); /* nothing failed yet */

    uint64_t world = 0;
    CHECK(easyecs_world_create(&world), EASYECS_OK);
    CHECK(world != 0, 1);
    CHECK(easyecs_entity_count(world), 4);

    /* Each update moves every entity by 1 and spawns one at 0 (Move, then Spawn). */
    for (int i = 0; i < 3; i++) CHECK(easyecs_world_update(world), EASYECS_OK);
    CHECK(easyecs_entity_count(world), 7);
    CHECK(easyecs_entity_is_alive(world, entity(0, 1)), 1);

    /* The Reap group destroys the entities at 3 or further: the four the world started with. */
    int32_t reap = -1, fallback = -1;
    CHECK(easyecs_world_group(world, "Reap", &reap), EASYECS_OK);
    CHECK(reap > 0, 1);
    CHECK(easyecs_world_group(world, "Default", &fallback), EASYECS_OK);
    CHECK(fallback, 0);
    CHECK(easyecs_world_update_group(world, reap), EASYECS_OK);
    CHECK(easyecs_entity_count(world), 3);
    CHECK(easyecs_entity_is_alive(world, entity(0, 1)), 0);

    /* The first spawned entity (index 4), destroyed by id; again: no longer alive. */
    CHECK(easyecs_entity_destroy(world, entity(4, 1)), 1);
    CHECK(easyecs_entity_destroy(world, entity(4, 1)), 0);
    CHECK(easyecs_entity_count(world), 2);

    /* Failures come back as statuses with a message; no exception crosses into C. */
    int32_t fail = -1;
    CHECK(easyecs_world_group(world, "Fail", &fail), EASYECS_OK);
    CHECK(easyecs_world_update_group(world, fail), EASYECS_FAILED);
    CHECK(strstr(easyecs_last_error(), "the Fail group failed") != NULL, 1);
    int32_t none = 0;
    CHECK(easyecs_world_group(world, "Nowhere", &none), EASYECS_INVALID_ARGUMENT);
    CHECK(strstr(easyecs_last_error(), "Nowhere") != NULL, 1);
    CHECK(easyecs_world_group(world, NULL, &none), EASYECS_INVALID_ARGUMENT);
    CHECK(easyecs_world_update_group(world, -1), EASYECS_INVALID_ARGUMENT);
    CHECK(easyecs_world_create(NULL), EASYECS_INVALID_ARGUMENT);

    /* A destroyed world's handle is refused, also once another world took its slot. */
    CHECK(easyecs_world_destroy(world), EASYECS_OK);
    CHECK(easyecs_world_update(world), EASYECS_INVALID_WORLD);
    CHECK(easyecs_world_destroy(world), EASYECS_INVALID_WORLD);
    uint64_t second = 0;
    CHECK(easyecs_world_create(&second), EASYECS_OK);
    CHECK(second != world, 1);
    CHECK(easyecs_entity_count(world), EASYECS_INVALID_WORLD);
    CHECK(easyecs_entity_count(second), 4);
    CHECK(easyecs_entity_count(0), EASYECS_INVALID_WORLD);

    /* 1.1. The layouts a binding checks at load. */
    CHECK(easyecs_size_of("position"), sizeof(easyecs_position));
    CHECK(easyecs_size_of("clock"), sizeof(easyecs_clock));
    CHECK(easyecs_size_of("movers_run"), sizeof(easyecs_movers_run));
    CHECK(easyecs_size_of("unit"), sizeof(easyecs_unit));
    CHECK(easyecs_size_of("movers"), EASYECS_INVALID_ARGUMENT);

    /* Spawn three movers from arrays; read and write them by id, one at a time and as arrays. */
    easyecs_position positions[3] = {{10}, {20}, {30}};
    easyecs_velocity velocities[3] = {{1}, {2}, {3}};
    uint64_t ids[3] = {0};
    CHECK(easyecs_movers_spawn(second, 3, positions, velocities, ids), 3);
    CHECK(easyecs_entity_count(second), 7);
    easyecs_position p = {0};
    CHECK(easyecs_position_get(second, ids[1], &p), 1);
    CHECK(p.x == 20.0f, 1);
    p.x = 25;
    CHECK(easyecs_position_set(second, ids[1], &p), 1);
    easyecs_position got[3];
    CHECK(easyecs_position_get_many(second, ids, 3, got), 3);
    CHECK(got[1].x == 25.0f && got[2].x == 30.0f, 1);
    easyecs_velocity still[3] = {{1}, {1}, {1}};
    CHECK(easyecs_velocity_set_many(second, ids, 3, still), 3);
    CHECK(easyecs_velocity_remove(second, ids[2]), 1); /* its row stays, without the component: no run holds it */

    /* The runs: one table, the four first entities and two spawned (the third lacks a velocity), written in place. */
    easyecs_movers_run runs[4];
    CHECK(easyecs_movers_runs(second, runs, 4), 1);
    CHECK(runs[0].count, 6);
    float sum = 0;
    for (intptr_t i = 0; i < runs[0].count; i++)
    {
        sum += runs[0].position[i].x;
        runs[0].position[i].x += 100; /* the host's own system */
    }
    CHECK(sum == 35.0f, 1);
    CHECK(runs[0].entities[4], ids[0]);
    CHECK(easyecs_position_get(second, ids[0], &p), 1);
    CHECK(p.x == 110.0f, 1);

    /* The world's systems go on from there: Move adds the velocity, Tick counts in the Clock singleton. */
    CHECK(easyecs_world_update(second), EASYECS_OK);
    CHECK(easyecs_position_get(second, ids[0], &p), 1);
    CHECK(p.x == 111.0f, 1);
    easyecs_clock clock = {0};
    CHECK(easyecs_clock_get(second, &clock), 1);
    CHECK(clock.ticks, 1);
    clock.ticks = 10;
    CHECK(easyecs_clock_set(second, &clock), EASYECS_OK);
    CHECK(easyecs_world_update(second), EASYECS_OK);
    CHECK(easyecs_clock_get(second, &clock), 1);
    CHECK(clock.ticks, 11);

    /* A layout of mixed fields crosses whole: every field set from C reads back from .NET, after an update. */
    easyecs_unit unit = {.team = 1, .alive = true, .health = 75, .reach = {.min = 0.5f, .max = 8}, .target = ids[1], .slots = {7, -8, 9}};
    CHECK(easyecs_unit_set(second, ids[0], &unit), 1);
    CHECK(easyecs_world_update(second), EASYECS_OK);
    easyecs_unit back = {0};
    CHECK(easyecs_unit_get(second, ids[0], &back), 1);
    CHECK(back.team == 1 && back.alive && back.health == 75 && back.reach.min == 0.5f && back.reach.max == 8.0f, 1);
    CHECK(back.target == ids[1] && back.slots[0] == 7 && back.slots[1] == -8 && back.slots[2] == 9, 1);

    /* 1.2. A host system at its place: after Move, writing positions; its group's updates call it with every run. */
    int lifts = 0;
    uint64_t lifter = 0, broken = 0, again = 0;
    CHECK(easyecs_movers_add_system(second, "Lift", 0, "Move", NULL, EASYECS_MOVERS_WRITES_POSITION, lift, &lifts, &lifter), EASYECS_OK);
    CHECK(lifter != 0, 1);
    CHECK(easyecs_position_get(second, ids[1], &p), 1);
    float before = p.x;
    CHECK(easyecs_world_update(second), EASYECS_OK);
    CHECK(lifts, 1);
    CHECK(easyecs_position_get(second, ids[1], &p), 1);
    CHECK(p.x == before + 1 + 1000, 1); /* Move's step, then Lift's */
    CHECK(easyecs_movers_add_system(second, "Lost", 0, "Nowhere", NULL, 0, lift, &lifts, &broken), EASYECS_INVALID_ARGUMENT);
    CHECK(strstr(easyecs_last_error(), "Nowhere") != NULL, 1);
    CHECK(easyecs_movers_add_system(second, "Wide", 0, NULL, NULL, 1u << 2, lift, &lifts, &broken), EASYECS_INVALID_ARGUMENT);
    CHECK(easyecs_movers_add_system(second, "Null", 0, NULL, NULL, 0, NULL, &lifts, &broken), EASYECS_INVALID_ARGUMENT);

    /* A structural change inside a callback fails as a status; the system fails the update, which says why. */
    CHECK(easyecs_movers_add_system(second, "Breaker", 0, NULL, NULL, 0, breaker, &second, &broken), EASYECS_OK);
    int32_t entities = easyecs_entity_count(second);
    CHECK(easyecs_world_update(second), EASYECS_FAILED);
    CHECK(strstr(easyecs_last_error(), "Breaker") != NULL, 1);
    CHECK(strstr(easyecs_last_error(), "frozen") != NULL, 1);
    CHECK(easyecs_entity_count(second), entities + 1); /* Spawn ran; Breaker destroyed nothing */
    CHECK(easyecs_world_remove_system(second, broken), 1);
    CHECK(easyecs_world_remove_system(second, broken), 0);
    CHECK(easyecs_movers_add_system(second, "Reenter", 0, NULL, NULL, 0, reenter, &second, &again), EASYECS_OK);
    CHECK(easyecs_world_update(second), EASYECS_FAILED);
    CHECK(strstr(easyecs_last_error(), "cannot update") != NULL, 1);
    CHECK(easyecs_world_remove_system(second, again), 1);
    CHECK(easyecs_world_update(second), EASYECS_OK);
    CHECK(lifts, 4); /* every update but none: the failed ones ran Lift before failing */
    CHECK(easyecs_world_remove_system(second, lifter), 1);
    CHECK(easyecs_world_update(second), EASYECS_OK);
    CHECK(lifts, 4);

    /* A destroyed entity's id reads nothing. */
    CHECK(easyecs_entity_destroy(second, ids[0]), 1);
    CHECK(easyecs_position_get(second, ids[0], &p), 0);
    CHECK(easyecs_position_set(second, ids[0], &p), 0);
    CHECK(easyecs_position_get_many(second, ids, -1, got), EASYECS_INVALID_ARGUMENT);
    CHECK(strstr(easyecs_last_error(), "easyecs_position_get_many") != NULL, 1);
    CHECK(easyecs_world_destroy(second), EASYECS_OK);

    if (failures != 0) return 1;
    printf("easyecs smoke: ABI %u.%u, every check passed\n", version >> 16, version & 0xFFFF);
    return 0;
}
