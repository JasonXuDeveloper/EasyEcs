// mimalloc for a WebAssembly app (build/EasyEcs.targets): emcc compiles this file into the app's native module, and
// its name, mimalloc, is the library the "mimalloc" LibraryImports of Storage/NativeBlocks.cs resolve to. The sources
// are mimalloc v2.1.7's (tools/native/mimalloc.sh), the include paths the targets file's.
#include "static.c"
