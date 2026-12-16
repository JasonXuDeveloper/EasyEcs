using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using EasyEcs.Native.Bindings;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// The bindings writer (src/EasyEcs.Native.Bindings, interop.md WP3) over this assembly's exports (NativeComponentExportTests'
// attributes): the model the generator wrote into it, each type measured as the runtime lays it out, padding where C
// would lay it out otherwise, and the files of each language. The files themselves compile and run in
// tests/EasyEcs.Native.Aot/smoke.sh (C, Rust, Node, Go).

public struct BytesAfterAByte
{
    public byte Flag;
    public Int128 Big; // no binding spells it out: bytes, which C aligns to 1 where .NET aligns it to 16
}

public struct BytesFirst
{
    public Int128 Big;
    public byte Flag; // C's struct ends at 17 bytes, .NET's at 32
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct PackedByOne
{
    public byte A;
    public int B;
}

public class BindingsWriterTests
{
    private static readonly Model Exports = Model.Read(typeof(NativePos).Assembly.Location, "EasyEcs.UnitTest")!;

    [Test]
    public void EachExportedTypeIsMeasuredAsTheRuntimeLaysItOut()
    {
        var clock = Exports.Structs.Single(s => s.Name == "easyecs_native_clock");
        Assert.That(clock.Size, Is.EqualTo(Unsafe.SizeOf<NativeClock>()));
        Assert.That(clock.Fields.Select(f => (f.Name, f.Type, f.Offset)), Is.EqualTo(new[] { ("ticks", "int64_t", 0), ("dt", "float", 8) }),
            "no padding: C ends the struct at the same 16 bytes");
        // A record struct's positional member is a property: its backing field, by the property's name.
        Assert.That(Exports.Structs.Single(s => s.Name == "easyecs_native_key").Fields.Single(), Is.EqualTo(new Field("key", "int32_t", 0, 0, 4, false)));
        var pos = Exports.Structs.Single(s => s.Name == "easyecs_native_pos");
        Assert.That(pos.Fields.Select(f => f.Offset), Is.EqualTo(new[] { 0, 4 }));
        Assert.That(Exports.Components.Select(c => (c.Name, c.Singleton)),
            Is.EquivalentTo(new[] { ("marker", false), ("native_key", false), ("native_clock", true), ("native_pos", false), ("native_vel", false), ("native_heat", false) }));
    }

    [Test]
    public void AQuerysRunIsACountAndPointers()
    {
        var movers = Exports.Queries.Single(q => q.Name == "movers");
        Assert.That(movers.Run.Name, Is.EqualTo("easyecs_movers_run"));
        Assert.That(movers.Run.Fields.Select(f => (f.Name, f.Type, f.Offset)), Is.EqualTo(new[]
        {
            ("count", "intptr_t", 0), ("entities", "const uint64_t*", 8), ("native_pos", "easyecs_native_pos*", 16), ("native_vel", "easyecs_native_vel*", 24),
        }));
        Assert.That(movers.Run.Size, Is.EqualTo(Unsafe.SizeOf<MoversRun>()), "the run NativeComponentExportTests declares as C does");
    }

    [Test]
    public void TheFunctionsAreTheExportsOfTheAssembly()
    {
        // Every function of the model is an [UnmanagedCallersOnly] export of the generated class, and the other way round.
        var exported = typeof(EasyEcs.Generated.WorldExports).GetMethods()
            .Select(m => m.GetCustomAttributes(typeof(UnmanagedCallersOnlyAttribute), false).OfType<UnmanagedCallersOnlyAttribute>().SingleOrDefault()?.EntryPoint)
            .Where(e => e != null);
        Assert.That(Exports.Functions.Select(f => f.Symbol), Is.EquivalentTo(exported));
        Assert.That(Exports.Of("movers", "spawn").Parameters.Select(p => p.Type + " " + p.Name),
            Is.EqualTo(new[] { "uint64_t world", "int32_t count", "const easyecs_native_pos* native_pos", "const easyecs_native_vel* native_vel", "uint64_t* entities" }));
    }

    [Test]
    public void BytesAlignedPastWhereCPlacesThemArePadded()
    {
        var s = Model.Measure("easyecs_x", typeof(BytesAfterAByte), [["field", "Flag", "flag", "uint8_t", "0"], ["field", "Big", "big", "bytes", "0"]], []);
        Assert.That(s.Fields.Select(f => (f.Name, f.Type, f.Count, f.Offset, f.Padding)), Is.EqualTo(new[]
        {
            ("flag", "uint8_t", 0, 0, false), ("_pad0", "uint8_t", 15, 1, true), ("big", "uint8_t", 16, 16, false),
        }));
        Assert.That(s.Size, Is.EqualTo(Unsafe.SizeOf<BytesAfterAByte>()));
        var tail = Model.Measure("easyecs_y", typeof(BytesFirst), [["field", "Big", "big", "bytes", "0"], ["field", "Flag", "flag", "uint8_t", "0"]], []);
        Assert.That(tail.Fields.Last(), Is.EqualTo(new Field("_pad0", "uint8_t", 15, 17, 15, true)), "up to .NET's 32 bytes");
    }

