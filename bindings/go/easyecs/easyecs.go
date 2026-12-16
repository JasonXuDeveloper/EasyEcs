// Package easyecs is the fixed part of EasyEcs.Native from Go: what every C# EasyEcs world published as a Native AOT
// library exports, whatever its components (the ABI version, the last error, a world's create / destroy / update /
// groups, the entity count, is-alive and destroy, type sizes, host systems' removal), the status codes and errors, and
// the plumbing of host systems. A C# project's build writes its own package (module easyecs-world) beside the library:
// it links the library, binds its fixed functions here (Bind) and wraps World with the project's components,
// singletons, queries and host systems. Depend on that package: it re-exports what is here.
//
// This package links nothing: the library's file is named after the C# project, so the generated package hands it
// the addresses of the fixed functions in an init function. A World's methods hold its mutex: calls into one world are
// serialized, and goroutines may share it.
package easyecs

/*
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

// The fixed functions, in NativeAbi's order: the generated package's table (Bind).
enum { easyecs_fixed_count = 12 };
static void* easyecs_fixed[easyecs_fixed_count];

static void easyecs_bind(void** functions) { memcpy(easyecs_fixed, functions, sizeof easyecs_fixed); }

static uint32_t fixed_abi_version(void) { return ((uint32_t (*)(void))easyecs_fixed[0])(); }

// The calling thread's last failure, copied (freed by Go): a goroutine may change threads after the call.
static char* fixed_error(void) {
    const char* message = ((const char* (*)(void))easyecs_fixed[1])();
    size_t length = strlen(message) + 1;
    char* copy = malloc(length);
    if (copy) memcpy(copy, message, length);
    return copy;
}

// Each call and, on a failure, its message, in one cgo call.
#define EASYECS_RETURN(call) int32_t status = call; if (status < 0) *error = fixed_error(); return status
static int32_t fixed_world_create(uint64_t* world, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t*))easyecs_fixed[2])(world)); }
static int32_t fixed_world_destroy(uint64_t world, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t))easyecs_fixed[3])(world)); }
static int32_t fixed_world_update(uint64_t world, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t))easyecs_fixed[4])(world)); }
static int32_t fixed_world_group(uint64_t world, const char* name, int32_t* group, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t, const char*, int32_t*))easyecs_fixed[5])(world, name, group)); }
static int32_t fixed_world_update_group(uint64_t world, int32_t group, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t, int32_t))easyecs_fixed[6])(world, group)); }
static int32_t fixed_entity_count(uint64_t world, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t))easyecs_fixed[7])(world)); }
static int32_t fixed_entity_destroy(uint64_t world, uint64_t entity, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t, uint64_t))easyecs_fixed[8])(world, entity)); }
static int32_t fixed_entity_is_alive(uint64_t world, uint64_t entity, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t, uint64_t))easyecs_fixed[9])(world, entity)); }
static int32_t fixed_size_of(const char* name) { return ((int32_t (*)(const char*))easyecs_fixed[10])(name); }
static int32_t fixed_world_remove_system(uint64_t world, uint64_t system, char** error) { EASYECS_RETURN(((int32_t (*)(uint64_t, uint64_t))easyecs_fixed[11])(world, system)); }
*/
import "C"

import (
	"fmt"
	"runtime/cgo"
	"sync"
	"unsafe"
)

// ABIVersion is the ABI this package was written for: major << 16 | minor.
const ABIVersion = 0x00010002

// A function's status: 0 or a count when it succeeded, negative when it failed.
const (
	StatusOk              = 0
	StatusFailed          = -1
	StatusInvalidWorld    = -2
	StatusInvalidArgument = -3
)

// FixedFunctions is how many fixed functions Bind takes.
const FixedFunctions = C.easyecs_fixed_count

var bound bool

// Bind takes the addresses of the library's fixed functions, in NativeAbi's order (easyecs_abi_version,
// easyecs_last_error, easyecs_world_create, _destroy, _update, _group, _update_group, easyecs_entity_count, _destroy,
// _is_alive, easyecs_size_of, easyecs_world_remove_system): a C array of FixedFunctions pointers the generated package
// holds. It calls Bind from its init function.
func Bind(functions unsafe.Pointer, count int) {
	if count != FixedFunctions {
		panic(fmt.Sprintf("easyecs: %d fixed functions bound, this package takes %d: the generated package and this module differ", count, FixedFunctions))
	}
	C.easyecs_bind((*unsafe.Pointer)(functions))
	bound = true
}

// Entity is an entity's EntityId: its 8 bytes, the version in the low 32 bits, the index in the high 32.
type Entity uint64

// Index is the entity's slot in its world.
func (e Entity) Index() uint32 { return uint32(e >> 32) }

