# W12: the decision records due (checklist)

Sources: `docs-pass.md` section 3, the sections of `docs-todos.md` named there, the ledger (`owner-decisions.md`), the
notes of backlog step 3. Ticked = written in both languages. Claims were checked against the source in full or by spot check (mostly spot
checks from D149 on); numbers are the drafts'. Reserved numbers are kept;
new records take D143 on.

## Reserved numbers
- [x] D115 a hook is found by its name (EECS090); [x] D116 `[WithAny]` 2-9 types and `[GroupBy]` on a member;
      [x] D117 `EntityRandom.Tick` is advanced by `Update`
- [x] D121 pass fusion
- [x] D123 large tables on 2 MiB pages (explicit huge pages dropped)
- [x] D124 copy-on-write `DynamicBuffer` lists
- [x] D132 element loops share the vector-loop core
- [x] D133 the cell step (`Cell<TCell,TTile>`)
- [x] D137 ordered tables and cluster boxes
- [x] D138 compaction per machine, `Lanes.Selection`
- [x] D139 the pair form; [x] D140 pair ties and the nearest form

## New records (D143 on)
- [x] D143 declarations not added
- [x] D144 names taken from the reference designs, and names kept
- [x] D145 not added: timer wheel, NUMA / hybrid cores, batch probes
- [x] D146 wide components on ARM64
- [x] D147 prefetching behind cache-size gates
- [x] D148 vector loops inline the user's calls; switches as lane masks; every stage catches
- [x] D149 the lane kernel
- [x] D150 two reduction chains; lanes that are not skipped
- [x] D151 components of another assembly are read as in source
- [x] D152 fewer copies; incremental snapshots
- [x] D153 `Emitted<T>` keeps the chunks' lists
- [x] D154 symmetric pairs; what the pair pass did not take
- [x] D155 streaming stores past the last-level cache
- [x] D156 tiles: two buffers, sleeping, tile reads, pools
- [x] D157 `[GaussSeidel]` sweeps
- [x] D158 `MaxRows`
- [x] D159 generator and analyzer cost in the IDE
- [x] D160 analyzer matching and candidates
- [x] D161 VoxelServer and the zombie field: generator gaps declined
- [x] D162 owner calls on the newest forms (`c.Columns`, EECS116, `CopyEntities`, not built)
- [x] D163 reservations fault their pages in
- [x] D164 parallel forms weighed and not built
- [x] D165 `[Tile]`, `SlotsPerAxis`, `[MinBy]` / `[MaxBy]`, `Beside`
- [x] D166 inline arrays as lanes; `ParallelFor` takes a lambda
- [x] D167 halo exchange: push halos not kept, no overlap of interior and ring
- [x] D168 queries stamp the rows they visit; tuple keys
- [x] D169 shorter generated text
- [x] D170 columns come from mimalloc
- [x] D171 mimalloc under Native AOT and WebAssembly
- [x] D172 one tombstone list per table
- [x] D173 emit lists and buffer reserves belong to the world
- [x] D174 `EasyEcs.Native`: a world as a C library
- [x] D175 bindings for C, Rust, Go and Node, and their packages
- [x] D176 host systems

- [x] D177 the runner's one call of an item; a merging pass of one chunk runs uncut
- [x] D178 generated entry points and their namespace; [x] D179 sorts and cluster searches keep their scratch
- [x] D180 the benchmark job; [x] D181 the site's numbers come from CI

## Records amended or rewritten
- [x] D97 (EECS086 and EECS089 are warnings), D126 (the line a masked word starts on), D139 (lists on ARM64), D143
      (countdown timers), D156 (column loads), D162 (EECS120)
- [x] D15 (net10.0, runs on .NET 10 and later), D21 paragraph
- [x] D22 (title; run-alone test)
- [x] D28 (uninitialized resize)
- [x] D73 (push halo points to D167)
- [x] D77 (rewritten, no history)
- [x] D80 (lambda)
- [x] D90 (items once "left for later" are done)
- [x] D122, D127 (`Pow`, math per lane), D131 (`Require` opens wide forms), D135
- [x] D125 / D130 (merging passes: 64 chunks of at least 32 KB)
- [x] D128 (allocation tests warm up first)
- [x] D129 (no code fix for names never released)
- [x] D142 (guide folders)

## Then
- [x] `roadmap.mdx` / `.zh.mdx`
- [x] ticks in `docs-todos.md`, D numbers in the ledger and backlog
- [x] `bun run check`, DocCheck on the four pages, `tools/agents.sh --check`

## Left in the ledger as due (no record in this package)
A7, L3 (glossary), L2 (grids page), L8 (pages), G8, G9, G11, G13, G14, T3, T4, T7, T8 (sample pages and their
rewrite), G24 (the demo page).
