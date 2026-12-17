//! The fixed C functions of EasyEcs.Native's ABI: what every world published as a Native AOT library exports, whatever
//! its components (`easyecs_abi_version`, `easyecs_last_error`, the world's create / destroy / update / groups, the
//! entity count, is-alive and destroy, `easyecs_size_of` and `easyecs_world_remove_system`), and the status codes they
//! return. The safe API is the `easyecs` crate.
//!
//! The functions are declared, not linked: the library is the user's own (its file is named after the C# project), so
//! the crate the bindings writer generates for that project (`easyecs-world`, beside the published library) links it,
//! declares its exported components', singletons' and queries' functions and depends on this crate for the rest.
#![no_std]

/// The ABI these declarations were written for: major << 16 | minor. A library whose `easyecs_abi_version()` has
/// another major, or a lower minor, is not the one they declare.
pub const EASYECS_ABI_VERSION: u32 = 0x0001_0002;

/// The call succeeded (a function returning a count or a flag returns that value, never negative).
pub const EASYECS_OK: i32 = 0;
/// The call threw: `easyecs_last_error()` holds the exception's type and message.
pub const EASYECS_FAILED: i32 = -1;
/// The world handle is 0, destroyed, or was never created by this library.
pub const EASYECS_INVALID_WORLD: i32 = -2;
/// An argument is out of range: a null pointer, a negative group or count, a group name the world does not have, a
/// name `easyecs_size_of` does not know.
pub const EASYECS_INVALID_ARGUMENT: i32 = -3;

unsafe extern "C" {
    /// The library's ABI version: major << 16 | minor.
    pub fn easyecs_abi_version() -> u32;
    /// The calling thread's last failure, UTF-8 ("" before any): valid until the thread's next failure.
    pub fn easyecs_last_error() -> *const core::ffi::c_char;
    /// A world made by the library's `[ExportWorld]` method, as a handle.
    pub fn easyecs_world_create(world: *mut u64) -> i32;
    /// Disposes the world; its handle turns stale.
    pub fn easyecs_world_destroy(world: u64) -> i32;
    /// `World.Update()`.
    pub fn easyecs_world_update(world: u64) -> i32;
    /// A group's id by its type's name.
    pub fn easyecs_world_group(world: u64, name: *const core::ffi::c_char, group: *mut i32) -> i32;
    /// `World.Update<TGroup>()`.
    pub fn easyecs_world_update_group(world: u64, group: i32) -> i32;
    /// `World.EntityCount`.
    pub fn easyecs_entity_count(world: u64) -> i32;
    /// 1 destroyed, 0 not alive.
    pub fn easyecs_entity_destroy(world: u64, entity: u64) -> i32;
    /// 1 alive, 0 not.
    pub fn easyecs_entity_is_alive(world: u64, entity: u64) -> i32;
    /// The bytes of an exported type, by its C name (`position`, `movers_run`).
    pub fn easyecs_size_of(name: *const core::ffi::c_char) -> i32;
    /// 1 removed, 0 not alive (a host system's handle).
    pub fn easyecs_world_remove_system(world: u64, system: u64) -> i32;
}
