//! The safe API over `easyecs-sys`: the part of an EasyEcs world driven from Rust that every project shares. A C#
//! project whose `[ExportWorld]` method makes the world is published as a Native AOT library; its build writes the
//! crate `easyecs-world` beside it, whose `World` wraps this crate's [`WorldCore`] (it derefs to it) and adds the
//! project's components, singletons, queries and host systems. Depend on that crate: it re-exports what is here.
//!
//! A world moves between threads (`Send`) but is not shared (not `Sync`): calls into one world are serialized, as in
//! C#. Every call returns a [`Result`] whose error carries the status and the library's message.

use core::ffi::{c_char, c_void};
use core::marker::PhantomData;
use std::ffi::{CStr, CString};

pub use easyecs_sys as sys;

/// An entity: its `EntityId`'s 8 bytes, the version in the low 32 bits, the index in the high 32.
#[repr(transparent)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub struct Entity(pub u64);

impl Entity {
    /// The entity's slot in its world.
    pub const fn index(self) -> u32 {
        (self.0 >> 32) as u32
    }

    /// Its incarnation in that slot: an id of a destroyed entity keeps the old one.
    pub const fn version(self) -> u32 {
        self.0 as u32
    }
}

/// A failed call: its status (`sys::EASYECS_FAILED`, `EASYECS_INVALID_WORLD`, `EASYECS_INVALID_ARGUMENT`) and the
/// library's message.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Error {
    pub status: i32,
    pub message: String,
}

impl core::fmt::Display for Error {
    fn fmt(&self, f: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
        write!(f, "{} (status {})", self.message, self.status)
    }
}

impl std::error::Error for Error {}

pub type Result<T> = core::result::Result<T, Error>;

/// A group of systems, by `WorldCore::group`: the same in every world of the process.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct Group(pub i32);

/// A host system of a world, by a generated `add_{query}_system`: for `remove_system`.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct SystemId(pub u64);

/// A call's status as a `Result`: a negative one with the calling thread's last failure (the one this call just had).
pub fn check(status: i32) -> Result<i32> {
    if status >= 0 {
        return Ok(status);
    }
    let message = unsafe { CStr::from_ptr(sys::easyecs_last_error()) }
        .to_string_lossy()
        .into_owned();
    Err(Error { status, message })
}

/// An `EASYECS_INVALID_ARGUMENT` error with `message`, for an argument refused before the call.
pub fn invalid(message: String) -> Error {
    Error {
        status: sys::EASYECS_INVALID_ARGUMENT,
        message,
    }
}

/// The library's ABI version: major << 16 | minor.
pub fn abi_version() -> u32 {
    unsafe { sys::easyecs_abi_version() }
}

/// Checks that the library serves the ABI `want` (major << 16 | minor): the same major, at least its minor.
pub fn check_abi(want: u32) -> Result<()> {
    let got = abi_version();
    if got >> 16 != want >> 16 || got & 0xFFFF < want & 0xFFFF {
        return Err(invalid(format!(
            "the library's ABI is {}.{}, these bindings were written for {}.{}",
            got >> 16,
            got & 0xFFFF,
            want >> 16,
            want & 0xFFFF
        )));
    }
    Ok(())
}

/// Checks that the library's type `name` (its C name: `position`, `movers_run`) is `size` bytes, as the bindings lay
/// it out.
pub fn check_size(name: &CStr, size: usize) -> Result<()> {
    let got = unsafe { sys::easyecs_size_of(name.as_ptr()) };
    if got != size as i32 {
        return Err(invalid(format!(
            "{} is {} bytes in the library, {} in these bindings: build them again",
            name.to_string_lossy(),
            got,
            size
        )));
    }
    Ok(())
}

/// A host system's closure, boxed for as long as its world may call it.
struct HostCallback {
    user: *mut c_void,
    drop: unsafe fn(*mut c_void),
}

impl Drop for HostCallback {
    fn drop(&mut self) {
        unsafe { (self.drop)(self.user) };
    }
}

unsafe fn drop_box<F>(user: *mut c_void) {
    drop(unsafe { Box::from_raw(user.cast::<F>()) });
}

fn text(value: Option<&str>) -> Result<Option<CString>> {
    value
        .map(|v| CString::new(v).map_err(|_| invalid(String::from("a name holds no NUL"))))
        .transpose()
}

fn pointer(value: &Option<CString>) -> *const c_char {
    value.as_ref().map_or(core::ptr::null(), |v| v.as_ptr())
}

/// A host system's run as its callback's status: 0, the error's status, or `EASYECS_FAILED` for a panic (caught:
/// unwinding into C# is undefined) or a status not negative.
pub fn host_status(run: impl FnOnce() -> Result<()>) -> i32 {
    match std::panic::catch_unwind(std::panic::AssertUnwindSafe(run)) {
        Ok(Ok(())) => 0,
        Ok(Err(error)) if error.status < 0 => error.status,
        _ => sys::EASYECS_FAILED,
    }
}