    [Test]
    public void APackedLayoutIsRefused() =>
        Assert.That(() => Model.Measure("easyecs_p", typeof(PackedByOne), [["field", "A", "a", "uint8_t", "0"], ["field", "B", "b", "int32_t", "0"]], []),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("PackedByOne.B lies at byte 1, where C places it at 4"));

    [Test]
    public void EachLanguageStatesEveryFunctionAndLayout()
    {
        string header = CHeader.Write(Exports);
        foreach (var f in Exports.Functions) Assert.That(header, Does.Contain($" {f.Symbol}("), f.Symbol);
        Assert.That(header, Does.Contain("EASYECS_STATIC_ASSERT(sizeof(easyecs_native_clock) == 16, ")
            .And.Contain("EASYECS_STATIC_ASSERT(offsetof(easyecs_native_clock, dt) == 8, ")
            .And.Contain("#define EASYECS_INVALID_WORLD (-2)"));
        var rust = RustCrates.Write(Exports, "/lib").ToDictionary(f => f.Path, f => f.Text);
        Assert.That(rust["easyecs-sys/src/lib.rs"], Does.Contain("pub fn easyecs_movers_runs(world: u64, runs: *mut easyecs_movers_run, capacity: i32) -> i32;")
            .And.Contain("const _: () = assert!(core::mem::offset_of!(easyecs_native_clock, dt) == 8,"));
        Assert.That(rust["easyecs/src/lib.rs"], Does.Contain("pub fn movers_runs(&mut self) -> Result<MoversRuns<'_>>")
            .And.Contain("unsafe impl Send for World {}").And.Contain("_not_sync: PhantomData<core::cell::Cell<()>>"));
        var node = NodeModule.Write(Exports, "/lib").ToDictionary(f => f.Path, f => f.Text);
        Assert.That(node["index.mjs"], Does.Contain("f.easyecs_native_clock_get = lib.func('int32_t easyecs_native_clock_get(uint64_t world, void * value)');")
            .And.Contain("NativeClock: { size: 16, offsets: { ticks: 0, dt: 8 } },"));
        Assert.That(node["index.d.ts"], Does.Contain("moversRuns(): MoversRun[];").And.Contain("nativePos: Float32Array;"));
        var go = GoPackage.Write(Exports, "/lib").ToDictionary(f => f.Path, f => f.Text);
        Assert.That(go["easyecs.go"], Does.Contain("_ = [1]struct{}{}[unsafe.Offsetof(NativeClock{}.Dt)-8]")
            .And.Contain("func (w *World) MoversRuns() ([]MoversRun, error) {"));
        Assert.That(go["easyecs.g.h"], Is.EqualTo(header), "the package includes the C header");
    }

    [Test]
    public void EachLanguageAddsHostSystemsOverAQuery()
    {
        string header = CHeader.Write(Exports);
        Assert.That(header, Does.Contain("typedef int32_t (*easyecs_movers_system_fn)(void* user, const easyecs_movers_run* runs, int32_t count);")
            .And.Contain("#define EASYECS_MOVERS_WRITES_NATIVE_VEL (1u << 1)"));
        Assert.That(header.IndexOf("typedef int32_t (*easyecs_movers_system_fn)"), Is.LessThan(header.IndexOf("easyecs_movers_add_system(")), "declared before the functions");
        var rust = RustCrates.Write(Exports, "/lib").ToDictionary(f => f.Path, f => f.Text);
        Assert.That(rust["easyecs-sys/src/lib.rs"], Does.Contain("pub type easyecs_movers_system_fn = Option<unsafe extern \"C\" fn(user: *mut core::ffi::c_void, runs: *const easyecs_movers_run, count: i32) -> i32>;"));
        Assert.That(rust["easyecs/src/lib.rs"], Does.Contain("F: FnMut(MoversRuns<'_>) -> Result<()> + Send + 'static,")
            .And.Contain("std::panic::catch_unwind").And.Contain("pub const NATIVE_POS: u32 = sys::EASYECS_MOVERS_WRITES_NATIVE_POS;"));
        var node = NodeModule.Write(Exports, "/lib").ToDictionary(f => f.Path, f => f.Text);
        Assert.That(node["index.mjs"], Does.Contain("koffi.proto('int32_t easyecs_movers_system_fn(void * user, void * runs, int32_t count)')")
            .And.Contain("easyecs_movers_system_fn * callback").And.Contain("addMoversSystem(name, system, { group = 0, after = null, before = null, writes = [] } = {})"));
        Assert.That(node["index.d.ts"], Does.Contain("writes?: ('nativePos' | 'nativeVel')[]"));
        var go = GoPackage.Write(Exports, "/lib").ToDictionary(f => f.Path, f => f.Text);
        Assert.That(go["easyecs.go"], Does.Contain("func (w *World) AddMoversSystem(name string, group Group, after, before string, writes uint32, system func([]MoversRun) error) (System, error) {")
            .And.Contain("static easyecs_movers_system_fn go_movers_system(void) { return (easyecs_movers_system_fn)easyecsGoMoversSystem; }"));
        Assert.That(go["systems.go"], Does.Contain("//export easyecsGoMoversSystem").And.Contain("cgo.NewHandle"));
    }
}