// Version is its incarnation in that slot: an id of a destroyed entity keeps the old one.
func (e Entity) Version() uint32 { return uint32(e) }

// Group is a group of systems, by World.Group: the same in every world of the process.
type Group int32

// System is a host system of a world, by its Add...System method: for RemoveSystem.
type System uint64

// Error is a failed call: its status (StatusFailed, StatusInvalidWorld, StatusInvalidArgument), the library's
// message, and for an update a host system failed, what its function returned or panicked with (Cause).
type Error struct {
	Status  int32
	Message string
	Cause   error
}

func (e *Error) Error() string { return fmt.Sprintf("%s (status %d)", e.Message, e.Status) }

// Unwrap is the host system's own error, if any.
func (e *Error) Unwrap() error { return e.Cause }

// Check is a call's status as a count, or its error: message is the library's last error, copied with malloc in the
// same cgo call (nil when the copy failed), which Check frees.
func Check(status int32, message unsafe.Pointer) (int, error) {
	if status >= 0 {
		return int(status), nil
	}
	if message == nil {
		return 0, &Error{Status: status, Message: "out of memory copying the library's message"}
	}
	defer C.free(message)
	return 0, &Error{Status: status, Message: C.GoString((*C.char)(message))}
}

func check(status C.int32_t, message *C.char) (int, error) {
	return Check(int32(status), unsafe.Pointer(message))
}

// Invalid is an error of status StatusInvalidArgument: an argument refused before the call.
func Invalid(format string, args ...any) error {
	return &Error{Status: StatusInvalidArgument, Message: fmt.Sprintf(format, args...)}
}

func mustBind() {
	if !bound {
		panic("easyecs: no library bound: import the generated package (module easyecs-world), whose init binds it")
	}
}

// AbiVersion is the library's ABI version: major << 16 | minor.
func AbiVersion() uint32 {
	mustBind()
	return uint32(C.fixed_abi_version())
}

// CheckABI checks that the library serves the ABI want (major << 16 | minor): the same major, at least its minor.
func CheckABI(want uint32) error {
	got := AbiVersion()
	if got>>16 != want>>16 || got&0xFFFF < want&0xFFFF {
		return Invalid("the library's ABI is %d.%d, these bindings were written for %d.%d", got>>16, got&0xFFFF, want>>16, want&0xFFFF)
	}
	return nil
}

// CheckSize checks that the library's type name (its C name: "position", "movers_run") is size bytes, as the
// bindings lay it out.
func CheckSize(name string, size uintptr) error {
	mustBind()
	text := C.CString(name)
	got := C.fixed_size_of(text)
	C.free(unsafe.Pointer(text))
	if uintptr(got) != size {
		return Invalid("%s is %d bytes in the library, %d in these bindings: build them again", name, got, size)
	}
	return nil
}

// World is a world of the library: the calls every world has. The generated World embeds it. Its methods hold its
// mutex: calls into one world are serialized.
type World struct {
	mu      sync.Mutex
	handle  C.uint64_t
	systems map[System]unsafe.Pointer
	failure error
}

// Create makes a world with the library's [ExportWorld] method (the generated Create checks the library first).
func Create() (*World, error) {
	mustBind()
	var handle C.uint64_t
	var e *C.char
	if _, err := check(C.fixed_world_create(&handle, &e), e); err != nil {
		return nil, err
	}
	return &World{handle: handle, systems: map[System]unsafe.Pointer{}}, nil
}

// Lock takes the world's mutex: the generated package's methods hold it around their calls. A function holding it
// must not call the world.
func (w *World) Lock() { w.mu.Lock() }

// Unlock releases the world's mutex.
func (w *World) Unlock() { w.mu.Unlock() }

// Handle is the world's handle, as the C functions take it.
func (w *World) Handle() uint64 { return uint64(w.handle) }

// Destroy destroys the world: its handle turns stale, its host systems' functions are released.
func (w *World) Destroy() error {
	w.mu.Lock()
	defer w.mu.Unlock()
	var e *C.char
	_, err := check(C.fixed_world_destroy(w.handle, &e), e)
	if err == nil {
		for system := range w.systems {
			w.forget(system)
		}
	}
	return err
}

// Update runs every system once.
func (w *World) Update() error {
	w.mu.Lock()
	defer w.mu.Unlock()
	var e *C.char
	return w.ran(C.fixed_world_update(w.handle, &e), e)
}

// ran is an update's error: a host system's own failure as its Cause.
func (w *World) ran(status C.int32_t, message *C.char) error {
	_, err := check(status, message)
	if err != nil && w.failure != nil {
		err.(*Error).Cause = w.failure
	}
	w.failure = nil
	return err
}