/// What a host system's add function receives: the world, its name, group, the systems to run after and before (null:
/// none), the writes, the closure's pointer (the callback's `user`) and where to write the system's handle.
pub type AddSystem<'a> = &'a mut dyn FnMut(
    u64,
    *const c_char,
    i32,
    *const c_char,
    *const c_char,
    u32,
    *mut c_void,
    *mut u64,
) -> i32;

/// A world of the library: the calls every world has. The generated `World` holds one and derefs to it. Dropped, it is
/// destroyed (then its host systems' closures are dropped).
pub struct WorldCore {
    handle: u64,
    systems: Vec<(u64, HostCallback)>,
    // Not Sync: two threads never call into one world at once.
    _not_sync: PhantomData<core::cell::Cell<()>>,
}

// A world's calls may come from any thread, one at a time.
unsafe impl Send for WorldCore {}

impl Drop for WorldCore {
    fn drop(&mut self) {
        unsafe { sys::easyecs_world_destroy(self.handle) };
    }
}

impl WorldCore {
    /// A new world, made by the library's `[ExportWorld]` method (the generated `World::create` checks the library
    /// first).
    pub fn create() -> Result<WorldCore> {
        let mut handle = 0u64;
        check(unsafe { sys::easyecs_world_create(&mut handle) })?;
        Ok(WorldCore {
            handle,
            systems: Vec::new(),
            _not_sync: PhantomData,
        })
    }

    /// The world's handle, as the C functions take it.
    pub fn handle(&self) -> u64 {
        self.handle
    }

    /// Runs every system once (`World.Update()`).
    pub fn update(&mut self) -> Result<()> {
        check(unsafe { sys::easyecs_world_update(self.handle) }).map(|_| ())
    }

    /// The group whose type is named `name` ("Default" is the default group): look it up once, keep it.
    pub fn group(&self, name: &str) -> Result<Group> {
        let name =
            CString::new(name).map_err(|_| invalid(String::from("a group's name holds no NUL")))?;
        let mut group = 0i32;
        check(unsafe { sys::easyecs_world_group(self.handle, name.as_ptr(), &mut group) })?;
        Ok(Group(group))
    }

    /// Runs the systems of one group (`World.Update<TGroup>()`).
    pub fn update_group(&mut self, group: Group) -> Result<()> {
        check(unsafe { sys::easyecs_world_update_group(self.handle, group.0) }).map(|_| ())
    }

    /// How many entities are alive.
    pub fn entity_count(&self) -> Result<usize> {
        check(unsafe { sys::easyecs_entity_count(self.handle) }).map(|n| n as usize)
    }

    /// Whether the entity (that incarnation) is alive.
    pub fn is_alive(&self, entity: Entity) -> Result<bool> {
        check(unsafe { sys::easyecs_entity_is_alive(self.handle, entity.0) }).map(|n| n == 1)
    }

    /// Destroys the entity: true, or false when it was not alive.
    pub fn destroy_entity(&mut self, entity: Entity) -> Result<bool> {
        check(unsafe { sys::easyecs_entity_destroy(self.handle, entity.0) }).map(|n| n == 1)
    }

    /// Takes a host system out of the schedule (its closure dropped): true, or false when it was not there.
    pub fn remove_system(&mut self, system: SystemId) -> Result<bool> {
        let removed =
            check(unsafe { sys::easyecs_world_remove_system(self.handle, system.0) })? == 1;
        if removed {
            self.systems.retain(|(id, _)| *id != system.0);
        }
        Ok(removed)
    }

    /// Adds a host system through a query's add function (`add`, which a generated `add_{query}_system` passes with
    /// its callback): `system` is boxed and kept until the system is removed or the world dropped.
    #[allow(clippy::too_many_arguments)]
    pub fn add_system<F: Send + 'static>(
        &mut self,
        name: &str,
        group: Group,
        after: Option<&str>,
        before: Option<&str>,
        writes: u32,
        system: F,
        add: AddSystem<'_>,
    ) -> Result<SystemId> {
        let name = CString::new(name).map_err(|_| invalid(String::from("a name holds no NUL")))?;
        let (after, before) = (text(after)?, text(before)?);
        let callback = HostCallback {
            user: Box::into_raw(Box::new(system)).cast(),
            drop: drop_box::<F>,
        };
        let mut id = 0u64;
        check(add(
            self.handle,
            name.as_ptr(),
            group.0,
            pointer(&after),
            pointer(&before),
            writes,
            callback.user,
            &mut id,
        ))?;
        self.systems.push((id, callback));
        Ok(SystemId(id))
    }
}
