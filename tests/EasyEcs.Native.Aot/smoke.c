/* The C side of EasyEcs.Native's ABI (docs/plans/designs/interop.md WP1, WP2): drives the world of SmokeWorld.cs through the
 * library Native AOT published, as a host of any language does. CI: dotnet publish tests/EasyEcs.Native.Aot -c Release
 * -r linux-x64 -o artifacts/native-abi; cc -std=c11 -Wall -Werror tests/EasyEcs.Native.Aot/smoke.c -Lartifacts/native-abi
 * -l:EasyEcs.Native.Aot.so -Wl,-rpath,'$ORIGIN' -o artifacts/native-abi/smoke; artifacts/native-abi/smoke.
 * The declarations below are NativeAbi's list and the exports of SmokeWorld.cs' types (the header writer, backlog N3,
 * will generate them). */
#include <stdint.h>
#include <stdio.h>
#include <string.h>

uint32_t easyecs_abi_version(void);
const char* easyecs_last_error(void);
int32_t easyecs_world_create(uint64_t* world);
int32_t easyecs_world_destroy(uint64_t world);
int32_t easyecs_world_update(uint64_t world);
int32_t easyecs_world_group(uint64_t world, const char* name, int32_t* group);
int32_t easyecs_world_update_group(uint64_t world, int32_t group);
int32_t easyecs_entity_count(uint64_t world);
int32_t easyecs_entity_destroy(uint64_t world, uint64_t entity);
int32_t easyecs_entity_is_alive(uint64_t world, uint64_t entity);
int32_t easyecs_size_of(const char* name);

/* 1.1: the exports of SmokeWorld.cs' types, laid out as the C# structs declare them. */
typedef struct { float x; } Position;
typedef struct { float x; } Velocity;
typedef struct { int64_t ticks; } Clock;
typedef struct { intptr_t count; const uint64_t* entities; Position* position; Velocity* velocity; } easyecs_movers_run;
int32_t easyecs_position_get(uint64_t world, uint64_t entity, Position* value);
int32_t easyecs_position_set(uint64_t world, uint64_t entity, const Position* value);
int32_t easyecs_position_remove(uint64_t world, uint64_t entity);
int32_t easyecs_position_get_many(uint64_t world, const uint64_t* entities, int32_t count, Position* values);
int32_t easyecs_position_set_many(uint64_t world, const uint64_t* entities, int32_t count, const Position* values);
int32_t easyecs_velocity_get(uint64_t world, uint64_t entity, Velocity* value);
int32_t easyecs_velocity_set(uint64_t world, uint64_t entity, const Velocity* value);
int32_t easyecs_velocity_remove(uint64_t world, uint64_t entity);
int32_t easyecs_velocity_get_many(uint64_t world, const uint64_t* entities, int32_t count, Velocity* values);
int32_t easyecs_velocity_set_many(uint64_t world, const uint64_t* entities, int32_t count, const Velocity* values);
int32_t easyecs_clock_get(uint64_t world, Clock* value);
int32_t easyecs_clock_set(uint64_t world, const Clock* value);
int32_t easyecs_movers_spawn(uint64_t world, int32_t count, const Position* position, const Velocity* velocity, uint64_t* entities);
int32_t easyecs_movers_runs(uint64_t world, easyecs_movers_run* runs, int32_t capacity);

enum { EASYECS_OK = 0, EASYECS_FAILED = -1, EASYECS_INVALID_WORLD = -2, EASYECS_INVALID_ARGUMENT = -3 };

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

int main(void)
{
    uint32_t version = easyecs_abi_version();
    CHECK(version >> 16, 1); /* the major this program was written against */
    CHECK((version & 0xFFFF) >= 1, 1); /* and at least the minor: 1.1's exports */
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
    CHECK(easyecs_size_of("position"), sizeof(Position));
    CHECK(easyecs_size_of("clock"), sizeof(Clock));
    CHECK(easyecs_size_of("movers_run"), sizeof(easyecs_movers_run));
    CHECK(easyecs_size_of("movers"), EASYECS_INVALID_ARGUMENT);

    /* Spawn three movers from arrays; read and write them by id, one at a time and as arrays. */
    Position positions[3] = {{10}, {20}, {30}};
    Velocity velocities[3] = {{1}, {2}, {3}};
    uint64_t ids[3] = {0};
    CHECK(easyecs_movers_spawn(second, 3, positions, velocities, ids), 3);
    CHECK(easyecs_entity_count(second), 7);
    Position p = {0};
    CHECK(easyecs_position_get(second, ids[1], &p), 1);
    CHECK(p.x == 20.0f, 1);
    p.x = 25;
    CHECK(easyecs_position_set(second, ids[1], &p), 1);
    Position got[3];
    CHECK(easyecs_position_get_many(second, ids, 3, got), 3);
    CHECK(got[1].x == 25.0f && got[2].x == 30.0f, 1);
    Velocity still[3] = {{1}, {1}, {1}};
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
    Clock clock = {0};
    CHECK(easyecs_clock_get(second, &clock), 1);
    CHECK(clock.ticks, 1);
    clock.ticks = 10;
    CHECK(easyecs_clock_set(second, &clock), EASYECS_OK);
    CHECK(easyecs_world_update(second), EASYECS_OK);
    CHECK(easyecs_clock_get(second, &clock), 1);
    CHECK(clock.ticks, 11);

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