// Group is the group whose type is named name ("Default" is 0): look it up once, keep it.
func (w *World) Group(name string) (Group, error) {
	w.mu.Lock()
	defer w.mu.Unlock()
	text := C.CString(name)
	defer C.free(unsafe.Pointer(text))
	var group C.int32_t
	var e *C.char
	_, err := check(C.fixed_world_group(w.handle, text, &group, &e), e)
	return Group(group), err
}

// UpdateGroup runs the systems of one group.
func (w *World) UpdateGroup(group Group) error {
	w.mu.Lock()
	defer w.mu.Unlock()
	var e *C.char
	return w.ran(C.fixed_world_update_group(w.handle, C.int32_t(group), &e), e)
}

// EntityCount is how many entities are alive.
func (w *World) EntityCount() (int, error) {
	w.mu.Lock()
	defer w.mu.Unlock()
	var e *C.char
	return check(C.fixed_entity_count(w.handle, &e), e)
}

// IsAlive is whether the entity (that incarnation) is alive.
func (w *World) IsAlive(entity Entity) (bool, error) {
	w.mu.Lock()
	defer w.mu.Unlock()
	var e *C.char
	n, err := check(C.fixed_entity_is_alive(w.handle, C.uint64_t(entity), &e), e)
	return n == 1, err
}

// DestroyEntity destroys the entity: true, or false when it was not alive.
func (w *World) DestroyEntity(entity Entity) (bool, error) {
	w.mu.Lock()
	defer w.mu.Unlock()
	var e *C.char
	n, err := check(C.fixed_entity_destroy(w.handle, C.uint64_t(entity), &e), e)
	return n == 1, err
}

// RemoveSystem takes a host system out of the schedule (its function released): true, or false when it was not there.
func (w *World) RemoveSystem(system System) (bool, error) {
	w.mu.Lock()
	defer w.mu.Unlock()
	var e *C.char
	n, err := check(C.fixed_world_remove_system(w.handle, C.uint64_t(system), &e), e)
	if n == 1 {
		w.forget(system)
	}
	return n == 1, err
}

// HostSystem is a host system's state: its function, the world it reports a failure to, and Runs, the runs of the
// update being made (the generated callback fills them, reusing the slice between updates).
type HostSystem[R any] struct {
	world *World
	fn    func([]R) error
	Runs  []R
}

// HostSystemOf is the host system whose user pointer the library passed back to its callback.
func HostSystemOf[R any](user unsafe.Pointer) *HostSystem[R] {
	return (*(*cgo.Handle)(user)).Value().(*HostSystem[R])
}

// Run calls the system's function with Runs: 0, or StatusFailed when it returned an error or panicked, kept as the
// update's Cause.
func (s *HostSystem[R]) Run() (status int32) {
	defer func() {
		if r := recover(); r != nil {
			status = s.failed(fmt.Errorf("a host system panicked: %v", r))
		}
	}()
	if err := s.fn(s.Runs); err != nil {
		return s.failed(err)
	}
	return 0
}

func (s *HostSystem[R]) failed(err error) int32 {
	if s.world.failure == nil {
		s.world.failure = err
	}
	return StatusFailed
}

// AddSystem adds a host system of fn through a query's add function: add gets the name, after and before (nil: none)
// as C strings and the user pointer to pass the library, writes the system's handle and returns the status and the
// copied message, as Check takes them. The world's mutex is held.
func AddSystem[R any](w *World, name, after, before string, fn func([]R) error,
	add func(name, after, before, user unsafe.Pointer, id *uint64) (int32, unsafe.Pointer)) (System, error) {
	w.mu.Lock()
	defer w.mu.Unlock()
	texts := []*C.char{C.CString(name), nil, nil}
	for i, value := range []string{after, before} {
		if value != "" {
			texts[i+1] = C.CString(value)
		}
	}
	defer func() {
		for _, t := range texts {
			C.free(unsafe.Pointer(t))
		}
	}()
	user := C.malloc(C.size_t(unsafe.Sizeof(cgo.Handle(0))))
	*(*cgo.Handle)(user) = cgo.NewHandle(&HostSystem[R]{world: w, fn: fn})
	var id uint64
	status, message := add(unsafe.Pointer(texts[0]), unsafe.Pointer(texts[1]), unsafe.Pointer(texts[2]), user, &id)
	if _, err := Check(status, message); err != nil {
		release(user)
		return 0, err
	}
	w.systems[System(id)] = user
	return System(id), nil
}

// release deletes a held handle and frees its memory.
func release(user unsafe.Pointer) {
	(*(*cgo.Handle)(user)).Delete()
	C.free(user)
}

// forget releases a removed system's handle.
func (w *World) forget(system System) {
	release(w.systems[system])
	delete(w.systems, system)
}
