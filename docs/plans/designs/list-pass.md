# A pass over an EntityList, and a cheaper check after rows moved (owner, L80)

**Goal.** A list walked again is faster than DefaultEcs at every size, and the first walk after listed entities moved costs less than
`world.Prefetch`. 0 B in steady state; nothing else slower.

## A. The pass

`targets.ForEach(static (ref Wounds w) => w.Taken += 20 - w.Resistance)`, and with values before the lambda, as `world.ForEach(lambda)` has them:
one form, one set of limits, compiled by the generator. `foreach` and `Prefetch` stay. Why it is faster: the body cannot reach the list,
so a block of 64 is checked once, and in a block of one table the column's address is loaded once, not per entity.

Prototype (`--dev` job, one round, us, the changes not subtracted, 2.10 GHz VM):

| No row moved | 1,000 | 10,000 | 100,000 | 262,144 |
| --- | --- | --- | --- | --- |
| DefaultEcs | 0.72 | 12.6 | 182 | 920 |
| `foreach` | 1.72 | 15.9 | 218 | 856 |
| Pass | 0.70 | 9.4 | 138 | 463 |
| Pass, the world's count compared after each row | 1.00 | 10.1 | 147 | 490 |

To settle: a body that may change the structure (compare the count, as above, only where the body can), entities without the component or not
alive (skipped, as a query skips them), change ticks, `Entity` and several components, filters, managed and optional columns, an entity
listed twice (no vector form may write it twice at once), the list changed by its own body.

## B. The check after rows moved

The world logs the entity of each vacated row (its count is the place in the log), only once an `EntityList` exists. A walk turns the entries since the
block's last check into a bitmap by entity id and tests its own ids against it: 32 KB for 262,144 entities, where asking the tables is
a random read an entity. Only the entities found are looked up. Events that rewrite whole tables (clear, sort, restore) are not logged: the full
check answers for them, as for a log that was overrun and for short lists.

Prototype (as above; one entity / 1 % of the units moved, the changes in the time):

| Walk | 10,000 | 100,000 | 262,144 |
| --- | --- | --- | --- |
| `foreach`, tables asked | 29.7 / 41.3 | 594 / 830 | 1,820 / 3,057 |
| `foreach`, bitmap | 26.7 / 37.1 | 317 / 578 | 1,276 / 2,532 |
| Pass, bitmap | 22.8 / 34.7 | 283 / 532 | 1,140 / 2,447 |
| `world.Prefetch` | 29.2 / 34.8 | 482 / 625 | 1,520 / 2,165 |

Open: the "moved" cases have units in two tables, so every block is mixed and each entity finds its column by its table; how much of
22.8 against 9.4 is that, and how much the scan. Two walks of a parallel stage must not build the bitmap at once. The cost for a structural
change in worlds with and without a list. 1,000 entities (level in the prototype) and 10 % moved (still behind `world.Prefetch`).
