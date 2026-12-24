# W12: the decision records due (checklist)

Sources: `docs-pass.md` section 3, the sections of `docs-todos.md` named there, the ledger (`owner-decisions.md`), the
notes of backlog step 3. Ticked = written in both languages and checked against the source. Reserved numbers are kept;
new records take D143 on.

## Reserved numbers
- [ ] D115 a hook is found by its name (EECS090); [ ] D116 `[WithAny]` 2-9 types and `[GroupBy]` on a member;
      [ ] D117 `EntityRandom.Tick` is advanced by `Update`
- [ ] D121 pass fusion
- [ ] D123 large tables on 2 MiB pages (explicit huge pages dropped)
- [ ] D124 copy-on-write `DynamicBuffer` lists
- [ ] D132 element loops share the vector-loop core
- [ ] D133 the cell step (`Cell<TCell,TTile>`)
- [ ] D137 ordered tables and cluster boxes
- [ ] D138 compaction per machine, `Lanes.Selection`
- [ ] D139 the pair form; [ ] D140 pair ties and the nearest form

## New records (D143 on)
- [ ] D143 declarations not added
- [ ] D144 names taken from the reference designs, and names kept
- [ ] D145 not added: timer wheel, NUMA / hybrid cores, batch probes
- [ ] D146 wide components on ARM64
- [ ] D147 prefetching behind cache-size gates
- [ ] D148 vector loops inline the user's calls; switches as lane masks; every stage catches
- [ ] D149 the lane kernel
- [ ] D150 two reduction chains; lanes that are not skipped
- [ ] D151 components of another assembly are read as in source
- [ ] D152 fewer copies; incremental snapshots
- [ ] D153 `Emitted<T>` keeps the chunks' lists
- [ ] D154 symmetric pairs; what the pair pass did not take
- [ ] D155 streaming stores past the last-level cache
- [ ] D156 tiles: two buffers, sleeping, tile reads, pools
- [ ] D157 `[GaussSeidel]` sweeps
- [ ] D158 `MaxRows`
- [ ] D159 generator and analyzer cost in the IDE
- [ ] D160 analyzer matching and candidates
- [ ] D161 VoxelServer and the zombie field: generator gaps declined
- [ ] D162 owner calls on the newest forms (`c.Columns`, EECS116, `CopyEntities`, not built)
- [ ] D163 reservations fault their pages in
- [ ] D164 parallel forms weighed and not built
- [ ] D165 `[Tile]`, `SlotsPerAxis`, `[MinBy]` / `[MaxBy]`, `Beside`
- [ ] D166 inline arrays as lanes; `ParallelFor` takes a lambda
- [ ] D167 halo exchange: push halos not kept, no overlap of interior and ring
- [ ] D168 queries stamp the rows they visit; tuple keys
- [ ] D169 shorter generated text
- [ ] D170 columns come from mimalloc
- [ ] D171 mimalloc under Native AOT and WebAssembly
- [ ] D172 one tombstone list per table
- [ ] D173 emit lists and buffer reserves belong to the world
- [ ] D174 `EasyEcs.Native`: a world as a C library
- [ ] D175 bindings for C, Rust, Go and Node, and their packages
- [ ] D176 host systems

## Records amended or rewritten
- [ ] D15 (net10.0, runs on .NET 10 and later), D21 paragraph
- [ ] D22 (title; run-alone test)
- [ ] D28 (uninitialized resize)
- [ ] D73 (push halo points to D167)
- [ ] D77 (rewritten, no history)
- [ ] D80 (lambda)
- [ ] D90 (items once "left for later" are done)
- [ ] D122, D127 (`Pow`, math per lane), D131 (`Require` opens wide forms), D135
- [ ] D125 / D130 (merging passes: 64 chunks of at least 32 KB)
- [ ] D128 (allocation tests warm up first)
- [ ] D129 (no code fix for names never released)
- [ ] D142 (guide folders)

## Then
- [ ] `roadmap.mdx` / `.zh.mdx`
- [ ] ticks in `docs-todos.md`, D numbers in the ledger and backlog
- [ ] `bun run check`, DocCheck on the four pages, `tools/agents.sh --check`
